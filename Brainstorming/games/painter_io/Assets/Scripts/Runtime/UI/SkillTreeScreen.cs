// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7), opened by UiRoot.OpenSkillTree: from the home screen
// button and after every counted victory on a country, before the country screen.
//
// A full, opaque screen over the dark background picture: a header (Back, the title, the credits available with the
// credit token, Refund with its confirmation), then the tree. The tree is the core emblem and one SkillTreeNodeView per
// SkillTree.Nodes entry, placed by SkillTreeLayout from the tree structure and the rectangle available (nothing here
// knows a node id, a cost or a prerequisite), with one connector from each node to each of its prerequisites (to the
// core for a node without any): bright when the node is owned (so both ends are), medium when it is available, faint
// when it is locked. A tap on a node, whatever its state, opens its card (SkillTreeCard), where it is bought.
//
// The tree is a real tree (designer request 2026-12-03: much more spread out, rounded, inspired by nature): a round
// crown of limbs around the core emblem, without a trunk (SkillTreeLayout, SkillTreeLimbs). Rule v2.13 (19 nodes, a
// portrait tree of 1264 x 1992 units): the screen opens zoomed out on the whole tree when it fits the tree area at
// OpeningMin or more (a 1080 x 1920 phone: 0.835), else at OpeningMin centred on the core (FitTree, OpeningScale); the
// player zooms in and drags. The view is reset whenever the tree area changes and each time the screen opens. On screens
// where the canvas scale makes a node physically too small to tap (a phone held in landscape), the whole tree is
// enlarged (TreeZoom).
//
// Rule v2.13 (evolving skills, EVOLVING_SKILLS section 7): the nodes show their level badge and the picture of their
// level (SkillTreeNodeView), the tooltip's second line reads "Niveau 2 · ×1,4 › ×1,6 · 3 crédits"
// (SkillTreeFormat.Detail), and the card of an evolving node stays open after a level bought or refunded at once.
//
// Pan and zoom (designer request 2026-12-03, SkillTreeGestures / SkillTreeView): one finger or the left or right mouse
// button drags the tree at every zoom, a pinch or the mouse wheel zooms it (toward the fingers' middle or the cursor),
// between the scale where the whole tree fits and a close-up; the pan is free as long as the tree's bounds still cover
// SkillTreeView.KeepShare of the view on each axis (no snap back). A tap or a left click on a node still opens its card. The header, the card, the tooltip and the popups are outside the tree's content: they never pan or zoom, and
// no gesture acts while a popup or the card is open.
//
// Everything is redrawn at once on SkillProgress.Changed (purchase, refund, campaign change).
//
// Rule v2.7 (docs/BONUS_LEVEL_PLAN.md section 9): the header's second row holds a counters block, the credits (the credit
// token, "12 crédits") and just under them the coin wallet (the spinning coin, "45 pièces"), then a CONVERTIR button that
// opens a modal popup with the bonus shop (BonusShopPanel: a credit or a start pack for coins) and a close button (also
// Escape / Android back; its backdrop takes every touch, so nothing reaches the tree). A credit bought there shows in the
// credits counter at once (SkillProgress forwards BonusLevelProgress.Changed); a pack waits in the stock for the next
// country round. The block fits in the header's existing height: the tree area is unchanged.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class SkillTreeScreen : UiScreen
    {
        /// <summary>Distance from the safe top to the top of the tree area (the header: two rows).</summary>
        public const float HeaderHeight = 240f;
        public const float BottomMargin = 16f;
        /// <summary>Displayed size of the core emblem (the character inside the ring).</summary>
        public const float CoreSize = 224f;
        /// <summary>
        /// Designer request of 2026-12-04: the medallion picture breathes between CoreArtScaleMin and CoreArtScaleMax times
        /// CoreSize (1.15 and 1.4; it was a fixed 1.5 with a breath of 5 %). It overflows its ring; the nodes and their
        /// labels are drawn over it.
        /// </summary>
        public const float CoreArtScaleMin = 1.15f, CoreArtScaleMax = 1.4f;
        /// <summary>The size of the medallion picture at the middle of a breath, in CoreSize (the size its rectangle is given).</summary>
        public const float CoreArtScale = 0.5f * (CoreArtScaleMin + CoreArtScaleMax);
        /// <summary>
        /// The medallion breathes (designer request of 2026-12-03, a zoom in and out "like a breath"): its picture grows and
        /// shrinks by BreathAmount around CoreArtScale (so from CoreArtScaleMin to CoreArtScaleMax), one breath every
        /// BreathSeconds, the inhale taking BreathInhale of it.
        /// </summary>
        public const float BreathAmount = (CoreArtScaleMax - CoreArtScaleMin) / (CoreArtScaleMax + CoreArtScaleMin);
        public const float BreathSeconds = 4.2f, BreathInhale = 0.42f;
        /// <summary>The ring around the core emblem: radius of the middle of its tube and half its width.</summary>
        public const float RingRadius = 122f, RingHalfWidth = 8f;
        /// <summary>Width of a connector along its middle part, by state, and how many times wider it is where it reaches a node.</summary>
        public const float LinkBright = 17f, LinkMedium = 15f, LinkFaint = 12f, LinkFlare = 1.7f;
        /// <summary>The rim of paint around a node: how far inside the node's edge its middle runs, and half its width.</summary>
        public const float RimInset = 2f, RimHalfWidth = 5f;
        /// <summary>Extra length hidden at the end of a connector that reaches its node from below (the cost label hangs there).</summary>
        public const float CostTrim = 16f;
        /// <summary>A tap area is enlarged up to this many inches when the canvas scale makes it smaller, at most MaxZoom times.</summary>
        public const float MinTapInches = 0.3f;
        public const float MaxZoom = 2.5f;
        /// <summary>
        /// The screen opens on as much of the tree as it can show (rule v2.13): at the scale where the whole tree fits the
        /// tree area, never above full size and never below OpeningMin times it (OpeningScale). Before rule v2.13 it opened
        /// on the first crown only (the 38 node tree could not fit).
        /// </summary>
        public const float OpeningMin = 0.8f;
        /// <summary>The background is drawn a little larger than the canvas, so it can be shifted under the core emblem.</summary>
        public const float BackgroundOverscan = 1.12f;
        /// <summary>
        /// The tooltip of a node (the name of its skill): shown once the pointer stayed this long on the node, its height,
        /// its gap above the node's ring and its fade time. It eases in (designer request of 2026-12-04): its opacity
        /// follows a smooth step of the fade, while it grows from TooltipStartScale to its size and rises TooltipRise
        /// units into place.
        /// </summary>
        public const float TooltipDelay = 0.5f, TooltipHeight = 104f, TooltipGap = 24f, TooltipFade = 0.24f;
        public const float TooltipStartScale = 0.88f, TooltipRise = 12f;
        /// <summary>
        /// The tooltip is a framed plaque (designer request of 2026-12-04): corner radius, width of its frame (the colour
        /// of the node's branch) and size of the pointer that sticks out toward the node. Under the name of the skill it
        /// shows the node's state and, while it is not owned, its price.
        /// </summary>
        public const float TooltipRadius = 22f, TooltipFrameWidth = 4f, TooltipPointerSize = 30f;
        /// <summary>
        /// Designer request of 2026-12-04: while the locked nodes are hidden, resting the pointer RevealDelay on a node for
        /// sale (or opening its card) shows the locked nodes that follow it in its branch; they stay while the pointer is on
        /// that node or on one of them, and RevealLinger after it left.
        /// </summary>
        public const float RevealDelay = 0.15f, RevealLinger = 0.45f;
        /// <summary>
        /// Rule v2.7: the counters block of the header's second row (credits over coins): its centre below the safe top,
        /// its size (it ends exactly at HeaderHeight), its icon size and the font size of its two lines.
        /// </summary>
        public const float CountersY = 186f;
        public static readonly Vector2 CountersSize = new Vector2(350f, 108f);
        public const float CounterIconSize = 42f;
        public const int CounterFontSize = 38;
        /// <summary>Rule v2.7: the CONVERTIR button (right of the counters block) and its coin.</summary>
        public static readonly Vector2 ConvertSize = new Vector2(300f, 88f);
        public const float ConvertIconSize = 44f;
        /// <summary>Rule v2.7: the shop popup: its width, the shop width inside it, and the close button.</summary>
        public const float ShopDialogWidth = 1000f;
        public const float ShopWidth = 920f;
        public static readonly Vector2 ShopCloseSize = new Vector2(380f, 104f);
        /// <summary>The button that shows or hides the locked nodes, in the first row of the header, right of the title.</summary>
        public static readonly Vector2 LockedButtonSize = new Vector2(200f, 88f);

        private sealed class Link
        {
            public SkillNode Child;
            public string ParentId;   // null: the ring of the core emblem
            public float Thickness;
            public float Glow, Gloss;
            public Color Color;
        }

        private readonly Text title, backLabel, creditsText, refundLabel, lockedLabel;
        private readonly RectTransform creditsPill;
        private readonly Button refundButton, lockedButton;
        private readonly RawImage background;
        private readonly RectTransform viewport, content, core, emblem;
        private readonly Image coreGlow;
        private readonly RawImage linkImage;
        private Texture2D linkTexture;
        private bool linksDirty = true;
        private System.Threading.Tasks.Task<SkillTreeLiquid.Picture> paintJob;
        private readonly List<SkillTreeCurve> curves = new List<SkillTreeCurve>();
        private readonly List<SkillTreeRim> rims = new List<SkillTreeRim>();
        private readonly Dictionary<SkillBranch, Vector2> trunks = new Dictionary<SkillBranch, Vector2>();
        private readonly SkillTreeGestures gestures;
        // The view (SkillTreeView): the content's scale and pan, the default scale of the layout, the zoom range, the
        // scale the wheel eases toward and its focus, and the speed of a fling.
        private float viewScale = 1f, targetScale = 1f, defaultScale = 1f, minScale = 1f, maxScale = SkillTreeView.CloseUpScale;
        private Vector2 pan, zoomFocus, flingVelocity;
        private readonly List<SkillTreeNodeView> nodes = new List<SkillTreeNodeView>();
        private readonly Dictionary<string, SkillTreeNodeView> nodeById = new Dictionary<string, SkillTreeNodeView>(StringComparer.Ordinal);
        private readonly List<Link> links = new List<Link>();
        private readonly SkillTreeCard card;
        private readonly SkillTreeRefundDialog nodeRefund;
        private readonly GameObject refundOverlay;
        private readonly RectTransform refundDialog;
        private readonly Text refundTitle, refundWarning, refundConfirmLabel, refundCancelLabel;
        private readonly RectTransform tooltip;
        private readonly CanvasGroup tooltipGroup;
        private readonly Text tooltipText, tooltipDetail;
        private readonly Image tooltipFrame, tooltipInner, tooltipPointerEdge;
        private readonly RectTransform tooltipPointer;
        // The locked nodes shown for a while: the rest of the branch of the node for sale under the pointer.
        private readonly HashSet<string> revealed = new HashSet<string>(StringComparer.Ordinal);
        private SkillNode revealAnchor;
        private float revealLinger;
        // Designer request of 2026-12-04: a node that appears waits for the picture that holds its connector (the limbs
        // show first, then the icons). Hiding is unchanged: the node goes at once, its connector with the next picture.
        private readonly HashSet<string> pendingAppear = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> paintingShown = new HashSet<string>(StringComparer.Ordinal);
        private SkillTreeNodeView hovered, tooltipNode;
        private float hoverTime, tooltipAlpha;
        private int tooltipLanguage = -1, tooltipStamp = -1;

        private SkillTreeLayoutResult layout;
        private Vector2 viewSeen = new Vector2(-1f, -1f);
        private Vector2 canvasSeen = new Vector2(-1f, -1f);
        private float zoomSeen = -1f;
        private bool stateDirty = true;
        private int creditsShown = -1;
        private float creditsPulse;
        private float clock;
        // Rule v2.7: the coin wallet, CONVERTIR and the shop popup.
        private readonly RectTransform walletPill;
        private readonly Text walletText, convertLabel;
        private readonly Button convertButton;
        private readonly GameObject shopOverlay;
        private readonly RectTransform shopDialog;
        private readonly Text shopTitle, shopCloseLabel;
        private readonly Button shopCloseButton;
        private readonly BonusShopPanel shop;
        private float shopDialogHeight;
        private int walletShown = -1;
        private float walletPulse;

        public SkillTreeScreen(UiRoot root) : base(root, "SkillTree", UiRoot.SkillTreeOrder)
        {
            // Opaque base (it also keeps every touch from reaching the screens behind), the picture and a shade under the header.
            Image baseFill = UiKit.FullScreen(CanvasRect, "Base", new Color32(0x08, 0x10, 0x2A, 0xFF), true);
            baseFill.rectTransform.SetAsFirstSibling();
            RectTransform bgRect = UiKit.Rect("Background", CanvasRect);
            UiKit.Stretch(bgRect);
            bgRect.SetSiblingIndex(1);
            background = bgRect.gameObject.AddComponent<RawImage>();
            background.raycastTarget = false;
            background.texture = SkillTreeArt.Background;
            background.enabled = background.texture != null;
            Image shade = UiKit.Img(CanvasRect, "TopShade", UiKit.GradientSprite, UiKit.WithAlpha(UiKit.Navy, 0.6f));
            shade.rectTransform.anchorMin = new Vector2(0f, 0.74f);
            shade.rectTransform.anchorMax = new Vector2(1f, 1f);
            shade.rectTransform.offsetMin = shade.rectTransform.offsetMax = Vector2.zero;
            shade.rectTransform.SetSiblingIndex(2);

            // Header, first row: Back and the title.
            Button back = UiKit.Btn(Safe, "Back", new Vector2(200f, 88f), UiKit.PanelNavy, 40f, 36, UiKit.Light, OnBack, out backLabel);
            UiKit.Place((RectTransform)back.transform, UiKit.TopLeft, new Vector2(24f + 100f, -80f), new Vector2(200f, 88f));
            title = UiKit.Label(Safe, "Title", 58, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            SkillTreeCard.Fit(title, 32, 58);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            title.rectTransform.offsetMin = new Vector2(240f, -135f);
            title.rectTransform.offsetMax = new Vector2(-240f, -25f);
            // Designer request 2026-12-03: show or hide the locked nodes (the mirror of Back, right of the title). Hidden,
            // only the owned nodes and the nodes that can be bought next show, with their connectors.
            lockedButton = UiKit.Btn(Safe, "Locked", LockedButtonSize, UiKit.PanelNavy, 40f, 26, UiKit.Light, ToggleLocked, out lockedLabel);
            UiKit.Place((RectTransform)lockedButton.transform, UiKit.TopRight, new Vector2(-(24f + LockedButtonSize.x * 0.5f), -80f), LockedButtonSize);
            SkillTreeCard.Fit(lockedLabel, 18, 26);
            lockedLabel.rectTransform.offsetMin = new Vector2(12f, 6f);
            lockedLabel.rectTransform.offsetMax = new Vector2(-12f, -6f);

            // Second row: the counters block (the credits available, always visible, and under them the coin wallet of
            // rule v2.7), CONVERTIR, and Refund. The two currencies keep their own icon and are named on screen
            // ("crédits", "pièces"), so they are never confused.
            Image counters = UiKit.Rounded(Safe, "Counters", UiKit.WithAlpha(UiKit.Navy, 0.82f), 30f);
            UiKit.Place(counters.rectTransform, UiKit.TopLeft, new Vector2(24f + CountersSize.x * 0.5f, -CountersY), CountersSize);
            float lineHeight = CountersSize.y * 0.5f;
            float textLeft = 18f + CounterIconSize + 14f;
            creditsPill = UiKit.Rect("Credits", counters.rectTransform);
            UiKit.Place(creditsPill, UiKit.TopCenter, new Vector2(0f, -lineHeight * 0.5f), new Vector2(CountersSize.x, lineHeight));
            Graphic token = SkillTreeArt.AddCredit(creditsPill, "Token", CounterIconSize);
            token.rectTransform.anchorMin = token.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            token.rectTransform.anchoredPosition = new Vector2(18f + CounterIconSize * 0.5f, 0f);
            creditsText = UiKit.Label(creditsPill, "Text", CounterFontSize, UiKit.Saffron, TextAnchor.MiddleLeft, false);
            SkillTreeCard.Fit(creditsText, 24, CounterFontSize);
            UiKit.Stretch(creditsText.rectTransform);
            creditsText.rectTransform.offsetMin = new Vector2(textLeft, 2f);
            creditsText.rectTransform.offsetMax = new Vector2(-14f, -2f);
            Image divider = UiKit.Img(counters.rectTransform, "Divider", null, UiKit.WithAlpha(UiKit.Light, 0.16f));
            UiKit.Place(divider.rectTransform, UiKit.Center, Vector2.zero, new Vector2(CountersSize.x - 36f, 2f));
            walletPill = UiKit.Rect("Wallet", counters.rectTransform);
            UiKit.Place(walletPill, UiKit.TopCenter, new Vector2(0f, -lineHeight * 1.5f), new Vector2(CountersSize.x, lineHeight));
            RectTransform coinHolder = UiKit.Rect("Coin", walletPill);
            UiKit.Place(coinHolder, new Vector2(0f, 0.5f), new Vector2(18f + CounterIconSize * 0.5f, 0f), new Vector2(CounterIconSize, CounterIconSize));
            AddCoin(coinHolder, CounterIconSize);
            walletText = UiKit.Label(walletPill, "Text", CounterFontSize, UiKit.Light, TextAnchor.MiddleLeft, false);
            SkillTreeCard.Fit(walletText, 24, CounterFontSize);
            UiKit.Stretch(walletText.rectTransform);
            walletText.rectTransform.offsetMin = new Vector2(textLeft, 2f);
            walletText.rectTransform.offsetMax = new Vector2(-14f, -2f);

            convertButton = UiKit.Btn(Safe, "Convert", ConvertSize, UiKit.Saffron, ConvertSize.y * 0.5f, 0, UiKit.Navy, OpenShop, out _);
            RectTransform convertRect = (RectTransform)convertButton.transform;
            UiKit.Place(convertRect, UiKit.TopLeft, new Vector2(24f + CountersSize.x + 18f + ConvertSize.x * 0.5f, -CountersY), ConvertSize);
            RectTransform convertCoin = UiKit.Rect("Coin", convertRect);
            UiKit.Place(convertCoin, new Vector2(0f, 0.5f), new Vector2(20f + ConvertIconSize * 0.5f, 0f), new Vector2(ConvertIconSize, ConvertIconSize));
            AddCoin(convertCoin, ConvertIconSize);
            convertLabel = UiKit.Label(convertRect, "Label", 36, UiKit.Navy, TextAnchor.MiddleCenter, false, true);
            SkillTreeCard.Fit(convertLabel, 24, 36);
            UiKit.Stretch(convertLabel.rectTransform);
            convertLabel.rectTransform.offsetMin = new Vector2(20f + ConvertIconSize + 6f, 4f);
            convertLabel.rectTransform.offsetMax = new Vector2(-16f, -4f);

            refundButton = UiKit.Btn(Safe, "Refund", new Vector2(330f, 84f), UiKit.NavyLight, 42f, 36, UiKit.Light, OpenRefund, out refundLabel);
            UiKit.Place((RectTransform)refundButton.transform, UiKit.TopRight, new Vector2(-(24f + 165f), -186f), new Vector2(330f, 84f));

            // The tree area: a transparent hit image (a drag that starts between two nodes still pans), a rect mask, the
            // content. The hit image is a Selectable without transition or navigation (every raycast target of the UI is
            // one), and carries the pan and zoom gestures (SkillTreeGestures), which also get the drags that start on a node.
            Image hit = UiKit.Img(Safe, "Viewport", null, new Color(1f, 1f, 1f, 0f), true);
            hit.canvasRenderer.cullTransparentMesh = false;
            viewport = hit.rectTransform;
            UiKit.Stretch(viewport);
            viewport.offsetMin = new Vector2(0f, BottomMargin);
            viewport.offsetMax = new Vector2(0f, -HeaderHeight);
            hit.gameObject.AddComponent<RectMask2D>();
            Selectable hitSelectable = hit.gameObject.AddComponent<Selectable>();
            hitSelectable.transition = Selectable.Transition.None;
            hitSelectable.targetGraphic = null;
            hitSelectable.navigation = new Navigation { mode = Navigation.Mode.None };
            hit.canvasRenderer.SetColor(Color.white);
            content = UiKit.Rect("Content", viewport);
            UiKit.Place(content, UiKit.Center, Vector2.zero, new Vector2(UiKit.RefWidth, UiKit.RefHeight - HeaderHeight));
            gestures = hit.gameObject.AddComponent<SkillTreeGestures>();
            gestures.Initialize(viewport, () => GesturesBlocked, PanBy, OnGestureZoom, OnTreeTap, OnFling);
            // Windows cursor (UiCursor): the open hand over the tree outside the nodes (a node is a Button: the pointing
            // hand), the closed hand while it is dragged. The hint sits on the tree area only: the header, the card, the
            // tooltip and the popups are outside it.
            UiCursorHint cursorHint = hit.gameObject.AddComponent<UiCursorHint>();
            cursorHint.Kind = UiCursorKind.Pan;
            cursorHint.PressedKind = UiCursorKind.PanGrab;

            // The glow of the core first, then the paint (the connectors, the rims of the nodes and the ring of the core:
            // one picture, SkillTreeLiquid), then the emblem, then the nodes.
            RectTransform glowRect = UiKit.Rect("Core glow", content);
            UiKit.Place(glowRect, Vector2.zero, Vector2.zero, new Vector2(RingRadius * 3.6f, RingRadius * 3.6f));
            coreGlow = glowRect.gameObject.AddComponent<Image>();
            coreGlow.sprite = SkillTreeArt.GlowSprite;
            coreGlow.color = new Color(0.62f, 0.86f, 1f, 0.3f);
            coreGlow.raycastTarget = false;
            RectTransform linkLayer = UiKit.Rect("Links", content);
            UiKit.Stretch(linkLayer);
            linkImage = linkLayer.gameObject.AddComponent<RawImage>();
            linkImage.raycastTarget = false;
            linkImage.enabled = false;
            core = UiKit.Rect("Core", content);
            UiKit.Place(core, Vector2.zero, Vector2.zero, new Vector2(CoreSize, CoreSize));
            emblem = UiKit.Rect("Emblem holder", core);
            UiKit.Stretch(emblem);
            BuildCoreEmblem();

            IReadOnlyList<SkillNode> all = SkillTree.Nodes;
            for (int k = 0; k < all.Count; k++)
            {
                SkillNode node = all[k];
                if (node == null || node.Id == null || nodeById.ContainsKey(node.Id)) continue;
                AddLinks(linkLayer, node);
                var view = new SkillTreeNodeView(content, node, OpenCard);
                nodes.Add(view);
                nodeById[node.Id] = view;
            }

            // The tooltip of the node under the pointer: outside the tree's mask (never clipped), under the card and the dialogs.
            tooltip = UiKit.Rect("Node tooltip", Safe);
            UiKit.Place(tooltip, UiKit.Center, Vector2.zero, new Vector2(300f, TooltipHeight));
            tooltipGroup = tooltip.gameObject.AddComponent<CanvasGroup>();
            tooltipGroup.alpha = 0f;
            tooltipGroup.blocksRaycasts = false;
            tooltipGroup.interactable = false;
            // A framed plaque (designer request of 2026-12-04): a soft shadow, a frame in the colour of the node's branch,
            // a dark body with a thin inner line, and a pointer toward the node. Drawn back to front.
            Image tooltipShadow = UiKit.Rounded(tooltip, "Shadow", new Color(0f, 0f, 0f, 0.4f), TooltipRadius + 8f);
            UiKit.Stretch(tooltipShadow.rectTransform);
            tooltipShadow.rectTransform.offsetMin = new Vector2(-7f, -14f);
            tooltipShadow.rectTransform.offsetMax = new Vector2(7f, -2f);
            tooltipFrame = UiKit.Rounded(tooltip, "Frame", UiKit.Light, TooltipRadius + TooltipFrameWidth);
            UiKit.Stretch(tooltipFrame.rectTransform);
            tooltipFrame.rectTransform.offsetMin = new Vector2(-TooltipFrameWidth, -TooltipFrameWidth);
            tooltipFrame.rectTransform.offsetMax = new Vector2(TooltipFrameWidth, TooltipFrameWidth);
            tooltipPointer = UiKit.Rect("Pointer", tooltip);
            UiKit.Place(tooltipPointer, UiKit.Center, Vector2.zero, new Vector2(TooltipPointerSize, TooltipPointerSize));
            tooltipPointer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            tooltipPointerEdge = UiKit.Rounded(tooltipPointer, "Edge", UiKit.Light, 4f);
            UiKit.Stretch(tooltipPointerEdge.rectTransform);
            Image pointerFill = UiKit.Rounded(tooltipPointer, "Fill", UiKit.Navy, 3f);
            UiKit.Stretch(pointerFill.rectTransform);
            pointerFill.rectTransform.offsetMin = new Vector2(TooltipFrameWidth, TooltipFrameWidth);
            pointerFill.rectTransform.offsetMax = new Vector2(-TooltipFrameWidth, -TooltipFrameWidth);
            Image tooltipBg = UiKit.Rounded(tooltip, "Background", UiKit.Navy, TooltipRadius);
            UiKit.Stretch(tooltipBg.rectTransform);
            tooltipInner = UiKit.Rounded(tooltip, "Inner line", UiKit.WithAlpha(UiKit.Light, 0.3f), TooltipRadius - 5f);
            UiKit.Stretch(tooltipInner.rectTransform);
            tooltipInner.rectTransform.offsetMin = new Vector2(5f, 5f);
            tooltipInner.rectTransform.offsetMax = new Vector2(-5f, -5f);
            Image tooltipBody = UiKit.Rounded(tooltip, "Body", UiKit.PanelNavy, TooltipRadius - 7f);
            UiKit.Stretch(tooltipBody.rectTransform);
            tooltipBody.rectTransform.offsetMin = new Vector2(7f, 7f);
            tooltipBody.rectTransform.offsetMax = new Vector2(-7f, -7f);
            tooltipText = UiKit.Label(tooltip, "Name", 38, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            UiKit.Place(tooltipText.rectTransform, UiKit.Center, new Vector2(0f, 17f), new Vector2(600f, 50f));
            tooltipDetail = UiKit.Label(tooltip, "Detail", 25, UiKit.Light, TextAnchor.MiddleCenter, false);
            UiKit.Place(tooltipDetail.rectTransform, UiKit.Center, new Vector2(0f, -24f), new Vector2(600f, 34f));
            foreach (Graphic g in tooltip.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;

            card = new SkillTreeCard(Safe, OnBuy, OnRefundNode);
            nodeRefund = new SkillTreeRefundDialog(Safe, ConfirmNodeRefund);

            // Refund confirmation (the reset confirmation of the Options panel, same shape).
            Image backdrop = UiKit.FullScreen(Safe, "Refund backdrop", UiKit.WithAlpha(UiKit.Navy, 0.86f), true);
            backdrop.rectTransform.offsetMin = new Vector2(-4000f, -4000f);
            backdrop.rectTransform.offsetMax = new Vector2(4000f, 4000f);
            Button backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.targetGraphic = backdrop;
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.navigation = new Navigation { mode = Navigation.Mode.None };
            UiKit.Wire(backdropButton, "Cancel refund", CancelRefund);
            refundOverlay = backdrop.gameObject;
            refundDialog = UiKit.Rect("Refund confirmation", backdrop.transform);
            UiKit.Place(refundDialog, UiKit.Center, Vector2.zero, new Vector2(880f, 580f));
            Image dialogBg = UiKit.Rounded(refundDialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 48f, true);
            UiKit.Stretch(dialogBg.rectTransform);
            Button blocker = dialogBg.gameObject.AddComponent<Button>();
            blocker.targetGraphic = dialogBg;
            blocker.transition = Selectable.Transition.None;
            blocker.navigation = new Navigation { mode = Navigation.Mode.None };
            refundTitle = UiKit.Label(refundDialog, "Title", 58, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            SkillTreeCard.Fit(refundTitle, 34, 58);
            UiKit.Place(refundTitle.rectTransform, UiKit.TopCenter, new Vector2(0f, -82f), new Vector2(800f, 100f));
            refundWarning = UiKit.Paragraph(refundDialog, "Warning", 38, UiKit.Light, TextAnchor.MiddleCenter, 760f);
            SkillTreeCard.Fit(refundWarning, 26, 38);
            UiKit.Place(refundWarning.rectTransform, UiKit.Center, new Vector2(0f, 35f), new Vector2(760f, 230f));
            Button cancel = UiKit.Btn(refundDialog, "Cancel", new Vector2(350f, 104f), UiKit.NavyLight, 52f, 40, UiKit.Light, CancelRefund, out refundCancelLabel);
            UiKit.Place((RectTransform)cancel.transform, UiKit.BottomCenter, new Vector2(-195f, 90f), new Vector2(350f, 104f));
            Button confirm = UiKit.Btn(refundDialog, "Confirm", new Vector2(350f, 104f), new Color32(150, 52, 52, 255), 52f, 40, UiKit.Light, ConfirmRefund, out refundConfirmLabel);
            UiKit.Place((RectTransform)confirm.transform, UiKit.BottomCenter, new Vector2(195f, 90f), new Vector2(350f, 104f));
            refundOverlay.SetActive(false);

            // Rule v2.7: the shop popup of CONVERTIR. Its backdrop covers everything and takes every touch (a tap on it
            // closes the popup); the dialog takes the taps that land on it, so only its own buttons act.
            Image shopBackdrop = UiKit.FullScreen(Safe, "Shop backdrop", UiKit.WithAlpha(UiKit.Navy, 0.88f), true);
            shopBackdrop.rectTransform.offsetMin = new Vector2(-4000f, -4000f);
            shopBackdrop.rectTransform.offsetMax = new Vector2(4000f, 4000f);
            Button shopBackdropButton = shopBackdrop.gameObject.AddComponent<Button>();
            Untinted(shopBackdropButton, shopBackdrop);
            UiKit.Wire(shopBackdropButton, "Close shop", CloseShop);
            shopOverlay = shopBackdrop.gameObject;
            shopDialogHeight = 40f + 90f + 24f + BonusShopPanel.TotalHeight + 30f + ShopCloseSize.y + 44f;
            shopDialog = UiKit.Rect("Shop popup", shopBackdrop.transform);
            UiKit.Place(shopDialog, UiKit.Center, Vector2.zero, new Vector2(ShopDialogWidth, shopDialogHeight));
            Image shopRim = UiKit.Rounded(shopDialog, "Rim", UiKit.WithAlpha(UiKit.Saffron, 0.85f), 54f);
            UiKit.Stretch(shopRim.rectTransform);
            shopRim.rectTransform.offsetMin = new Vector2(-5f, -5f);
            shopRim.rectTransform.offsetMax = new Vector2(5f, 5f);
            Image shopBg = UiKit.Rounded(shopDialog, "Background", new Color32(0x22, 0x2F, 0x57, 0xFF), 50f, true);
            UiKit.Stretch(shopBg.rectTransform);
            Untinted(shopBg.gameObject.AddComponent<Button>(), shopBg);
            shopTitle = UiKit.Label(shopDialog, "Title", 54, UiKit.Saffron, TextAnchor.MiddleCenter, true, true);
            SkillTreeCard.Fit(shopTitle, 32, 54);
            UiKit.Place(shopTitle.rectTransform, UiKit.TopCenter, new Vector2(0f, -(40f + 45f)), new Vector2(ShopWidth, 90f));
            shop = new BonusShopPanel(shopDialog, "Shop", ShopWidth);
            shop.Rect.anchoredPosition = new Vector2(0f, -(40f + 90f + 24f));
            shop.Bought += OnShopBought;
            shopCloseButton = UiKit.Btn(shopDialog, "Close", ShopCloseSize, UiKit.NavyLight, ShopCloseSize.y * 0.5f, 40, UiKit.Light, CloseShop, out shopCloseLabel);
            UiKit.Place((RectTransform)shopCloseButton.transform, UiKit.BottomCenter, new Vector2(0f, 44f + ShopCloseSize.y * 0.5f), ShopCloseSize);
            shopOverlay.SetActive(false);

            SkillProgress.Changed += OnSkillsChanged;
            Relabel();
        }

        /// <summary>True while the card of a node is open.</summary>
        public bool CardOpen => card != null && card.IsOpen;

        /// <summary>True while the "refund all" confirmation is open.</summary>
        public bool RefundConfirmationOpen => refundOverlay != null && refundOverlay.activeSelf;

        /// <summary>The card of a node (tests press its action button).</summary>
        public SkillTreeCard Card => card;

        /// <summary>The confirmation of the refund of one node that other owned nodes need (open over its card).</summary>
        public SkillTreeRefundDialog NodeRefund => nodeRefund;

        /// <summary>Rule v2.7: true while the shop popup of CONVERTIR is open.</summary>
        public bool ShopOpen => shopOverlay != null && shopOverlay.activeSelf;

        /// <summary>Rule v2.7: the shop of the popup (tests press its buy buttons).</summary>
        public BonusShopPanel Shop => shop;

        /// <summary>Rule v2.7: the CONVERTIR button and the close button of the popup.</summary>
        public Button ConvertButton => convertButton;
        public Button ShopCloseButton => shopCloseButton;

        /// <summary>The credits counter ("12 crédits") and, rule v2.7, the coin wallet under it ("45 pièces").</summary>
        public string CreditsText => creditsText.text;
        public string WalletText => walletText.text;
        public string ConvertText => convertLabel.text;

        /// <summary>Rule v2.7: opens the shop popup (what CONVERTIR does); closes the card and the refund confirmations.</summary>
        public void OpenShop()
        {
            gestures.ResetPointers();   // the popup blocks the gestures: a drag in progress ends here
            flingVelocity = Vector2.zero;
            card.Close();
            nodeRefund.Close();
            CancelRefund();
            shop.Refresh();
            shopOverlay.SetActive(true);
            shopOverlay.transform.SetAsLastSibling();
            ClearHover();
            UiKit.Deselect();
        }

        /// <summary>Rule v2.7: closes the shop popup.</summary>
        public void CloseShop()
        {
            if (shopOverlay != null) shopOverlay.SetActive(false);
            UiKit.Deselect();
        }

        /// <summary>The name shown by the tooltip of the node under the pointer, null while no tooltip is shown.</summary>
        public string TooltipText => tooltipNode != null && tooltipAlpha > 0f ? tooltipText.text : null;

        /// <summary>The node enlarged by the hover zoom (under the pointer, or its card open), null when none (tests).</summary>
        public SkillTreeNodeView HighlightedNode
        {
            get
            {
                for (int k = 0; k < nodes.Count; k++)
                    if (nodes[k].Highlighted) return nodes[k];
                return null;
            }
        }

        /// <summary>The node views, in table order (tests, probes).</summary>
        public IReadOnlyList<SkillTreeNodeView> Nodes => nodes;

        /// <summary>The last computed layout (null before the screen was shown once).</summary>
        public SkillTreeLayoutResult Layout => layout;

        /// <summary>The scale of the tree now (pan and zoom), the default scale (FitTree, what the screen opens with) and the zoom range.</summary>
        public float ViewScale => viewScale;
        public float DefaultScale => defaultScale;
        public float MinScale => minScale;
        public float MaxScale => maxScale;

        /// <summary>The pan of the tree now: the content's offset from the viewport's centre (viewport units).</summary>
        public Vector2 ViewPan => pan;

        /// <summary>The tree's viewport (the area of the gestures) and its gestures (tests).</summary>
        public RectTransform Viewport => viewport;
        internal SkillTreeGestures Gestures => gestures;

        /// <summary>True while a gesture must not act: the shop popup, a refund confirmation or the card of a node is open.</summary>
        public bool GesturesBlocked => ShopOpen || RefundConfirmationOpen || (nodeRefund != null && nodeRefund.IsOpen) || CardOpen;

        /// <summary>
        /// Zooms the tree by 'factor' toward 'focus' (viewport space, origin at its centre), at once, within the zoom range;
        /// the pan is clamped. What a pinch does (tests call it too).
        /// </summary>
        public void ZoomAt(float factor, Vector2 focus)
        {
            if (layout == null || !(factor > 0f)) return;
            float next = SkillTreeView.ClampScale(viewScale * factor, minScale, maxScale);
            pan = SkillTreeView.ZoomAbout(pan, viewScale, next, focus);
            viewScale = targetScale = next;
            flingVelocity = Vector2.zero;
            ApplyView();
        }

        /// <summary>Moves the tree by 'delta' (viewport units), clamped so it never leaves the screen. What a drag does.</summary>
        public void PanBy(Vector2 delta)
        {
            if (layout == null) return;
            pan += delta;
            ApplyView();
        }

        /// <summary>
        /// Back to the default view: the default scale, centred on the core emblem as far as the whole tree stays in view
        /// (SkillTreeView.CoverPan: a tree that fits the area is simply centred).
        /// </summary>
        public void ResetView()
        {
            if (layout == null) return;
            viewScale = targetScale = defaultScale;
            flingVelocity = Vector2.zero;
            Vector2 coreFromCentre = (layout.Core - layout.ContentSize * 0.5f) * viewScale;
            pan = SkillTreeView.CoverPan(-coreFromCentre, layout.ContentSize, viewScale, viewport.rect.size);
            ApplyView();
        }

        /// <summary>The mouse wheel eases toward its scale (TickView); a pinch zooms at once.</summary>
        private void OnGestureZoom(float factor, Vector2 focus)
        {
            if (layout == null) return;
            if (gestures == null || !gestures.WheelZoom)
            {
                ZoomAt(factor, focus);
                return;
            }
            targetScale = SkillTreeView.ClampScale(targetScale * factor, minScale, maxScale);
            zoomFocus = focus;
            flingVelocity = Vector2.zero;
        }

        private void OnFling(Vector2 velocity)
        {
            flingVelocity = velocity;
        }

        /// <summary>
        /// A press on the tree that moved a little before its release (under the drag threshold): the node under it opens
        /// its card, as a click on its Button would have (the drag that started cancelled that click).
        /// </summary>
        private void OnTreeTap(GameObject pressed)
        {
            if (pressed == null || GesturesBlocked) return;
            for (int k = 0; k < nodes.Count; k++)
            {
                Transform root = nodes[k].Root;
                if (pressed.transform != root && !pressed.transform.IsChildOf(root)) continue;
                UiRoot.RaiseButtonClicked();
                OpenCard(nodes[k].Node);
                return;
            }
        }

        /// <summary>The wheel's eased zoom and a fling, each frame.</summary>
        private void TickView(float dt)
        {
            if (layout == null) return;
            bool moved = false;
            if (Mathf.Abs(targetScale - viewScale) > 1e-4f)
            {
                float next = SkillTreeView.Smooth(viewScale, targetScale, SkillTreeView.ZoomSharpness, dt);
                if (Mathf.Abs(targetScale - next) < 1e-4f) next = targetScale;
                pan = SkillTreeView.ZoomAbout(pan, viewScale, next, zoomFocus);
                viewScale = next;
                moved = true;
            }
            if (flingVelocity != Vector2.zero)
            {
                if (gestures != null && gestures.Held) flingVelocity = Vector2.zero;
                else
                {
                    pan += flingVelocity * dt;
                    flingVelocity = SkillTreeView.Decelerate(flingVelocity, dt);
                    moved = true;
                }
            }
            if (moved) ApplyView();
        }

        /// <summary>Clamps the pan and puts the content where the view says.</summary>
        private void ApplyView()
        {
            if (layout == null) return;
            Rect view = viewport.rect;
            Vector2 clamped = SkillTreeView.ClampPan(pan, layout.ContentSize, viewScale, view.size);
            // A fling stops along an axis it pushed against the edge.
            if (!Mathf.Approximately(clamped.x, pan.x)) flingVelocity.x = 0f;
            if (!Mathf.Approximately(clamped.y, pan.y)) flingVelocity.y = 0f;
            pan = clamped;
            content.localScale = new Vector3(viewScale, viewScale, 1f);
            content.anchoredPosition = pan;
            FitBackground(canvasSeen);
        }

        /// <summary>
        /// Escape / Android back: closes the shop popup (rule v2.7) or the refund confirmation that is open, else the node
        /// card. False when nothing was open (the caller then closes the screen).
        /// </summary>
        public bool HandleBack()
        {
            if (ShopOpen)
            {
                CloseShop();
                return true;
            }
            if (nodeRefund.IsOpen)
            {
                nodeRefund.Close();   // back to the card
                return true;
            }
            if (RefundConfirmationOpen)
            {
                CancelRefund();
                return true;
            }
            if (CardOpen)
            {
                card.Close();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Enter / Space: on the card of a node that can be bought, buys it; on any other card, closes it; with nothing
        /// open, Back. A refund is never confirmed from the keyboard (the key does nothing on its confirmations).
        /// </summary>
        public override bool PrimaryAction()
        {
            if (ShopOpen)
            {
                // Rule v2.7: the key closes the shop popup (a buy is never made from the keyboard).
                UiRoot.RaiseButtonClicked();
                CloseShop();
                return true;
            }
            if (nodeRefund.IsOpen || RefundConfirmationOpen) return true;
            if (CardOpen)
            {
                if (card.Node != null && SkillProgress.CanBuy(card.Node)) Press(card.ActionButton);
                else
                {
                    UiRoot.RaiseButtonClicked();
                    card.Close();
                }
                return true;
            }
            UiRoot.RaiseButtonClicked();
            OnBack();
            return true;
        }

        /// <summary>Opens the card of a node (what a tap on it does).</summary>
        public void OpenCard(SkillNode node)
        {
            if (node == null || RefundConfirmationOpen || nodeRefund.IsOpen || ShopOpen) return;
            card.Open(node);
        }

        /// <summary>
        /// How much the tree is enlarged so a tap area keeps MinTapInches on a screen of that canvas scale and dpi: 1 on
        /// portrait phones, tablets and desktop windows (and when the dpi is unknown), up to MaxZoom on a phone held in
        /// landscape, where the canvas scale is small.
        /// </summary>
        public static float TreeZoom(float canvasScale, float dpi)
        {
            if (!(canvasScale > 0f) || !(dpi > 1f) || float.IsInfinity(dpi)) return 1f;
            float inches = SkillTreeNodeView.HitSize * canvasScale / dpi;
            float zoom = MinTapInches / inches;
            return zoom < 1.1f ? 1f : Mathf.Min(MaxZoom, zoom);
        }

        public override void Relabel()
        {
            title.text = Strings.Get("skilltree.title");
            backLabel.text = Strings.Get("skilltree.back");
            refundLabel.text = Strings.Get("skilltree.refund");
            lockedLabel.text = Strings.Get(ShowLocked ? "skilltree.locked.hide" : "skilltree.locked.show");
            refundTitle.text = Strings.Get("skilltree.refund.title");
            refundWarning.text = Strings.Get("skilltree.refund.warning");
            refundConfirmLabel.text = Strings.Get("skilltree.refund.confirm");
            refundCancelLabel.text = Strings.Get("skilltree.refund.cancel");
            convertLabel.text = Strings.Get("bonus.tree.convert");
            shopTitle.text = Strings.Get("bonus.shop.title");
            shopCloseLabel.text = Strings.Get("bonus.shop.close");
            shop.Refresh();
            nodeRefund.Refresh();
            creditsShown = -1;
            walletShown = -1;
            stateDirty = true;
            if (Visible) RefreshState();
        }

        protected override void OnShow()
        {
            card.Close();
            nodeRefund.Close();
            CancelRefund();
            CloseShop();
            gestures.ResetPointers();
            viewSeen = new Vector2(-1f, -1f);   // lay the tree out again on the first tick (and reset the view)
            creditsShown = -1;
            walletShown = -1;
            ClearHover();
            RefreshState();
        }

        protected override void OnHide()
        {
            card.Close();
            nodeRefund.Close();
            CancelRefund();
            CloseShop();
            ClearHover();
            gestures.ResetPointers();
            flingVelocity = Vector2.zero;
            // The picture of the connectors is as large as the tree: it is freed while the screen is closed.
            linkImage.enabled = false;
            linkImage.texture = null;
            if (linkTexture != null) UnityEngine.Object.Destroy(linkTexture);
            linkTexture = null;
            linksDirty = true;
            paintJob = null;   // a picture still being painted is dropped
        }

        public override void Tick(float dt)
        {
            if (!Visible) return;
            clock += dt;
            FitLayout();
            gestures.Tick(dt);
            TickView(dt);
            if (stateDirty) RefreshState();
            ShowPaintedLinks();
            if (linksDirty) PaintLinks();
            for (int k = 0; k < nodes.Count; k++) nodes[k].Tick(dt, clock);

            Rect safe = Safe.rect;
            card.Tick(dt, safe);
            nodeRefund.Tick(safe);
            float fit = Mathf.Min(1f, Mathf.Max(0.01f, (safe.width - 40f) / 880f), Mathf.Max(0.01f, (safe.height - 40f) / 580f));
            refundDialog.localScale = new Vector3(fit, fit, 1f);
            if (ShopOpen)
            {
                shop.Tick(dt);
                float shopFit = Mathf.Min(1f, Mathf.Max(0.01f, (safe.width - 40f) / ShopDialogWidth), Mathf.Max(0.01f, (safe.height - 40f) / shopDialogHeight));
                shopDialog.localScale = new Vector3(shopFit, shopFit, 1f);
            }

            if (creditsPulse > 0f) creditsPulse = Mathf.Max(0f, creditsPulse - dt / 0.4f);
            float cs = 1f + 0.14f * Mathf.Sin(creditsPulse * Mathf.PI);
            creditsPill.localScale = new Vector3(cs, cs, 1f);
            if (walletPulse > 0f) walletPulse = Mathf.Max(0f, walletPulse - dt / 0.4f);
            float ws = 1f + 0.14f * Mathf.Sin(walletPulse * Mathf.PI);
            walletPill.localScale = new Vector3(ws, ws, 1f);
            float breathing = Breath(clock);
            float breath = CoreArtScaleAt(clock) / CoreArtScale;   // the picture's rectangle is CoreArtScale: 1.15 to 1.4 on screen
            emblem.localScale = new Vector3(breath, breath, 1f);   // the ring stays still: the connectors end on it
            coreGlow.color = new Color(0.62f, 0.86f, 1f, 0.26f + 0.08f * breathing);   // the glow swells with the inhale
            TickTooltip(dt, safe);
        }

        /// <summary>
        /// The tooltip: the name of the skill of the node the pointer has been on for TooltipDelay (a mouse hovering it,
        /// or a finger held on it). It sits above the node, below it when there is no room, and stays inside the safe
        /// area. Nothing shows while the card or a confirmation is open.
        /// </summary>
        private void TickTooltip(float dt, Rect safe)
        {
            SkillTreeNodeView over = null;
            if (!CardOpen && !RefundConfirmationOpen && !nodeRefund.IsOpen && !ShopOpen)
            {
                for (int k = 0; k < nodes.Count && over == null; k++)
                    if (nodes[k].Hover != null && nodes[k].Hover.Hovered) over = nodes[k];
            }
            if (over != hovered)
            {
                hovered = over;
                hoverTime = 0f;
            }
            else if (over != null) hoverTime += dt;
            TickReveal(dt);
            // The node under the pointer, or the one whose card is open, is enlarged smoothly (SkillTreeNodeView.HoverZoom).
            SkillNode picked = CardOpen ? card.Node : null;
            for (int k = 0; k < nodes.Count; k++) nodes[k].Highlighted = nodes[k] == hovered || (picked != null && nodes[k].Node == picked);

            bool show = hovered != null && hoverTime >= TooltipDelay;
            // Rule v2.13: the second line follows the node's level and state (a level bought under the pointer).
            int stamp = hovered != null ? SkillProgress.LevelOf(hovered.Node) * 4 + (int)hovered.State : -1;
            if (show && (tooltipNode != hovered || tooltipLanguage != Strings.Language || tooltipStamp != stamp))
            {
                tooltipNode = hovered;
                tooltipLanguage = Strings.Language;
                tooltipStamp = stamp;
                tooltipText.text = SkillTreeFormat.NodeName(hovered.Node);
                tooltipDetail.text = TooltipDetail(hovered.Node, hovered.State);
                Color tint = hovered.State == SkillState.Locked
                    ? UiKit.Lighten(SkillTreeArt.LockedColor, 0.25f) : UiKit.Lighten(SkillTreeArt.BranchColor(hovered.Node.Branch), 0.18f);
                tooltipFrame.color = tint;
                tooltipPointerEdge.color = tint;
                tooltipInner.color = UiKit.WithAlpha(tint, 0.42f);
                tooltipDetail.color = UiKit.Lighten(tint, 0.25f);
                tooltip.sizeDelta = new Vector2(Mathf.Max(220f, Mathf.Max(tooltipText.preferredWidth, tooltipDetail.preferredWidth) + 76f), TooltipHeight);
            }
            tooltipAlpha = Mathf.MoveTowards(tooltipAlpha, show ? 1f : 0f, dt / TooltipFade);
            float eased = TooltipEase(tooltipAlpha);
            tooltipGroup.alpha = eased;
            float grow = Mathf.Lerp(TooltipStartScale, 1f, eased);
            tooltip.localScale = new Vector3(grow, grow, 1f);
            if (tooltipAlpha <= 0f) tooltipNode = null;
            if (!show || tooltipNode == null) return;

            // The node's centre in the safe area's space; the tree may be enlarged or shrunk (content scale).
            Vector2 at = Safe.InverseTransformPoint(tooltipNode.Root.position);
            float reach = tooltipNode.Radius * content.localScale.x + TooltipGap + TooltipHeight * 0.5f;
            float halfWidth = tooltip.sizeDelta.x * 0.5f + 12f;
            float x = safe.width > 2f * halfWidth ? Mathf.Clamp(at.x, safe.xMin + halfWidth, safe.xMax - halfWidth) : safe.center.x;
            float y = at.y + reach;
            // Below the node when there is no room above, or when it would cover a node of the branch just revealed.
            if (y + TooltipHeight * 0.5f + 8f > safe.yMax || CoversRevealed(x, y, halfWidth, at.y))
                y = at.y - reach - SkillTreeNodeView.CostHeight * content.localScale.x;
            // It rises into place while it fades in (toward the node's side it sits on).
            bool above = y >= at.y;
            float rise = (1f - eased) * TooltipRise * (above ? -1f : 1f);
            tooltip.anchoredPosition = new Vector2(x, y + rise) - safe.center;
            // The pointer sits on the edge that faces the node, under (or over) the node's centre when the plaque was
            // pushed aside by the edge of the screen.
            float span = Mathf.Max(0f, tooltip.sizeDelta.x * 0.5f - TooltipRadius - TooltipPointerSize * 0.5f);
            tooltipPointer.anchoredPosition = new Vector2(Mathf.Clamp(at.x - x, -span, span), (above ? -1f : 1f) * TooltipHeight * 0.5f);
        }

        /// <summary>
        /// True when a tooltip centred there (safe area space), above a node at height nodeY, would lie over one of the
        /// revealed nodes, its price label or the connector that climbs to it: a revealed node above the hovered one, in
        /// the tooltip's column, whose price label starts below the tooltip's top.
        /// </summary>
        private bool CoversRevealed(float x, float y, float halfWidth, float nodeY)
        {
            if (revealed.Count == 0) return false;
            float scale = content.localScale.x;
            for (int k = 0; k < nodes.Count; k++)
            {
                if (!revealed.Contains(nodes[k].Node.Id)) continue;
                Vector2 p = Safe.InverseTransformPoint(nodes[k].Root.position);
                float r = nodes[k].Radius * scale;
                float bottom = p.y - r - SkillTreeNodeView.CostHeight * scale;
                if (Mathf.Abs(p.x - x) < halfWidth + r && p.y > nodeY && bottom < y + TooltipHeight * 0.5f + 8f) return true;
            }
            return false;
        }

        /// <summary>
        /// The second line of the tooltip at the human's level of the node (rule v2.13, SkillTreeFormat.Detail): an
        /// evolving node "Niveau 2 · ×1,4 › ×1,6 · 3 crédits" ("Disponible · ..." at level 0, "Verrouillée · ..." when
        /// locked, "Niveau 10 · ×3 · MAX" at its stop); a unique node its state, and its price while it is not owned
        /// ("Disponible · 4 crédits").
        /// </summary>
        public static string TooltipDetail(SkillNode node, SkillState state)
        {
            return SkillTreeFormat.Detail(node, state, SkillProgress.LevelOf(node));
        }

        /// <summary>The second line of the tooltip shown now, null while no tooltip is shown (tests).</summary>
        public string TooltipDetailText => tooltipNode != null && tooltipAlpha > 0f ? tooltipDetail.text : null;

        // ------------------------------------------------------------------------------------------------------------
        // The rest of a branch, shown while the pointer rests on its node for sale.

        /// <summary>The node whose following locked nodes are shown now, null when none (tests).</summary>
        public SkillNode RevealAnchor => revealAnchor;

        /// <summary>The ids of the locked nodes shown for the reveal (tests).</summary>
        public IReadOnlyCollection<string> RevealedNodes => revealed;

        /// <summary>True when that node is drawn now: NodeShown for its state, or revealed with the branch under the pointer.</summary>
        private bool Shown(SkillNode node, SkillState state)
        {
            return NodeShown(state, ShowLocked) || (node != null && revealed.Contains(node.Id));
        }

        private void TickReveal(float dt)
        {
            if (ShowLocked)
            {
                if (revealAnchor != null) EndReveal();
                return;
            }
            // What the player looks at: the node under the pointer, else the node of the open card (a tap on a phone).
            SkillNode focus = hovered != null ? hovered.Node : (CardOpen ? card.Node : null);
            if (revealAnchor != null && focus != null && (focus == revealAnchor || revealed.Contains(focus.Id)))
            {
                revealLinger = RevealLinger;
                return;
            }
            bool rested = hovered == null || hoverTime >= RevealDelay;
            if (focus != null && rested && focus != revealAnchor && SkillProgress.StateOf(focus) == SkillState.Available && BeginReveal(focus)) return;
            if (revealAnchor == null) return;
            revealLinger -= dt;
            if (revealLinger <= 0f) EndReveal();
        }

        /// <summary>Shows the locked nodes that follow that node in its branch; false (and nothing changes) when it has none.</summary>
        private bool BeginReveal(SkillNode anchor)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            var open = new List<string> { anchor.Id };
            for (int q = 0; q < open.Count; q++)
            {
                for (int k = 0; k < links.Count; k++)
                {
                    Link link = links[k];
                    if (link.ParentId != open[q] || link.Child.Branch != anchor.Branch) continue;
                    if (SkillProgress.StateOf(link.Child) != SkillState.Locked || !found.Add(link.Child.Id)) continue;
                    open.Add(link.Child.Id);
                }
            }
            if (found.Count == 0) return false;
            revealed.Clear();
            foreach (string id in found) revealed.Add(id);
            revealAnchor = anchor;
            revealLinger = RevealLinger;
            ApplyShown(true);
            return true;
        }

        private void EndReveal()
        {
            revealed.Clear();
            revealAnchor = null;
            ApplyShown(false);
            if (card.IsOpen && !Shown(card.Node, SkillProgress.StateOf(card.Node))) card.Close();
            if (hovered != null && !hovered.Root.gameObject.activeSelf) ClearHover();
        }

        /// <summary>Shows and hides the nodes for the current reveal and toggle; the connectors are painted again.</summary>
        private void ApplyShown(bool animate)
        {
            for (int k = 0; k < nodes.Count; k++) SetShown(nodes[k], Shown(nodes[k].Node, nodes[k].State), animate);
            linksDirty = true;
        }

        /// <summary>
        /// Shows or hides one node. A node that is hidden goes at once. A node that appears while the tree is on screen
        /// waits for the next picture of the connectors that holds its own (ShowPaintedLinks then shows it, growing in):
        /// the limbs first, then the icons. Before the first picture, or while the screen is hidden, it shows at once.
        /// </summary>
        private void SetShown(SkillTreeNodeView view, bool shown, bool animate)
        {
            GameObject node = view.Root.gameObject;
            if (!shown)
            {
                pendingAppear.Remove(view.Node.Id);
                if (node.activeSelf) node.SetActive(false);
                return;
            }
            if (node.activeSelf) return;
            if (Visible && linkTexture != null)
            {
                pendingAppear.Add(view.Node.Id);
                linksDirty = true;
                return;
            }
            node.SetActive(true);
            if (animate) view.Appear();
        }

        /// <summary>True while that node waits for its connector to be painted before it shows (tests).</summary>
        public bool AppearsAfterLinks(string nodeId) => nodeId != null && pendingAppear.Contains(nodeId);

        /// <summary>The eased share of the tooltip's fade (a smooth step of its linear progress, 0 to 1).</summary>
        public static float TooltipEase(float progress)
        {
            float p = Mathf.Clamp01(progress);
            return p * p * (3f - 2f * p);
        }

        /// <summary>The size of the medallion picture at that time of the screen's clock, in CoreSize: CoreArtScaleMin to CoreArtScaleMax.</summary>
        public static float CoreArtScaleAt(float time)
        {
            return Mathf.Lerp(CoreArtScaleMin, CoreArtScaleMax, 0.5f * (Breath(time) + 1f));
        }

        /// <summary>Forgets the pointer (the screen opens or closes: a hidden canvas never gets the exit event).</summary>
        private void ClearHover()
        {
            for (int k = 0; k < nodes.Count; k++)
            {
                if (nodes[k].Hover != null) nodes[k].Hover.Clear();
                nodes[k].Highlighted = false;
            }
            if (revealAnchor != null)
            {
                // The reveal ends with the pointer; RefreshState hides its nodes again.
                revealed.Clear();
                revealAnchor = null;
                stateDirty = true;
            }
            hovered = null;
            tooltipNode = null;
            hoverTime = 0f;
            tooltipAlpha = 0f;
            if (tooltipGroup != null) tooltipGroup.alpha = 0f;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Building.

        /// <summary>The lightened color of the branch that grows toward that corner (the ring takes it on that side).</summary>
        private static Color RingColor(float x, float y)
        {
            // The four branches that grow toward a corner (rule v2.13: Tactics up left, Mobility is a side branch now).
            foreach (SkillBranch branch in new[] { SkillBranch.Tactics, SkillBranch.Expansion, SkillBranch.Clash, SkillBranch.Bonus })
            {
                Vector2 d = SkillTreeLayout.Direction(branch);
                if (d.x * x > 0f && d.y * y > 0f) return UiKit.Lighten(SkillTreeArt.BranchColor(branch), 0.12f);
            }
            return UiKit.Light;
        }

        /// <summary>
        /// The breath of the medallion at a time in seconds, from -1 (breathed out) to 1 (breathed in): a shorter inhale
        /// (BreathInhale of the cycle) then a longer exhale, each eased at both ends so the picture rests a moment full and
        /// a moment empty, as a chest does.
        /// </summary>
        public static float Breath(float time)
        {
            if (float.IsNaN(time) || float.IsInfinity(time)) return 0f;
            float phase = Mathf.Repeat(time / BreathSeconds, 1f);
            float t = phase < BreathInhale ? phase / BreathInhale : 1f - (phase - BreathInhale) / (1f - BreathInhale);
            return Mathf.SmoothStep(-1f, 1f, t);
        }

        /// <summary>The emblem in the middle: central-medallion-conquest.png, else a drawn disc with one dot per branch.</summary>
        private void BuildCoreEmblem()
        {
            Transform core = emblem;   // everything below goes in the holder that breathes (it hides the field on purpose)
            Texture2D texture = SkillTreeArt.Core;
            if (texture != null)
            {
                // Only the picture is enlarged (CoreArtScale), centred in the holder: its size, not a scale, so the
                // breathing of the holder multiplies it; the core, its ring and the connectors keep CoreSize.
                RectTransform rt = UiKit.Rect("Emblem", core);
                UiKit.Place(rt, UiKit.Center, Vector2.zero, new Vector2(CoreSize * CoreArtScale, CoreSize * CoreArtScale));
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = texture;
                raw.raycastTarget = false;
                return;
            }
            float size = CoreSize * 0.74f;
            Image ring = UiKit.Img(core, "Ring", UiKit.CircleSprite, UiKit.Light);
            UiKit.Place(ring.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size, size));
            Image disc = UiKit.Img(core, "Disc", UiKit.CircleSprite, SkillTreeArt.DiscColor);
            UiKit.Place(disc.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size - 18f, size - 18f));
            for (int b = 0; b < SkillTree.BranchCount; b++)
            {
                var branch = (SkillBranch)b;
                // A corner branch: a large dot toward its corner; the side branch (to the right): a smaller one further out.
                bool side = SkillTreeLayout.IsSideBranch(branch);
                float reach = side ? 0.3f : 0.17f, dotSize = side ? 0.16f : 0.26f;
                Image dot = UiKit.Img(core, "Dot" + branch, UiKit.CircleSprite, SkillTreeArt.BranchColor(branch));
                UiKit.Place(dot.rectTransform, UiKit.Center, SkillTreeLayout.Direction(branch) * (size * reach), new Vector2(size * dotSize, size * dotSize));
            }
        }

        /// <summary>
        /// One connector per prerequisite of the node, and one to the core when none of them is in its own branch: the
        /// first node of a branch always hangs from the core, also when it needs a node of another branch (the kill
        /// shield needs the inheritance: its branch grows from the core and a vine joins it to the other one).
        /// </summary>
        private void AddLinks(RectTransform layer, SkillNode node)
        {
            bool inBranch = false;
            for (int r = 0; node.Requires != null && r < node.Requires.Count; r++)
            {
                string parentId = node.Requires[r];
                SkillNode parent = parentId != null ? SkillTree.Find(parentId) : null;
                if (parent == null) continue;
                AddLink(layer, node, parentId);
                if (parent.Branch == node.Branch) inBranch = true;
            }
            if (!inBranch) AddLink(layer, node, null);
        }

        private void AddLink(RectTransform layer, SkillNode node, string parentId)
        {
            links.Add(new Link { Child = node, ParentId = parentId, Thickness = LinkFaint });
        }

        // ------------------------------------------------------------------------------------------------------------
        // Layout.

        /// <summary>
        /// The layout of the tree for an area of that size, and the scale the screen opens with in 'zoom' (given the
        /// enlargement of TreeZoom, it comes back multiplied by OpeningScale). The tree itself does not depend on the
        /// area: it is larger than a phone screen at full size, and the screen opens zoomed out on as much of it as
        /// OpeningMin allows (all of it on a portrait phone since rule v2.13).
        /// </summary>
        public static SkillTreeLayoutResult FitTree(float viewWidth, float viewHeight, ref float zoom)
        {
            // The layout costs a few milliseconds: its result is kept for the session, per tree area and starting zoom
            // (the tree itself never changes while the game runs).
            var key = new Vector3Int(Mathf.RoundToInt(viewWidth), Mathf.RoundToInt(viewHeight), Mathf.RoundToInt(zoom * 1000f));
            if (fitCache.TryGetValue(key, out KeyValuePair<float, SkillTreeLayoutResult> cached))
            {
                zoom = cached.Key;
                return cached.Value;
            }
            SkillTreeLayoutResult result = SkillTreeLayout.Compute(SkillTree.Nodes, viewWidth / zoom, viewHeight / zoom);
            zoom *= OpeningScale(viewWidth / zoom, viewHeight / zoom, result.ContentSize, zoom);
            if (fitCache.Count > 16) fitCache.Clear();
            fitCache[key] = new KeyValuePair<float, SkillTreeLayoutResult>(zoom, result);
            return result;
        }

        private static readonly Dictionary<Vector3Int, KeyValuePair<float, SkillTreeLayoutResult>> fitCache =
            new Dictionary<Vector3Int, KeyValuePair<float, SkillTreeLayoutResult>>();

        /// <summary>
        /// How much smaller than its full size the tree is drawn when the screen opens, for a tree area of that size
        /// (reference units, already divided by 'zoom') and a content of that size (rule v2.13): the scale at which the
        /// whole tree fits the area (SkillTreeView.FitScale), never above 1, never below OpeningMin (a tree that does not
        /// fit at OpeningMin opens at it, centred on the core). A tree already enlarged for a small screen (zoom above 1)
        /// is never shrunk.
        /// </summary>
        public static float OpeningScale(float viewWidth, float viewHeight, Vector2 content, float zoom)
        {
            if (zoom > 1.001f || !(viewWidth > 1f) || !(viewHeight > 1f) || !(content.x > 1f) || !(content.y > 1f)) return 1f;
            return Mathf.Clamp(SkillTreeView.FitScale(content, new Vector2(viewWidth, viewHeight)), OpeningMin, 1f);
        }

        /// <summary>Lays the tree out again when the tree area, the canvas or the zoom changed.</summary>
        private void FitLayout()
        {
            Rect view = viewport.rect;
            if (!(view.width > 1f) || !(view.height > 1f)) return;
            float zoom = TreeZoom(Canvas.scaleFactor, Screen.dpi);
            Vector2 canvasSize = CanvasRect.rect.size;
            bool same = Mathf.Abs(view.width - viewSeen.x) < 0.5f && Mathf.Abs(view.height - viewSeen.y) < 0.5f
                        && Mathf.Abs(zoom - zoomSeen) < 0.01f && (canvasSize - canvasSeen).sqrMagnitude < 0.25f;
            if (same && layout != null) return;
            viewSeen = new Vector2(view.width, view.height);
            canvasSeen = canvasSize;
            zoomSeen = zoom;

            layout = FitTree(view.width, view.height, ref zoom);
            content.sizeDelta = layout.ContentSize;
            content.localScale = new Vector3(zoom, zoom, 1f);
            core.anchoredPosition = layout.Core;
            coreGlow.rectTransform.anchoredPosition = layout.Core;
            for (int k = 0; k < nodes.Count; k++)
            {
                if (layout.Positions.TryGetValue(nodes[k].Node.Id, out Vector2 p)) nodes[k].SetPosition(p);
            }
            linksDirty = true;

            // The view starts over: the opening scale, centred on the core emblem; the zoom goes from the whole tree to
            // a close-up.
            defaultScale = zoom;
            SkillTreeView.ScaleRange(defaultScale, layout.ContentSize, view.size, out minScale, out maxScale);
            gestures.ResetPointers();
            ResetView();
        }

        private static float NodeRadius(SkillNode node)
        {
            // Rule v2.13: every node is big; design B5: an evolving node is EvolvingScale times larger.
            return (node != null ? SkillTreeNodeView.SizeOf(node) : SkillTreeNodeView.SmallSize) * 0.5f;
        }

        /// <summary>The paint of a branch for a node of that state: its color, the strength of its halo and of its shine, and the width of its connector.</summary>
        private static void Paint(SkillBranch branch, SkillState state, out Color color, out float glow, out float gloss, out float width)
        {
            Color tint = SkillTreeArt.BranchColor(branch);
            switch (state)
            {
                case SkillState.Owned:
                    color = UiKit.Lighten(tint, 0.06f);
                    glow = 0.5f;
                    gloss = 1f;
                    width = LinkBright;
                    break;
                case SkillState.Available:
                    color = UiKit.Darken(tint, 0.1f);
                    glow = 0.2f;
                    gloss = 0.75f;
                    width = LinkMedium;
                    break;
                default:
                    // Locked: the branch color washed out to a dark grey, mat, without halo.
                    color = UiKit.Darken(Color.Lerp(SkillTreeArt.LockedColor, tint, 0.28f), 0.12f);
                    glow = 0f;
                    gloss = 0.3f;
                    width = LinkFaint;
                    break;
            }
        }

        /// <summary>
        /// Paints the picture of the connectors again (SkillTreeLiquid) from the layout and the state of each node. The
        /// shapes come from SkillTreeLimbs: a connector is a limb that leaves its parent and reaches its node leaning
        /// outward and upward, wide near the core and thinner at each ring; a node without prerequisite hangs from the
        /// ring of the core emblem, and the limbs of one branch leave the ring from the same point, as one bough that
        /// forks; a link between two branches hangs around the core as a vine. No trunk: only branches (designer
        /// request 2026-12-03). Every node also gets a rim of paint its connectors melt into.
        /// </summary>
        private void PaintLinks()
        {
            if (layout == null || linkImage == null) return;
            if (paintJob != null) return;   // one picture at a time: the next one starts when this one is shown
            linksDirty = false;
            trunks.Clear();
            for (int k = 0; k < links.Count; k++)
            {
                Link link = links[k];
                if (link.ParentId != null || !layout.Positions.TryGetValue(link.Child.Id, out Vector2 at)) continue;
                Vector2 toward = at - layout.Core;
                if (toward.sqrMagnitude < 1e-4f) continue;
                trunks.TryGetValue(link.Child.Branch, out Vector2 sum);
                trunks[link.Child.Branch] = sum + toward.normalized;
            }

            curves.Clear();
            for (int k = 0; k < links.Count; k++)
            {
                Link link = links[k];
                if (!layout.Positions.TryGetValue(link.Child.Id, out Vector2 end)) continue;
                if (!Shown(link.Child, SkillProgress.StateOf(link.Child))) continue;   // a hidden node has no connector
                Vector2 start, p1, p2;
                float trimStart, width = 1f;
                bool fromCore = link.ParentId == null || !layout.Positions.TryGetValue(link.ParentId, out start);
                if (fromCore)
                {
                    Vector2 bough = trunks.TryGetValue(link.Child.Branch, out Vector2 sum) && sum.sqrMagnitude > 1e-4f
                        ? sum.normalized : SkillTreeLimbs.Outward(layout.Core, end);
                    start = layout.Core + bough * RingRadius;
                    if (!SkillTreeLimbs.FromCore(layout.Core, start, bough, end, out p1, out p2)) continue;
                    trimStart = RingHalfWidth;
                    // Designer request of 2026-12-04: the limb that leaves the core is the thicker the more skills
                    // hang from it, so the weight of a branch reads at a glance.
                    width = SkillTreeLimbs.Width(1) * SkillTreeLimbs.TrunkScale(SkillsFrom(link.Child));
                }
                else
                {
                    SkillNode parent = SkillTree.Find(link.ParentId);
                    start = layout.Positions[link.ParentId];
                    trimStart = NodeRadius(parent);
                    if (parent != null && parent.Branch != link.Child.Branch && SkillTreeLimbs.Vine(layout.Core, start, end, out p1, out p2))
                    {
                        width = SkillTreeLimbs.VineWidth;
                    }
                    else
                    {
                        if (!SkillTreeLimbs.Between(layout.Core, start, end, out p1, out p2)) continue;
                        width = SkillTreeLimbs.Width(layout.Rings.TryGetValue(link.Child.Id, out int ring) ? ring : 3);
                    }
                    if (start.y - end.y > (end - start).magnitude * 0.3f) trimStart += CostTrim;
                }
                float trimEnd = NodeRadius(link.Child);
                if (end.y - start.y > (end - start).magnitude * 0.3f) trimEnd += CostTrim;
                curves.Add(new SkillTreeCurve
                {
                    P0 = start,
                    P1 = p1,
                    P2 = p2,
                    P3 = end,
                    HalfWidth = link.Thickness * 0.5f * width,
                    EndFlare = LinkFlare,
                    Taper = SkillTreeLimbs.Taper,
                    TrimStart = trimStart,
                    TrimEnd = trimEnd,
                    Color = link.Color,
                    Glow = link.Glow,
                    Gloss = link.Gloss,
                    // Each branch has its own style of limb (designer request of 2026-12-04).
                    Style = SkillTreeLimbs.StyleOf(link.Child.Branch),
                });
            }

            // The rims: one around every node, in the paint of its state, and the ring of the core emblem.
            rims.Clear();
            paintingShown.Clear();
            for (int k = 0; k < nodes.Count; k++)
            {
                SkillNode node = nodes[k].Node;
                if (!layout.Positions.TryGetValue(node.Id, out Vector2 at)) continue;
                if (!Shown(node, SkillProgress.StateOf(node))) continue;
                paintingShown.Add(node.Id);
                Paint(node.Branch, SkillProgress.StateOf(node), out Color color, out float glow, out float gloss, out _);
                rims.Add(new SkillTreeRim { Centre = at, Radius = NodeRadius(node) - RimInset, HalfWidth = RimHalfWidth, Color = color, Glow = glow, Gloss = gloss });
            }
            rims.Add(new SkillTreeRim
            {
                Centre = layout.Core, Radius = RingRadius, HalfWidth = RingHalfWidth, Color = UiKit.Light, Glow = 0.5f, Gloss = 1f, Core = true,
                UpLeft = RingColor(-1f, 1f), UpRight = RingColor(1f, 1f), DownLeft = RingColor(-1f, -1f), DownRight = RingColor(1f, -1f),
            });

            // The painting is pure computation on copies of the shapes: it runs on a worker thread, so opening the
            // screen or buying a node never stalls a frame; ShowPaintedLinks uploads the picture when it is ready.
            Vector2 size = layout.ContentSize;
            SkillTreeCurve[] curveCopy = curves.ToArray();
            SkillTreeRim[] rimCopy = rims.ToArray();
            paintJob = System.Threading.Tasks.Task.Run(() => SkillTreeLiquid.Paint(size, curveCopy, rimCopy));
        }

        /// <summary>How many skills hang from that node, itself included: the node and every node reached from it through the links.</summary>
        public int SkillsFrom(SkillNode root)
        {
            if (root == null) return 0;
            var seen = new HashSet<string>(StringComparer.Ordinal) { root.Id };
            var open = new List<string> { root.Id };
            for (int q = 0; q < open.Count; q++)
            {
                for (int k = 0; k < links.Count; k++)
                {
                    if (links[k].ParentId != open[q] || !seen.Add(links[k].Child.Id)) continue;
                    open.Add(links[k].Child.Id);
                }
            }
            return seen.Count;
        }

        /// <summary>True when the picture of the connectors shows the current layout and states (probes, tests).</summary>
        public bool LinksPainted => linkImage != null && linkImage.enabled && !linksDirty && paintJob == null;

        /// <summary>Uploads the picture a finished paint job made.</summary>
        private void ShowPaintedLinks()
        {
            if (paintJob == null || !paintJob.IsCompleted) return;
            System.Threading.Tasks.Task<SkillTreeLiquid.Picture> job = paintJob;
            paintJob = null;
            if (job.IsFaulted || job.IsCanceled)
            {
                Debug.LogError("[PainterIO] Skill tree connectors could not be painted: " + job.Exception);
                return;
            }
            Texture2D painted = SkillTreeLiquid.Upload(job.Result, linkTexture);
            if (painted != linkTexture && linkTexture != null) UnityEngine.Object.Destroy(linkTexture);
            linkTexture = painted;
            linkImage.texture = painted;
            linkImage.enabled = true;
            // The nodes that waited for this picture (their connector is in it) now show, growing in.
            if (pendingAppear.Count == 0) return;
            for (int k = 0; k < nodes.Count; k++)
            {
                string id = nodes[k].Node.Id;
                if (!pendingAppear.Contains(id) || !paintingShown.Contains(id)) continue;
                pendingAppear.Remove(id);
                if (!Shown(nodes[k].Node, nodes[k].State) || nodes[k].Root.gameObject.activeSelf) continue;
                nodes[k].Root.gameObject.SetActive(true);
                nodes[k].Appear();
            }
        }
        /// <summary>
        /// The background covers the canvas whatever its aspect (cropped, never stretched) and is shifted so its bright
        /// star sits under the core emblem when the crop allows it.
        /// </summary>
        private void FitBackground(Vector2 canvasSize)
        {
            if (background == null || !background.enabled || !(canvasSize.x > 1f) || !(canvasSize.y > 1f)) return;
            float canvasAspect = canvasSize.x / canvasSize.y;
            float uw = 1f, uh = 1f;
            if (canvasAspect > SkillTreeArt.BackgroundAspect) uh = SkillTreeArt.BackgroundAspect / canvasAspect;
            else uw = canvasAspect / SkillTreeArt.BackgroundAspect;
            uw /= BackgroundOverscan;
            uh /= BackgroundOverscan;
            Vector3 local = CanvasRect.InverseTransformPoint(core.position);
            float px = Mathf.Clamp01(local.x / canvasSize.x + 0.5f), py = Mathf.Clamp01(local.y / canvasSize.y + 0.5f);
            float u = Mathf.Clamp(SkillTreeArt.BackgroundStar.x - px * uw, 0f, 1f - uw);
            float v = Mathf.Clamp(SkillTreeArt.BackgroundStar.y - py * uh, 0f, 1f - uh);
            background.uvRect = new Rect(u, v, uw, uh);
        }

        // ------------------------------------------------------------------------------------------------------------
        // State.

        private void OnSkillsChanged()
        {
            // The screen may outlive its objects (an EditMode test destroys the UiRoot): unsubscribe then.
            if (content == null)
            {
                SkillProgress.Changed -= OnSkillsChanged;
                return;
            }
            stateDirty = true;
            if (!Visible) return;
            try
            {
                RefreshState();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Skill tree refresh failed: " + e);
            }
        }

        /// <summary>Credits, nodes, connectors and the open card, from SkillProgress.</summary>
        private void RefreshState()
        {
            stateDirty = false;
            int credits = SkillProgress.Credits;
            if (credits != creditsShown)
            {
                if (creditsShown >= 0) creditsPulse = 1f;
                creditsShown = credits;
                creditsText.text = SkillTreeFormat.Credits(credits);
            }
            // Rule v2.7: the coin wallet (BonusLevelProgress.Changed reaches here through SkillProgress.Changed).
            int coins = BonusLevelProgress.Coins;
            if (coins != walletShown)
            {
                if (walletShown >= 0) walletPulse = 1f;
                walletShown = coins;
                walletText.text = Strings.Count("bonus.coins", coins);
            }
            bool anyOwned = SkillProgress.CreditsSpent > 0;
            refundButton.interactable = anyOwned;
            refundLabel.color = UiKit.WithAlpha(UiKit.Light, anyOwned ? 1f : 0.45f);

            for (int k = 0; k < nodes.Count; k++)
            {
                nodes[k].Refresh();
                SetShown(nodes[k], Shown(nodes[k].Node, nodes[k].State), true);
            }
            if (hovered != null && !hovered.Root.gameObject.activeSelf) ClearHover();
            for (int k = 0; k < links.Count; k++)
            {
                Link link = links[k];
                Paint(link.Child.Branch, SkillProgress.StateOf(link.Child), out link.Color, out link.Glow, out link.Gloss, out link.Thickness);
            }
            linksDirty = true;
            if (card.IsOpen) card.Refresh();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Actions.

        /// <summary>True when the locked nodes show (SaveData.SkillTreeShowLocked, the button right of the title).</summary>
        public bool ShowLocked => SaveData.SkillTreeShowLocked;

        /// <summary>The button that shows or hides the locked nodes.</summary>
        public Button LockedButton => lockedButton;

        /// <summary>
        /// True when a node in that state is drawn: always when the locked nodes show; else only an owned node or a node
        /// whose prerequisites are owned (the next ones to buy), so each line shows as far as its first node for sale.
        /// </summary>
        public static bool NodeShown(SkillState state, bool showLocked) => showLocked || state != SkillState.Locked;

        private void ToggleLocked()
        {
            SaveData.SkillTreeShowLocked = !SaveData.SkillTreeShowLocked;
            lockedLabel.text = Strings.Get(ShowLocked ? "skilltree.locked.hide" : "skilltree.locked.show");
            if (card.IsOpen && !Shown(card.Node, SkillProgress.StateOf(card.Node))) card.Close();
            RefreshState();
        }

        private void OnBack()
        {
            if (HandleBack()) return;
            if (Root != null) Root.CloseSkillTree();
        }

        /// <summary>
        /// The Buy / Upgrade button of the card: buys one level; SkillProgress.Changed redraws everything. The card of a
        /// unique node closes; the card of an evolving node stays open on its new level (rule v2.13), so the line
        /// "current -> next" moves and the next level can be bought at once.
        /// </summary>
        private void OnBuy(SkillNode node)
        {
            if (node == null || !SkillProgress.Buy(node)) return;
            if (!node.IsEvolving) card.Close();
            else if (card.IsOpen) card.Refresh();
            if (nodeById.TryGetValue(node.Id, out SkillTreeNodeView view)) view.Pop();
        }

        /// <summary>
        /// The Refund button of the card (the action button of an owned unique node, the Refund one level button of an
        /// evolving node). A level no other owned node loses its prerequisite with is refunded at once: the card of a
        /// unique node closes, the card of an evolving node stays open on its new level (rule v2.13). Else the
        /// confirmation lists everything that goes with it, over the card.
        /// </summary>
        private void OnRefundNode(SkillNode node)
        {
            List<SkillNode> set = SkillProgress.RefundSet(node);
            if (set.Count == 0) return;
            if (set.Count > 1)
            {
                nodeRefund.Open(node, set);
                return;
            }
            SkillProgress.Refund(node);
            if (!node.IsEvolving) card.Close();
            else if (card.IsOpen) card.Refresh();
        }

        /// <summary>The Refund button of that confirmation: refunds the node and its dependents, closes it and the card.</summary>
        private void ConfirmNodeRefund(SkillNode node)
        {
            SkillProgress.Refund(node);
            nodeRefund.Close();
            card.Close();
        }

        private void OpenRefund()
        {
            if (SkillProgress.CreditsSpent <= 0) return;
            card.Close();
            nodeRefund.Close();
            refundOverlay.SetActive(true);
            refundOverlay.transform.SetAsLastSibling();
            UiKit.Deselect();
        }

        private void CancelRefund()
        {
            if (refundOverlay != null) refundOverlay.SetActive(false);
            UiKit.Deselect();
        }

        private void ConfirmRefund()
        {
            SkillProgress.Refund();
            CancelRefund();
        }

        /// <summary>
        /// Rule v2.7: a buy in the shop popup. SkillProgress.Changed already redraws the tree when the credits move; this
        /// refresh makes the credits and the wallet counters right in the same frame whatever the order of the listeners.
        /// </summary>
        private void OnShopBought(BonusOffer offer)
        {
            try
            {
                RefreshState();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Skill tree refresh after a shop buy failed: " + e);
            }
        }

        /// <summary>
        /// A Button that only blocks or catches taps, on a graphic that must keep its own colour: no transition and no
        /// target graphic, and the tint a Button may already have applied while the screen was hidden is cleared.
        /// </summary>
        private static void Untinted(Button button, Graphic graphic)
        {
            button.transition = Selectable.Transition.None;
            button.targetGraphic = null;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            graphic.canvasRenderer.SetColor(Color.white);
        }

        /// <summary>Rule v2.7: the spinning UI coin (CoinIcon, the icon of the coin currency), 'size' across, centred in holder.</summary>
        private static void AddCoin(RectTransform holder, float size)
        {
            try
            {
                CoinIcon.Add(holder, "Coin", size);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Skill tree: coin icon failed: " + e.Message);
            }
        }
    }
}
