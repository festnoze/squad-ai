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
// Screen sizes: the layout is recomputed whenever the tree area changes. Nodes never shrink: when the area is too small
// the content becomes larger than the area and is dragged (ScrollRect, both axes). On screens where the canvas scale
// makes a node physically too small to tap (a phone held in landscape), the whole tree is enlarged (TreeZoom) and then
// scrolls the same way.
//
// Everything is redrawn at once on SkillProgress.Changed (purchase, refund, campaign change).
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
        /// <summary>A tree too large for the screen is drawn smaller, by steps of FitStep, down to MinFit times its size, before it scrolls.</summary>
        public const float MinFit = 0.8f, FitStep = 0.03f;
        /// <summary>Mouse wheel speed in canvas units per notch.</summary>
        public const float WheelSensitivity = 60f;
        /// <summary>The background is drawn a little larger than the canvas, so it can be shifted under the core emblem.</summary>
        public const float BackgroundOverscan = 1.12f;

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
        private readonly ScrollRect scroll;
        private readonly List<SkillTreeNodeView> nodes = new List<SkillTreeNodeView>();
        private readonly Dictionary<string, SkillTreeNodeView> nodeById = new Dictionary<string, SkillTreeNodeView>(StringComparer.Ordinal);
        private readonly List<Link> links = new List<Link>();
        private readonly SkillTreeCard card;
        private readonly GameObject refundOverlay;
        private readonly RectTransform refundDialog;
        private readonly Text refundTitle, refundWarning, refundConfirmLabel, refundCancelLabel;

        private SkillTreeLayoutResult layout;
        private Vector2 viewSeen = new Vector2(-1f, -1f);
        private Vector2 canvasSeen = new Vector2(-1f, -1f);
        private float zoomSeen = -1f;
        private bool stateDirty = true;
        private int creditsShown = -1;
        private float creditsPulse;
        private float clock;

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

            // Second row: the credits available (always visible) and Refund.
            Image pill = UiKit.Rounded(Safe, "Credits", UiKit.WithAlpha(UiKit.Navy, 0.82f), 44f);
            creditsPill = pill.rectTransform;
            UiKit.Place(creditsPill, UiKit.TopLeft, new Vector2(24f + 200f, -186f), new Vector2(400f, 88f));
            Graphic token = SkillTreeArt.AddCredit(creditsPill, "Token", 68f);
            token.rectTransform.anchorMin = token.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            token.rectTransform.anchoredPosition = new Vector2(52f, 0f);
            creditsText = UiKit.Label(creditsPill, "Text", 46, UiKit.Saffron, TextAnchor.MiddleLeft, false);
            SkillTreeCard.Fit(creditsText, 28, 46);
            UiKit.Stretch(creditsText.rectTransform);
            creditsText.rectTransform.offsetMin = new Vector2(100f, 0f);
            creditsText.rectTransform.offsetMax = new Vector2(-20f, 0f);
            refundButton = UiKit.Btn(Safe, "Refund", new Vector2(330f, 84f), UiKit.NavyLight, 42f, 36, UiKit.Light, OpenRefund, out refundLabel);
            UiKit.Place((RectTransform)refundButton.transform, UiKit.TopRight, new Vector2(-(24f + 165f), -186f), new Vector2(330f, 84f));

            // The tree area: a transparent hit image (a drag that starts between two nodes still scrolls), a rect mask, the content.
            Image hit = UiKit.Img(Safe, "Viewport", null, new Color(1f, 1f, 1f, 0f), true);
            hit.canvasRenderer.cullTransparentMesh = false;
            viewport = hit.rectTransform;
            UiKit.Stretch(viewport);
            viewport.offsetMin = new Vector2(0f, BottomMargin);
            viewport.offsetMax = new Vector2(0f, -HeaderHeight);
            hit.gameObject.AddComponent<RectMask2D>();
            content = UiKit.Rect("Content", viewport);
            UiKit.Place(content, UiKit.Center, Vector2.zero, new Vector2(UiKit.RefWidth, UiKit.RefHeight - HeaderHeight));
            scroll = hit.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.1f;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = WheelSensitivity;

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

            card = new SkillTreeCard(Safe, OnBuy);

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

            SkillProgress.Changed += OnSkillsChanged;
            Relabel();
        }

        /// <summary>True while the card of a node is open.</summary>
        public bool CardOpen => card != null && card.IsOpen;

        /// <summary>True while the refund confirmation is open.</summary>
        public bool RefundConfirmationOpen => refundOverlay != null && refundOverlay.activeSelf;

        /// <summary>The node views, in table order (tests, probes).</summary>
        internal IReadOnlyList<SkillTreeNodeView> Nodes => nodes;

        /// <summary>The last computed layout (null before the screen was shown once).</summary>
        internal SkillTreeLayoutResult Layout => layout;

        /// <summary>
        /// Escape / Android back: closes the refund confirmation, else the node card. False when neither was open (the
        /// caller then closes the screen).
        /// </summary>
        public bool HandleBack()
        {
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

        /// <summary>Opens the card of a node (what a tap on it does).</summary>
        public void OpenCard(SkillNode node)
        {
            if (node == null || RefundConfirmationOpen) return;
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
            creditsShown = -1;
            stateDirty = true;
            if (Visible) RefreshState();
        }

        protected override void OnShow()
        {
            card.Close();
            CancelRefund();
            viewSeen = new Vector2(-1f, -1f);   // lay the tree out again on the first tick
            creditsShown = -1;
            RefreshState();
        }

        protected override void OnHide()
        {
            card.Close();
            CancelRefund();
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
            if (stateDirty) RefreshState();
            ShowPaintedLinks();
            if (linksDirty) PaintLinks();
            for (int k = 0; k < nodes.Count; k++) nodes[k].Tick(dt, clock);

            Rect safe = Safe.rect;
            card.Tick(dt, safe);
            float fit = Mathf.Min(1f, Mathf.Max(0.01f, (safe.width - 40f) / 880f), Mathf.Max(0.01f, (safe.height - 40f) / 580f));
            refundDialog.localScale = new Vector3(fit, fit, 1f);

            if (creditsPulse > 0f) creditsPulse = Mathf.Max(0f, creditsPulse - dt / 0.4f);
            float cs = 1f + 0.14f * Mathf.Sin(creditsPulse * Mathf.PI);
            creditsPill.localScale = new Vector3(cs, cs, 1f);
            float breath = 1f + 0.02f * Mathf.Sin(clock * 1.7f);
            emblem.localScale = new Vector3(breath, breath, 1f);   // the ring stays still: the connectors end on it
            coreGlow.color = new Color(0.62f, 0.86f, 1f, 0.26f + 0.08f * Mathf.Sin(clock * 1.7f));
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

        /// <summary>The emblem in the middle: core-four-biomes.png, else a drawn disc with one dot per branch.</summary>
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
            foreach (SkillBranch branch in new[] { SkillBranch.Mobility, SkillBranch.Expansion, SkillBranch.Clash, SkillBranch.Protection })
            {
                Image dot = UiKit.Img(core, "Dot" + branch, UiKit.CircleSprite, SkillTreeArt.BranchColor(branch));
                UiKit.Place(dot.rectTransform, UiKit.Center, SkillTreeLayout.Direction(branch) * (size * 0.17f), new Vector2(size * 0.26f, size * 0.26f));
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
        /// The layout of the tree for an area of that size. When the tree does not fit at its normal size it is first
        /// drawn smaller, step by step down to MinFit (a node stays easy to tap), and 'zoom' is lowered to match; only
        /// when even that is not enough does it keep its size and scroll. A tree already enlarged for a small screen
        /// (zoom above 1) is never shrunk.
        /// </summary>
        public static SkillTreeLayoutResult FitTree(float viewWidth, float viewHeight, ref float zoom)
        {
            SkillTreeLayoutResult result = SkillTreeLayout.Compute(SkillTree.Nodes, viewWidth / zoom, viewHeight / zoom);
            if (result.Fits || zoom > 1.001f) return result;
            for (float fit = 1f - FitStep; fit >= MinFit - 1e-4f; fit -= FitStep)
            {
                SkillTreeLayoutResult smaller = SkillTreeLayout.Compute(SkillTree.Nodes, viewWidth / (zoom * fit), viewHeight / (zoom * fit));
                if (!smaller.Fits) continue;
                zoom *= fit;
                return smaller;
            }
            return result;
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

            // Scroll only along the axes where the content is larger than the area, and start centred on the core.
            float overX = layout.ContentSize.x * zoom - view.width, overY = layout.ContentSize.y * zoom - view.height;
            scroll.horizontal = overX > 1f;
            scroll.vertical = overY > 1f;
            scroll.StopMovement();
            Vector2 coreFromCentre = (layout.Core - layout.ContentSize * 0.5f) * zoom;
            float maxX = Mathf.Max(0f, overX * 0.5f), maxY = Mathf.Max(0f, overY * 0.5f);
            content.anchoredPosition = new Vector2(Mathf.Clamp(-coreFromCentre.x, -maxX, maxX), Mathf.Clamp(-coreFromCentre.y, -maxY, maxY));
            FitBackground(canvasSize);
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

        private void OpenRefund()
        {
            if (SkillProgress.CreditsSpent <= 0) return;
            card.Close();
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
    }
}
