using System.Collections.Generic;
using ModGenesia;
using RogueGenesia.Data;
using RogueGenesia.UI;
using UnityEngine;

namespace RogueMinimap
{
    internal enum MapShape { Circle, Square }

    internal enum MapOrientation { MatchCamera, FollowPlayer, Fixed }

    internal enum MapCorner { TopRight, TopLeft, BottomRight, BottomLeft }

    internal enum MapDetail { IconsOnly, Explored, ExploredAndTerrain }

    /// <summary>
    /// One entry in the game's own Options menu. Values live in the game's OptionData
    /// (saved to PlayerPrefs by the game), so they persist like any vanilla setting.
    /// </summary>
    internal abstract class Setting
    {
        public const string KeyPrefix = "RogueMinimap_";

        public readonly string Key;
        public readonly string Category;
        public readonly string Label;
        public readonly string Tooltip;

        protected Setting(string id, string category, string label, string tooltip)
        {
            Key = KeyPrefix + id;
            Category = category;
            Label = label;
            Tooltip = tooltip;
        }

        public abstract GameOptionData Build();

        public abstract void WriteDefault(OptionData data);

        protected static OptionData Data => GameData.OptionData;

        protected bool TryRead(out float value)
        {
            OptionData data = Data;
            if (data != null && data.HasValue(Key))
            {
                value = data.GetValue(Key);
                return true;
            }
            value = 0f;
            return false;
        }

        protected static LocalizationDataList Loc(string text)
        {
            return string.IsNullOrEmpty(text) ? null : new LocalizationDataList(text);
        }
    }

    internal sealed class ToggleSetting : Setting
    {
        public readonly bool Default;

        public ToggleSetting(string id, string category, string label, bool defaultValue, string tooltip = null)
            : base(id, category, label, tooltip)
        {
            Default = defaultValue;
        }

        public bool Value => TryRead(out float v) ? v > 0.5f : Default;

        public void Set(bool value)
        {
            Data?.SetValueInt(Key, value ? 1 : 0);
        }

        public override GameOptionData Build()
        {
            return ModOption.MakeToggleOption(Key, Loc(Label), Default, Loc(Tooltip));
        }

        public override void WriteDefault(OptionData data)
        {
            data.SetValueInt(Key, Default ? 1 : 0);
        }
    }

    internal sealed class SliderSetting : Setting
    {
        public readonly float Min;
        public readonly float Max;
        public readonly float Default;
        public readonly float Step;
        public readonly bool Percent;

        public SliderSetting(string id, string category, string label, float min, float max, float defaultValue, float step, bool percent = false, string tooltip = null)
            : base(id, category, label, tooltip)
        {
            Min = min;
            Max = max;
            Default = defaultValue;
            Step = step;
            Percent = percent;
        }

        private uint Steps => (uint)Mathf.Max(1, Mathf.RoundToInt((Max - Min) / Step));

        public float Value => TryRead(out float v) ? Mathf.Clamp(v, Min, Max) : Default;

        public void Set(float value)
        {
            Data?.SetValueFloat(Key, Mathf.Clamp(value, Min, Max));
        }

        public override GameOptionData Build()
        {
            // With a step count, the game stores the slider position as a step index and
            // converts it to the real value, so the default must be given in step units.
            float defaultInSteps = Mathf.Round((Default - Min) / (Max - Min) * Steps);
            return ModOption.MakeSliderDisplayValueOption(Key, Loc(Label), Min, Max, defaultInSteps, Steps, Percent, Loc(Tooltip));
        }

        public override void WriteDefault(OptionData data)
        {
            data.SetValueFloat(Key, Default);
        }
    }

    internal sealed class ChoiceSetting : Setting
    {
        public readonly string[] Choices;
        public readonly int Default;

        public ChoiceSetting(string id, string category, string label, string[] choices, int defaultValue, string tooltip = null)
            : base(id, category, label, tooltip)
        {
            Choices = choices;
            Default = defaultValue;
        }

        public int Value => TryRead(out float v) ? Mathf.Clamp(Mathf.RoundToInt(v), 0, Choices.Length - 1) : Default;

        public override GameOptionData Build()
        {
            List<LocalizationDataList> values = new List<LocalizationDataList>(Choices.Length);
            foreach (string choice in Choices)
            {
                values.Add(Loc(choice));
            }
            return ModOption.MakeDropDownOption(Key, Loc(Label), values, Default, Loc(Tooltip));
        }

        public override void WriteDefault(OptionData data)
        {
            data.SetValueInt(Key, Default);
        }
    }

    internal static class MinimapSettings
    {
        public const string Tab = "Minimap";

        private const string General = "Minimap";
        private const string Layout = "Minimap layout";
        private const string Icons = "Minimap icons";
        private const string BigMap = "Big map";
        private const string Arrows = "Off-screen arrows";

        // ---- General -------------------------------------------------------------------

        public static readonly ToggleSetting Enabled = new ToggleSetting("Enabled", General, "Show minimap", true,
            "Shows the minimap during runs. The minimap key toggles this too.");

        public static readonly ChoiceSetting Shape = new ChoiceSetting("Shape", General, "Shape",
            new[] { "Circle", "Square" }, 0);

        public static readonly ChoiceSetting Orientation = new ChoiceSetting("Orientation", General, "Orientation",
            new[] { "Match camera", "Rotate with player", "Fixed" }, 0,
            "Match camera: up on the minimap is up on screen. Rotate with player: your heading is always up. Fixed: the world never rotates.");

        public static readonly SliderSetting Range = new SliderSetting("Range", General, "Range", 20f, 160f, 60f, 5f, false,
            "How far the minimap reaches. The zoom keys change this too.");

        public static readonly ChoiceSetting Detail = new ChoiceSetting("Detail", General, "Map detail",
            new[] { "Icons only", "Explored area", "Explored area and terrain" }, 2,
            "Explored area remembers where you have been this stage. Terrain also draws walls and obstacles.");

        public static readonly ToggleSetting HideInMenus = new ToggleSetting("HideInMenus", General, "Hide in menus", true,
            "Hides the minimap while paused, choosing upgrades, or in a shop.");

        // ---- Layout --------------------------------------------------------------------

        public static readonly ChoiceSetting Corner = new ChoiceSetting("Corner", Layout, "Position",
            new[] { "Top right", "Top left", "Bottom right", "Bottom left" }, 0);

        public static readonly SliderSetting Size = new SliderSetting("Size", Layout, "Size", 120f, 480f, 240f, 10f, false,
            "Minimap size in pixels at 1080p. Scales with resolution.");

        public static readonly SliderSetting OffsetX = new SliderSetting("OffsetX", Layout, "Horizontal margin", 0f, 800f, 24f, 4f, false,
            "Distance from the left or right screen edge. Raise it if the minimap covers HUD elements.");

        public static readonly SliderSetting OffsetY = new SliderSetting("OffsetY", Layout, "Vertical margin", 0f, 800f, 24f, 4f, false,
            "Distance from the top or bottom screen edge.");

        public static readonly SliderSetting Opacity = new SliderSetting("Opacity", Layout, "Opacity", 0.2f, 1f, 0.9f, 0.05f, true);

        public static readonly SliderSetting IconScale = new SliderSetting("IconScale", Layout, "Icon size", 0.5f, 2f, 1f, 0.1f, true);

        // ---- Icons ---------------------------------------------------------------------

        public static readonly ToggleSetting ShowChests = new ToggleSetting("ShowChests", Icons, "Chests", true);

        public static readonly ToggleSetting ShowShrines = new ToggleSetting("ShowShrines", Icons, "Shrines", true);

        public static readonly ToggleSetting ShowUsedShrines = new ToggleSetting("ShowUsedShrines", Icons, "Used shrines (dimmed)", true,
            "Keeps already-used shrines on the map, greyed out, so you know where you've been.");

        public static readonly ToggleSetting ShowChallenges = new ToggleSetting("ShowChallenges", Icons, "Challenge shrines", true);

        public static readonly ToggleSetting ShowObjectives = new ToggleSetting("ShowObjectives", Icons, "Objectives and altars", true);

        public static readonly ToggleSetting ShowBosses = new ToggleSetting("ShowBosses", Icons, "Bosses", true);

        public static readonly ToggleSetting ShowElites = new ToggleSetting("ShowElites", Icons, "Elites", true);

        public static readonly ToggleSetting ShowPickups = new ToggleSetting("ShowPickups", Icons, "Magnets, potions and shards", true);

        public static readonly ToggleSetting ShowFood = new ToggleSetting("ShowFood", Icons, "Food", false);

        public static readonly ToggleSetting ShowBreakables = new ToggleSetting("ShowBreakables", Icons, "Breakables", true,
            "Crates and gold cacti you can break for loot.");

        public static readonly ToggleSetting ShowEnemies = new ToggleSetting("ShowEnemies", Icons, "Enemies", true,
            "Every regular enemy as a red dot. Hordes merge into a brighter cloud. Drawn as one image, so it's cheap even with huge hordes.");

        public static readonly ToggleSetting DistanceRings = new ToggleSetting("DistanceRings", Icons, "Distance rings", true,
            "Labelled rings around you at round distances, so you can tell how far things are.");

        public static readonly ToggleSetting PinToEdge = new ToggleSetting("PinToEdge", Icons, "Pin distant icons to the edge", true,
            "Important icons outside the minimap's range stay on its rim, pointing the way.");

        public static readonly ToggleSetting EdgeDistance = new ToggleSetting("EdgeDistance", Icons, "Distance on pinned icons", true,
            "Shows the distance next to pinned bosses, chests and objectives.");

        // ---- Big map -------------------------------------------------------------------

        public static readonly SliderSetting BigRange = new SliderSetting("BigRange", BigMap, "Big map range", 60f, 400f, 180f, 10f);

        public static readonly SliderSetting BigOpacity = new SliderSetting("BigOpacity", BigMap, "Big map opacity", 0.3f, 1f, 0.92f, 0.05f, true);

        public static readonly ToggleSetting BigLegend = new ToggleSetting("BigLegend", BigMap, "Show legend", true,
            "Lists what's on the map, with counts, under the big map.");

        // ---- Native off-screen arrows -------------------------------------------------

        public static readonly ToggleSetting ArrowBosses = new ToggleSetting("ArrowBosses", Arrows, "Bosses", true,
            "Adds the game's edge-of-screen arrow for bosses it doesn't already point at.");

        public static readonly ToggleSetting ArrowElites = new ToggleSetting("ArrowElites", Arrows, "Elites", false);

        public static readonly ToggleSetting ArrowShrines = new ToggleSetting("ArrowShrines", Arrows, "All unused shrines", false,
            "The game sells closest-shrine tracking as a Soul Shop upgrade. Turning this on gives it to you for free.");

        public static readonly ToggleSetting ArrowChallenges = new ToggleSetting("ArrowChallenges", Arrows, "Challenge shrines", false);

        private static readonly Setting[] All =
        {
            Enabled, Shape, Orientation, Range, Detail, HideInMenus,
            Corner, Size, OffsetX, OffsetY, Opacity, IconScale,
            ShowChests, ShowShrines, ShowUsedShrines, ShowChallenges, ShowObjectives, ShowBosses, ShowElites, ShowPickups, ShowFood, ShowBreakables, ShowEnemies, DistanceRings, PinToEdge, EdgeDistance,
            BigRange, BigOpacity, BigLegend,
            ArrowBosses, ArrowElites, ArrowShrines, ArrowChallenges,
        };

        public static void Register()
        {
            int added = 0;
            foreach (Setting setting in All)
            {
                if (ModOption.AddModOption(setting.Build(), setting.Category, Tab) != null)
                {
                    added++;
                }
            }
            Log.Info("Registered " + added + "/" + All.Length + " options.");
        }

        /// <summary>
        /// Makes sure every option has a value in OptionData. The game seeds defaults for
        /// modded options only if they were registered before it built OptionData, and the
        /// options screen shows 0/off for a missing key, which would be misleading.
        /// </summary>
        public static void EnsureDefaults()
        {
            OptionData data = GameData.OptionData;
            if (data == null)
            {
                return;
            }
            foreach (Setting setting in All)
            {
                if (!data.HasValue(setting.Key))
                {
                    setting.WriteDefault(data);
                }
            }
        }

        public static void Save()
        {
            GameData.OptionData?.SaveOptions();
        }
    }

    /// <summary>A per-frame copy of the settings, so the renderer reads plain fields.</summary>
    internal sealed class SettingsSnapshot
    {
        public bool Enabled;
        public MapShape Shape;
        public MapOrientation Orientation;
        public float Range;
        public MapDetail Detail;
        public bool HideInMenus;
        public MapCorner Corner;
        public float Size;
        public float OffsetX;
        public float OffsetY;
        public float Opacity;
        public float IconScale;
        public bool ShowChests;
        public bool ShowShrines;
        public bool ShowUsedShrines;
        public bool ShowChallenges;
        public bool ShowObjectives;
        public bool ShowBosses;
        public bool ShowElites;
        public bool ShowPickups;
        public bool ShowFood;
        public bool ShowBreakables;
        public bool ShowEnemies;
        public bool DistanceRings;
        public bool PinToEdge;
        public bool EdgeDistance;
        public float BigRange;
        public float BigOpacity;
        public bool BigLegend;
        public bool ArrowBosses;
        public bool ArrowElites;
        public bool ArrowShrines;
        public bool ArrowChallenges;

        public void Read()
        {
            Enabled = MinimapSettings.Enabled.Value;
            Shape = (MapShape)MinimapSettings.Shape.Value;
            Orientation = (MapOrientation)MinimapSettings.Orientation.Value;
            Range = MinimapSettings.Range.Value;
            Detail = (MapDetail)MinimapSettings.Detail.Value;
            HideInMenus = MinimapSettings.HideInMenus.Value;
            Corner = (MapCorner)MinimapSettings.Corner.Value;
            Size = MinimapSettings.Size.Value;
            OffsetX = MinimapSettings.OffsetX.Value;
            OffsetY = MinimapSettings.OffsetY.Value;
            Opacity = MinimapSettings.Opacity.Value;
            IconScale = MinimapSettings.IconScale.Value;
            ShowChests = MinimapSettings.ShowChests.Value;
            ShowShrines = MinimapSettings.ShowShrines.Value;
            ShowUsedShrines = MinimapSettings.ShowUsedShrines.Value;
            ShowChallenges = MinimapSettings.ShowChallenges.Value;
            ShowObjectives = MinimapSettings.ShowObjectives.Value;
            ShowBosses = MinimapSettings.ShowBosses.Value;
            ShowElites = MinimapSettings.ShowElites.Value;
            ShowPickups = MinimapSettings.ShowPickups.Value;
            ShowFood = MinimapSettings.ShowFood.Value;
            ShowBreakables = MinimapSettings.ShowBreakables.Value;
            ShowEnemies = MinimapSettings.ShowEnemies.Value;
            DistanceRings = MinimapSettings.DistanceRings.Value;
            PinToEdge = MinimapSettings.PinToEdge.Value;
            EdgeDistance = MinimapSettings.EdgeDistance.Value;
            BigRange = MinimapSettings.BigRange.Value;
            BigOpacity = MinimapSettings.BigOpacity.Value;
            BigLegend = MinimapSettings.BigLegend.Value;
            ArrowBosses = MinimapSettings.ArrowBosses.Value;
            ArrowElites = MinimapSettings.ArrowElites.Value;
            ArrowShrines = MinimapSettings.ArrowShrines.Value;
            ArrowChallenges = MinimapSettings.ArrowChallenges.Value;
        }

        public bool Shows(PoiKind kind, bool used)
        {
            switch (kind)
            {
                case PoiKind.Chest:
                case PoiKind.BossChest:
                    return ShowChests;
                case PoiKind.Shrine:
                    return ShowShrines && (!used || ShowUsedShrines);
                case PoiKind.Challenge:
                    return ShowChallenges && !used;
                case PoiKind.Altar:
                case PoiKind.Objective:
                    return ShowObjectives && !used;
                case PoiKind.Boss:
                    return ShowBosses;
                case PoiKind.Elite:
                    return ShowElites;
                case PoiKind.Magnet:
                case PoiKind.Potion:
                case PoiKind.Shard:
                    return ShowPickups;
                case PoiKind.Food:
                    return ShowFood;
                case PoiKind.Breakable:
                    return ShowBreakables;
                default:
                    return false;
            }
        }

        public bool WantsArrow(PoiKind kind, bool used)
        {
            if (used)
            {
                return false;
            }
            switch (kind)
            {
                case PoiKind.Boss:
                    return ArrowBosses;
                case PoiKind.Elite:
                    return ArrowElites;
                case PoiKind.Shrine:
                    return ArrowShrines;
                case PoiKind.Challenge:
                    return ArrowChallenges;
                default:
                    return false;
            }
        }
    }
}
