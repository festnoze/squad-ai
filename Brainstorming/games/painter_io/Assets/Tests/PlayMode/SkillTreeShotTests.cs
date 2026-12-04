// Renders the skill tree screen to TestResults/skilltree_shot.png (1080 x 1920, the reference portrait canvas, the default
// view) with a node of each state, then zoomed in and panned (skilltree_zoomed.png, designer request 2026-12-03), the
// tooltip (skilltree_tooltip.png), the reveal of a locked line (skilltree_reveal.png), the card of an evolving node at
// level 2 (skilltree_card.png, rule v2.13), the card of an owned node (skilltree_card_owned.png) and the confirmation of
// its refund (skilltree_refund.png), so their look can be checked without building the player. Rule v2.13 (evolving
// skills, EVOLVING_SKILLS section 7): the nodes carry level badges ("3", "MAX"), show the picture of their level, and the
// whole tree is in view when the screen opens. Runs on test storage keys only, with SaveData.MemoryOnly.
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SkillTreeShotTests
{
    private const string CampaignKey = "pio.europe.progress.skilltree-shot";
    private const string SkillsKey = "pio.skills.owned.skilltree-shot";

    [UnityTest]
    public IEnumerator SkillTreeShot_RendersTheTree()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        Assert.That(SaveData.SkillTreeShowLocked, Is.False, "the locked nodes are hidden by default (designer, 2026-12-04)");
        SaveData.SkillTreeShowLocked = true;   // this capture shows every node (memory only)
        var root = new GameObject("Skill tree shot test");
        var cameraObject = new GameObject("Skill tree shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;

            // Credits for a few purchases: owned, available and locked nodes all show (29 countries: 87 credits, 83 spent,
            // 4 left). Rule v2.13: one purchase per entry, each a level of a node: Vitesse interne at level 3, Vitesse
            // externe, the spark, the bonuses and the bridge band at level 2, the border ride at its safety stop (8, "MAX":
            // since 2026-12-04 only a few nodes keep a stop, the bridge band showed MAX here before), and one level of
            // Coalescence, Propagation, its rings and the arc reach.
            EuropeCatalog.Country[] countries = EuropeCatalog.Load().countries;
            for (int k = 0; k < 29; k++) EuropeProgress.RecordWin(countries[k].code);
            Assert.That(SkillProgress.CreditsEarned, Is.EqualTo(87));
            foreach (string id in new[]
            {
                "conduction", "conduction", "conduction", "awayspeed", "awayspeed", "spark", "spark", "coalescence", "propagation",
                "propagation-rings", "arc", "bonus", "bonus", "bridge", "bridge",
                "borderride", "borderride", "borderride", "borderride", "borderride", "borderride", "borderride", "borderride",
            })
                Assert.That(SkillProgress.Buy(SkillTree.Find(id)), Is.True, id);
            Assert.That(SkillProgress.Credits, Is.EqualTo(4), "4 left: a level of the 2 and 3 credit nodes is affordable, not one of Propagation (5)");
            Assert.That(SkillTree.Find("borderride").HasStop, Is.True, "a stop the simulation imposes (ResolvedPowers.CapSpeedFor)");
            Assert.That(SkillProgress.IsAtStop(SkillTree.Find("borderride")), Is.True);
            Assert.That(SkillProgress.IsAtStop(SkillTree.Find("bridge")), Is.False);

            ui.OpenSkillTree();
            yield return null;
            Assert.That(ui.IsSkillTreeOpen, Is.True);

            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.targetTexture = target;
            Canvas canvas = ui.Tree.Canvas;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 5f;
            for (int k = 0; k < 6; k++) yield return null;   // the scaler and the layout settle
            float waited = Time.realtimeSinceStartup;
            while (!ui.Tree.LinksPainted && Time.realtimeSinceStartup - waited < 20f) yield return null;
            Assert.That(ui.Tree.LinksPainted, Is.True, "the connectors are painted");
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            Save(camera, target, pixels, "skilltree_shot.png");

            // The default view. Rule v2.13 (19 nodes): the whole tree is in view (measured 0.835 outside Unity on this
            // canvas) and centred in the tree area; before, the 38 node tree opened zoomed on its core emblem, with the
            // rest to be dragged to (and the zoom range went down to 0.75 of the default scale: the default view IS the
            // whole tree now, so it is the smallest scale).
            SkillTreeScreen tree = ui.Tree;
            Debug.Log("[SkillTreeShot] default scale " + tree.DefaultScale + " range " + tree.MinScale + " .. " + tree.MaxScale);
            Rect area = tree.Viewport.rect;
            Assert.That(tree.DefaultScale, Is.GreaterThanOrEqualTo(SkillTreeScreen.OpeningMin - 1e-4f), "measured 0.835 outside Unity");
            Assert.That(tree.ViewScale, Is.EqualTo(tree.DefaultScale).Within(1e-4f), "the screen opens on the default view");
            Assert.That(tree.MaxScale, Is.GreaterThan(tree.DefaultScale * 1.4f), "the player can zoom in on a node");
            Assert.That(tree.MinScale, Is.LessThanOrEqualTo(SkillTreeView.FitScale(tree.Layout.ContentSize, area.size) + 1e-4f), "the player can see the whole tree");
            Assert.That(tree.Layout.ContentSize.x * tree.DefaultScale, Is.LessThanOrEqualTo(area.width + 0.5f), "the whole width in view at the opening");
            Assert.That(tree.Layout.ContentSize.y * tree.DefaultScale, Is.LessThanOrEqualTo(area.height + 0.5f), "the whole height in view at the opening");
            Assert.That(tree.ViewPan.magnitude, Is.LessThan(2f), "a tree that fits is centred in the tree area");
            // The medallion picture is larger than the core (CoreArtScale, designer request 2026-12-03) and centred on it.
            UnityEngine.UI.RawImage medallion = System.Array.Find(canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true),
                x => x.name == "Emblem" && x.transform.parent.name == "Emblem holder");
            Assert.That(medallion, Is.Not.Null, "the core shows the medallion picture, not the drawn fallback");
            Assert.That(medallion.rectTransform.rect.width, Is.EqualTo(SkillTreeScreen.CoreSize * SkillTreeScreen.CoreArtScale).Within(0.01f));
            Assert.That(medallion.rectTransform.anchoredPosition.magnitude, Is.LessThan(0.01f), "the medallion is centred on the core");
            foreach (SkillTreeNodeView node in tree.Nodes)
            {
                // Every node, its ring included, is on screen at the default view (rule v2.13: there was something to drag to).
                Vector2 at = tree.Viewport.InverseTransformPoint(node.Root.position);
                float r = node.Radius * tree.ViewScale;
                Assert.That(at.x - r >= area.xMin - 0.5f && at.x + r <= area.xMax + 0.5f && at.y - r >= area.yMin - 0.5f && at.y + r <= area.yMax + 0.5f,
                            Is.True, node.Node.Id + " is on screen at the default view");
            }
            // Every raycast target of the tree is a Selectable (the project's uGUI rule), the gesture area included.
            foreach (UnityEngine.UI.Graphic g in tree.Viewport.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                if (g.raycastTarget) Assert.That(g.GetComponent<UnityEngine.UI.Selectable>(), Is.Not.Null, g.name + " is a raycast target without being a Selectable");
            // The pictures by level (rule v2.13): level 0 and 1 the first picture of the line, level 2 the second, ...
            AssertNodePicture(canvas, "bomb-power", "bomb-blast-1");   // level 0
            AssertNodePicture(canvas, "severed-1", "severed-capture");
            AssertNodePicture(canvas, "bridge", "bridge-band");
            AssertNodePicture(canvas, "borderride", "border-speed-3");   // level 8, its stop: the last picture
            AssertNodePicture(canvas, "conduction", "inner-speed-3");   // level 3
            AssertNodePicture(canvas, "awayspeed", "away-speed-2");   // level 2
            AssertNodePicture(canvas, "spark", "spark-2");   // level 2
            AssertNodePicture(canvas, "bonus", "bonus-rate-2");   // level 2
            // The level badges: the level of an evolving node, "MAX" at its safety stop, none for a unique node or level 0.
            Assert.That(View(tree, "conduction").BadgeText, Is.EqualTo("3"));
            Assert.That(View(tree, "awayspeed").BadgeText, Is.EqualTo("2"));
            Assert.That(View(tree, "propagation").BadgeText, Is.EqualTo("1"));
            Assert.That(View(tree, "borderride").BadgeText, Is.EqualTo("MAX"));
            Assert.That(View(tree, "bridge").BadgeText, Is.EqualTo("2"), "no stop: the level");
            Assert.That(View(tree, "bomb-power").BadgeText, Is.Null, "level 0: no badge");
            Assert.That(View(tree, "inheritance-1").BadgeText, Is.Null, "a unique node has no badge");
            Assert.That(View(tree, "propagation").CheckShown, Is.False, "an evolving node shows its badge instead of the check mark");
            // An owned evolving node whose next level is affordable: owned, and its price shows (the affordable language).
            SkillTreeNodeView conductionView = View(tree, "conduction");
            Assert.That(conductionView.State, Is.EqualTo(SkillState.Owned));
            Assert.That(conductionView.Affordable, Is.True, "3 credits for its next level, 4 left");
            Assert.That(conductionView.CostShown, Is.True, "its price shows: credits can go there");
            Assert.That(View(tree, "propagation").Affordable, Is.False, "5 credits, 4 left");
            Assert.That(View(tree, "propagation").CostShown, Is.False, "owned and not affordable: the owned look alone");
            Assert.That(View(tree, "borderride").CostShown, Is.False, "at its safety stop: nothing to buy");
            // Design B5: every evolving node and no unique node wears the crown, a gauge in fifths (empty at level 0, one
            // fifth per level, full from level 5 and at the safety stop); an evolving node is 12 % larger.
            foreach (SkillTreeNodeView view in tree.Nodes)
                Assert.That(view.Crown != null, Is.EqualTo(view.Node.IsEvolving), view.Node.Id + ": a crown on the evolving nodes only");
            Assert.That(View(tree, "bomb-power").Crown.Lit, Is.EqualTo(0), "level 0: the whole crown empty (pale metal)");
            Assert.That(View(tree, "propagation").Crown.Lit, Is.EqualTo(1), "level 1: a fifth");
            Assert.That(View(tree, "bridge").Crown.Lit, Is.EqualTo(2), "level 2: two fifths");
            Assert.That(View(tree, "conduction").Crown.Lit, Is.EqualTo(3), "level 3: three fifths");
            Assert.That(View(tree, "conduction").Crown.LitShare, Is.EqualTo(0.6f).Within(1e-5f));
            Assert.That(View(tree, "borderride").Crown.Lit, Is.EqualTo(SkillTreeCrown.Parts), "at its safety stop: the whole crown");
            Assert.That(View(tree, "killspeed").Crown.color.a, Is.LessThan(1f), "a locked evolving node shows its crown dimmed");
            Assert.That(View(tree, "propagation").Crown.color, Is.EqualTo(Color.white), "the gold is not tinted by the branch");
            Assert.That(View(tree, "conduction").Radius / View(tree, "selfcross-1").Radius, Is.EqualTo(SkillTreeNodeView.EvolvingScale).Within(1e-4f));
            Assert.That(View(tree, "conduction").Crown.GetComponent<CanvasRenderer>(), Is.Not.Null);
            Assert.That(View(tree, "conduction").Crown.raycastTarget, Is.False, "the crown never takes a tap");

            // Zoom toward the centre of the tree area (a pinch does the same): the point under it stays under it.
            Vector2 under = SkillTreeView.ContentPoint(tree.ViewPan, tree.ViewScale, Vector2.zero);
            tree.ZoomAt(1.8f, Vector2.zero);
            Assert.That(tree.ViewScale, Is.EqualTo(Mathf.Min(tree.MaxScale, tree.DefaultScale * 1.8f)).Within(1e-3f));
            Vector2 stillUnder = SkillTreeView.ContentPoint(tree.ViewPan, tree.ViewScale, Vector2.zero);
            Assert.That(Vector2.Distance(under, stillUnder), Is.LessThan(0.5f), "the zoom keeps the point under its focus");
            // Pan within the limits, then far beyond them: the tree never leaves the screen.
            // The view opens centred on the core, which is not the middle of the content (the tree is wider than the screen
            // since the Bonus branch): the pan is not zero before the move, so the move is measured from where it was.
            Vector2 panBeforeMove = tree.ViewPan;
            tree.PanBy(new Vector2(260f, -180f));
            Assert.That(tree.ViewPan.x, Is.EqualTo(panBeforeMove.x + 260f).Within(0.5f));
            Assert.That(tree.ViewPan.y, Is.EqualTo(panBeforeMove.y - 180f).Within(0.5f));
            for (int k = 0; k < 4; k++) yield return null;
            Save(camera, target, pixels, "skilltree_zoomed.png");
            tree.PanBy(new Vector2(99999f, 99999f));
            Vector2 content = tree.Layout.ContentSize;
            Assert.That(tree.ViewPan.x, Is.EqualTo(SkillTreeView.PanLimit(content.x, tree.ViewScale, area.width)).Within(0.5f), "soft limit: KeepShare of the view still covered");
            Assert.That(tree.ViewPan.y, Is.EqualTo(SkillTreeView.PanLimit(content.y, tree.ViewScale, area.height)).Within(0.5f));
            tree.ZoomAt(0.01f, Vector2.zero);
            Assert.That(tree.ViewScale, Is.EqualTo(tree.MinScale).Within(1e-4f), "never smaller than the whole tree");
            Assert.That(Mathf.Abs(tree.ViewPan.x), Is.LessThanOrEqualTo(SkillTreeView.PanLimit(content.x, tree.ViewScale, area.width) + 0.5f));
            Assert.That(Mathf.Abs(tree.ViewPan.y), Is.LessThanOrEqualTo(SkillTreeView.PanLimit(content.y, tree.ViewScale, area.height) + 0.5f));
            // At the whole-tree zoom a drag still moves the tree (the designer's bug: it did not, the pan was centred).
            Vector2 before = tree.ViewPan;
            tree.PanBy(new Vector2(-120f, 90f));
            Assert.That(Vector2.Distance(tree.ViewPan, before), Is.GreaterThan(100f), "the tree moves at the default zoom");
            tree.ResetView();
            // The shop popup blocks the gestures; the header does not move with the tree.
            tree.ZoomAt(1.5f, Vector2.zero);
            tree.OpenShop();
            Assert.That(tree.GesturesBlocked, Is.True);
            tree.CloseShop();
            Assert.That(tree.GesturesBlocked, Is.False);
            Assert.That(tree.ConvertButton.transform.IsChildOf(tree.Viewport), Is.False, "the header is outside the tree");
            // Closing and opening the screen resets the view.
            ui.CloseSkillTree();
            yield return null;
            ui.OpenSkillTree();
            for (int k = 0; k < 3; k++) yield return null;
            Assert.That(tree.ViewScale, Is.EqualTo(tree.DefaultScale).Within(1e-4f), "the view is reset when the screen opens");
            while (!tree.LinksPainted && Time.realtimeSinceStartup - waited < 40f) yield return null;

            // The tooltip of a node: nothing before half a second on the node, then the name of its skill, gone when the pointer leaves.
            UiHover hover = System.Array.Find(canvas.GetComponentsInChildren<UiHover>(true), x => x.name == "Node propagation");
            Assert.That(hover, Is.Not.Null);
            Assert.That(ui.Tree.TooltipText, Is.Null);
            hover.OnPointerEnter(null);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(ui.Tree.TooltipText, Is.Null, "no tooltip before the delay");
            // The node under the pointer grows smoothly (designer request of 2026-12-04): on its way after 0.2 s, never a jump.
            Assert.That(ui.Tree.HighlightedNode, Is.Not.Null, "the hovered node is the highlighted one");
            Assert.That(ui.Tree.HighlightedNode.Node, Is.SameAs(SkillTree.Find("propagation")));
            Assert.That(ui.Tree.HighlightedNode.HoverShare, Is.GreaterThan(0.2f), "the zoom has started");
            yield return new WaitForSecondsRealtime(SkillTreeScreen.TooltipDelay + 0.3f);
            Assert.That(ui.Tree.TooltipText, Is.EqualTo(SkillTreeFormat.NodeName(SkillTree.Find("propagation"))));
            Assert.That(ui.Tree.HighlightedNode.HoverShare, Is.EqualTo(1f).Within(1e-3f), "the zoom is complete");
            // Rule v2.13: the second line of an evolving node: its level, "current › next" and the price of a level.
            Assert.That(ui.Tree.TooltipDetailText, Is.EqualTo("Niveau 1 · 10 s › 7,1 s · 5 crédits"));
            Assert.That(ui.Tree.TooltipDetailText, Is.EqualTo(SkillTreeScreen.TooltipDetail(SkillTree.Find("propagation"), SkillState.Owned)));
            Save(camera, target, pixels, "skilltree_tooltip.png");
            hover.OnPointerExit(null);
            yield return new WaitForSecondsRealtime(SkillTreeScreen.TooltipFade + 0.2f);
            Assert.That(ui.Tree.TooltipText, Is.Null, "the tooltip leaves with the pointer");
            Assert.That(ui.Tree.HighlightedNode, Is.Null, "and the node goes back to its size");

            // Designer request of 2026-12-04: with the locked nodes hidden, resting on a node for sale shows the locked
            // nodes that follow it in its branch; they stay while the pointer is on one of them and leave after it.
            Assert.That(tree.LockedButton.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("Cacher verrouillés"));
            tree.LockedButton.onClick.Invoke();
            yield return null;
            Assert.That(tree.ShowLocked, Is.False);
            Assert.That(tree.LockedButton.GetComponentInChildren<UnityEngine.UI.Text>().text, Is.EqualTo("Montrer tous"));
            // Rule v2.13: the lasso, locked behind the safe self-crossing (for sale), instead of the old Conduction levels.
            UiHover hidden = System.Array.Find(canvas.GetComponentsInChildren<UiHover>(true), x => x.name == "Node lasso-1");
            UiHover forSale = System.Array.Find(canvas.GetComponentsInChildren<UiHover>(true), x => x.name == "Node selfcross-1");
            Assert.That(hidden, Is.Not.Null);
            Assert.That(forSale, Is.Not.Null);
            Assert.That(hidden.gameObject.activeSelf, Is.False, "a locked node is hidden");
            Assert.That(forSale.gameObject.activeSelf, Is.True, "the node for sale shows");
            Assert.That(View(tree, "killspeed").Crown.gameObject.activeInHierarchy, Is.False, "a hidden evolving node shows no crown");
            forSale.OnPointerEnter(null);
            yield return new WaitForSecondsRealtime(SkillTreeScreen.RevealDelay + 0.1f);
            Assert.That(tree.RevealAnchor, Is.SameAs(SkillTree.Find("selfcross-1")));
            Assert.That(tree.RevealedNodes, Does.Contain("lasso-1"));
            // The limbs first, then the icons: the node waits for the picture that holds its connector.
            Assert.That(tree.AppearsAfterLinks("lasso-1"), Is.True, "the node waits for its connector");
            Assert.That(hidden.gameObject.activeSelf, Is.False, "not before its connector is painted");
            waited = Time.realtimeSinceStartup;
            while (!hidden.gameObject.activeSelf && Time.realtimeSinceStartup - waited < 40f) yield return null;
            Assert.That(hidden.gameObject.activeSelf, Is.True, "the rest of the branch shows");
            Assert.That(tree.LinksPainted, Is.True, "its connector was painted first");
            Assert.That(tree.AppearsAfterLinks("lasso-1"), Is.False);
            yield return new WaitForSecondsRealtime(SkillTreeScreen.TooltipDelay + 0.4f);
            Assert.That(tree.TooltipDetailText, Is.EqualTo(SkillTreeScreen.TooltipDetail(SkillTree.Find("selfcross-1"), SkillState.Available)));
            Assert.That(tree.TooltipDetailText, Does.StartWith(SkillTreeFormat.StateName(SkillState.Available)));
            waited = Time.realtimeSinceStartup;
            while (!tree.LinksPainted && Time.realtimeSinceStartup - waited < 40f) yield return null;
            Save(camera, target, pixels, "skilltree_reveal.png");
            forSale.OnPointerExit(null);
            hidden.OnPointerEnter(null);
            yield return new WaitForSecondsRealtime(SkillTreeScreen.RevealLinger + 0.3f);
            Assert.That(hidden.gameObject.activeSelf, Is.True, "the line stays while the pointer is on one of its nodes");
            hidden.OnPointerExit(null);
            yield return new WaitForSecondsRealtime(SkillTreeScreen.RevealLinger + 0.3f);
            Assert.That(tree.RevealAnchor, Is.Null);
            Assert.That(hidden.gameObject.activeSelf, Is.False, "and leaves after the pointer");
            tree.LockedButton.onClick.Invoke();   // every node again for the rest of the test
            yield return null;
            Assert.That(tree.ShowLocked, Is.True);
            waited = Time.realtimeSinceStartup;
            while ((!hidden.gameObject.activeSelf || !tree.LinksPainted) && Time.realtimeSinceStartup - waited < 40f) yield return null;
            Assert.That(hidden.gameObject.activeSelf, Is.True, "the locked nodes are back, after their connectors");

            // Rule v2.13: the card of an evolving node at level 2 (Vitesse externe): its level, the line "current -> next",
            // the picture of its level, Upgrade with the price of one level and the separate Refund one level button.
            SkillTreeCard card = ui.Tree.Card;
            ui.Tree.OpenCard(SkillTree.Find("awayspeed"));
            for (int k = 0; k < 30; k++) yield return null;   // the card's appear animation
            Assert.That(ui.Tree.CardOpen, Is.True);
            Assert.That(card.Title, Is.EqualTo("Vitesse externe"));
            Assert.That(card.Subtitle, Does.EndWith("Niveau 2"));
            Assert.That(card.CurrentValue, Is.EqualTo("×1,4"));
            Assert.That(card.NextValue, Is.EqualTo("×1,6"));
            Assert.That(card.ProgressText, Is.EqualTo("×1,4 › ×1,6"));
            Assert.That(card.MaxShown, Is.False);
            Assert.That(card.ActionShown, Is.True);
            Assert.That(card.ActionLabel, Is.EqualTo("Améliorer"));
            Assert.That(card.ActionButton.interactable, Is.True, "3 credits a level, 4 left");
            Assert.That(card.RefundShown, Is.True, "a separate button refunds one level");
            Assert.That(card.IconTexture, Is.Not.Null);
            Assert.That(card.IconTexture.name, Is.EqualTo("away-speed-2"), "the card shows the picture of the level");
            Assert.That(card.IconCrown, Is.Not.Null, "the card's picture wears the crown");
            Assert.That(card.IconCrown.Lit, Is.EqualTo(2));
            Save(camera, target, pixels, "skilltree_card.png");
            // Refund one level: at once (nothing needs Vitesse externe), the card stays open on level 1, the node's picture
            // and badge follow without the node being rebuilt.
            UnityEngine.UI.RawImage awayIcon = NodePicture(canvas, "awayspeed");
            card.RefundButton.onClick.Invoke();
            yield return null;
            Assert.That(ui.Tree.NodeRefund.IsOpen, Is.False, "one level of a node nothing needs: no confirmation");
            Assert.That(ui.Tree.CardOpen, Is.True, "the card of an evolving node stays open");
            Assert.That(SkillProgress.LevelOf(SkillTree.Find("awayspeed")), Is.EqualTo(1));
            Assert.That(card.CurrentValue, Is.EqualTo("×1,2"));
            Assert.That(card.IconTexture.name, Is.EqualTo("away-speed-1"));
            Assert.That(View(tree, "awayspeed").BadgeText, Is.EqualTo("1"));
            Assert.That(NodePicture(canvas, "awayspeed"), Is.SameAs(awayIcon), "the same picture object: only its texture changed");
            Assert.That(awayIcon.texture.name, Is.EqualTo("away-speed-1"));
            // Upgrade again: level 2, its picture back.
            card.ActionButton.onClick.Invoke();
            yield return null;
            Assert.That(SkillProgress.LevelOf(SkillTree.Find("awayspeed")), Is.EqualTo(2));
            Assert.That(ui.Tree.CardOpen, Is.True);
            Assert.That(awayIcon.texture.name, Is.EqualTo("away-speed-2"));
            Assert.That(SkillProgress.Credits, Is.EqualTo(4));
            ui.Tree.HandleBack();
            Assert.That(ui.Tree.CardOpen, Is.False);
            // Buying a level of the spark from its card: the node shows its third picture.
            ui.Tree.OpenCard(SkillTree.Find("spark"));
            yield return null;
            card.ActionButton.onClick.Invoke();
            yield return null;
            AssertNodePicture(canvas, "spark", "spark-3");
            Assert.That(View(tree, "spark").BadgeText, Is.EqualTo("3"));
            Assert.That(View(tree, "spark").Crown.Lit, Is.EqualTo(3), "the newly bought level lights its fifth");
            card.RefundButton.onClick.Invoke();
            yield return null;
            AssertNodePicture(canvas, "spark", "spark-2");
            Assert.That(View(tree, "spark").Crown.Lit, Is.EqualTo(2));
            ui.Tree.HandleBack();
            // The card at the safety stop: the current value alone and "MAX", no buy button, the refund button stays.
            ui.Tree.OpenCard(SkillTree.Find("borderride"));
            yield return null;
            Assert.That(card.MaxShown, Is.True);
            Assert.That(card.NextValue, Is.Null);
            Assert.That(card.CurrentValue, Is.EqualTo("×5"));
            Assert.That(card.ActionShown, Is.False, "nothing to buy at the safety stop");
            Assert.That(card.RefundShown, Is.True);
            ui.Tree.HandleBack();

            // Coalescence alone: refunded at once, nothing needs it any more.
            Assert.That(SkillProgress.RefundSet(SkillTree.Find("coalescence")).Count, Is.EqualTo(1));
            // The card of an owned node at level 1 (Propagation), then the confirmation listing the nodes that go with it.
            ui.Tree.OpenCard(SkillTree.Find("propagation"));
            for (int k = 0; k < 30; k++) yield return null;   // the card's appear animation
            Assert.That(ui.Tree.CardOpen, Is.True);
            Assert.That(card.ActionButton.interactable, Is.False, "5 credits a level, 4 left: the disabled look");
            Save(camera, target, pixels, "skilltree_card_owned.png");
            card.RefundButton.onClick.Invoke();
            for (int k = 0; k < 4; k++) yield return null;
            Assert.That(ui.Tree.NodeRefund.IsOpen, Is.True, "propagation-rings needs Propagation at level 1: the refund asks first");
            Save(camera, target, pixels, "skilltree_refund.png");
            // The confirmation hides the card under it: its background and its backdrop carry no leftover button tint.
            foreach (UnityEngine.UI.Image image in canvas.GetComponentsInChildren<UnityEngine.UI.Image>(false))
            {
                bool ofDialog = image.name == "Node refund backdrop" || (image.name == "Background" && image.transform.parent.name == "Node refund confirmation");
                if (ofDialog) Assert.That(image.canvasRenderer.GetColor(), Is.EqualTo(Color.white), image.name + " is not tinted");
            }
            ui.Tree.NodeRefund.CancelButton.onClick.Invoke();
            ui.Tree.HandleBack();
            Assert.That(ui.Tree.CardOpen, Is.False);

            float zoom = 1f;
            SkillTreeLayoutResult layout = SkillTreeScreen.FitTree(1080f,
                1920f - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin, ref zoom);
            Debug.Log("[SkillTreeShot] content " + layout.ContentSize + " fits " + layout.Fits + " zoom " + zoom + " core " + layout.Core
                      + " paint ms " + SkillTreeLiquid.LastBuildMs.ToString("0"));
            Assert.That(layout.Fits, Is.False, "at full size the tree is larger than the reference portrait screen");
            Assert.That(zoom, Is.InRange(SkillTreeScreen.OpeningMin, 1f), "the opening scale (measured 0.835 outside Unity)");
            float tall = 1f;
            float tallHeight = 2400f - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin;
            SkillTreeLayoutResult tallLayout = SkillTreeScreen.FitTree(1080f, tallHeight, ref tall);
            Assert.That(tallLayout.ContentSize, Is.EqualTo(layout.ContentSize), "the tree does not depend on the screen");
            // Rule v2.13: the opening scale is the whole tree's (it followed the width only, from the first crown).
            Assert.That(tall, Is.GreaterThanOrEqualTo(zoom - 1e-4f), "a taller screen never opens smaller");
            Assert.That(tall, Is.EqualTo(Mathf.Clamp(SkillTreeView.FitScale(layout.ContentSize, new Vector2(1080f, tallHeight)), SkillTreeScreen.OpeningMin, 1f)).Within(1e-4f));
        }
        finally
        {
            if (pixels != null) Object.Destroy(pixels);
            Object.Destroy(cameraObject);
            Object.Destroy(root);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    /// <summary>The node's picture (its RawImage "Icon") is the texture of that file.</summary>
    private static void AssertNodePicture(Canvas canvas, string nodeId, string file)
    {
        UnityEngine.UI.RawImage icon = NodePicture(canvas, nodeId);
        Assert.That(icon, Is.Not.Null, nodeId + " shows a picture, not the drawn fallback");
        Assert.That(icon.texture, Is.Not.Null, nodeId);
        Assert.That(icon.texture.name, Is.EqualTo(file), nodeId);
    }

    /// <summary>The RawImage "Icon" of a node of the tree (Node id / Visual / Disc / Icon), null when it shows a drawn icon.</summary>
    private static UnityEngine.UI.RawImage NodePicture(Canvas canvas, string nodeId)
    {
        return System.Array.Find(canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true),
            x => x.name == "Icon" && x.transform.parent != null && x.transform.parent.parent != null && x.transform.parent.parent.parent != null
                 && x.transform.parent.parent.parent.name == "Node " + nodeId);
    }

    private static SkillTreeNodeView View(SkillTreeScreen tree, string nodeId)
    {
        foreach (SkillTreeNodeView view in tree.Nodes)
            if (view.Node.Id == nodeId) return view;
        Assert.Fail("no node " + nodeId);
        return null;
    }

    private static void Save(Camera camera, RenderTexture target, Texture2D pixels, string file)
    {
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        RenderTexture.active = previous;
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, file), pixels.EncodeToPNG());
    }
}
