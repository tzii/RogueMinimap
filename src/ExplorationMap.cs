using System;
using System.Collections.Generic;
using RogueGenesia.GameManager;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// Remembers which ground the player has seen this stage, and which of it is blocked
    /// by terrain, on a sparse grid. Terrain comes from the game's own 2D collision proxies
    /// (EnemyManager.BlockColliders), sampled once per cell as it is revealed.
    /// Renders the area around a point into a small texture for the minimap.
    /// </summary>
    internal sealed class ExplorationMap
    {
        public const float CellSize = 1.5f;
        private const int ChunkBits = 5;
        private const int ChunkSize = 1 << ChunkBits;
        private const int ChunkMask = ChunkSize - 1;
        private const int MaxTextureSize = 256;
        private const int SampleBudgetPerFrame = 220;
        private const float RenderInterval = 0.2f;

        private const byte Unknown = 0;
        private const byte Free = 1;
        private const byte Blocked = 2;
        private const byte FreeUnsampled = 3;

        private readonly Dictionary<long, byte[]> _chunks = new Dictionary<long, byte[]>();
        private long _cachedChunkKey = long.MinValue;
        private byte[] _cachedChunk;

        // Reveal bookkeeping
        private Vector2 _lastRevealCenter = new Vector2(float.MaxValue, float.MaxValue);
        private float _lastRevealRadius;
        private bool _revealPending;
        private bool _sampleTerrain;

        // Terrain collider lookup
        private readonly HashSet<Collider2D> _blockers = new HashSet<Collider2D>();
        private readonly List<Collider2D> _hits = new List<Collider2D>(8);
        private ContactFilter2D _filter;
        private int _blockerCount = -1;
        private int _sourceCount = -1;
        private float _nextBlockerRefresh;

        // Rendering
        private Texture2D _texture;
        private Color32[] _pixels;
        private byte[] _states;
        private byte[] _cellBuffer;
        private float[] _exploredField;
        private float[] _blockedField;
        private int _textureSize;
        private int _originX = int.MinValue;
        private int _originY = int.MinValue;
        private float _pixelWorld;
        private bool _dirty = true;
        private bool _renderedTerrain;
        private float _nextRender;

        public Texture2D Texture => _texture;

        /// <summary>World-space (x, z) center of the rendered texture.</summary>
        public Vector2 TextureCenter { get; private set; }

        /// <summary>World-space side length covered by the rendered texture.</summary>
        public float TextureWorldSize { get; private set; }

        public bool HasTexture => _texture != null && TextureWorldSize > 0f;

        private static readonly Color32 ColorUnknown = new Color32(0, 0, 0, 0);
        private static readonly Color32 ColorFree = new Color32(44, 59, 80, 235);
        private static readonly Color32 ColorWall = new Color32(108, 124, 150, 250);
        private static readonly Color32 ColorBlocked = new Color32(13, 17, 25, 245);

        public void Reset()
        {
            _chunks.Clear();
            _cachedChunkKey = long.MinValue;
            _cachedChunk = null;
            _lastRevealCenter = new Vector2(float.MaxValue, float.MaxValue);
            _revealPending = false;
            _blockers.Clear();
            _blockerCount = -1;
            _sourceCount = -1;
            _originX = int.MinValue;
            _dirty = true;
        }

        public void Destroy()
        {
            if (_texture != null)
            {
                UnityEngine.Object.Destroy(_texture);
                _texture = null;
            }
        }

        /// <summary>Re-checks terrain under every revealed cell near the player (new terrain streamed in).</summary>
        public void RequestResample(Vector2 center, float radius)
        {
            ForEachCellInDisc(center, radius, (cx, cy) =>
            {
                if (Get(cx, cy) == Free)
                {
                    Set(cx, cy, FreeUnsampled);
                }
            });
            _revealPending = true;
        }

        // ---- Revealing ------------------------------------------------------------------

        public void Reveal(Vector2 center, float radius, bool sampleTerrain, float now)
        {
            if (sampleTerrain != _sampleTerrain)
            {
                _sampleTerrain = sampleTerrain;
                _revealPending = true;
            }

            bool moved = (center - _lastRevealCenter).sqrMagnitude > CellSize * CellSize * 0.25f
                         || Mathf.Abs(radius - _lastRevealRadius) > CellSize * 0.5f;
            if (!moved && !_revealPending)
            {
                return;
            }

            _lastRevealCenter = center;
            _lastRevealRadius = radius;

            if (sampleTerrain && RefreshBlockers(now))
            {
                // New terrain streamed in (or out): re-check what's already revealed nearby.
                RequestResample(center, radius);
            }

            int budget = SampleBudgetPerFrame;
            bool leftover = false;
            float r2 = radius * radius;
            int minX = Cell(center.x - radius), maxX = Cell(center.x + radius);
            int minY = Cell(center.y - radius), maxY = Cell(center.y + radius);

            for (int cy = minY; cy <= maxY; cy++)
            {
                float wy = (cy + 0.5f) * CellSize - center.y;
                for (int cx = minX; cx <= maxX; cx++)
                {
                    float wx = (cx + 0.5f) * CellSize - center.x;
                    if (wx * wx + wy * wy > r2)
                    {
                        continue;
                    }

                    byte state = Get(cx, cy);
                    if (state == Free || state == Blocked)
                    {
                        continue;
                    }

                    if (!sampleTerrain || _blockerCount == 0)
                    {
                        if (state == Unknown)
                        {
                            Set(cx, cy, FreeUnsampled);
                            _dirty = true;
                        }
                        continue;
                    }

                    if (budget <= 0)
                    {
                        // Show it as explored now, sample it on a later frame.
                        if (state == Unknown)
                        {
                            Set(cx, cy, FreeUnsampled);
                            _dirty = true;
                        }
                        leftover = true;
                        continue;
                    }

                    budget--;
                    Set(cx, cy, IsBlocked(new Vector2((cx + 0.5f) * CellSize, (cy + 0.5f) * CellSize)) ? Blocked : Free);
                    _dirty = true;
                }
            }

            _revealPending = leftover;
        }

        /// <summary>Rebuilds the blocker set if it changed; returns true when it did.</summary>
        private bool RefreshBlockers(float now)
        {
            EnemyManager manager = EnemyManager.instance;
            List<Collider2D> source = manager != null ? manager.BlockColliders : null;
            int count = source != null ? source.Count : 0;
            if (count == _sourceCount && now < _nextBlockerRefresh)
            {
                return false;
            }

            _nextBlockerRefresh = now + 2f;
            bool changed = count != _sourceCount && _sourceCount >= 0;
            _sourceCount = count;
            _blockers.Clear();
            int layers = 0;
            if (source != null)
            {
                for (int i = 0; i < source.Count; i++)
                {
                    Collider2D col = source[i];
                    if (col != null)
                    {
                        _blockers.Add(col);
                        layers |= 1 << col.gameObject.layer;
                    }
                }
            }
            _blockerCount = _blockers.Count;

            _filter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = layers,
                useTriggers = true,
            };
            return changed;
        }

        private bool IsBlocked(Vector2 point)
        {
            _hits.Clear();
            int count = Physics2D.OverlapPoint(point, _filter, _hits);
            for (int i = 0; i < count; i++)
            {
                if (_blockers.Contains(_hits[i]))
                {
                    return true;
                }
            }
            return false;
        }

        // ---- Rendering -----------------------------------------------------------------

        /// <summary>
        /// Rebuilds the texture around <paramref name="center"/> if needed. The texture is
        /// world-aligned (x right = world +X, y up = world +Z); the view rotates it.
        /// </summary>
        public void Render(Vector2 center, float halfExtent, bool showTerrain, float now)
        {
            // Extra world-space slack around the view lets the texture lag the player a
            // little, so it is rebuilt a few times a second instead of every frame.
            const float Margin = 6f;
            float span = Mathf.Max(halfExtent * 2f, CellSize * 8f) + Margin * 2f;
            float pixelWorld = span / (MaxTextureSize - 2);
            // Snap to quarter-octave steps of the cell size so zooming doesn't resample every frame.
            pixelWorld = CellSize * Mathf.Pow(2f, Mathf.Ceil(Mathf.Log(pixelWorld / CellSize, 2f) * 4f) / 4f);
            pixelWorld = Mathf.Max(pixelWorld, CellSize / 4f);
            int size = Mathf.Clamp(Mathf.CeilToInt(span / pixelWorld) + 2, 16, MaxTextureSize);
            size = Mathf.Min((size + 7) & ~7, MaxTextureSize);

            int originX = Mathf.FloorToInt(center.x / pixelWorld) - size / 2;
            int originY = Mathf.FloorToInt(center.y / pixelWorld) - size / 2;
            int drift = _originX == int.MinValue ? int.MaxValue : Mathf.Max(Mathf.Abs(originX - _originX), Mathf.Abs(originY - _originY));

            bool force = size != _textureSize || !Mathf.Approximately(pixelWorld, _pixelWorld)
                         || showTerrain != _renderedTerrain
                         || drift == int.MaxValue || drift * pixelWorld > Margin * 0.8f;
            bool due = now >= _nextRender && (_dirty || drift > 0);
            if (!force && !due)
            {
                return;
            }

            _nextRender = now + RenderInterval;
            _dirty = false;
            _renderedTerrain = showTerrain;
            _originX = originX;
            _originY = originY;
            _pixelWorld = pixelWorld;
            EnsureTexture(size);

            if (pixelWorld < CellSize * 0.99f)
            {
                RenderSmooth(size, pixelWorld, originX, originY, showTerrain);
            }
            else
            {
                FillStates(size, pixelWorld, originX, originY, showTerrain);
                Colorize(size);
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply(false, false);

            TextureWorldSize = size * pixelWorld;
            TextureCenter = new Vector2((originX + size * 0.5f) * pixelWorld, (originY + size * 0.5f) * pixelWorld);
        }

        private void EnsureTexture(int size)
        {
            if (_texture != null && _textureSize == size)
            {
                return;
            }
            if (_texture != null)
            {
                UnityEngine.Object.Destroy(_texture);
            }
            _textureSize = size;
            _texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                name = "RogueMinimap_Exploration",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            _pixels = new Color32[size * size];
            _states = new byte[size * size];
        }

        /// <summary>
        /// Zoomed-in rendering: several texels per cell. Explored-ness and blocked-ness are
        /// interpolated between cell centers and thresholded with a soft edge (a smooth
        /// marching-squares contour), so rocks and the fog boundary come out round, not blocky.
        /// </summary>
        private void RenderSmooth(int size, float pixelWorld, int originX, int originY, bool showTerrain)
        {
            // One extra ring of cells for interpolation, one more for the blur kernel.
            int cellMinX = Cell(originX * pixelWorld) - 2;
            int cellMinY = Cell(originY * pixelWorld) - 2;
            int cellMaxX = Cell((originX + size) * pixelWorld) + 2;
            int cellMaxY = Cell((originY + size) * pixelWorld) + 2;
            int cw = cellMaxX - cellMinX + 1;
            int ch = cellMaxY - cellMinY + 1;
            int count = cw * ch;
            if (_cellBuffer == null || _cellBuffer.Length < count)
            {
                _cellBuffer = new byte[count];
                _exploredField = new float[count];
                _blockedField = new float[count];
            }

            // Gather once: 0 = unknown, 1 = free, 2 = blocked.
            for (int cy = 0; cy < ch; cy++)
            {
                for (int cx = 0; cx < cw; cx++)
                {
                    byte state = Get(cellMinX + cx, cellMinY + cy);
                    if (state == FreeUnsampled || (state == Blocked && !showTerrain))
                    {
                        state = Free;
                    }
                    _cellBuffer[cy * cw + cx] = state;
                }
            }

            // Soften the binary grid with a 3x3 tent filter: contours of a blurred field
            // come out round instead of octagonal. Single stray cells fade away; walls stay.
            for (int cy = 0; cy < ch; cy++)
            {
                for (int cx = 0; cx < cw; cx++)
                {
                    float explored = 0f;
                    float blocked = 0f;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        int y = Mathf.Clamp(cy + oy, 0, ch - 1);
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int x = Mathf.Clamp(cx + ox, 0, cw - 1);
                            float w = (ox == 0 ? 2f : 1f) * (oy == 0 ? 2f : 1f);
                            byte s = _cellBuffer[y * cw + x];
                            if (s != Unknown)
                            {
                                explored += w;
                                if (s == Blocked)
                                {
                                    blocked += w;
                                }
                            }
                        }
                    }
                    int i = cy * cw + cx;
                    _exploredField[i] = explored * (1f / 16f);
                    _blockedField[i] = blocked * (1f / 16f);
                }
            }

            float invCell = 1f / CellSize;
            for (int py = 0; py < size; py++)
            {
                // Position in "cell-center" space: integer values sit on cell centers.
                float fy = (originY + py + 0.5f) * pixelWorld * invCell - 0.5f - cellMinY;
                int y0 = Mathf.FloorToInt(fy);
                float ty = fy - y0;
                y0 = Mathf.Clamp(y0, 0, ch - 2);
                int rowA = y0 * cw;
                int rowB = rowA + cw;
                int outRow = py * size;

                for (int px = 0; px < size; px++)
                {
                    float fx = (originX + px + 0.5f) * pixelWorld * invCell - 0.5f - cellMinX;
                    int x0 = Mathf.FloorToInt(fx);
                    float tx = fx - x0;
                    x0 = Mathf.Clamp(x0, 0, cw - 2);

                    int a = rowA + x0;
                    int c = rowB + x0;
                    float e = Bilerp(_exploredField[a], _exploredField[a + 1], _exploredField[c], _exploredField[c + 1], tx, ty);
                    if (e <= 0.25f)
                    {
                        _pixels[outRow + px] = ColorUnknown;
                        continue;
                    }

                    float explored = SmoothStep(0.25f, 0.65f, e);
                    float b = Bilerp(_blockedField[a], _blockedField[a + 1], _blockedField[c], _blockedField[c + 1], tx, ty);
                    // Normalize by explored weight so the fog edge doesn't fake a wall.
                    b = Mathf.Clamp01(b / Mathf.Max(e, 0.001f));

                    // Threshold below 0.5 so one-cell-thick walls survive the blur.
                    const float Threshold = 0.42f;
                    float solid = SmoothStep(Threshold - 0.07f, Threshold + 0.07f, b);
                    float rim = 1f - SmoothStep(0.03f, 0.13f, Mathf.Abs(b - Threshold));

                    Color32 baseColor = Color32.Lerp(ColorFree, ColorBlocked, solid);
                    Color32 color = Color32.Lerp(baseColor, ColorWall, rim * 0.9f);
                    color.a = (byte)(Mathf.Lerp(ColorFree.a, ColorBlocked.a, solid) * explored);
                    _pixels[outRow + px] = color;
                }
            }
        }

        private static float Bilerp(float a, float b, float c, float d, float tx, float ty)
        {
            float top = a + (b - a) * tx;
            float bottom = c + (d - c) * tx;
            return top + (bottom - top) * ty;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private void FillStates(int size, float pixelWorld, int originX, int originY, bool showTerrain)
        {
            for (int py = 0; py < size; py++)
            {
                float wy = (originY + py + 0.5f) * pixelWorld;
                int cy = Cell(wy);
                int row = py * size;
                for (int px = 0; px < size; px++)
                {
                    float wx = (originX + px + 0.5f) * pixelWorld;
                    byte state = Get(Cell(wx), cy);
                    if (state == FreeUnsampled || (state == Blocked && !showTerrain))
                    {
                        state = Free;
                    }
                    _states[row + px] = state;
                }
            }
        }

        private void Colorize(int size)
        {
            for (int py = 0; py < size; py++)
            {
                int row = py * size;
                for (int px = 0; px < size; px++)
                {
                    int i = row + px;
                    byte state = _states[i];
                    Color32 color;
                    if (state == Unknown)
                    {
                        color = ColorUnknown;
                    }
                    else if (state == Free)
                    {
                        color = ColorFree;
                    }
                    else
                    {
                        // A blocked cell touching open ground is a wall edge; deeper ones are solid.
                        bool edge = (px > 0 && _states[i - 1] == Free)
                                    || (px < size - 1 && _states[i + 1] == Free)
                                    || (py > 0 && _states[i - size] == Free)
                                    || (py < size - 1 && _states[i + size] == Free);
                        color = edge ? ColorWall : ColorBlocked;
                    }
                    _pixels[i] = color;
                }
            }
        }

        /// <summary>Self-test only: paints a cell directly.</summary>
        internal void DebugPaint(Vector2 world, bool blocked)
        {
            Set(Cell(world.x), Cell(world.y), blocked ? Blocked : Free);
            _dirty = true;
        }

        // ---- Sparse grid ---------------------------------------------------------------

        private static int Cell(float world) => Mathf.FloorToInt(world / CellSize);

        private static long ChunkKey(int chunkX, int chunkY) => ((long)chunkX << 32) ^ (uint)chunkY;

        private byte[] GetChunk(int cx, int cy, bool create)
        {
            int chunkX = cx >> ChunkBits;
            int chunkY = cy >> ChunkBits;
            long key = ChunkKey(chunkX, chunkY);
            if (key == _cachedChunkKey && _cachedChunk != null)
            {
                return _cachedChunk;
            }
            if (!_chunks.TryGetValue(key, out byte[] chunk))
            {
                if (!create)
                {
                    return null;
                }
                chunk = new byte[ChunkSize * ChunkSize];
                _chunks.Add(key, chunk);
            }
            _cachedChunkKey = key;
            _cachedChunk = chunk;
            return chunk;
        }

        private byte Get(int cx, int cy)
        {
            byte[] chunk = GetChunk(cx, cy, false);
            return chunk == null ? Unknown : chunk[((cy & ChunkMask) << ChunkBits) | (cx & ChunkMask)];
        }

        private void Set(int cx, int cy, byte value)
        {
            byte[] chunk = GetChunk(cx, cy, true);
            chunk[((cy & ChunkMask) << ChunkBits) | (cx & ChunkMask)] = value;
        }

        private static void ForEachCellInDisc(Vector2 center, float radius, Action<int, int> action)
        {
            float r2 = radius * radius;
            int minX = Cell(center.x - radius), maxX = Cell(center.x + radius);
            int minY = Cell(center.y - radius), maxY = Cell(center.y + radius);
            for (int cy = minY; cy <= maxY; cy++)
            {
                float wy = (cy + 0.5f) * CellSize - center.y;
                for (int cx = minX; cx <= maxX; cx++)
                {
                    float wx = (cx + 0.5f) * CellSize - center.x;
                    if (wx * wx + wy * wy <= r2)
                    {
                        action(cx, cy);
                    }
                }
            }
        }
    }
}
