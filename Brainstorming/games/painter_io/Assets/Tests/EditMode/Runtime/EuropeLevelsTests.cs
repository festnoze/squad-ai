using System.Linq;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

public sealed class EuropeLevelsTests
{
    [Test]
    public void EveryCountryHasAFlagAndFourPlayableStarts()
    {
        var countries = EuropeCatalog.Load().countries;
        Assert.That(countries.Select(country => country.code).Distinct().Count(), Is.EqualTo(46));
        CollectionAssert.IsSubsetOf(new[] { "GB", "TR", "CY", "VA", "XK" }, countries.Select(country => country.code));
        Assert.That(countries.Any(country => country.code == "RU"), Is.False);

        foreach (var country in countries)
        {
            Assert.That(Resources.Load<Texture2D>("EuropeFlags/" + country.code), Is.Not.Null, country.code);
            var config = new SimConfig();
            var setup = new SimSetup();
            country.Configure(config, setup);
            var sim = new Simulation(config, new IController[4], setup);
            Assert.That(sim.Arena.Polygon, Is.Not.Null, country.code);
            Assert.That(sim.Grid.ArenaCellCount, Is.GreaterThan(3000), country.code);
            Assert.That(sim.Players.All(player => player.Home), Is.True, country.code);
            Assert.That(sim.Players.All(player => sim.Grid.CountOf(player.Id) > 250), Is.True, country.code);
            Assert.That(sim.Grid.CountOf(OwnerGrid.Neutral), Is.GreaterThan(sim.Grid.ArenaCellCount / 2), country.code);
        }
    }

    /// <summary>
    /// Rule v1.7 (contract 31): every country has a conquest goal. The conquerable cells (Simulation.ConquestCellCount)
    /// leave out only the rim band and the pieces beyond thin necks, and stay above Conquest.LazyFloor of the arena
    /// cells (the lazy mask of Simulation.ConquestReached relies on it). Reports the smallest share and the slowest mask.
    /// </summary>
    [Test]
    public void EveryCountryHasAReachableConquestGoal()
    {
        double minShare = 1.0, maxMs = 0.0;
        string minCode = "", slowCode = "";
        foreach (var country in EuropeCatalog.Load().countries)
        {
            var config = new SimConfig();
            var setup = new SimSetup();
            country.Configure(config, setup);
            var sim = new Simulation(config, new IController[4], setup);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int conquerable = sim.ConquestCellCount;
            watch.Stop();
            double share = conquerable / (double)sim.Grid.ArenaCellCount;
            Assert.That(share, Is.GreaterThan(PainterIO.Core.Conquest.LazyFloor), country.code + " conquerable share " + share);
            Assert.That(sim.ConquestTargetCells, Is.LessThanOrEqualTo(conquerable), country.code);
            for (int i = 0; i < 4; i++)
            {
                Assert.That(sim.ConquestPercent(i), Is.GreaterThan(0.0), country.code + " start disc " + i + " counts");
            }
            if (share < minShare)
            {
                minShare = share;
                minCode = country.code;
            }
            if (watch.Elapsed.TotalMilliseconds > maxMs)
            {
                maxMs = watch.Elapsed.TotalMilliseconds;
                slowCode = country.code;
            }
        }
        Debug.Log("[EuropeLevels] smallest conquerable share " + minShare.ToString("F3") + " (" + minCode + "), slowest mask "
                  + maxMs.ToString("F1") + " ms (" + slowCode + ")");
        TestContext.WriteLine("smallest conquerable share " + minShare.ToString("F3") + " (" + minCode + "), slowest mask "
                              + maxMs.ToString("F1") + " ms (" + slowCode + ")");
    }

    /// <summary>
    /// Rule v2.12 (docs/COUNTRY_SIZE.md): at the default parameters and at the extreme pairs (largestArea 0.25, sizeRatio
    /// 10) and (4, 1), every country builds through CountrySize.Apply + Configure, keeps four home starts with their discs,
    /// and keeps more than Conquest.LazyFloor of its arena cells conquerable. At the defaults: the play areas follow the
    /// rank (except the countries stopped by the largest-arena guard), largest / smallest is 3 within 2 %, and a few half
    /// sizes match section 7 of the spec. Reports the slowest round setup. The test parameters never read the json file.
    /// </summary>
    [Test]
    public void EveryCountryWorksAtEveryCountrySizeParameter()
    {
        var pairs = new[]
        {
            new[] { CountrySizing.DefaultLargestArea, CountrySizing.DefaultSizeRatio },
            new[] { CountrySizing.MinLargestArea, CountrySizing.MaxSizeRatio },
            new[] { CountrySizing.MaxLargestArea, CountrySizing.MinSizeRatio },
        };
        var countries = EuropeCatalog.Load().countries;
        try
        {
            foreach (double[] pair in pairs)
            {
                CountrySize.SetForTests(pair[0], pair[1]);
                Assert.That(CountrySize.LargestArea, Is.EqualTo(pair[0]));
                Assert.That(CountrySize.SizeRatio, Is.EqualTo(pair[1]));
                string label = "(" + pair[0] + ", " + pair[1] + ")";
                double slowest = 0.0;
                string slowCode = "";
                var areaByRank = new double[countries.Length];
                var guardedByRank = new bool[countries.Length];
                foreach (var country in countries)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var config = new SimConfig();
                    CountrySize.Apply(config, country);
                    var setup = new SimSetup();
                    country.Configure(config, setup);
                    var sim = new Simulation(config, new IController[4], setup);
                    int conquerable = sim.ConquestCellCount;
                    watch.Stop();
                    string tag = country.code + " " + label;
                    Assert.That(config.ArenaHalfSize, Is.EqualTo(CountrySize.HalfSizeOf(country)), tag);
                    Assert.That(config.ArenaHalfSize, Is.LessThanOrEqualTo(CountrySizing.MaxHalfSize), tag);
                    Assert.That(sim.Grid.Size, Is.EqualTo(config.GridSize), tag);
                    Assert.That(sim.Players.All(player => player.Home), Is.True, tag);
                    Assert.That(sim.Players.All(player => sim.Grid.CountOf(player.Id) > 250), Is.True, tag);
                    Assert.That(conquerable / (double)sim.Grid.ArenaCellCount, Is.GreaterThan(PainterIO.Core.Conquest.LazyFloor), tag);

                    // The scaled outline really encloses the play area CountrySize reports.
                    double area = CountrySize.PlayAreaOf(country);
                    Assert.That(config.ArenaBoundary.Area, Is.EqualTo(area).Within(area * 1e-6), tag);
                    int rank = CountrySize.RankOf(country);
                    areaByRank[rank] = area;
                    guardedByRank[rank] = config.ArenaHalfSize >= CountrySizing.MaxHalfSize
                                          && area < CountrySize.TargetPlayArea(country) * 0.98;
                    if (watch.Elapsed.TotalMilliseconds > slowest)
                    {
                        slowest = watch.Elapsed.TotalMilliseconds;
                        slowCode = country.code;
                    }
                }
                TestContext.WriteLine(label + ": slowest setup (Configure + Simulation + conquest mask) " + slowest.ToString("F1")
                                      + " ms (" + slowCode + ")");

                if (pair[0] != CountrySizing.DefaultLargestArea || pair[1] != CountrySizing.DefaultSizeRatio) continue;
                double previous = 0.0;
                for (int r = 0; r < areaByRank.Length; r++)
                {
                    if (guardedByRank[r]) continue;
                    Assert.That(areaByRank[r], Is.GreaterThan(previous), "rank " + r + " " + label);
                    previous = areaByRank[r];
                }
                Assert.That(areaByRank.Max() / areaByRank.Min(), Is.EqualTo(3.0).Within(3.0 * 0.02), "largest / smallest " + label);
                Assert.That(guardedByRank.Count(g => g), Is.EqualTo(2), "Norway and Sweden are stopped by the largest arena");
                var expected = new[] { ("FR", 44.5), ("MC", 39.0), ("NO", 71.5), ("SE", 71.5), ("TR", 63.875), ("VA", 30.25), ("GB", 63.375) };
                foreach (var (code, half) in expected)
                {
                    var country = countries.First(c => c.code == code);
                    Assert.That(CountrySize.HalfSizeOf(country), Is.EqualTo(half), code + " half size (docs/COUNTRY_SIZE.md section 7)");
                }
                Assert.That(CountrySize.RankOf(countries.First(c => c.code == "VA")), Is.EqualTo(0));
                Assert.That(CountrySize.RankOf(countries.First(c => c.code == "TR")), Is.EqualTo(countries.Length - 1));
            }
        }
        finally
        {
            CountrySize.ResetForTests();
        }
    }

    [Test]
    public void CrossingANarrowInletCannotSkipTheBorder()
    {
        var outline = new[]
        {
            new Vec2d(-2, -2), new Vec2d(2, -2), new Vec2d(2, 2),
            new Vec2d(0.02, 2), new Vec2d(0.02, -1), new Vec2d(-0.02, -1),
            new Vec2d(-0.02, 2), new Vec2d(-2, 2)
        };
        var arena = new Arena(3, 0, 0.05, new ArenaPolygon(outline, new Vec2d(-1, 0)));
        var start = new Vec2d(-0.1, 1);
        var end = arena.Step(start, new Vec2d(0.3, 0), 0.6);
        Assert.That(end.X, Is.LessThanOrEqualTo(-0.07));
        Assert.That(arena.SignedDistance(end), Is.LessThanOrEqualTo(-arena.Margin));
        Assert.That(arena.Step(end, new Vec2d(0.03, 0.12), 0.6).Y, Is.GreaterThan(end.Y));
    }
}
