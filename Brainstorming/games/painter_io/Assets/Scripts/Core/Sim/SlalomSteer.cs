// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 4): the control of the SLALOM bonus level, a deterministic Core rule that
// is off in every other round (SimConfig.Slalom null, the default, not hashed: nothing below is ever read then).
//
// The pawn runs forward (+y) by itself at its tick speed (PawnSpeed x every speed factor, the speed ramp and a turbo
// included). The player only places it sideways: its controller (ISlalomPilot, ExternalController.TargetX) hands the
// simulation a target x, and each tick the head moves toward that x by at most LateralSpeed x Dt (and at most the
// forward step x tan(ConeHalfAngleDeg), so the heading always stays within the cone around +y), ON TOP of its forward
// step: steering never costs forward speed. Once the target is reached the head goes straight. No target (null) = keep
// the current x. The heading of the tick is the direction of that move (the turn rate does not apply).
//
// Walls: the move goes through Arena.Step in sub-steps of at most MaxSubStep (u) with no hold angle, so a head that
// meets a wall slides along it at full speed; when the sideways part would make the head lose its forward progress (a
// push across a wall that leans against it), that sub-step drops the sideways part and runs straight ahead, sliding
// along the wall. With every wall face within about 35 degrees of +y (BonusTrack) nothing can hold the head.
//
// Turbo: a head whose position at tick start lies in one of the Turbos zones gets (or keeps) the Boost until
// t0 + TurboSeconds (PlayerState.BoostEnd, BoostStarted when it was not boosted yet), so its speed is multiplied by
// SimConfig.BoostSpeedFactor from the next tick on, and the usual Boost aura and sound play.
using System;

namespace PainterIO.Core
{
    /// <summary>Rule v2.15: a controller that places its pawn sideways in the slalom (SimConfig.Slalom).</summary>
    public interface ISlalomPilot
    {
        /// <summary>The x (u) the head should reach this tick; null = keep its current x (run straight).</summary>
        double? SlalomTargetX(SimView view, int playerIndex);
    }

    /// <summary>Rule v2.15: the free x span of a corridor that runs along +y, for a head centre (clearance included).</summary>
    public interface ISlalomCorridor
    {
        /// <summary>
        /// The narrowest x range a head centre can take for every y in [y0, y1] (the corridor walls with their clearance
        /// taken off). False when the corridor has no span there (outside of it).
        /// </summary>
        bool SpanAt(double y0, double y1, out double left, out double right);
    }

    /// <summary>Rule v2.15: an axis-aligned turbo zone on the floor of the slalom.</summary>
    public readonly struct SlalomTurbo
    {
        public readonly double X0, X1, Y0, Y1;

        public SlalomTurbo(double x0, double x1, double y0, double y1)
        {
            X0 = Math.Min(x0, x1);
            X1 = Math.Max(x0, x1);
            Y0 = Math.Min(y0, y1);
            Y1 = Math.Max(y0, y1);
        }

        public bool Contains(Vec2d p) => p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1;

        public Vec2d Center => new Vec2d(0.5 * (X0 + X1), 0.5 * (Y0 + Y1));
    }

    /// <summary>
    /// Rule v2.15: the slalom control (SimConfig.Slalom; null = off). Treat an instance as immutable once a Simulation
    /// uses it (SimConfig.Clone shares the reference).
    /// </summary>
    public sealed class SlalomSteer
    {
        /// <summary>Largest sideways speed of the head (u/s).</summary>
        public double LateralSpeed = 40.0;

        /// <summary>Largest angle (degrees) between the heading and +y: the sideways move never exceeds step x tan of it.</summary>
        public double ConeHalfAngleDeg = 75.0;

        /// <summary>Longest sub-step (u) of the move through the arena (keeps every wall slide exact at any tick rate).</summary>
        public double MaxSubStep = 0.4;

        /// <summary>A sub-step that lost more than this share of its forward part at a bend of the wall finishes it from there.</summary>
        public const double CornerRetryShare = 0.25;

        /// <summary>Turbo zones (null or empty = none).</summary>
        public SlalomTurbo[] Turbos;

        /// <summary>Seconds of Boost a turbo zone gives (counted from the tick start where the head is in the zone).</summary>
        public double TurboSeconds = 1.3;

        /// <summary>tan(ConeHalfAngleDeg).</summary>
        public double TanCone => Math.Tan(ConeHalfAngleDeg * (Math.PI / 180.0));

        /// <summary>True with at least one turbo zone.</summary>
        public bool HasTurbos => Turbos != null && Turbos.Length > 0;

        /// <summary>Null when the values are usable, else what is wrong.</summary>
        public string Validate()
        {
            if (!(LateralSpeed > 0.0) || double.IsInfinity(LateralSpeed)) return "LateralSpeed must be finite and > 0";
            if (!(ConeHalfAngleDeg > 0.0) || !(ConeHalfAngleDeg < 89.0)) return "ConeHalfAngleDeg must lie in (0, 89)";
            if (!(MaxSubStep > 0.0) || double.IsInfinity(MaxSubStep)) return "MaxSubStep must be finite and > 0";
            if (HasTurbos && (!(TurboSeconds > 0.0) || double.IsInfinity(TurboSeconds))) return "TurboSeconds must be finite and > 0";
            return null;
        }

        /// <summary>
        /// The longest displacement of one tick as a multiple of PawnSpeed x Dt, given the largest speed factor of the
        /// round without the slalom (the HeadGrace check of the Simulation): a turbo multiplies it by boostFactor, and
        /// the sideways move (at most LateralSpeed x Dt, at most the step x tan of the cone) adds to it.
        /// </summary>
        public double MaxDisplacementFactor(double maxFactor, double pawnSpeed, double boostFactor)
        {
            double f = maxFactor;
            if (HasTurbos && boostFactor > 1.0) f *= boostFactor;
            double lateral = pawnSpeed > 0.0 ? Math.Min(LateralSpeed / pawnSpeed, f * TanCone) : f * TanCone;
            return Math.Sqrt(f * f + lateral * lateral);
        }

        /// <summary>
        /// The sideways move (u) of one tick for a head at x: target - x clamped to the largest move of the tick
        /// (LateralSpeed x dt, and step x tan of the cone). 0 without a target.
        /// </summary>
        public double LateralStep(double x, double? target, double step, double dt)
        {
            if (!target.HasValue || double.IsNaN(target.Value) || double.IsInfinity(target.Value)) return 0.0;
            double reach = Math.Min(LateralSpeed * dt, Math.Abs(step) * TanCone);
            double dx = target.Value - x;
            if (dx > reach) return reach;
            if (dx < -reach) return -reach;
            return dx;
        }

        /// <summary>True when p lies in a turbo zone.</summary>
        public bool InTurbo(Vec2d p)
        {
            if (Turbos == null) return false;
            for (int k = 0; k < Turbos.Length; k++)
            {
                if (Turbos[k].Contains(p)) return true;
            }
            return false;
        }

        /// <summary>
        /// One tick of a head from a: forward step along +y plus the sideways move, through the arena in sub-steps of at
        /// most MaxSubStep with no hold angle. A sub-step that would lose more than half of its forward progress (a push
        /// across a leaning wall) runs straight ahead instead; one stopped at a bend of the wall finishes its forward part
        /// along the next segment (CornerRetryShare). Returns the end point.
        /// </summary>
        public Vec2d Move(Arena arena, Vec2d a, double step, double lateral)
        {
            double length = Math.Sqrt(step * step + lateral * lateral);
            if (!(length > 0.0)) return arena.Step(a, Vec2d.Zero, 0.0);
            int count = (int)Math.Ceiling(length / MaxSubStep);
            if (count < 1) count = 1;
            if (count > 64) count = 64;
            double fx = lateral / count, fy = step / count;
            Vec2d q = a;
            for (int k = 0; k < count; k++)
            {
                Vec2d b = arena.Step(q, new Vec2d(fx, fy), 0.0);
                if (fy > 0.0 && fx != 0.0 && b.Y - q.Y < 0.5 * fy) b = arena.Step(q, new Vec2d(0.0, fy), 0.0);
                // A slide that stopped against the next segment of the wall (a bend of the outline, where a plain slide is
                // held) finishes the forward part of the sub-step from there by following the wall upward
                // (Arena.FollowBorder, which turns at the bends). A plain slide along a wall of at most 35 degrees keeps
                // more than 1 - CornerRetryShare of it and is left as it is.
                double missing = fy - (b.Y - q.Y);
                if (fy > 0.0 && missing > CornerRetryShare * fy)
                {
                    Vec2d along = arena.OutwardNormal(b).Perp();
                    Vec2d c = arena.FollowBorder(b, missing, along.Y >= 0.0 ? 1 : -1, out _);
                    if (c.Y > b.Y) b = c;
                }
                q = b;
            }
            return q;
        }
    }
}
