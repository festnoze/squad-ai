// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the card of a node, a modal over the tree. From top to
// bottom: the node's picture (the picture of its level), its name, its branch and its state or level; the demo video of
// the skill, played by the PowerDemoPlayer of the skills page exactly as its info button does (the block is left out for a
// skill without clip); the description; the values; a note for a shared skill (the field bonuses appear for everyone); why
// the node cannot be bought (prerequisites missing, credits missing, safety stop reached); the buttons.
//
// Rule v2.13 (evolving skills, EVOLVING_SKILLS section 7):
// - EVOLVING node: its picture wears the crown of the tree's node (design B5, SkillTreeCrown, lit like it). The
//   subtitle reads "Mobilité · Niveau 2" once bought (its state before). A panel shows the line
//   "current value -> next value" of the node's shown value (SkillTreeFormat.ShownValue by its SkillValueKind: "×1,4"
//   then a drawn arrow then "×1,6"; the next value alone at level 0 when there is no value yet, "×4" for the spark), under
//   the label of that value; at the safety stop the current value alone and a "MAX" pill. The other values of the node
//   follow in rows. Buttons: a main button "Acheter" at level 0, "Améliorer" afterwards, with the cost of one level and
//   the credit token (hidden at the safety stop, the disabled look while it cannot be bought), then Close and, from level
//   1, a SEPARATE Refund button that gives one level back (with the credits it returns; the screen asks for a
//   confirmation when that takes other nodes with it, SkillTreeRefundDialog). The card stays open after a level bought or
//   refunded, so the line moves under the player's eyes.
// - UNIQUE node: as before: the values in rows, Close and one action button, Buy while it is not owned, Refund once owned.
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
        /// <summary>Rule v2.13: the panel of the line "current -> next": its height, the font of its label and of its values, the arrow.</summary>
        public const float ProgressHeight = 156f, ArrowWidth = 76f, ArrowGap = 22f;
        public const int ProgressLabelSize = 30, ProgressValueSize = 62;
        /// <summary>Rule v2.13: the buttons of an evolving node: the main one (Buy / Upgrade) and the row under it (Close, Refund).</summary>
        public const float MainWidth = 560f, RowButtonWidth = 380f, RowGap = 22f;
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
        private readonly RectTransform dialog, iconHolder, valuesPanel, progressPanel;
        private readonly Text nameText, subtitle, description, sharedNote, reason, closeLabel, buyLabel, buyCost;
        private readonly Text progressLabel, currentText, nextText, maxText, refundLabel, refundCost;
        private readonly Image videoBg, arrow, maxPill;
        private readonly RawImage video;
        private readonly PowerDemoPlayer demo;
        private readonly Button buyButton, refundButton;
        private readonly Image buyFace;
        private readonly RectTransform closeRect, buyRect, refundRect;
        private readonly Graphic buyToken;
        private readonly List<ValueRow> rows = new List<ValueRow>();
        private readonly List<KeyValuePair<string, string>> lines = new List<KeyValuePair<string, string>>();
        private GameObject iconObject;
        private Graphic iconGraphic;
        private SkillTreeCrown iconCrown;
        private string iconKey;
        private bool hasClip, evolving, showProgress, showBuy, showRefund;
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

            // Header: icon, name, branch and state (or level).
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

            // Rule v2.13: the line "current -> next" of an evolving node, in a panel of its own.
            Image progress = UiKit.Rounded(dialog, "Progress", UiKit.WithAlpha(UiKit.Navy, 0.7f), 28f);
            progressPanel = progress.rectTransform;
            progressLabel = UiKit.Label(progressPanel, "Label", ProgressLabelSize, UiKit.WithAlpha(UiKit.Light, 0.86f), TextAnchor.MiddleCenter, false);
            Fit(progressLabel, 22, ProgressLabelSize);
            UiKit.Place(progressLabel.rectTransform, UiKit.TopCenter, new Vector2(0f, -32f), new Vector2(TextWidth - 40f, 44f));
            currentText = UiKit.Label(progressPanel, "Current", ProgressValueSize, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            nextText = UiKit.Label(progressPanel, "Next", ProgressValueSize, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            arrow = UiKit.Img(progressPanel, "Arrow", SkillTreeArt.ArrowSprite, UiKit.Light);
            maxPill = UiKit.Rounded(progressPanel, "Max", UiKit.Saffron, 32f);
            maxText = UiKit.Label(maxPill.transform, "Text", 44, UiKit.Navy, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch(maxText.rectTransform);

            Image panel = UiKit.Rounded(dialog, "Values", UiKit.WithAlpha(UiKit.Navy, 0.55f), 28f);
            valuesPanel = panel.rectTransform;

            sharedNote = UiKit.Paragraph(dialog, "Shared", 30, UiKit.WithAlpha(UiKit.Light, 0.82f), TextAnchor.MiddleCenter, TextWidth, false);
            reason = UiKit.Paragraph(dialog, "Reason", 32, UiKit.Saffron, TextAnchor.MiddleCenter, TextWidth, false);

            // Close, Buy (label, credit token, cost) and, rule v2.13, Refund one level (label, credit token, credits back).
            Button close = UiKit.Btn(dialog, "Close", new Vector2(320f, ButtonHeight), UiKit.NavyLight, 52f, 40, UiKit.Light, Close, out closeLabel);
            closeRect = (RectTransform)close.transform;
            buyButton = UiKit.Btn(dialog, "Buy", new Vector2(460f, ButtonHeight), UiKit.Saffron, 52f, 0, UiKit.Light, OnBuy, out _);
            buyRect = (RectTransform)buyButton.transform;
            buyFace = (Image)buyButton.targetGraphic;
            buyLabel = UiKit.Label(buyRect, "Label", 42, UiKit.Navy, TextAnchor.MiddleCenter, false);
            Fit(buyLabel, 26, 42);
            buyToken = SkillTreeArt.AddCredit(buyRect, "Token", 58f);
            buyCost = UiKit.Label(buyRect, "Cost", 46, UiKit.Navy, TextAnchor.MiddleLeft, false);
            refundButton = UiKit.Btn(dialog, "Refund level", new Vector2(RowButtonWidth, ButtonHeight), RefundColor, 52f, 0, UiKit.Light, OnRefundLevel, out _);
            refundRect = (RectTransform)refundButton.transform;
            refundLabel = UiKit.Label(refundRect, "Label", 36, UiKit.Light, TextAnchor.MiddleCenter, false);
            Fit(refundLabel, 22, 36);
            UiKit.Place(refundLabel.rectTransform, UiKit.Center, new Vector2(-50f, 0f), new Vector2(240f, ButtonHeight));
            Graphic refundToken = SkillTreeArt.AddCredit(refundRect, "Token", 48f);
            refundToken.rectTransform.anchoredPosition = new Vector2(98f, 0f);
            if (refundToken is Image) refundToken.color = UiKit.Light;
            refundCost = UiKit.Label(refundRect, "Cost", 40, UiKit.Light, TextAnchor.MiddleLeft, false);
            UiKit.Place(refundCost.rectTransform, UiKit.Center, new Vector2(160f, 1f), new Vector2(64f, ButtonHeight));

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
            int level = SkillProgress.LevelOf(node);
            bool atStop = node.IsEvolving && node.IsAtStop(level);
            evolving = node.IsEvolving;

            BindIcon(node, level, branch);
            nameText.text = SkillTreeFormat.NodeName(node);
            string standing = evolving && state == SkillState.Owned ? SkillTreeFormat.LevelText(level) : SkillTreeFormat.StateName(state);
            subtitle.text = Strings.Format("skilltree.subtitle", SkillTreeFormat.BranchName(node.Branch), standing);
            subtitle.color = state == SkillState.Locked ? UiKit.Lighten(SkillTreeArt.LockedColor, 0.3f) : UiKit.Lighten(branch, 0.2f);
            string text = SkillTreeFormat.NodeDescription(node);
            description.text = string.IsNullOrEmpty(text) ? " " : text;
            description.enabled = !string.IsNullOrEmpty(text);

            // Rule v2.13: the line "current -> next" of an evolving node (its first value), the other values in rows.
            showProgress = evolving && node.ShownKind != SkillValueKind.None;
            if (showProgress) BindProgress(node, level, atStop, branch);
            progressPanel.gameObject.SetActive(showProgress);
            SkillTreeFormat.EffectLines(node, Math.Max(1, level), lines);
            if (showProgress && lines.Count > 0) lines.RemoveAt(0);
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

            // Why the node cannot be bought (an owned evolving node under its stop can be bought again).
            string why = null;
            if (canBuy) { }
            else if (atStop) why = Strings.Get("skilltree.reason.max");
            else if (state == SkillState.Locked) why = Strings.Format("skilltree.reason.locked", SkillTreeFormat.MissingPrerequisites(node));
            else if (state == SkillState.Owned && !evolving) why = Strings.Get("skilltree.reason.owned");
            else why = Strings.Count("skilltree.reason.credits", Mathf.Max(1, node.Cost - SkillProgress.Credits));
            reason.enabled = why != null;
            reason.text = why ?? " ";
            reason.color = state == SkillState.Owned && (atStop || !evolving) ? UiKit.Lighten(branch, 0.25f) : UiKit.Saffron;

            // The buttons. Evolving: Buy / Upgrade (hidden at the stop), Close, Refund one level from level 1. Unique: Close
            // and one action button, Buy while it is not owned, Refund once owned.
            bool refundsHere = !evolving && state == SkillState.Owned;
            showBuy = !atStop;
            showRefund = evolving && level >= 1;
            buyButton.gameObject.SetActive(showBuy);
            refundButton.gameObject.SetActive(showRefund);
            bool active = refundsHere || canBuy;
            buyButton.interactable = active;
            buyFace.color = refundsHere ? RefundColor : canBuy ? UiKit.Saffron : UiKit.NavyLight;
            Color ink = refundsHere ? UiKit.Light : canBuy ? UiKit.Navy : UiKit.WithAlpha(UiKit.Light, 0.6f);
            buyLabel.color = ink;
            buyCost.color = ink;
            buyToken.color = buyToken is Image ? ink : new Color(1f, 1f, 1f, active ? 1f : 0.6f);
            buyLabel.text = Strings.Get(refundsHere ? "skilltree.refund.label" : evolving && level >= 1 ? "skilltree.upgrade.label" : "skilltree.buy.label");
            buyCost.text = node.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture);
            float buyWidth = evolving ? MainWidth : 460f;
            UiKit.Place(buyLabel.rectTransform, UiKit.Center, new Vector2(-70f, 0f), new Vector2(buyWidth - 190f, ButtonHeight));
            buyToken.rectTransform.anchoredPosition = new Vector2(buyWidth * 0.5f - 126f, 0f);
            UiKit.Place(buyCost.rectTransform, UiKit.Center, new Vector2(buyWidth * 0.5f - 46f, 1f), new Vector2(84f, ButtonHeight));
            refundLabel.text = Strings.Get("skilltree.refund.label");
            refundCost.text = SkillProgress.RefundValue(node).ToString(System.Globalization.CultureInfo.InvariantCulture);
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

        /// <summary>The main button: Buy / Upgrade (one more level), or Refund on an owned unique node (tests press it).</summary>
        public Button ActionButton => buyButton;

        /// <summary>Rule v2.13: the separate button that refunds one level of an evolving node of level 1 or more (tests press it).</summary>
        public Button RefundButton => refundButton;

        /// <summary>True while the main button shows (not at the safety stop), and while the Refund one level button shows.</summary>
        public bool ActionShown => IsOpen && showBuy;
        public bool RefundShown => IsOpen && showRefund;

        /// <summary>The texts shown now (tests): the main button's label, the subtitle ("Mobilité · Niveau 2"), the name.</summary>
        public string ActionLabel => buyLabel.text;
        public string Subtitle => subtitle.text;
        public string Title => nameText.text;

        /// <summary>
        /// Rule v2.13, the line of an evolving node as shown (tests): the current value (null when there is none yet), the
        /// next one (null at the safety stop), whether "MAX" shows, and both in one text as SkillTreeFormat.Progress
        /// writes it. Null on a unique node.
        /// </summary>
        public string CurrentValue => showProgress && currentText.gameObject.activeSelf ? currentText.text : null;
        public string NextValue => showProgress && nextText.gameObject.activeSelf ? nextText.text : null;
        public bool MaxShown => showProgress && maxPill.gameObject.activeSelf;
        public string ProgressText => showProgress && Node != null ? SkillTreeFormat.Progress(Node, SkillProgress.LevelOf(Node)) : null;

        /// <summary>The texture of the card's picture (the picture of the node's level), null for a drawn icon (tests).</summary>
        public Texture IconTexture => iconGraphic is RawImage raw ? raw.texture : null;

        private void OnBuy()
        {
            SkillNode node = Node;
            if (node == null) return;
            if (SkillProgress.CanBuy(node)) onBuy?.Invoke(node);
            else if (!node.IsEvolving && SkillProgress.StateOf(node) == SkillState.Owned) onRefund?.Invoke(node);
        }

        private void OnRefundLevel()
        {
            SkillNode node = Node;
            if (node != null && SkillProgress.LevelOf(node) >= 1) onRefund?.Invoke(node);
        }

        /// <summary>
        /// The icon of the card: the node's disc and ring, built when the node changes; a new level of the same node only
        /// swaps the texture (the picture of its level).
        /// </summary>
        private void BindIcon(SkillNode node, int level, Color branch)
        {
            if (iconObject != null && iconKey == node.Id)
            {
                Texture2D texture = SkillTreeArt.NodeIcon(node, level);
                if (iconGraphic is RawImage raw && texture != null) raw.texture = texture;
                if (iconCrown != null) iconCrown.SetLit(SkillTreeCrown.LitFor(node, level));
                return;
            }
            if (iconObject != null) UnityEngine.Object.Destroy(iconObject);
            RectTransform holder = UiKit.Rect("Picture", iconHolder);
            UiKit.Stretch(holder);
            iconCrown = null;
            if (node.IsEvolving)
            {
                // Design B5: the card's picture of an evolving node wears its crown too, lit like the node's.
                RectTransform crownRect = UiKit.Rect("Crown", holder);
                float reach = 2f * SkillTreeCrown.GlowOuterRadius(IconSize * 0.5f);
                UiKit.Place(crownRect, UiKit.Center, Vector2.zero, new Vector2(reach, reach));
                iconCrown = crownRect.gameObject.AddComponent<SkillTreeCrown>();
                iconCrown.raycastTarget = false;
                iconCrown.NodeRadius = IconSize * 0.5f;
                iconCrown.SetLit(SkillTreeCrown.LitFor(node, level));
            }
            SkillTreeArt.AddSkillDisc(holder, node, level, SkillTreeArt.DiscDiameter(IconSize), branch, out iconGraphic);
            SkillTreeArt.AddFrame(holder, IconSize, branch);
            iconObject = holder.gameObject;
            iconKey = node.Id;
        }

        /// <summary>Design B5: the crown of the card's picture (an evolving node), null for a unique node (tests).</summary>
        public SkillTreeCrown IconCrown => iconCrown;

        /// <summary>Rule v2.13: the label and the line "current -> next" (or the current value and "MAX") of an evolving node.</summary>
        private void BindProgress(SkillNode node, int level, bool atStop, Color branch)
        {
            string key = "skilltree.progress." + node.ShownParam;
            progressLabel.text = SkillTreeFormat.HasText(key) ? Strings.Get(key) : SkillTreeFormat.EffectLabel(new SkillEffect(node.ShownParam, 0.0));
            string current = SkillTreeFormat.ShownValue(node, level);
            string next = atStop ? null : SkillTreeFormat.ShownValue(node, level + 1);
            Color bright = UiKit.Lighten(branch, 0.25f);
            currentText.gameObject.SetActive(current != null);
            nextText.gameObject.SetActive(next != null);
            arrow.gameObject.SetActive(current != null && next != null);
            maxPill.gameObject.SetActive(atStop);
            currentText.text = current ?? " ";
            nextText.text = next ?? " ";
            maxText.text = Strings.Get("skilltree.max");
            // The current value in light ink, the next one in the branch's color: where the purchase takes the skill.
            currentText.color = next == null ? bright : UiKit.Light;
            nextText.color = bright;
            arrow.color = UiKit.WithAlpha(UiKit.Light, 0.75f);
            maxPill.color = UiKit.Lighten(branch, 0.35f);

            // Centred side by side: [current] [arrow] [next], or [current] [MAX].
            const float y = -100f;
            float wCurrent = current != null ? LineWidth(currentText) : 0f;
            float wNext = next != null ? LineWidth(nextText) : 0f;
            float wMax = atStop ? 150f : 0f;
            float total = wCurrent + wNext + wMax;
            if (current != null && next != null) total += ArrowWidth + 2f * ArrowGap;
            if (atStop && current != null) total += ArrowGap * 1.5f;
            float x = -total * 0.5f;
            if (current != null)
            {
                UiKit.Place(currentText.rectTransform, UiKit.TopCenter, new Vector2(x + wCurrent * 0.5f, y), new Vector2(wCurrent + 8f, 80f));
                x += wCurrent;
            }
            if (current != null && next != null)
            {
                UiKit.Place(arrow.rectTransform, UiKit.TopCenter, new Vector2(x + ArrowGap + ArrowWidth * 0.5f, y), new Vector2(ArrowWidth, ArrowWidth * 0.5f));
                x += ArrowWidth + 2f * ArrowGap;
            }
            if (next != null)
            {
                UiKit.Place(nextText.rectTransform, UiKit.TopCenter, new Vector2(x + wNext * 0.5f, y), new Vector2(wNext + 8f, 80f));
                x += wNext;
            }
            if (atStop)
            {
                if (current != null) x += ArrowGap * 1.5f;
                UiKit.Place(maxPill.rectTransform, UiKit.TopCenter, new Vector2(x + wMax * 0.5f, y), new Vector2(wMax, 64f));
            }
        }

        /// <summary>The width a one line text takes (its preferred width, a fallback from its length when the font cannot tell).</summary>
        private static float LineWidth(Text t)
        {
            float w = t.preferredWidth;
            if (float.IsNaN(w) || w <= 1f) w = t.fontSize * 0.6f * Mathf.Max(1, t.text.Length);
            return Mathf.Min(w, TextWidth * 0.42f);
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
            if (showProgress)
            {
                UiKit.Place(progressPanel, UiKit.TopCenter, new Vector2(0f, -(y + ProgressHeight * 0.5f)), new Vector2(TextWidth, ProgressHeight));
                y += ProgressHeight + 20f;
            }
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
            if (!evolving)
            {
                float by = -(y + ButtonHeight * 0.5f);
                UiKit.Place(closeRect, UiKit.TopCenter, new Vector2(-(Width * 0.5f - Pad - 160f), by), new Vector2(320f, ButtonHeight));
                UiKit.Place(buyRect, UiKit.TopCenter, new Vector2(Width * 0.5f - Pad - 230f, by), new Vector2(460f, ButtonHeight));
                y += ButtonHeight + Pad;
            }
            else
            {
                // Rule v2.13: the main button alone on its row, then Close and Refund one level.
                if (showBuy)
                {
                    UiKit.Place(buyRect, UiKit.TopCenter, new Vector2(0f, -(y + ButtonHeight * 0.5f)), new Vector2(MainWidth, ButtonHeight));
                    y += ButtonHeight + RowGap;
                }
                float by = -(y + ButtonHeight * 0.5f);
                float half = (RowButtonWidth + RowGap) * 0.5f;
                UiKit.Place(closeRect, UiKit.TopCenter, new Vector2(showRefund ? -half : 0f, by), new Vector2(RowButtonWidth, ButtonHeight));
                if (showRefund) UiKit.Place(refundRect, UiKit.TopCenter, new Vector2(half, by), new Vector2(RowButtonWidth, ButtonHeight));
                y += ButtonHeight + Pad;
            }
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
