// Bonus level (rule v2.7, docs/BONUS_LEVEL_PLAN.md section 9): the session of a bonus level and the haul read back from
// it. A free run on an "infinite" field: the human alone (the usual ExternalController, so SteeringInput, the camera, the
// pause and the ready gate work as in a round) at the centre of a square too big for the pawn to reach its edge in the
// level (BonusLevelRules.ArenaHalfSizeFor of the plain pawn speed), owned entirely by the human, so its head is always
// Home and nothing can eliminate it; the coins of CollectibleLayout.CoinFieldForLevel lie around the start; the level ends
// at TimeUp (BonusLevelRules.Duration). No speed-raising skill applies in the level (Conduction, the kill speed boost,
// the border ride, the Boost, a pawn speed factor), so the pawn speed is the plain PawnSpeed and the edge stays out of
// reach. The config is built from scratch, never through GameSession.RoundConfig (the round time, the country size rule, the
// field bonuses and the conquest goal of a round do not apply).
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>Rule v2.11: what the camera does in a bonus level.</summary>
    public enum BonusCamera
    {
        /// <summary>The usual follow of the pawn.</summary>
        Follow = 0,
        /// <summary>Fixed: the whole BonusLevelView.Area is on screen (the maze, seen from far above).</summary>
        Fit = 1,
        /// <summary>The runner: x locked on the middle of BonusLevelView.Area, the pawn in the lower part of the view.</summary>
        Runner = 2,
        /// <summary>Follows the pawn inside the arena with a fixed, wide view of BonusLevelView.ViewWidth (the loop level: the clusters must be seen to plan a loop).</summary>
        Wide = 3,
    }

    /// <summary>Rule v2.11: how a bonus level is shown (GameSession.LevelView; null = the open field of rule v2.7).</summary>
    public sealed class BonusLevelView
    {
        public BonusCamera Camera;

        /// <summary>World rectangle of the walled play area (the maze, the track); empty without walls.</summary>
        public Rect Area;

        /// <summary>True: the animated bonus ground covers the level. False: the usual composite (the loop level paints domains).</summary>
        public bool Ground = true;

        /// <summary>True: the ground draws the walls of the arena outline (BonusGround's wall map).</summary>
        public bool Walls;

        /// <summary>Camera Wide: the visible width (u) in portrait (the visible height in landscape).</summary>
        public float ViewWidth;
    }

    public static class BonusLevelSession
    {
        /// <summary>Visible width (u) of the loop level in portrait: most of its 48 u arena, so the clusters can be seen.</summary>
        public const float LoopViewWidth = 30f;

        /// <summary>Most cells per side of the runner's ownership grid: its track is long and narrow, so the cells stay well under the arena margin.</summary>
        public const int RunnerGridCells = 1024;

        /// <summary>
        /// Test and launch hook: the mode CreateForLevel plays whatever the level index; null (the default) = the launch
        /// flag "-bonusmode field|runner|maze|loop", else the rotation of BonusLevelRules.ModeOf.
        /// </summary>
        public static BonusLevelMode? ForcedMode { get; set; }

        /// <summary>The mode CreateForLevel plays for that level index (see ForcedMode).</summary>
        public static BonusLevelMode ModeFor(int levelIndex)
        {
            if (ForcedMode.HasValue) return ForcedMode.Value;
            string flag = LaunchArgs.Value("-bonusmode");
            if (!string.IsNullOrEmpty(flag) && Enum.TryParse(flag, true, out BonusLevelMode mode) && Enum.IsDefined(typeof(BonusLevelMode), mode))
                return mode;
            return BonusLevelRules.ModeOf(Math.Max(0, levelIndex));
        }

        /// <summary>Rule v2.11: the bonus level of that index in the mode of ModeFor (what GameDirector plays).</summary>
        public static GameSession CreateForLevel(int levelIndex) => Create(levelIndex, ModeFor(levelIndex));

        /// <summary>
        /// Rule v2.11: a bonus level session of that index in that mode. Every mode: the human alone (ExternalController),
        /// nothing can eliminate it, no field bonus, no speed skill, CountsForStats false, IsBonusLevel true, the session
        /// waits at the ready gate; the coins are items of kind Credit and the level ends at time up
        /// (BonusLevelRules.DurationOf). Field: Create(levelIndex), the open field of rule v2.7. Runner: the track of
        /// BonusTrack (the arena is its outline, all of it the human's), the speed ramp of the track and the steering cone.
        /// Maze: the maze of BonusMaze (the arena is its outline, all of it the human's), the camera fixed on the whole
        /// maze. Loop: the small classic arena of BonusLoopField, neutral around the usual start disc, where a coin lying
        /// on the human's domain is taken (SimConfig.CollectByDomain) and crossing its own trail is safe.
        /// </summary>
        public static GameSession Create(int levelIndex, BonusLevelMode mode)
        {
            int index = Math.Max(0, levelIndex);
            switch (mode)
            {
                case BonusLevelMode.Runner: return CreateRunner(index);
                case BonusLevelMode.Maze: return CreateMaze(index);
                case BonusLevelMode.Loop: return CreateLoop(index);
                default: return Create(levelIndex);
            }
        }

        private static GameSession CreateRunner(int index)
        {
            SimConfig config = Config(index);
            double duration = BonusLevelRules.DurationOf(BonusLevelMode.Runner);
            BonusTrack track = BonusTrack.Generate(config.Seed, config.PawnSpeed, duration);
            config.ArenaHalfSize = track.ArenaHalfSize;
            config.ArenaCornerRadius = 0.0;
            config.ArenaBoundary = new ArenaPolygon(track.Outline, track.Start);
            config.CellSize = Math.Max(Tuning.CellSize, 2.0 * track.ArenaHalfSize / RunnerGridCells);
            config.RoundDuration = duration;
            config.SpeedRampStart = BonusTrack.StartFactor;
            config.SpeedRampEnd = BonusTrack.EndFactor;
            config.SpeedRampSeconds = duration;
            var controller = new ExternalController
            {
                ConeAxis = track.StartHeading, ConeHalfAngle = BonusTrack.ConeHalfAngleDeg * Math.PI / 180.0,
            };
            var view = new BonusLevelView
            {
                Camera = BonusCamera.Runner, Walls = true,
                Area = new Rect((float)-BonusTrack.HalfWidth, (float)track.Bottom, (float)(2.0 * BonusTrack.HalfWidth), (float)(track.Top - track.Bottom)),
            };
            return Build(config, track.Start, track.StartHeading, true, track.Coins, controller, index, BonusLevelMode.Runner, view);
        }

        private static GameSession CreateMaze(int index)
        {
            SimConfig config = Config(index);
            BonusMaze maze = BonusMaze.Generate(config.Seed);
            config.ArenaHalfSize = BonusMaze.ArenaHalfSize;
            config.ArenaCornerRadius = 0.0;
            config.ArenaBoundary = new ArenaPolygon(maze.Outline, maze.Start);
            config.CellSize = Tuning.CellSize;
            config.RoundDuration = BonusLevelRules.DurationOf(BonusLevelMode.Maze);
            var view = new BonusLevelView
            {
                Camera = BonusCamera.Fit, Walls = true,
                Area = new Rect((float)(-0.5 * BonusMaze.Width), (float)(-0.5 * BonusMaze.Height), (float)BonusMaze.Width, (float)BonusMaze.Height),
            };
            return Build(config, maze.Start, maze.StartHeading, true, maze.Coins, new ExternalController(), index, BonusLevelMode.Maze, view);
        }

        private static GameSession CreateLoop(int index)
        {
            SimConfig config = Config(index);
            config.ArenaHalfSize = BonusLoopField.ArenaHalfSize;
            config.ArenaCornerRadius = Math.Min(Tuning.ArenaCornerRadius, BonusLoopField.ArenaHalfSize);
            config.ArenaBoundary = null;
            config.CellSize = Tuning.CellSize;
            config.StartDiscRadius = Tuning.StartDiscRadius;
            config.RoundDuration = BonusLevelRules.DurationOf(BonusLevelMode.Loop);
            config.CollectByDomain = true;
            // Nothing eliminates the pawn: alone, and crossing its own trail is safe whatever the tree says.
            config.SelfCrossAllowed = true;
            if (config.Skills != null && config.Skills.Length > 0 && config.Skills[0] != null) config.Skills[0].SelfCross = true;
            var view = new BonusLevelView { Camera = BonusCamera.Wide, ViewWidth = LoopViewWidth, Ground = false, Walls = false };
            return Build(config, Vec2d.Zero, 0.5 * Math.PI, false, BonusLoopField.Generate(config.Seed), new ExternalController(), index,
                         BonusLevelMode.Loop, view);
        }

        private static GameSession Build(SimConfig config, Vec2d start, double heading, bool ownEverything, CollectibleSpec[] coins,
                                         ExternalController controller, int index, BonusLevelMode mode, BonusLevelView view)
        {
            const int human = 0;
            var setup = new SimSetup
            {
                PlayerCount = 1,
                StartPositions = new[] { start },
                StartHeadings = new[] { heading },
                Names = GameSession.DefaultNames(1, human),
                HumanIndex = human,
                Collectibles = coins,
            };
            // Runner and maze: the whole arena belongs to the human, so its head never exits, never trails, never captures.
            if (ownEverything) setup.Domain = grid => grid.FillArena((byte)(human + 1));
            var session = new GameSession(config, setup, new IController[] { controller }, false)
            {
                CountsForStats = false,
                IsBonusLevel = true,
                BonusLevelIndex = index,
                BonusMode = mode,
                LevelView = view,
            };
            session.AwaitStart();
            return session;
        }

        /// <summary>
        /// Most cells per side of the level's ownership grid. The field is far bigger than a country (about 2 x 190 u), so
        /// its cells are coarser than Tuning.CellSize (the human never trails there, the resolution of its domain does not
        /// matter): the grid stays the size of a classic round instead of millions of cells.
        /// </summary>
        public const int GridCells = 512;

        /// <summary>
        /// A bonus level session for that level index (a negative index counts as 0): one human player (index 0,
        /// ExternalController) at the arena centre (0, 0); a square of half size BonusLevelRules.ArenaHalfSizeFor(topSpeed)
        /// (topSpeed = the plain SimConfig.PawnSpeed, no speed skill applies; no country shape, the country size rule
        /// not applied); every cell of the arena the human's; conquest goal off; RoundDuration = BonusLevelRules.Duration; no
        /// field bonus, no lasso, no bot; the coins of CollectibleLayout.CoinFieldForLevel(levelIndex,
        /// BonusLevelRules.ReachFor(topSpeed)). Never a start effect (the stock waits for a country round). The biome
        /// follows the current one (Biome left null). CountsForStats false, IsBonusLevel true, BonusLevelIndex = the index;
        /// the session waits at the ready gate (AwaitStart done).
        /// </summary>
        public static GameSession Create(int levelIndex)
        {
            int index = Math.Max(0, levelIndex);
            SimConfig config = Config(index);
            CollectibleSpec[] coins = CollectibleLayout.CoinFieldForLevel(index, BonusLevelRules.ReachFor(TopSpeedOf(config)));
            const int human = 0;
            byte owner = (byte)(human + 1);
            var setup = new SimSetup
            {
                PlayerCount = 1,
                StartPositions = new[] { Vec2d.Zero },
                Names = GameSession.DefaultNames(1, human),
                HumanIndex = human,
                // The whole arena belongs to the human: the head never exits, never trails, never captures.
                Domain = grid =>
                {
                    byte[] cells = grid.Cells;
                    for (int c = 0; c < cells.Length; c++)
                    {
                        if (cells[c] != OwnerGrid.Void) grid.Set(c, owner);
                    }
                },
                Collectibles = coins,
            };
            var controllers = new IController[] { new ExternalController() };
            var session = new GameSession(config, setup, controllers, false)
            {
                CountsForStats = false,
                IsBonusLevel = true,
                BonusLevelIndex = index,
            };
            session.AwaitStart();
            return session;
        }

        /// <summary>
        /// The coins the human took in that session and the coins of its field (BonusLevelProgress.AddHaul takes it).
        /// LevelIndex = session.BonusLevelIndex; CoinsOnField = every coin of the field (items of kind Credit), Coins = the
        /// ones the human took. A null session gives an empty haul.
        /// </summary>
        public static BonusHaul HaulOf(GameSession session)
        {
            var haul = new BonusHaul();
            if (session == null || session.Sim == null) return haul;
            haul.LevelIndex = session.BonusLevelIndex;
            int human = session.HumanIndex;
            IReadOnlyList<Collectible> items = session.Sim.Collectibles;
            for (int k = 0; k < items.Count; k++)
            {
                Collectible c = items[k];
                if (c.Kind != CollectibleKind.Credit) continue;
                haul.CoinsOnField++;
                if (c.Taken && human >= 0 && c.TakenBy == human) haul.Coins++;
            }
            return haul;
        }

        /// <summary>
        /// The fastest the human can move in a level of that config: PawnSpeed (every speed factor is stripped by Config).
        /// The input of BonusLevelRules.ArenaHalfSizeFor and ReachFor.
        /// </summary>
        public static double TopSpeedOf(SimConfig config) => config.PawnSpeed;

        /// <summary>The config of a bonus level (see Create). Public for tests.</summary>
        public static SimConfig Config(int levelIndex)
        {
            var config = new SimConfig { Seed = BonusLevelRules.LevelSeed(Math.Max(0, levelIndex)) };
            ResolvedPowers powers = PowerSettings.Resolve();
            PlayerSkills[] skills = null;
            if (powers.TreeMode)
            {
                // Rule v2.1: the human's purchases, without the field bonuses (no Boost / Shield / Bomb spawn) and, rule
                // v2.7, without any skill that raises its speed.
                PlayerSkills human = SkillProgress.HumanSkills().Clone();
                StripFieldBonuses(human);
                StripSpeedSkills(human);
                skills = new[] { human };
            }
            else
            {
                // The page's powers (global rules): the speed traits go, the other ones stay.
                powers.Traits = WithoutSpeedTraits(powers.Traits);
            }
            powers.ApplyTo(config);
            config.Skills = skills;

            // Rule v2.7: nothing raises the pawn speed (the border ride, the Boost, a pawn speed factor are off too).
            config.BorderRide = BorderRideRule.Off;
            config.BoostBonus.Enabled = false;
            config.ShieldBonus.Enabled = false;
            config.BombBonus.Enabled = false;
            config.PawnSpeedFactors = null;

            double half = BonusLevelRules.ArenaHalfSizeFor(TopSpeedOf(config));
            config.ArenaHalfSize = half;
            config.ArenaCornerRadius = Math.Min(Tuning.ArenaCornerRadius, half);
            config.ArenaBoundary = null;
            config.CellSize = Math.Max(Tuning.CellSize, 2.0 * half / GridCells);
            config.RoundDuration = BonusLevelRules.Duration;
            config.ConquestShare = 0.0;          // the full domain would reach any goal at once
            config.LassoEnabled = false;
            config.LassoMode = LassoMode.PerExit;
            return config;
        }

        /// <summary>No field bonus for that player: it cannot pick one up and asks for no spawn.</summary>
        private static void StripFieldBonuses(PlayerSkills s)
        {
            s.BoostDuration = 0.0;
            s.BoostSpawnInterval = 0.0;
            s.ShieldDuration = 0.0;
            s.ShieldSpawnInterval = 0.0;
            s.BombRadius = 0.0;
            s.BombSpawnInterval = 0.0;
        }

        /// <summary>
        /// No speed skill for that player: Conduction (always active in the level, the human is always home), the kill
        /// speed boost, the border ride and (rule v2.8) the away speed. PlayerSkills.MaxOwnSpeedFactor is then 1.
        /// </summary>
        private static void StripSpeedSkills(PlayerSkills s)
        {
            s.HomeSpeedFactor = 1.0;
            s.KillSpeedBoostPerKill = 0.0;
            s.KillSpeedBoostCap = 0.0;
            s.BorderRideFactor = 1.0;
            s.AwaySpeedFactor = 1.0;
        }

        /// <summary>The trait set without its speed traits (Conduction, KillSpeedBoost); the same instance when it has none.</summary>
        private static RuleTraits WithoutSpeedTraits(RuleTraits traits)
        {
            if (traits == null) return RuleTraits.Classic;
            if (!traits.Has(TraitId.Conduction) && !traits.Has(TraitId.KillSpeedBoost)) return traits;
            var kept = new List<TraitSpec>();
            foreach (TraitSpec spec in traits.Specs)
            {
                if (spec.Id != TraitId.Conduction && spec.Id != TraitId.KillSpeedBoost) kept.Add(spec);
            }
            return new RuleTraits(kept);
        }
    }
}
