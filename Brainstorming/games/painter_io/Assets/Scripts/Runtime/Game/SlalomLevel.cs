// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4, agent BS): the runtime entry points of the SLALOM. The track
// of a slalom session (registered by BonusLevelSession.CreateRunner, read by the camera and the driver), the
// BonusLevelView.Attach hook that adds SlalomDriver to the level's host object, and the numbers of the runtime side.
using System.Runtime.CompilerServices;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class SlalomLevel
    {
        /// <summary>Range (u) within which the cheap wall distance of the track is exact (more than BonusGround.WallRange).</summary>
        public const double WallDistanceRange = 3.0;

        /// <summary>Seconds between crossing the finish line and the results (the celebration; the pawn keeps running).</summary>
        public const float FinishBeatSeconds = 1.8f;

        private static readonly ConditionalWeakTable<GameSession, BonusTrack> Tracks = new ConditionalWeakTable<GameSession, BonusTrack>();

        /// <summary>Remembers the track of a slalom session (BonusLevelSession.CreateRunner).</summary>
        public static void Register(GameSession session, BonusTrack track)
        {
            if (session == null || track == null) return;
            Tracks.Remove(session);
            Tracks.Add(session, track);
        }

        /// <summary>The track of a slalom session; null for any other session.</summary>
        public static BonusTrack TrackOf(GameSession session)
        {
            return session != null && Tracks.TryGetValue(session, out BonusTrack track) ? track : null;
        }

        /// <summary>True for a session that runs the slalom control (SimConfig.Slalom).</summary>
        public static bool IsSlalom(GameSession session)
        {
            return session != null && !session.IsClosed && session.Sim != null && session.Sim.Config.Slalom != null;
        }

        /// <summary>BonusLevelView.Attach of the slalom: the driver (gates, finish, streak, celebration) on the level's host.</summary>
        public static void Attach(GameSession session, GameObject host)
        {
            if (session == null || host == null) return;
            BonusTrack track = TrackOf(session);
            if (track == null) return;
            host.AddComponent<SlalomDriver>().Bind(session, track);
        }
    }
}
