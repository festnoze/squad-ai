// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4, agent BS): the camera of the SLALOM, called by CameraRig for a
// level whose BonusLevelView.Camera is Runner. Close: about 16 u across in portrait at the start, a little wider as the
// speed rises (ramp and turbo), the pawn in the lower third, x following the pawn softly with a light look-ahead toward
// the centre of the corridor further up (the next bend). The pure functions are tested in EditMode (SlalomSessionTests).
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class SlalomCamera
    {
        /// <summary>Visible width (u, portrait) at the start factor and at most; width added per unit of speed factor.</summary>
        public const float StartViewWidth = 16f, TopViewWidth = 21f, WidthPerFactor = 2.2f;

        /// <summary>Landscape: the visible height as a multiple of the view width (a desktop window sees the corridor and its banks).</summary>
        public const float LandscapeHeightPerWidth = 1.5f;

        /// <summary>The camera centre is Ahead x the half height above the pawn: the pawn sits at about 29 % of the screen height.</summary>
        public const float Ahead = 0.42f;

        /// <summary>The look-ahead point (share of the half height above the pawn) and how much the view leans toward the corridor centre there.</summary>
        public const float LookAheadShare = 0.7f, LookAheadBlend = 0.35f;

        /// <summary>The farthest the view centre leans off the pawn, as a share of the visible width.</summary>
        public const float MaxLean = 0.28f;

        /// <summary>Half-lives (s): the x lean, the width; the CameraRig spring on top (HalfLife).</summary>
        public const float XHalfLife = 0.12f, WidthHalfLife = 0.4f, HalfLife = 0.05f;

        private static GameSession smoothedFor;
        private static float width, leanX;

        /// <summary>The visible width (u, portrait) for a speed factor (the ramp times a turbo).</summary>
        public static float ViewWidthFor(double speedFactor)
        {
            float w = StartViewWidth + (float)(speedFactor - BonusTrack.StartFactor) * WidthPerFactor;
            return Mathf.Clamp(w, StartViewWidth, TopViewWidth);
        }

        /// <summary>Orthographic size that shows that width in portrait (aspect &lt;= 1), or LandscapeHeightPerWidth x it tall in landscape.</summary>
        public static float OrthoFor(float viewWidth, float aspect)
        {
            if (!(aspect > 0f)) aspect = 9f / 16f;
            return aspect <= 1f ? 0.5f * viewWidth / aspect : 0.5f * viewWidth * LandscapeHeightPerWidth;
        }

        /// <summary>
        /// The goal of the camera centre and its orthographic size this frame (snap: no smoothing, a new level or a
        /// snap of the rig). False when the session is not a slalom.
        /// </summary>
        public static bool Frame(GameSession s, float aspect, float dt, bool snap, out Vector2 goal, out float ortho)
        {
            goal = Vector2.zero;
            ortho = OrthoFor(StartViewWidth, aspect);
            if (s == null || s.Sim == null || s.HumanIndex < 0) return false;
            Simulation sim = s.Sim;
            PlayerState p = sim.Players[s.HumanIndex];
            Vector2 head = p.Alive ? s.RenderPos(s.HumanIndex) : new Vector2((float)p.Pos.X, (float)p.Pos.Y);
            double factor = sim.Config.SpeedRampAt(sim.Time) * (p.BoostEnd > sim.Time ? sim.Config.BoostSpeedFactor : 1.0);
            float wanted = ViewWidthFor(factor);
            if (snap || smoothedFor != s)
            {
                smoothedFor = s;
                width = wanted;
                leanX = 0f;
            }
            else width = Smooth(width, wanted, WidthHalfLife, dt);
            ortho = OrthoFor(width, aspect);

            float lean = 0f;
            BonusTrack track = SlalomLevel.TrackOf(s);
            if (track != null)
            {
                float lookX = (float)track.CenterAt(head.y + ortho * LookAheadShare);
                lean = Mathf.Clamp((lookX - head.x) * LookAheadBlend, -MaxLean * width, MaxLean * width);
            }
            leanX = snap ? lean : Smooth(leanX, lean, XHalfLife, dt);
            goal = new Vector2(head.x + leanX, head.y + ortho * Ahead);
            return true;
        }

        private static float Smooth(float current, float target, float halfLife, float dt)
        {
            if (!(halfLife > 0f) || !(dt > 0f)) return target;
            return Mathf.Lerp(target, current, Mathf.Pow(0.5f, dt / halfLife));
        }
    }
}
