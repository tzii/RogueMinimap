using System;
using System.Collections.Generic;
using RogueGenesia.Actors.Survival;
using RogueGenesia.GameManager;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// Draws every regular enemy as a soft red dot into one small texture. A lone enemy is a
    /// dot; a horde merges into a brighter cloud. There's one UI element no matter how many
    /// enemies there are, and the texture is redrawn only a few times a second, so this
    /// stays cheap with a thousand monsters on screen.
    /// </summary>
    internal sealed class EnemyRadar
    {
        private const float Interval = 0.14f;
        // Texture sizes, picked so one texel stays around a world unit: a corner minimap
        // uses the smallest, the big map the largest. Only the area holding enemies is
        // processed, so a big texture doesn't cost much more.
        private static readonly int[] Sizes = { 128, 256, 512 };
        private const float WorldPerTexel = 1.1f;

        // 3x3 splat kernel: one enemy reads as a dot a few pixels wide.
        private const float KernelCenter = 1f;
        private const float KernelEdge = 0.35f;
        private const float KernelCorner = 0.12f;

        private static readonly Color32 Sparse = new Color32(236, 62, 52, 255);
        private static readonly Color32 Dense = new Color32(255, 178, 84, 255);

        private sealed class Buffer
        {
            public int Size;
            public Texture2D Texture;
            public Color32[] Pixels;
            public float[] Density;
            // Texels touched by the last draw (inclusive), so clearing skips empty space.
            public int MinX, MinY, MaxX, MaxY;
        }

        private readonly Buffer[] _buffers = { new Buffer { Size = 128 }, new Buffer { Size = 256 }, new Buffer { Size = 512 } };
        private Buffer _current;

        private Buffer _building;
        private float _originX;
        private float _originY;
        private float _invTexel;
        private int _count;
        private float _next;

        public Texture2D Texture => _current?.Texture;

        /// <summary>World-space (x, z) center of the rendered texture.</summary>
        public Vector2 TextureCenter { get; private set; }

        /// <summary>World-space side length covered by the rendered texture.</summary>
        public float TextureWorldSize { get; private set; }

        public bool HasTexture => _current != null && _current.Texture != null && TextureWorldSize > 0f;

        /// <summary>Enemies drawn in the last update.</summary>
        public int Count { get; private set; }

        public void Reset()
        {
            TextureWorldSize = 0f;
            Count = 0;
            _next = 0f;
        }

        public void Destroy()
        {
            foreach (Buffer b in _buffers)
            {
                if (b.Texture != null)
                {
                    UnityEngine.Object.Destroy(b.Texture);
                    b.Texture = null;
                }
            }
            _current = null;
            Reset();
        }

        /// <summary>Redraws from the game's live monster list, at most a few times a second.</summary>
        public void Render(Vector2 center, float halfExtent, float now)
        {
            // Redraw early only if the map now reaches past the last image (zooming out).
            if (now < _next && halfExtent * 2f <= TextureWorldSize * 1.001f)
            {
                return;
            }
            _next = now + Interval;

            Begin(center, halfExtent);
            if (EnemyManager.instance != null)
            {
                List<Monster> monsters = EnemyManager.GetMonsters;
                if (monsters != null)
                {
                    for (int i = 0; i < monsters.Count; i++)
                    {
                        Monster m = monsters[i];
                        if (m == null || m.IsDead)
                        {
                            continue;
                        }
                        Transform t = m.EntityTransform;
                        if (t == null)
                        {
                            continue;
                        }
                        Vector3 p = t.position;
                        Add(p.x, p.z);
                    }
                }
            }
            End();
        }

        // ---- Splatting (also used directly by the self-test) ---------------------------

        public void Begin(Vector2 center, float halfExtent)
        {
            Buffer b = _buffers[_buffers.Length - 1];
            foreach (Buffer candidate in _buffers)
            {
                if (candidate.Size * WorldPerTexel >= halfExtent * 2f)
                {
                    b = candidate;
                    break;
                }
            }
            Ensure(b);

            // Clear what the previous draw into this buffer touched.
            for (int y = b.MinY; y <= b.MaxY; y++)
            {
                int row = y * b.Size;
                Array.Clear(b.Density, row + b.MinX, b.MaxX - b.MinX + 1);
                Array.Clear(b.Pixels, row + b.MinX, b.MaxX - b.MinX + 1);
            }
            b.MinX = b.MinY = int.MaxValue;
            b.MaxX = b.MaxY = int.MinValue;

            _building = b;
            _originX = center.x - halfExtent;
            _originY = center.y - halfExtent;
            _invTexel = b.Size / (halfExtent * 2f);
            _count = 0;
            TextureCenter = center;
            TextureWorldSize = halfExtent * 2f;
        }

        public void Add(float x, float z)
        {
            Buffer b = _building;
            int size = b.Size;
            int ix = (int)((x - _originX) * _invTexel);
            int iy = (int)((z - _originY) * _invTexel);
            // Keep a one-texel empty border so clamped sampling doesn't smear the edge.
            if (ix < 2 || iy < 2 || ix > size - 3 || iy > size - 3)
            {
                return;
            }
            float[] d = b.Density;
            int i = iy * size + ix;
            d[i] += KernelCenter;
            d[i - 1] += KernelEdge;
            d[i + 1] += KernelEdge;
            d[i - size] += KernelEdge;
            d[i + size] += KernelEdge;
            d[i - size - 1] += KernelCorner;
            d[i - size + 1] += KernelCorner;
            d[i + size - 1] += KernelCorner;
            d[i + size + 1] += KernelCorner;
            if (ix - 1 < b.MinX) b.MinX = ix - 1;
            if (ix + 1 > b.MaxX) b.MaxX = ix + 1;
            if (iy - 1 < b.MinY) b.MinY = iy - 1;
            if (iy + 1 > b.MaxY) b.MaxY = iy + 1;
            _count++;
        }

        public void End()
        {
            Buffer b = _building;
            _building = null;
            float[] d = b.Density;
            Color32[] px = b.Pixels;
            for (int y = b.MinY; y <= b.MaxY; y++)
            {
                int row = y * b.Size;
                for (int i = row + b.MinX, end = row + b.MaxX; i <= end; i++)
                {
                    float v = d[i];
                    if (v <= 0.01f)
                    {
                        continue;
                    }
                    // Alpha saturates fast so single enemies are visible; color warms with density.
                    float a = 1f - Mathf.Exp(-v * 1.7f);
                    float heat = Mathf.Clamp01((v - 1.6f) * 0.22f);
                    Color32 c = Color32.Lerp(Sparse, Dense, heat);
                    c.a = (byte)(a * 230f);
                    px[i] = c;
                }
            }
            b.Texture.SetPixels32(px);
            b.Texture.Apply(false, false);
            _current = b;
            Count = _count;
        }

        private static void Ensure(Buffer b)
        {
            if (b.Texture != null)
            {
                return;
            }
            b.Texture = new Texture2D(b.Size, b.Size, TextureFormat.RGBA32, false, false)
            {
                name = "RogueMinimap_Enemies",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            b.Pixels = new Color32[b.Size * b.Size];
            b.Density = new float[b.Size * b.Size];
            b.MinX = b.MinY = 0;
            b.MaxX = b.MaxY = -1;
        }
    }
}
