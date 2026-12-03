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
// Screen sizes: the layout is recomputed whenever the tree area changes, and the view is reset then (and each time the
// screen opens): the whole tree, as large as fits (FitTree). Nodes never shrink below MinFit: when the area is still too
// small the content becomes larger than the area. On screens where the canvas scale makes a node physically too small to
// tap (a phone held in landscape), the whole tree is enlarged (TreeZoom).
//
// Pan and zoom (designer request 2026-12-03, SkillTreeGestures / SkillTreeView): one finger or the left mouse button
// drags the tree, a pinch or the mouse wheel zooms it (toward the fingers' middle or the cursor), between the scale where
// the whole tree fits and a close-up; the pan is clamped so the tree never leaves the screen. A tap on a node still opens
// its card. The header, the card, the tooltip and the popups are outside the tree's content: they never pan or zoom, and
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
        /// <summary>The ring around the core emblem: radius of the middle of its tube and half its width.</summary>
        public const float RingRadius = 122f, RingHalfWidth = 8f;
        /// <summary>Width of a connector along its middle part, by state, and how many times wider it is where it reaches a node.</summary>
        public const float LinkBright = 17f, LinkMedium = 15f, LinkFaint = 12f, LinkFlare = 1.7f;
        /// <summary>The rim of paint around a node: how far inside the node's edge its middle runs, and half its width.</summary>
        public const float RimInset = 2f, RimHalfWidth = 5f;
        /// <summary>
        /// Shape of a connector: how much it leans toward its branch's corner when it leaves and when it arrives (0: a
        /// straight line), and the length of its Bezier handles as a share of the distance between its two ends.
        /// </summary>
        public const float LinkBend = 1.1f, LinkHandle = 0.42f;
        /// <summary>Every connector is also a slight S: its two ends are turned by this angle (degrees), mirrored left and right.</summary>
        public const float LinkWave = 13f;
        /// <summary>Extra length hidden at the end of a connector that reaches its node from below (the cost label hangs there).</summary>
        public const float CostTrim = 16f;
        /// <summary>A tap area is enlarged up to this many inches when the canvas scale makes it smaller, at most MaxZoom times.</summary>
        public const float MinTapInches = 0.3f;
        public const float MaxZoom = 2.5f;
        /// <summary>
        /// A tree too large for the screen is drawn smaller, down to MinFit times its size, before it keeps that size and
        /// gets larger than the screen (the player then zooms out or pans). The largest fitting size is searched by steps
        /// of FitCoarseStep, then refined by steps of FitStep. The compact tree of 2026-12-03 fits portrait phones at 1;
        /// MinFit stays 0.8 because a 16:9 desktop window (tree area 1920 x 824) needs exactly that.
        /// </summary>
        public const float MinFit = 0.8f, FitStep = 0.01f, FitCoarseStep = 0.05f;
        /// <summary>Attempts of SkillTreeLayout.Compute that only test a size (normal, then tight spacing).</summary>
        public const int FitProbePasses = 2;
        /// <summary>The background is drawn a little larger than the canvas, so it can be shifted under the core emblem.</summary>
        public const float BackgroundOverscan = 1.12f;
        /// <summary>
        /// The tooltip of a node (the name of its skill): shown once the pointer stayed this long on the node, its height,
        /// its gap above the node's ring and its fade time.
        /// </summary>
        public const float TooltipDelay = 0.5f, TooltipHeight = 64f, TooltipGap = 12f, TooltipFade = 0.1f;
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

        private sealed class Link
        {
            public SkillNode Child;
            public string ParentId;   // null: the ring of the core emblem
            public float Thickness;
            public float Glow, Gloss;
            public Color Color;
        }

        private readonly Text title, backLabel, creditsText, refundLabel;
        private readonly RectTransform creditsPill;
        private readonly Button refundButton;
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
        private readonly Text tooltipText;
        private SkillTreeNodeView hovered, tooltipNode;
        private float hoverTime, tooltipAlpha;
        private int tooltipLanguage = -1;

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
            Image tooltipEdge = UiKit.Rounded(tooltip, "Edge", UiKit.WithAlpha(UiKit.Light, 0.55f), TooltipHeight * 0.5f + 3f);
            UiKit.Stretch(tooltipEdge.rectTransform);
            tooltipEdge.rectTransform.offsetMin = new Vector2(-3f, -3f);
            tooltipEdge.rectTransform.offsetMax = new Vector2(3f, 3f);
            Image tooltipBg = UiKit.Rounded(tooltip, "Background", UiKit.Navy, TooltipHeight * 0.5f);
            UiKit.Stretch(tooltipBg.rectTransform);
            tooltipText = UiKit.Label(tooltip, "Name", 38, UiKit.Light, TextAnchor.MiddleCenter, false);
            UiKit.Stretch(tooltipText.rectTransform);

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

        /// <summary>Back to the default view: the default scale, centred on the core emblem as far as the clamp allows.</summary>
        public void ResetView()
        {
            if (layout == null) return;
            viewScale = targetScale = defaultScale;
            flingVelocity = Vector2.zero;
            Vector2 coreFromCentre = (layout.Core - layout.ContentSize * 0.5f) * viewScale;
            pan = -coreFromCentre;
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
            float breath = 1f + 0.02f * Mathf.Sin(clock * 1.7f);
            emblem.localScale = new Vector3(breath, breath, 1f);   // the ring stays still: the connectors end on it
            coreGlow.color = new Color(0.62f, 0.86f, 1f, 0.26f + 0.08f * Mathf.Sin(clock * 1.7f));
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

            bool show = hovered != null && hoverTime >= TooltipDelay;
            if (show && (tooltipNode != hovered || tooltipLanguage != Strings.Language))
            {
                tooltipNode = hovered;
                tooltipLanguage = Strings.Language;
                tooltipText.text = SkillTreeFormat.SkillName(hovered.Node.Skill);
                tooltip.sizeDelta = new Vector2(Mathf.Max(140f, tooltipText.preferredWidth + 60f), TooltipHeight);
            }
            tooltipAlpha = Mathf.MoveTowards(tooltipAlpha, show ? 1f : 0f, dt / TooltipFade);
            tooltipGroup.alpha = tooltipAlpha;
            if (tooltipAlpha <= 0f) tooltipNode = null;
            if (!show || tooltipNode == null) return;

            // The node's centre in the safe area's space; the tree may be enlarged or shrunk (content scale).
            Vector2 at = Safe.InverseTransformPoint(tooltipNode.Root.position);
            float reach = tooltipNode.Radius * content.localScale.x + TooltipGap + TooltipHeight * 0.5f;
            float halfWidth = tooltip.sizeDelta.x * 0.5f + 12f;
            float y = at.y + reach;
            if (y + TooltipHeight * 0.5f + 8f > safe.yMax) y = at.y - reach - SkillTreeNodeView.CostHeight * content.localScale.x;
            float x = safe.width > 2f * halfWidth ? Mathf.Clamp(at.x, safe.xMin + halfWidth, safe.xMax - halfWidth) : safe.center.x;
            tooltip.anchoredPosition = new Vector2(x, y) - safe.center;
        }

        /// <summary>Forgets the pointer (the screen opens or closes: a hidden canvas never gets the exit event).</summary>
        private void ClearHover()
        {
            for (int k = 0; k < nodes.Count; k++)
                if (nodes[k].Hover != null) nodes[k].Hover.Clear();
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
            foreach (SkillBranch branch in new[] { SkillBranch.Mobility, SkillBranch.Expansion, SkillBranch.Clash, SkillBranch.Protection })
            {
                Vector2 d = SkillTreeLayout.Direction(branch);
                if (d.x * x > 0f && d.y * y > 0f) return UiKit.Lighten(SkillTreeArt.BranchColor(branch), 0.12f);
            }
            return UiKit.Light;
        }

        /// <summary>The emblem in the middle: central-medallion-conquest.png, else a drawn disc with one dot per branch.</summary>
        private void BuildCoreEmblem()
        {
            Transform core = emblem;   // everything below goes in the holder that breathes (it hides the field on purpose)
            Texture2D texture = SkillTreeArt.Core;
            if (texture != null)
            {
                RectTransform rt = UiKit.Rect("Emblem", core);
                UiKit.Stretch(rt);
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

        /// <summary>One connector per prerequisite of the node, or one to the core when it has none.</summary>
        private void AddLinks(RectTransform layer, SkillNode node)
        {
            int made = 0;
            for (int r = 0; node.Requires != null && r < node.Requires.Count; r++)
            {
                string parentId = node.Requires[r];
                if (parentId == null || SkillTree.Find(parentId) == null) continue;
                AddLink(layer, node, parentId);
                made++;
            }
            if (made == 0) AddLink(layer, node, null);
        }

        private void AddLink(RectTransform layer, SkillNode node, string parentId)
        {
            links.Add(new Link { Child = node, ParentId = parentId, Thickness = LinkFaint });
        }

        // ------------------------------------------------------------------------------------------------------------
        // Layout.

        /// <summary>
        /// The layout of the tree for an area of that size, and its default scale in 'zoom'. When the tree does not fit
        /// at its normal size it is drawn smaller, down to MinFit (a node stays easy to tap), and 'zoom' is lowered to
        /// match: the largest fitting size is found by steps of FitCoarseStep, then refined by steps of FitStep (each try
        /// only tests that size, FitProbePasses). Only when even MinFit is not enough does the tree keep its size and get
        /// larger than the area (the player zooms out or pans). A tree already enlarged for a small screen (zoom above 1)
        /// is never shrunk.
        /// </summary>
        public static SkillTreeLayoutResult FitTree(float viewWidth, float viewHeight, ref float zoom)
        {
            // The search costs a few dozen milliseconds on a phone (rule v2.8: 41 nodes, six branches): its result is kept
            // for the session, per tree area and starting zoom (the tree itself never changes while the game runs).
            var key = new Vector3Int(Mathf.RoundToInt(viewWidth), Mathf.RoundToInt(viewHeight), Mathf.RoundToInt(zoom * 1000f));
            if (fitCache.TryGetValue(key, out KeyValuePair<float, SkillTreeLayoutResult> cached))
            {
                zoom = cached.Key;
                return cached.Value;
            }
            SkillTreeLayoutResult result = SearchFit(viewWidth, viewHeight, ref zoom);
            if (fitCache.Count > 16) fitCache.Clear();
            fitCache[key] = new KeyValuePair<float, SkillTreeLayoutResult>(zoom, result);
            return result;
        }

        private static readonly Dictionary<Vector3Int, KeyValuePair<float, SkillTreeLayoutResult>> fitCache =
            new Dictionary<Vector3Int, KeyValuePair<float, SkillTreeLayoutResult>>();

        private static SkillTreeLayoutResult SearchFit(float viewWidth, float viewHeight, ref float zoom)
        {
            IReadOnlyList<SkillNode> all = SkillTree.Nodes;
            SkillTreeLayoutResult result = SkillTreeLayout.Compute(all, viewWidth / zoom, viewHeight / zoom, FitProbePasses);
            if (result.Fits) return result;
            if (zoom > 1.001f) return SkillTreeLayout.Compute(all, viewWidth / zoom, viewHeight / zoom);
            float found = -1f;
            SkillTreeLayoutResult best = null;
            for (float fit = 1f - FitCoarseStep; fit >= MinFit - 1e-4f; fit -= FitCoarseStep)
            {
                SkillTreeLayoutResult smaller = SkillTreeLayout.Compute(all, viewWidth / (zoom * fit), viewHeight / (zoom * fit), FitProbePasses);
                if (!smaller.Fits) continue;
                found = fit;
                best = smaller;
                break;
            }
            if (best == null)
            {
                // MinFit itself when the coarse steps jumped over it.
                float last = 1f - FitCoarseStep * Mathf.Floor((1f - MinFit) / FitCoarseStep + 1e-3f);
                if (last > MinFit + 1e-4f)
                {
                    SkillTreeLayoutResult atMin = SkillTreeLayout.Compute(all, viewWidth / (zoom * MinFit), viewHeight / (zoom * MinFit), FitProbePasses);
                    if (atMin.Fits)
                    {
                        zoom *= MinFit;
                        return atMin;
                    }
                }
                return SkillTreeLayout.Compute(all, viewWidth / zoom, viewHeight / zoom);
            }
            for (float fit = found + FitCoarseStep - FitStep; fit > found + 1e-4f; fit -= FitStep)
            {
                SkillTreeLayoutResult larger = SkillTreeLayout.Compute(all, viewWidth / (zoom * fit), viewHeight / (zoom * fit), FitProbePasses);
                if (!larger.Fits) continue;
                found = fit;
                best = larger;
                break;
            }
            zoom *= found;
            return best;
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

            // The view starts over: the default scale, centred on the core as far as the clamp allows; the zoom goes
            // from the whole tree to a close-up.
            defaultScale = zoom;
            SkillTreeView.ScaleRange(defaultScale, layout.ContentSize, view.size, out minScale, out maxScale);
            gestures.ResetPointers();
            ResetView();
        }

        /// <summary>
        /// The direction of a connector's end: its chord leaning toward the corner of the branch. The lean fades when
        /// the chord runs against that corner (a link between two branches), so it never makes a loop.
        /// </summary>
        private static Vector2 Lean(Vector2 chord, Vector2 corner)
        {
            float along = Mathf.Clamp01(Vector2.Dot(chord, corner));
            return (chord + corner * (LinkBend * Mathf.Lerp(0.35f, 1f, along))).normalized;
        }

        private static Vector2 Turn(Vector2 v, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static float NodeRadius(SkillNode node)
        {
            return (node != null && node.UnlocksSkill ? SkillTreeNodeView.BigSize : SkillTreeNodeView.SmallSize) * 0.5f;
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
        /// Paints the picture of the connectors again (SkillTreeLiquid) from the layout and the state of each node. A
        /// connector is a Bezier curve that leaves its parent and reaches its node leaning toward the corner of their
        /// branch (so a branch reads as a bundle of S shaped tubes). A node without prerequisite hangs from the ring of
        /// the core emblem: the root connectors of one branch leave the ring from the same point, as one trunk that
        /// forks. Every node also gets a rim of paint its connectors melt into.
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
                Vector2 leanEnd = SkillTreeLayout.Direction(link.Child.Branch).normalized;
                Vector2 start, leave;
                float trimStart;
                if (link.ParentId == null || !layout.Positions.TryGetValue(link.ParentId, out start))
                {
                    Vector2 trunk = trunks.TryGetValue(link.Child.Branch, out Vector2 sum) && sum.sqrMagnitude > 1e-4f ? sum.normalized : leanEnd;
                    start = layout.Core + trunk * RingRadius;
                    leave = trunk;
                    trimStart = RingHalfWidth;
                }
                else
                {
                    SkillNode parent = SkillTree.Find(link.ParentId);
                    Vector2 leanStart = parent != null ? SkillTreeLayout.Direction(parent.Branch).normalized : leanEnd;
                    Vector2 chord = end - start;
                    leave = chord.sqrMagnitude > 1e-4f ? Lean(chord.normalized, leanStart) : leanStart;
                    trimStart = NodeRadius(parent);
                    if (start.y - end.y > chord.magnitude * 0.3f) trimStart += CostTrim;
                }
                Vector2 delta = end - start;
                float distance = delta.magnitude;
                if (!(distance > 1f)) continue;
                Vector2 arrive = Lean(delta / distance, leanEnd);
                float trimEnd = NodeRadius(link.Child);
                if (end.y - start.y > distance * 0.3f) trimEnd += CostTrim;
                // The same turn at both ends makes an S; mirrored between the left and the right half of the tree.
                float wave = LinkWave * (leanEnd.x * leanEnd.y > 0f ? 1f : -1f);
                if (link.ParentId != null) leave = Turn(leave, wave);
                arrive = Turn(arrive, wave);
                float handle = distance * LinkHandle;
                curves.Add(new SkillTreeCurve
                {
                    P0 = start,
                    P1 = start + leave * handle,
                    P2 = end - arrive * handle,
                    P3 = end,
                    HalfWidth = link.Thickness * 0.5f,
                    EndFlare = LinkFlare,
                    TrimStart = trimStart,
                    TrimEnd = trimEnd,
                    Color = link.Color,
                    Glow = link.Glow,
                    Gloss = link.Gloss,
                    // The root connectors of a branch fork at the ring: one pearl each, away from the fork.
                    SingleBead = link.ParentId == null,
                    BeadShift = link.ParentId == null ? 0.16f : 0f,
                });
            }

            // The rims: one around every node, in the paint of its state, and the ring of the core emblem.
            rims.Clear();
            for (int k = 0; k < nodes.Count; k++)
            {
                SkillNode node = nodes[k].Node;
                if (!layout.Positions.TryGetValue(node.Id, out Vector2 at)) continue;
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

            for (int k = 0; k < nodes.Count; k++) nodes[k].Refresh();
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

        private void OnBack()
        {
            if (HandleBack()) return;
            if (Root != null) Root.CloseSkillTree();
        }

        /// <summary>The Buy button of the card: buys the node; SkillProgress.Changed redraws everything.</summary>
        private void OnBuy(SkillNode node)
        {
            if (node == null || !SkillProgress.Buy(node)) return;
            card.Close();
            if (nodeById.TryGetValue(node.Id, out SkillTreeNodeView view)) view.Pop();
        }

        /// <summary>
        /// The Refund button of the card of an owned node. A node no other owned node needs is refunded at once and its
        /// card closes; else the confirmation lists everything that goes with it, over the card.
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
            card.Close();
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
