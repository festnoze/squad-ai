// Bonus level (rule v2.7, docs/BONUS_LEVEL_PLAN.md 9): the coins of the round on the field (Simulation.Collectibles, in
// SimSetup order). A level lays 5 000 to 15 000 of them, every one of kind CollectibleKind.Credit ("a coin"); any other kind
// is drawn as a coin too (v2.7 lays none). Every coin not taken and inside the camera view (plus a margin) is drawn as a 3D
// coin through CoinView (one renderer and one draw call per visible coin, its dark halo included).
// - Culling: when the view first sees a round it buckets the items ONCE into a uniform grid (BucketSize cells, counting
//   sort, arrays reused across rounds); each frame only the cells under the view are scanned, so the cost follows the coins
//   on screen, never the size of the field.
// - Pool: at the same moment the CoinView pool is reserved for the most coins the widest view of that field can show
//   (window maximum over the bucket grid at zoom SaveData.MinCameraZoom, capped at CoinView.MaxCoins), so zooming out never
//   creates renderers mid-run; it still grows on demand if needed.
// - Idle: each coin swings about its vertical axis (SwingTurns either way, one swing every SwingSeconds) instead of a full
//   spin, so its gold face always reads; each has its own phase (a golden-ratio stagger of its index), so the field never
//   moves in unison (CoinView bobs it from the swing and phases its sweeping highlight by position).
// - Pop-in: the coins pop in over PopInSpread seconds in a scattered order when the view first sees the round.
// - Pickup (CollectiblePicked, routed by ActorViews): the coin scales up by PickGrow and fades over PickSeconds at its
//   position with a quick half turn, a thin ring flashes outward and a few sparkles fly off (overlay batch, one draw call
//   for all). Several pickups per second stay cheap: MaxEffects effects at once, the oldest dropped. The HUD counter pops by
//   itself: no fly-to-HUD.
// The pop-in and the pickup effect run on real time (they finish even if the runner stops for the end beat); the idle
// motion follows the session clock (it freezes with the pause).
// A round without collectibles costs one list read per frame: nothing is drawn, the coin renderers stay hidden and the coin
// pool is only created for the first round that lays a coin. Fixed-size arrays, no managed allocation per frame.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class CollectibleView
    {
        /// <summary>Seconds of the pickup pop (scale up and fade).</summary>
        public const float PickSeconds = 0.25f;

        /// <summary>The picked coin grows to 1 + PickGrow times its size while it fades.</summary>
        public const float PickGrow = 0.6f;

        /// <summary>Seconds the pickup sparkles fly.</summary>
        public const float SparkleSeconds = 0.4f;

        /// <summary>Sparkles per pickup and how far they fly beyond the coin's edge (world units).</summary>
        public const int Sparkles = 4;
        public const float SparkleReach = 0.8f;

        /// <summary>Pickup effects alive at once (a fast run picks about 5 coins per second, each effect lasts 0.4 s).</summary>
        public const int MaxEffects = 24;

        /// <summary>Seconds over which the coins of a new round pop in, each at its own moment.</summary>
        public const float PopInSpread = 0.6f;

        /// <summary>Idle swing of a coin about its vertical axis (turns either way: 0.15 = 54 degrees) and its period (s).</summary>
        public const float SwingTurns = 0.15f;
        public const float SwingSeconds = 2.6f;

        /// <summary>Drawn face radius as a share of the pickup radius (SimConfig.CollectibleRadius).</summary>
        public const float DrawShare = 0.92f;

        /// <summary>Side of a culling bucket (u) and the most buckets along one axis (the cell grows on a huge field).</summary>
        public const float BucketSize = 8f;
        public const int MaxBucketSide = 256;

        /// <summary>World margin added around the camera view, beyond the coin's own extent (u).</summary>
        public const float ViewMargin = 1f;

        /// <summary>Linear gold of the coin's pickup ring and sparkles.</summary>
        public static readonly Color CoinColor = new Color(1f, 0.74f, 0.2f, 1f);

        private const float GoldenFraction = 0.618034f;
        private const float EffectSeconds = SparkleSeconds > PickSeconds ? SparkleSeconds : PickSeconds;

        private readonly Transform parent;
        private CoinView coins;
        private bool coinsFailed;
        private bool coinsShown;
        private bool coinsOpen;
        private Simulation boundSim;
        private float popStart;

        // Culling buckets of the bound round: the items of cell c are cellItems[cellStart[c] .. cellStart[c + 1] - 1].
        private int[] cellStart = new int[0];
        private int[] cellCursor = new int[0];
        private int[] cellItems = new int[0];
        private int gridW, gridH, bucketedCount;
        private float gridX0, gridY0, cellSize = BucketSize;

        private readonly Vector2[] fxPos = new Vector2[MaxEffects];
        private readonly float[] fxStart = new float[MaxEffects];
        private readonly int[] fxIndex = new int[MaxEffects];
        private int fxCount;

        public CollectibleView(Transform parent)
        {
            this.parent = parent;
        }

        /// <summary>Coins drawn on the field in the last frame (tests and shots).</summary>
        public int DrawnItems { get; private set; }

        /// <summary>Pickup effects alive in the last frame.</summary>
        public int ActiveEffects => fxCount;

        /// <summary>The coin renderer (null until a round lays a coin).</summary>
        public CoinView Coins => coins;

        /// <summary>Buckets of the bound round (gridW x gridH), for tests.</summary>
        public int BucketCount => gridW * gridH;

        /// <summary>The most coins the widest view of the bound round can show (the pool reserved for it), for tests.</summary>
        public int PeakVisibleEstimate { get; private set; }

        /// <summary>The idle phase of an item, in [0, 1): a golden-ratio stagger of its index.</summary>
        public static float PhaseOf(int index)
        {
            float p = index * GoldenFraction;
            return p - Mathf.Floor(p);
        }

        /// <summary>The color of an item's pickup ring and sparkles (every item is a coin).</summary>
        public static Color ColorOf(CollectibleKind kind)
        {
            return CoinColor;
        }

        /// <summary>The idle swing of a coin (turns) at session time now.</summary>
        public static float SwingAt(float now, int index)
        {
            return SwingTurns * Mathf.Sin(2f * Mathf.PI * (now / SwingSeconds + PhaseOf(index)));
        }

        /// <summary>New session: no effect, the pop-in replays, the coins hidden.</summary>
        public void Reset()
        {
            fxCount = 0;
            boundSim = null;
            DrawnItems = 0;
            HideCoins();
        }

        /// <summary>Between sessions: the coins hidden (ActorViews hides the overlay batch).</summary>
        public void Hide()
        {
            DrawnItems = 0;
            HideCoins();
        }

        public void Destroy()
        {
            fxCount = 0;
            coins?.Destroy();
            coins = null;
            coinsShown = false;
            coinsOpen = false;
        }

        /// <summary>
        /// CollectiblePicked: starts the pickup effect of item index (kind = SimEvent.Other) at point (the item position),
        /// realNow being ActorContext.RealTime.
        /// </summary>
        public void OnPicked(int index, int kind, Vector2 point, float realNow)
        {
            if (kind < (int)CollectibleKind.Credit || kind > (int)CollectibleKind.Shield) return;
            if (float.IsNaN(point.x) || float.IsNaN(point.y)) return;
            if (fxCount >= MaxEffects)
            {
                // Drop the oldest.
                for (int k = 1; k < fxCount; k++)
                {
                    fxPos[k - 1] = fxPos[k];
                    fxStart[k - 1] = fxStart[k];
                    fxIndex[k - 1] = fxIndex[k];
                }
                fxCount--;
            }
            fxPos[fxCount] = point;
            fxStart[fxCount] = realNow;
            fxIndex[fxCount] = index;
            fxCount++;
        }

        public void Tick(ActorContext ctx)
        {
            DrawnItems = 0;
            Simulation sim = ctx.Sim;
            IReadOnlyList<Collectible> items = sim != null ? sim.Collectibles : null;
            int n = items != null ? items.Count : 0;
            if (n == 0 && fxCount == 0)
            {
                // A normal round: nothing to draw.
                if (coinsShown) HideCoins();
                return;
            }
            if (!ReferenceEquals(sim, boundSim) || (n > 0 && n != bucketedCount))
            {
                boundSim = sim;
                popStart = ctx.RealTime;
                Bucket(items, n);
                if (n > 0 && OpenCoins())
                {
                    PeakVisibleEstimate = EstimatePeakVisible(ctx);
                    coins.Reserve(PeakVisibleEstimate);
                }
            }

            float now = ctx.Time;
            float real = ctx.RealTime;
            float radius = sim != null ? (float)sim.Config.CollectibleRadius : (float)Tuning.RingRadius;
            if (!(radius > 0.05f)) radius = (float)Tuning.RingRadius;
            float drawRadius = radius * DrawShare;

            if (n > 0 && gridW > 0 && OpenCoins())
            {
                // The coin, its bob and its halo reach about 1.6 drawn radii from its rest position.
                float margin = drawRadius * 1.6f + ViewMargin;
                int cx0 = 0, cx1 = gridW - 1, cy0 = 0, cy1 = gridH - 1;
                if (ctx.HasCamera)
                {
                    Rect view = ctx.ViewRect;
                    cx0 = CellX(view.xMin - margin);
                    cx1 = CellX(view.xMax + margin);
                    cy0 = CellY(view.yMin - margin);
                    cy1 = CellY(view.yMax + margin);
                }
                for (int cy = cy0; cy <= cy1; cy++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        int cell = cy * gridW + cx;
                        int end = cellStart[cell + 1];
                        for (int k = cellStart[cell]; k < end; k++)
                        {
                            Collectible c = items[cellItems[k]];
                            if (c == null || c.Taken) continue;
                            var rest = new Vector2((float)c.Pos.X, (float)c.Pos.Y);
                            if (ctx.HasCamera && !ctx.IsOnScreen(rest, margin)) continue;
                            float pop = RingView.PopScale(real - popStart - PopInSpread * PhaseOf(c.Index));
                            if (pop <= 0.01f) continue;
                            coins.Draw(rest, drawRadius, SwingAt(now, c.Index), 1f, pop);
                            DrawnItems++;
                        }
                    }
                }
            }

            TickEffects(ctx, now, real, drawRadius);

            if (coinsOpen)
            {
                coins.End();
                coinsShown = coins.DrawnCount > 0;
                coinsOpen = false;
            }
            else if (coinsShown)
            {
                HideCoins();
            }
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Counting sort of the items into the bucket grid that covers them (arrays reused when large enough).</summary>
        private void Bucket(IReadOnlyList<Collectible> items, int n)
        {
            bucketedCount = n;
            gridW = gridH = 0;
            if (n <= 0) return;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Collectible c = items[i];
                if (c == null) continue;
                float x = (float)c.Pos.X, y = (float)c.Pos.Y;
                if (float.IsNaN(x) || float.IsNaN(y)) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            if (minX > maxX) return;   // no valid position
            float extent = Mathf.Max(maxX - minX, maxY - minY);
            cellSize = Mathf.Max(BucketSize, extent / (MaxBucketSide - 1));
            gridX0 = minX;
            gridY0 = minY;
            gridW = Mathf.Clamp(Mathf.FloorToInt((maxX - minX) / cellSize) + 1, 1, MaxBucketSide);
            gridH = Mathf.Clamp(Mathf.FloorToInt((maxY - minY) / cellSize) + 1, 1, MaxBucketSide);
            int cells = gridW * gridH;
            if (cellStart.Length < cells + 1) cellStart = new int[cells + 1];
            if (cellCursor.Length < cells) cellCursor = new int[cells];
            if (cellItems.Length < n) cellItems = new int[n];
            Array.Clear(cellStart, 0, cells + 1);
            for (int i = 0; i < n; i++)
            {
                int cell = CellOf(items[i]);
                if (cell >= 0) cellStart[cell + 1]++;
            }
            for (int c = 0; c < cells; c++) cellStart[c + 1] += cellStart[c];
            Array.Copy(cellStart, cellCursor, cells);
            for (int i = 0; i < n; i++)
            {
                int cell = CellOf(items[i]);
                if (cell >= 0) cellItems[cellCursor[cell]++] = i;
            }
        }

        private int CellOf(Collectible c)
        {
            if (c == null) return -1;
            float x = (float)c.Pos.X, y = (float)c.Pos.Y;
            if (float.IsNaN(x) || float.IsNaN(y)) return -1;
            return CellY(y) * gridW + CellX(x);
        }

        private int CellX(float x)
        {
            float f = (x - gridX0) / cellSize;
            if (!(f > 0f)) return 0;
            return f >= gridW ? gridW - 1 : (int)f;
        }

        private int CellY(float y)
        {
            float f = (y - gridY0) / cellSize;
            if (!(f > 0f)) return 0;
            return f >= gridH ? gridH - 1 : (int)f;
        }

        /// <summary>
        /// The most items any window of the widest view (zoom SaveData.MinCameraZoom, the camera's aspect) can hold, counted
        /// over whole buckets (an upper bound), capped at CoinView.MaxCoins. 2D prefix sums over the bucket grid.
        /// </summary>
        private int EstimatePeakVisible(ActorContext ctx)
        {
            if (gridW <= 0 || gridH <= 0) return 0;
            float aspect = ctx.Camera != null && ctx.Camera.aspect > 0.05f ? ctx.Camera.aspect : 9f / 16f;
            float halfH = CameraRig.OrthoSizeFor(aspect, CameraRig.MagnifiedViewScale(1f, SaveData.MinCameraZoom));
            float halfW = halfH * aspect;
            int wCells = Mathf.Min(gridW, Mathf.CeilToInt(2f * (halfW + ViewMargin + 1f) / cellSize) + 1);
            int hCells = Mathf.Min(gridH, Mathf.CeilToInt(2f * (halfH + ViewMargin + 1f) / cellSize) + 1);
            int stride = gridW + 1;
            var sum = new int[(gridW + 1) * (gridH + 1)];   // once per round, never per frame
            for (int y = 0; y < gridH; y++)
            {
                int row = 0;
                for (int x = 0; x < gridW; x++)
                {
                    int cell = y * gridW + x;
                    row += cellStart[cell + 1] - cellStart[cell];
                    sum[(y + 1) * stride + x + 1] = sum[y * stride + x + 1] + row;
                }
            }
            int best = 0;
            for (int y = hCells; y <= gridH; y++)
            {
                for (int x = wCells; x <= gridW; x++)
                {
                    int count = sum[y * stride + x] - sum[(y - hCells) * stride + x] - sum[y * stride + x - wCells]
                                + sum[(y - hCells) * stride + x - wCells];
                    if (count > best) best = count;
                }
            }
            return Mathf.Min(best, CoinView.MaxCoins);
        }

        private void TickEffects(ActorContext ctx, float now, float real, float radius)
        {
            int w = 0;
            for (int k = 0; k < fxCount; k++)
            {
                float t = real - fxStart[k];
                if (t >= EffectSeconds) continue;
                fxPos[w] = fxPos[k];
                fxStart[w] = fxStart[k];
                fxIndex[w] = fxIndex[k];
                w++;
                DrawEffect(ctx, fxPos[k], fxIndex[k], Mathf.Max(0f, t), now, radius);
            }
            fxCount = w;
        }

        private void DrawEffect(ActorContext ctx, Vector2 pos, int index, float t, float now, float radius)
        {
            float u = Mathf.Clamp01(t / PickSeconds);
            float grow = 1f - (1f - u) * (1f - u);
            float fade = 1f - u * u;

            // The coin itself: scales up and fades, with a quick extra half turn.
            if (u < 1f && OpenCoins())
            {
                coins.Draw(pos, radius, SwingAt(now, index) + 0.5f * grow, fade, 1f + PickGrow * grow);
            }

            if (ctx.Overlays == null) return;
            Color bright = Color.Lerp(CoinColor, Color.white, 0.45f);

            // A thin ring flashing outward from the coin's edge.
            if (u < 1f)
            {
                float r = radius * (0.8f + 1.0f * grow);
                float half = radius * 2f + 0.3f;
                ctx.Overlays.AddOverlay(pos, new Vector2(half, half), 0f, OverlayShape.Flash,
                                        new Vector3(r / half, 0.05f / half, 0.45f), bright, 0.9f * (1f - u), ctx.Lobes);
            }

            // A few four-point sparkles flying off, shrinking and turning, each coin on its own angle.
            float s = Mathf.Clamp01(t / SparkleSeconds);
            if (s >= 1f) return;
            float travel = 1f - (1f - s) * (1f - s);
            float baseAngle = PhaseOf(index) * 2f * Mathf.PI;
            for (int i = 0; i < Sparkles; i++)
            {
                float angle = baseAngle + i * (2f * Mathf.PI / Sparkles);
                float reach = radius * 0.6f + SparkleReach * travel * (i % 2 == 0 ? 1f : 0.75f);
                Vector2 p = pos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach;
                float size = 0.24f * (1f - 0.55f * s) * (i % 2 == 0 ? 1f : 0.8f);
                ctx.Overlays.AddOverlay(p, new Vector2(size, size), angle + 2.5f * s, OverlayShape.Glint,
                                        new Vector3(0.3f, 0.35f, 0.08f), bright, 1f - s * s, ctx.Lobes);
            }
        }

        /// <summary>Creates the coin pool on first use and opens this frame's coin draws; false when CoinView failed.</summary>
        private bool OpenCoins()
        {
            if (coinsOpen) return true;
            if (coins == null)
            {
                if (coinsFailed) return false;
                try
                {
                    coins = new CoinView(parent);
                }
                catch (Exception e)
                {
                    coinsFailed = true;
                    coins = null;
                    Debug.LogError("[PainterIO] CollectibleView: CoinView failed, the coins are not drawn: " + e);
                    return false;
                }
            }
            coins.Begin();
            coinsOpen = true;
            return true;
        }

        private void HideCoins()
        {
            coinsOpen = false;
            if (coins == null) return;
            coins.Begin();
            coins.End();
            coinsShown = false;
        }
    }
}
