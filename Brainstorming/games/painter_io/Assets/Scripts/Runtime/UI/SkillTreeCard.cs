// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the card of a node, a modal over the tree. From top to
// bottom: the skill icon, its name, its branch and state; the demo video of the skill, played by the PowerDemoPlayer of
// the skills page exactly as its info button does (the block is left out for a skill without clip); the description
// ("power.<SkillId>.desc"); the values this node sets (SkillNode.Effects); a note for a shared skill (the field bonuses
// appear for everyone); why the node cannot be bought (prerequisites missing, or credits missing); Close and Buy (with
// the cost and the credit token, enabled only when SkillProgress.CanBuy). On an owned node the Buy button becomes a
// Refund button, with the credits the node gives back (the screen asks for a confirmation when other owned nodes need
// that node, SkillTreeRefundDialog).
//
// The blocks are stacked from their measured heights, so the card is as tall as its content, and the whole card is
// scaled down when the safe area is smaller (as the other dialogs of the game).
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace PainterIO.Runtime
{
    public sealed class SkillTreeCard
    {
        public const float Width = 900f;
        public const float Pad = 44f;
        public const float TextWidth = Width - 2f * Pad;
        public const float IconSize = 150f;
        public const float VideoWidth = 768f, VideoHeight = 432f;
        public const float RowHeight = 62f;
        public const float ButtonHeight = 104f;
        /// <summary>Resources folder of the demo clips of the skills page (PowerDemoPlayer loads "PowerDemos/&lt;id&gt;").</summary>
        public const string DemoFolder = "PowerDemos/";

        private sealed class ValueRow
        {
            public RectTransform Root;
            public Text Label, Value;
        }

        /// <summary>Face of a refund button (the card's, and the two confirmations of the screen).</summary>
        public static readonly Color RefundColor = new Color32(150, 52, 52, 255);

        private readonly Action<SkillNode> onBuy, onRefund;
        private readonly GameObject overlay;
        private readonly RectTransform dialog, iconHolder, valuesPanel;
        private readonly Text nameText, subtitle, description, sharedNote, reason, closeLabel, buyLabel, buyCost;
        private readonly Image videoBg;
        private readonly RawImage video;
        private readonly PowerDemoPlayer demo;
        private readonly Button buyButton;
        private readonly Image buyFace;
        private readonly RectTransform closeRect, buyRect;
        private readonly Graphic buyToken;
        private readonly List<ValueRow> rows = new List<ValueRow>();
        private readonly List<KeyValuePair<string, string>> lines = new List<KeyValuePair<string, string>>();
        private GameObject iconObject;
        private string iconSkill;
        private bool hasClip;
        private float appear = 1f;

        public SkillTreeCard(RectTransform safe, Action<SkillNode> onBuy, Action<SkillNode> onRefund)
        {
            this.onBuy = onBuy;
            this.onRefund = onRefund;

            // The backdrop captures every tap outside the card and closes it.
            Image backdrop = UiKit.FullScreen(safe, "Skill card backdrop", UiKit.WithAlpha(UiKit.Navy, 0.86f), true);
            backdrop.rectTransform.offsetMin = new Vector2(-4000f, -4000f);   // also over the bands outside the safe area
            backdrop.rectTransform.offsetMax = new Vector2(4000f, 4000f);
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.targetGraphic = backdrop;
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.navigation = new Navigation { mode = Navigation.Mode.None };
            UiKit.Wire(backdropButton, "Close skill card", Close);
            overlay = backdrop.gameObject;

            dialog = UiKit.Rect("Skill card", backdrop.transform);
            UiKit.Place(dialog, UiKit.Center, Vector2.zero, new Vector2(Width, 1000f));
            Image shadow = UiKit.Rounded(dialog, "Shadow", UiKit.WithAlpha(UiKit.Navy, 0.7f), 52f);
            UiKit.Stretch(shadow.rectTransform);
            shadow.rectTransform.offsetMin = new Vector2(-4f, -16f);
            shadow.rectTransform.offsetMax = new Vector2(4f, -6f);
            Image bg = UiKit.Rounded(dialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 48f, true);
            UiKit.Stretch(bg.rectTransform);
            // Taps on the card itself must not reach the backdrop.
            Button blocker = bg.gameObject.AddComponent<Button>();
            blocker.targetGraphic = bg;
            blocker.transition = Selectable.Transition.None;
            blocker.navigation = new Navigation { mode = Navigation.Mode.None };

            // Header: icon, name, branch and state.
            iconHolder = UiKit.Rect("Icon", dialog);
            float textLeft = Pad + IconSize + 28f;
            nameText = UiKit.Label(dialog, "Name", 58, UiKit.Light, TextAnchor.MiddleLeft, true, true);
            Fit(nameText, 32, 58);
            subtitle = UiKit.Label(dialog, "Subtitle", 34, UiKit.Light, TextAnchor.MiddleLeft, false);
            Fit(subtitle, 24, 34);
            HangLeft(nameText.rectTransform, textLeft, Width - textLeft - Pad, 86f);
            HangLeft(subtitle.rectTransform, textLeft, Width - textLeft - Pad, 48f);

            // The demo video, as the info button of the skills page shows it.
            videoBg = UiKit.Rounded(dialog, "Video background", UiKit.Navy, 24f);
            RectTransform videoRect = UiKit.Rect("Power demo", videoBg.transform);
            UiKit.Stretch(videoRect);
            videoRect.offsetMin = new Vector2(6f, 6f);
            videoRect.offsetMax = new Vector2(-6f, -6f);
            video = videoRect.gameObject.AddComponent<RawImage>();
            video.raycastTarget = false;
            video.color = new Color(1f, 1f, 1f, 0f);
            demo = PowerDemoPlayer.Attach(video);

            description = UiKit.Paragraph(dialog, "Description", 36, UiKit.Light, TextAnchor.MiddleCenter, TextWidth);

            Image panel = UiKit.Rounded(dialog, "Values", UiKit.WithAlpha(UiKit.Navy, 0.55f), 28f);
            valuesPanel = panel.rectTransform;

            sharedNote = UiKit.Paragraph(dialog, "Shared", 30, UiKit.WithAlpha(UiKit.Light, 0.82f), TextAnchor.MiddleCenter, TextWidth, false);
            reason = UiKit.Paragraph(dialog, "Reason", 32, UiKit.Saffron, TextAnchor.MiddleCenter, TextWidth, false);

            // Close (left) and Buy (right: label, credit token, cost).
            Button close = UiKit.Btn(dialog, "Close", new Vector2(320f, ButtonHeight), UiKit.NavyLight, 52f, 40, UiKit.Light, Close, out closeLabel);
            closeRect = (RectTransform)close.transform;
            buyButton = UiKit.Btn(dialog, "Buy", new Vector2(460f, ButtonHeight), UiKit.Saffron, 52f, 0, UiKit.Light, OnBuy, out _);
            buyRect = (RectTransform)buyButton.transform;
            buyFace = (Image)buyButton.targetGraphic;
            buyLabel = UiKit.Label(buyRect, "Label", 42, UiKit.Navy, TextAnchor.MiddleCenter, false);
            Fit(buyLabel, 26, 42);
            buyToken = SkillTreeArt.AddCredit(buyRect, "Token", 58f);
            buyCost = UiKit.Label(buyRect, "Cost", 46, UiKit.Navy, TextAnchor.MiddleLeft, false);

            overlay.SetActive(false);
        }

        /// <summary>The node shown, null when the card is closed.</summary>
        public SkillNode Node { get; private set; }

        public bool IsOpen => overlay != null && overlay.activeSelf;

        public void Open(SkillNode node)
        {
            if (node == null) return;
            Node = node;
            overlay.SetActive(true);
            overlay.transform.SetAsLastSibling();
            appear = 0f;

            // The clip is looked up here so a skill without video shows no empty box (and PowerDemoPlayer logs nothing).
            demo.Stop();
            hasClip = false;
            try
            {
                hasClip = Application.isPlaying && Resources.Load<VideoClip>(DemoFolder + node.Skill) != null;
            }
            catch (Exception)
            {
                hasClip = false;
            }
            videoBg.gameObject.SetActive(hasClip);
            video.color = new Color(1f, 1f, 1f, 0f);
            Refresh();
            if (hasClip) demo.Show(node.Skill);
            UiKit.Deselect();
        }

        public void Close()
        {
            if (demo != null) demo.Stop();
            if (overlay != null) overlay.SetActive(false);
            Node = null;
            UiKit.Deselect();
        }

        /// <summary>Rewrites the card from the node and from SkillProgress (language change, purchase, refund).</summary>
        public void Refresh()
        {
            closeLabel.text = Strings.Get("skilltree.close");
            SkillNode node = Node;
            if (node == null) return;
            Color branch = SkillTreeArt.BranchColor(node.Branch);
            SkillState state = SkillProgress.StateOf(node);
            bool canBuy = SkillProgress.CanBuy(node);

            BindIcon(node, branch);
            nameText.text = SkillTreeFormat.SkillName(node.Skill);
            subtitle.text = Strings.Format("skilltree.subtitle", SkillTreeFormat.BranchName(node.Branch), SkillTreeFormat.StateName(state));
            subtitle.color = state == SkillState.Locked ? UiKit.Lighten(SkillTreeArt.LockedColor, 0.3f) : UiKit.Lighten(branch, 0.2f);
            string text = SkillTreeFormat.SkillDescription(node.Skill);
            description.text = string.IsNullOrEmpty(text) ? " " : text;
            description.enabled = !string.IsNullOrEmpty(text);

            // Values of this node.
            SkillTreeFormat.EffectLines(node, lines);
            while (rows.Count < lines.Count) rows.Add(MakeRow(rows.Count));
            for (int k = 0; k < rows.Count; k++)
            {
                bool used = k < lines.Count;
                rows[k].Root.gameObject.SetActive(used);
                if (!used) continue;
                rows[k].Label.text = lines[k].Key;
                rows[k].Value.text = lines[k].Value;
                rows[k].Value.color = UiKit.Lighten(branch, 0.25f);
            }
            valuesPanel.gameObject.SetActive(lines.Count > 0);

            bool shared = SkillTree.IsShared(node.Skill);
            sharedNote.enabled = shared;
            sharedNote.text = shared ? Strings.Get("skilltree.shared") : " ";

            // Why the node cannot be bought.
            string why = null;
            if (state == SkillState.Owned) why = Strings.Get("skilltree.reason.owned");
            else if (state == SkillState.Locked) why = Strings.Format("skilltree.reason.locked", SkillTreeFormat.MissingPrerequisites(node));
            else if (!canBuy) why = Strings.Count("skilltree.reason.credits", Mathf.Max(1, node.Cost - SkillProgress.Credits));
            reason.enabled = why != null;
            reason.text = why ?? " ";
            reason.color = state == SkillState.Owned ? UiKit.Lighten(branch, 0.25f) : UiKit.Saffron;

            // The action button: Buy with the cost, or, on an owned node, Refund with the credits the node gives back.
            bool owned = state == SkillState.Owned;
            bool active = owned || canBuy;
            buyButton.interactable = active;
            buyFace.color = owned ? RefundColor : canBuy ? UiKit.Saffron : UiKit.NavyLight;
            Color ink = owned ? UiKit.Light : canBuy ? UiKit.Navy : UiKit.WithAlpha(UiKit.Light, 0.6f);
            buyLabel.color = ink;
            buyCost.color = ink;
            buyToken.color = buyToken is Image ? ink : new Color(1f, 1f, 1f, active ? 1f : 0.6f);
            buyLabel.text = Strings.Get(owned ? "skilltree.refund.label" : "skilltree.buy.label");
            buyCost.text = node.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture);
            UiKit.Place(buyLabel.rectTransform, UiKit.Center, new Vector2(-70f, 0f), new Vector2(270f, ButtonHeight));
            buyToken.rectTransform.anchoredPosition = new Vector2(104f, 0f);
            UiKit.Place(buyCost.rectTransform, UiKit.Center, new Vector2(184f, 1f), new Vector2(84f, ButtonHeight));
            Layout();
        }

        /// <summary>Fits the card in the safe area and fades the video in once its first frame is ready.</summary>
        public void Tick(float dt, Rect safeRect)
        {
            if (!IsOpen) return;
            float height = Mathf.Max(1f, dialog.sizeDelta.y);
            float fit = Mathf.Min(1f, Mathf.Max(0.01f, (safeRect.width - 40f) / Width), Mathf.Max(0.01f, (safeRect.height - 40f) / height));
            appear = Mathf.Min(1f, appear + dt / 0.18f);
            float ease = 1f - (1f - appear) * (1f - appear);
            float scale = fit * Mathf.Lerp(0.9f, 1f, ease);
            dialog.localScale = new Vector3(scale, scale, 1f);
            if (hasClip) video.color = new Color(1f, 1f, 1f, video.texture != null ? 1f : 0f);
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The action button (tests press it).</summary>
        public Button ActionButton => buyButton;

        private void OnBuy()
        {
            SkillNode node = Node;
            if (node == null) return;
            if (SkillProgress.StateOf(node) == SkillState.Owned) onRefund?.Invoke(node);
            else onBuy?.Invoke(node);
        }

        /// <summary>The icon of the card: the node's disc and ring, rebuilt only when the skill changes.</summary>
        private void BindIcon(SkillNode node, Color branch)
        {
            if (iconObject != null && iconSkill == node.Skill) return;
            if (iconObject != null) UnityEngine.Object.Destroy(iconObject);
            RectTransform holder = UiKit.Rect("Picture", iconHolder);
            UiKit.Stretch(holder);
            SkillTreeArt.AddSkillDisc(holder, node, SkillTreeArt.DiscDiameter(IconSize), branch, out _);
            SkillTreeArt.AddFrame(holder, IconSize, branch);
            iconObject = holder.gameObject;
            iconSkill = node.Skill;
        }

        private ValueRow MakeRow(int k)
        {
            var row = new ValueRow { Root = UiKit.Rect("Row" + k, valuesPanel) };
            row.Root.anchorMin = new Vector2(0f, 1f);
            row.Root.anchorMax = new Vector2(1f, 1f);
            row.Root.pivot = new Vector2(0.5f, 1f);
            row.Root.sizeDelta = new Vector2(0f, RowHeight);
            row.Root.anchoredPosition = new Vector2(0f, -(14f + k * RowHeight));
            row.Label = UiKit.Label(row.Root, "Label", 32, UiKit.WithAlpha(UiKit.Light, 0.86f), TextAnchor.MiddleLeft, false);
            Fit(row.Label, 22, 32);
            row.Label.rectTransform.anchorMin = new Vector2(0f, 0f);
            row.Label.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            row.Label.rectTransform.offsetMin = new Vector2(28f, 0f);
            row.Label.rectTransform.offsetMax = new Vector2(0f, 0f);
            row.Value = UiKit.Label(row.Root, "Value", 38, UiKit.Light, TextAnchor.MiddleRight, false);
            Fit(row.Value, 24, 38);
            row.Value.rectTransform.anchorMin = new Vector2(0.6f, 0f);
            row.Value.rectTransform.anchorMax = new Vector2(1f, 1f);
            row.Value.rectTransform.offsetMin = new Vector2(8f, 0f);
            row.Value.rectTransform.offsetMax = new Vector2(-28f, 0f);
            return row;
        }

        /// <summary>Stacks the blocks from the top of the card and sizes the card to them.</summary>
        private void Layout()
        {
            float y = Pad;

            // Header.
            UiKit.Place(iconHolder, UiKit.TopLeft, new Vector2(Pad + IconSize * 0.5f, -(y + IconSize * 0.5f)), new Vector2(IconSize, IconSize));
            SetTop(nameText.rectTransform, y + 12f);
            SetTop(subtitle.rectTransform, y + 12f + 86f);
            y += IconSize + 30f;

            if (hasClip)
            {
                UiKit.Place(videoBg.rectTransform, UiKit.TopCenter, new Vector2(0f, -(y + VideoHeight * 0.5f)), new Vector2(VideoWidth, VideoHeight));
                y += VideoHeight + 30f;
            }
            if (description.enabled) y = Stack(description, y, 26f);
            if (lines.Count > 0)
            {
                float h = 28f + lines.Count * RowHeight;
                UiKit.Place(valuesPanel, UiKit.TopCenter, new Vector2(0f, -(y + h * 0.5f)), new Vector2(TextWidth, h));
                y += h + 24f;
            }
            if (sharedNote.enabled) y = Stack(sharedNote, y, 20f);
            if (reason.enabled) y = Stack(reason, y, 20f);
            y += 10f;

            // Buttons.
            float by = -(y + ButtonHeight * 0.5f);
            UiKit.Place(closeRect, UiKit.TopCenter, new Vector2(-(Width * 0.5f - Pad - 160f), by), new Vector2(320f, ButtonHeight));
            UiKit.Place(buyRect, UiKit.TopCenter, new Vector2(Width * 0.5f - Pad - 230f, by), new Vector2(460f, ButtonHeight));
            y += ButtonHeight + Pad;
            dialog.sizeDelta = new Vector2(Width, y);
        }

        /// <summary>Places a paragraph at 'top' below the card's top edge, as tall as its wrapped text; returns the next top.</summary>
        internal static float Stack(Text paragraph, float top, float gap)
        {
            RectTransform rt = paragraph.rectTransform;
            rt.anchorMin = rt.anchorMax = UiKit.TopCenter;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(TextWidth, rt.sizeDelta.y);
            float h = paragraph.preferredHeight;
            float oneLine = paragraph.fontSize * 1.2f;
            if (float.IsNaN(h) || h < oneLine) h = oneLine;
            rt.sizeDelta = new Vector2(TextWidth, h + 8f);
            rt.anchoredPosition = new Vector2(0f, -(top + (h + 8f) * 0.5f));
            return top + h + 8f + gap;
        }

        /// <summary>A text hanging from the card's top left corner (its top edge is set by SetTop).</summary>
        private static void HangLeft(RectTransform rt, float left, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = UiKit.TopLeft;
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(left, 0f);
        }

        private static void SetTop(RectTransform rt, float top)
        {
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -top);
        }

        /// <summary>Text that shrinks to its box instead of spilling out of it.</summary>
        internal static void Fit(Text t, int minSize, int maxSize)
        {
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = maxSize;
        }
    }
}
