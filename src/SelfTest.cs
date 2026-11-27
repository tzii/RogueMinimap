using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using RogueGenesia.Actors.Survival;
using RogueGenesia.Data;
using UnityEngine;

namespace RogueMinimap
{
    /// <summary>
    /// Visual self-test, only active when the game is started with
    ///   -rogueminimap-selftest "C:\some\output\folder"
    /// Draws the minimap over the main menu with a synthetic stage, saves a screenshot
    /// of each layout, then quits. Mutes audio and never writes the player's options.
    /// </summary>
    internal sealed class SelfTest : MonoBehaviour
    {
        private const string Flag = "-rogueminimap-selftest";

        private string _outDir;
        private readonly MinimapView _view = new MinimapView();
        private readonly ExplorationMap _exploration = new ExplorationMap();
        private readonly EnemyRadar _enemies = new EnemyRadar();
        private readonly List<Vector2> _enemyPositions = new List<Vector2>();
        private readonly List<Poi> _pois = new List<Poi>();
        private readonly List<GameObject> _dummies = new List<GameObject>();

        public static bool TryStart(GameObject host)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], Flag, StringComparison.OrdinalIgnoreCase))
                {
                    SelfTest test = host.AddComponent<SelfTest>();
                    test._outDir = args[i + 1];
                    return true;
                }
            }
            return false;
        }

        private void Start()
        {
            Log.Info("Self-test mode: writing screenshots to " + _outDir);
            Directory.CreateDirectory(_outDir);
            StartCoroutine(Run());
        }

        private void Update()
        {
            AudioListener.volume = 0f;
        }

        private IEnumerator Run()
        {
            // Let the main menu finish loading and fading in.
            float until = Time.realtimeSinceStartup + 9f;
            while (Time.realtimeSinceStartup < until || GameData.OptionData == null)
            {
                yield return null;
            }

            try
            {
                _view.Build();
                BuildWorld();

                // Draw above the main menu's own overlay canvases so captures are unobstructed.
                int top = 0;
                foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay && !canvas.name.StartsWith("RogueMinimap"))
                    {
                        Log.Info("Self-test: menu canvas '" + canvas.name + "' order " + canvas.sortingOrder);
                        top = Mathf.Max(top, canvas.sortingOrder);
                    }
                }
                _view.SetSortingOrder(top + 1);
            }
            catch (Exception e)
            {
                Log.Error("SelfTest.Build", e);
                Quit();
                yield break;
            }
            yield return null;

            SettingsSnapshot s = Defaults();
            yield return Capture("1-circle-topright", s, 0f, new Vector2(0.7071f, 0.7071f), null);

            s = Defaults();
            s.Shape = MapShape.Square;
            s.Corner = MapCorner.BottomLeft;
            s.Size = 300f;
            s.Range = 80f;
            yield return Capture("2-square-bottomleft", s, 0f, new Vector2(0.7071f, 0.7071f), "Range 80");

            s = Defaults();
            yield return Capture("3-bigmap", s, 1f, new Vector2(0.7071f, 0.7071f), null);

            s = Defaults();
            s.Orientation = MapOrientation.FollowPlayer;
            s.Detail = MapDetail.IconsOnly;
            s.Size = 200f;
            s.IconScale = 1.3f;
            yield return Capture("4-iconsonly-follow", s, 0f, new Vector2(0.6f, 0.8f), null);

            s = Defaults();
            s.Size = 480f;
            s.Range = 30f;
            yield return Capture("5-large-zoomed", s, 0f, new Vector2(0.7071f, 0.7071f), null);

            s = Defaults();
            s.Opacity = 0.6f;
            s.Corner = MapCorner.TopLeft;
            yield return Capture("6-opacity60-topleft", s, 0f, new Vector2(0.7071f, 0.7071f), null);

            Log.Info("Self-test finished.");
            Quit();
        }

        private IEnumerator Capture(string name, SettingsSnapshot settings, float bigMapT, Vector2 up, string toast)
        {
            float range = Mathf.Lerp(settings.Range, settings.BigRange, bigMapT);
            float now = Time.unscaledTime;
            _view.ShowToast(toast ?? "", toast != null ? now + 10f : -1000f);

            // Two frames: the first lets the canvas lay out, the second is captured.
            for (int frameIndex = 0; frameIndex < 2; frameIndex++)
            {
                try
                {
                    _view.SetVisible(true, 10f);
                    bool square = bigMapT > 0.5f || settings.Shape == MapShape.Square;
                    if (settings.Detail != MapDetail.IconsOnly)
                    {
                        _exploration.Render(Vector2.zero, range * (square ? 1.47f : 1.06f), settings.Detail == MapDetail.ExploredAndTerrain, now + 100f * (frameIndex + 1));
                    }
                    if (settings.ShowEnemies)
                    {
                        _enemies.Begin(Vector2.zero, range * (square ? 1.47f : 1.06f) * 1.08f);
                        foreach (Vector2 p in _enemyPositions)
                        {
                            _enemies.Add(p.x, p.y);
                        }
                        _enemies.End();
                    }
                    FrameState frame = new FrameState
                    {
                        Player = Vector3.zero,
                        Heading = new Vector2(0.6f, 0.8f).normalized,
                        Up = up.normalized,
                        Time = now + 5f,
                        BigMapT = bigMapT,
                        Range = range,
                        Opacity = Mathf.Lerp(settings.Opacity, settings.BigOpacity, bigMapT),
                        RevealRadius = 20f,
                    };
                    _view.Render(frame, settings, _pois, _exploration, _enemies);
                }
                catch (Exception e)
                {
                    Log.Error("SelfTest.Render " + name, e);
                }
                yield return new WaitForEndOfFrame();
            }

            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                File.WriteAllBytes(Path.Combine(_outDir, name + ".png"), shot.EncodeToPNG());
                Log.Info("Self-test captured " + name + " (" + shot.width + "x" + shot.height + ")");
            }
            finally
            {
                Destroy(shot);
            }
        }

        private static SettingsSnapshot Defaults()
        {
            return new SettingsSnapshot
            {
                Enabled = true,
                Shape = MapShape.Circle,
                Orientation = MapOrientation.MatchCamera,
                Range = 60f,
                Detail = MapDetail.ExploredAndTerrain,
                HideInMenus = true,
                Corner = MapCorner.TopRight,
                Size = 240f,
                OffsetX = 24f,
                OffsetY = 24f,
                Opacity = 0.9f,
                IconScale = 1f,
                ShowChests = true,
                ShowShrines = true,
                ShowUsedShrines = true,
                ShowChallenges = true,
                ShowObjectives = true,
                ShowBosses = true,
                ShowElites = true,
                ShowPickups = true,
                ShowFood = true,
                ShowBreakables = true,
                ShowEnemies = true,
                DistanceRings = true,
                PinToEdge = true,
                EdgeDistance = true,
                BigRange = 180f,
                BigOpacity = 0.92f,
                BigLegend = true,
            };
        }

        private void BuildWorld()
        {
            // Explored ground: everything within reach of a winding path the "player" walked.
            Vector2[] path =
            {
                new Vector2(-120f, -70f), new Vector2(-80f, -40f), new Vector2(-50f, -45f), new Vector2(-20f, -10f),
                new Vector2(0f, 0f), new Vector2(25f, 20f), new Vector2(40f, 55f), new Vector2(75f, 70f),
            };
            System.Random rng = new System.Random(11);
            List<Vector3> rocks = new List<Vector3>();
            for (int i = 0; i < 70; i++)
            {
                rocks.Add(new Vector3((float)(rng.NextDouble() * 280 - 140), (float)(rng.NextDouble() * 240 - 120), (float)(2 + rng.NextDouble() * 6)));
            }

            for (float x = -150f; x <= 150f; x += ExplorationMap.CellSize)
            {
                for (float y = -130f; y <= 130f; y += ExplorationMap.CellSize)
                {
                    Vector2 p = new Vector2(x, y);
                    float best = float.MaxValue;
                    for (int i = 0; i < path.Length - 1; i++)
                    {
                        best = Mathf.Min(best, DistanceToSegment(p, path[i], path[i + 1]));
                    }
                    float wobble = 4f * Mathf.Sin(x * 0.11f) * Mathf.Cos(y * 0.09f);
                    if (best > 24f + wobble)
                    {
                        continue;
                    }

                    bool blocked = false;
                    foreach (Vector3 rock in rocks)
                    {
                        if ((p - new Vector2(rock.x, rock.y)).sqrMagnitude < rock.z * rock.z)
                        {
                            blocked = true;
                            break;
                        }
                    }
                    // A ruined building north-west of the player.
                    if (x > -40f && x < -22f && y > 8f && y < 20f && !(x > -33f && x < -29f))
                    {
                        blocked = true;
                    }
                    _exploration.DebugPaint(p, blocked);
                }
            }

            AddPoi(PoiKind.Boss, -32f, 28f, Icons.For(PoiKind.Boss, out bool g1), g1);
            AddPoi(PoiKind.Elite, 20f, 12f, Icons.For(PoiKind.Elite, out bool g2), g2);
            AddPoi(PoiKind.Elite, -12f, -22f, Icons.For(PoiKind.Elite, out g2), g2);
            AddPoi(PoiKind.Chest, 18f, -25f, Icons.For(PoiKind.Chest, out bool g3), g3);
            AddPoi(PoiKind.BossChest, 95f, 85f, Icons.For(PoiKind.BossChest, out g3), g3);
            AddPoi(PoiKind.Shrine, -25f, -4f, Icons.ForShrine(ShrineEntity.EGodBlessing.Silph, out bool g4), g4);
            Poi used = AddPoi(PoiKind.Shrine, 10f, 32f, Icons.ForShrine(ShrineEntity.EGodBlessing.Jaald, out g4), g4);
            used.Used = true;
            AddPoi(PoiKind.Shrine, -60f, -50f, Icons.ForShrine(ShrineEntity.EGodBlessing.Luna, out g4), g4);
            AddPoi(PoiKind.Challenge, 36f, -8f, Icons.For(PoiKind.Challenge, out bool g5), g5);
            AddPoi(PoiKind.Altar, -4f, 44f, Icons.For(PoiKind.Altar, out bool g6), g6);
            AddPoi(PoiKind.Objective, -110f, -75f, Icons.For(PoiKind.Objective, out bool g7), g7);
            AddPoi(PoiKind.Magnet, 6f, 9f, Icons.For(PoiKind.Magnet, out bool g8), g8);
            AddPoi(PoiKind.Potion, -9f, 13f, Icons.For(PoiKind.Potion, out g8), g8);
            AddPoi(PoiKind.Shard, 13f, -6f, Icons.For(PoiKind.Shard, out g8), g8);
            AddPoi(PoiKind.Food, 3f, -10f, Icons.For(PoiKind.Food, out g8), g8);

            // Breakables: a few crates near the path, one gold cactus.
            Sprite box = Icons.For(PoiKind.Breakable, out _);
            float[] crates = { -16f, 6f, -14f, 9f, 28f, 30f, 31f, 27f, -40f, -30f, 44f, -20f, 8f, -38f };
            for (int i = 0; i < crates.Length; i += 2)
            {
                AddPoi(PoiKind.Breakable, crates[i], crates[i + 1], box, false);
            }
            AddPoi(PoiKind.Breakable, -22f, 36f, box, false).Tint = Icons.GoldBreakableColor;

            // Enemies: a ring-shaped horde closing in, plus stragglers, plus a dense pack.
            System.Random erng = new System.Random(5);
            for (int i = 0; i < 220; i++)
            {
                float a = (float)(erng.NextDouble() * Math.PI * 2.0);
                float r = 14f + (float)erng.NextDouble() * 10f;
                _enemyPositions.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            for (int i = 0; i < 90; i++)
            {
                _enemyPositions.Add(new Vector2((float)(erng.NextDouble() * 240.0 - 120.0), (float)(erng.NextDouble() * 240.0 - 120.0)));
            }
            for (int i = 0; i < 160; i++)
            {
                _enemyPositions.Add(new Vector2(42f + (float)(erng.NextDouble() * 12.0 - 6.0), -36f + (float)(erng.NextDouble() * 12.0 - 6.0)));
            }
            // A pack of elites far away: these must not crowd the rim.
            for (int i = 0; i < 12; i++)
            {
                AddPoi(PoiKind.Elite, 150f + i * 7f, -140f + i * 11f, Icons.For(PoiKind.Elite, out g2), g2);
            }

            Log.Info("Self-test world: game sprites found for boss=" + g1 + " elite=" + g2 + " chest=" + g3 + " shrine=" + g4 + " challenge=" + g5 + " altar=" + g6);
        }

        private Poi AddPoi(PoiKind kind, float x, float z, Sprite sprite, bool gameSprite)
        {
            GameObject go = new GameObject("RogueMinimap.SelfTestPoi");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = new Vector3(x, 0f, z);
            _dummies.Add(go);
            Poi poi = new Poi
            {
                Kind = kind,
                Transform = go.transform,
                Position = go.transform.position,
                Sprite = sprite,
                GameSprite = gameSprite,
                Tint = Icons.TintFor(kind, gameSprite),
                FirstSeen = -100f,
                Seen = true,
            };
            _pois.Add(poi);
            return poi;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        private void Quit()
        {
            foreach (GameObject go in _dummies)
            {
                Destroy(go);
            }
            _view.Destroy();
            _exploration.Destroy();
            _enemies.Destroy();
            Application.Quit();
        }
    }
}
