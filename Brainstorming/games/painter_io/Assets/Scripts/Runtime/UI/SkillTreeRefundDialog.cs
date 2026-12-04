// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the confirmation of the refund of ONE owned node, shown
// over its card when other owned nodes need that node (SkillProgress.RefundSet has more than one node). It lists every
// node that will be refunded, each with the credits it gives back (rule v2.13, SkillProgress.RefundCredits: one level of
// the node, every level of the nodes that need it), and offers Cancel (back to the card) and Refund with the total and the
// credit token. A tap outside the dialog cancels. The refund itself is done by the screen (its confirm callback), which
// also closes the card.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class SkillTreeRefundDialog
    {
        public const float Width = SkillTreeCard.Width;
        public const float Pad = SkillTreeCard.Pad;
        public const float TextWidth = SkillTreeCard.TextWidth;
        public const float RowHeight = 60f;
        public const float ButtonHeight = SkillTreeCard.ButtonHeight;
        private const float CancelWidth = 350f, ConfirmWidth = 430f;

        private sealed class Row
        {
            public RectTransform Root;
            public Text Label, Cost;
        }

        private readonly Action<SkillNode> onConfirm;
        private readonly GameObject overlay;
        private readonly RectTransform dialog, panel, cancelRect, confirmRect;
        private readonly Text title, warning, cancelLabel, confirmLabel, confirmCost;
        private readonly List<Row> rows = new List<Row>();
        private readonly List<SkillNode> nodes = new List<SkillNode>();

        public SkillTreeRefundDialog(RectTransform safe, Action<SkillNode> onConfirm)
        {
            this.onConfirm = onConfirm;

            Image backdrop = UiKit.FullScreen(safe, "Node refund backdrop", UiKit.WithAlpha(UiKit.Navy, 0.86f), true);
            backdrop.rectTransform.offsetMin = new Vector2(-4000f, -4000f);   // also over the bands outside the safe area
            backdrop.rectTransform.offsetMax = new Vector2(4000f, 4000f);
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            Untinted(backdropButton, backdrop);
            UiKit.Wire(backdropButton, "Cancel node refund", Close);
            overlay = backdrop.gameObject;

            dialog = UiKit.Rect("Node refund confirmation", backdrop.transform);
            UiKit.Place(dialog, UiKit.Center, Vector2.zero, new Vector2(Width, 700f));
            Image bg = UiKit.Rounded(dialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 48f, true);
            UiKit.Stretch(bg.rectTransform);
            // Taps on the dialog itself must not reach the backdrop.
            Untinted(bg.gameObject.AddComponent<Button>(), bg);

            title = UiKit.Label(dialog, "Title", 54, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            SkillTreeCard.Fit(title, 30, 54);
            warning = UiKit.Paragraph(dialog, "Warning", 34, UiKit.Light, TextAnchor.MiddleCenter, TextWidth);
            Image panelBg = UiKit.Rounded(dialog, "Nodes", UiKit.WithAlpha(UiKit.Navy, 0.55f), 28f);
            panel = panelBg.rectTransform;

            CancelButton = UiKit.Btn(dialog, "Cancel", new Vector2(CancelWidth, ButtonHeight), UiKit.NavyLight, 52f, 40, UiKit.Light, Close, out cancelLabel);
            cancelRect = (RectTransform)CancelButton.transform;
            ConfirmButton = UiKit.Btn(dialog, "Confirm", new Vector2(ConfirmWidth, ButtonHeight), SkillTreeCard.RefundColor, 52f, 0, UiKit.Light, OnConfirm, out _);
            confirmRect = (RectTransform)ConfirmButton.transform;
            confirmLabel = UiKit.Label(confirmRect, "Label", 40, UiKit.Light, TextAnchor.MiddleCenter, false);
            SkillTreeCard.Fit(confirmLabel, 26, 40);
            UiKit.Place(confirmLabel.rectTransform, UiKit.Center, new Vector2(-72f, 0f), new Vector2(240f, ButtonHeight));
            Graphic token = SkillTreeArt.AddCredit(confirmRect, "Token", 58f);
            token.rectTransform.anchoredPosition = new Vector2(88f, 0f);
            if (token is Image) token.color = UiKit.Light;
            confirmCost = UiKit.Label(confirmRect, "Cost", 46, UiKit.Light, TextAnchor.MiddleLeft, false);
            UiKit.Place(confirmCost.rectTransform, UiKit.Center, new Vector2(168f, 1f), new Vector2(84f, ButtonHeight));

            overlay.SetActive(false);
        }

        /// <summary>The node whose refund is asked, null when the dialog is closed.</summary>
        public SkillNode Node { get; private set; }

        /// <summary>Every node listed: the node itself first, then the owned nodes that need it.</summary>
        public IReadOnlyList<SkillNode> Nodes => nodes;

        /// <summary>The credits the refund gives back (the number on the Refund button).</summary>
        public int Total { get; private set; }

        public bool IsOpen => overlay != null && overlay.activeSelf;

        /// <summary>The two buttons (tests press them).</summary>
        public Button ConfirmButton { get; }
        public Button CancelButton { get; }

        /// <summary>Opens the dialog for that node and the set its refund takes with it (SkillProgress.RefundSet).</summary>
        public void Open(SkillNode node, IReadOnlyList<SkillNode> set)
        {
            if (node == null || set == null || set.Count == 0) return;
            Node = node;
            nodes.Clear();
            Total = 0;
            for (int k = 0; k < set.Count; k++)
            {
                nodes.Add(set[k]);
                Total += SkillProgress.RefundCredits(set[k], node);   // rule v2.13: one level of the node, every level of the others
            }
            overlay.SetActive(true);
            overlay.transform.SetAsLastSibling();   // over the card
            Refresh();
            UiKit.Deselect();
        }

        public void Close()
        {
            if (overlay != null) overlay.SetActive(false);
            Node = null;
            UiKit.Deselect();
        }

        /// <summary>Rewrites the dialog (opening, language change).</summary>
        public void Refresh()
        {
            cancelLabel.text = Strings.Get("skilltree.refund.cancel");
            confirmLabel.text = Strings.Get("skilltree.refund.label");
            if (Node == null) return;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            title.text = Strings.Format("skilltree.refundnode.title", SkillTreeFormat.NodeLabel(Node));
            warning.text = Strings.Get("skilltree.refundnode.warning");
            confirmCost.text = Total.ToString(culture);
            while (rows.Count < nodes.Count) rows.Add(MakeRow(rows.Count));
            for (int k = 0; k < rows.Count; k++)
            {
                bool used = k < nodes.Count;
                rows[k].Root.gameObject.SetActive(used);
                if (!used) continue;
                rows[k].Label.text = SkillTreeFormat.NodeLabel(nodes[k]);
                rows[k].Label.color = UiKit.Lighten(SkillTreeArt.BranchColor(nodes[k].Branch), 0.25f);
                rows[k].Cost.text = SkillProgress.RefundCredits(nodes[k], Node).ToString(culture);
            }
            Layout();
        }

        /// <summary>Fits the dialog in the safe area.</summary>
        public void Tick(Rect safeRect)
        {
            if (!IsOpen) return;
            float height = Mathf.Max(1f, dialog.sizeDelta.y);
            float fit = Mathf.Min(1f, Mathf.Max(0.01f, (safeRect.width - 40f) / Width), Mathf.Max(0.01f, (safeRect.height - 40f) / height));
            dialog.localScale = new Vector3(fit, fit, 1f);
        }

        /// <summary>
        /// A button that never tints the graphic beside it. A Button takes that graphic as its target when it is added
        /// (Selectable.Awake) and, added while the screen is hidden (its canvas group is not interactable), tints it at
        /// once with the default disabled color, half transparent; with the transition then set to None that tint would
        /// stay for good, and the card under this dialog would show through it.
        /// </summary>
        private static void Untinted(Button button, Graphic graphic)
        {
            button.transition = Selectable.Transition.None;
            button.targetGraphic = null;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            graphic.canvasRenderer.SetColor(Color.white);
        }

        private void OnConfirm()
        {
            SkillNode node = Node;
            if (node != null) onConfirm?.Invoke(node);
        }

        private Row MakeRow(int k)
        {
            var row = new Row { Root = UiKit.Rect("Row" + k, panel) };
            row.Root.anchorMin = new Vector2(0f, 1f);
            row.Root.anchorMax = new Vector2(1f, 1f);
            row.Root.pivot = new Vector2(0.5f, 1f);
            row.Root.sizeDelta = new Vector2(0f, RowHeight);
            row.Root.anchoredPosition = new Vector2(0f, -(14f + k * RowHeight));
            row.Label = UiKit.Label(row.Root, "Label", 34, UiKit.Light, TextAnchor.MiddleLeft, false);
            SkillTreeCard.Fit(row.Label, 22, 34);
            row.Label.rectTransform.anchorMin = new Vector2(0f, 0f);
            row.Label.rectTransform.anchorMax = new Vector2(0.76f, 1f);
            row.Label.rectTransform.offsetMin = new Vector2(28f, 0f);
            row.Label.rectTransform.offsetMax = new Vector2(0f, 0f);
            row.Cost = UiKit.Label(row.Root, "Cost", 38, UiKit.Light, TextAnchor.MiddleRight, false);
            row.Cost.rectTransform.anchorMin = new Vector2(0.76f, 0f);
            row.Cost.rectTransform.anchorMax = new Vector2(1f, 1f);
            row.Cost.rectTransform.offsetMin = new Vector2(0f, 0f);
            row.Cost.rectTransform.offsetMax = new Vector2(-84f, 0f);
            Graphic token = SkillTreeArt.AddCredit(row.Root, "Token", 44f);
            UiKit.Place(token.rectTransform, new Vector2(1f, 0.5f), new Vector2(-50f, 0f), new Vector2(44f, 44f));
            return row;
        }

        /// <summary>Stacks the blocks from the top of the dialog and sizes the dialog to them.</summary>
        private void Layout()
        {
            float y = Pad;
            UiKit.Place(title.rectTransform, UiKit.TopCenter, new Vector2(0f, -(y + 50f)), new Vector2(TextWidth, 100f));
            y += 100f + 12f;
            y = SkillTreeCard.Stack(warning, y, 22f);
            float h = 28f + nodes.Count * RowHeight;
            UiKit.Place(panel, UiKit.TopCenter, new Vector2(0f, -(y + h * 0.5f)), new Vector2(TextWidth, h));
            y += h + 32f;
            float by = -(y + ButtonHeight * 0.5f);
            UiKit.Place(cancelRect, UiKit.TopCenter, new Vector2(-(Width * 0.5f - Pad - CancelWidth * 0.5f), by), new Vector2(CancelWidth, ButtonHeight));
            UiKit.Place(confirmRect, UiKit.TopCenter, new Vector2(Width * 0.5f - Pad - ConfirmWidth * 0.5f, by), new Vector2(ConfirmWidth, ButtonHeight));
            y += ButtonHeight + Pad;
            dialog.sizeDelta = new Vector2(Width, y);
        }
    }
}
