// The skill tree's pan and zoom through the REAL uGUI event path (designer report 2026-12-03: on Windows a drag with the
// left or the right mouse button did not move the tree). Each pointer action is raycast with the screen's own
// GraphicRaycaster and sent through ExecuteEvents to what the raycast hits, the way the input module does it (pointer
// down, initialize potential drag, begin drag, drag, pointer up, click, end drag, scroll): the gestures are never called
// directly. Rule v2.13: the whole tree is in view at the default zoom (every node can be pressed there), and the level
// badge and the crown of an evolving node never take its tap. Runs on test storage keys only.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class SkillTreeDragTests
{
    private const string CampaignKey = "pio.europe.progress.skilltree-drag";
    private const string SkillsKey = "pio.skills.owned.skilltree-drag";

    private SkillTreeScreen tree;
    private GraphicRaycaster raycaster;
    private RectTransform content;

    /// <summary>One pointer of a test (a mouse button), driven as the input module drives its PointerEventData.</summary>
    private sealed class FakePointer
    {
        public PointerEventData Data;
    }

    [UnityTest]
    public IEnumerator SkillTree_DragsWithEitherButton_ClicksStillSelect_WheelZooms()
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
        var root = new GameObject("Skill tree drag test");
        try
        {
            root.AddComponent<GameDirector>();
            UiRoot ui = UiRoot.Instance;
            yield return null;
            ui.OpenSkillTree();
            for (int k = 0; k < 6; k++) yield return null;   // the scaler and the layout settle
            Assert.That(ui.IsSkillTreeOpen, Is.True);
            tree = ui.Tree;
            raycaster = tree.Canvas.GetComponent<GraphicRaycaster>();
            Assert.That(raycaster, Is.Not.Null);
            Assert.That(EventSystem.current, Is.Not.Null);
            content = (RectTransform)tree.Nodes[0].Root.parent;
            Assert.That(tree.ViewScale, Is.EqualTo(tree.DefaultScale).Within(1e-4f), "the default zoom");

            // The Windows cursors (UiCursor): the open hand over the tree area, the closed hand while it is dragged; a
            // node (a Button) and the header carry no hint of their own.
            UiCursorHint hint = tree.Viewport.GetComponent<UiCursorHint>();
            Assert.That(hint, Is.Not.Null, "the tree area has a cursor hint");
            Assert.That(hint.Kind, Is.EqualTo(UiCursorKind.Pan));
            Assert.That(hint.PressedKind, Is.EqualTo(UiCursorKind.PanGrab));
            Assert.That(tree.Viewport.GetComponent<Button>(), Is.Null, "the tree area is not a Button (no pointing hand)");
            Assert.That(tree.Nodes[0].Root.GetComponent<UiCursorHint>(), Is.Null);
            Assert.That(tree.ConvertButton.GetComponentInParent<UiCursorHint>(), Is.Null, "the header is outside the pan hint");

            Vector2 empty = EmptySpot();
            SkillTreeNodeView node = NodeView("conduction");   // rule v2.13: one node per line
            Vector2 onNode = ScreenOf(node.Root);
            Assert.That(TopHit(onNode).GetComponentInParent<Button>().gameObject, Is.SameAs(node.Root.gameObject), "the raycast at the node hits its Button");

            // 1. Left drag on the empty area, at the DEFAULT zoom: the tree follows the pointer.
            yield return DragAndCheck(empty, new Vector2(140f, -90f), PointerEventData.InputButton.Left, "left drag on the area, default zoom");
            // 2. Right drag on the empty area: the same.
            yield return DragAndCheck(empty, new Vector2(-120f, 70f), PointerEventData.InputButton.Right, "right drag on the area, default zoom");
            // 3. Left drag that starts on a node: the tree moves, the node's card does not open.
            yield return DragAndCheck(onNode, new Vector2(100f, 60f), PointerEventData.InputButton.Left, "left drag from a node");
            Assert.That(tree.CardOpen, Is.False, "a drag never opens a card");
            // 4. Right drag that starts on a node: the tree moves, nothing is selected or opened.
            onNode = ScreenOf(node.Root);
            yield return DragAndCheck(onNode, new Vector2(-90f, -60f), PointerEventData.InputButton.Right, "right drag from a node");
            Assert.That(tree.CardOpen, Is.False, "a right drag selects nothing");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.Null, "nothing selected");
            // 5. A right click (no movement) on a node opens nothing.
            onNode = ScreenOf(node.Root);
            FakePointer right = Press(onNode, PointerEventData.InputButton.Right);
            Release(right, onNode);
            yield return null;
            Assert.That(tree.CardOpen, Is.False, "a right click opens nothing");

            // 6. A short left click on a node still opens its card (no movement: its Button's click).
            tree.ResetView();
            yield return null;
            onNode = ScreenOf(node.Root);
            FakePointer click = Press(onNode, PointerEventData.InputButton.Left);
            Release(click, onNode);
            yield return null;
            Assert.That(tree.CardOpen, Is.True, "a click opens the node's card");
            Assert.That(tree.Card.Node, Is.SameAs(node.Node));
            tree.HandleBack();
            Assert.That(tree.CardOpen, Is.False);
            // 7. A left click with a jitter under the threshold (the drag starts and cancels the Button's click): still a tap.
            click = Press(onNode, PointerEventData.InputButton.Left);
            Move(click, onNode + new Vector2(2f, 1f));
            Release(click, onNode + new Vector2(2f, 1f));
            yield return null;
            Assert.That(tree.CardOpen, Is.True, "a click that moved a pixel or two still opens the card");
            Assert.That(tree.Card.Node, Is.SameAs(node.Node));
            tree.HandleBack();

            // 7b. Rule v2.13: an evolving node of level 1 wears its level badge (and its crown, design B5): a click on the
            // badge still opens the node's card (neither of them takes a tap).
            EuropeProgress.RecordWin("FR");
            Assert.That(SkillProgress.Buy(node.Node), Is.True, "3 credits: Vitesse interne level 1");
            yield return null;
            Assert.That(node.BadgeText, Is.EqualTo("1"));
            Assert.That(node.Crown, Is.Not.Null);
            Assert.That(node.Crown.Lit, Is.EqualTo(1));
            tree.ResetView();
            yield return null;
            Vector2 onBadge = ScreenOf(node.BadgeRect);
            Assert.That(TopHit(onBadge).GetComponentInParent<Button>().gameObject, Is.SameAs(node.Root.gameObject), "the raycast at the badge hits the node's Button");
            click = Press(onBadge, PointerEventData.InputButton.Left);
            Release(click, onBadge);
            yield return null;
            Assert.That(tree.CardOpen, Is.True, "a click on the badge opens the card");
            Assert.That(tree.Card.Node, Is.SameAs(node.Node));
            tree.HandleBack();

            // 8. The wheel over a node and over the empty area zooms in (eased: a few frames).
            tree.ResetView();
            yield return null;
            onNode = ScreenOf(node.Root);
            float before = tree.ViewScale;
            Scroll(onNode, 1f);
            for (int k = 0; k < 30; k++) yield return null;
            Assert.That(tree.ViewScale, Is.GreaterThan(before * 1.05f), "the wheel over a node zooms in");
            before = tree.ViewScale;
            Scroll(EmptySpot(), 1f);
            for (int k = 0; k < 30; k++) yield return null;
            Assert.That(tree.ViewScale, Is.GreaterThan(before * 1.05f), "the wheel over the empty area zooms in");
            before = tree.ViewScale;
            Scroll(EmptySpot(), -1f);
            for (int k = 0; k < 30; k++) yield return null;
            Assert.That(tree.ViewScale, Is.LessThan(before), "the wheel down zooms out");

            // 9. After a zoom, both buttons still drag by the dragged amount.
            tree.ResetView();
            tree.ZoomAt(1.6f, Vector2.zero);
            yield return null;
            yield return DragAndCheck(EmptySpot(), new Vector2(-150f, 110f), PointerEventData.InputButton.Left, "left drag after a zoom");
            yield return DragAndCheck(EmptySpot(), new Vector2(130f, -80f), PointerEventData.InputButton.Right, "right drag after a zoom");

            // 10. The shop popup blocks the gestures.
            tree.ResetView();
            tree.OpenShop();
            yield return null;
            Vector2 pan = tree.ViewPan;
            Vector2 middle = ScreenOf(tree.Viewport);
            FakePointer blocked = Press(middle, PointerEventData.InputButton.Left);
            Move(blocked, middle + new Vector2(120f, 0f));
            Release(blocked, middle + new Vector2(120f, 0f));
            yield return null;
            Assert.That(tree.ViewPan, Is.EqualTo(pan), "no pan while the shop is open");
            tree.CloseShop();
        }
        finally
        {
            Object.Destroy(root);
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    // ----------------------------------------------------------------------------------------------------------------
    // The event path, as InputSystemUIInputModule drives it.

    private IEnumerator DragAndCheck(Vector2 from, Vector2 by, PointerEventData.InputButton button, string what)
    {
        Vector2 startPan = content.anchoredPosition;
        Assert.That(RectTransformUtility.ScreenPointToLocalPointInRectangle(tree.Viewport, from, null, out Vector2 a), Is.True, what);
        Assert.That(RectTransformUtility.ScreenPointToLocalPointInRectangle(tree.Viewport, from + by, null, out Vector2 b), Is.True, what);
        FakePointer pointer = Press(from, button);
        yield return null;
        const int steps = 6;
        for (int k = 1; k <= steps; k++)
        {
            Move(pointer, from + by * (k / (float)steps));
            yield return null;   // the screen ticks between two moves (the release check of the gestures runs)
        }
        // Hold still before letting go: a pointer released while it moves throws the tree on (a fling, like a scroll view),
        // which would add to the dragged amount measured here.
        for (int k = 0; k < 14; k++)
        {
            Move(pointer, from + by);
            yield return null;
        }
        Release(pointer, from + by);
        yield return null;
        Vector2 moved = content.anchoredPosition - startPan;
        Vector2 expected = b - a;
        Debug.Log("[SkillTreeDrag] " + what + ": content moved " + moved + ", pointer moved " + expected);
        Assert.That(moved.x, Is.EqualTo(expected.x).Within(1f), what + " (x)");
        Assert.That(moved.y, Is.EqualTo(expected.y).Within(1f), what + " (y)");
        Assert.That(moved.magnitude, Is.GreaterThan(50f), what + ": a visible move");
        tree.ResetView();
        yield return null;
    }

    private static int nextPointerId = 100;

    private FakePointer Press(Vector2 at, PointerEventData.InputButton button)
    {
        var data = new PointerEventData(EventSystem.current)
        {
            pointerId = nextPointerId++,
            button = button,
            position = at,
            pressPosition = at,
            delta = Vector2.zero,
            eligibleForClick = true,
            useDragThreshold = true,
            dragging = false,
        };
        RaycastResult hit = Hit(at);
        GameObject go = hit.gameObject;
        data.pointerCurrentRaycast = hit;
        data.pointerPressRaycast = hit;
        data.pointerEnter = go;
        GameObject pressed = ExecuteEvents.ExecuteHierarchy(go, data, ExecuteEvents.pointerDownHandler);
        GameObject clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
        data.pointerPress = pressed != null ? pressed : clickHandler;
        data.pointerClick = clickHandler;
        data.rawPointerPress = go;
        data.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(go);
        if (data.pointerDrag != null) ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.initializePotentialDrag);
        return new FakePointer { Data = data };
    }

    private void Move(FakePointer pointer, Vector2 to)
    {
        PointerEventData data = pointer.Data;
        data.delta = to - data.position;
        data.position = to;
        data.pointerCurrentRaycast = Hit(to);
        if (data.pointerDrag == null) return;
        if (!data.dragging)
        {
            float threshold = EventSystem.current.pixelDragThreshold;
            if (!data.useDragThreshold || (data.pressPosition - data.position).sqrMagnitude >= threshold * threshold)
            {
                ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.beginDragHandler);
                data.dragging = true;
            }
        }
        if (!data.dragging) return;
        if (data.pointerPress != data.pointerDrag)
        {
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            data.eligibleForClick = false;
            data.pointerPress = null;
            data.rawPointerPress = null;
        }
        ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
    }

    private void Release(FakePointer pointer, Vector2 at)
    {
        PointerEventData data = pointer.Data;
        data.position = at;
        GameObject go = Hit(at).gameObject;
        GameObject clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(go);
        bool isClick = data.pointerClick != null && data.pointerClick == clickHandler && data.eligibleForClick;
        ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
        if (isClick) ExecuteEvents.Execute(data.pointerClick, data, ExecuteEvents.pointerClickHandler);
        data.eligibleForClick = false;
        data.pointerPress = null;
        data.rawPointerPress = null;
        if (data.dragging && data.pointerDrag != null) ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);
        data.dragging = false;
        data.pointerDrag = null;
    }

    /// <summary>A wheel event of 'ticks' notches at that point, sent as the module sends it (to the scroll handler of what the pointer is over).</summary>
    private void Scroll(Vector2 at, float ticks)
    {
        float perTick = 1f;
        BaseInputModule module = EventSystem.current.currentInputModule;
        if (module != null)
        {
            float oneTick = module.ConvertPointerEventScrollDeltaToTicks(Vector2.up).y;
            if (Mathf.Abs(oneTick) > 1e-6f) perTick = 1f / oneTick;
        }
        var data = new PointerEventData(EventSystem.current) { pointerId = nextPointerId++, position = at, scrollDelta = new Vector2(0f, ticks * perTick) };
        RaycastResult hit = Hit(at);
        data.pointerCurrentRaycast = hit;
        data.pointerEnter = hit.gameObject;
        GameObject handler = ExecuteEvents.GetEventHandler<IScrollHandler>(hit.gameObject);
        Assert.That(handler, Is.Not.Null, "something takes the wheel at " + at);
        ExecuteEvents.ExecuteHierarchy(handler, data, ExecuteEvents.scrollHandler);
    }

    // ----------------------------------------------------------------------------------------------------------------
    // Raycasts.

    private RaycastResult Hit(Vector2 at)
    {
        var data = new PointerEventData(EventSystem.current) { position = at };
        var results = new List<RaycastResult>();
        raycaster.Raycast(data, results);
        results.Sort((x, y) => y.depth.CompareTo(x.depth));
        Assert.That(results.Count, Is.GreaterThan(0), "the raycast at " + at + " hits the skill tree screen");
        return results[0];
    }

    private GameObject TopHit(Vector2 at) => Hit(at).gameObject;

    private static Vector2 ScreenOf(Transform t) => RectTransformUtility.WorldToScreenPoint(null, t.position);

    private SkillTreeNodeView NodeView(string id)
    {
        foreach (SkillTreeNodeView view in tree.Nodes)
            if (view.Node.Id == id) return view;
        Assert.Fail("no node " + id);
        return null;
    }

    /// <summary>A screen point of the tree area where the topmost hit is the area itself (no node), well inside it.</summary>
    private Vector2 EmptySpot()
    {
        Vector3[] corners = new Vector3[4];
        tree.Viewport.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(null, corners[0]), max = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
        for (float v = 0.3f; v <= 0.7f; v += 0.05f)
        {
            for (float u = 0.3f; u <= 0.7f; u += 0.05f)
            {
                var at = new Vector2(Mathf.Lerp(min.x, max.x, u), Mathf.Lerp(min.y, max.y, v));
                if (TopHit(at) == tree.Viewport.gameObject) return at;
            }
        }
        Assert.Fail("no empty spot in the middle of the tree area");
        return Vector2.zero;
    }
}
