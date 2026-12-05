// Contract 15.9: the drop-down list of the "Fond de carte" / "Map background" row of the Options (SettingsPanel), since
// 2026-12-05 (before, each tap on the button stepped to the next choice). Tapping the button opens the list over the whole
// Options screen: Random, Classic, then every picture of GroundPictures.MenuOrder (alphabetical in the current
// language). The current choice is highlighted and scrolled into the middle of the view; tapping a row picks it (SettingsPanel
// stores it and relabels the button) and closes the list. A tap outside the list (on the backdrop, which covers the panel and
// its Close button), Escape or the Android back (UiRoot.HandleBack) closes it without change.
// - Placement: under the button when it fits in the safe area, else above it, else as high as the safe area allows; the
//   list is scaled like the panel (SettingsPanel.Tick fits the panel to small screens) and never taller than MaxVisibleRows
//   rows nor than the safe area.
// - Scrolling: a ScrollRect on a viewport with a RectMask2D and a transparent hit image (a drag that starts between rows still
//   scrolls), elastic, with inertia (the finger flick on Android) and the mouse wheel (WheelSensitivity, as the Powers page);
//   a uGUI Scrollbar on the right, always shown: a thin grip on Windows that the mouse drags (its hit area is
//   ScrollbarWidth wide, wider than the drawn grip), an indicator of the position on a phone. Rows are RowHeight tall (a
//   thumb). A drag that starts on a row scrolls and never picks it: the Button has no drag handler, so the event system
//   hands the drag to the ScrollRect and cancels the row's click once the drag starts (uGUI's own rule).
// - The rows are built on demand and reused; their labels are refilled at every opening and when the language changes
//   while the list is open (Relabel), so they follow the language.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class GroundPicker
    {
        public const float ListWidth = 640f;
        public const float RowHeight = 104f;
        public const float RowGap = 8f;
        public const float MaxVisibleRows = 9.5f;
        public const float Padding = 16f;
        /// <summary>Hit width of the scrollbar (the mouse drags it) and width of its drawn track and grip.</summary>
        public const float ScrollbarWidth = 44f, ScrollbarVisual = 12f;
        /// <summary>Space between the button and the list, and the least margin to the safe area.</summary>
        public const float Gap = 14f, ScreenMargin = 24f;
        /// <summary>Mouse wheel speed in canvas units per notch (the Powers page's).</summary>
        public const float WheelSensitivity = PowersPanel.WheelSensitivity;
        public static readonly Color ListColor = new Color32(0x22, 0x2F, 0x57, 0xFF);
        public static readonly Color RowColor = UiKit.WithAlpha(UiKit.NavyLight, 0.6f);

        private sealed class Row
        {
            public Button Button;
            public Image Face;
            public Text Label;
            public string Choice;
        }

        private readonly RectTransform overlayRect, safe, list, viewport, content;
        private readonly GameObject overlay;
        private readonly Button backdropButton;
        private readonly ScrollRect scroll;
        private readonly Scrollbar scrollbar;
        private readonly Action<string> onPick;
        private readonly List<Row> rows = new List<Row>();
        private readonly List<string> choices = new List<string>();
        private readonly Vector3[] corners = new Vector3[4];
        private RectTransform anchor;
        private float scale = 1f;
        private int count, selected = -1;

        /// <summary>Builds the (hidden) list on canvasRoot, the Options canvas, kept inside safe. onPick gets the choice tapped.</summary>
        public GroundPicker(RectTransform canvasRoot, RectTransform safe, Action<string> onPick)
        {
            this.safe = safe;
            this.onPick = onPick;

            // The backdrop: the whole screen, a light veil; a tap on it closes the list.
            Image backdrop = UiKit.FullScreen(canvasRoot, "Ground list backdrop", UiKit.WithAlpha(UiKit.Navy, 0.45f), true);
            overlay = backdrop.gameObject;
            overlayRect = backdrop.rectTransform;
            backdropButton = overlay.AddComponent<Button>();
            backdropButton.targetGraphic = backdrop;
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.navigation = new Navigation { mode = Navigation.Mode.None };   // arrows steer the pawn, never the UI
            UiKit.Wire(backdropButton, "Close ground list", Close);
            UiCursor.Hint(overlay, UiCursorKind.Arrow, UiCursorKind.Arrow);   // a tap outside the list: no hand

            // The list: a light edge and a rounded panel. A Button without listener on the list itself swallows the taps
            // between the rows and on the frame (the click bubbles up to it, never to the backdrop).
            list = UiKit.Rect("Ground list", backdrop.transform);
            list.anchorMin = list.anchorMax = UiKit.Center;
            list.pivot = new Vector2(0.5f, 1f);
            list.sizeDelta = new Vector2(ListWidth, 600f);
            Image edge = UiKit.Rounded(list, "Edge", UiKit.WithAlpha(UiKit.Light, 0.16f), 38f);
            UiKit.Stretch(edge.rectTransform);
            edge.rectTransform.offsetMin = new Vector2(-3f, -3f);
            edge.rectTransform.offsetMax = new Vector2(3f, 3f);
            Image bg = UiKit.Rounded(list, "Background", ListColor, 36f, true);
            UiKit.Stretch(bg.rectTransform);
            Button blocker = list.gameObject.AddComponent<Button>();
            blocker.targetGraphic = bg;
            blocker.transition = Selectable.Transition.None;
            blocker.navigation = new Navigation { mode = Navigation.Mode.None };
            // The frame image is a raycast target, so it carries its own listener-less button too (UiStringsTests: a
            // raycast target is a Selectable, else it could block steering): a tap on the frame is swallowed there.
            Button frame = bg.gameObject.AddComponent<Button>();
            frame.targetGraphic = bg;
            frame.transition = Selectable.Transition.None;
            frame.navigation = new Navigation { mode = Navigation.Mode.None };
            bg.canvasRenderer.SetColor(Color.white);   // undo the tint AddComponent applied before the transition was None
            UiCursor.Hint(list.gameObject, UiCursorKind.Arrow, UiCursorKind.Arrow);   // the rows and the scrollbar keep their hand

            // The viewport (mask + hit image + scroll rect) and the content.
            Image hit = UiKit.Img(list, "Viewport", null, new Color(1f, 1f, 1f, 0f), true);
            hit.canvasRenderer.cullTransparentMesh = false;
            viewport = hit.rectTransform;
            UiKit.Stretch(viewport);
            viewport.offsetMin = new Vector2(Padding, Padding);
            viewport.offsetMax = new Vector2(-(Padding * 0.5f + ScrollbarWidth), -Padding);
            hit.gameObject.AddComponent<RectMask2D>();
            content = UiKit.Rect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, RowHeight);
            scroll = hit.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.1f;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = WheelSensitivity;

            // The scrollbar: a wide transparent hit area, a thin track, a thin grip.
            Image barHit = UiKit.Img(list, "Scrollbar", null, new Color(1f, 1f, 1f, 0f), true);
            barHit.canvasRenderer.cullTransparentMesh = false;
            RectTransform bar = barHit.rectTransform;
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.sizeDelta = new Vector2(ScrollbarWidth, -2f * Padding);
            bar.anchoredPosition = new Vector2(-Padding * 0.5f, 0f);
            Image track = UiKit.Rounded(bar, "Track", UiKit.WithAlpha(UiKit.Light, 0.12f), ScrollbarVisual * 0.5f);
            track.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            track.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            track.rectTransform.sizeDelta = new Vector2(ScrollbarVisual, 0f);
            RectTransform sliding = UiKit.Rect("Sliding area", bar);
            UiKit.Stretch(sliding);
            Image handleHit = UiKit.Img(sliding, "Handle", null, new Color(1f, 1f, 1f, 0f), true);
            handleHit.canvasRenderer.cullTransparentMesh = false;
            RectTransform handle = handleHit.rectTransform;
            UiKit.Stretch(handle);
            Image grip = UiKit.Rounded(handle, "Grip", UiKit.WithAlpha(UiKit.Light, 0.7f), ScrollbarVisual * 0.5f);
            grip.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            grip.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            grip.rectTransform.sizeDelta = new Vector2(ScrollbarVisual, 0f);
            scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = grip;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock cb = scrollbar.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.85f, 1f);
            cb.selectedColor = Color.white;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            scrollbar.colors = cb;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            overlay.SetActive(false);
        }

        /// <summary>The choices of the list in order: Random, Classic, then the pictures (GroundPictures.MenuOrder).</summary>
        public static List<string> Choices()
        {
            var all = new List<string> { GroundPictures.Random, GroundPictures.Classic };
            foreach (GroundPictures.Entry e in GroundPictures.MenuOrder) all.Add(e.File);
            return all;
        }

        public bool IsOpen => overlay.activeSelf;

        /// <summary>Rows of the list (tests).</summary>
        public int Count => count;

        /// <summary>The highlighted row (the current choice), -1 when the current choice is not in the list.</summary>
        public int SelectedIndex => selected;

        public string ChoiceAt(int i) => rows[i].Choice;
        public string LabelAt(int i) => rows[i].Label.text;
        public Button RowButton(int i) => rows[i].Button;
        public Color RowFaceColor(int i) => rows[i].Face.color;
        public Button Backdrop => backdropButton;
        public ScrollRect Scroll => scroll;
        public Scrollbar Scrollbar => scrollbar;
        public RectTransform List => list;
        public RectTransform Viewport => viewport;
        public RectTransform Content => content;

        /// <summary>True when row i lies wholly inside the viewport at the current scroll position.</summary>
        public bool RowVisible(int i)
        {
            if (i < 0 || i >= count) return false;
            float top = content.anchoredPosition.y, bottom = top + viewport.rect.height;
            return i * RowHeight >= top - 0.5f && (i + 1) * RowHeight <= bottom + 0.5f;
        }

        /// <summary>Opens the list for the button 'anchor' (scaled like the panel by panelScale), the current choice highlighted.</summary>
        public void Open(RectTransform anchor, float panelScale, string current)
        {
            this.anchor = anchor;
            scale = panelScale > 0f ? panelScale : 1f;
            overlay.SetActive(true);
            overlay.transform.SetAsLastSibling();
            Fill(current);
            Place();
            ScrollToSelected();
            UiKit.Deselect();
        }

        /// <summary>Closes without picking anything.</summary>
        public void Close()
        {
            if (overlay.activeSelf) overlay.SetActive(false);
            scroll.StopMovement();
            UiKit.Deselect();
        }

        /// <summary>The language changed: the labels and the order of the pictures follow (only while open; Open refills anyway).</summary>
        public void Relabel(string current)
        {
            if (!IsOpen) return;
            Fill(current);
            ScrollToSelected();
        }

        /// <summary>Every frame of the Options: follows the panel's scale and the safe area.</summary>
        public void Tick(float panelScale)
        {
            if (!IsOpen) return;
            if (panelScale > 0f) scale = panelScale;
            Place();
        }

        // ------------------------------------------------------------------------------------------------------------

        private void Fill(string current)
        {
            choices.Clear();
            choices.AddRange(Choices());
            count = choices.Count;
            current = GroundPictures.Canonical(current);
            selected = choices.IndexOf(current);
            while (rows.Count < count) rows.Add(NewRow(rows.Count));
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                bool used = i < count;
                if (r.Button.gameObject.activeSelf != used) r.Button.gameObject.SetActive(used);
                if (!used) continue;
                r.Choice = choices[i];
                r.Label.text = GroundPictures.Label(choices[i]);
                bool sel = i == selected;
                r.Face.color = sel ? UiKit.Light : RowColor;
                r.Label.color = sel ? UiKit.Navy : UiKit.Light;
            }
            content.sizeDelta = new Vector2(0f, count * RowHeight);
        }

        private Row NewRow(int index)
        {
            var r = new Row();
            Button b = UiKit.Btn(content, "Ground choice " + index, new Vector2(ListWidth, RowHeight - RowGap), RowColor, 28f, 40, UiKit.Light,
                                 () => Pick(index), out Text label);
            RectTransform rt = (RectTransform)b.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(-8f, RowHeight - RowGap);
            rt.anchoredPosition = new Vector2(0f, -index * RowHeight - RowGap * 0.5f);
            label.alignment = TextAnchor.MiddleLeft;
            label.rectTransform.offsetMin = new Vector2(32f, 0f);
            label.rectTransform.offsetMax = new Vector2(-20f, 0f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 26;
            label.resizeTextMaxSize = 40;
            r.Button = b;
            r.Face = (Image)b.targetGraphic;
            r.Label = label;
            return r;
        }

        private void Pick(int index)
        {
            if (index < 0 || index >= count) return;
            string choice = rows[index].Choice;
            Close();
            onPick?.Invoke(choice);
        }

        /// <summary>The list's height (unscaled units) for the rows and the room of the safe area.</summary>
        private float ListHeight(float room)
        {
            float wanted = Mathf.Min(count, MaxVisibleRows) * RowHeight + 2f * Padding;
            float fit = room / scale - 2f * ScreenMargin;
            float least = 3f * RowHeight + 2f * Padding;
            return Mathf.Max(least, Mathf.Min(wanted, fit));
        }

        private void Place()
        {
            // The safe area and the button in the backdrop's space (centre pivot: its centre is the origin).
            safe.GetWorldCorners(corners);
            Vector2 safeMin = overlayRect.InverseTransformPoint(corners[0]), safeMax = overlayRect.InverseTransformPoint(corners[2]);
            if (safeMax.y - safeMin.y < 1f)
            {
                safeMin = overlayRect.rect.min;
                safeMax = overlayRect.rect.max;
            }
            Vector2 lo = Vector2.zero, hi = Vector2.zero;
            if (anchor != null)
            {
                anchor.GetWorldCorners(corners);
                lo = overlayRect.InverseTransformPoint(corners[0]);
                hi = overlayRect.InverseTransformPoint(corners[2]);
            }
            float h = ListHeight(safeMax.y - safeMin.y);
            float sh = h * scale, sw = ListWidth * scale;
            list.sizeDelta = new Vector2(ListWidth, h);
            list.localScale = new Vector3(scale, scale, 1f);

            float bottomLimit = safeMin.y + ScreenMargin, topLimit = safeMax.y - ScreenMargin;
            float top;
            if (lo.y - Gap - sh >= bottomLimit) top = lo.y - Gap;                // under the button
            else if (hi.y + Gap + sh <= topLimit) top = hi.y + Gap + sh;         // above it
            else top = Mathf.Clamp(0.5f * (lo.y + hi.y) + 0.5f * sh, bottomLimit + sh, topLimit);
            float x = 0.5f * (lo.x + hi.x);
            float xMin = safeMin.x + ScreenMargin + 0.5f * sw, xMax = safeMax.x - ScreenMargin - 0.5f * sw;
            x = xMin <= xMax ? Mathf.Clamp(x, xMin, xMax) : 0.5f * (safeMin.x + safeMax.x);
            list.anchoredPosition = new Vector2(x, top);
        }

        /// <summary>The highlighted row in the middle of the view (clamped to the ends of the list).</summary>
        private void ScrollToSelected()
        {
            scroll.StopMovement();
            float view = Mathf.Max(RowHeight, list.sizeDelta.y - 2f * Padding);
            float most = Mathf.Max(0f, count * RowHeight - view);
            float y = selected >= 0 ? selected * RowHeight - 0.5f * (view - RowHeight) : 0f;
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, most));
        }
    }
}
