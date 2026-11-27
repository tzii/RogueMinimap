using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using RogueGenesia.UI;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// Adds the game's own edge-of-screen arrows (GlobalIndicatorHelper) for things the
    /// game doesn't point at by itself. Never duplicates an arrow the game already shows,
    /// and only ever removes arrows this mod created.
    /// </summary>
    internal sealed class NativeArrows
    {
        private const float SyncInterval = 0.5f;

        private static FieldInfo s_trackersField;
        private static Type s_trackerType;
        private static PropertyInfo s_transformProperty;
        private static FieldInfo s_toRemoveField;
        private static bool s_reflectionReady;
        private static bool s_reflectionFailed;

        // Transform -> the IndicatorTracker instance this mod created for it.
        private readonly Dictionary<Transform, object> _mine = new Dictionary<Transform, object>();
        private readonly HashSet<Transform> _wanted = new HashSet<Transform>();
        private readonly List<Transform> _buffer = new List<Transform>();
        private readonly HashSet<object> _liveTrackers = new HashSet<object>();
        private readonly HashSet<Transform> _gameTracked = new HashSet<Transform>();
        private GlobalIndicatorHelper _helper;
        private float _nextSync;

        public void Clear()
        {
            IList trackers = Trackers();
            if (trackers != null)
            {
                foreach (object tracker in _mine.Values)
                {
                    if (trackers.Contains(tracker))
                    {
                        s_toRemoveField.SetValue(tracker, true);
                    }
                }
            }
            _mine.Clear();
            _nextSync = 0f;
        }

        public void Update(List<Poi> pois, SettingsSnapshot settings, float now)
        {
            if (now < _nextSync)
            {
                return;
            }
            _nextSync = now + SyncInterval;

            if (!EnsureReflection())
            {
                return;
            }

            GlobalIndicatorHelper helper = GlobalIndicatorHelper.instance;
            if (helper == null)
            {
                _mine.Clear();
                return;
            }
            if (helper != _helper)
            {
                // New helper instance: our old trackers died with the old one.
                _helper = helper;
                _mine.Clear();
            }

            IList trackers = Trackers();
            if (trackers == null)
            {
                return;
            }

            // What the indicator list holds right now, split into ours and the game's.
            _liveTrackers.Clear();
            _gameTracked.Clear();
            foreach (object tracker in trackers)
            {
                if (tracker == null)
                {
                    continue;
                }
                _liveTrackers.Add(tracker);
            }
            foreach (object tracker in _liveTrackers)
            {
                Transform t = s_transformProperty.GetValue(tracker) as Transform;
                if (t != null && !(_mine.TryGetValue(t, out object ours) && ReferenceEquals(ours, tracker)))
                {
                    _gameTracked.Add(t);
                }
            }

            // Forget trackers the game has removed (target died, stage ended, ...).
            _buffer.Clear();
            foreach (KeyValuePair<Transform, object> pair in _mine)
            {
                if (pair.Key == null || !_liveTrackers.Contains(pair.Value))
                {
                    _buffer.Add(pair.Key);
                }
            }
            foreach (Transform t in _buffer)
            {
                _mine.Remove(t);
            }

            // What should have an arrow now.
            _wanted.Clear();
            for (int i = 0; i < pois.Count; i++)
            {
                Poi poi = pois[i];
                if (poi.Alive && settings.WantsArrow(poi.Kind, poi.Used))
                {
                    _wanted.Add(poi.Transform);
                    if (!_mine.ContainsKey(poi.Transform) && !_gameTracked.Contains(poi.Transform))
                    {
                        Add(trackers, poi);
                    }
                }
            }

            // Remove ours that are no longer wanted, or that the game now tracks itself.
            _buffer.Clear();
            foreach (KeyValuePair<Transform, object> pair in _mine)
            {
                if (!_wanted.Contains(pair.Key) || _gameTracked.Contains(pair.Key))
                {
                    _buffer.Add(pair.Key);
                }
            }
            foreach (Transform t in _buffer)
            {
                s_toRemoveField.SetValue(_mine[t], true);
                _mine.Remove(t);
            }
        }

        private void Add(IList trackers, Poi poi)
        {
            int before = trackers.Count;
            GlobalIndicatorHelper.AddObjectToTrack(poi.Transform, poi.GameSprite ? poi.Sprite : null);
            if (trackers.Count > before)
            {
                _mine[poi.Transform] = trackers[trackers.Count - 1];
            }
        }

        private IList Trackers()
        {
            GlobalIndicatorHelper helper = GlobalIndicatorHelper.instance;
            if (helper == null || !s_reflectionReady)
            {
                return null;
            }
            return s_trackersField.GetValue(helper) as IList;
        }

        private static bool EnsureReflection()
        {
            if (s_reflectionReady)
            {
                return true;
            }
            if (s_reflectionFailed)
            {
                return false;
            }

            try
            {
                const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                s_trackersField = typeof(GlobalIndicatorHelper).GetField("m_trackers", Any);
                s_trackerType = typeof(GlobalIndicatorHelper).GetNestedType("IndicatorTracker", BindingFlags.Public | BindingFlags.NonPublic);
                s_transformProperty = s_trackerType?.GetProperty("TransformToTrack", Any);
                s_toRemoveField = s_trackerType?.GetField("ToRemove", Any);
                s_reflectionReady = s_trackersField != null && s_transformProperty != null && s_toRemoveField != null;
            }
            catch (Exception e)
            {
                Log.Error("NativeArrows reflection", e);
            }

            if (!s_reflectionReady)
            {
                s_reflectionFailed = true;
                Log.Warn("The game's indicator system changed; off-screen arrows from this mod are disabled. The minimap still works.");
            }
            return s_reflectionReady;
        }
    }
}
