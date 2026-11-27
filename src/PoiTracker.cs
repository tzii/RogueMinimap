using System;
using System.Collections.Generic;
using RogueGenesia.Actors.Survival;
using RogueGenesia.Data;
using RogueGenesia.GameManager;
using UnityEngine;

namespace RogueMinimap
{
    internal enum PoiKind
    {
        Breakable,
        Food,
        Magnet,
        Potion,
        Shard,
        Chest,
        BossChest,
        Shrine,
        Challenge,
        Altar,
        Objective,
        Elite,
        Boss,
    }

    /// <summary>A point of interest currently in the stage.</summary>
    internal sealed class Poi
    {
        public object Source;
        public PoiKind Kind;
        public Transform Transform;
        public Vector3 Position;
        public bool Used;
        public Sprite Sprite;
        public bool GameSprite;
        public Color Tint;
        public float FirstSeen;
        public bool Seen;
        // Never moves: skip the per-frame position refresh.
        public bool Static;

        public bool Alive => Transform != null && Transform.gameObject.activeInHierarchy;
    }

    /// <summary>
    /// Collects points of interest from the game's own registries: no Harmony patches and
    /// no per-frame scene scans. Monsters and pickups refresh several times a second;
    /// static objects (shrines, altars, NPCs) are searched for once a second or so.
    /// </summary>
    internal sealed class PoiTracker
    {
        private const float FastInterval = 0.2f;
        private const float SlowInterval = 1.25f;
        // Crates can number in the hundreds; look for new ones less often.
        private const float CrateInterval = 2.5f;

        private readonly Dictionary<object, Poi> _bySource = new Dictionary<object, Poi>();
        private readonly List<Poi> _pois = new List<Poi>();
        private readonly List<object> _removeBuffer = new List<object>();
        private readonly Stack<Poi> _pool = new Stack<Poi>();

        // Slow-scan results, kept between scans.
        private readonly List<ActivableEntity> _activables = new List<ActivableEntity>();
        private readonly List<ObjectiveNPC> _npcs = new List<ObjectiveNPC>();
        private readonly List<CrateCollisionDetection> _crates = new List<CrateCollisionDetection>();

        private float _nextFast;
        private float _nextSlow;
        private float _nextCrates;

        public List<Poi> Items => _pois;

        /// <summary>Whether to look for breakable crates at all (only searched for when shown).</summary>
        public bool WantBreakables { get; set; }

        public void Clear()
        {
            foreach (Poi poi in _pois)
            {
                Recycle(poi);
            }
            _pois.Clear();
            _bySource.Clear();
            _activables.Clear();
            _npcs.Clear();
            _crates.Clear();
            _nextFast = 0f;
            _nextSlow = 0f;
            _nextCrates = 0f;
        }

        /// <summary>Forces the next Update to rescan everything (e.g. new stage).</summary>
        public void RequestRescan()
        {
            _nextFast = 0f;
            _nextSlow = 0f;
            _nextCrates = 0f;
        }

        public void Update(float now)
        {
            bool slow = now >= _nextSlow;
            bool fast = slow || now >= _nextFast;

            if (slow)
            {
                _nextSlow = now + SlowInterval;
                SlowScan();
            }

            if (!WantBreakables)
            {
                _crates.Clear();
            }
            else if (now >= _nextCrates)
            {
                _nextCrates = now + CrateInterval;
                CrateScan();
                fast = true;
            }

            if (fast)
            {
                _nextFast = now + FastInterval;
                Rebuild(now);
            }

            // Positions every frame so moving bosses don't stutter on the map.
            for (int i = 0; i < _pois.Count; i++)
            {
                Poi poi = _pois[i];
                if (!poi.Static && poi.Transform != null)
                {
                    poi.Position = poi.Transform.position;
                }
            }
        }

        private void SlowScan()
        {
            _activables.Clear();
            _npcs.Clear();
            try
            {
                _activables.AddRange(UnityEngine.Object.FindObjectsByType<ActivableEntity>(FindObjectsSortMode.None));
                _npcs.AddRange(UnityEngine.Object.FindObjectsByType<ObjectiveNPC>(FindObjectsSortMode.None));
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.SlowScan", e);
            }
        }

        private void CrateScan()
        {
            _crates.Clear();
            try
            {
                _crates.AddRange(UnityEngine.Object.FindObjectsByType<CrateCollisionDetection>(FindObjectsSortMode.None));
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.CrateScan", e);
            }
        }

        private void Rebuild(float now)
        {
            foreach (Poi poi in _pois)
            {
                poi.Seen = false;
            }

            try
            {
                ScanActivables(now);
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.ScanActivables", e);
            }

            try
            {
                ScanNpcs(now);
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.ScanNpcs", e);
            }

            try
            {
                ScanMonsters(now);
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.ScanMonsters", e);
            }

            try
            {
                ScanCollectibles(now);
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.ScanCollectibles", e);
            }

            try
            {
                ScanCrates(now);
            }
            catch (Exception e)
            {
                Log.Error("PoiTracker.ScanCrates", e);
            }

            // Drop anything that wasn't reported this pass.
            _removeBuffer.Clear();
            foreach (KeyValuePair<object, Poi> pair in _bySource)
            {
                if (!pair.Value.Seen)
                {
                    _removeBuffer.Add(pair.Key);
                }
            }
            foreach (object key in _removeBuffer)
            {
                Poi poi = _bySource[key];
                _bySource.Remove(key);
                _pois.Remove(poi);
                Recycle(poi);
            }
        }

        private void ScanActivables(float now)
        {
            // ShrineEntity keeps its own live list; prefer it over the slow scan for shrines.
            List<ShrineEntity> shrines = ShrineEntity.ActiveShrine;
            if (shrines != null)
            {
                for (int i = 0; i < shrines.Count; i++)
                {
                    ShrineEntity shrine = shrines[i];
                    if (shrine == null || !shrine.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    Poi poi = Touch(shrine, PoiKind.Shrine, shrine.transform, now);
                    poi.Used = shrine.Used;
                }
            }

            for (int i = 0; i < _activables.Count; i++)
            {
                ActivableEntity entity = _activables[i];
                if (entity == null || entity is ShrineEntity || !entity.gameObject.activeInHierarchy)
                {
                    continue;
                }

                PoiKind kind;
                if (entity is ShrineChallengeEntity)
                {
                    kind = PoiKind.Challenge;
                }
                else if (entity is AltarEntity)
                {
                    kind = PoiKind.Altar;
                }
                else
                {
                    continue;
                }

                Poi poi = Touch(entity, kind, entity.transform, now);
                poi.Used = entity.Used;
            }
        }

        private void ScanCrates(float now)
        {
            for (int i = 0; i < _crates.Count; i++)
            {
                CrateCollisionDetection crate = _crates[i];
                // A broken crate is destroyed, which Unity's == reports as null.
                if (crate == null || !crate.gameObject.activeInHierarchy || crate.IsEntityDead())
                {
                    continue;
                }
                Poi poi = Touch(crate, PoiKind.Breakable, crate.transform, now);
                poi.Static = true;
                poi.Tint = crate is GoldCactus ? Icons.GoldBreakableColor : Icons.ColorOf(PoiKind.Breakable);
            }
        }

        private void ScanNpcs(float now)
        {
            for (int i = 0; i < _npcs.Count; i++)
            {
                ObjectiveNPC npc = _npcs[i];
                if (npc == null || !npc.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Touch(npc, PoiKind.Objective, npc.transform, now);
            }
        }

        private void ScanMonsters(float now)
        {
            if (EnemyManager.instance == null)
            {
                return;
            }

            // The game's elite list holds every enemy of tier Elite or above (bosses included).
            List<Monster> elites = EnemyManager.GetElitesMonsters;
            if (elites == null)
            {
                return;
            }

            for (int i = 0; i < elites.Count; i++)
            {
                Monster monster = elites[i];
                if (monster == null || monster.IsDead)
                {
                    continue;
                }

                GameObject go = monster.gameObject;
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }

                EnemySO data = monster.GetEnemyData;
                bool boss = monster.Boss || (data != null && (data.EnemyTier == EEnemyTier.Boss || data.EnemyTier == EEnemyTier.MiniBoss));
                Transform t = monster.EntityTransform != null ? monster.EntityTransform : go.transform;
                Touch(monster, boss ? PoiKind.Boss : PoiKind.Elite, t, now);
            }
        }

        private void ScanCollectibles(float now)
        {
            CollectibleManager manager = CollectibleManager.instance;
            if (manager == null || manager.CollectibleList == null)
            {
                return;
            }

            foreach (KeyValuePair<string, List<Collectible>> entry in manager.CollectibleList)
            {
                List<Collectible> list = entry.Value;
                if (list == null || list.Count == 0)
                {
                    continue;
                }

                // Each list holds one loot type. Skip the huge ones we never draw
                // (soul gems, gold, materials) after looking at a single element.
                if (!TryClassify(list[0], out _))
                {
                    continue;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    Collectible c = list[i];
                    if (c == null || c.KillMe || !TryClassify(c, out PoiKind kind))
                    {
                        continue;
                    }

                    GameObject go = c.LinkedObject != null ? c.LinkedObject : c.gameObject;
                    if (go == null || !go.activeInHierarchy)
                    {
                        continue;
                    }

                    if (kind == PoiKind.Chest && c is ChestCollectible chest && chest.Boss)
                    {
                        kind = PoiKind.BossChest;
                    }
                    Touch(c, kind, go.transform, now);
                }
            }
        }

        private static bool TryClassify(Collectible c, out PoiKind kind)
        {
            kind = PoiKind.Food;
            if (c == null)
            {
                return false;
            }
            if (c is ObjectiveCollectible)
            {
                kind = PoiKind.Objective;
                return true;
            }
            if (c is ChestCollectible)
            {
                kind = PoiKind.Chest;
                return true;
            }

            switch (c.CollectibleType)
            {
                case LootType.Magnet:
                    kind = PoiKind.Magnet;
                    return true;
                case LootType.Food:
                    kind = PoiKind.Food;
                    return true;
                case LootType.ImmortalityShard:
                case LootType.Anachronistic:
                    kind = PoiKind.Shard;
                    return true;
                case LootType.SoulPotion:
                case LootType.FireWine:
                case LootType.SwiftElixir:
                case LootType.HastestrikeSerum:
                case LootType.CritstrikeInfusion:
                case LootType.ArtificerPotion:
                    kind = PoiKind.Potion;
                    return true;
                default:
                    return false;
            }
        }

        private Poi Touch(object source, PoiKind kind, Transform transform, float now)
        {
            if (!_bySource.TryGetValue(source, out Poi poi))
            {
                poi = _pool.Count > 0 ? _pool.Pop() : new Poi();
                poi.Source = source;
                poi.FirstSeen = now;
                poi.Used = false;
                poi.Static = false;
                poi.Sprite = null;
                _bySource.Add(source, poi);
                _pois.Add(poi);
            }

            if (poi.Kind != kind || poi.Sprite == null)
            {
                poi.Kind = kind;
                poi.Sprite = source is ShrineEntity shrine
                    ? Icons.ForShrine(shrine.Blessing, out poi.GameSprite)
                    : Icons.For(kind, out poi.GameSprite);
                poi.Tint = Icons.TintFor(kind, poi.GameSprite);
            }

            poi.Transform = transform;
            poi.Position = transform.position;
            poi.Seen = true;
            return poi;
        }

        private void Recycle(Poi poi)
        {
            poi.Source = null;
            poi.Transform = null;
            poi.Sprite = null;
            _pool.Push(poi);
        }
    }
}
