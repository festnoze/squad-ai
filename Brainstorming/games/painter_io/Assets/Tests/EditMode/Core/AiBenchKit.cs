// Bot AI v2 test kit: seeded bot-only (or human proxy) rounds without Unity, and the statistics the Ai*Tests read. Pure NUnit-free
// helper over PainterIO.Core (no UnityEngine).
using System;
using System.Diagnostics;
using PainterIO.Core;

namespace PainterIO.Tests
{
    /// <summary>One round and what was measured while it ran.</summary>
    public sealed class AiRun
    {
        public Simulation Sim;
        public AiController[] Bots;
        public int Players;
        public int[] Exits, Returns, ChasedReturns, CapturedCells;
        public int[] CutsSuffered;
        public long[][] IntentTicks;               // [player][(int)AiIntent]
        public int IntrusionEpisodes, IntrusionsCut;   // enemy trails that entered a guardian-type domain, and how many were cut
        public long DecisionTicks;                 // Stopwatch ticks spent in decisions
        public long DecisionCount;
        public long DecisionBytes;                 // bytes allocated inside decisions after the warm-up
        public long DecisionCountAfterWarmup;
        public int Kills, Cuts, Eliminated;
        public ulong Hash;
    }

    public sealed class AiRunOptions
    {
        public ulong Seed = 1;
        public double Seconds = 240.0;
        public AiArchetype[] Lineup = { AiArchetype.Opportunist, AiArchetype.Conqueror, AiArchetype.Guardian, AiArchetype.Hunter };
        public Func<int, ulong, AiTraits> MakeTraits;       // null = the exact preset of the lineup entry
        public RuleTraits Traits;                            // null = classic
        public bool Lasso;
        public bool SelfCrossAllowed = true;
        public BorderRideRule BorderRide = BorderRideRule.Off;
        public int HumanIndex = -1;                          // the player flagged IsHuman (its controller is still an AiController)
        public int TickRate = 60;
        public bool Measure;                                 // time and allocation of every decision
        public Action<Simulation> AfterTick;
        public Action<Simulation, AiController[]> OnTick;    // after every tick, with the controllers of the round
        public ArenaPolygon Polygon;
    }

    public static class AiBenchKit
    {
        public static ulong BotSeed(ulong roundSeed, int i)
        {
            unchecked { return roundSeed * 7919UL + (ulong)i * 104729UL + 17UL; }
        }

        /// <summary>Wraps a controller and measures the time and the allocation of the ticks that make a decision.</summary>
        private sealed class Timed : IController
        {
            private readonly AiController inner;
            private readonly AiRun run;
            public Timed(AiController inner, AiRun run)
            {
                this.inner = inner;
                this.run = run;
            }

            public double? DesiredHeading(SimView view, int playerIndex)
            {
                long before = inner.Decisions;
                long bytes0 = GC.GetAllocatedBytesForCurrentThread();
                long t0 = Stopwatch.GetTimestamp();
                double? h = inner.DesiredHeading(view, playerIndex);
                long dt = Stopwatch.GetTimestamp() - t0;
                if (inner.Decisions != before)
                {
                    run.DecisionTicks += dt;
                    run.DecisionCount++;
                    if (run.DecisionCount > 600)
                    {
                        run.DecisionBytes += GC.GetAllocatedBytesForCurrentThread() - bytes0;
                        run.DecisionCountAfterWarmup++;
                    }
                }
                return h;
            }
        }

        public static AiRun Run(AiRunOptions o)
        {
            int n = o.Lineup.Length;
            var run = new AiRun
            {
                Players = n,
                Bots = new AiController[n],
                Exits = new int[n], Returns = new int[n], ChasedReturns = new int[n], CapturedCells = new int[n],
                CutsSuffered = new int[n],
                IntentTicks = new long[n][],
            };
            var controllers = new IController[n];
            for (int i = 0; i < n; i++)
            {
                ulong botSeed = BotSeed(o.Seed, i);
                AiTraits traits = o.MakeTraits != null ? o.MakeTraits(i, botSeed) : AiTraits.Preset(o.Lineup[i]);
                run.Bots[i] = new AiController(traits, botSeed);
                controllers[i] = o.Measure ? (IController)new Timed(run.Bots[i], run) : run.Bots[i];
                run.IntentTicks[i] = new long[Enum.GetValues(typeof(AiIntent)).Length];
            }
            var config = new SimConfig
            {
                Seed = o.Seed, RoundDuration = o.Seconds, TickRate = o.TickRate, LassoEnabled = o.Lasso,
                Traits = o.Traits ?? RuleTraits.Classic, ArenaBoundary = o.Polygon, SelfCrossAllowed = o.SelfCrossAllowed,
                BorderRide = o.BorderRide,
            };
            var sim = new Simulation(config, controllers, new SimSetup { PlayerCount = n, HumanIndex = o.HumanIndex });
            run.Sim = sim;

            var inIntrusion = new bool[n];
            var intrusionBase = new bool[n];
            long guard = (long)(o.Seconds * config.TickRate) + 10;
            while (!sim.Ended && guard-- > 0)
            {
                sim.Step();
                o.AfterTick?.Invoke(sim);
                o.OnTick?.Invoke(sim, run.Bots);
                var events = sim.LastEvents;
                for (int k = 0; k < events.Count; k++)
                {
                    SimEvent e = events[k];
                    if (e.Type == SimEventType.Exit) run.Exits[e.Player]++;
                    else if (e.Type == SimEventType.Return)
                    {
                        run.Returns[e.Player]++;
                        if (e.Chased) run.ChasedReturns[e.Player]++;
                        else run.CapturedCells[e.Player] += e.Cells.Length;
                    }
                    else if (e.Type == SimEventType.Cut) run.CutsSuffered[e.Player]++;
                }
                for (int i = 0; i < n; i++)
                {
                    run.IntentTicks[i][(int)run.Bots[i].Intent]++;
                    PlayerState p = sim.Players[i];
                    // Intrusion: a trailing head on the domain of another living player; an episode ends at the return or death.
                    if (p.Alive && !p.Home)
                    {
                        byte owner = sim.Grid.OwnerAt(p.Pos);
                        bool onOther = owner >= 1 && owner <= n && owner != p.Id && sim.Players[owner - 1].Alive;
                        if (onOther && !inIntrusion[i])
                        {
                            inIntrusion[i] = true;
                            run.IntrusionEpisodes++;
                            intrusionBase[i] = p.ExitWasCut;
                        }
                        if (inIntrusion[i] && p.ExitWasCut && !intrusionBase[i])
                        {
                            run.IntrusionsCut++;
                            intrusionBase[i] = true;
                        }
                    }
                    else inIntrusion[i] = false;
                }
            }
            for (int i = 0; i < n; i++)
            {
                run.Kills += sim.Players[i].Kills;
                run.Cuts += sim.Players[i].CutsMade;
                if (!sim.Players[i].Alive) run.Eliminated++;
            }
            run.Hash = sim.StateHash();
            return run;
        }

        public static double MeanDecisionMs(AiRun r) => r.DecisionCount == 0 ? 0.0 : r.DecisionTicks * 1000.0 / Stopwatch.Frequency / r.DecisionCount;

        public static double BytesPerDecision(AiRun r) => r.DecisionCountAfterWarmup == 0 ? 0.0 : (double)r.DecisionBytes / r.DecisionCountAfterWarmup;
    }
}
