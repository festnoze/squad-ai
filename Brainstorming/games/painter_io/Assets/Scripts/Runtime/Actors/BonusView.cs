// Rule v2.0 (contract 35): the field bonuses (Boost, Shield). Drawn through the ring view's path (the same Overlay quad batch,
// the ring's frame, bob, pop-in, halo and fly-to-the-picker), with a distinct color and a simple symbol per type: Boost is a
// yellow double chevron (bolt-like, "faster"), Shield is a blue glossy bubble (the shield film). No new shader: only the existing
// Overlay shapes Ring, Halo, Chevron and Film. An off-screen bonus within 24 u of the human gets a tinted edge icon like the ring.
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class BonusView
    {
        /// <summary>Linear colors of the two bonuses (Boost yellow, Shield blue; both below sRGB luma 235).</summary>
        public static readonly Color BoostColor = new Color(1f, 0.72f, 0.06f, 1f);
        public static readonly Color ShieldColor = new Color(0.20f, 0.52f, 1f, 1f);

        /// <summary>The bonus blinks in its last BlinkSeconds on the field (it is about to vanish).</summary>
        public const float BlinkSeconds = 4f;

        /// <summary>Screen-edge icons show for a bonus within this distance of the human (world units).</summary>
        public const float IndicatorDistance = 24f;

        private readonly Bonus[] last = new Bonus[2];
        private readonly Vector2[] lastPos = new Vector2[2];
        private readonly float[] spawnStart = { -100f, -100f };
        private readonly bool[] flying = new bool[2];
        private readonly float[] flyStart = new float[2];
        private readonly int[] flyTarget = { -1, -1 };
        private readonly Vector2[] flyFrom = new Vector2[2];

        /// <summary>True when the edge icon of that bonus type is drawn this frame (tests).</summary>
        public bool IndicatorVisible(BonusType type) => indicator[(int)type];

        private readonly bool[] indicator = new bool[2];

        public static Color ColorOf(BonusType type) => type == BonusType.Boost ? BoostColor : ShieldColor;

        public void Reset()
        {
            for (int k = 0; k < 2; k++)
            {
                last[k] = null;
                spawnStart[k] = -100f;
                flying[k] = false;
                indicator[k] = false;
            }
        }

        public void OnSpawned(int type, float now)
        {
            if (type < 0 || type > 1) return;
            spawnStart[type] = now;
        }

        public void OnPicked(int type, int player, float now)
        {
            if (type < 0 || type > 1) return;
            flying[type] = true;
            flyStart[type] = now;
            flyTarget[type] = player;
            flyFrom[type] = lastPos[type];
        }

        public void Tick(ActorContext ctx, PearlView[] pearls)
        {
            float now = ctx.Time;
            Simulation sim = ctx.Sim;
            for (int k = 0; k < 2; k++)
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
                        float to = (pearls[target].LastRadius + ChargeRing.Gap) / RingView.CenterRadius;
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
            else
            {
                // A glossy bubble: the shield film, steady (no pop).
                float r = 0.36f * scale;
                float filmHalf = r / 0.86f;
                ctx.Overlays.AddOverlay(pos, new Vector2(filmHalf, filmHalf), 0f, OverlayShape.Film,
                                        new Vector3(0.86f, 0.3f, 0f), color, opacity, ctx.Lobes);
            }
        }
    }
}
