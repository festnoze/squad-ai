// Rule v2.14 (designer bug report 2026-12-04, contract 7 step 4): a pawn that leaves its domain INTO a hole of that
// domain (cells enclosed by own domain alone: a bomb crater, what a rival left behind) and comes back to it on the other
// side captures the hole. Before, the Return captured nothing: the trail touched no cell reachable from outside.
// These tests drive the whole Simulation (Exit, Return, capture), at the three tick rates of the cross-rate protocol.
using NUnit.Framework;
using PainterIO.Core;
using static PainterIO.Tests.SimTestKit;

namespace PainterIO.Tests
{
    public class HoleCrossingTests
    {
        /// <summary>Player 0 owns [-8, 8] x [-6, 6] but the hole [-2, 2] x [-3, 3], and heads East along y = H.</summary>
        private static Simulation Build(int rate, IController controller, out int a, EnteredHoleRule rule = EnteredHoleRule.Capture)
        {
            var b = new SimBuilder(rate);
            b.Config.EnteredHole = rule;
            a = b.Add(V(-5 + H, H), East, controller, (g, id) =>
            {
                FillRect(g, id, -8, -6, 8, 6);
                FillRect(g, OwnerGrid.Neutral, -2, -3, 2, 3);
            });
            b.AddIdle(IdleCorners[0]);
            return b.Build();
        }

        [Test]
        public void StraightAcrossAHole_TheReturnCapturesBothSides()
        {
            foreach (int rate in CrossRates)
            {
                Simulation sim = Build(rate, new ConstantHeadingController(East), out int a);
                int hole = RectCellCount(sim.Grid, -2, -3, 2, 3);
                int before = sim.Grid.CountOf(1);
                Assert.That(hole, Is.GreaterThan(1000), "rate " + rate);
                Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, H, 2), "rate " + rate + ": the hole is neutral at the start");
                var log = new EventLog(sim);

                RunUntilTime(sim, 1.5);   // 9 u: from x = -4.94 to x = 4.06, across the hole and back home

                log.Single(SimEventType.Exit, a);
                SimEvent back = log.Single(SimEventType.Return, a);
                Assert.AreEqual(hole, back.Cells.Length, "rate " + rate + ": the Return captures the hole, both sides of the trail");
                Assert.AreEqual(before + hole, sim.Grid.CountOf(1), "rate " + rate);
                Assert.AreEqual(1, OwnerAt(sim, H, 2), "rate " + rate + ": north of the trail");
                Assert.AreEqual(1, OwnerAt(sim, H, -2), "rate " + rate + ": south of the trail");
                Assert.AreEqual(1, OwnerAt(sim, H, H), "rate " + rate + ": the trail itself");
                Assert.IsTrue(sim.Players[a].Home, "rate " + rate);
            }
        }

        [Test]
        public void RuleOff_CrossingAHoleCapturesNothing_AsBeforeV214()
        {
            Assert.AreEqual(EnteredHoleRule.Capture, new SimConfig().EnteredHole, "the rule is on by default");
            foreach (int rate in CrossRates)
            {
                Simulation sim = Build(rate, new ConstantHeadingController(East), out int a, EnteredHoleRule.Off);
                int before = sim.Grid.CountOf(1);
                var log = new EventLog(sim);

                RunUntilTime(sim, 1.5);

                SimEvent back = log.Single(SimEventType.Return, a);
                Assert.AreEqual(0, back.Cells.Length, "rate " + rate + ": the old behaviour, the trail captures nothing");
                Assert.AreEqual(before, sim.Grid.CountOf(1), "rate " + rate);
                Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, H, 2), "rate " + rate);
            }
        }

        [Test]
        public void ABiteIntoAHole_CapturesItToo()
        {
            foreach (int rate in CrossRates)
            {
                // East 4 (1 u into the hole), North 1, then West back into the domain.
                Simulation sim = Build(rate, Legs((East, 4.0), (North, 1.0), (West, 6.0)), out int a);
                int hole = RectCellCount(sim.Grid, -2, -3, 2, 3);
                int before = sim.Grid.CountOf(1);
                var log = new EventLog(sim);

                RunUntilTime(sim, 1.5);

                SimEvent back = log.Single(SimEventType.Return, a);
                Assert.AreEqual(hole, back.Cells.Length, "rate " + rate + ": the hole is enclosed on every side, a bite takes it whole");
                Assert.AreEqual(before + hole, sim.Grid.CountOf(1), "rate " + rate);
            }
        }

        [Test]
        public void AReturnElsewhere_LeavesTheHoleAlone()
        {
            foreach (int rate in CrossRates)
            {
                // The pawn leaves the domain through its west side, loops outside and comes back: the hole is never entered.
                Simulation sim = Build(rate, Legs((West, 5.0), (North, 2.0), (East, 6.0)), out int a);
                int before = sim.Grid.CountOf(1);
                var log = new EventLog(sim);

                RunUntilTime(sim, 2.2);

                SimEvent back = log.Single(SimEventType.Return, a);
                Assert.That(back.Cells.Length, Is.GreaterThan(0), "rate " + rate + ": the loop outside the domain is captured");
                Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, H, 2), "rate " + rate + ": the hole the trail did not enter stays (step 4)");
                Assert.AreEqual(OwnerGrid.Neutral, OwnerAt(sim, H, -2), "rate " + rate);
                Assert.AreEqual(before + back.Cells.Length, sim.Grid.CountOf(1), "rate " + rate + ": nothing but the loop was added");
            }
        }
    }
}
