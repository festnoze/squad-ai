// The skill tree screen (designer requests of 2026-12-03): the pan and zoom math (SkillTreeView, pure functions), the
// tree (SkillTreeLayout, SkillTreeLimbs, SkillTreeScreen.FitTree) and the per-node pictures (SkillTreeArt). Rule v2.13
// (evolving skills, 19 nodes, EVOLVING_SKILLS section 7): the portrait tree of 1264 x 1992 units opens on all of it on a
// portrait phone, each node shows the picture of its level and a level badge, the card and the tooltip show the line
// "current › next" by the kind of value (SkillTreeFormat). The numbers quoted below were measured outside Unity with the
// real SkillTreeLayout and SkillTreeLiquid (harness of the presentation agent).
using System;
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

            // A content larger than the view (the tree of 2026-12-03 always is): the minimum shows all of it.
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
        public void ClampPan_IsASoftLimit_TheTreeMovesAtEveryZoom()
        {
            // The default zoom (the tree about as large as the view): a drag moves it (the designer saw nothing move when
            // the pan was centred along an axis where the tree did not exceed the view).
            Assert.AreEqual(new Vector2(300f, -500f), SkillTreeView.ClampPan(new Vector2(300f, -500f), Content, 1f, View));
            Assert.AreEqual(new Vector2(300f, -500f), SkillTreeView.ClampPan(new Vector2(300f, -500f), View, 1f, View), "a tree exactly as large as the view");
            foreach (float scale in new[] { 0.6f, 1f, 2f })
            {
                Vector2 far = SkillTreeView.ClampPan(new Vector2(5000f, -5000f), Content, scale, View);
                Vector2 extent = Content * scale;
                // The tree's bounds still cover KeepShare of the view on each axis (all of the tree when it is smaller).
                float overlapX = Mathf.Min(far.x + extent.x * 0.5f, View.x * 0.5f) - Mathf.Max(far.x - extent.x * 0.5f, -View.x * 0.5f);
                float overlapY = Mathf.Min(far.y + extent.y * 0.5f, View.y * 0.5f) - Mathf.Max(far.y - extent.y * 0.5f, -View.y * 0.5f);
                Assert.AreEqual(Mathf.Min(SkillTreeView.KeepShare * View.x, extent.x), overlapX, 0.01f, "x at scale " + scale);
                Assert.AreEqual(Mathf.Min(SkillTreeView.KeepShare * View.y, extent.y), overlapY, 0.01f, "y at scale " + scale);
                Assert.AreEqual(far, SkillTreeView.ClampPan(far, Content, scale, View), "no snap back: a pan at the limit stays");
            }
            Assert.AreEqual(Vector2.zero, SkillTreeView.ClampPan(new Vector2(float.NaN, float.NaN), Content, 1f, View));

            // The default view (CoverPan): a tree smaller than the view is centred, a larger one keeps the view covered.
            Assert.AreEqual(Vector2.zero, SkillTreeView.CoverPan(new Vector2(300f, -500f), Content, 1f, View));
            Vector2 covered = SkillTreeView.CoverPan(new Vector2(5000f, -5000f), Content, 2f, View);
            Assert.AreEqual((Content.x * 2f - View.x) * 0.5f, covered.x, 1e-3f);
            Assert.AreEqual(-(Content.y * 2f - View.y) * 0.5f, covered.y, 1e-3f);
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
            // The wheel event of the UI (notches): one notch up zooms in as much as one raw notch of the mouse.
            Assert.AreEqual(notchIn, SkillTreeView.WheelTicksFactor(1f), 1e-5f);
            Assert.AreEqual(1f, SkillTreeView.WheelTicksFactor(1f) * SkillTreeView.WheelTicksFactor(-1f), 1e-5f);
            Assert.AreEqual(1f, SkillTreeView.WheelTicksFactor(0f));
            Assert.AreEqual(SkillTreeView.WheelTicksFactor(3f), SkillTreeView.WheelTicksFactor(40f), 1e-5f);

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
        // The tree of 2026-12-03 (spread out, round, a portrait rectangle since 2026-12-04); rule v2.13: 19 nodes, all of
        // them in view when the screen opens on a portrait phone.

        private static float TreeHeight(float screenHeight) => screenHeight - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin;

        /// <summary>
        /// Rule v2.13 (it replaces FitTree_OpensOnTheCore_AndTheTreeIsSpreadOut, whose rule changed): the 38 node tree
        /// could not fit a phone, so the screen opened on the core and the test asked for room to drag (content x zoom
        /// above 1404 and 1830). The 19 node tree fits: the screen opens on ALL of it, at OpeningMin or more.
        /// </summary>
        [TestCase(1920f)]
        [TestCase(2400f)]
        public void FitTree_OpensOnTheWholeTree_AndTheNodesStayApart(float screenHeight)
        {
            float zoom = 1f;
            Vector2 area = new Vector2(1080f, TreeHeight(screenHeight));
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(area.x, area.y, ref zoom);
            TestContext.WriteLine("1080 x " + screenHeight + ": opening scale " + zoom + ", content " + layout.ContentSize + ", core " + layout.Core
                                  + ", growth " + layout.Growth + ", crown " + layout.CrownRadius);
            // Measured outside Unity: content 1264 x 1992, growth 1.094, first crown 553, opening scale 0.835 on a
            // 1080 x 1920 screen (0.854 on 1080 x 2400), closest pair 231, nearest node 371 from the core.
            Assert.IsFalse(layout.Fits, "at full size the tree is larger than the screen: the screen opens zoomed out");
            Assert.GreaterOrEqual(zoom, SkillTreeScreen.OpeningMin - 1e-4f, "never smaller than OpeningMin: the nodes stay readable and tappable");
            Assert.LessOrEqual(zoom, 1f);
            Assert.AreEqual(Mathf.Clamp(SkillTreeView.FitScale(layout.ContentSize, area), SkillTreeScreen.OpeningMin, 1f), zoom, 1e-4f,
                            "the screen opens at the scale where the whole tree fits");
            Assert.LessOrEqual(layout.ContentSize.x * zoom, area.x + 0.5f, "the whole width of the tree is in view at the opening");
            Assert.LessOrEqual(layout.ContentSize.y * zoom, area.y + 0.5f, "the whole height of the tree is in view at the opening");
            Assert.AreEqual(0, layout.StemCrossings, "no limb of the first crown runs through another node");
            Assert.AreEqual(SkillTree.Nodes.Count, layout.Positions.Count);
            float closest = float.MaxValue, smallestGlowGap = float.MaxValue;
            var ids = new List<string>(layout.Positions.Keys);
            for (int a = 0; a < ids.Count; a++)
            {
                Vector2 p = layout.Positions[ids[a]];
                SkillNode na = SkillTree.Find(ids[a]);
                Assert.GreaterOrEqual(p.x, SkillTreeLayout.EdgeMargin - 1f, ids[a]);
                Assert.LessOrEqual(p.x, layout.ContentSize.x - SkillTreeLayout.EdgeMargin + 1f, ids[a]);
                Assert.GreaterOrEqual(p.y, SkillTreeLayout.EdgeMargin - 1f, ids[a]);
                Assert.LessOrEqual(p.y, layout.ContentSize.y - SkillTreeLayout.EdgeMargin + 1f, ids[a]);
                Assert.GreaterOrEqual(Vector2.Distance(p, layout.Core), SkillTreeLayout.FirstRing - SkillTreeLayout.Wobble - 1f, ids[a] + " off the core emblem");
                for (int b = a + 1; b < ids.Count; b++)
                {
                    float d = Vector2.Distance(p, layout.Positions[ids[b]]);
                    closest = Mathf.Min(closest, d);
                    Assert.GreaterOrEqual(d, SkillTreeLayout.MinSpacing - 1f, ids[a] + " / " + ids[b]);
                    // The tap areas never overlap (their side is below the spacing).
                    Assert.Greater(d, SkillTreeNodeView.HitSize, ids[a] + " / " + ids[b]);
                    // Design B5: what a node takes on screen (its ring, the crown's line of an evolving node) never touches
                    // a neighbour's, nor when it is hovered (30 % larger); the glows of two lit crowns do not meet either.
                    SkillNode nb = SkillTree.Find(ids[b]);
                    float fa = SkillTreeNodeView.FootprintOf(na), fb = SkillTreeNodeView.FootprintOf(nb);
                    Assert.Greater(d, fa + fb, ids[a] + " / " + ids[b] + ": the footprints overlap");
                    Assert.Greater(d, Mathf.Max(fa, fb) * (1f + SkillTreeNodeView.HoverZoom) + Mathf.Min(fa, fb), ids[a] + " / " + ids[b] + ": a hovered node covers its neighbour");
                    smallestGlowGap = Mathf.Min(smallestGlowGap, d - Glow(na) - Glow(nb));
                }
            }
            // On 19 nodes the packing keeps the full Spacing nearly everywhere (231 measured): well above the guaranteed
            // MinSpacing. Measured: 37.6 between the crown lines of propagation and spark, 15.4 between two glows.
            Assert.GreaterOrEqual(closest, 220f, "closest pair of nodes");
            Assert.Greater(smallestGlowGap, 0f, "the glows of two crowns never meet");
        }

        /// <summary>How far a node's light reaches: the glow of its crown (evolving), else its ring.</summary>
        private static float Glow(SkillNode node)
        {
            float radius = SkillTreeNodeView.SizeOf(node) * 0.5f;
            return node.IsEvolving ? SkillTreeCrown.GlowOuterRadius(radius) : radius;
        }

        [Test]
        public void Crown_IsALevelGauge_InFifths_FullAtTheStop()
        {
            // Design B5 with the designer's correction (2026-12-04): five equal parts, three scallops each.
            Assert.AreEqual(5, SkillTreeCrown.Parts);
            Assert.AreEqual(0, SkillTreeCrown.Scallops % SkillTreeCrown.Parts, "a part ends between two scallops");
            SkillNode conduction = SkillTree.Find("conduction");
            Assert.AreEqual(0, SkillTreeCrown.LitFor(conduction, 0), "level 0: the whole crown empty");
            Assert.AreEqual(1, SkillTreeCrown.LitFor(conduction, 1), "level 1: a fifth");
            Assert.AreEqual(3, SkillTreeCrown.LitFor(conduction, 3), "level 3: three fifths");
            Assert.AreEqual(5, SkillTreeCrown.LitFor(conduction, 5), "level 5: the whole crown");
            Assert.AreEqual(5, SkillTreeCrown.LitFor(conduction, 7), "beyond level 5: stays full (the badge carries the number)");
            Assert.AreEqual(5, SkillTreeCrown.LitFor(conduction, conduction.MaxLevel), "full at the safety stop");
            // The lowest stop is killspeed's (5): full at its stop as at level 5. Since 2026-12-04 no node stops under level 5
            // (the propagation rings stopped at 4 before); a node without a stop stays full at every high level.
            SkillNode killspeed = SkillTree.Find("killspeed"), rings = SkillTree.Find("propagation-rings"), bridge = SkillTree.Find("bridge");
            Assert.AreEqual(5, killspeed.MaxLevel);
            Assert.AreEqual(4, SkillTreeCrown.LitFor(killspeed, 4));
            Assert.AreEqual(5, SkillTreeCrown.LitFor(killspeed, 5), "full gold crown at its stop");
            foreach (SkillNode node in SkillTree.Nodes)
                if (node.IsEvolving) Assert.GreaterOrEqual(node.MaxLevel, SkillTreeCrown.Parts, node.Id + ": no stop under level 5");
            Assert.AreEqual(3, SkillTreeCrown.LitFor(rings, 3));
            Assert.AreEqual(4, SkillTreeCrown.LitFor(rings, 4), "the rings' old stop is an ordinary level now: four fifths");
            Assert.AreEqual(5, SkillTreeCrown.LitFor(rings, rings.MaxLevel));
            Assert.AreEqual(5, SkillTreeCrown.LitFor(bridge, 92), "no stop: full at a high level");
            Assert.AreEqual(5, SkillTreeCrown.LitFor(SkillTree.Find("spark"), SkillTree.NoStop));
            Assert.AreEqual(0, SkillTreeCrown.LitFor(SkillTree.Find("selfcross-1"), 1), "a unique node has no gauge");
            // The crown starts at the top: the first scallop begins in a valley straight above the centre, then clockwise.
            Vector2 top = SkillTreeCrown.Point(100f, 0f);
            Assert.AreEqual(0f, top.x, 1e-3f);
            Assert.AreEqual(100f * (SkillTreeCrown.RadiusShare - SkillTreeCrown.Wave), top.y, 1e-3f);
            Assert.Greater(SkillTreeCrown.Point(100f, 1f).x, 0f, "clockwise: the next scallop is to the right of the top");
            Assert.AreEqual(100f * (SkillTreeCrown.RadiusShare + SkillTreeCrown.Wave), SkillTreeCrown.Point(100f, 0.5f).magnitude, 1e-3f, "a scallop bulges in its middle");
            // The same colours on every branch. Designer request 2026-12-04: the EMPTY part clearly visible on the dark tree
            // (a pale champagne metal over a thin dark under-stroke, no glow; it was a dim bronze, 126 98 52), the FILLED part
            // unmistakable (saturated gold, wider, with its glow and highlight): hue, width and glow all differ.
            Assert.AreEqual((Color)new Color32(255, 200, 70, 255), SkillTreeCrown.Gold);
            Assert.AreEqual((Color)new Color32(205, 198, 180, 255), SkillTreeCrown.UnlitColor);
            Color.RGBToHSV(SkillTreeCrown.UnlitColor, out float hEmpty, out float sEmpty, out float vEmpty);
            Color.RGBToHSV(SkillTreeCrown.Gold, out float hGold, out float sGold, out float vGold);
            Assert.Greater(vEmpty, 0.75f, "the empty line is light: readable on the dark tree");
            Assert.Less(sEmpty, 0.2f, "and barely saturated (metal, not gold)");
            Assert.Greater(sGold, 2.5f * sEmpty, "the gold is far more saturated than the empty line");
            Color.RGBToHSV(SkillTreeCrown.UnlitStroke, out _, out _, out float vStroke);
            Assert.Less(vStroke, 0.15f, "a dark under-stroke, so the empty line also reads over a bright limb");
            Assert.Greater(SkillTreeCrown.UnlitWidth, 0.05f, "wider than the bronze line of before");
            Assert.Greater(SkillTreeCrown.UnlitStrokeWidth, SkillTreeCrown.UnlitWidth, "the under-stroke shows on both sides");
            Assert.Greater(SkillTreeCrown.GoldWidth, SkillTreeCrown.UnlitStrokeWidth, "the gold line is wider than the empty line, under-stroke included");
            Assert.Greater(SkillTreeCrown.GoldWidth, 1.5f * SkillTreeCrown.UnlitWidth);
            Assert.Less(SkillTreeCrown.HighlightWidth, SkillTreeCrown.GoldWidth);
            // At the opening scale of a phone (0.835) the empty line of an evolving node is at least 3.5 px wide.
            float evolvingRadius = SkillTreeNodeView.SizeOf(conduction) * 0.5f;
            Assert.GreaterOrEqual(evolvingRadius * SkillTreeCrown.UnlitWidth * 0.835f, 3.5f);
            // The node of an evolving skill is 12 % larger than a unique one; the crown's line of two evolving nodes at
            // the guaranteed spacing never touch.
            Assert.AreEqual(1.12f, SkillTreeNodeView.SizeOf(conduction) / SkillTreeNodeView.SizeOf(SkillTree.Find("selfcross-1")), 1e-4f);
            Assert.AreEqual(SkillTreeNodeView.BigSize, SkillTreeNodeView.SizeOf(SkillTree.Find("lasso-1")), 1e-4f);
            Assert.Greater(SkillTreeLayout.MinSpacing, 2f * SkillTreeNodeView.FootprintOf(conduction));
            Assert.AreEqual(SkillTreeNodeView.SizeOf(SkillTree.Find("selfcross-1")) * 0.5f, SkillTreeNodeView.FootprintOf(SkillTree.Find("selfcross-1")), 1e-4f);
        }

        [Test]
        public void Layout_IsATree()
        {
            float zoom = 1f;
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f, TreeHeight(1920f), ref zoom);
            Vector2 core = layout.Core;
            Vector2 At(string id) => layout.Positions[id] - core;

            // The branches follow each other around the core, counter-clockwise from the foot of the tree.
            float previous = -1f;
            foreach (SkillBranch branch in SkillTreeLayout.Around)
            {
                Vector2 mean = Vector2.zero;
                foreach (SkillNode node in SkillTree.Nodes)
                    if (node.Branch == branch) mean += At(node.Id).normalized;
                float fromFoot = Mathf.Repeat(Mathf.Atan2(mean.y, mean.x) * Mathf.Rad2Deg + 90f, 360f);
                Assert.Greater(fromFoot, previous, branch + " comes after the previous branch around the core");
                previous = fromFoot;
            }
            // Where the branches sit (designer request of 2026-12-04, a portrait tree, kept on the 19 nodes of rule v2.13):
            // the small branches beside the core (violet and red on the right, blue on the left), the large ones up
            // (green up right, orchid up left) or down (lime, the bonuses, down right; yellow down left).
            foreach (SkillNode node in SkillTree.Nodes)
            {
                Vector2 p = At(node.Id);
                switch (node.Branch)
                {
                    case SkillBranch.Bonus: Assert.Less(p.y, 0f, node.Id); Assert.Greater(p.x, 0f, node.Id + " toward the bottom right"); break;
                    case SkillBranch.Protection:
                    case SkillBranch.Consolidation: Assert.Greater(p.x, 0f, node.Id); Assert.Less(Mathf.Abs(p.y), p.x, node.Id + " on the right side"); break;
                    case SkillBranch.Mobility: Assert.Less(p.x, 0f, node.Id); Assert.Less(Mathf.Abs(p.y), -p.x, node.Id + " on the left side"); break;
                    case SkillBranch.Clash: Assert.Less(p.x, 0f, node.Id); Assert.Less(p.y, 0f, node.Id); break;
                    case SkillBranch.Tactics: Assert.Less(p.x, 0f, node.Id); Assert.Greater(p.y, -p.x, node.Id + " grows up, left of the vertical"); break;
                    case SkillBranch.Expansion: Assert.Greater(p.x, 0f, node.Id); Assert.Greater(p.y, p.x, node.Id + " grows up, right of the vertical"); break;
                }
                Assert.Greater(p.magnitude, 280f, node.Id + " clear of the medallion");
            }
            // Only the three small branches sit beside the core; every node of the four large ones is above or under it,
            // more than 33 degrees off the horizontal (the lowest measured: bomb-power, 35 degrees).
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (SkillTreeLayout.IsSideBranch(node.Branch)) continue;
                Vector2 p = At(node.Id);
                Assert.Greater(Mathf.Abs(p.y), Mathf.Abs(p.x) * 0.65f, node.Id + " grows up or down, not sideways");
            }
            Assert.AreEqual(new Vector2(1f, 0f), SkillTreeLayout.Direction(SkillBranch.Protection));
            Assert.IsTrue(SkillTreeLayout.IsSideBranch(SkillBranch.Protection));
            Assert.AreEqual(new Vector2(1f, 0f), SkillTreeLayout.Direction(SkillBranch.Consolidation));
            Assert.IsTrue(SkillTreeLayout.IsSideBranch(SkillBranch.Consolidation));
            Assert.AreEqual(new Vector2(1f, -1f), SkillTreeLayout.Direction(SkillBranch.Bonus));
            // Rule v2.13: Mobility (2 nodes) is the small branch of the left side, Tactics (4 nodes) grows up left.
            Assert.AreEqual(new Vector2(-1f, 0f), SkillTreeLayout.Direction(SkillBranch.Mobility));
            Assert.IsTrue(SkillTreeLayout.IsSideBranch(SkillBranch.Mobility));
            Assert.AreEqual(new Vector2(-1f, 1f), SkillTreeLayout.Direction(SkillBranch.Tactics));
            Assert.IsFalse(SkillTreeLayout.IsSideBranch(SkillBranch.Tactics));
            // A portrait rectangle: clearly taller than wide (1264 x 1992 measured outside Unity, 0.63; the 38 node tree was
            // 1847 x 2891), and small enough to be seen whole on a 1080 x 1920 phone at the smallest opening scale (its
            // tree area is 1080 x 1664: 1350 x 2080 units at OpeningMin).
            Assert.Less(layout.ContentSize.x, 0.7f * layout.ContentSize.y, "the tree is taller than wide");
            Assert.LessOrEqual(layout.ContentSize.x, 1080f / SkillTreeScreen.OpeningMin, "the width fits a portrait phone at OpeningMin");
            Assert.LessOrEqual(layout.ContentSize.y, TreeHeight(1920f) / SkillTreeScreen.OpeningMin, "the height fits a 1080 x 1920 phone at OpeningMin");
            // Within a branch above or under the core, the larger tree sits nearer the vertical (Toward): the arc line
            // (3 nodes) nearer than the border ride, the Propagation line (2) nearer than the spark.
            Assert.AreEqual(-1, SkillTreeLayout.Toward(SkillBranch.Bonus));
            Assert.AreEqual(1, SkillTreeLayout.Toward(SkillBranch.Clash));
            Assert.AreEqual(1, SkillTreeLayout.Toward(SkillBranch.Expansion));
            Assert.AreEqual(-1, SkillTreeLayout.Toward(SkillBranch.Tactics));
            Assert.AreEqual(0, SkillTreeLayout.Toward(SkillBranch.Mobility));
            Assert.AreEqual(0, SkillTreeLayout.Toward(SkillBranch.Protection));
            float OffVertical(string id) => Mathf.Abs(At(id).x) / At(id).magnitude;
            Assert.Less(OffVertical("arc"), OffVertical("borderride"), "the arc line grows nearer the vertical");
            Assert.Less(OffVertical("propagation"), OffVertical("spark"), "the Propagation line grows nearer the vertical");

            // A limb grows outward: a node is further from the core than the prerequisite of its branch, one ring further.
            foreach (SkillNode node in SkillTree.Nodes)
            {
                foreach (string required in node.Requires)
                {
                    SkillNode parent = SkillTree.Find(required);
                    if (parent == null || parent.Branch != node.Branch) continue;
                    Assert.Greater(At(node.Id).magnitude, At(required).magnitude + SkillTreeLayout.RingStep * 0.7f, node.Id + " beyond " + required);
                    Assert.AreEqual(layout.Rings[required] + 1, layout.Rings[node.Id], node.Id);
                    break;
                }
            }
            // The first crown is two interleaved circles (Stagger), not one.
            float nearest = float.MaxValue, furthest = 0f;
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (layout.Rings[node.Id] != 1) continue;
                nearest = Mathf.Min(nearest, At(node.Id).magnitude);
                furthest = Mathf.Max(furthest, At(node.Id).magnitude);
            }
            Assert.Greater(furthest - nearest, SkillTreeLayout.RingStep * SkillTreeLayout.Stagger * 0.7f);
            Assert.AreEqual(furthest, layout.CrownRadius, 0.5f);

            // The Bonus branch (rule v2.10; rule v2.13: one node per line): the "bonus" node on the first crown, its three
            // lines fork from it, one node each. No node sits beside its parent any more.
            Assert.AreEqual(0, SkillTreeLayout.Beside.Count);
            Assert.AreEqual(1, layout.Rings["bonus"]);
            foreach (string head in new[] { "boost-duration", "shield-duration", "bomb-power" })
                Assert.AreEqual(2, layout.Rings[head], head);
            Assert.AreEqual(2, layout.Rings["propagation-rings"], "behind Propagation");
            Assert.AreEqual(SkillTree.BranchCount, SkillTreeLayout.Around.Count, "every branch has its place around the core");

            // No link joins two branches any more (2026-12-04: the kill shield no longer asks for the inheritance).
            foreach (SkillNode node in SkillTree.Nodes)
                foreach (string required in node.Requires)
                    Assert.AreEqual(node.Branch, SkillTree.Find(required).Branch, node.Id + " only needs nodes of its own branch");
            // An ordinary limb is not a vine; a limb leaves its node outward.
            // (Rule v2.13: the spark is one node now; the limb from Propagation to its rings is checked instead.)
            Assert.IsFalse(SkillTreeLimbs.Vine(core, layout.Positions["propagation"], layout.Positions["propagation-rings"], out _, out _));
            Assert.IsTrue(SkillTreeLimbs.Between(core, layout.Positions["propagation"], layout.Positions["propagation-rings"], out Vector2 leave, out _));
            Assert.Greater(Vector2.Dot(leave - layout.Positions["propagation"], At("propagation")), 0f);
            Assert.Greater(SkillTreeLimbs.Width(1), SkillTreeLimbs.Width(2));
            Assert.Greater(SkillTreeLimbs.Width(2), SkillTreeLimbs.Width(4), "a limb gets thinner at each ring");
        }

        private sealed class Limb
        {
            public string From, To;   // From null: the limb leaves the ring of the core emblem
            public readonly List<Vector2> Points = new List<Vector2>();
        }

        /// <summary>
        /// The limbs as SkillTreeScreen.PaintLinks shapes them (SkillTreeLimbs), each sampled along its Bezier curve with
        /// the part hidden under its ends left out: under the medallion for a limb from the core (1.5 x the ring), under
        /// the node's disc and a margin at a node.
        /// </summary>
        private static List<Limb> Limbs(SkillTreeLayoutResult layout)
        {
            Vector2 core = layout.Core;
            bool HasParentInBranch(SkillNode node)
            {
                foreach (string id in node.Requires)
                {
                    SkillNode parent = SkillTree.Find(id);
                    if (parent != null && parent.Branch == node.Branch) return true;
                }
                return false;
            }
            var boughs = new Dictionary<SkillBranch, Vector2>();
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (HasParentInBranch(node)) continue;
                boughs.TryGetValue(node.Branch, out Vector2 sum);
                boughs[node.Branch] = sum + (layout.Positions[node.Id] - core).normalized;
            }
            var limbs = new List<Limb>();
            float coreEnd = SkillTreeScreen.RingRadius * 1.5f;
            float NodeEnd(string id) => SkillTreeNodeView.SizeOf(SkillTree.Find(id)) * 0.5f + 10f;
            foreach (SkillNode node in SkillTree.Nodes)
            {
                Vector2 end = layout.Positions[node.Id];
                var starts = new List<string>();
                foreach (string id in node.Requires)
                    if (SkillTree.Find(id) != null) starts.Add(id);
                if (!HasParentInBranch(node)) starts.Add(null);
                foreach (string from in starts)
                {
                    Vector2 start, p1, p2;
                    if (from == null)
                    {
                        Vector2 bough = boughs[node.Branch].normalized;
                        start = core + bough * SkillTreeScreen.RingRadius;
                        Assert.IsTrue(SkillTreeLimbs.FromCore(core, start, bough, end, out p1, out p2), node.Id);
                    }
                    else
                    {
                        start = layout.Positions[from];
                        Assert.IsTrue(SkillTreeLimbs.Between(core, start, end, out p1, out p2), node.Id);
                    }
                    var limb = new Limb { From = from, To = node.Id };
                    for (int k = 0; k <= 64; k++)
                    {
                        float t = k / 64f, u = 1f - t;
                        Vector2 p = u * u * u * start + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * end;
                        bool hidden = (p - end).magnitude < NodeEnd(node.Id) || (from == null ? (p - core).magnitude < coreEnd : (p - start).magnitude < NodeEnd(from));
                        if (!hidden) limb.Points.Add(p);
                    }
                    limbs.Add(limb);
                }
            }
            return limbs;
        }

        private static bool Crosses(Vector2 p, Vector2 p2, Vector2 q, Vector2 q2)
        {
            float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
            Vector2 r = p2 - p, s = q2 - q;
            float den = Cross(r, s);
            if (Mathf.Abs(den) < 1e-6f) return false;
            float t = Cross(q - p, s) / den, u = Cross(q - p, r) / den;
            return t > 0f && t < 1f && u > 0f && u < 1f;
        }

        [Test]
        public void Layout_NoLimbCrossesAnother_NorRunsOverANode()
        {
            float zoom = 1f;
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f, TreeHeight(1920f), ref zoom);
            List<Limb> limbs = Limbs(layout);
            Assert.AreEqual(SkillTree.Nodes.Count, limbs.Count, "one limb per node (no link joins two branches)");
            float closest = float.MaxValue;
            for (int a = 0; a < limbs.Count; a++)
            {
                for (int b = a + 1; b < limbs.Count; b++)
                {
                    List<Vector2> pa = limbs[a].Points, pb = limbs[b].Points;
                    for (int i = 0; i + 1 < pa.Count; i++)
                        for (int j = 0; j + 1 < pb.Count; j++)
                            Assert.IsFalse(Crosses(pa[i], pa[i + 1], pb[j], pb[j + 1]),
                                           (limbs[a].From ?? "core") + ">" + limbs[a].To + " crosses " + (limbs[b].From ?? "core") + ">" + limbs[b].To);
                }
                // A limb never runs over a node that is not one of its ends, crown included (measured: 118 units from
                // the centre of propagation, whose crown line reaches 97).
                foreach (SkillNode node in SkillTree.Nodes)
                {
                    if (node.Id == limbs[a].To || node.Id == limbs[a].From) continue;
                    foreach (Vector2 p in limbs[a].Points)
                        closest = Mathf.Min(closest, Vector2.Distance(p, layout.Positions[node.Id]) - SkillTreeNodeView.FootprintOf(node));
                }
            }
            Assert.Greater(closest, 8f, "a limb runs over a node (or its crown) that is not one of its ends");
        }

        [Test]
        public void Layout_IsDeterministicAndDoesNotDependOnTheScreen()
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
                Assert.AreEqual(a.ContentSize, r.ContentSize, size.ToString());
                foreach (KeyValuePair<string, Vector2> kv in a.Positions) Assert.AreEqual(kv.Value, r.Positions[kv.Key], kv.Key);
            }
            Assert.IsTrue(SkillTreeLayout.Compute(SkillTree.Nodes, 4000f, 4000f).Fits, "a rectangle larger than the tree holds it");
            // The opening scale (rule v2.13: the whole tree, it was the first crown): full size when the tree fits the
            // area, else the scale where it fits, never below OpeningMin, never shrunk when the tree was enlarged for a
            // small screen.
            Vector2 content = a.ContentSize;
            Assert.AreEqual(1f, SkillTreeScreen.OpeningScale(4000f, 4000f, content, 1f), 1e-5f);
            Assert.AreEqual(SkillTreeScreen.OpeningMin, SkillTreeScreen.OpeningScale(400f, 400f, content, 1f), 1e-5f);
            Assert.AreEqual(1f, SkillTreeScreen.OpeningScale(400f, 400f, content, 2f), 1e-5f);
            Assert.AreEqual(Mathf.Min(1080f / content.x, TreeHeight(1920f) / content.y), SkillTreeScreen.OpeningScale(1080f, TreeHeight(1920f), content, 1f), 1e-5f);
            Assert.GreaterOrEqual(SkillTreeScreen.OpeningScale(1080f, TreeHeight(2400f), content, 1f), SkillTreeScreen.OpeningScale(1080f, TreeHeight(1920f), content, 1f),
                                  "a taller phone never opens smaller");
            // No node: an empty tree, no exception.
            SkillTreeLayoutResult empty = SkillTreeLayout.Compute(new List<SkillNode>(), 1080f, 1664f);
            Assert.AreEqual(0, empty.Positions.Count);
        }

        // ------------------------------------------------------------------------------------------------------------
        // The per-node pictures (art of 2026-12-03).

        [Test]
        public void NodePictures_AreMappedAndShipped()
        {
            // Rule v2.13 (evolving skills): one node per line; at level 0 and 1 it shows the FIRST picture of its line (the
            // picture by level is NodePictures_FollowTheLevel).
            var expected = new Dictionary<string, string>
            {
                { "severed-1", "severed-capture" },
                { "bridge", "bridge-band" },
                { "bomb-power", "bomb-blast-1" },
                { "borderride", "border-speed-1" },
                { "conduction", "inner-speed-1" },
                { "awayspeed", "away-speed-1" },
                { "spark", "spark-1" },
                { "bonus", "bonus-1" },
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
                Assert.AreEqual(1, SkillTreeArt.NodeIconCopies(node), kv.Key);
            }
            Assert.AreNotEqual(SkillTreeArt.SkillIcon(SkillIds.BombBonus), SkillTreeArt.NodeIcon(SkillTree.Find("bomb-power")));
            // The pictures of the higher levels ship for the picture by level (section 7), each different from the one before.
            foreach (string[] line in new[]
            {
                new[] { "border-speed-1", "border-speed-2", "border-speed-3" }, new[] { "bomb-blast-1", "bomb-blast-2", "bomb-blast-3" },
                new[] { "inner-speed-1", "inner-speed-2", "inner-speed-3" }, new[] { "away-speed-1", "away-speed-2", "away-speed-3" },
                new[] { "spark-1", "spark-2", "spark-3", "spark-4" }, new[] { "bonus-1", "bonus-rate-2", "bonus-rate-3" },
            })
            {
                Texture2D before = null;
                foreach (string file in line)
                {
                    Texture2D picture = SkillTreeArt.Load(SkillTreeArt.IconFolder + file);
                    Assert.IsNotNull(picture, file + ".png ships");
                    Assert.AreEqual(512, picture.width, file);
                    if (before != null) Assert.AreNotEqual(before, picture, file);
                    before = picture;
                }
            }
            // The skill icons of the two new skills (card, tooltip) are their node pictures.
            Assert.AreEqual("severed-capture", SkillTreeArt.IconFile(SkillIds.SeveredDomain));
            Assert.AreEqual("bridge-band", SkillTreeArt.IconFile(SkillIds.BridgeBand));
        }

        [Test]
        public void NodePictures_FollowTheLevel()
        {
            // EVOLVING_SKILLS section 7: level 0 and 1 the first picture, level 2 the second, the last one from its level on.
            var lines = new Dictionary<string, string[]>
            {
                { "conduction", new[] { "inner-speed-1", "inner-speed-2", "inner-speed-3" } },
                { "awayspeed", new[] { "away-speed-1", "away-speed-2", "away-speed-3" } },
                { "borderride", new[] { "border-speed-1", "border-speed-2", "border-speed-3" } },
                { "spark", new[] { "spark-1", "spark-2", "spark-3", "spark-4" } },
                { "bomb-power", new[] { "bomb-blast-1", "bomb-blast-2", "bomb-blast-3" } },
                { "bonus", new[] { "bonus-1", "bonus-rate-2", "bonus-rate-3" } },
            };
            foreach (KeyValuePair<string, string[]> kv in lines)
            {
                SkillNode node = SkillTree.Find(kv.Key);
                string[] files = kv.Value;
                CollectionAssert.AreEqual(files, SkillTreeArt.LevelPictures(node), kv.Key);
                Assert.AreEqual(files[0], SkillTreeArt.NodeIconFile(node, 0), kv.Key + " level 0");
                Assert.AreEqual(files[0], SkillTreeArt.NodeIconFile(node, 1), kv.Key + " level 1");
                for (int level = 2; level <= files.Length; level++)
                    Assert.AreEqual(files[level - 1], SkillTreeArt.NodeIconFile(node, level), kv.Key + " level " + level);
                Assert.AreEqual(files[files.Length - 1], SkillTreeArt.NodeIconFile(node, files.Length + 1), kv.Key + ": the last picture from its level on");
                Assert.AreEqual(files[files.Length - 1], SkillTreeArt.NodeIconFile(node, node.MaxLevel), kv.Key + " at its safety stop");
                for (int level = 0; level <= files.Length; level++)
                {
                    Texture2D texture = SkillTreeArt.NodeIcon(node, level);
                    Assert.IsNotNull(texture, kv.Key + " level " + level);
                    Assert.AreEqual(SkillTreeArt.NodeIconFile(node, level), texture.name, kv.Key + " level " + level + " shows its own picture");
                }
            }
            // Every other node shows the single picture of its skill at every level.
            foreach (SkillNode node in SkillTree.Nodes)
            {
                if (lines.ContainsKey(node.Id)) continue;
                Assert.IsNull(SkillTreeArt.LevelPictures(node), node.Id);
                Assert.IsNull(SkillTreeArt.NodeIconFile(node, 3), node.Id);
                Assert.AreEqual(SkillTreeArt.SkillIcon(node.Skill), SkillTreeArt.NodeIcon(node, 3), node.Id);
            }
        }

        [Test]
        public void Badge_ShowsTheLevel_AndMaxAtTheSafetyStop()
        {
            InFrench(() =>
            {
                foreach (SkillNode node in SkillTree.Nodes)
                {
                    if (!node.IsEvolving)
                    {
                        Assert.IsNull(SkillTreeFormat.Badge(node, 1), node.Id + ": a unique node has no badge");
                        continue;
                    }
                    Assert.IsNull(SkillTreeFormat.Badge(node, 0), node.Id + ": no badge before the first level");
                    Assert.AreEqual("1", SkillTreeFormat.Badge(node, 1), node.Id);
                    Assert.AreEqual("3", SkillTreeFormat.Badge(node, 3), node.Id);
                    Assert.AreEqual("MAX", SkillTreeFormat.Badge(node, node.MaxLevel), node.Id + " at its safety stop");
                    Assert.AreEqual("MAX", SkillTreeFormat.Badge(node, node.MaxLevel + 2), node.Id + " above it (an old save)");
                    Assert.AreEqual((node.MaxLevel - 1).ToString(), SkillTreeFormat.Badge(node, node.MaxLevel - 1), node.Id);
                    if (!node.HasStop)
                    {
                        // No safety stop since 2026-12-04: a level, never MAX, at every level a campaign can pay (92 at most),
                        // three digits at most up to the technical ceiling.
                        Assert.AreEqual("92", SkillTreeFormat.Badge(node, 92), node.Id);
                        Assert.AreEqual("998", SkillTreeFormat.Badge(node, SkillTree.NoStop - 1), node.Id);
                    }
                }
            });
            // The nodes that show MAX in play: the stops the simulation imposes.
            Assert.AreEqual("MAX", SkillTreeFormat.Badge(SkillTree.Find("killspeed"), 5));
            Assert.AreEqual("MAX", SkillTreeFormat.Badge(SkillTree.Find("borderride"), 8));
            Assert.AreEqual("4", SkillTreeFormat.Badge(SkillTree.Find("propagation-rings"), 4), "its old stop is an ordinary level now");
            Assert.AreEqual("5", SkillTreeFormat.Badge(SkillTree.Find("bridge"), 5), "its old stop is an ordinary level now");
            // Readable at the opening scale of a phone (0.835): a badge font of 34 units is 28 px there, the size of the
            // cost label's figures (28 units). Design B5: it sits on the crown at the lower right, the cost label just
            // under it, on the bottom of the crown.
            Assert.GreaterOrEqual(SkillTreeNodeView.BadgeFontSize, 32);
            float size = SkillTreeNodeView.SizeOf(SkillTree.Find("conduction"));
            Assert.Greater(size * 0.5f * SkillTreeNodeView.CostDrop, size * SkillTreeNodeView.BadgeOffset, "the cost label is under the badge");
            Assert.LessOrEqual(size * SkillTreeNodeView.BadgeOffset + SkillTreeNodeView.BadgeMinWidth * 0.5f, SkillTreeNodeView.HitSize * 0.5f + 4f,
                               "a one digit badge stays over the node's tap area");
        }

        [Test]
        public void ProgressLine_IsWrittenByTheKindOfValue()
        {
            InFrench(() =>
            {
                string percent30 = "+" + Strings.Format("fmt.percent", "30"), percent60 = "+" + Strings.Format("fmt.percent", "60");
                // One node per SkillValueKind: Factor, Interval, Count, Seconds, Distance, Area, Percent (French decimal comma).
                Assert.AreEqual("×1,4 › ×1,6", SkillTreeFormat.Progress(SkillTree.Find("conduction"), 2));
                Assert.AreEqual("×1 › ×1,2", SkillTreeFormat.Progress(SkillTree.Find("conduction"), 0), "level 0: the value without the skill");
                Assert.AreEqual("20 s › 15 s", SkillTreeFormat.Progress(SkillTree.Find("bonus"), 2));
                Assert.AreEqual("10 s › 7,1 s", SkillTreeFormat.Progress(SkillTree.Find("propagation"), 1));
                Assert.AreEqual("2 › 3", SkillTreeFormat.Progress(SkillTree.Find("propagation-rings"), 1));
                Assert.AreEqual("5 s › 7 s", SkillTreeFormat.Progress(SkillTree.Find("boost-duration"), 1));
                Assert.AreEqual("4,5 u › 6 u", SkillTreeFormat.Progress(SkillTree.Find("bomb-power"), 1));
                Assert.AreEqual("8 u² › 16 u²", SkillTreeFormat.Progress(SkillTree.Find("coalescence"), 1));
                Assert.AreEqual(percent30 + " › " + percent60, SkillTreeFormat.Progress(SkillTree.Find("killspeed"), 1));
                Assert.AreEqual("×1,25 › ×1,5", SkillTreeFormat.Progress(SkillTree.Find("arc"), 1));
                // No value yet at level 0 (no spark, no propagation, no field bonus without the skill): the next value alone.
                Assert.AreEqual("×4", SkillTreeFormat.Progress(SkillTree.Find("spark"), 0));
                Assert.AreEqual("×4 › ×2,5", SkillTreeFormat.Progress(SkillTree.Find("spark"), 1));
                Assert.AreEqual("10 s", SkillTreeFormat.Progress(SkillTree.Find("propagation"), 0));
                Assert.IsNull(SkillTreeFormat.ShownValue(SkillTree.Find("bonus"), 0));
                // At the safety stop: the current value alone.
                Assert.AreEqual("×3", SkillTreeFormat.Progress(SkillTree.Find("conduction"), 10));
                Assert.AreEqual("×5", SkillTreeFormat.Progress(SkillTree.Find("borderride"), 8));
                SkillNode rings = SkillTree.Find("propagation-rings");
                Assert.AreEqual((1 + rings.MaxLevel).ToString(), SkillTreeFormat.Progress(rings, rings.MaxLevel));
                // The old stops are ordinary levels since 2026-12-04: the line goes on.
                Assert.AreEqual("5 s › 4,6 s", SkillTreeFormat.Progress(SkillTree.Find("bonus"), 11));
                Assert.AreEqual("5 › 6", SkillTreeFormat.Progress(rings, 4));
                // The high levels (92: every credit of a campaign in the cheapest node; 998: the technical ceiling is 999)
                // keep two significant digits where the usual decimals would show nothing changing or a wrong value.
                Assert.AreEqual("0,27 s › 0,26 s", SkillTreeFormat.Progress(SkillTree.Find("propagation"), 92));
                Assert.AreEqual("0,025 s › 0,025 s", SkillTreeFormat.Progress(SkillTree.Find("propagation"), 998), "never \"0 s\"");
                Assert.AreEqual("0,65 s › 0,64 s", SkillTreeFormat.Progress(SkillTree.Find("bonus"), 92));
                Assert.AreEqual("×1,033 › ×1,032", SkillTreeFormat.Progress(SkillTree.Find("spark"), 92));
                Assert.AreEqual("×1,003 › ×1,003", SkillTreeFormat.Progress(SkillTree.Find("spark"), 998), "never \"×1\": the spark stays faster");
                Assert.AreEqual("×24 › ×24,25", SkillTreeFormat.Progress(SkillTree.Find("arc"), 92));
                Assert.AreEqual("187 s › 189 s", SkillTreeFormat.Progress(SkillTree.Find("boost-duration"), 92));
                Assert.AreEqual("141 u › 142,5 u", SkillTreeFormat.Progress(SkillTree.Find("bomb-power"), 92));
                Assert.AreEqual("736 u² › 744 u²", SkillTreeFormat.Progress(SkillTree.Find("coalescence"), 92));
                Assert.AreEqual("×1,003", SkillTreeFormat.Progress(SkillTree.Find("spark"), SkillTree.NoStop), "the technical ceiling: MAX, the value alone");
                // A node without value: nothing.
                Assert.AreEqual(string.Empty, SkillTreeFormat.Progress(SkillTree.Find("selfcross-1"), 1));
                Assert.IsNull(SkillTreeFormat.ShownValue(SkillTree.Find("lasso-1"), 1));
            });
            InLanguage(Strings.English, () =>
            {
                Assert.AreEqual("×1.4 › ×1.6", SkillTreeFormat.Progress(SkillTree.Find("conduction"), 2));
                Assert.AreEqual("10 s › 7.1 s", SkillTreeFormat.Progress(SkillTree.Find("propagation"), 1));
                Assert.AreEqual("+30% › +60%", SkillTreeFormat.Progress(SkillTree.Find("killspeed"), 1));
            });
        }

        [Test]
        public void TooltipDetail_ShowsTheLevelTheLineAndThePrice()
        {
            InFrench(() =>
            {
                SkillNode conduction = SkillTree.Find("conduction");
                Assert.AreEqual("Niveau 2 · ×1,4 › ×1,6 · 3 crédits", SkillTreeFormat.Detail(conduction, SkillState.Owned, 2));
                Assert.AreEqual("Disponible · ×1 › ×1,2 · 3 crédits", SkillTreeFormat.Detail(conduction, SkillState.Available, 0));
                Assert.AreEqual("Niveau 10 · ×3 · MAX", SkillTreeFormat.Detail(conduction, SkillState.Owned, 10));
                Assert.AreEqual("Verrouillée · 1 › 2 · 9 crédits", SkillTreeFormat.Detail(SkillTree.Find("propagation-rings"), SkillState.Locked, 0));
                Assert.AreEqual("Disponible · ×4 · 2 crédits", SkillTreeFormat.Detail(SkillTree.Find("spark"), SkillState.Available, 0));
                // A unique node: as before rule v2.13, its state and its price while it is not owned.
                Assert.AreEqual("Disponible · 3 crédits", SkillTreeFormat.Detail(SkillTree.Find("selfcross-1"), SkillState.Available, 0));
                Assert.AreEqual("Acquise", SkillTreeFormat.Detail(SkillTree.Find("selfcross-1"), SkillState.Owned, 1));
                Assert.AreEqual("Niveau 3", SkillTreeFormat.LevelText(3));
            });
            InLanguage(Strings.English, () =>
            {
                Assert.AreEqual("Level 2 · ×1.4 › ×1.6 · 3 credits", SkillTreeFormat.Detail(SkillTree.Find("conduction"), SkillState.Owned, 2));
            });
        }

        /// <summary>Runs a check in a language without touching the player's saved settings (SaveData.MemoryOnly).</summary>
        private static void InLanguage(int language, Action check)
        {
            bool memoryOnly = SaveData.MemoryOnly;
            int previous = Strings.Language;
            SaveData.MemoryOnly = true;
            try
            {
                Strings.Language = language;
                check();
            }
            finally
            {
                Strings.Language = previous;
                SaveData.MemoryOnly = memoryOnly;   // turning it off drops the in-memory cache: the saved settings are back
            }
        }

        private static void InFrench(Action check) => InLanguage(Strings.French, check);

        [Test]
        public void Medallion_BreathesInAndOut()
        {
            // One breath per BreathSeconds: empty at its start, full at the end of the inhale, empty again at its end.
            Assert.AreEqual(-1f, SkillTreeScreen.Breath(0f), 1e-4f);
            Assert.AreEqual(1f, SkillTreeScreen.Breath(SkillTreeScreen.BreathSeconds * SkillTreeScreen.BreathInhale), 1e-3f);
            Assert.AreEqual(SkillTreeScreen.Breath(0.7f), SkillTreeScreen.Breath(0.7f + 3f * SkillTreeScreen.BreathSeconds), 1e-3f, "periodic");
            Assert.Less(SkillTreeScreen.BreathInhale, 0.5f, "the inhale is shorter than the exhale");
            // Smooth: always within -1 .. 1 and never a jump between two frames (60 per second), the wrap included.
            float previous = SkillTreeScreen.Breath(0f);
            for (int frame = 1; frame <= 600; frame++)
            {
                float now = SkillTreeScreen.Breath(frame / 60f);
                Assert.That(now, Is.InRange(-1f, 1f));
                Assert.Less(Mathf.Abs(now - previous), 0.05f, "frame " + frame);
                previous = now;
            }
            Assert.AreEqual(0f, SkillTreeScreen.Breath(float.NaN));
            // Visible but calm: a few percent of the picture each way.
            // Designer request of 2026-12-04: the picture breathes between 1.15 and 1.4 times the core size.
            Assert.AreEqual(1.15f, SkillTreeScreen.CoreArtScaleMin);
            Assert.AreEqual(1.4f, SkillTreeScreen.CoreArtScaleMax);
            Assert.AreEqual(1.15f, SkillTreeScreen.CoreArtScaleAt(0f), 1e-3f, "smallest at the start of a breath");
            Assert.AreEqual(1.4f, SkillTreeScreen.CoreArtScaleAt(SkillTreeScreen.BreathSeconds * SkillTreeScreen.BreathInhale), 1e-3f, "largest at the end of the inhale");
            Assert.AreEqual(1.15f, SkillTreeScreen.CoreArtScale * (1f - SkillTreeScreen.BreathAmount), 1e-4f);
            Assert.AreEqual(1.4f, SkillTreeScreen.CoreArtScale * (1f + SkillTreeScreen.BreathAmount), 1e-4f);
            for (int frame = 0; frame <= 600; frame++)
                Assert.That(SkillTreeScreen.CoreArtScaleAt(frame / 60f), Is.InRange(1.15f - 1e-4f, 1.4f + 1e-4f));
            // The tooltip eases in: a smooth step, flat at both ends.
            Assert.AreEqual(0f, SkillTreeScreen.TooltipEase(0f));
            Assert.AreEqual(0.5f, SkillTreeScreen.TooltipEase(0.5f), 1e-6f);
            Assert.AreEqual(1f, SkillTreeScreen.TooltipEase(1f));
            Assert.Less(SkillTreeScreen.TooltipEase(0.1f), 0.05f, "a slow start");
            Assert.GreaterOrEqual(SkillTreeScreen.TooltipFade, 0.2f, "slow enough to be seen");
            // 2026-12-04: a stronger zoom on the node under the pointer; the limb that leaves the core is the thicker the
            // more skills hang from it; each branch has its own style of limb.
            Assert.GreaterOrEqual(SkillTreeNodeView.HoverZoom, 0.25f);
            Assert.AreEqual(SkillTreeLimbs.TrunkThin, SkillTreeLimbs.TrunkScale(1), 1e-6f);
            for (int skills = 1; skills < 12; skills++)
                Assert.GreaterOrEqual(SkillTreeLimbs.TrunkScale(skills + 1), SkillTreeLimbs.TrunkScale(skills), "never thinner with more skills");
            Assert.Greater(SkillTreeLimbs.TrunkScale(9), 2f * SkillTreeLimbs.TrunkScale(1), "a limb of 9 skills is more than twice a limb of one");
            // Rule v2.13: a limb carries 1 to 4 nodes (the Bonus limb 4, the arc limb 3); the difference must still read.
            Assert.Greater(SkillTreeLimbs.TrunkScale(4), 1.75f * SkillTreeLimbs.TrunkScale(1), "the Bonus limb (4 nodes) is clearly thicker than the Coalescence one");
            Assert.Greater(SkillTreeLimbs.TrunkScale(3), 1.4f * SkillTreeLimbs.TrunkScale(1), "the arc limb (3 nodes) too");
            Assert.LessOrEqual(SkillTreeLimbs.TrunkScale(40), SkillTreeLimbs.TrunkMax);
            var styles = new HashSet<SkillTreeLimbStyle>();
            foreach (SkillBranch branch in SkillTreeLayout.Around)
            {
                Assert.AreNotEqual(SkillTreeLimbStyle.Plain, SkillTreeLimbs.StyleOf(branch), branch + " has a style of its own");
                Assert.IsTrue(styles.Add(SkillTreeLimbs.StyleOf(branch)), branch + ": no two branches share a style");
            }
        }

        [Test]
        public void NewSkills_HaveOnePicturePerLevel_AndKeepADrawnFallback()
        {
            // Rule v2.13: one node per line, the first picture at level 0 and 1, the picture of its level after
            // (NodePictures_FollowTheLevel).
            var expected = new Dictionary<string, string> { { "spark", "spark-1" }, { "awayspeed", "away-speed-1" } };
            foreach (KeyValuePair<string, string> kv in expected)
                Assert.AreEqual(kv.Value, SkillTreeArt.NodeIconFile(SkillTree.Find(kv.Key)), kv.Key);
            Assert.AreEqual("spark-4", SkillTreeArt.NodeIconFile(SkillTree.Find("spark"), 4));
            Assert.AreEqual("away-speed-3", SkillTreeArt.NodeIconFile(SkillTree.Find("awayspeed"), 3));
            Assert.AreEqual("spark", SkillTreeArt.IconFile(SkillIds.Spark));
            Assert.AreEqual("away-speed", SkillTreeArt.IconFile(SkillIds.AwaySpeed));
            // The fallback of a missing picture: a drawn placeholder (never a letter, never an exception).
            Assert.IsNotNull(SkillTreeArt.DrawnIcon(SkillIds.Spark));
            Assert.IsNotNull(SkillTreeArt.DrawnIcon(SkillIds.AwaySpeed));
            Assert.AreNotSame(SkillTreeArt.DrawnIcon(SkillIds.Spark), SkillTreeArt.DrawnIcon(SkillIds.AwaySpeed));
            // The Bonus skill shows the picture of its first node (art of 2026-12-04); its drawn placeholder stays as a fallback.
            Assert.AreEqual("bonus-1", SkillTreeArt.IconFile(SkillIds.FieldBonus));
            Assert.IsNotNull(SkillTreeArt.DrawnIcon(SkillIds.FieldBonus));
            Assert.AreNotSame(SkillTreeArt.DrawnIcon(SkillIds.FieldBonus), SkillTreeArt.DrawnIcon(SkillIds.AwaySpeed));
        }

        [Test]
        public void Names_InnerAndOuterSpeed_AndEveryBonusIsCalledABonus()
        {
            int previous = Strings.Language;
            bool memoryOnly = SaveData.MemoryOnly;
            SaveData.MemoryOnly = true;   // the language changes below never reach the player's saved settings
            try
            {
                Strings.Language = Strings.French;
                Assert.AreEqual("Vitesse interne", SkillTreeFormat.SkillName(SkillIds.Conduction));
                Assert.AreEqual("Vitesse externe", SkillTreeFormat.SkillName(SkillIds.AwaySpeed));
                Assert.AreEqual("Bonus de vitesse", SkillTreeFormat.SkillName(SkillIds.BoostBonus));
                Assert.AreEqual("Bonus bouclier", SkillTreeFormat.SkillName(SkillIds.ShieldBonus));
                Assert.AreEqual("Bonus bombe", SkillTreeFormat.SkillName(SkillIds.BombBonus));
                Assert.AreEqual("Bonus", SkillTreeFormat.SkillName(SkillIds.FieldBonus));
                Assert.AreEqual("Bonus", SkillTreeFormat.BranchName(SkillBranch.Bonus));
                Assert.IsFalse(string.IsNullOrWhiteSpace(SkillTreeFormat.SkillDescription(SkillIds.FieldBonus)));
                // Rule v2.13: one node per line, named by its skill alone.
                Assert.AreEqual("Bonus de vitesse", SkillTreeFormat.NodeLabel(SkillTree.Find("boost-duration")));
                Assert.AreEqual("Bonus", SkillTreeFormat.NodeLabel(SkillTree.Find("bonus")));
                // The two Propagation nodes share the skill: the rings node has a name of its own (card, tooltip, lists).
                Assert.AreEqual("Propagation", SkillTreeFormat.NodeName(SkillTree.Find("propagation")));
                Assert.AreEqual("Anneaux de propagation", SkillTreeFormat.NodeName(SkillTree.Find("propagation-rings")));
                Assert.AreEqual("Anneaux de propagation", SkillTreeFormat.NodeLabel(SkillTree.Find("propagation-rings")));
                Assert.AreNotEqual(SkillTreeFormat.NodeDescription(SkillTree.Find("propagation")), SkillTreeFormat.NodeDescription(SkillTree.Find("propagation-rings")));
                Assert.AreEqual("Vitesse interne", SkillTreeFormat.NodeName(SkillTree.Find("conduction")));
                Assert.AreEqual("Acheter", Strings.Get("skilltree.buy.label"));
                Assert.AreEqual("Améliorer", Strings.Get("skilltree.upgrade.label"));
                Strings.Language = Strings.English;
                Assert.AreEqual("Inner speed", SkillTreeFormat.SkillName(SkillIds.Conduction));
                Assert.AreEqual("Outer speed", SkillTreeFormat.SkillName(SkillIds.AwaySpeed));
                Assert.AreEqual("Speed bonus", SkillTreeFormat.SkillName(SkillIds.BoostBonus));
                Assert.AreEqual("Shield bonus", SkillTreeFormat.SkillName(SkillIds.ShieldBonus));
                Assert.AreEqual("Bomb bonus", SkillTreeFormat.SkillName(SkillIds.BombBonus));
                Assert.AreEqual("Propagation rings", SkillTreeFormat.NodeName(SkillTree.Find("propagation-rings")));
                Assert.AreEqual("Buy", Strings.Get("skilltree.buy.label"));
                Assert.AreEqual("Upgrade", Strings.Get("skilltree.upgrade.label"));
            }
            finally
            {
                Strings.Language = previous;
                SaveData.MemoryOnly = memoryOnly;
            }
        }

        [Test]
        public void Texts_OfTheLevels_AreInBothLanguages_WithoutBoostOrLongDash()
        {
            foreach (int language in new[] { Strings.French, Strings.English })
            {
                IReadOnlyDictionary<string, string> texts = SkillTreeTexts.Texts(language);
                foreach (string key in new[]
                {
                    "skilltree.level", "skilltree.max", "skilltree.upgrade.label", "skilltree.buy.label", "skilltree.reason.max", "skilltree.short.factor",
                    "skilltree.fmt.next", "skilltree.node.propagation-rings.name", "skilltree.node.propagation-rings.desc",
                    "skilltree.progress.PropagationInterval", "skilltree.progress.BonusSpawnInterval",
                })
                    Assert.IsTrue(texts.ContainsKey(key), key + " in language " + language);
                // Every text of the tree (designer rules): never the word "boost" (the speed bonus is "bonus de vitesse"),
                // never the long dash.
                foreach (KeyValuePair<string, string> kv in texts)
                {
                    Assert.IsFalse(kv.Value.IndexOf("boost", StringComparison.OrdinalIgnoreCase) >= 0, kv.Key + ": no \"boost\" in a player text");
                    Assert.IsFalse(kv.Value.IndexOf((char)0x2014) >= 0, kv.Key + ": no long dash");
                }
            }
            // The arrow of the line: the UI font has no arrow glyph, the text uses "›" (the card draws an arrow).
            Assert.IsNotNull(SkillTreeArt.ArrowSprite);
            Assert.IsFalse(SkillTreeTexts.Texts(Strings.French)["skilltree.fmt.next"].Contains("→"));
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
            SkillTreeFormat.EffectLines(SkillTree.Find("spark"), 1, lines);
            Assert.AreEqual(1, lines.Count);
            StringAssert.Contains("4", lines[0].Value);
            SkillTreeFormat.EffectLines(SkillTree.Find("awayspeed"), 1, lines);
            Assert.AreEqual(1, lines.Count);
            StringAssert.Contains("×", lines[0].Value);
        }

        [Test]
        public void LockedNodes_CanBeHidden_OnlyTheOwnedAndTheNextOnesToBuyShow()
        {
            foreach (SkillState state in new[] { SkillState.Owned, SkillState.Available, SkillState.Locked })
                Assert.IsTrue(SkillTreeScreen.NodeShown(state, true), state + " shows when the locked nodes show");
            Assert.IsTrue(SkillTreeScreen.NodeShown(SkillState.Owned, false));
            Assert.IsTrue(SkillTreeScreen.NodeShown(SkillState.Available, false), "the next node to buy stays");
            Assert.IsFalse(SkillTreeScreen.NodeShown(SkillState.Locked, false));
            foreach (int language in new[] { Strings.French, Strings.English })
            {
                Assert.IsTrue(SkillTreeTexts.Texts(language).ContainsKey("skilltree.locked.show"));
                Assert.IsTrue(SkillTreeTexts.Texts(language).ContainsKey("skilltree.locked.hide"));
            }
        }

        [Test]
        public void Consolidation_HasItsColourAndName()
        {
            Color red = SkillTreeArt.BranchColor(SkillBranch.Consolidation);
            Assert.Greater(red.r, 0.9f);
            Assert.Less(red.g, 0.5f);
            // Every branch has a colour of its own, clearly apart from the others (rule v2.8: Tactics orchid #E879F9;
            // rule v2.10: Bonus lime #B8F23A).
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
