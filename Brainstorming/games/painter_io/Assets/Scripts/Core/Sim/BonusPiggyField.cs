// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): the bonus level CASSE-TIRELIRES / PIGGY SMASH in the Core. Pure and
// deterministic: the layout of a seed, and the config, setup and controllers of its round, so the runtime session
// (PiggyLevel) and the Core tests build exactly the same simulation.
using System;

namespace PainterIO.Core
{
    /// <summary>
    /// The piggy bank level: the real game in god mode. A small classic arena (rounded square of half size ArenaHalfSize);
    /// the human (player 0) on its usual start disc in the middle, HumanSpeedFactor times the pawn speed, shielded for the
    /// whole level (SimSetup.StartShieldSeconds: no enemy head can cut its trail), crossing its own trail safely, trailing
    /// and capturing as in a round. PiggyCount piggy banks (players 1 to PiggyCount) on a ring of radius RingRadius
    /// (+- RingJitter, evenly spaced from a random phase), each on a nest of radius NestRadius, PiggySpeedFactor times the
    /// pawn speed, scripted by a PiggyBankController (petals out of the nest). The piggy banks have no spark (their
    /// PlayerSkills.SparkSpeedFactor is 0): a cut of their trail eliminates them at once (EliminationCause.TrailCut, Other =
    /// the cutter), which the runtime shows as a burst. Their returns capture nothing (SimConfig.NonCapturingPlayers), so
    /// they never grow, never take the human's land and nothing in the round can eliminate the human. The nests are far
    /// enough apart that two piggy banks never reach each other's trail (MinNestSpacing &gt; 2 x ZoneRadius), and the farthest
    /// a petal goes stays inside the arena.
    /// </summary>
    public sealed class BonusPiggyField
    {
        public const double ArenaHalfSize = 22.0;
        public const int PiggyCount = 8;
        public const double NestRadius = 1.5;
        public const double RingRadius = 15.2, RingJitter = 0.3;

        /// <summary>Pawn speed factors of the human and of the piggy banks (SimConfig.PawnSpeedFactors).</summary>
        public const double HumanSpeedFactor = 2.4, PiggySpeedFactor = 0.7;

        /// <summary>The human's shield outlasts the level by this many seconds.</summary>
        public const double ShieldSlack = 5.0;

        /// <summary>Radius (u) around a nest centre that a piggy bank's head and trail stay within, contact distance included.</summary>
        public const double ZoneRadius = PiggyBankController.MaxExtent + Tuning.HeadRadius + Tuning.TrailHalfWidth;

        /// <summary>The smallest distance between two nest centres that the layout guarantees.</summary>
        public static double MinNestSpacing => 2.0 * (RingRadius - RingJitter) * Math.Sin(Math.PI / PiggyCount);

        private const ulong SeedSalt = 0x5049474759424E4BUL;   // "PIGGYBNK"

        private BonusPiggyField(ulong seed)
        {
            Seed = seed;
        }

        /// <summary>The seed the layout was drawn from.</summary>
        public ulong Seed { get; }

        /// <summary>Nest centres, by piggy bank (player index = k + 1).</summary>
        public Vec2d[] Nests { get; private set; }

        /// <summary>Where each piggy bank's first petal starts (radians from its nest centre), its start heading.</summary>
        public double[] FirstAngles { get; private set; }

        /// <summary>The way each piggy bank's petals turn.</summary>
        public bool[] Clockwise { get; private set; }

        /// <summary>The seed of each piggy bank's petals.</summary>
        public ulong[] PetalSeeds { get; private set; }

        /// <summary>Player count of the round: the human and the piggy banks.</summary>
        public int PlayerCount => 1 + PiggyCount;

        /// <summary>The layout of that seed. Same seed, same layout.</summary>
        public static BonusPiggyField Generate(ulong seed)
        {
            var field = new BonusPiggyField(seed);
            var rng = new Rng(seed ^ SeedSalt);
            double phase = rng.Range(0.0, 2.0 * Math.PI);
            field.Nests = new Vec2d[PiggyCount];
            field.FirstAngles = new double[PiggyCount];
            field.Clockwise = new bool[PiggyCount];
            field.PetalSeeds = new ulong[PiggyCount];
            for (int k = 0; k < PiggyCount; k++)
            {
                double angle = phase + 2.0 * Math.PI * k / PiggyCount;
                double radius = RingRadius + rng.Range(-RingJitter, RingJitter);
                field.Nests[k] = Vec2d.FromAngle(angle) * radius;
                field.FirstAngles[k] = rng.Range(-Math.PI, Math.PI);
                field.Clockwise[k] = rng.NextDouble() < 0.5;
                field.PetalSeeds[k] = rng.NextULong();
            }
            return field;
        }

        /// <summary>The skills of a piggy bank: a classic player without spark (a cut eliminates it) that crosses its own trail safely.</summary>
        public static PlayerSkills PiggySkills()
        {
            PlayerSkills s = PlayerSkills.None;
            s.SelfCross = true;
            s.Lasso = false;
            s.SparkSpeedFactor = 0.0;
            return s;
        }

        /// <summary>
        /// Makes config the round of this level: the arena (no country shape, the classic cell size and start disc), the
        /// round length, crossing its own trail safe, no lasso, the pawn speed factors, the piggy banks capturing nothing, no
        /// conquest goal, and the per-player skills: the human's (a copy of human, or PlayerSkills.FromGlobal(config) when
        /// null, with SelfCross on and no lasso) then PiggySkills for every piggy bank.
        /// </summary>
        public void ApplyTo(SimConfig config, PlayerSkills human, double duration)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            config.ArenaHalfSize = ArenaHalfSize;
            config.ArenaCornerRadius = Math.Min(Tuning.ArenaCornerRadius, ArenaHalfSize);
            config.ArenaBoundary = null;
            config.CellSize = Tuning.CellSize;
            config.StartDiscRadius = Tuning.StartDiscRadius;
            config.RoundDuration = duration;
            config.SelfCrossAllowed = true;
            config.LassoEnabled = false;
            config.ConquestShare = 0.0;
            int n = PlayerCount;
            var speeds = new double[n];
            var nonCapturing = new bool[n];
            var skills = new PlayerSkills[n];
            PlayerSkills h = human != null ? human.Clone() : PlayerSkills.FromGlobal(config);
            h.SelfCross = true;
            h.Lasso = false;
            skills[0] = h;
            speeds[0] = HumanSpeedFactor;
            for (int i = 1; i < n; i++)
            {
                speeds[i] = PiggySpeedFactor;
                nonCapturing[i] = true;
                skills[i] = PiggySkills();
            }
            config.PawnSpeedFactors = speeds;
            config.NonCapturingPlayers = nonCapturing;
            config.Skills = skills;
        }

        /// <summary>
        /// The setup of the round: the human at the centre heading up on its start disc (radius Tuning.StartDiscRadius),
        /// every piggy bank on its nest heading where its first petal starts, the human shielded for duration +
        /// ShieldSlack, the given names (null = the Core's "P1"...). HumanIndex 0.
        /// </summary>
        public SimSetup Setup(string[] names, double duration)
        {
            int n = PlayerCount;
            var starts = new Vec2d[n];
            var headings = new double[n];
            var shields = new double[n];
            starts[0] = Vec2d.Zero;
            headings[0] = 0.5 * Math.PI;
            shields[0] = Math.Max(0.0, duration) + ShieldSlack;
            for (int k = 0; k < PiggyCount; k++)
            {
                starts[k + 1] = Nests[k];
                headings[k + 1] = FirstAngles[k];
            }
            Vec2d[] nests = Nests;
            return new SimSetup
            {
                PlayerCount = n,
                StartPositions = starts,
                StartHeadings = headings,
                Names = names,
                HumanIndex = 0,
                StartShieldSeconds = shields,
                Domain = grid =>
                {
                    grid.FillDisc(Vec2d.Zero, Tuning.StartDiscRadius, 1);
                    for (int k = 0; k < nests.Length; k++) grid.FillDisc(nests[k], NestRadius, (byte)(k + 2));
                },
            };
        }

        /// <summary>The controllers of the round: human at index 0, then one PiggyBankController per piggy bank.</summary>
        public IController[] Controllers(IController human)
        {
            var controllers = new IController[PlayerCount];
            controllers[0] = human;
            for (int k = 0; k < PiggyCount; k++)
                controllers[k + 1] = new PiggyBankController(Nests[k], NestRadius, PetalSeeds[k], FirstAngles[k], Clockwise[k]);
            return controllers;
        }

        /// <summary>True when that player index is a piggy bank of this level (1 to PiggyCount).</summary>
        public static bool IsPiggy(int playerIndex) => playerIndex >= 1 && playerIndex <= PiggyCount;
    }
}
