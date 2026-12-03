// Rule v2.0 (contract 35): the field bonuses (Boost, Shield). Drawn through the ring view's path (the same Overlay quad batch,
// the ring's frame, bob, pop-in, halo and fly-to-the-picker), with a distinct color and a simple symbol per type: Boost is a
// yellow double chevron (bolt-like, "faster"), Shield is a blue glossy bubble (the shield film). No new shader: only the existing
// Overlay shapes Ring, Halo, Chevron and Film. An off-screen bonus within 24 u of the human gets a tinted edge icon like the ring.
// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md 9.5): the Bomb, a third bonus in the same red-orange ring frame: a dark round
// body with a warm rim and a glossy highlight, a short fuse and a flickering spark at its tip, composed of the existing
// Disc and Halo shapes only. A picked bomb does not fly to its picker: BombBlast takes over at the bomb's position.
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class BonusView
    {
        /// <summary>Linear colors of the bonuses (Boost yellow, Shield blue, Bomb red-orange; all below sRGB luma 235).</summary>
        public static readonly Color BoostColor = new Color(1f, 0.72f, 0.06f, 1f);
        public static readonly Color ShieldColor = new Color(0.20f, 0.52f, 1f, 1f);
        public static readonly Color BombColor = new Color(1f, 0.20f, 0.035f, 1f);

        /// <summary>Linear colors of the bomb's parts: the body (near black, cool), its highlight, the fuse and the spark core.</summary>
        public static readonly Color BombBodyColor = new Color(0.018f, 0.02f, 0.03f, 1f);
        public static readonly Color BombHighlightColor = new Color(0.70f, 0.72f, 0.78f, 1f);
        public static readonly Color BombFuseColor = new Color(0.42f, 0.28f, 0.12f, 1f);
        public static readonly Color BombSparkColor = new Color(1f, 0.78f, 0.32f, 1f);

        /// <summary>The bonus blinks in its last BlinkSeconds on the field (it is about to vanish).</summary>
        public const float BlinkSeconds = 4f;

        /// <summary>Screen-edge icons show for a bonus within this distance of the human (world units).</summary>
        public const float IndicatorDistance = 24f;

        private readonly Bonus[] last = new Bonus[BonusTypes.Count];
        private readonly Vector2[] lastPos = new Vector2[BonusTypes.Count];
        private readonly float[] spawnStart = new float[BonusTypes.Count];
        private readonly bool[] flying = new bool[BonusTypes.Count];
        private readonly float[] flyStart = new float[BonusTypes.Count];
        private readonly int[] flyTarget = new int[BonusTypes.Count];
        private readonly Vector2[] flyFrom = new Vector2[BonusTypes.Count];

        /// <summary>True when the edge icon of that bonus type is drawn this frame (tests).</summary>
        public bool IndicatorVisible(BonusType type) => indicator[(int)type];

        private readonly bool[] indicator = new bool[BonusTypes.Count];

        public BonusView()
        {
            for (int k = 0; k < BonusTypes.Count; k++)
            {
                spawnStart[k] = -100f;
                flyTarget[k] = -1;
            }
        }

        public static Color ColorOf(BonusType type)
        {
            switch (type)
            {
                case BonusType.Boost: return BoostColor;
                case BonusType.Bomb: return BombColor;
                default: return ShieldColor;
            }
        }

        public void Reset()
        {
            for (int k = 0; k < BonusTypes.Count; k++)
            {
                last[k] = null;
                spawnStart[k] = -100f;
                flying[k] = false;
                flyTarget[k] = -1;
                indicator[k] = false;
            }
        }

        public void OnSpawned(int type, float now)
        {
            if (type < 0 || type >= BonusTypes.Count) return;
            spawnStart[type] = now;
        }

        public void OnPicked(int type, int player, float now)
        {
            if (type < 0 || type >= BonusTypes.Count) return;
            if (type == (int)BonusType.Bomb) return;   // it explodes where it lay (BombBlast), it does not fly to the picker
            flying[type] = true;
            flyStart[type] = now;
            flyTarget[type] = player;
            flyFrom[type] = lastPos[type];
        }

        public void Tick(ActorContext ctx, PearlView[] pearls)
        {
            float now = ctx.Time;
            Simulation sim = ctx.Sim;
            for (int k = 0; k < BonusTypes.Count; k++)
            {
                indicator[k] = false;
                var type = (BonusType)k;
                Bonus bonus = sim.BonusOnField(type);
                if (bonus != last[k])
                {
                    if (bonus != null && spawnStart[k] < now - RingView.PopSeconds) spawnStart[k] = now;
                    last[k] = bonus;
                }
                if (bonus != null && ctx.Overlays != null)
                {
                    var pos = new Vector2((float)bonus.Pos.X, (float)bonus.Pos.Y + RingView.Bob * Mathf.Sin(2f * Mathf.PI * RingView.BobHz * now));
                    float scale = RingView.PopScale(now - spawnStart[k]);
                    float remaining = (float)(bonus.ExpireTime - sim.Time);
                    float opacity = 1f;
                    if (remaining < BlinkSeconds)
                    {
                        float hz = remaining < BlinkSeconds * 0.5f ? 6f : 3f;
                        opacity = 0.35f + 0.65f * (Mathf.Sin(now * Mathf.PI * 2f * hz) > 0f ? 1f : 0.4f);
                    }
                    // Rule v2.1: only a player whose own skills carry the bonus picks it up. In the game the field bonuses
                    // are shared (every participant carries the human's values), so the human can always take what is on
                    // the field; in a config where it cannot, the bonus is drawn faint, without its halo or its edge icon,
                    // so it does not read as something to go and get.
                    bool usable = HumanCanPick(ctx, type);
                    DrawBonus(ctx, type, pos, scale, now, usable ? opacity : opacity * UnusableOpacity, usable);
                    lastPos[k] = pos;
                    if (usable) TickIndicator(ctx, k, type, new Vector2((float)bonus.Pos.X, (float)bonus.Pos.Y));
                }
                if (flying[k])
                {
                    int target = flyTarget[k];
                    float u = (now - flyStart[k]) / RingView.FlySeconds;
                    if (u >= 1f || target < 0 || pearls == null || target >= pearls.Length || pearls[target] == null || !pearls[target].WasVisible)
                    {
                        flying[k] = false;
                    }
                    else if (ctx.Overlays != null)
                    {
                        float e = 1f - (1f - u) * (1f - u);
                        Vector2 pos = Vector2.Lerp(flyFrom[k], pearls[target].LastPosition, e);
                        float to = (pearls[target].LastRadius + RingView.FlyGap) / RingView.CenterRadius;
                        DrawBonus(ctx, type, pos, Mathf.Lerp(1f, to, e), now, 1f - 0.3f * u, false);
                    }
                }
            }
        }

        /// <summary>Opacity factor of a bonus on the field that the human cannot pick up (it does not own that skill).</summary>
        public const float UnusableOpacity = 0.4f;

        /// <summary>
        /// Rule v2.1: true when the session has no human (attract, every bonus is shown plainly) or when the human can
        /// pick up a bonus of that type (SimView.CanPickBonus: its own skills in a per-player round, always under the
        /// round's global rules).
        /// </summary>
        public static bool HumanCanPick(ActorContext ctx, BonusType type)
        {
            int h = ctx.Human;
            if (h < 0 || h >= ctx.Sim.Players.Count) return true;
            return ctx.Sim.View.CanPickBonus(h, type);
        }

        private void TickIndicator(ActorContext ctx, int k, BonusType type, Vector2 target)
        {
            int h = ctx.Human;
            if (h < 0 || h >= ctx.Sim.Players.Count || !ctx.HasCamera) return;
            PlayerState p = ctx.Sim.Players[h];
            if (!p.Alive || p.Spark != null) return;
            Vector2 head = ctx.Session.RenderPos(h);
            if ((target - head).sqrMagnitude > IndicatorDistance * IndicatorDistance) return;
            if (ctx.IsOnScreen(target, -0.3f)) return;
            if (!ctx.EdgePlacement(target, out Vector2 edge, out Vector2 dir)) return;
            RingIndicator.DrawAt(ctx, edge, dir, ctx.RealTime, ColorOf(type));
            indicator[k] = true;
        }

        /// <summary>Draws one bonus (the ring frame, its halo and its symbol) at pos into the overlay batch.</summary>
        public static void DrawBonus(ActorContext ctx, BonusType type, Vector2 pos, float scale, float now, float opacity, bool halo)
        {
            if (scale <= 0.01f) return;
            Color color = ColorOf(type);
            if (halo)
            {
                float hh = 1.35f * scale;
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 3.1f);
                ctx.Overlays.AddOverlay(pos, new Vector2(hh, hh), 0f, OverlayShape.Halo,
                                        new Vector3(RingView.CenterRadius * scale / hh, 0.26f * scale / hh, 0f),
                                        color, (0.24f + 0.12f * pulse) * opacity, ctx.Lobes);
            }
            float half = (RingView.CenterRadius + RingView.TubeHalfWidth + 0.2f) * scale;
            float tilt = 0.86f + 0.05f * Mathf.Sin(now * 1.15f);
            ctx.Overlays.AddOverlay(pos, new Vector2(half, half * tilt), now * RingView.SpinRadPerSecond, OverlayShape.Ring,
                                    new Vector3(RingView.CenterRadius * scale / half, RingView.TubeHalfWidth * scale / half, 0.42f),
                                    color, opacity, 2f);
            if (type == BonusType.Boost)
            {
                // Two chevrons pointing up, one above the other: a bolt-like "faster" mark.
                float c = 0.34f * scale;
                var up = new Vector2(0f, 1f);
                float angle = Mathf.PI * 0.5f;
                ctx.Overlays.AddOverlay(pos + up * (0.17f * scale), new Vector2(c, c), angle, OverlayShape.Chevron,
                                        new Vector3(0.14f, 0.1f, 0.6f), color, opacity, ctx.Lobes);
                ctx.Overlays.AddOverlay(pos - up * (0.13f * scale), new Vector2(c, c), angle, OverlayShape.Chevron,
                                        new Vector3(0.14f, 0.1f, 0.6f), color, opacity, ctx.Lobes);
            }
            else if (type == BonusType.Bomb)
            {
                DrawBombSymbol(ctx, pos, scale, now, opacity);
            }
            else
            {
                // A glossy bubble: the shield film, steady (no pop).
                float r = 0.36f * scale;
                float filmHalf = r / 0.86f;
                ctx.Overlays.AddOverlay(pos, new Vector2(filmHalf, filmHalf), 0f, OverlayShape.Film,
                                        new Vector3(0.86f, 0.3f, 0f), color, opacity, ctx.Lobes);
            }
        }

        /// <summary>Radius of the bomb's body (world units at scale 1), inside the ring frame's inner edge (0.36 u).</summary>
        public const float BombBodyRadius = 0.235f;

        // Rule v2.5: the bomb inside its ring frame. Every offset is in world units at scale 1, from the bonus center. The
        // body sits a little low and left so the fuse, rising to the upper right, ends at the ring's inner edge.
        private static void DrawBombSymbol(ActorContext ctx, Vector2 pos, float scale, float now, float opacity)
        {
            Vector2 body = pos + new Vector2(-0.02f, -0.045f) * scale;
            float rb = BombBodyRadius * scale;
            // A thin warm rim under the dark body: it separates the body from dark grounds (navy, charred black, crystal).
            AddDisc(ctx, body, rb + 0.035f * scale, BombColor, opacity);
            AddDisc(ctx, body, rb, BombBodyColor, opacity);
            // Glossy highlight on the upper left: a soft sheen and a small bright spot.
            Vector2 shine = body + new Vector2(-0.08f, 0.08f) * scale;
            float sheenHalf = 0.13f * scale;
            ctx.Overlays.AddOverlay(shine, new Vector2(sheenHalf, sheenHalf), 0f, OverlayShape.Halo,
                                    new Vector3(0f, 0.45f, 0f), BombHighlightColor, 0.35f * opacity, ctx.Lobes);
            AddDisc(ctx, shine + new Vector2(-0.005f, 0.005f) * scale, 0.04f * scale, BombHighlightColor, 0.85f * opacity);
            // The fuse cap at the top right of the body, then a short fuse curving to the right.
            AddDisc(ctx, pos + new Vector2(0.138f, 0.143f) * scale, 0.065f * scale, new Color(0.06f, 0.06f, 0.075f, 1f), opacity);
            AddDisc(ctx, pos + new Vector2(0.17f, 0.20f) * scale, 0.032f * scale, BombFuseColor, opacity);
            AddDisc(ctx, pos + new Vector2(0.215f, 0.235f) * scale, 0.032f * scale, BombFuseColor, opacity);
            // The spark: a flickering warm glow and a hot core whose size flickers with it.
            float flicker = 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(now * 31f) * Mathf.Sin(now * 17f + 1.3f));
            Vector2 spark = pos + new Vector2(0.245f + 0.008f * Mathf.Sin(now * 23f), 0.255f + 0.008f * Mathf.Cos(now * 19f)) * scale;
            float glowHalf = 0.17f * scale * (0.8f + 0.4f * flicker);
            ctx.Overlays.AddOverlay(spark, new Vector2(glowHalf, glowHalf), 0f, OverlayShape.Halo,
                                    new Vector3(0f, 0.5f, 0f), Color.Lerp(BombColor, BombSparkColor, 0.4f), 0.8f * flicker * opacity, ctx.Lobes);
            AddDisc(ctx, spark, (0.03f + 0.022f * flicker) * scale, BombSparkColor, opacity);
        }

        // A flat disc of the given world radius (the Overlay Disc shape, sized so its edge stays inside the quad border).
        private static void AddDisc(ActorContext ctx, Vector2 center, float radius, Color color, float opacity)
        {
            float half = radius / 0.9f;
            ctx.Overlays.AddOverlay(center, new Vector2(half, half), 0f, OverlayShape.Disc, new Vector3(0.9f, 0f, 0f), color, opacity, ctx.Lobes);
        }
    }
}
