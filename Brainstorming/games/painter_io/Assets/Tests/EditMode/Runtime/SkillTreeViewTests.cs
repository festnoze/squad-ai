// The skill tree screen (designer requests of 2026-12-03): the pan and zoom math (SkillTreeView, pure functions), the
// compact layout drawn larger (SkillTreeLayout, SkillTreeScreen.FitTree) and the per-node pictures (SkillTreeArt).
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public class SkillTreeViewTests
    {
        private static readonly Vector2 Content = new Vector2(1000f, 1600f);
        private static readonly Vector2 View = new Vector2(1080f, 1664f);

        // ------------------------------------------------------------------------------------------------------------
        // Pan and zoom.

        [Test]
        public void ScaleRange_GoesFromTheWholeTreeToACloseUp()
        {
            SkillTreeView.ScaleRange(1f, Content, View, out float min, out float max);
            Assert.AreEqual(1f, min, 1e-5f, "the content fits at its default scale: the minimum is the default");
            Assert.AreEqual(SkillTreeView.CloseUpScale, max, 1e-5f);

            // A content larger than the view (it did not fit even at MinFit): the minimum shows all of it.
            var big = new Vector2(2000f, 2400f);
            SkillTreeView.ScaleRange(0.85f, big, View, out min, out max);
            Assert.AreEqual(Mathf.Min(View.x / big.x, View.y / big.y), min, 1e-5f);
            Assert.GreaterOrEqual(max, min * SkillTreeView.MinZoomRange - 1e-5f);

            // A tree enlarged for a landscape phone (TreeZoom 2.5): the default stays reachable.
            SkillTreeView.ScaleRange(2.5f, new Vector2(400f, 300f), View, out min, out max);
            Assert.LessOrEqual(min, 2.5f);
            Assert.GreaterOrEqual(max, 2.5f);
        }

        [Test]
        public void ClampScale_KeepsTheRange()
        {
            Assert.AreEqual(0.9f, SkillTreeView.ClampScale(0.2f, 0.9f, 2f), 1e-6f);
            Assert.AreEqual(2f, SkillTreeView.ClampScale(7f, 0.9f, 2f), 1e-6f);
            Assert.AreEqual(1.3f, SkillTreeView.ClampScale(1.3f, 0.9f, 2f), 1e-6f);
            Assert.AreEqual(0.9f, SkillTreeView.ClampScale(float.NaN, 0.9f, 2f), 1e-6f);
        }

        [Test]
        public void ClampPan_NeverLosesTheTree()
        {
            // Smaller than the view along both axes: centred.
            Assert.AreEqual(Vector2.zero, SkillTreeView.ClampPan(new Vector2(300f, -500f), Content, 1f, View));
            // Twice as large: the content's edges never come inside the view's edges.
            float scale = 2f;
            float limitX = (Content.x * scale - View.x) * 0.5f, limitY = (Content.y * scale - View.y) * 0.5f;
            Vector2 far = SkillTreeView.ClampPan(new Vector2(5000f, -5000f), Content, scale, View);
            Assert.AreEqual(limitX, far.x, 1e-3f);
            Assert.AreEqual(-limitY, far.y, 1e-3f);
            Vector2 inside = SkillTreeView.ClampPan(new Vector2(100f, 50f), Content, scale, View);
            Assert.AreEqual(new Vector2(100f, 50f), inside);
            // The view stays covered: the content's left edge is left of the view's, its right edge right of it.
            float left = far.x - Content.x * scale * 0.5f, right = far.x + Content.x * scale * 0.5f;
            Assert.LessOrEqual(left, -View.x * 0.5f + 1e-3f);
            Assert.GreaterOrEqual(right, View.x * 0.5f - 1e-3f);
            Assert.AreEqual(Vector2.zero, SkillTreeView.ClampPan(new Vector2(float.NaN, float.NaN), Content, scale, View));
        }

        [Test]
        public void ZoomAbout_KeepsThePointUnderTheFocusFixed()
        {
            var pans = new[] { Vector2.zero, new Vector2(120f, -80f), new Vector2(-400f, 300f) };
            var foci = new[] { Vector2.zero, new Vector2(200f, 350f), new Vector2(-510f, -800f) };
            var scales = new[] { 0.9f, 1f, 1.7f };
            foreach (Vector2 pan in pans)
            foreach (Vector2 focus in foci)
            foreach (float scale in scales)
            foreach (float next in new[] { 0.95f, 1.4f, 2f })
            {
                Vector2 before = SkillTreeView.ContentPoint(pan, scale, focus);
                Vector2 newPan = SkillTreeView.ZoomAbout(pan, scale, next, focus);
                Vector2 after = SkillTreeView.ContentPoint(newPan, next, focus);
                Assert.AreEqual(before.x, after.x, 1e-3f, "x under " + focus);
                Assert.AreEqual(before.y, after.y, 1e-3f, "y under " + focus);
            }
            // Zooming toward the centre of a centred view keeps it centred.
            Assert.AreEqual(Vector2.zero, SkillTreeView.ZoomAbout(Vector2.zero, 1f, 2f, Vector2.zero));
        }

        [Test]
        public void TapAndDrag_AreSeparatedByTheThreshold()
        {
            float threshold = SkillTreeView.DragThreshold(420f);
            Assert.AreEqual(420f * SkillTreeView.DragInches, threshold, 1e-3f, "about 1.5 mm on a 420 dpi phone");
            Assert.AreEqual(SkillTreeView.UnknownDpiDragPixels, SkillTreeView.DragThreshold(0f));
            Assert.AreEqual(SkillTreeView.MinDragPixels, SkillTreeView.DragThreshold(96f), "a desktop monitor");
            Assert.AreEqual(SkillTreeView.MaxDragPixels, SkillTreeView.DragThreshold(4000f));
            var start = new Vector2(500f, 500f);
            Assert.IsFalse(SkillTreeView.IsDrag(start, start, threshold), "no movement: a tap");
            Assert.IsFalse(SkillTreeView.IsDrag(start, start + new Vector2(threshold * 0.6f, threshold * 0.6f), threshold), "a jitter: still a tap");
            Assert.IsTrue(SkillTreeView.IsDrag(start, start + new Vector2(threshold, 0f), threshold));
            Assert.IsTrue(SkillTreeView.IsDrag(start, start + new Vector2(0f, -3f * threshold), threshold));
        }

        [Test]
        public void Wheel_Pinch_SmoothAndFling()
        {
            Assert.AreEqual(1f, SkillTreeView.WheelFactor(0f));
            Assert.AreEqual(1f, SkillTreeView.WheelFactor(float.NaN));
            float notchIn = SkillTreeView.WheelFactor(120f), notchOut = SkillTreeView.WheelFactor(-120f);
            Assert.Greater(notchIn, 1f, "up zooms in");
            Assert.Less(notchOut, 1f);
            Assert.AreEqual(1f, notchIn * notchOut, 1e-5f, "one notch in then one out comes back");
            Assert.AreEqual(SkillTreeView.WheelFactor(360f), SkillTreeView.WheelFactor(5000f), 1e-5f, "a fast wheel is capped");

            Assert.AreEqual(2f, SkillTreeView.PinchScale(1f, 100f, 200f), 1e-6f);
            Assert.AreEqual(0.5f, SkillTreeView.PinchScale(1f, 300f, 150f), 1e-6f);
            Assert.AreEqual(1.3f, SkillTreeView.PinchScale(1.3f, 0f, 150f), 1e-6f, "a degenerate pinch changes nothing");

            float once = SkillTreeView.Smooth(1f, 2f, SkillTreeView.ZoomSharpness, 0.1f);
            float twice = SkillTreeView.Smooth(SkillTreeView.Smooth(1f, 2f, SkillTreeView.ZoomSharpness, 0.05f), 2f, SkillTreeView.ZoomSharpness, 0.05f);
            Assert.AreEqual(once, twice, 1e-4f, "frame rate independent");
            Assert.Greater(once, 1f);
            Assert.Less(once, 2f);
            Assert.AreEqual(1f, SkillTreeView.Smooth(1f, 2f, SkillTreeView.ZoomSharpness, 0f));

            Vector2 v = new Vector2(1000f, -500f);
            Vector2 later = SkillTreeView.Decelerate(v, 1f);
            Assert.AreEqual(v.x * SkillTreeView.FlingDeceleration, later.x, 1e-2f);
            Assert.AreEqual(Vector2.zero, SkillTreeView.Decelerate(new Vector2(5f, 0f), 0.016f), "a slow fling stops");
        }

        // ------------------------------------------------------------------------------------------------------------
        // The compact layout, drawn larger.

        private static float TreeHeight(float screenHeight) => screenHeight - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin;

        [TestCase(1920f, 0.9f)]
        [TestCase(2400f, 0.95f)]
        public void FitTree_FitsPortraitPhonesAtTheNewDefaultScale_WithoutOverlap(float screenHeight, float minimumScale)
        {
            float zoom = 1f;
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f, TreeHeight(screenHeight), ref zoom);
            TestContext.WriteLine("1080 x " + screenHeight + ": default scale " + zoom + ", content " + layout.ContentSize + ", core " + layout.Core);
            Assert.IsTrue(layout.Fits);
            // The tall tree of rule v2.7 was drawn at 0.81 on 1080 x 1920 (0.83 on 1080 x 2400), the compact tree at 1.0;
            // rule v2.8 (41 nodes, six branches) measured 0.93 and 1.0.
            Assert.GreaterOrEqual(zoom, minimumScale);
            Assert.LessOrEqual(layout.StemCrossings, 1, "at most one root connector grazes another node");
            Assert.AreEqual(SkillTree.Nodes.Count, layout.Positions.Count);
            var ids = new List<string>(layout.Positions.Keys);
            for (int a = 0; a < ids.Count; a++)
            {
                Vector2 p = layout.Positions[ids[a]];
                Assert.GreaterOrEqual(p.x, SkillTreeLayout.EdgeMargin - 1f, ids[a]);
                Assert.LessOrEqual(p.x, layout.ContentSize.x - SkillTreeLayout.EdgeMargin + 1f, ids[a]);
                Assert.GreaterOrEqual(p.y, SkillTreeLayout.EdgeMargin - 1f, ids[a]);
                Assert.LessOrEqual(p.y, layout.ContentSize.y - SkillTreeLayout.EdgeMargin + 1f, ids[a]);
                Assert.GreaterOrEqual(Vector2.Distance(p, layout.Core), SkillTreeLayout.FirstRing - 11f, ids[a] + " off the core emblem");
                for (int b = a + 1; b < ids.Count; b++)
                {
                    float d = Vector2.Distance(p, layout.Positions[ids[b]]);
                    Assert.GreaterOrEqual(d, SkillTreeLayout.MinSpacing - 1f, ids[a] + " / " + ids[b]);
                    // The tap areas never overlap (their side is below the spacing).
                    Assert.Greater(d, SkillTreeNodeView.HitSize, ids[a] + " / " + ids[b]);
                }
            }
        }

        [Test]
        public void Layout_FollowsTheDesignerRequests()
        {
            float zoom = 1f;
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f, TreeHeight(1920f), ref zoom);
            Vector2 core = layout.Core;
            Vector2 At(string id) => layout.Positions[id] - core;

            // Coalescence: its own branch, straight to the right of the core.
            Vector2 coalescence = At("coalescence-1");
            Assert.Greater(coalescence.x, SkillTreeLayout.FirstRing - 11f);
            Assert.AreEqual(0f, coalescence.y, 1f, "level with the core");
            Assert.AreEqual(new Vector2(1f, 0f), SkillTreeLayout.Direction(SkillBranch.Consolidation));
            Assert.IsTrue(SkillTreeLayout.IsSideBranch(SkillBranch.Consolidation));

            // Tactics (rule v2.8): its own branch, to the left of the core, two lines of two nodes going left.
            Assert.AreEqual(new Vector2(-1f, 0f), SkillTreeLayout.Direction(SkillBranch.Tactics));
            Assert.IsTrue(SkillTreeLayout.IsSideBranch(SkillBranch.Tactics));
            foreach (string id in new[] { "selfcross-1", "bridge-1" })
                Assert.AreEqual(-SkillTreeLayout.FirstRing, At(id).x, 1f, id + ": a root next to the core, on its left");
            Assert.Less(At("lasso-1").x, At("selfcross-1").x - SkillTreeLayout.MinSpacing + 1f, "the lasso further left");
            Assert.Less(At("severed-1").x, At("bridge-1").x - SkillTreeLayout.MinSpacing + 1f);
            Assert.AreEqual(At("selfcross-1").y, At("lasso-1").y, 1f, "a line is level");
            Assert.AreEqual(SkillTreeLayout.MinSpacing, At("selfcross-1").y - At("bridge-1").y, 1f, "the two lines one above the other");
            Assert.Less(Mathf.Abs(At("selfcross-1").y), SkillTreeLayout.MinSpacing, "beside the core, not above or below it");

            // The new lines: the spark in green (Expansion), the away speed in blue (Mobility).
            foreach (string id in new[] { "spark-1", "spark-2", "spark-3", "spark-4" })
            {
                Assert.Greater(At(id).x, 0f, id);
                Assert.Greater(At(id).y, 0f, id);
            }
            foreach (string id in new[] { "awayspeed-1", "awayspeed-2", "awayspeed-3" })
            {
                Assert.Less(At(id).x, 0f, id);
                Assert.Greater(At(id).y, 0f, id);
            }

            // The third Boost level: to the right of the second, not a full ring above it (in the crowded blue branch of
            // rule v2.8 it is turned up toward the middle, at most BesideTurn degrees).
            Vector2 second = At("boost-duration-2"), third = At("boost-duration-3");
            Assert.Greater(third.x - second.x, SkillTreeLayout.MinSpacing * 0.5f, "to the right");
            Assert.Less(third.y - second.y, SkillTreeLayout.MinSpacing, "not a ring above it");

            // The two upper branches start close to the core; the lower ones a little further out, around the Tactics.
            foreach (SkillBranch branch in new[] { SkillBranch.Mobility, SkillBranch.Expansion, SkillBranch.Clash, SkillBranch.Protection })
            {
                float closest = float.MaxValue;
                foreach (SkillNode node in SkillTree.Nodes)
                    if (node.Branch == branch) closest = Mathf.Min(closest, At(node.Id).magnitude);
                float limit = SkillTreeLayout.FirstRing * (branch == SkillBranch.Mobility || branch == SkillBranch.Expansion ? 1.3f : 1.5f);
                Assert.LessOrEqual(closest, limit, branch + ": a short stem to its first node");
            }
            // And every node of a corner branch stays in its quadrant.
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (SkillTreeLayout.IsSideBranch(node.Branch)) continue;
                Vector2 corner = SkillTreeLayout.Direction(node.Branch), p = At(node.Id);
                Assert.Greater(p.x * corner.x, 0f, node.Id);
                Assert.Greater(p.y * corner.y, 0f, node.Id);
            }
        }

        [Test]
        public void Layout_IsDeterministicAndSurvivesOddSizes()
        {
            float z1 = 1f, z2 = 1f;
            SkillTreeLayoutResult a = SkillTreeScreen.FitTree(1080f, TreeHeight(1920f), ref z1);
            SkillTreeLayoutResult b = SkillTreeScreen.FitTree(1080f, TreeHeight(1920f), ref z2);
            Assert.AreEqual(z1, z2);
            foreach (KeyValuePair<string, Vector2> kv in a.Positions) Assert.AreEqual(kv.Value, b.Positions[kv.Key], kv.Key);
            foreach (Vector2 size in new[] { new Vector2(1920f, 840f), new Vector2(1440f, 1664f), new Vector2(300f, 300f) })
            {
                SkillTreeLayoutResult r = SkillTreeLayout.Compute(SkillTree.Nodes, size.x, size.y);
                Assert.AreEqual(SkillTree.Nodes.Count, r.Positions.Count, size.ToString());
                Assert.GreaterOrEqual(r.ContentSize.x, size.x - 0.5f);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // The per-node pictures (art of 2026-12-03).

        [Test]
        public void NodePictures_AreMappedAndShipped()
        {
            var expected = new Dictionary<string, string>
            {
                { "severed-1", "severed-capture" },
                { "bridge-1", "bridge-band" },
                { "bomb-1", "bomb" },
                { "bomb-power-2", "bomb-blast-2" },
                { "bomb-power-3", "bomb-blast-3" },
                { "bomb-rate-2", "bomb" },
                { "borderride-1", "border-speed-1" },
                { "borderride-2", "border-speed-2" },
                { "borderride-3", "border-speed-3" },
            };
            foreach (KeyValuePair<string, string> kv in expected)
            {
                SkillNode node = SkillTree.Find(kv.Key);
                Assert.IsNotNull(node, kv.Key);
                string own = SkillTreeArt.NodeIconFile(node);
                string file = own ?? SkillTreeArt.IconFile(node.Skill);
                Assert.AreEqual(kv.Value, file, kv.Key);
                Texture2D texture = SkillTreeArt.NodeIcon(node);
                Assert.IsNotNull(texture, kv.Key + ": Resources/" + SkillTreeArt.IconFolder + file + " ships (not the drawn fallback)");
                Assert.AreEqual(512, texture.width, kv.Key + ": resized like the other icons");
            }
            // One picture per level along the bomb power and the border ride; the rate node reuses the bomb, drawn twice.
            Assert.AreNotEqual(SkillTreeArt.NodeIcon(SkillTree.Find("bomb-1")), SkillTreeArt.NodeIcon(SkillTree.Find("bomb-power-2")));
            Assert.AreNotEqual(SkillTreeArt.NodeIcon(SkillTree.Find("bomb-power-2")), SkillTreeArt.NodeIcon(SkillTree.Find("bomb-power-3")));
            Assert.AreNotEqual(SkillTreeArt.NodeIcon(SkillTree.Find("borderride-1")), SkillTreeArt.NodeIcon(SkillTree.Find("borderride-2")));
            Assert.AreNotEqual(SkillTreeArt.NodeIcon(SkillTree.Find("borderride-2")), SkillTreeArt.NodeIcon(SkillTree.Find("borderride-3")));
            Assert.AreSame(SkillTreeArt.NodeIcon(SkillTree.Find("bomb-1")), SkillTreeArt.NodeIcon(SkillTree.Find("bomb-rate-2")));
            Assert.AreEqual(2, SkillTreeArt.NodeIconCopies(SkillTree.Find("bomb-rate-2")));
            Assert.AreEqual(1, SkillTreeArt.NodeIconCopies(SkillTree.Find("bomb-1")));
            Assert.AreEqual(1, SkillTreeArt.NodeIconCopies(SkillTree.Find("boost-rate-2")), "Boost and Shield rate nodes keep one copy");
            Assert.IsNotNull(SkillTreeArt.Load(SkillTreeArt.IconFolder + "bomb-blast-1"), "shipped for later (no node uses it yet)");
            // The skill icons of the two new skills (card, tooltip) are their node pictures.
            Assert.AreEqual("severed-capture", SkillTreeArt.IconFile(SkillIds.SeveredDomain));
            Assert.AreEqual("bridge-band", SkillTreeArt.IconFile(SkillIds.BridgeBand));
        }

        [Test]
        public void NewSkills_ExpectOnePicturePerLevel_AndShowAPlaceholderMeanwhile()
        {
            var expected = new Dictionary<string, string>
            {
                { "spark-1", "spark-1" }, { "spark-2", "spark-2" }, { "spark-3", "spark-3" }, { "spark-4", "spark-4" },
                { "awayspeed-1", "away-speed-1" }, { "awayspeed-2", "away-speed-2" }, { "awayspeed-3", "away-speed-3" },
            };
            foreach (KeyValuePair<string, string> kv in expected)
                Assert.AreEqual(kv.Value, SkillTreeArt.NodeIconFile(SkillTree.Find(kv.Key)), kv.Key);
            Assert.AreEqual("spark", SkillTreeArt.IconFile(SkillIds.Spark));
            Assert.AreEqual("away-speed", SkillTreeArt.IconFile(SkillIds.AwaySpeed));
            // No art yet: a drawn placeholder (never a letter, never an exception).
            Assert.IsNotNull(SkillTreeArt.DrawnIcon(SkillIds.Spark));
            Assert.IsNotNull(SkillTreeArt.DrawnIcon(SkillIds.AwaySpeed));
            Assert.AreNotSame(SkillTreeArt.DrawnIcon(SkillIds.Spark), SkillTreeArt.DrawnIcon(SkillIds.AwaySpeed));
        }

        [Test]
        public void NewSkills_HaveTheirTexts()
        {
            foreach (int language in new[] { Strings.French, Strings.English })
            {
                IReadOnlyDictionary<string, string> texts = SkillTreeTexts.Texts(language);
                foreach (string key in new[]
                {
                    "skilltree.skill.Spark.name", "skilltree.skill.Spark.desc", "skilltree.skill.AwaySpeed.name", "skilltree.skill.AwaySpeed.desc",
                    "skilltree.param.SparkSpeedFactor", "skilltree.param.AwaySpeedFactor", "skilltree.fmt.yourspeed", "skilltree.branch.Tactics",
                })
                {
                    Assert.IsTrue(texts.ContainsKey(key), key + " in language " + language);
                    Assert.IsFalse(texts[key].Contains("\u2014"), key + ": no long dash");
                }
            }
            // The spark's card says plainly that without the skill a cut trail eliminates at once.
            StringAssert.Contains("éliminé sur-le-champ", SkillTreeTexts.Texts(Strings.French)["skilltree.skill.Spark.desc"]);
            StringAssert.Contains("eliminated at once", SkillTreeTexts.Texts(Strings.English)["skilltree.skill.Spark.desc"]);
            Assert.AreEqual("Étincelle", SkillTreeTexts.Texts(Strings.French)["skilltree.skill.Spark.name"]);
            Assert.AreEqual("Tactique", SkillTreeTexts.Texts(Strings.French)["skilltree.branch.Tactics"]);
            Assert.AreEqual("Tactics", SkillTreeTexts.Texts(Strings.English)["skilltree.branch.Tactics"]);
            // The values of the cards: "× 4 ta vitesse" style for the spark, a factor for the away speed.
            var lines = new List<KeyValuePair<string, string>>();
            SkillTreeFormat.EffectLines(SkillTree.Find("spark-1"), lines);
            Assert.AreEqual(1, lines.Count);
            StringAssert.Contains("4", lines[0].Value);
            SkillTreeFormat.EffectLines(SkillTree.Find("awayspeed-1"), lines);
            Assert.AreEqual(1, lines.Count);
            StringAssert.Contains("×", lines[0].Value);
        }

        [Test]
        public void Consolidation_HasItsColourAndName()
        {
            Color red = SkillTreeArt.BranchColor(SkillBranch.Consolidation);
            Assert.Greater(red.r, 0.9f);
            Assert.Less(red.g, 0.5f);
            // Every branch has a colour of its own, clearly apart from the others (rule v2.8: Tactics orchid #E879F9).
            for (int a = 0; a < SkillTree.BranchCount; a++)
            {
                Color ca = SkillTreeArt.BranchColor((SkillBranch)a);
                Assert.AreNotEqual(UiKit.Light, ca, ((SkillBranch)a) + " has its colour");
                for (int b = a + 1; b < SkillTree.BranchCount; b++)
                {
                    Color cb = SkillTreeArt.BranchColor((SkillBranch)b);
                    float distance = Mathf.Abs(ca.r - cb.r) + Mathf.Abs(ca.g - cb.g) + Mathf.Abs(ca.b - cb.b);
                    Assert.Greater(distance, 0.35f, (SkillBranch)a + " / " + (SkillBranch)b);
                }
            }
            const string key = "skilltree.branch.Consolidation";
            Assert.IsTrue(Strings.Has(key, Strings.French));
            Assert.IsTrue(Strings.Has(key, Strings.English));
            Assert.AreEqual("Consolidation", SkillTreeTexts.Texts(Strings.French)[key]);
            Assert.AreEqual("Consolidation", SkillTreeTexts.Texts(Strings.English)[key]);
            Assert.AreEqual("Consolidation", SkillTreeFormat.BranchName(SkillBranch.Consolidation));
        }
    }
}
