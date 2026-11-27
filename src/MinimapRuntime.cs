using System;
using RogueGenesia.Actors.Survival;
using RogueGenesia.Data;
using RogueGenesia.GameManager;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// The mod's single long-lived object. Polls game state each frame (the game wipes
    /// every event listener whenever mods reload, so events aren't reliable for a mod),
    /// feeds the trackers and draws the view.
    /// </summary>
    internal sealed class MinimapRuntime : MonoBehaviour
    {
        private const string ObjectName = "RogueMinimap.Runtime";
        private const float SettingsInterval = 0.25f;
        private const float MenuHideDelay = 0.12f;
        private const float BigMapSpeed = 6.5f;
        private const float ZoomStep = 1.25f;

        private readonly SettingsSnapshot _settings = new SettingsSnapshot();
        private readonly PoiTracker _pois = new PoiTracker();
        private readonly ExplorationMap _exploration = new ExplorationMap();
        private readonly EnemyRadar _enemies = new EnemyRadar();
        private readonly NativeArrows _arrows = new NativeArrows();
        private readonly MinimapView _view = new MinimapView();

        private GameManagerFight _fight;
        private LevelObject _level;
        private bool _inFight;
        private float _nextSettingsRead;
        private OptionData _optionData;
        private float _saveAt = -1f;

        private bool _bigMap;
        private float _bigMapT;
        private float _frozenFor;
        private bool _hudSeenActive;

        private Vector3 _lastPlayerPos;
        private bool _hasLastPos;
        private Vector2 _heading = Vector2.up;
        private Vector2 _mapUp = Vector2.up;
        private float _revealRadius = 16f;
        private float _nextRevealRadius;
        private float _resampleAt1 = -1f;
        private float _resampleAt2 = -1f;
        private const int DefaultSortingOrder = 100;
        private int _sortingOrder = DefaultSortingOrder;
        private float _nextSortingCheck;

        public static void Ensure()
        {
            // A mod reload can load a fresh copy of this assembly; replace any old runtime.
            GameObject existing = GameObject.Find(ObjectName);
            if (existing != null)
            {
                Destroy(existing);
            }
            GameObject go = new GameObject(ObjectName);
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.DontSave;
            go.AddComponent<MinimapRuntime>();
        }

        private bool _selfTest;

        private void Awake()
        {
            _selfTest = SelfTest.TryStart(gameObject);
            Log.Info(_selfTest ? "Runtime started in self-test mode." : "Runtime started.");
        }

        private void OnDestroy()
        {
            try
            {
                _arrows.Clear();
                _view.Destroy();
                _exploration.Destroy();
                _enemies.Destroy();
                SpriteFactory.Destroy();
                Icons.ClearCache();
            }
            catch (Exception e)
            {
                Log.Error("Runtime.OnDestroy", e);
            }
        }

        private void Update()
        {
            if (_selfTest)
            {
                return;
            }
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                Log.Error("Runtime.Update", e);
            }
        }

        private void LateUpdate()
        {
            if (_selfTest)
            {
                return;
            }
            try
            {
                Draw();
            }
            catch (Exception e)
            {
                Log.Error("Runtime.LateUpdate", e);
            }
        }

        // ---- Per-frame logic ----------------------------------------------------------

        private void Tick()
        {
            float now = Time.unscaledTime;
            ReadSettings(now);
            FlushSave(now);

            GameManagerFight fight = GameManagerFight.instance;
            PlayerEntity player = fight != null ? fight.player : null;
            bool inFight = fight != null && player != null;

            if (!inFight)
            {
                if (_inFight)
                {
                    LeaveFight();
                }
                _view.SetVisible(false, Time.unscaledDeltaTime);
                return;
            }

            if (!_view.IsBuilt)
            {
                _view.Build();
            }

            if (!_inFight || fight != _fight || GameData.CurrentLevel != _level)
            {
                EnterStage(fight, now);
            }

            HandleInput(now);
            UpdateSorting(fight, now);

            bool hidden = ShouldHideForMenus(fight);
            bool wanted = _settings.Enabled || _bigMap;
            _view.SetVisible(wanted && !hidden, Time.unscaledDeltaTime);

            float target = _bigMap && !hidden ? 1f : 0f;
            _bigMapT = Mathf.MoveTowards(_bigMapT, target, Time.unscaledDeltaTime * BigMapSpeed);

            Vector3 position = player.transform.position;
            UpdateHeading(position, Time.unscaledDeltaTime);

            _pois.WantBreakables = _settings.ShowBreakables;
            _pois.Update(now);

            if (_settings.Detail != MapDetail.IconsOnly)
            {
                UpdateRevealRadius(position, now);
                Vector2 flat = new Vector2(position.x, position.z);
                if ((_resampleAt1 > 0f && now >= _resampleAt1) || (_resampleAt2 > 0f && now >= _resampleAt2))
                {
                    if (now >= _resampleAt1) _resampleAt1 = -1f;
                    if (now >= _resampleAt2) _resampleAt2 = -1f;
                    _exploration.RequestResample(flat, _revealRadius);
                }
                _exploration.Reveal(flat, _revealRadius, _settings.Detail == MapDetail.ExploredAndTerrain, now);
            }

            _arrows.Update(_pois.Items, _settings, now);
        }

        private void Draw()
        {
            if (!_inFight || !_view.NeedsRender)
            {
                return;
            }

            GameManagerFight fight = GameManagerFight.instance;
            PlayerEntity player = fight != null ? fight.player : null;
            if (player == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            Vector3 position = player.transform.position;
            float t = _bigMapT;
            float ease = t * t * (3f - 2f * t);
            float range = Mathf.Exp(Mathf.Lerp(Mathf.Log(_settings.Range), Mathf.Log(_settings.BigRange), ease));
            bool square = t > 0.5f || _settings.Shape == MapShape.Square;

            UpdateMapUp(Time.unscaledDeltaTime);

            float halfExtent = range * (square ? 1.47f : 1.06f);
            Vector2 flat = new Vector2(position.x, position.z);
            if (_settings.Detail != MapDetail.IconsOnly)
            {
                _exploration.Render(flat, halfExtent, _settings.Detail == MapDetail.ExploredAndTerrain, now);
            }
            if (_settings.ShowEnemies)
            {
                // A little margin so dots don't pop in at the rim between redraws.
                _enemies.Render(flat, halfExtent * 1.08f, now);
            }

            FrameState frame = new FrameState
            {
                Player = position,
                Heading = _heading,
                Up = _mapUp,
                Time = now,
                BigMapT = t,
                Range = range,
                Opacity = Mathf.Lerp(_settings.Opacity, _settings.BigOpacity, ease),
                RevealRadius = _revealRadius,
            };
            _view.Render(frame, _settings, _pois.Items, _exploration, _enemies);
        }

        // ---- Stage lifecycle ----------------------------------------------------------

        private void EnterStage(GameManagerFight fight, float now)
        {
            _fight = fight;
            _level = GameData.CurrentLevel;
            _inFight = true;
            _pois.Clear();
            _pois.RequestRescan();
            _exploration.Reset();
            _enemies.Reset();
            _arrows.Clear();
            _hasLastPos = false;
            _hudSeenActive = false;
            _frozenFor = 0f;
            _bigMap = false;
            _bigMapT = 0f;
            _nextRevealRadius = 0f;
            // Terrain colliders register over the first moments of a stage; look again.
            _resampleAt1 = now + 1f;
            _resampleAt2 = now + 3f;
            _nextSortingCheck = 0f;
            _view.RefreshFont();
            Log.Info("Stage started; minimap reset.");
        }

        private void LeaveFight()
        {
            _inFight = false;
            _fight = null;
            _level = null;
            _bigMap = false;
            _bigMapT = 0f;
            _pois.Clear();
            _exploration.Reset();
            _enemies.Reset();
            _arrows.Clear();
        }

        // ---- Settings & input ----------------------------------------------------------

        private void ReadSettings(float now)
        {
            if (GameData.OptionData != null && GameData.OptionData != _optionData)
            {
                _optionData = GameData.OptionData;
                MinimapSettings.EnsureDefaults();
            }
            if (now < _nextSettingsRead)
            {
                return;
            }
            _nextSettingsRead = now + SettingsInterval;
            _settings.Read();
        }

        private void SaveSoon(float now)
        {
            _saveAt = now + 1.5f;
        }

        private void FlushSave(float now)
        {
            if (_saveAt > 0f && now >= _saveAt)
            {
                _saveAt = -1f;
                MinimapSettings.Save();
            }
        }

        private void HandleInput(float now)
        {
            if (GameManagerFight.GamePause)
            {
                return;
            }

            if (MinimapInput.TogglePressed)
            {
                bool enabled = !MinimapSettings.Enabled.Value;
                MinimapSettings.Enabled.Set(enabled);
                SaveSoon(now);
                _nextSettingsRead = 0f;
                ReadSettings(now);
                if (enabled)
                {
                    _view.ShowToast("Minimap on", now);
                }
            }

            if (MinimapInput.BigMapPressed)
            {
                _bigMap = !_bigMap;
            }

            int zoom = (MinimapInput.ZoomInPressed ? 1 : 0) - (MinimapInput.ZoomOutPressed ? 1 : 0);
            if (zoom != 0)
            {
                SliderSetting setting = _bigMap ? MinimapSettings.BigRange : MinimapSettings.Range;
                float range = zoom > 0 ? setting.Value / ZoomStep : setting.Value * ZoomStep;
                range = Mathf.Clamp(Mathf.Round(range / 5f) * 5f, setting.Min, setting.Max);
                setting.Set(range);
                SaveSoon(now);
                _nextSettingsRead = 0f;
                ReadSettings(now);
                _view.ShowToast("Range " + Mathf.RoundToInt(range), now);
            }
        }

        private bool ShouldHideForMenus(GameManagerFight fight)
        {
            if (!_settings.HideInMenus)
            {
                return false;
            }

            if (GameManagerFight.GamePause || IsSelectingUpgrade(fight))
            {
                return true;
            }

            // Shops and other menus stop time; ignore brief hit-stops.
            if (Time.timeScale < 0.01f)
            {
                _frozenFor += Time.unscaledDeltaTime;
            }
            else
            {
                _frozenFor = 0f;
            }
            if (_frozenFor > MenuHideDelay)
            {
                return true;
            }

            // Follow the HUD: if the game hides its gameplay UI (cutscenes, transitions), hide too.
            GameObject hud = GetHud(fight);
            if (hud != null)
            {
                if (hud.activeInHierarchy)
                {
                    _hudSeenActive = true;
                }
                else if (_hudSeenActive)
                {
                    return true;
                }
            }
            return false;
        }

        // These game properties dereference internals that can be null during transitions;
        // never let one of them abort the frame.
        private static GameObject GetHud(GameManagerFight fight)
        {
            try
            {
                return fight.GamePlayUI;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsSelectingUpgrade(GameManagerFight fight)
        {
            try
            {
                return fight.SelectingUpgrade;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Sits one step above the game's gameplay HUD canvas: above the HUD, but below any
        /// menu canvas the game stacks on top of it.
        /// </summary>
        private void UpdateSorting(GameManagerFight fight, float now)
        {
            if (now < _nextSortingCheck)
            {
                return;
            }
            _nextSortingCheck = now + 2f;

            GameObject hud = GetHud(fight);
            Canvas canvas = hud != null ? hud.GetComponentInParent<Canvas>(true) : null;
            if (canvas != null)
            {
                canvas = canvas.rootCanvas;
            }
            int order = DefaultSortingOrder;
            if (canvas != null && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                order = Mathf.Clamp(canvas.sortingOrder + 1, -32000, 32000);
            }
            if (order != _sortingOrder)
            {
                _sortingOrder = order;
                _view.SetSortingOrder(order);
                Log.Info("Drawing at sorting order " + order + (canvas != null ? " (HUD canvas '" + canvas.name + "', " + canvas.renderMode + ", order " + canvas.sortingOrder + ")" : ""));
            }
        }

        // ---- Orientation ----------------------------------------------------------------

        private void UpdateHeading(Vector3 position, float dt)
        {
            if (_hasLastPos && dt > 0f)
            {
                Vector3 delta = position - _lastPlayerPos;
                Vector2 velocity = new Vector2(delta.x, delta.z) / dt;
                if (velocity.sqrMagnitude > 0.25f && velocity.sqrMagnitude < 10000f)
                {
                    Vector2 target = velocity.normalized;
                    _heading = RotateTowards(_heading, target, dt * 14f);
                }
            }
            _lastPlayerPos = position;
            _hasLastPos = true;
        }

        private void UpdateMapUp(float dt)
        {
            Vector2 target;
            switch (_settings.Orientation)
            {
                case MapOrientation.FollowPlayer:
                    target = _heading;
                    break;
                case MapOrientation.Fixed:
                    target = Vector2.up;
                    break;
                default:
                    target = CameraUp();
                    break;
            }

            if (_settings.Orientation == MapOrientation.FollowPlayer)
            {
                // Rotate the whole map gently; a snappy spin is disorienting.
                _mapUp = RotateTowards(_mapUp, target, dt * 5f);
            }
            else
            {
                _mapUp = target;
            }
        }

        private static Vector2 CameraUp()
        {
            Camera cam = CameraScript._cam != null ? CameraScript._cam : Camera.main;
            if (cam == null)
            {
                return Vector2.up;
            }
            Transform t = cam.transform;
            Vector2 forward = new Vector2(t.forward.x, t.forward.z);
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = new Vector2(t.up.x, t.up.z);
            }
            return forward.sqrMagnitude < 0.0001f ? Vector2.up : forward.normalized;
        }

        private static Vector2 RotateTowards(Vector2 from, Vector2 to, float maxRadians)
        {
            float a = Mathf.Atan2(from.y, from.x);
            float b = Mathf.Atan2(to.y, to.x);
            float delta = Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float step = Mathf.Clamp(delta, -maxRadians, maxRadians);
            float angle = a + step;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>
        /// Reveals roughly what's on screen: the distance from the player to the nearest
        /// screen edge, measured on the ground plane. Adapts to the game's camera zoom.
        /// </summary>
        private void UpdateRevealRadius(Vector3 player, float now)
        {
            if (now < _nextRevealRadius)
            {
                return;
            }
            _nextRevealRadius = now + 0.5f;

            Camera cam = CameraScript._cam != null ? CameraScript._cam : Camera.main;
            if (cam == null)
            {
                return;
            }

            Plane ground = new Plane(Vector3.up, player);
            float w = Screen.width;
            float h = Screen.height;
            float best = float.MaxValue;
            Vector3[] points =
            {
                new Vector3(0f, h * 0.5f, 0f),
                new Vector3(w, h * 0.5f, 0f),
                new Vector3(w * 0.5f, 0f, 0f),
                new Vector3(w * 0.5f, h, 0f),
            };
            foreach (Vector3 screen in points)
            {
                Ray ray = cam.ScreenPointToRay(screen);
                if (ground.Raycast(ray, out float enter))
                {
                    Vector3 hit = ray.GetPoint(enter);
                    float d = new Vector2(hit.x - player.x, hit.z - player.z).magnitude;
                    best = Mathf.Min(best, d);
                }
            }
            if (best < float.MaxValue)
            {
                _revealRadius = Mathf.Clamp(best * 1.05f, 8f, 60f);
            }
        }
    }
}
