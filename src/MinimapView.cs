using System.Collections.Generic;
using System.Reflection;
using RogueGenesia.UI;
using UnityEngine;
using UnityEngine.UI;

namespace RogueMinimap
{
    /// <summary>Everything the view needs to draw one frame.</summary>
    internal struct FrameState
    {
        public Vector3 Player;
        public Vector2 Heading;     // world XZ, normalized
        public Vector2 Up;          // world XZ direction that points up on the map
        public float Time;
        public float BigMapT;       // 0 = corner minimap, 1 = big map
        public float Range;         // world units from center to rim
        public float Opacity;
        public float RevealRadius;
    }

    /// <summary>
    /// Builds and drives the minimap UI on its own overlay canvas. All graphics are
    /// non-raycast, pooled, and only touched when something actually changes.
    /// </summary>
    internal sealed class MinimapView
    {
        private const float ReferenceHeight = 1080f;
        private const float FrameInset = 0.94f;
        private const int MaxRings = 3;
        // Pinned elites farther than this many map ranges are left off the rim entirely.
        private const float EliteEdgeReach = 2f;

        // Round distances the rings snap to.
        private static readonly int[] NiceSteps = { 5, 10, 15, 20, 25, 30, 40, 50, 60, 75, 100, 125, 150, 200, 250, 300, 400 };
        // Direction of the ring labels: up and to the right, clear of the player arrow.
        private static readonly Vector2 RingLabelDir = new Vector2(Mathf.Cos(52f * Mathf.Deg2Rad), Mathf.Sin(52f * Mathf.Deg2Rad));

        private sealed class IconView
        {
            public RectTransform Rect;
            public Image Image;
            public Image Glow;
            public Text Label;
            public bool Active;
            public Sprite Sprite;
            public Color Color;
            public int Distance = -1;
            public bool LabelShown;
            public Color GlowColor;
        }

        private sealed class LegendEntry
        {
            public RectTransform Rect;
            public Image Icon;
            public Text Count;
            public PoiKind Kind;
        }

        private GameObject _root;
        private Canvas _canvas;
        private RectTransform _canvasRect;
        private RectTransform _panel;
        private CanvasGroup _group;
        private Image _shadow;
        private Image _mask;
        private Mask _maskComponent;
        private RectTransform _rotator;
        private RawImage _terrain;
        private RawImage _enemies;
        private readonly Image[] _rings = new Image[MaxRings];
        private readonly Text[] _ringLabels = new Text[MaxRings];
        private readonly int[] _ringValues = new int[MaxRings];
        private Image _frame;
        private Image _player;
        private Image _playerGlow;
        private readonly RectTransform[] _layers = new RectTransform[Icons.LayerCount];
        private readonly List<IconView>[] _icons = new List<IconView>[Icons.LayerCount];
        private readonly int[] _used = new int[Icons.LayerCount];
        private Text _toast;
        private float _toastUntil;
        private RectTransform _legend;
        private Image _legendBack;
        private readonly List<LegendEntry> _legendEntries = new List<LegendEntry>();
        private readonly int[] _legendCounts = new int[(int)PoiKind.Boss + 1];
        private Font _font;
        private bool _square;
        private bool _shapeApplied;
        private bool _visible = true;
        private float _alpha;

        private static readonly PoiKind[] LegendOrder =
        {
            PoiKind.Boss, PoiKind.Elite, PoiKind.Objective, PoiKind.Altar, PoiKind.Chest, PoiKind.BossChest,
            PoiKind.Shrine, PoiKind.Challenge, PoiKind.Magnet, PoiKind.Potion, PoiKind.Shard, PoiKind.Food, PoiKind.Breakable,
        };

        // Near-opaque: the game blends UI in linear space, which makes translucent dark
        // panels look washed out over bright scenes. The Opacity option fades the whole map.
        private static readonly Color BackgroundColor = new Color32(8, 11, 18, 244);
        private static readonly Color FrameColor = new Color32(222, 198, 146, 240);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.42f);
        private static readonly Color RingColor = new Color(1f, 1f, 1f, 0.11f);
        private static readonly Color RingLabelColor = new Color(0.86f, 0.92f, 1f, 0.6f);
        private static readonly Color UsedTint = new Color(0.55f, 0.55f, 0.6f, 0.55f);

        public bool IsBuilt => _root != null;

        public void Build()
        {
            if (IsBuilt)
            {
                return;
            }

            SpriteFactory.Build();
            _font = FindGameFont();

            _root = new GameObject("RogueMinimap.Canvas");
            Object.DontDestroyOnLoad(_root);
            _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Above the HUD (so the big map isn't drawn over); menus hide the map anyway.
            _canvas.sortingOrder = 100;
            _canvas.pixelPerfect = false;
            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            _canvasRect = (RectTransform)_root.transform;

            _panel = NewRect("Panel", _canvasRect);
            _group = _panel.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            _shadow = NewImage("Shadow", _panel, SpriteFactory.SoftDisc, ShadowColor);

            _mask = NewImage("Mask", _panel, SpriteFactory.Disc, BackgroundColor);
            Stretch(_mask.rectTransform, 0f);
            _maskComponent = _mask.gameObject.AddComponent<Mask>();
            _maskComponent.showMaskGraphic = true;

            _rotator = NewRect("Rotator", _mask.rectTransform);
            _rotator.anchorMin = _rotator.anchorMax = new Vector2(0.5f, 0.5f);
            _rotator.sizeDelta = Vector2.zero;

            GameObject terrainGo = new GameObject("Terrain", typeof(RectTransform));
            terrainGo.transform.SetParent(_rotator, false);
            _terrain = terrainGo.AddComponent<RawImage>();
            _terrain.raycastTarget = false;
            _terrain.rectTransform.anchorMin = _terrain.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            GameObject enemiesGo = new GameObject("Enemies", typeof(RectTransform));
            enemiesGo.transform.SetParent(_rotator, false);
            _enemies = enemiesGo.AddComponent<RawImage>();
            _enemies.raycastTarget = false;
            _enemies.rectTransform.anchorMin = _enemies.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _enemies.enabled = false;

            for (int i = 0; i < MaxRings; i++)
            {
                _rings[i] = NewImage("DistanceRing", _mask.rectTransform, SpriteFactory.DistanceRing(64f), RingColor);
                _rings[i].rectTransform.anchorMin = _rings[i].rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _rings[i].enabled = false;
                _ringLabels[i] = NewText("DistanceLabel", _mask.rectTransform, 11, TextAnchor.MiddleCenter);
                _ringLabels[i].rectTransform.anchorMin = _ringLabels[i].rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _ringLabels[i].rectTransform.sizeDelta = new Vector2(40f, 16f);
                _ringLabels[i].color = RingLabelColor;
                _ringLabels[i].enabled = false;
                _ringValues[i] = -1;
            }

            for (int i = 0; i < Icons.LayerCount; i++)
            {
                _layers[i] = NewRect("Layer" + i, _panel);
                _layers[i].anchorMin = _layers[i].anchorMax = new Vector2(0.5f, 0.5f);
                _layers[i].sizeDelta = Vector2.zero;
                _icons[i] = new List<IconView>();
            }

            _frame = NewImage("Frame", _panel, SpriteFactory.Ring, FrameColor);
            Stretch(_frame.rectTransform, 0f);
            // Pinned icons sit on the rim, so draw the frame under the icon layers.
            _frame.transform.SetSiblingIndex(_layers[0].GetSiblingIndex());

            _playerGlow = NewImage("PlayerGlow", _panel, SpriteFactory.Glow, new Color(0.55f, 0.85f, 1f, 0.35f));
            _playerGlow.rectTransform.anchorMin = _playerGlow.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _player = NewImage("Player", _panel, SpriteFactory.PlayerArrow, Color.white);
            _player.rectTransform.anchorMin = _player.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            _toast = NewText("Toast", _panel, 18, TextAnchor.UpperCenter);
            _toast.rectTransform.anchorMin = new Vector2(0f, 0f);
            _toast.rectTransform.anchorMax = new Vector2(1f, 0f);
            _toast.rectTransform.pivot = new Vector2(0.5f, 1f);
            _toast.rectTransform.sizeDelta = new Vector2(0f, 26f);
            _toast.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            _toast.color = new Color(1f, 1f, 1f, 0f);

            _legend = NewRect("Legend", _panel);
            _legend.anchorMin = new Vector2(0.5f, 0f);
            _legend.anchorMax = new Vector2(0.5f, 0f);
            _legend.pivot = new Vector2(0.5f, 0f);
            _legendBack = NewImage("LegendBack", _legend, SpriteFactory.RoundedSquare, new Color(0.03f, 0.04f, 0.07f, 0.82f));
            _legendBack.type = Image.Type.Sliced;
            _legendBack.pixelsPerUnitMultiplier = 2f;
            Stretch(_legendBack.rectTransform, 0f);
            _legend.gameObject.SetActive(false);

            _alpha = 0f;
            _group.alpha = 0f;
            ApplyShape(false);
        }

        public void Destroy()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
            }
            _root = null;
            _shapeApplied = false;
            for (int i = 0; i < Icons.LayerCount; i++)
            {
                _icons[i]?.Clear();
            }
            _legendEntries.Clear();
        }

        /// <summary>Fades the whole map in or out; disables the canvas once invisible.</summary>
        public void SetVisible(bool visible, float unscaledDelta)
        {
            if (!IsBuilt)
            {
                return;
            }
            _visible = visible;
            float target = visible ? 1f : 0f;
            _alpha = Mathf.MoveTowards(_alpha, target, unscaledDelta * 7f);
            bool show = _alpha > 0.001f;
            if (_canvas.enabled != show)
            {
                _canvas.enabled = show;
            }
        }

        public bool NeedsRender => IsBuilt && (_visible || _alpha > 0.001f);

        public void SetSortingOrder(int order)
        {
            if (IsBuilt && _canvas.sortingOrder != order)
            {
                _canvas.sortingOrder = order;
            }
        }

        public void ShowToast(string text, float now)
        {
            if (!IsBuilt)
            {
                return;
            }
            _toast.text = text;
            _toastUntil = now + 1.4f;
        }

        public void Render(FrameState frame, SettingsSnapshot settings, List<Poi> pois, ExplorationMap exploration, EnemyRadar enemies)
        {
            if (!IsBuilt)
            {
                return;
            }

            float t = Smooth(frame.BigMapT);
            Rect canvas = _canvasRect.rect;
            float canvasW = canvas.width > 1f ? canvas.width : ReferenceHeight * Screen.width / Mathf.Max(1, Screen.height);
            float canvasH = canvas.height > 1f ? canvas.height : ReferenceHeight;

            // ---- Layout: interpolate between corner minimap and centered big map --------
            float miniSize = Mathf.Min(settings.Size, canvasH - 16f, canvasW - 16f);
            Vector2 miniPos = CornerPosition(settings, miniSize, canvasW, canvasH);
            float bigSize = Mathf.Min(canvasH * 0.8f, canvasW * 0.62f);
            Vector2 bigPos = new Vector2(0f, settings.BigLegend ? 22f : 0f);
            float size = Mathf.Lerp(miniSize, bigSize, t);
            SetSize(_panel, new Vector2(size, size));
            SetPosition(_panel, Vector2.Lerp(miniPos, bigPos, t));
            float groupAlpha = _alpha * PerceptualOpacity(frame.Opacity);
            if (!Mathf.Approximately(_group.alpha, groupAlpha))
            {
                _group.alpha = groupAlpha;
            }

            bool square = t > 0.5f || settings.Shape == MapShape.Square;
            ApplyShape(square);

            float radius = size * 0.5f * FrameInset;
            float pixelsPerUnit = radius / Mathf.Max(1f, frame.Range);
            float sizeScale = Mathf.Clamp(size / 240f, 0.8f, 1.6f);
            float iconScale = settings.IconScale * sizeScale;

            // ---- Orientation basis ------------------------------------------------------
            Vector2 up = frame.Up;
            Vector2 right = new Vector2(up.y, -up.x);
            float mapAngle = Mathf.Atan2(up.x, right.x) * Mathf.Rad2Deg;
            if (!Mathf.Approximately(_rotator.localEulerAngles.z, Mathf.Repeat(mapAngle, 360f)))
            {
                _rotator.localRotation = Quaternion.Euler(0f, 0f, mapAngle);
            }

            // ---- Explored ground ------------------------------------------------------------
            bool showTerrain = settings.Detail != MapDetail.IconsOnly && exploration.HasTexture;
            if (_terrain.enabled != showTerrain)
            {
                _terrain.enabled = showTerrain;
            }
            if (showTerrain)
            {
                if (_terrain.texture != exploration.Texture)
                {
                    _terrain.texture = exploration.Texture;
                }
                float sidePx = exploration.TextureWorldSize * pixelsPerUnit;
                _terrain.rectTransform.sizeDelta = new Vector2(sidePx, sidePx);
                Vector2 offset = exploration.TextureCenter - new Vector2(frame.Player.x, frame.Player.z);
                _terrain.rectTransform.anchoredPosition = offset * pixelsPerUnit;
            }

            // ---- Enemies ------------------------------------------------------------------
            bool showEnemies = settings.ShowEnemies && enemies != null && enemies.HasTexture;
            if (_enemies.enabled != showEnemies)
            {
                _enemies.enabled = showEnemies;
            }
            if (showEnemies)
            {
                if (_enemies.texture != enemies.Texture)
                {
                    _enemies.texture = enemies.Texture;
                }
                float sidePx = enemies.TextureWorldSize * pixelsPerUnit;
                SetSize(_enemies.rectTransform, new Vector2(sidePx, sidePx));
                Vector2 offset = enemies.TextureCenter - new Vector2(frame.Player.x, frame.Player.z);
                SetPosition(_enemies.rectTransform, offset * pixelsPerUnit);
            }

            // ---- Distance rings -------------------------------------------------------------
            UpdateRings(settings.DistanceRings, frame.Range, pixelsPerUnit, sizeScale);

            // ---- Player ---------------------------------------------------------------------
            float headingAngle = Mathf.Atan2(Vector2.Dot(frame.Heading, up), Vector2.Dot(frame.Heading, right)) * Mathf.Rad2Deg;
            float playerSize = 22f * sizeScale;
            SetSize(_player.rectTransform, new Vector2(playerSize, playerSize));
            _player.rectTransform.localRotation = Quaternion.Euler(0f, 0f, headingAngle - 90f);
            SetSize(_playerGlow.rectTransform, new Vector2(playerSize * 2.6f, playerSize * 2.6f));

            // ---- Icons ----------------------------------------------------------------------
            for (int i = 0; i < Icons.LayerCount; i++)
            {
                _used[i] = 0;
            }
            for (int i = 0; i < _legendCounts.Length; i++)
            {
                _legendCounts[i] = 0;
            }

            float pulse = 1f + 0.09f * Mathf.Sin(frame.Time * 5f);
            for (int i = 0; i < pois.Count; i++)
            {
                Poi poi = pois[i];
                if (poi.Transform == null || !settings.Shows(poi.Kind, poi.Used))
                {
                    continue;
                }
                if (!poi.Used)
                {
                    _legendCounts[(int)poi.Kind]++;
                }
                DrawIcon(poi, frame, settings, up, right, radius, pixelsPerUnit, iconScale, pulse, square);
            }

            for (int layer = 0; layer < Icons.LayerCount; layer++)
            {
                List<IconView> views = _icons[layer];
                for (int i = _used[layer]; i < views.Count; i++)
                {
                    SetActive(views[i], false);
                }
            }

            // ---- Toast and legend ---------------------------------------------------------
            float toastAlpha = Mathf.Clamp01((_toastUntil - frame.Time) * 3f);
            Color toastColor = _toast.color;
            if (!Mathf.Approximately(toastColor.a, toastAlpha))
            {
                toastColor.a = toastAlpha;
                _toast.color = toastColor;
            }
            int toastSize = Mathf.RoundToInt(Mathf.Lerp(17f, 22f, t));
            if (_toast.fontSize != toastSize)
            {
                _toast.fontSize = toastSize;
            }

            UpdateLegend(settings.BigLegend && t > 0.98f, size, iconScale);
        }

        private void DrawIcon(Poi poi, FrameState frame, SettingsSnapshot settings, Vector2 up, Vector2 right,
            float radius, float pixelsPerUnit, float iconScale, float pulse, bool square)
        {
            float dx = poi.Position.x - frame.Player.x;
            float dz = poi.Position.z - frame.Player.z;
            Vector2 world = new Vector2(dx, dz);
            Vector2 pos = new Vector2(Vector2.Dot(world, right), Vector2.Dot(world, up)) * pixelsPerUnit;

            float iconSize = Icons.SizeOf(poi.Kind) * iconScale;
            float limit = radius - iconSize * 0.35f;
            float extent = square ? Mathf.Max(Mathf.Abs(pos.x), Mathf.Abs(pos.y)) : pos.magnitude;
            bool pinned = false;
            float farness = 0f;
            if (extent > limit)
            {
                if (!settings.PinToEdge || !Icons.PinsToEdge(poi.Kind) || poi.Used)
                {
                    return;
                }
                // How far past the rim: 0 just outside, 1 at three map ranges or more.
                float over = world.magnitude / Mathf.Max(1f, frame.Range);
                if (poi.Kind == PoiKind.Elite && over > EliteEdgeReach)
                {
                    // Elites come in packs; far ones would crowd the rim with noise.
                    return;
                }
                farness = Mathf.Clamp01((over - 1f) * 0.5f);
                pos *= limit / extent;
                pinned = true;
            }

            int layer = Icons.LayerOf(poi.Kind);
            IconView view = Acquire(layer);

            if (view.Sprite != poi.Sprite)
            {
                view.Sprite = poi.Sprite;
                view.Image.sprite = poi.Sprite;
            }

            Color color = poi.Used ? UsedTint * poi.Tint : poi.Tint;
            float age = frame.Time - poi.FirstSeen;
            float fade = Mathf.Clamp01(age * 4f);
            // Pinned icons shrink and fade the farther away they are.
            color.a *= fade * (pinned ? Mathf.Lerp(0.9f, 0.38f, farness) : 1f);
            if (view.Color != color)
            {
                view.Color = color;
                view.Image.color = color;
            }

            float scale = pinned ? Mathf.Lerp(0.85f, 0.5f, farness) : 1f;
            if (Icons.Pulses(poi.Kind) && !poi.Used)
            {
                scale *= pulse;
            }
            // Pop in slightly larger, then settle.
            scale *= 1f + 0.35f * (1f - fade);

            float s = iconSize * scale;
            SetSize(view.Rect, new Vector2(s, s));
            SetPosition(view.Rect, pos);

            Color glow = poi.Used ? Color.clear : Icons.GlowOf(poi.Kind);
            glow.a *= fade;
            bool glowOn = glow.a > 0.01f;
            if (view.Glow.enabled != glowOn)
            {
                view.Glow.enabled = glowOn;
            }
            if (glowOn && view.GlowColor != glow)
            {
                view.GlowColor = glow;
                view.Glow.color = glow;
            }

            bool label = pinned && settings.EdgeDistance && Icons.ShowsDistance(poi.Kind);
            if (view.LabelShown != label)
            {
                view.LabelShown = label;
                view.Label.enabled = label;
            }
            if (label)
            {
                int distance = Mathf.RoundToInt(new Vector2(dx, dz).magnitude);
                if (distance != view.Distance)
                {
                    view.Distance = distance;
                    view.Label.text = distance.ToString();
                }
                // Put the number on the inner side of the icon so it stays on the map.
                Vector2 inward = -pos.normalized;
                view.Label.rectTransform.anchoredPosition = inward * (s * 0.5f + 11f);
                view.Label.fontSize = Mathf.RoundToInt(Mathf.Clamp(12f * iconScale, 11f, 20f));
            }
        }

        /// <summary>
        /// Rings at round distances (e.g. 25 and 50 on a 60-range map), each labelled,
        /// so any icon's distance can be read against them at a glance.
        /// </summary>
        private void UpdateRings(bool show, float range, float pixelsPerUnit, float sizeScale)
        {
            int step = NiceSteps[0];
            foreach (int candidate in NiceSteps)
            {
                if (candidate <= range * 0.42f)
                {
                    step = candidate;
                }
            }

            int fontSize = Mathf.RoundToInt(Mathf.Clamp(11f * sizeScale, 10f, 16f));
            for (int i = 0; i < MaxRings; i++)
            {
                int distance = step * (i + 1);
                bool on = show && distance <= range * 0.93f;
                Image ring = _rings[i];
                Text label = _ringLabels[i];
                if (ring.enabled != on)
                {
                    ring.enabled = on;
                    label.enabled = on;
                }
                if (!on)
                {
                    continue;
                }

                float radiusPx = distance * pixelsPerUnit;
                Sprite sprite = SpriteFactory.DistanceRing(radiusPx);
                if (ring.sprite != sprite)
                {
                    ring.sprite = sprite;
                }
                float side = radiusPx * 2f / SpriteFactory.DistanceRingRadius;
                SetSize(ring.rectTransform, new Vector2(side, side));

                if (_ringValues[i] != distance)
                {
                    _ringValues[i] = distance;
                    label.text = distance.ToString();
                }
                if (label.fontSize != fontSize)
                {
                    label.fontSize = fontSize;
                }
                SetPosition(label.rectTransform, RingLabelDir * (radiusPx + fontSize * 0.55f));
            }
        }

        private IconView Acquire(int layer)
        {
            List<IconView> views = _icons[layer];
            int index = _used[layer]++;
            if (index < views.Count)
            {
                IconView existing = views[index];
                SetActive(existing, true);
                return existing;
            }

            IconView view = new IconView();
            view.Rect = NewRect("Icon", _layers[layer]);
            view.Rect.anchorMin = view.Rect.anchorMax = new Vector2(0.5f, 0.5f);

            view.Glow = NewImage("Glow", view.Rect, SpriteFactory.Glow, Color.clear);
            Stretch(view.Glow.rectTransform, 0.85f);
            view.Glow.enabled = false;

            view.Image = NewImage("Sprite", view.Rect, null, Color.white);
            Stretch(view.Image.rectTransform, 0f);
            view.Image.preserveAspect = true;

            view.Label = NewText("Distance", view.Rect, 12, TextAnchor.MiddleCenter);
            view.Label.rectTransform.anchorMin = view.Label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            view.Label.rectTransform.sizeDelta = new Vector2(48f, 20f);
            view.Label.enabled = false;

            view.Active = true;
            views.Add(view);
            return view;
        }

        private static void SetActive(IconView view, bool active)
        {
            if (view.Active != active)
            {
                view.Active = active;
                view.Rect.gameObject.SetActive(active);
            }
        }

        private void UpdateLegend(bool show, float panelSize, float iconScale)
        {
            if (_legend.gameObject.activeSelf != show)
            {
                _legend.gameObject.SetActive(show);
            }
            if (!show)
            {
                return;
            }

            const float iconSize = 22f;
            const float spacing = 18f;
            const float padding = 14f;
            float x = padding;
            int used = 0;

            foreach (PoiKind kind in LegendOrder)
            {
                int count = _legendCounts[(int)kind];
                if (kind == PoiKind.Chest)
                {
                    count += _legendCounts[(int)PoiKind.BossChest];
                }
                if (kind == PoiKind.BossChest || count == 0)
                {
                    continue;
                }

                LegendEntry entry = LegendAt(used++);
                if (entry.Kind != kind || entry.Icon.sprite == null)
                {
                    entry.Kind = kind;
                    entry.Icon.sprite = Icons.For(kind, out bool gameSprite);
                    if (kind == PoiKind.Shrine)
                    {
                        entry.Icon.sprite = Icons.ForShrine(RogueGenesia.Actors.Survival.ShrineEntity.EGodBlessing.Silph, out gameSprite);
                    }
                    entry.Icon.color = Icons.TintFor(kind, gameSprite);
                }
                string text = count.ToString();
                if (entry.Count.text != text)
                {
                    entry.Count.text = text;
                }
                float textWidth = Mathf.Max(12f, entry.Count.preferredWidth);
                entry.Rect.anchoredPosition = new Vector2(x, 0f);
                entry.Icon.rectTransform.sizeDelta = new Vector2(iconSize, iconSize);
                entry.Icon.rectTransform.anchoredPosition = new Vector2(iconSize * 0.5f, 0f);
                entry.Count.rectTransform.anchoredPosition = new Vector2(iconSize + 5f, 0f);
                entry.Count.rectTransform.sizeDelta = new Vector2(textWidth + 4f, 24f);
                entry.Rect.gameObject.SetActive(true);
                x += iconSize + 5f + textWidth + spacing;
            }

            for (int i = used; i < _legendEntries.Count; i++)
            {
                _legendEntries[i].Rect.gameObject.SetActive(false);
            }

            if (used == 0)
            {
                _legend.gameObject.SetActive(false);
                return;
            }

            float width = x - spacing + padding;
            _legend.sizeDelta = new Vector2(width, 38f);
            _legend.anchoredPosition = new Vector2(0f, -38f - 12f);
            for (int i = 0; i < used; i++)
            {
                RectTransform r = _legendEntries[i].Rect;
                r.anchoredPosition = new Vector2(r.anchoredPosition.x - width * 0.5f, 0f);
            }
        }

        private LegendEntry LegendAt(int index)
        {
            while (_legendEntries.Count <= index)
            {
                LegendEntry entry = new LegendEntry();
                entry.Rect = NewRect("Entry", _legend);
                entry.Rect.anchorMin = entry.Rect.anchorMax = new Vector2(0.5f, 0.5f);
                entry.Rect.pivot = new Vector2(0f, 0.5f);
                entry.Rect.sizeDelta = new Vector2(10f, 24f);

                entry.Icon = NewImage("Icon", entry.Rect, null, Color.white);
                entry.Icon.rectTransform.anchorMin = entry.Icon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                entry.Icon.preserveAspect = true;

                entry.Count = NewText("Count", entry.Rect, 18, TextAnchor.MiddleLeft);
                entry.Count.rectTransform.anchorMin = entry.Count.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                entry.Count.rectTransform.pivot = new Vector2(0f, 0.5f);
                entry.Count.horizontalOverflow = HorizontalWrapMode.Overflow;

                entry.Kind = (PoiKind)(-1);
                _legendEntries.Add(entry);
            }
            return _legendEntries[index];
        }

        private void ApplyShape(bool square)
        {
            if (_shapeApplied && _square == square)
            {
                return;
            }
            _shapeApplied = true;
            _square = square;

            RectTransform shadow = _shadow.rectTransform;
            if (square)
            {
                SetSliced(_mask, SpriteFactory.RoundedSquare);
                SetSliced(_frame, SpriteFactory.RoundedSquareFrame);
                SetSliced(_shadow, SpriteFactory.SoftSquare);
                // The soft square's solid core sits ~9px inside its rect: pad by that, drop a little.
                shadow.anchorMin = Vector2.zero;
                shadow.anchorMax = Vector2.one;
                shadow.offsetMin = new Vector2(-12f, -16f);
                shadow.offsetMax = new Vector2(12f, 8f);
            }
            else
            {
                SetSimple(_mask, SpriteFactory.Disc);
                SetSimple(_frame, SpriteFactory.Ring);
                SetSimple(_shadow, SpriteFactory.SoftDisc);
                // The soft disc's core is 62% of its size; scale so the core sits just inside the rim.
                Stretch(shadow, 0.48f);
                shadow.offsetMin = new Vector2(0f, -4f);
                shadow.offsetMax = new Vector2(0f, -4f);
            }
        }

        private static void SetSliced(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1.4f;
        }

        private static void SetSimple(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 1f;
        }

        private static Vector2 CornerPosition(SettingsSnapshot settings, float size, float canvasW, float canvasH)
        {
            float halfW = canvasW * 0.5f;
            float halfH = canvasH * 0.5f;
            float half = size * 0.5f;
            float x = Mathf.Min(settings.OffsetX + half, halfW);
            float y = Mathf.Min(settings.OffsetY + half, halfH);
            switch (settings.Corner)
            {
                case MapCorner.TopLeft:
                    return new Vector2(-halfW + x, halfH - y);
                case MapCorner.BottomRight:
                    return new Vector2(halfW - x, -halfH + y);
                case MapCorner.BottomLeft:
                    return new Vector2(-halfW + x, -halfH + y);
                default:
                    return new Vector2(halfW - x, halfH - y);
            }
        }

        /// <summary>
        /// The game renders in linear color space, where a dark panel at 90% alpha still
        /// lets a lot of a bright scene through. Remap so the Opacity option behaves the way
        /// it looks: 0.9 reads as "mostly solid", 0.5 as "half see-through".
        /// </summary>
        private static float PerceptualOpacity(float opacity)
        {
            return 1f - Mathf.Pow(1f - Mathf.Clamp01(opacity), 2.2f);
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        // Setters that skip no-op writes, so an idle map doesn't dirty the canvas every frame.
        private static void SetSize(RectTransform rect, Vector2 size)
        {
            if ((rect.sizeDelta - size).sqrMagnitude > 0.0001f)
            {
                rect.sizeDelta = size;
            }
        }

        private static void SetPosition(RectTransform rect, Vector2 position)
        {
            if ((rect.anchoredPosition - position).sqrMagnitude > 0.0001f)
            {
                rect.anchoredPosition = position;
            }
        }

        // ---- Construction helpers ---------------------------------------------------------

        private static RectTransform NewRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            RectTransform rect = NewRect(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text NewText(string name, Transform parent, int fontSize, TextAnchor anchor)
        {
            RectTransform rect = NewRect(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Outline outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return text;
        }

        /// <summary>Stretch to fill the parent, grown (or shrunk) by a fraction of its size.</summary>
        private static void Stretch(RectTransform rect, float grow)
        {
            rect.anchorMin = new Vector2(-grow * 0.5f, -grow * 0.5f);
            rect.anchorMax = new Vector2(1f + grow * 0.5f, 1f + grow * 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Uses the same font as the game's own off-screen arrow labels, so the minimap's
        /// numbers match the HUD. Falls back to Unity's built-in font.
        /// </summary>
        private static Font FindGameFont()
        {
            try
            {
                GlobalIndicatorHelper helper = GlobalIndicatorHelper.instance;
                if (helper != null)
                {
                    FieldInfo field = typeof(GlobalIndicatorHelper).GetField("m_trackerPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
                    GameObject prefab = field?.GetValue(helper) as GameObject;
                    Text text = prefab != null ? prefab.GetComponentInChildren<Text>(true) : null;
                    if (text != null && text.font != null)
                    {
                        return text.font;
                    }
                }
            }
            catch
            {
                // Fall through to the built-in font.
            }

            try
            {
                return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            catch
            {
                return Font.CreateDynamicFontFromOSFont("Arial", 16);
            }
        }

        /// <summary>Re-resolves the font once the game's HUD exists (called on stage start).</summary>
        public void RefreshFont()
        {
            if (!IsBuilt)
            {
                return;
            }
            Font font = FindGameFont();
            if (font == null || font == _font)
            {
                return;
            }
            _font = font;
            foreach (Text text in _root.GetComponentsInChildren<Text>(true))
            {
                text.font = font;
            }
        }
    }
}
