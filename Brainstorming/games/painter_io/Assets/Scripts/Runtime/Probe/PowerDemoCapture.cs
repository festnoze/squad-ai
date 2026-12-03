// Offline capture of the existing deterministic gameplay scenario. This is inert unless explicitly requested on the command line.
using System.Collections;
using System.IO;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(1000)]
    public sealed class PowerDemoCapture : MonoBehaviour
    {
        private GameDirector director;
        private string output;
        private string only;

        /// <summary>True once a capture started with CaptureOnly has written its frames.</summary>
        public bool Done { get; private set; }

        /// <summary>
        /// Captures ONE demo without the command line and without quitting (a PlayMode test drives it, so a demo can be
        /// redone without building the player): the frames go to path/name. Known names: "KillInheritance",
        /// "SeveredTerritory", "BombBonus".
        /// </summary>
        public static PowerDemoCapture CaptureOnly(GameDirector d, string path, string name)
        {
            var capture = new GameObject("PowerDemoCapture").AddComponent<PowerDemoCapture>();
            capture.director = d;
            capture.output = Path.GetFullPath(path);
            capture.only = name;
            d.SuppressAutoPause = true;
            return capture;
        }

        public static PowerDemoCapture TryCreate(GameDirector d)
        {
            if (!LaunchArgs.Has("-powerdemocapture")) return null;
            string path = LaunchArgs.Value("-powerdemocapture");
            if (string.IsNullOrEmpty(path) || path.StartsWith("-")) return null;
            var capture = new GameObject("PowerDemoCapture").AddComponent<PowerDemoCapture>();
            capture.director = d;
            capture.output = Path.GetFullPath(path);
            d.SuppressAutoPause = true;
            Application.runInBackground = true;
            return capture;
        }

        private IEnumerator Start()
        {
            yield return null;
            Directory.CreateDirectory(output);
            if (only != null)
            {
                var single = new RenderTexture(640, 360, 24) { name = "Power demo capture" };
                single.Create();
                Camera.main.targetTexture = single;
                if (only == "KillInheritance") yield return CaptureInheritance(single);
                else if (only == "SeveredTerritory") yield return CaptureSevered(single);
                else if (only == "BombBonus") yield return CaptureBomb(single);
                Camera.main.targetTexture = null;
                single.Release();
                Destroy(single);
                Done = true;
                yield break;
            }
            var controls = DemoScenario.CreateControllers();
            var returnHome = new ReturnAfterLasso(controls[0]);
            controls[0] = returnHome;
            controls[3] = new HomeCirclerController(DemoScenario.SecondCutterHome);
            var session = new GameSession(DemoScenario.CreateConfig(), DemoScenario.CreateSetup(GameSession.DefaultNames(4, 0)), controls, false);
            DemoScenario.AttachHooks(session.Sim);
            var monitor = new DemoScenario.Monitor(session.Sim);
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.LassoPocket && e.Player == 0) returnHome.Triggered = true;
                if (returnHome.Triggered && e.Player == 0 && e.Type == SimEventType.Return)
                    Debug.Log("[PowerDemoCapture] lasso return tick=" + session.Sim.Tick + " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            session.CountsForStats = false;
            director.StartRound(session);
            var target = new RenderTexture(640, 360, 24) { name = "Power demo capture" };
            target.Create();
            Camera.main.targetTexture = target;
            if (LaunchArgs.Has("-powerdemoeffects"))
            {
                yield return CaptureElimination(false, target);
                yield return CaptureConduction(target);
                Camera.main.targetTexture = null;
                target.Release();
                Destroy(target);
                Application.Quit();
                yield break;
            }
            if (LaunchArgs.Has("-powerdemorules"))
            {
                yield return CaptureSevered(target);
                yield return CaptureBridge(target);
                Camera.main.targetTexture = null;
                target.Release();
                Destroy(target);
                Application.Quit();
                yield break;
            }
            if (LaunchArgs.Has("-powerdemoarc"))
            {
                yield return CaptureArc(target);
                Camera.main.targetTexture = null;
                target.Release();
                Destroy(target);
                Application.Quit();
                yield break;
            }
            if (LaunchArgs.Has("-powerdemonew"))
            {
                yield return CaptureCoalescence(target);
                yield return CaptureElimination(false, target);
                yield return CaptureInheritance(target);
                yield return CaptureInertia(target);
                Camera.main.targetTexture = null;
                target.Release();
                Destroy(target);
                Application.Quit();
                yield break;
            }
            string[] ids = { "SparkSpeed", "Lasso" };
            long[] starts = { 360, 600 };
            long[] ends = { 520, 850 };
            int index = 0, count = 0;
            long next = starts[0];
            while (index < ids.Length && director.Session == session && !session.Sim.Ended)
            {
                if (session.Sim.Tick < next) { yield return null; continue; }
                if (session.Sim.Tick > ends[index])
                {
                    Debug.Log("[PowerDemoCapture] " + ids[index] + " frames=" + count);
                    index++;
                    if (index >= ids.Length) break;
                    next = starts[index];
                    count = 0;
                    continue;
                }
                yield return new WaitForEndOfFrame();
                string dir = Path.Combine(output, ids[index]);
                Directory.CreateDirectory(dir);
                var field = Object.FindFirstObjectByType<ActorFieldCamera>();
                if (field != null) { field.UpdateField(); field.GetComponent<Camera>().Render(); }
                Camera.main.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(dir, count.ToString("D04") + ".png"), image.EncodeToPNG());
                Destroy(image);
                count++;
                next += 4;
            }
            Debug.Log("[PowerDemoCapture] lasso=" + monitor.PocketTick + " cut=" + monitor.FirstCutTick + " saved=" + monitor.SavedReturnTick);

            // A second real session isolates domain growth, with an intentionally short interval to make it visible.
            var home = new Vec2d(-2, 0);
            var other = new Vec2d(12, 0);
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("Propagation(2,3)"));
            config.CellSize = 0.4; // Deliberately accentuate the same growth rule for a short instructional clip.
            var setup = new SimSetup
            {
                PlayerCount = 2,
                StartPositions = new[] { home + new Vec2d(1, 0), other + new Vec2d(1, 0) },
                StartHeadings = new[] { System.Math.PI / 2, System.Math.PI / 2 },
                HumanIndex = 0,
                Names = GameSession.DefaultNames(2, 0),
                Domain = grid => { grid.FillDisc(home, 3.5, 1); grid.FillDisc(other, 3.5, 2); }
            };
            var propagation = new GameSession(config, setup, new IController[]
                { new HomeCirclerController(home), new HomeCirclerController(other) }, false);
            propagation.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.DomainGrew && e.Player == 0)
                    Debug.Log("[PowerDemoCapture] propagation tick=" + propagation.Sim.Tick + " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            director.StartRound(propagation);
            count = 0;
            next = 4;
            string propagationDir = Path.Combine(output, "Propagation");
            Directory.CreateDirectory(propagationDir);
            while (director.Session == propagation && !propagation.Sim.Ended && next <= 284)
            {
                if (propagation.Sim.Tick < next) { yield return null; continue; }
                yield return new WaitForEndOfFrame();
                Camera.main.transform.position = new Vector3(-2, 0, CameraRig.CameraZ);
                Camera.main.orthographicSize = 7f;
                var field = Object.FindFirstObjectByType<ActorFieldCamera>();
                if (field != null) { field.UpdateField(); field.GetComponent<Camera>().Render(); }
                Camera.main.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(propagationDir, count.ToString("D04") + ".png"), image.EncodeToPNG());
                Destroy(image);
                count++;
                next += 4;
            }
            Debug.Log("[PowerDemoCapture] Propagation frames=" + count);
            yield return CaptureBonus(BonusType.Boost, target);
            yield return CaptureBonus(BonusType.Shield, target);
            yield return CaptureConduction(target);
            yield return CaptureBorderRide(target);
            yield return CaptureSelfCross(target);
            yield return CaptureCoalescence(target);
            yield return CaptureElimination(false, target);
            yield return CaptureInheritance(target);
            yield return CaptureInertia(target);
            Camera.main.targetTexture = null;
            target.Release();
            Destroy(target);
            Application.Quit();
        }

        private IEnumerator CaptureBonus(BonusType type, RenderTexture target)
        {
            var config = DemoScenario.CreateConfig();
            if (type == BonusType.Boost) config.BoostBonus = new BonusSpec(true, 60, 4);
            else config.ShieldBonus = new BonusSpec(true, 60, 4);
            var home = new Vec2d(-3, 0);
            var rival = new Vec2d(18, 12);
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { home, rival }, StartHeadings = new[] { 0.0, 0.0 },
                HumanIndex = 0, Names = GameSession.DefaultNames(2, 0),
                Domain = g => { g.FillDisc(home, 3, 1); g.FillDisc(rival, 3, 2); }
            };
            var session = new GameSession(config, setup, new IController[]
                { new ConstantHeading(), new HomeCirclerController(rival) }, false);
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.BonusPicked)
                    Debug.Log("[PowerDemoCapture] " + type + " picked tick=" + session.Sim.Tick + " player=" + e.Player);
            };
            director.StartRound(session);
            session.Sim.DebugPlaceBonus(type, new Vec2d(2, 0));
            string dir = Path.Combine(output, type == BonusType.Boost ? "BoostBonus" : "ShieldBonus");
            Directory.CreateDirectory(dir);
            long next = 4;
            int count = 0;
            while (director.Session == session && !session.Sim.Ended && next <= 264)
            {
                if (session.Sim.Tick < next) { yield return null; continue; }
                yield return new WaitForEndOfFrame();
                Camera.main.transform.position = new Vector3(2, 0, CameraRig.CameraZ);
                Camera.main.orthographicSize = 7f;
                var field = Object.FindFirstObjectByType<ActorFieldCamera>();
                if (field != null) { field.UpdateField(); field.GetComponent<Camera>().Render(); }
                Camera.main.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(dir, count.ToString("D04") + ".png"), image.EncodeToPNG());
                Destroy(image);
                count++;
                next += 4;
            }
            Debug.Log("[PowerDemoCapture] " + type + " frames=" + count);
        }

        private sealed class ConstantHeading : IController
        {
            private readonly double heading;
            public ConstantHeading(double heading = 0.0) { this.heading = heading; }
            public double? DesiredHeading(SimView view, int playerIndex) => heading;
        }

        private sealed class TimedHeading : IController
        {
            private readonly double[] times, headings;
            public TimedHeading(double[] times, double[] headings) { this.times = times; this.headings = headings; }
            public double? DesiredHeading(SimView view, int playerIndex)
            {
                int i = 0;
                while (i + 1 < times.Length && view.Time >= times[i + 1]) i++;
                return headings[i];
            }
        }

        private static void FillRect(OwnerGrid grid, byte owner, double x0, double y0, double x1, double y1)
        {
            for (int j = 0; j < grid.Size; j++) for (int i = 0; i < grid.Size; i++)
            {
                Vec2d p = grid.CellCenter(i, j);
                if (p.X >= x0 && p.X < x1 && p.Y >= y0 && p.Y < y1) grid.Set(j * grid.Size + i, owner);
            }
        }

        private IEnumerator CaptureCoalescence(RenderTexture target)
        {
            var hole = new Vec2d(-5.5, 0.5);
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("Coalescence(2,0)"));
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { new Vec2d(-0.9375, 0.0625), new Vec2d(23, 0) },
                StartHeadings = new[] { 0.0, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(2, 0),
                Domain = g => { FillRect(g, 1, -12, -4, 0, 4); FillRect(g, 0, -6, 0, -5, 1); g.FillDisc(new Vec2d(23, 0), 3, 2); }
            };
            var controls = new IController[] { new TimedHeading(new[] { 0.0, 4.0 / 6, 1.0 }, new[] { 0.0, System.Math.PI / 2, System.Math.PI }), new HomeCirclerController(new Vec2d(23, 0)) };
            var session = new GameSession(config, setup, controls, false);
            session.Sim.EventRaised += e => { if (e.Type == SimEventType.Return && e.Player == 0) Debug.Log("[PowerDemoCapture] Coalescence returned at " + session.Sim.Tick); };
            director.StartRound(session);
            yield return CaptureFixed(session, "Coalescence", target, new Vector2(-4, 0), 240);
            Debug.Log("[PowerDemoCapture] Coalescence hole owner=" + session.Sim.Grid.OwnerAt(hole));
        }

        private IEnumerator CaptureElimination(bool inherit, RenderTexture target)
        {
            // After the cut, the surviving domain grows on the open sides. The freed side stays scorched.
            var traits = RuleTraits.Parse(inherit ? "KillInheritance(1,0)" : "ScorchedEarth(15,0);Propagation(2.2,8)");
            var config = DemoScenario.CreateConfig(traits);
            var setup = new SimSetup
            {
                PlayerCount = 3, StartPositions = new[] { new Vec2d(-5, 0), new Vec2d(4, 0), new Vec2d(20, 20) },
                StartHeadings = new[] { 0.0, 0.0, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(3, 0),
                Domain = g => { FillRect(g, 1, -10, -4, 0, 4); FillRect(g, 2, 0, -4, 8, 4); g.FillDisc(new Vec2d(20, 20), 3, 3); }
            };
            var session = new GameSession(config, setup, new IController[] { new HomeCirclerController(new Vec2d(-5, 0)), new ConstantHeading(), new HomeCirclerController(new Vec2d(20, 20)) }, false);
            session.Sim.DebugSetTrail(1, new[] { new Vec2d(-5, -7), new Vec2d(5, -7) });
            session.Sim.BeforeTick += s => { if (s.Tick == 60) s.DebugForceCut(1, s.Players[1].Trail.Length - 0.05, 0); };
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.Eliminated || e.Type == SimEventType.DomainInherited ||
                    (!inherit && e.Type == SimEventType.DomainGrew && e.Player == 0))
                    Debug.Log("[PowerDemoCapture] " + (inherit ? "inherit" : "scorch") + " " + e.Type +
                        " tick=" + session.Sim.Tick + " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            director.StartRound(session);
            yield return CaptureFixed(session, inherit ? "KillInheritance" : "ScorchedEarth", target, Vector2.zero, inherit ? 220 : 276);
            if (!inherit)
            {
                var grid = session.Sim.Grid;
                bool stillBurned = grid.TryCellOf(new Vec2d(0.5, 0), out int x, out int y) &&
                    session.Sim.View.IsScorched(grid.Index(x, y));
                Debug.Log("[PowerDemoCapture] scorch shared edge is still scorched=" + stillBurned);
            }
        }

        /// <summary>
        /// Kill inheritance: the rival's domain has a shape of its own (a cross), away from ours. The rival is out on a
        /// loop; our pawn leaves home and cuts its trail, the spark catches it before it gets home, and the cross takes
        /// our color (joined to our domain by the band of rule v1.6). The rival is slowed so the chase ends in view.
        /// </summary>
        private IEnumerator CaptureInheritance(RenderTexture target)
        {
            const double h = 0.0625;
            const double up = System.Math.PI / 2;
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("KillInheritance(1,0)"));
            config.PawnSpeedFactors = new[] { 1.0, 0.6, 1.0 };
            var far = new Vec2d(24, 24);
            var setup = new SimSetup
            {
                PlayerCount = 3, StartPositions = new[] { new Vec2d(-7 + h, -1 + h), new Vec2d(7 + h, h), far },
                StartHeadings = new[] { 0.0, up, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(3, 0),
                Domain = g =>
                {
                    FillRect(g, 1, -11, -3, -6, 3);
                    FillRect(g, 2, 3.5, -1.5, 10.5, 1.5);   // the cross: its horizontal bar
                    FillRect(g, 2, 5.5, -5, 8.5, 5);        // and its vertical bar
                    g.FillDisc(far, 3, 3);
                }
            };
            var controls = new IController[]
            {
                // Ours: east across the rival's trail, then a turn inside its loop until the rival is gone, then back west
                // above our domain (it stays out: a return would add a capture of its own to the picture).
                new TimedHeading(new[] { 0.0, 1.4, 2.15 }, new[] { 0.0, up, System.Math.PI }),
                // The rival: up along the left side of its loop, then east toward the top arm of its cross.
                new TimedHeading(new[] { 0.0, 0.55 }, new[] { up, 0.0 }),
                new HomeCirclerController(far)
            };
            var session = new GameSession(config, setup, controls, false);
            session.Sim.DebugSetTrail(1, new[] { new Vec2d(5.5, -3.5 + h), new Vec2d(-1 + h, -3.5 + h), new Vec2d(-1 + h, 2.5) });
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.Cut || e.Type == SimEventType.Eliminated || e.Type == SimEventType.DomainInherited ||
                    e.Type == SimEventType.InheritanceBridged || e.Type == SimEventType.Return)
                    Debug.Log("[PowerDemoCapture] inherit " + e.Type + " tick=" + session.Sim.Tick + " player=" + e.Player +
                        " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            director.StartRound(session);
            yield return CaptureFixed(session, "KillInheritance", target, Vector2.zero, 200);
        }

        private IEnumerator CaptureInertia(RenderTexture target)
        {
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("Inertia(200,0)"));
            var home = new Vec2d(-6, 0); var other = new Vec2d(20, 20);
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { home, other }, StartHeadings = new[] { 0.0, 0.0 },
                HumanIndex = 0, Names = GameSession.DefaultNames(2, 0),
                Domain = g => { g.FillDisc(home, 2, 1); g.FillDisc(other, 3, 2); }
            };
            var controls = new IController[] { new TimedHeading(new[] { 0.0, 0.7 }, new[] { 0.0, System.Math.PI / 2 }), new HomeCirclerController(other) };
            var session = new GameSession(config, setup, controls, false);
            director.StartRound(session);
            yield return CaptureFixed(session, "Inertia", target, new Vector2(-2, 3), 180);
            Debug.Log("[PowerDemoCapture] Inertia turn rate=" + session.Sim.Config.TurnRateDeg);
        }

        private IEnumerator CaptureArc(RenderTexture target)
        {
            const double h = 0.0625;
            double startY = h - 0.882 - 6.0 * 0.513;
            double turnAt = (h - 0.75 - startY) / 6.0;
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("ArcReach(1.4,0)"));
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { new Vec2d(-26 + h, 22 + h), new Vec2d(-5 + h, startY) },
                StartHeadings = new[] { 0.0, System.Math.PI / 2 }, HumanIndex = 1, Names = GameSession.DefaultNames(2, 1),
                Domain = g => { FillRect(g, 1, -28, 20, -24, 24); FillRect(g, 2, -7, -6, -3, -3.5); }
            };
            var controls = new IController[] { new ConstantHeading(), new TimedHeading(new[] { 0.0, turnAt }, new[] { System.Math.PI / 2, -System.Math.PI / 2 }) };
            var session = new GameSession(config, setup, controls, false);
            session.Sim.DebugSetTrail(0, new[] { new Vec2d(-10, h), new Vec2d(0, h) });
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.Cut) Debug.Log("[PowerDemoCapture] ArcReach cut tick=" + session.Sim.Tick + " victim=" + e.Player + " attacker=" + e.Other);
            };
            director.StartRound(session);
            yield return CaptureFixed(session, "ArcReach", target, new Vector2(-5, -1), 180);
            Debug.Log("[PowerDemoCapture] ArcReach scale=" + session.Sim.Config.ContactScale);
        }

        /// <summary>
        /// Severed domain, to the cutter (the skill of the tree, rule v2.4): our pawn crosses the rival's domain and comes
        /// home; the capture cuts that domain in two. The rival keeps the part where it stands; the other part blinks
        /// (DomainField.SeverBlinkSeconds), then takes our color.
        /// </summary>
        private IEnumerator CaptureSevered(RenderTexture target)
        {
            const double h = 0.0625;
            var config = DemoScenario.CreateConfig(); config.SeveredDomain = SeveredDomainRule.Capturer;
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { new Vec2d(-4.5 + h, 1 + h), new Vec2d(-1 + h, 4 + h) },
                StartHeadings = new[] { 0.0, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(2, 0),
                Domain = g => { FillRect(g, 1, -12, -8, -4, 8); FillRect(g, 2, -4, -6, 2, 6); }
            };
            // Ours: east across the rival's domain and out of it, south, then back west to our domain (home at about 2.9 s),
            // where it turns north so it stays home until the end of the clip.
            var controls = new IController[] { new TimedHeading(new[] { 0.0, 8.0 / 6, 10.0 / 6, 3.3 }, new[] { 0.0, -System.Math.PI / 2, System.Math.PI, System.Math.PI / 2 }), new HomeCirclerController(new Vec2d(-1 + h, 4 + h)) };
            var session = new GameSession(config, setup, controls, false);
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.DomainSevered || (e.Type == SimEventType.Return && e.Player == 0))
                    Debug.Log("[PowerDemoCapture] Severed " + e.Type + " tick=" + session.Sim.Tick + " recipient=" + e.Recipient + " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            director.StartRound(session);
            yield return CaptureFixed(session, "SeveredTerritory", target, new Vector2(-4, 0), 284, 9f);
        }

        /// <summary>
        /// Bomb bonus (rule v2.5): our pawn leaves home and reaches a bomb lying beside a rival's domain. The circle grows,
        /// the rival standing inside it is eliminated, and the disc (with the band of our trail) becomes our domain, where
        /// our pawn then stays.
        /// </summary>
        private IEnumerator CaptureBomb(RenderTexture target)
        {
            const double h = 0.0625;
            var bomb = new Vec2d(1, 0);
            var config = DemoScenario.CreateConfig();
            config.BombBonus = new BonusSpec(true, 60, 0);
            config.BombRadius = 5.0;
            var rivalHome = new Vec2d(4.3 + h, h);   // it circles 1.5 u around this point: never on the bomb, always in the blast
            var far = new Vec2d(24, 24);
            var setup = new SimSetup
            {
                PlayerCount = 3, StartPositions = new[] { new Vec2d(-7 + h, h), rivalHome, far },
                StartHeadings = new[] { 0.0, 0.0, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(3, 0),
                Domain = g => { FillRect(g, 1, -12, -4, -6, 4); FillRect(g, 2, 2.5, -3, 7.5, 3); g.FillDisc(far, 3, 3); }
            };
            var ours = new SwitchController(new ConstantHeading(), new HomeCirclerController(bomb));
            var controls = new IController[] { ours, new HomeCirclerController(rivalHome), new HomeCirclerController(far) };
            var session = new GameSession(config, setup, controls, false);
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.BombExploded) ours.Switched = true;
                if (e.Type == SimEventType.BonusPicked || e.Type == SimEventType.BombExploded || e.Type == SimEventType.Eliminated)
                    Debug.Log("[PowerDemoCapture] Bomb " + e.Type + " tick=" + session.Sim.Tick + " player=" + e.Player + " other=" + e.Other
                              + " cause=" + e.Cause + " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            director.StartRound(session);
            session.Sim.DebugPlaceBonus(BonusType.Bomb, bomb);
            yield return CaptureFixed(session, "BombBonus", target, new Vector2(0, 0), 240, 8f);
        }

        /// <summary>A controller that hands over to another one when Switched is set.</summary>
        private sealed class SwitchController : IController
        {
            private readonly IController first, second;
            public bool Switched;
            public SwitchController(IController first, IController second) { this.first = first; this.second = second; }
            public double? DesiredHeading(SimView view, int playerIndex) => (Switched ? second : first).DesiredHeading(view, playerIndex);
        }

        private IEnumerator CaptureBridge(RenderTexture target)
        {
            const double h = 0.0625;
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("KillInheritance(1,0)"));
            config.SparkSpeedFactor = 2.1;
            config.InheritanceBridge = InheritanceBridgeRule.Bridge;
            var setup = new SimSetup
            {
                PlayerCount = 4, StartPositions = new[] { new Vec2d(-5 + h, -2 + h), new Vec2d(10 + h, h), new Vec2d(24, 24), new Vec2d(-24, 24) },
                StartHeadings = new[] { 0.0, System.Math.PI, 0.0, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(4, 0),
                Domain = g => { FillRect(g, 1, -12, -4, -4, 4); FillRect(g, 2, 6, -4, 14, 4); g.FillDisc(new Vec2d(24, 24), 3, 3); g.FillDisc(new Vec2d(-24, 24), 3, 4); }
            };
            var controls = new IController[]
            {
                new TimedHeading(new[] { 0.0, 0.5, 11.0 / 6, 25.0 / 6 }, new[] { 0.0, -System.Math.PI / 2, 0.0, System.Math.PI / 2 }),
                new ConstantHeading(System.Math.PI), new HomeCirclerController(new Vec2d(24, 24)), new HomeCirclerController(new Vec2d(-24, 24))
            };
            var session = new GameSession(config, setup, controls, false);
            session.Sim.DebugSetTrail(1, new[] { new Vec2d(10 + h, -4), new Vec2d(10 + h, -8 + h), new Vec2d(2 + h, -8 + h) });
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.InheritanceBridged || e.Type == SimEventType.DomainInherited || e.Type == SimEventType.Cut)
                    Debug.Log("[PowerDemoCapture] Bridge " + e.Type + " tick=" + session.Sim.Tick + " cells=" + (e.Cells == null ? 0 : e.Cells.Length));
            };
            director.StartRound(session);
            yield return CaptureFixed(session, "BridgeBand", target, new Vector2(1, -3), 260, 10f);
        }

        private IEnumerator CaptureFixed(GameSession session, string name, RenderTexture target, Vector2 center, int endTick,
            float cameraSize = 7f, System.Action<int> recordFrame = null)
        {
            string dir = Path.Combine(output, name);
            Directory.CreateDirectory(dir);
            long next = 4; int count = 0;
            while (director.Session == session && !session.Sim.Ended && next <= endTick)
            {
                if (session.Sim.Tick < next) { yield return null; continue; }
                // WaitForEndOfFrame never comes back in batch mode (a capture driven by a test): render at once there.
                if (!Application.isBatchMode) yield return new WaitForEndOfFrame();
                Camera.main.transform.position = new Vector3(center.x, center.y, CameraRig.CameraZ);
                Camera.main.orthographicSize = cameraSize;
                var field = Object.FindFirstObjectByType<ActorFieldCamera>();
                if (field != null) { field.UpdateField(); field.GetComponent<Camera>().Render(); }
                Camera.main.Render();
                RenderTexture previous = RenderTexture.active; RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(dir, count.ToString("D04") + ".png"), image.EncodeToPNG()); Destroy(image);
                recordFrame?.Invoke(count);
                count++; next += 4;
            }
            Debug.Log("[PowerDemoCapture] " + name + " frames=" + count);
        }

        private IEnumerator CaptureSelfCross(RenderTexture target)
        {
            var controls = DemoScenario.CreateControllers();
            var returnHome = new ReturnAfterLasso(controls[0]);
            controls[0] = returnHome;
            controls[3] = new HomeCirclerController(DemoScenario.SecondCutterHome);
            var session = new GameSession(DemoScenario.CreateConfig(), DemoScenario.CreateSetup(GameSession.DefaultNames(4, 0)), controls, false);
            session.Sim.EventRaised += e =>
            {
                if (e.Type == SimEventType.LassoCrossNoCharge && e.Player == 0)
                {
                    returnHome.Triggered = true;
                    Debug.Log("[PowerDemoCapture] self crossing survived tick=" + session.Sim.Tick);
                }
            };
            director.StartRound(session);
            string dir = Path.Combine(output, "SelfCross");
            Directory.CreateDirectory(dir);
            long next = 600;
            int count = 0;
            while (director.Session == session && !session.Sim.Ended && next <= 800)
            {
                if (session.Sim.Tick < next) { yield return null; continue; }
                yield return new WaitForEndOfFrame();
                var field = Object.FindFirstObjectByType<ActorFieldCamera>();
                if (field != null) { field.UpdateField(); field.GetComponent<Camera>().Render(); }
                Camera.main.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(dir, count.ToString("D04") + ".png"), image.EncodeToPNG());
                Destroy(image);
                count++;
                next += 4;
            }
            Debug.Log("[PowerDemoCapture] SelfCross frames=" + count + " triggered=" + returnHome.Triggered);
        }

        private IEnumerator CaptureConduction(RenderTexture target)
        {
            // Exaggerate the factor only in this recording. Keep the camera and direction fixed at the boundary.
            var config = DemoScenario.CreateConfig(RuleTraits.Parse("Conduction(2.5,0)"));
            config.PawnSpeed = 4;
            var start = new Vec2d(-15, 0);
            var rival = new Vec2d(18, -18);
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { start, rival }, StartHeadings = new[] { 0.0, 0.0 },
                HumanIndex = 0, Names = GameSession.DefaultNames(2, 0),
                Domain = g => { FillRect(g, 1, -18, -3.8, 0, 3.8); g.FillDisc(rival, 3, 2); }
            };
            var session = new GameSession(config, setup, new IController[]
                { new ConstantHeading(), new HomeCirclerController(rival) }, false);
            var center = new Vector2(-3, 0);
            const float size = 8.5f;
            using var frames = new StreamWriter(Path.Combine(output, "Conduction.csv"));
            frames.WriteLine("frame,tick,x,home");
            director.StartRound(session);
            yield return CaptureFixed(session, "Conduction", target, center, 232, size, index =>
            {
                var pawn = session.Sim.Players[0];
                float x = Camera.main.WorldToViewportPoint(new Vector3((float)pawn.Pos.X, 0, 0)).x * target.width;
                int own = session.Sim.Grid.Cells[pawn.Cell] == pawn.Id ? 1 : 0;
                frames.WriteLine(System.FormattableString.Invariant($"{index},{session.Sim.Tick},{x:F2},{own}"));
            });
        }

        private IEnumerator CaptureBorderRide(RenderTexture target)
        {
            var config = DemoScenario.CreateConfig();
            config.BorderRide = BorderRideRule.On;
            config.BorderRideDelay = 0.5;
            var home = new Vec2d(0, 27.5);
            var rival = new Vec2d(18, -18);
            var setup = new SimSetup
            {
                PlayerCount = 2, StartPositions = new[] { home, rival },
                StartHeadings = new[] { System.Math.PI / 3, 0.0 }, HumanIndex = 0, Names = GameSession.DefaultNames(2, 0),
                Domain = g => { g.FillDisc(home, 3.5, 1); g.FillDisc(rival, 3, 2); }
            };
            var session = new GameSession(config, setup, new IController[]
                { new ConstantHeading(System.Math.PI / 3), new HomeCirclerController(rival) }, false);
            director.StartRound(session);
            string dir = Path.Combine(output, "BorderRide");
            Directory.CreateDirectory(dir);
            long next = 4;
            int count = 0;
            bool logged = false;
            while (director.Session == session && !session.Sim.Ended && next <= 200)
            {
                if (!logged && session.Sim.Players[0].BorderRiding)
                {
                    logged = true;
                    Debug.Log("[PowerDemoCapture] border ride tick=" + session.Sim.Tick);
                }
                if (session.Sim.Tick < next) { yield return null; continue; }
                yield return new WaitForEndOfFrame();
                Camera.main.transform.position = new Vector3((float)session.Sim.Players[0].Pos.X, 29, CameraRig.CameraZ);
                Camera.main.orthographicSize = 7f;
                var field = Object.FindFirstObjectByType<ActorFieldCamera>();
                if (field != null) { field.UpdateField(); field.GetComponent<Camera>().Render(); }
                Camera.main.Render();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(dir, count.ToString("D04") + ".png"), image.EncodeToPNG());
                Destroy(image);
                count++;
                next += 4;
            }
            Debug.Log("[PowerDemoCapture] BorderRide frames=" + count + " active=" + logged);
        }

        private sealed class ReturnAfterLasso : IController
        {
            private readonly IController original;
            public bool Triggered;
            public ReturnAfterLasso(IController original) { this.original = original; }
            public double? DesiredHeading(SimView view, int playerIndex)
            {
                if (!Triggered) return original.DesiredHeading(view, playerIndex);
                Vec2d delta = DemoScenario.HumanHome - view.Player(playerIndex).Pos;
                return System.Math.Atan2(delta.Y, delta.X);
            }
        }
    }
}
