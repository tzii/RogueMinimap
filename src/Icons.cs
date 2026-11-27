using System.Collections.Generic;
using RogueGenesia.Actors.Survival;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// Icon look per kind. Uses the game's own map sprites where they exist
    /// (the same ones its off-screen arrows use) and falls back to generated shapes.
    /// </summary>
    internal static class Icons
    {
        private static readonly Dictionary<string, Sprite> GameSprites = new Dictionary<string, Sprite>();

        public static Sprite LoadGameSprite(string path)
        {
            if (GameSprites.TryGetValue(path, out Sprite cached))
            {
                return cached;
            }
            Sprite sprite = null;
            try
            {
                sprite = Resources.Load<Sprite>(path);
            }
            catch
            {
                // Missing or renamed resource: fall back to a generated icon.
            }
            GameSprites[path] = sprite;
            return sprite;
        }

        public static void ClearCache()
        {
            GameSprites.Clear();
        }

        public static Sprite For(PoiKind kind, out bool gameSprite)
        {
            Sprite sprite = null;
            switch (kind)
            {
                case PoiKind.Chest:
                case PoiKind.BossChest:
                    sprite = LoadGameSprite("Textures/Map/GoldChest");
                    break;
                case PoiKind.Boss:
                    sprite = LoadGameSprite("Textures/Map/Boss");
                    break;
                case PoiKind.Elite:
                    sprite = LoadGameSprite("Textures/Map/Elite");
                    break;
                case PoiKind.Altar:
                    sprite = LoadGameSprite("Textures/Map/Altar");
                    break;
                case PoiKind.Challenge:
                    sprite = LoadGameSprite("Textures/Map/Combat");
                    break;
            }

            gameSprite = sprite != null;
            return gameSprite ? sprite : Fallback(kind);
        }

        public static Sprite ForShrine(ShrineEntity.EGodBlessing blessing, out bool gameSprite)
        {
            Sprite sprite = LoadGameSprite("UI/Buff/Shrine/" + blessing);
            gameSprite = sprite != null;
            return gameSprite ? sprite : Fallback(PoiKind.Shrine);
        }

        public static Sprite Fallback(PoiKind kind)
        {
            switch (kind)
            {
                case PoiKind.Food:
                case PoiKind.Shrine:
                case PoiKind.Altar:
                    return SpriteFactory.Dot;
                case PoiKind.Magnet:
                case PoiKind.Potion:
                case PoiKind.Shard:
                case PoiKind.Chest:
                case PoiKind.BossChest:
                case PoiKind.Challenge:
                    return SpriteFactory.Diamond;
                case PoiKind.Breakable:
                    return SpriteFactory.Box;
                case PoiKind.Objective:
                    return SpriteFactory.Star;
                case PoiKind.Boss:
                case PoiKind.Elite:
                    return SpriteFactory.Skull;
                default:
                    return SpriteFactory.Dot;
            }
        }

        /// <summary>Game sprites are already colored; generated ones get the kind color.</summary>
        public static Color TintFor(PoiKind kind, bool gameSprite)
        {
            if (kind == PoiKind.Challenge)
            {
                // The game's "Combat" map sprite is a grey skull that reads as a dimmed
                // elite; tint it orange so challenge shrines stand apart.
                return new Color(1f, 0.6f, 0.32f, 1f);
            }
            return gameSprite ? Color.white : ColorOf(kind);
        }

        /// <summary>Gold cacti are breakables that drop gold.</summary>
        public static readonly Color GoldBreakableColor = new Color32(255, 212, 84, 255);

        public static Color ColorOf(PoiKind kind)
        {
            switch (kind)
            {
                case PoiKind.Breakable: return new Color32(196, 138, 84, 255);
                case PoiKind.Food: return new Color32(122, 214, 120, 255);
                case PoiKind.Magnet: return new Color32(255, 96, 120, 255);
                case PoiKind.Potion: return new Color32(186, 120, 255, 255);
                case PoiKind.Shard: return new Color32(104, 228, 255, 255);
                case PoiKind.Chest: return new Color32(255, 204, 72, 255);
                case PoiKind.BossChest: return new Color32(255, 140, 220, 255);
                case PoiKind.Shrine: return new Color32(132, 200, 255, 255);
                case PoiKind.Challenge: return new Color32(255, 128, 72, 255);
                case PoiKind.Altar: return new Color32(196, 140, 255, 255);
                case PoiKind.Objective: return new Color32(255, 232, 96, 255);
                case PoiKind.Elite: return new Color32(255, 156, 64, 255);
                case PoiKind.Boss: return new Color32(255, 64, 64, 255);
                default: return Color.white;
            }
        }

        /// <summary>Glow color behind important icons, or clear for none.</summary>
        public static Color GlowOf(PoiKind kind)
        {
            switch (kind)
            {
                case PoiKind.Boss: return new Color(1f, 0.15f, 0.12f, 0.75f);
                case PoiKind.BossChest: return new Color(0.95f, 0.35f, 1f, 0.7f);
                case PoiKind.Objective: return new Color(1f, 0.85f, 0.25f, 0.6f);
                case PoiKind.Altar: return new Color(0.7f, 0.45f, 1f, 0.45f);
                // Shrine statues are thin sprites; a soft halo makes them easy to spot.
                case PoiKind.Shrine: return new Color(0.55f, 0.85f, 1f, 0.3f);
                case PoiKind.Challenge: return new Color(1f, 0.45f, 0.15f, 0.3f);
                default: return Color.clear;
            }
        }

        /// <summary>Base icon size in pixels, for a 240px minimap at icon scale 1.</summary>
        public static float SizeOf(PoiKind kind)
        {
            switch (kind)
            {
                case PoiKind.Breakable: return 8f;
                case PoiKind.Food: return 8f;
                case PoiKind.Magnet:
                case PoiKind.Potion:
                case PoiKind.Shard: return 11f;
                case PoiKind.Chest: return 20f;
                case PoiKind.BossChest: return 24f;
                case PoiKind.Shrine: return 23f;
                case PoiKind.Challenge: return 20f;
                case PoiKind.Altar: return 21f;
                case PoiKind.Objective: return 20f;
                case PoiKind.Elite: return 18f;
                case PoiKind.Boss: return 28f;
                default: return 14f;
            }
        }

        /// <summary>Draw layer: higher draws on top.</summary>
        public static int LayerOf(PoiKind kind)
        {
            switch (kind)
            {
                case PoiKind.Breakable:
                case PoiKind.Food:
                case PoiKind.Magnet:
                case PoiKind.Potion:
                case PoiKind.Shard:
                    return 0;
                case PoiKind.Elite:
                    return 2;
                case PoiKind.Boss:
                    return 3;
                default:
                    return 1;
            }
        }

        public const int LayerCount = 4;

        /// <summary>Whether an out-of-range icon of this kind stays pinned to the rim.</summary>
        public static bool PinsToEdge(PoiKind kind)
        {
            return LayerOf(kind) > 0;
        }

        /// <summary>Whether a pinned icon of this kind shows its distance.</summary>
        public static bool ShowsDistance(PoiKind kind)
        {
            switch (kind)
            {
                case PoiKind.Boss:
                case PoiKind.Chest:
                case PoiKind.BossChest:
                case PoiKind.Objective:
                case PoiKind.Altar:
                    return true;
                default:
                    return false;
            }
        }

        public static bool Pulses(PoiKind kind)
        {
            return kind == PoiKind.Boss || kind == PoiKind.Objective || kind == PoiKind.BossChest;
        }
    }
}
