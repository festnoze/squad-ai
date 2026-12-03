// Renders the skill tree screen to TestResults/skilltree_shot.png (1080 x 1920, the reference portrait canvas, the default
// view) with a node of each state, then zoomed in and panned (skilltree_zoomed.png, designer request 2026-12-03), then
// the card of an owned node (skilltree_card_owned.png) and the confirmation of its refund (skilltree_refund.png), so their
// look can be checked without building the player. Runs on test storage keys only.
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
        var root = new GameObject("Skill tree shot test");
        var cameraObject = new GameObject("Skill tree shot camera");
        RenderTexture target = null;
        Texture2D pixels = null;
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;

            // Credits for a few purchases: owned, available and locked nodes all show.
            foreach (string code in new[] { "FR", "BE", "LU", "DE", "CH", "NL", "ES", "IT", "AT" }) EuropeProgress.RecordWin(code);
            // Coalescence alone (its own branch since 2026-12-03) and the first Propagation levels without it.
            // Rule v2.8: the first Spark level too (it needs nothing).
            foreach (string id in new[] { "conduction-1", "coalescence-1", "propagation-1", "propagation-2", "arc-1", "bomb-1", "spark-1" })
                Assert.That(SkillProgress.Buy(SkillTree.Find(id)), Is.True, id);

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

            // The default view: the whole tree, larger than before the compact tree (0.81), every node inside the tree area.
            SkillTreeScreen tree = ui.Tree;
            Debug.Log("[SkillTreeShot] default scale " + tree.DefaultScale + " range " + tree.MinScale + " .. " + tree.MaxScale);
            Assert.That(tree.DefaultScale, Is.GreaterThanOrEqualTo(0.9f), "rule v2.8: 41 nodes, measured 0.93 outside Unity");
            Assert.That(tree.ViewScale, Is.EqualTo(tree.DefaultScale).Within(1e-4f), "the screen opens on the default view");
            Assert.That(tree.MaxScale, Is.GreaterThan(tree.DefaultScale * 1.4f));
            Rect area = tree.Viewport.rect;
            foreach (SkillTreeNodeView node in tree.Nodes)
            {
                Vector2 at = tree.Viewport.InverseTransformPoint(node.Root.position);
                Assert.That(area.Contains(at), Is.True, node.Node.Id + " is on screen at the default view");
            }
            // Every raycast target of the tree is a Selectable (the project's uGUI rule), the gesture area included.
            foreach (UnityEngine.UI.Graphic g in tree.Viewport.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                if (g.raycastTarget) Assert.That(g.GetComponent<UnityEngine.UI.Selectable>(), Is.Not.Null, g.name + " is a raycast target without being a Selectable");
            // The new pictures (art of 2026-12-03): each mapped node shows its own texture.
            AssertNodePicture(canvas, "bomb-1", "bomb");
            AssertNodePicture(canvas, "bomb-power-2", "bomb-blast-2");
            AssertNodePicture(canvas, "bomb-power-3", "bomb-blast-3");
            AssertNodePicture(canvas, "bomb-rate-2", "bomb");
            AssertNodePicture(canvas, "severed-1", "severed-capture");
            AssertNodePicture(canvas, "bridge-1", "bridge-band");
            AssertNodePicture(canvas, "borderride-1", "border-speed-1");
            AssertNodePicture(canvas, "borderride-2", "border-speed-2");
            AssertNodePicture(canvas, "borderride-3", "border-speed-3");
            // Rule v2.8: the spark and the away speed have no art yet: a drawn placeholder (an Image), never a letter.
            foreach (string id in new[] { "spark-1", "spark-4", "awayspeed-1", "awayspeed-3" })
            {
                UnityEngine.UI.Image drawn = System.Array.Find(canvas.GetComponentsInChildren<UnityEngine.UI.Image>(true),
                    x => x.name == "Icon" && x.transform.parent.parent.parent.name == "Node " + id);
                Assert.That(drawn, Is.Not.Null, id + " shows a drawn placeholder");
                Assert.That(drawn.sprite, Is.Not.Null, id);
            }
            Assert.That(System.Array.Find(canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true),
                x => x.name == "Icon back" && x.transform.parent.parent.parent.name == "Node bomb-rate-2"), Is.Not.Null, "the bomb rate node shows two bombs");

            // Zoom toward the centre of the tree area (a pinch does the same): the point under it stays under it.
            Vector2 under = SkillTreeView.ContentPoint(tree.ViewPan, tree.ViewScale, Vector2.zero);
            tree.ZoomAt(1.8f, Vector2.zero);
            Assert.That(tree.ViewScale, Is.EqualTo(Mathf.Min(tree.MaxScale, tree.DefaultScale * 1.8f)).Within(1e-3f));
            Vector2 stillUnder = SkillTreeView.ContentPoint(tree.ViewPan, tree.ViewScale, Vector2.zero);
            Assert.That(Vector2.Distance(under, stillUnder), Is.LessThan(0.5f), "the zoom keeps the point under its focus");
            // Pan within the limits, then far beyond them: the tree never leaves the screen.
            tree.PanBy(new Vector2(260f, -180f));
            Assert.That(tree.ViewPan.x, Is.EqualTo(260f).Within(0.5f));
            Assert.That(tree.ViewPan.y, Is.EqualTo(-180f).Within(0.5f));
            for (int k = 0; k < 4; k++) yield return null;
            Save(camera, target, pixels, "skilltree_zoomed.png");
            tree.PanBy(new Vector2(99999f, 99999f));
            Vector2 scaled = tree.Layout.ContentSize * tree.ViewScale;
            Assert.That(tree.ViewPan.x, Is.EqualTo((scaled.x - area.width) * 0.5f).Within(0.5f), "clamped at the left edge of the tree");
            Assert.That(tree.ViewPan.y, Is.EqualTo((scaled.y - area.height) * 0.5f).Within(0.5f), "clamped at the bottom edge of the tree");
            tree.ZoomAt(0.01f, Vector2.zero);
            Assert.That(tree.ViewScale, Is.EqualTo(tree.MinScale).Within(1e-4f), "never smaller than the whole tree");
            Assert.That(tree.ViewPan.magnitude, Is.LessThan(0.5f), "the whole tree fits: centred");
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
            UiHover hover = System.Array.Find(canvas.GetComponentsInChildren<UiHover>(true), x => x.name == "Node propagation-1");
            Assert.That(hover, Is.Not.Null);
            Assert.That(ui.Tree.TooltipText, Is.Null);
            hover.OnPointerEnter(null);
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(ui.Tree.TooltipText, Is.Null, "no tooltip before the delay");
            yield return new WaitForSecondsRealtime(SkillTreeScreen.TooltipDelay + 0.3f);
            Assert.That(ui.Tree.TooltipText, Is.EqualTo(SkillTreeFormat.SkillName(SkillTree.Find("propagation-1").Skill)));
            Save(camera, target, pixels, "skilltree_tooltip.png");
            hover.OnPointerExit(null);
            yield return new WaitForSecondsRealtime(SkillTreeScreen.TooltipFade + 0.2f);
            Assert.That(ui.Tree.TooltipText, Is.Null, "the tooltip leaves with the pointer");

            // Coalescence alone: refunded at once, nothing needs it any more.
            Assert.That(SkillProgress.RefundSet(SkillTree.Find("coalescence-1")).Count, Is.EqualTo(1));
            // The card of an owned node (its button refunds), then the confirmation listing the nodes that go with it.
            ui.Tree.OpenCard(SkillTree.Find("propagation-1"));
            for (int k = 0; k < 30; k++) yield return null;   // the card's appear animation
            Assert.That(ui.Tree.CardOpen, Is.True);
            Save(camera, target, pixels, "skilltree_card_owned.png");
            ui.Tree.Card.ActionButton.onClick.Invoke();
            for (int k = 0; k < 4; k++) yield return null;
            Assert.That(ui.Tree.NodeRefund.IsOpen, Is.True, "propagation-2 needs propagation-1: the refund asks first");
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
            Assert.That(layout.Fits, Is.True, "the tree fits the reference portrait screen without scrolling");
            Assert.That(zoom, Is.GreaterThanOrEqualTo(0.9f), "rule v2.8 (41 nodes): still larger than the 0.81 of the tall tree");
            float tall = 1f;
            Assert.That(SkillTreeScreen.FitTree(1080f, 2400f - SkillTreeScreen.HeaderHeight - SkillTreeScreen.BottomMargin, ref tall).Fits, Is.True, "1080 x 2400");
            Assert.That(tall, Is.GreaterThanOrEqualTo(0.95f));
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
        UnityEngine.UI.RawImage icon = System.Array.Find(canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true),
            x => x.name == "Icon" && x.transform.parent.parent.parent.name == "Node " + nodeId);
        Assert.That(icon, Is.Not.Null, nodeId + " shows a picture, not the drawn fallback");
        Assert.That(icon.texture, Is.Not.Null, nodeId);
        Assert.That(icon.texture.name, Is.EqualTo(file), nodeId);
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
