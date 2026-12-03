// Bot AI v2 (docs/BOT_AI_V2.md, section 15). One controller drives one player: it senses the 360 degree disc around its head
// every 0.1 s of sim time (whether or not the bot is on screen), picks an intent with a fixed priority order (own spark,
// safety, counter attack, attack, ring, loop, patrol) and steers at its target every tick. Personality comes from AiTraits;
// mood, round phase, grudges and the biome nudge the effective knobs at every decision.
//
// Reads only SimView and draws every random number from its own Rng, so it is deterministic given its seed and the view.
// The class is split in partial files: AiController (arbiter, steering), AiPerception, AiPlanner (loop shapes, return,
// patrol, ring, lasso), AiCombat (safety, strikes), AiMood (mood, grudge, phases, mistakes), AiAdapt (iteration 3: attention,
// reaction time, stalking, intruder interception, model of the human, hesitation and patrol variety).
using System;
using System.Collections.Generic;

namespace PainterIO.Core
{
    /// <summary>What an AiController is currently doing.</summary>
    public enum AiIntent
    {
        Roam,     // home, walking inside its domain toward the first point of a planned loop
        Patrol,   // home, walking along its own border from the inside (resting, guarding, or no safe loop available)
        Expand,   // trailing, drawing the planned loop
        Return,   // trailing, heading for the nearest own domain
        Attack,   // going to cut an enemy trail
        Ring,     // going to pick up the lasso ring or a field bonus (Boost, Shield; rule v2.0; Bomb, rule v2.5)
    }

    /// <summary>How an attack reaches the victim's trail (M2-4).</summary>
    public enum AiAttackKind
    {
        Cut,      // a point of the trail that exists now
        Chase,    // no cut possible in time yet: close in on the nearest exposed point and re-aim
        Block,    // a point of the way the victim takes home, ahead of its head
    }

    /// <summary>Round phase (M2-6).</summary>
    public enum AiPhase { Opening, Middle, End }

    public sealed partial class AiController : IController
    {
        /// <summary>Decisions per second of sim time.</summary>
        public const int DecisionsPerSecond = 10;

        /// <summary>Most waypoints of a plan, the closing point R excluded.</summary>
        public const int MaxPlanPoints = 7;

        private const double WaypointReach = 0.5;
        // NearestOwned radius: GridQueries.CoverRadius of the round's grid (set at Bind): 100 u on the default 512 grid,
        // the grid diagonal on a bigger country (contract 34), so home is always found.
        private double SearchRadius { get; set; } = GridQueries.DefaultSearchRadius;
        private const double PlanBorderMargin = 1.0;     // extra margin of every plan point from the arena rim
        private const double ReturnRetargetSeconds = 0.5;
        private const double PlanRetrySeconds = 0.5;
        private const int RayCount = 16;
        private const int PlanAttempts = 8;
        private const double ProbeDistance = 1.5;        // steering looks this far ahead for the arena rim
        private const double GestureSettleSeconds = 0.3; // an overshoot fades over this time

        private static readonly double[] FanAngles = BuildFan();

        private readonly AiTraits traits;                // the personality as given
        private readonly AiTraits eff;                   // the effective knobs of this decision (mood, phase, biome)
        private readonly ulong seed;
        private Rng rng;

        // Round binding (Bind resets everything when the view or the player changes, or time goes backwards).
        private SimView view;
        private int self = -1;
        private byte myId;
        private double lastTime = double.NegativeInfinity;
        private long lastDecision = long.MinValue;
        private Arena planArena;
        private Func<byte, bool> notMine, isMine, mineOrVoid;
        private Vec2d anchor;                // the start position: guardians keep their domain compact around it

        // Skills (rule v2.1, docs/skills/SKILLS_CONTRACT.md section 5), read at Bind: every participant has its own
        // (view.Config.Skills[index], never null inside a Simulation). 'my' drives the bot's own choices; an estimate about
        // an enemy reads that enemy's entry (its reach: Config.ContactRadiusOf(enemy); its speed: SimView.EffectiveSpeed;
        // its kill rewards: Config.Skills[enemy]). When the round plays the global rules every entry holds the same
        // values, so each expression keeps the value it had before v2.1.
        private PlayerSkills my = PlayerSkills.None;
        private double myContact;            // the bot's own cut reach on an enemy trail (its ArcReach)
        private double inheritShare;         // the bot's own KillInheritance share (0 without the skill)
        private bool killSpeedBoost;         // the bot's own KillSpeedBoost
        private bool lassoOn, bonusesOn;     // the bot can pick up the lasso ring / at least one type of field bonus
        private bool bombOn;                 // rule v2.5: the round has bombs on and the bot can pick one up
        private bool bombFleeing;            // rule v2.5: the last decision walked out of a rival's blast (TryLeaveBomb)

        // Percept, refilled at every decision.
        private bool trailing;
        private double speed, distHome, timeHome;
        private Vec2d homePoint;
        private int ownCells;
        private int[] visible = new int[0];
        private int visibleCount;
        private bool[] isVisible = new bool[0];
        private int leaderIndex;
        private double leaderProgress;       // leader cells / conquest goal cells
        private bool iAmLeader;
        private double[] seenAt = new double[0];        // last time the enemy was visible
        private Vec2d[] seenPos = new Vec2d[0];
        private double[] seenSpeed = new double[0];
        private double[] seenHeading = new double[0];
        private int srcCount;                // threat sources: visible enemies, then remembered ones
        private int[] srcIndex = new int[0];
        private Vec2d[] srcPos = new Vec2d[0];
        private double[] srcSpeed = new double[0];
        private double[] srcHeading = new double[0];
        private double[] srcSlack = new double[0];      // uncertainty radius (0 for a visible enemy)
        private double threatTime;           // seconds before the first source can touch the own trail (+inf when none)
        private int threatIndex;
        private double nearMissDist;         // distance of the nearest visible head to the own exposed trail

        // Intent and plan.
        private readonly Vec2d[] plan = new Vec2d[MaxPlanPoints + 1];   // waypoints, then R (the closing point) last
        private int planCount, planIndex;
        private double planOutLength;
        private Vec2d planExit;
        private Vec2d planSide;
        private double planWidth;
        private double restUntil, planRetryAt;
        private Vec2d target;
        private bool hasTarget;

        // Return.
        private Vec2d returnTarget;
        private bool returnHasTarget;
        private double returnTime;
        private bool cutObserved;
        private double cutReactionUntil;
        private double cutHeading;
        // Way home blocked by a concave boundary (country arenas, border ride): the nearest distance home reached in this
        // return, when it was reached, and until when the bot keeps following the boundary one way to get out.
        private double returnBest = double.PositiveInfinity, returnBestAt;
        private double wallFollowUntil = double.NegativeInfinity;

        // Safety.
        private double threatSince = double.NaN;
        private double threatDelay;          // mistake: extra reaction time of the current threat
        private double raceBias;             // mistake: the bot thinks the enemy is slower by this much (s)

        // Attack.
        private int victim = -1;
        private AiAttackKind attackKind;
        private bool attackCounter;
        private double victimS, attackStart;
        private Vec2d blockPoint;
        private double[] exitBias = new double[0];
        private bool[] enemyWasTrailing = new bool[0];
        // Difficulty (section 16): the opening the bot is still looking at (AttackDelay), and the aim error of its strike.
        private int strikeSeenVictim = -1;
        private double strikeSeenSince;
        private double strikeAim, strikeAimUntil;

        // Patrol.
        private int patrolSign = 1;
        private Vec2d patrolTarget;

        // Ring, field bonuses and lasso. ringKind: -1 the lasso ring, else the BonusType of the picked pickup (rule v2.0).
        private Vec2d ringPos;
        private int ringKind = -1;
        private bool lassoDrawn, lassoWanted, curlDone;

        // Plan scratch (no allocation per plan).
        private readonly double[] scoreScratch = new double[RayCount];
        private readonly double[] thetaScratch = new double[RayCount];
        private readonly double[] leftScratch = new double[RayCount];
        private readonly double[] rightScratch = new double[RayCount];
        private readonly Vec2d[] edgeScratch = new Vec2d[RayCount];

        // Steering gestures (M3-3).
        private bool gestureInit;
        private readonly SelfCrossGuard selfCrossGuard;
        private double gestureHeld, gestureBias, gestureStart, gestureK;

        public AiController(AiTraits traits, ulong seed)
        {
            this.traits = traits ?? throw new ArgumentNullException(nameof(traits));
            this.seed = seed;
            selfCrossGuard = new SelfCrossGuard();
            eff = new AiTraits();
            eff.CopyKnobsFrom(traits);
            rng = new Rng(seed);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Debug and test surface

        public AiTraits Traits => traits;
        public AiIntent Intent { get; private set; } = AiIntent.Patrol;
        public long Decisions { get; private set; }

        /// <summary>Player index of the attack target while Intent == Attack, else -1.</summary>
        public int VictimIndex => Intent == AiIntent.Attack ? victim : -1;

        /// <summary>How the current attack reaches its victim (meaningful while Intent == Attack).</summary>
        public AiAttackKind AttackKind => attackKind;

        public AiPhase Phase { get; private set; } = AiPhase.Opening;

        /// <summary>The shape of the last plan (M2-1).</summary>
        public AiShape LastShape { get; private set; }

        /// <summary>Plans accepted per shape, indexed by AiShape.</summary>
        public int[] ShapeUses { get; } = new int[4];

        /// <summary>Sum of the depth of every plan accepted, and how many (the mean depth of the bot's loops).</summary>
        public double DepthSum { get; private set; }
        public int PlansMade { get; private set; }

        /// <summary>M3-1: running confidence and fear, 0..1.</summary>
        public double Confidence => confidence;
        public double Fear => fear;

        /// <summary>The knobs of the last decision (traits moved by mood, phase and biome).</summary>
        public AiTraits Effective => eff;

        /// <summary>Attacks started, per victim player index (sized at the first decision).</summary>
        public int[] AttacksAgainst { get; private set; } = new int[0];

        /// <summary>Counters: counter attacks, blocking strikes, revenge and leader strikes started; returns forced by a threat;
        /// mistakes made; near misses felt; losses of loop and domain.</summary>
        public int CounterAttacks { get; private set; }
        public int BlockStrikes { get; private set; }
        public int RevengeStrikes { get; private set; }
        public int LeaderStrikes { get; private set; }
        public int ThreatReturns { get; private set; }
        public int Mistakes { get; private set; }
        public int NearMisses { get; private set; }
        public int LoopsLost { get; private set; }
        public int DomainThefts { get; private set; }
        public int RingsTaken { get; private set; }
        public int CurlsMade { get; private set; }

        /// <summary>Rule v2.5: decisions spent walking out of the blast of a bomb a rival was about to set off.</summary>
        public int BombEscapes { get; private set; }

        /// <summary>True while the bot holds a grudge against that player.</summary>
        public bool HasGrudgeAgainst(int index) => index >= 0 && index < grudgeUntil.Length && lastTime < grudgeUntil[index];

        /// <summary>The point currently steered at (plan point, home point, intercept or patrol point), if any.</summary>
        public bool TryGetTarget(out Vec2d point)
        {
            point = target;
            return hasTarget;
        }

        /// <summary>Clears output, then adds the remaining plan points (the next one first; the last one is R).</summary>
        public void CopyPlan(List<Vec2d> output)
        {
            output.Clear();
            for (int k = planIndex; k < planCount; k++) output.Add(plan[k]);
        }

        // ------------------------------------------------------------------------------------------------------------
        // IController

        public double? DesiredHeading(SimView view, int playerIndex)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            PlayerState me = view.Player(playerIndex);
            if (!me.Alive) return null;
            double t = view.Time;
            if (!ReferenceEquals(view, this.view) || playerIndex != self || t < lastTime - 1e-9) Bind(view, playerIndex, me);
            lastTime = t;

            if (me.Home || !me.ExitWasCut) cutObserved = false;
            else if (!cutObserved)
            {
                cutObserved = true;
                cutReactionUntil = t + traits.CutReactionDelay;
                cutHeading = me.Heading;
            }
            if (cutObserved && t < cutReactionUntil) return selfCrossGuard.Steer(view, playerIndex, cutHeading);

            // Decision clock from the integer tick (exact at every tick rate); bots are staggered by 0.025 s per index.
            int rate = view.Config.TickRate;
            long tick = (long)Math.Round(t * rate);
            long decision = (tick + (long)self * rate / 40) * DecisionsPerSecond / rate;
            if (decision != lastDecision)
            {
                lastDecision = decision;
                Decisions++;
                Decide(me, t);
            }
            return selfCrossGuard.Steer(view, playerIndex, Steer(me));
        }

        private void Bind(SimView v, int playerIndex, PlayerState me)
        {
            view = v;
            self = playerIndex;
            myId = me.Id;
            rng = new Rng(seed);
            lastDecision = long.MinValue;
            Decisions = 0;
            SimConfig c = v.Config;
            double margin = Math.Min(c.ArenaMargin + PlanBorderMargin, 0.5 * c.ArenaHalfSize);
            planArena = new Arena(c.ArenaHalfSize, c.ArenaCornerRadius, margin, c.ArenaBoundary);
            SearchRadius = GridQueries.CoverRadius(v.Grid);
            byte id = myId;
            notMine = o => o != id;
            isMine = o => o == id;
            mineOrVoid = o => o == id || o == OwnerGrid.Void;
            anchor = me.Pos;
            int n = v.PlayerCount;
            visible = new int[n];
            isVisible = new bool[n];
            visibleCount = 0;
            seenAt = new double[n];
            seenPos = new Vec2d[n];
            seenSpeed = new double[n];
            seenHeading = new double[n];
            srcIndex = new int[n];
            srcPos = new Vec2d[n];
            srcSpeed = new double[n];
            srcHeading = new double[n];
            srcSlack = new double[n];
            srcCount = 0;
            for (int i = 0; i < n; i++) seenAt[i] = double.NegativeInfinity;
            exitBias = new double[n];
            enemyWasTrailing = new bool[n];
            for (int i = 0; i < n; i++) exitBias[i] = 1.0;
            AttacksAgainst = new int[n];
            Array.Clear(ShapeUses, 0, ShapeUses.Length);
            DepthSum = 0.0;
            PlansMade = 0;
            CounterAttacks = BlockStrikes = RevengeStrikes = LeaderStrikes = ThreatReturns = Mistakes = NearMisses = 0;
            LoopsLost = DomainThefts = RingsTaken = CurlsMade = BombEscapes = 0;

            my = c.Skills[self];
            myContact = c.ContactRadiusOf(self);
            inheritShare = my.InheritanceShare;
            killSpeedBoost = my.HasKillSpeedBoost;
            // Pickups: the engine's own tests (SimView.CanPickRing / CanPickBonus). With per-player skills only the owner
            // of the skill picks a ring or a bonus up, so the bot never walks to one it cannot take; with the global
            // rules every player can, and both flags keep their pre-v2.1 value.
            // Difficulty (section 16): the weakest bots ignore the pickups (traits.UseLasso, traits.UseBonuses).
            lassoOn = traits.UseLasso && c.LassoEnabled && c.LassoMode == LassoMode.Rings && v.CanPickRing(self);   // per-exit charges need no pickup
            // Rule v2.5: the Bomb joins them only when the round has bombs on (BombBonus.Enabled), so a round without bombs
            // keeps both flags exactly as before.
            bombOn = traits.UseBonuses && c.BombBonus.Enabled && v.CanPickBonus(self, BonusType.Bomb);
            bonusesOn = traits.UseBonuses && c.BonusesEnabled
                        && (v.CanPickBonus(self, BonusType.Boost) || v.CanPickBonus(self, BonusType.Shield) || bombOn);

            Intent = AiIntent.Patrol;
            Phase = AiPhase.Opening;
            planCount = planIndex = 0;
            restUntil = 0.0;
            planRetryAt = 0.0;
            hasTarget = false;
            returnHasTarget = false;
            returnBest = double.PositiveInfinity;
            returnBestAt = 0.0;
            wallFollowUntil = double.NegativeInfinity;
            cutObserved = false;
            threatSince = double.NaN;
            threatDelay = raceBias = 0.0;
            victim = -1;
            attackCounter = false;
            strikeSeenVictim = -1;
            strikeSeenSince = 0.0;
            strikeAim = 0.0;
            strikeAimUntil = 0.0;
            patrolSign = (seed & 1UL) == 0UL ? 1 : -1;
            lassoDrawn = lassoWanted = curlDone = false;
            bombFleeing = false;
            gestureInit = false;
            gestureBias = 0.0;
            gestureK = 0.5;
            BindAdapt(v);
            ResetMood(me);
            eff.CopyKnobsFrom(traits);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Decision (every 0.1 s): the arbiter

        private void Decide(PlayerState me, double t)
        {
            trailing = !me.Home;
            Sense(me, t);
            TrackEvents(me, t);
            TrackHuman(t);
            UpdateEffective(me, t);
            TrackEnemies();
            UpdateAttention(me, t);

            // Follow the simulation's Home flag, the only truth about safety.
            if (!trailing)
            {
                threatSince = double.NaN;
                threatDelay = 0.0;
                raceBias = 0.0;
                lassoDrawn = false;
                curlDone = false;
                if (Intent == AiIntent.Expand || Intent == AiIntent.Return)
                {
                    Intent = AiIntent.Patrol;
                    planCount = planIndex = 0;
                    restUntil = t + rng.Range(0.2, 0.6) + eff.DwellExtra;
                    StartRest(t);
                }
            }
            else if (Intent == AiIntent.Roam || Intent == AiIntent.Patrol)
            {
                // The planned exit happened, or the domain under the head was taken.
                if (PlanRemaining) Intent = AiIntent.Expand;
                else EnterReturn();
            }

            // 1 and 2: own spark, safety, and the counter attack that replaces a retreat from an exposed enemy.
            if (trailing && Intent != AiIntent.Return)
            {
                SafetyReason reason = CheckSafety(me, t);
                if (reason != SafetyReason.None)
                {
                    bool keepCounter = reason == SafetyReason.Threat && Intent == AiIntent.Attack && attackCounter;
                    if (!keepCounter)
                    {
                        if (reason == SafetyReason.Threat && Intent != AiIntent.Attack && TryCounter(me, t))
                        {
                            // the counter attack started
                        }
                        else
                        {
                            if (reason == SafetyReason.Threat) ThreatReturns++;
                            victim = -1;
                            EnterReturn();
                        }
                    }
                }
            }

            // 3 and 4: an ongoing attack, then a new one.
            if (Intent == AiIntent.Attack && !AttackStillValid(me, t)) EndAttack(t);
            if (Intent != AiIntent.Return && Intent != AiIntent.Attack) TryAttack(me, t);

            // 5: the ring.
            if (Intent == AiIntent.Ring && !RingStillValid(me)) EndRing(t);
            if ((lassoOn || bonusesOn) && (Intent == AiIntent.Patrol || Intent == AiIntent.Roam || Intent == AiIntent.Expand)) TryRing(me);
            // The curl crosses the own trail on purpose: never for a bot that dies of it (the sim only charges lasso owners).
            if (Intent == AiIntent.Expand && me.Charged && my.SelfCross && traits.UseLasso) TryCurl(me);
            // 5b: rule v2.5, a bot at home with nothing committed leaves the blast of a bomb a rival is about to set off
            // (returns false at once when no bomb lies on the field).
            bool leavingBomb = !trailing && (Intent == AiIntent.Patrol || Intent == AiIntent.Roam) && TryLeaveBomb(me, t);
            if (!trailing) bombFleeing = leavingBomb;   // a short slip off the domain on the way out keeps the hysteresis

            switch (Intent)
            {
                case AiIntent.Patrol:
                    if (leavingBomb) break;       // the escape point is the target
                    if (TryStalk(me, t)) break;   // in position on the likely way home of a victim; the loop waits
                    if (t >= restUntil && t >= planRetryAt && !TryHesitate(me, t) && TryStartPlan(me, t)) Intent = AiIntent.Roam;
                    else
                    {
                        if (Intent == AiIntent.Patrol && t >= restUntil && t >= planRetryAt) planRetryAt = t + PlanRetrySeconds;
                        UpdatePatrolTarget(me);
                    }
                    break;
                case AiIntent.Roam:
                case AiIntent.Expand:
                    UpdateOut(me, t);
                    break;
                case AiIntent.Return:
                    UpdateReturnTarget(me, t);
                    break;
                case AiIntent.Attack:
                    UpdateAttackTarget(me);
                    break;
                case AiIntent.Ring:
                    target = ringPos;
                    hasTarget = true;
                    break;
            }

            gestureK = rng.NextDouble();

            // Difficulty (section 16): a strike is not steered exactly. The heading error is redrawn every 0.4 to 0.8 s
            // while the bot attacks (never drawn, and no Rng use, when the lever is 0).
            if (Intent != AiIntent.Attack) strikeAim = 0.0;
            else if (traits.StrikeAimError > 0.0 && (strikeAim == 0.0 || t >= strikeAimUntil))
            {
                strikeAim = rng.Range(-traits.StrikeAimError, traits.StrikeAimError);
                strikeAimUntil = t + rng.Range(0.4, 0.8);
            }
        }

        private bool PlanRemaining => planCount > 0 && planIndex < planCount;

        private void EnterReturn()
        {
            Intent = AiIntent.Return;
            planCount = planIndex = 0;
            returnHasTarget = false;
            returnBest = double.PositiveInfinity;
            returnBestAt = lastTime;
            wallFollowUntil = double.NegativeInfinity;
        }

        /// <summary>Draws a fresh attack bias each time an enemy starts a new exit (so a decision does not flicker).</summary>
        private void TrackEnemies()
        {
            for (int i = 0; i < enemyWasTrailing.Length; i++)
            {
                if (i == self) continue;
                PlayerState pv = view.Player(i);
                bool now = pv.Alive && !pv.Home;
                if (now && !enemyWasTrailing[i])
                {
                    exitBias[i] = rng.Range(0.8, 1.2);
                    stalkSpent[i] = false;   // a new excursion may be stalked again
                }
                enemyWasTrailing[i] = now;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Steering (every tick)

        private double? Steer(PlayerState me)
        {
            switch (Intent)
            {
                case AiIntent.Roam:
                case AiIntent.Expand:
                    AdvanceWaypoints(me);
                    if (planIndex < planCount)
                    {
                        target = plan[planIndex];
                        hasTarget = true;
                        return Gesture(Heading(me, target));
                    }
                    // The loop is drawn and the bot is still outside: the next decision switches to Return; aim home.
                    target = homePoint;
                    hasTarget = true;
                    return Heading(me, target);
                case AiIntent.Attack:
                {
                    gestureInit = false;
                    double? strike = hasTarget ? Heading(me, target) : (double?)null;
                    // Difficulty (section 16): the aim error of a strike (0 for a personality without the lever).
                    return strike.HasValue && strikeAim != 0.0 ? Geo.WrapAngle(strike.Value + strikeAim) : strike;
                }
                case AiIntent.Return:
                    gestureInit = false;
                    // Stuck on the way home (see UpdateReturnTarget): keep riding the boundary the same way, which a held
                    // tangent heading does, until the hold is over. Steering at home again would only reverse the ride.
                    if (me.BorderRiding && lastTime < wallFollowUntil) return me.Heading;
                    return hasTarget ? Heading(me, target) : (double?)null;
                case AiIntent.Ring:
                    gestureInit = false;   // a focused move: exact heading, and the next gesture starts from scratch
                    return hasTarget ? Heading(me, target) : (double?)null;
                default:
                    return hasTarget ? Gesture(Heading(me, target)) : (double?)null;
            }
        }

        /// <summary>
        /// Human-like steering (M3-3): the bot holds a heading and corrects only when the ideal heading has drifted past a dead
        /// band (AimNoise), in one step, with a small overshoot that fades in a third of a second. The random part (gestureK)
        /// is drawn once per decision, so the heading does not depend on the tick rate through the Rng.
        /// </summary>
        private double? Gesture(double? idealOrNull)
        {
            if (!idealOrNull.HasValue) return null;
            double ideal = idealOrNull.Value;
            double t = lastTime;
            if (!gestureInit)
            {
                gestureInit = true;
                gestureHeld = ideal;
                gestureBias = 0.0;
            }
            double diff = Geo.WrapAngle(ideal - gestureHeld);
            double band = eff.AimNoise;
            if (Math.Abs(diff) > band)
            {
                gestureHeld = ideal;
                gestureBias = Math.Sign(diff) * band * 0.8 * gestureK;   // overshoot in the direction of the correction
                gestureStart = t;
            }
            double bias = 0.0;
            if (gestureBias != 0.0)
            {
                double left = 1.0 - (t - gestureStart) / GestureSettleSeconds;
                if (left > 0.0) bias = gestureBias * left;
                else gestureBias = 0.0;
            }
            return Geo.WrapAngle(gestureHeld + bias);
        }

        /// <summary>
        /// Advances past every plan point reached (within WaypointReach), or passed: within the turning diameter and behind
        /// the head, so a point approached from the side is never orbited.
        /// </summary>
        private void AdvanceWaypoints(PlayerState me)
        {
            double turnRate = view.Config.TurnRateRad;
            double pass = turnRate > 0.0 ? 2.0 * view.EffectiveSpeed(self) / turnRate : 0.0;
            Vec2d forward = Vec2d.FromAngle(me.Heading);
            while (planIndex < planCount)
            {
                Vec2d rel = plan[planIndex] - me.Pos;
                double d = rel.Length;
                if (d <= WaypointReach || (d < pass && Vec2d.Dot(forward, rel) < 0.0)) planIndex++;
                else break;
            }
        }

        /// <summary>
        /// Heading toward the point, bent away from the arena rim when the way ahead leaves the playable area. Not a path
        /// finder: enough to follow concave country borders without pushing into the rim.
        /// </summary>
        private double? Heading(PlayerState me, Vec2d to)
        {
            Vec2d rel = to - me.Pos;
            if (rel.LengthSq < 1e-18) return null;
            double h = Geo.WrapAngle(rel.Angle());
            Arena arena = view.Arena;
            if (arena.SignedDistance(me.Pos + Vec2d.FromAngle(h) * ProbeDistance) <= -arena.Margin) return h;
            for (int k = 0; k < FanAngles.Length; k++)
            {
                double h2 = Geo.WrapAngle(h + FanAngles[k]);
                if (arena.SignedDistance(me.Pos + Vec2d.FromAngle(h2) * ProbeDistance) <= -arena.Margin) return h2;
            }
            return h;
        }

        private static double[] BuildFan()
        {
            double[] degrees = { 20, -20, 40, -40, 60, -60, 80, -80 };
            var fan = new double[degrees.Length];
            for (int k = 0; k < degrees.Length; k++) fan[k] = degrees[k] * (Math.PI / 180.0);
            return fan;
        }
    }
}
