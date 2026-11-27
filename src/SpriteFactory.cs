using System;
using System.Collections.Generic;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// Builds every UI shape the minimap needs at startup from signed-distance functions,
    /// so the mod ships no image assets and every edge is anti-aliased at any size.
    /// Sprites are white (or white with a dark outline) and get tinted by Image.color.
    /// </summary>
    internal static class SpriteFactory
    {
        public static Sprite Disc { get; private set; }
        public static Sprite Ring { get; private set; }
        public static Sprite ThinRing { get; private set; }
        public static Sprite SoftDisc { get; private set; }
        public static Sprite RoundedSquare { get; private set; }
        public static Sprite RoundedSquareFrame { get; private set; }
        public static Sprite SoftSquare { get; private set; }
        public static Sprite Glow { get; private set; }
        public static Sprite PlayerArrow { get; private set; }
        public static Sprite Diamond { get; private set; }
        public static Sprite Dot { get; private set; }
        public static Sprite Star { get; private set; }
        public static Sprite Skull { get; private set; }
        public static Sprite Square { get; private set; }
        public static Sprite Box { get; private set; }

        private static readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
        private static readonly Dictionary<int, Sprite> Rings = new Dictionary<int, Sprite>();

        /// <summary>Normalized radius of the line in a <see cref="DistanceRing"/> sprite.</summary>
        public const float DistanceRingRadius = 0.96f;

        public static bool Built => Disc != null;

        public static void Build()
        {
            if (Built)
            {
                return;
            }

            // The frame ring (0.93..0.98) fully covers the mask disc's stencil edge (0.975),
            // hiding the hard edge a UI Mask produces.
            Disc = Shape(256, p => Circle(p, 0.975f));
            Ring = Shape(256, p => Mathf.Abs(Circle(p, 0.955f)) - 0.025f);
            ThinRing = Shape(256, p => Mathf.Abs(Circle(p, 0.5f)) - 0.006f);
            SoftDisc = Soft(128, p => Circle(p, 0.62f), 0.36f);

            // 9-sliced rounded squares keep a constant corner radius and border width at any size.
            RoundedSquare = Sliced(64, 18, p => RoundBox(p, 0.97f, 0.5f));
            RoundedSquareFrame = Sliced(64, 18, p => Mathf.Abs(RoundBox(p, 0.94f, 0.47f)) - 0.05f);
            SoftSquare = SlicedSoft(64, 24, p => RoundBox(p, 0.62f, 0.3f), 0.36f);

            Glow = Soft(64, p => Circle(p, 0.15f), 0.85f);
            Square = Shape(8, p => -1f);

            Color32 fill = new Color32(255, 255, 255, 255);
            Color32 outline = new Color32(12, 14, 20, 255);

            PlayerArrow = Outlined(96, p => Polygon(p, ArrowPoints), 0.11f, fill, outline);
            Diamond = Outlined(48, p => (Mathf.Abs(p.x) + Mathf.Abs(p.y) - 0.72f) * 0.7071f, 0.16f, fill, outline);
            Dot = Outlined(48, p => Circle(p, 0.55f), 0.18f, fill, outline);
            Star = Outlined(96, p => Polygon(p, StarPoints), 0.1f, fill, outline);
            Skull = Outlined(96, SkullShape, 0.1f, fill, outline);
            Box = Outlined(48, p => RoundBox(p, 0.5f, 0.12f), 0.2f, fill, outline);

            // Build every ring size now, so opening the big map never hitches.
            for (int bucket = 4; bucket <= 9; bucket++)
            {
                DistanceRing(1 << bucket);
            }
        }

        /// <summary>
        /// A thin circle whose line stays about 1.3px wide when drawn at a radius near
        /// <paramref name="radiusPx"/>. A sprite's line scales with the sprite, so rings of
        /// very different sizes need their own; sizes are bucketed by powers of two.
        /// </summary>
        public static Sprite DistanceRing(float radiusPx)
        {
            int bucket = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(8f, radiusPx), 2f)), 4, 9);
            if (Rings.TryGetValue(bucket, out Sprite cached) && cached != null)
            {
                return cached;
            }
            float nominal = 1 << bucket;
            int size = Mathf.Clamp(Mathf.CeilToInt(nominal * 2f / DistanceRingRadius) + 4, 32, 1024);
            float halfWidth = 0.65f / (size * 0.5f);
            Sprite sprite = Shape(size, p => Mathf.Abs(Circle(p, DistanceRingRadius)) - halfWidth);
            Rings[bucket] = sprite;
            return sprite;
        }

        public static void Destroy()
        {
            foreach (UnityEngine.Object obj in Owned)
            {
                if (obj != null)
                {
                    UnityEngine.Object.Destroy(obj);
                }
            }
            Owned.Clear();
            Rings.Clear();
            Disc = null;
        }

        // ---- Shapes (signed distance, in normalized [-1, 1] space; negative = inside) ----

        private static readonly Vector2[] ArrowPoints =
        {
            new Vector2(0f, 0.86f),
            new Vector2(0.6f, -0.72f),
            new Vector2(0f, -0.36f),
            new Vector2(-0.6f, -0.72f),
        };

        private static readonly Vector2[] StarPoints = MakeStar(5, 0.82f, 0.36f);

        private static Vector2[] MakeStar(int points, float outer, float inner)
        {
            Vector2[] result = new Vector2[points * 2];
            for (int i = 0; i < result.Length; i++)
            {
                float angle = Mathf.PI * 0.5f + i * Mathf.PI / points;
                float r = (i % 2 == 0) ? outer : inner;
                result[i] = new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r - 0.04f);
            }
            return result;
        }

        private static float Circle(Vector2 p, float radius) => p.magnitude - radius;

        private static float RoundBox(Vector2 p, float halfSize, float radius)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - new Vector2(halfSize - radius, halfSize - radius);
            Vector2 outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
            return outside.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
        }

        // Exact signed distance to a simple polygon (Inigo Quilez).
        private static float Polygon(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y;
                bool c2 = p.y < v[j].y;
                bool c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3))
                {
                    s = -s;
                }
            }
            return s * Mathf.Sqrt(d);
        }

        private static float SkullShape(Vector2 p)
        {
            // Cranium + jaw, minus two eye sockets: readable at 16px.
            float cranium = Circle(p - new Vector2(0f, 0.12f), 0.62f);
            float jaw = RoundBox((p - new Vector2(0f, -0.5f)) * new Vector2(1.6f, 2.6f), 0.62f, 0.25f) / 2.6f;
            float head = Mathf.Min(cranium, jaw);
            float eyeL = Circle(p - new Vector2(-0.24f, 0.06f), 0.17f);
            float eyeR = Circle(p - new Vector2(0.24f, 0.06f), 0.17f);
            return Mathf.Max(head, -Mathf.Min(eyeL, eyeR));
        }

        // ---- Rasterizers ---------------------------------------------------------------

        private static Texture2D NewTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = "RogueMinimap_Shape",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            Owned.Add(tex);
            return tex;
        }

        private static Vector2 PixelToNormalized(int x, int y, int size)
        {
            return new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
        }

        private static float Coverage(float distance, int size)
        {
            // distance is in normalized units; one pixel = 2/size of them.
            return Mathf.Clamp01(0.5f - distance * size * 0.5f);
        }

        private static Color32[] Rasterize(int size, Func<Vector2, float> sdf)
        {
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte a = (byte)(Coverage(sdf(PixelToNormalized(x, y, size)), size) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            return pixels;
        }

        private static Color32[] RasterizeSoft(int size, Func<Vector2, float> sdf, float falloff)
        {
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = sdf(PixelToNormalized(x, y, size));
                    float t = Mathf.Clamp01(1f - d / falloff);
                    t = t * t * (3f - 2f * t);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(t * 255f));
                }
            }
            return pixels;
        }

        private static Sprite Finish(Texture2D tex, Color32[] pixels, Vector4 border)
        {
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            sprite.name = "RogueMinimap_Sprite";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            Owned.Add(sprite);
            return sprite;
        }

        private static Sprite Shape(int size, Func<Vector2, float> sdf)
        {
            Texture2D tex = NewTexture(size);
            return Finish(tex, Rasterize(size, sdf), Vector4.zero);
        }

        private static Sprite Soft(int size, Func<Vector2, float> sdf, float falloff)
        {
            Texture2D tex = NewTexture(size);
            return Finish(tex, RasterizeSoft(size, sdf, falloff), Vector4.zero);
        }

        private static Sprite Sliced(int size, int border, Func<Vector2, float> sdf)
        {
            Texture2D tex = NewTexture(size);
            return Finish(tex, Rasterize(size, sdf), new Vector4(border, border, border, border));
        }

        private static Sprite SlicedSoft(int size, int border, Func<Vector2, float> sdf, float falloff)
        {
            Texture2D tex = NewTexture(size);
            return Finish(tex, RasterizeSoft(size, sdf, falloff), new Vector4(border, border, border, border));
        }

        private static Sprite Outlined(int size, Func<Vector2, float> sdf, float outlineWidth, Color32 fill, Color32 outline)
        {
            Texture2D tex = NewTexture(size);
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = sdf(PixelToNormalized(x, y, size));
                    float inner = Coverage(d, size);
                    float outer = Coverage(d - outlineWidth, size);
                    Color32 c = Color32.Lerp(outline, fill, inner);
                    c.a = (byte)(outer * 255f);
                    pixels[y * size + x] = c;
                }
            }
            return Finish(tex, pixels, Vector4.zero);
        }
    }
}
