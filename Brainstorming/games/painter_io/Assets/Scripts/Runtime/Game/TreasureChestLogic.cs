// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the chest of the treasure maze in the running session,
// without any rendering (TreasureMazeDriver draws it; EditMode tests drive it alone). Each frame it checks whether the
// human's head touches the chest (TreasureChestPayout.TryOpen, the simulation's position, never after the level ended).
// The frame it opens: it asks the level to end after the opening sequence (endLevel, GameDirector.EndBonusLevel with
// freeze in the game), then pays, frame by frame, what the sequence has made due (TreasureChestPayout.DueAt of the
// unscaled seconds since the opening) through GameSession.AddBonusExtraCoins, so the HUD counter rolls up with the show.
// Flush pays whatever is still due at once (the driver's end); nothing is ever paid twice.
using System;
using PainterIO.Core;

namespace PainterIO.Runtime
{
    public sealed class TreasureChestLogic
    {
        private readonly GameSession session;
        private readonly Func<float, bool> endLevel;

        /// <summary>
        /// The chest of that session at chest. endLevel(beatSeconds) is called once, the frame the chest opens, with the
        /// length of the opening sequence; null = nothing to call (tests).
        /// </summary>
        public TreasureChestLogic(GameSession session, Vec2d chest, Func<float, bool> endLevel)
        {
            this.session = session;
            this.endLevel = endLevel;
            double duration = session != null && session.Sim != null ? session.Sim.Config.RoundDuration : BonusLevelRules.MazeDuration;
            Payout = new TreasureChestPayout(chest, duration);
        }

        public GameSession Session => session;

        public TreasureChestPayout Payout { get; }

        public bool Opened => Payout.Opened;

        /// <summary>Unscaled seconds since the opening (-1 before).</summary>
        public float SequenceTime { get; private set; } = -1f;

        /// <summary>Coins paid so far through GameSession.AddBonusExtraCoins.</summary>
        public int Paid { get; private set; }

        /// <summary>The answer of endLevel at the opening (true without endLevel).</summary>
        public bool EndAccepted { get; private set; }

        /// <summary>
        /// One frame (unscaledDt: the unscaled seconds since the last frame). True only the frame the chest opens.
        /// </summary>
        public bool Tick(float unscaledDt)
        {
            if (session == null || session.IsClosed || session.Sim == null) return false;
            bool openedNow = false;
            if (!Payout.Opened)
            {
                Simulation sim = session.Sim;
                int h = session.HumanIndex;
                if (h < 0 || h >= sim.Players.Count) return false;
                PlayerState p = sim.Players[h];
                if (!p.Alive || session.AwaitingStart && sim.Time <= 0.0) return false;
                if (!Payout.TryOpen(p.Pos, sim.Time, sim.Ended)) return false;
                openedNow = true;
                SequenceTime = 0f;
                EndAccepted = endLevel == null || endLevel((float)Payout.SequenceSeconds + 0.05f);
            }
            else if (unscaledDt > 0f && !float.IsNaN(unscaledDt))
            {
                SequenceTime += Math.Min(unscaledDt, 0.25f);
            }
            PayDue();
            return openedNow;
        }

        /// <summary>Pays at once whatever the opening still owes (no-op when the chest is closed or everything is paid).</summary>
        public void Flush()
        {
            if (!Payout.Opened || session == null) return;
            int owed = Payout.Total - Paid;
            if (owed <= 0) return;
            session.AddBonusExtraCoins(owed);
            Paid = Payout.Total;
        }

        private void PayDue()
        {
            if (!Payout.Opened) return;
            int due = Payout.DueAt(SequenceTime);
            if (due <= Paid) return;
            session.AddBonusExtraCoins(due - Paid);
            Paid = due;
        }
    }
}
