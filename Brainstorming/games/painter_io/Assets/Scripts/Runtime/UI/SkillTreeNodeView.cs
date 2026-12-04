// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): one round node. A transparent button (the tap area,
// larger than the picture, so every node can be tapped in every state) holding: a soft glow, the skill icon masked to
// its disc, the ring tinted with the branch color (node-frame.png, never masked), a padlock when locked, a check mark
// when owned and a small cost label (credit token and number) while the node is not owned.
//
// States (SkillProgress.StateOf and CanBuy): owned = bright ring and glow in the branch color, check mark; available =
// branch colored ring, and when affordable a pulsing glow and a saffron cost; locked = grey ring, dimmed icon under a
// grey veil (the desaturated look, without shader) and a padlock.
//
// Rule v2.13 (evolving skills, EVOLVING_SKILLS section 7): an EVOLVING node is EvolvingScale (1.12) times larger and wears
// a scalloped gold crown that is its level gauge (design B5, SkillTreeCrown: one fifth lit per level, full from level 5
// and at the safety stop, a pale metal line where unlit, the same gold on every branch). Of level 1 or more it carries a level badge
// in place of the check mark (a pill in the lightened branch color on the crown at the lower right: the level number,
// "MAX" at the safety stop); its cost label sits on the bottom of the crown, just under the badge. An owned evolving node
// whose next level is affordable keeps its owned look and also shows the affordable language (the pulsing glow and the
// saffron cost of its next level). A node with pictures in several strengths shows the picture of its level: Refresh
// swaps the texture of its icon and lights the crown, nothing is rebuilt.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class SkillTreeNodeView
    {
        /// <summary>Outer diameter of the ring: the node that unlocks a skill, and its upgrades (reference units).</summary>
        public const float BigSize = 132f;
        public const float SmallSize = 112f;
        /// <summary>Side of the tap area (below SkillTreeLayout.MinSpacing, so two tap areas never overlap).</summary>
        public const float HitSize = 144f;
        public const float CostHeight = 38f;
        /// <summary>
        /// Rule v2.13: the level badge. Its height and font (44 and 34 units: at the opening scale of a 1080 x 1920 phone,
        /// 0.835, the digits are about 28 px tall), the width of a one digit badge, what each further character adds,
        /// and where its centre sits from the node's centre (a share of the ring's diameter, right and down: on the crown
        /// at the lower right, as in the designer's mockup B5).
        /// </summary>
        public const float BadgeHeight = 44f, BadgeMinWidth = 48f, BadgeCharWidth = 20f, BadgeOffset = 0.34f;
        public const int BadgeFontSize = 34;
        /// <summary>
        /// Design B5 (designer, 2026-12-04): an evolving node is EvolvingScale times the size of a unique node and wears a
        /// scalloped crown that is its level gauge (SkillTreeCrown). Its cost label sits lower, on the bottom of the crown
        /// (CostDrop of the ring's radius below the centre), just under the badge.
        /// </summary>
        public const float EvolvingScale = 1.12f, CostDrop = 1.1f;

        /// <summary>Outer diameter of a node's ring: BigSize, EvolvingScale times that for an evolving node.</summary>
        public static float SizeOf(SkillNode node) => node != null && node.IsEvolving ? BigSize * EvolvingScale : BigSize;

        /// <summary>
        /// The radius a node takes on screen: its ring, or for an evolving node the outer edge of its crown's line (the
        /// glow of the lit scallops reaches a little further, SkillTreeCrown.GlowOuterRadius).
        /// </summary>
        public static float FootprintOf(SkillNode node)
        {
            float radius = SizeOf(node) * 0.5f;
            return node != null && node.IsEvolving ? SkillTreeCrown.LineOuterRadius(radius) : radius;
        }

        public readonly SkillNode Node;
        public readonly RectTransform Root;
        /// <summary>Whether the pointer is over the node's tap area (the screen shows the node's tooltip after a moment).</summary>
        public readonly UiHover Hover;
        /// <summary>Half the diameter of the ring, in the node's own units.</summary>
        public readonly float Radius;

        private readonly RectTransform visual, costPill, badge;
        private readonly Image glow, veil, checkDisc, costBg, badgeFace;
        private readonly Graphic icon, frame, padlock, costToken;
        private readonly Text costText, badgeText;
        private readonly SkillTreeCrown crown;
        private readonly Color branchColor;
        private readonly float phase;
        private float pop;
        private bool affordable;
        private string iconFile;

        public SkillTreeNodeView(Transform parent, SkillNode node, Action<SkillNode> onTap)
        {
            Node = node;
            branchColor = SkillTreeArt.BranchColor(node.Branch);
            // Rule v2.13: every node is the one node of its line (SmallSize was the upgrades' size); design B5: an evolving
            // node is EvolvingScale times larger.
            float size = SizeOf(node);
            phase = ((node.Id.GetHashCode() & 0x7FFFFFFF) % 628) * 0.01f;

            Button button = UiKit.Btn(parent, "Node " + node.Id, new Vector2(HitSize, HitSize), new Color(1f, 1f, 1f, 0f), HitSize * 0.5f, 0,
                                      UiKit.Light, () => onTap?.Invoke(node), out _);
            Root = (RectTransform)button.transform;
            UiKit.Place(Root, Vector2.zero, Vector2.zero, new Vector2(HitSize, HitSize));
            Hover = Root.gameObject.AddComponent<UiHover>();
            Radius = size * 0.5f;

            visual = UiKit.Rect("Visual", Root);
            UiKit.Place(visual, UiKit.Center, Vector2.zero, new Vector2(size, size));

            glow = UiKit.Img(visual, "Glow", SkillTreeArt.GlowSprite, UiKit.WithAlpha(branchColor, 0f));
            UiKit.Place(glow.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size * 1.8f, size * 1.8f));

            // Design B5: the crown of an evolving node (its level gauge), under the disc and the ring.
            if (node.IsEvolving)
            {
                RectTransform crownRect = UiKit.Rect("Crown", visual);
                float reach = 2f * SkillTreeCrown.GlowOuterRadius(size * 0.5f);
                UiKit.Place(crownRect, UiKit.Center, Vector2.zero, new Vector2(reach, reach));
                crownRect.gameObject.AddComponent<CanvasRenderer>();
                crown = crownRect.gameObject.AddComponent<SkillTreeCrown>();
                crown.raycastTarget = false;
                crown.NodeRadius = size * 0.5f;
            }

            float discSize = SkillTreeArt.DiscDiameter(size);
            int level = SkillProgress.LevelOf(node);
            SkillTreeArt.AddSkillDisc(visual, node, level, discSize, branchColor, out icon);
            iconFile = SkillTreeArt.NodeIconFile(node, level);
            veil = UiKit.Img(visual, "Veil", UiKit.CircleSprite, new Color(0.24f, 0.27f, 0.36f, 0.46f));
            UiKit.Place(veil.rectTransform, UiKit.Center, Vector2.zero, new Vector2(discSize, discSize));
            frame = SkillTreeArt.AddFrame(visual, size, branchColor);

            padlock = SkillTreeArt.AddLock(visual, "Lock", size * 0.44f);
            padlock.rectTransform.anchoredPosition = new Vector2(size * 0.34f, size * 0.34f);

            checkDisc = UiKit.Img(visual, "Check", UiKit.CircleSprite, UiKit.Lighten(branchColor, 0.3f));
            UiKit.Place(checkDisc.rectTransform, UiKit.Center, new Vector2(size * 0.34f, -size * 0.34f), new Vector2(size * 0.36f, size * 0.36f));
            UiKit.AddShadow(checkDisc.gameObject);
            Image checkMark = UiKit.Img(checkDisc.transform, "Mark", TraitIcons.Check, UiKit.Navy);
            UiKit.Place(checkMark.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size * 0.27f, size * 0.27f));

            // Cost label: a dark pill over the bottom of the ring, the credit token and the number.
            costBg = UiKit.Rounded(visual, "Cost", UiKit.WithAlpha(UiKit.Navy, 0.94f), CostHeight * 0.5f);
            costPill = costBg.rectTransform;
            // Design B5: on an evolving node it sits on the bottom of the crown, just under the badge.
            float costY = node.IsEvolving ? -size * 0.5f * CostDrop : -size * 0.5f + 2f;
            UiKit.Place(costPill, UiKit.Center, new Vector2(0f, costY), new Vector2(84f, CostHeight));
            costToken = SkillTreeArt.AddCredit(costPill, "Token", 30f);
            costToken.rectTransform.anchoredPosition = new Vector2(-20f, 0f);
            costText = UiKit.Label(costPill, "Number", 28, UiKit.Saffron, TextAnchor.MiddleCenter, false);
            UiKit.Place(costText.rectTransform, UiKit.Center, new Vector2(16f, 1f), new Vector2(44f, CostHeight));
            costText.text = node.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture);

            // Rule v2.13: the level badge of an evolving node (a navy edge, a face in the lightened branch color, the
            // level or "MAX" in navy), on the crown at the lower right of the ring.
            badge = UiKit.Rect("Badge", visual);
            UiKit.Place(badge, UiKit.Center, new Vector2(size * BadgeOffset, -size * BadgeOffset), new Vector2(BadgeMinWidth, BadgeHeight));
            Image badgeEdge = UiKit.Rounded(badge, "Edge", UiKit.WithAlpha(UiKit.Navy, 0.95f), BadgeHeight * 0.5f + 4f);
            UiKit.Stretch(badgeEdge.rectTransform);
            badgeEdge.rectTransform.offsetMin = new Vector2(-4f, -4f);
            badgeEdge.rectTransform.offsetMax = new Vector2(4f, 4f);
            UiKit.AddShadow(badgeEdge.gameObject);
            badgeFace = UiKit.Rounded(badge, "Face", UiKit.Lighten(branchColor, 0.3f), BadgeHeight * 0.5f);
            UiKit.Stretch(badgeFace.rectTransform);
            badgeText = UiKit.Label(badge, "Level", BadgeFontSize, UiKit.Navy, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch(badgeText.rectTransform);
            badgeText.rectTransform.offsetMin = new Vector2(0f, 1f);
            badge.gameObject.SetActive(false);

            Refresh();
        }

        /// <summary>Design B5: the crown (level gauge) of an evolving node, null on a unique node.</summary>
        public SkillTreeCrown Crown => crown;

        /// <summary>The text of the level badge ("3", "MAX"), null while no badge shows (a unique node, level 0).</summary>
        public string BadgeText => badge.gameObject.activeSelf ? badgeText.text : null;

        /// <summary>The level badge (tests: it never takes a tap from its node, every Graphic of it is non interactive).</summary>
        public RectTransform BadgeRect => badge;

        /// <summary>The picture file the node shows for its level (null when it shows the icon of its skill).</summary>
        public string IconFile => iconFile;

        /// <summary>The texture of the node's icon (null when it shows a drawn shape or a letter).</summary>
        public Texture IconTexture => icon is RawImage raw ? raw.texture : null;

        /// <summary>True while the cost label shows (a node not owned, or an owned evolving node whose next level is affordable).</summary>
        public bool CostShown => costPill.gameObject.activeSelf;

        /// <summary>True while the check mark shows (an owned unique node).</summary>
        public bool CheckShown => checkDisc.gameObject.activeSelf;

        /// <summary>The state drawn by the last Refresh.</summary>
        public SkillState State { get; private set; }

        /// <summary>True when the last Refresh found one more level buyable (SkillProgress.CanBuy: available, or owned evolving under its stop, and affordable).</summary>
        public bool Affordable => affordable;

        /// <summary>Moves the node (centre measured from the bottom left corner of its parent).</summary>
        public void SetPosition(Vector2 position)
        {
            Root.anchoredPosition = position;
        }

        /// <summary>Redraws the node from SkillProgress.</summary>
        public void Refresh()
        {
            State = SkillProgress.StateOf(Node);
            affordable = SkillProgress.CanBuy(Node);
            bool owned = State == SkillState.Owned, locked = State == SkillState.Locked;
            int level = SkillProgress.LevelOf(Node);

            // Rule v2.13: the picture of the level (only the texture changes) and the level badge.
            string file = SkillTreeArt.NodeIconFile(Node, level);
            if (file != iconFile && icon is RawImage raw)
            {
                Texture2D texture = file != null ? SkillTreeArt.Load(SkillTreeArt.IconFolder + file) : null;
                if (texture != null)
                {
                    raw.texture = texture;
                    iconFile = file;
                }
            }
            string mark = SkillTreeFormat.Badge(Node, level);
            badge.gameObject.SetActive(mark != null);
            if (mark != null)
            {
                badgeText.text = mark;
                bool word = mark.Length > 2;   // "MAX": a smaller font, so the badge stays a tag on the ring
                badgeText.fontSize = word ? BadgeFontSize - 6 : BadgeFontSize;
                float width = Mathf.Max(BadgeMinWidth, 24f + mark.Length * (word ? BadgeCharWidth - 2f : BadgeCharWidth));
                badge.sizeDelta = new Vector2(width, BadgeHeight);
                // A wide badge moves left so it stays over the node's tap area (a tap on it opens the card).
                float size = Radius * 2f;
                float x = Mathf.Min(size * BadgeOffset, HitSize * 0.5f - width * 0.5f + 4f);
                badge.anchoredPosition = new Vector2(x, -size * BadgeOffset);
                badgeFace.color = UiKit.Lighten(branchColor, Node.IsAtStop(level) ? 0.5f : 0.3f);
            }

            // Design B5: the gauge (one fifth per level, full from level 5 and at the stop), dimmed with a locked node.
            if (crown != null)
            {
                crown.SetLit(SkillTreeCrown.LitFor(Node, level));
                crown.color = locked ? new Color(0.62f, 0.64f, 0.72f, 0.75f) : Color.white;
            }

            veil.enabled = locked;
            padlock.enabled = locked;
            checkDisc.gameObject.SetActive(owned && mark == null);
            // An owned evolving node whose next level is affordable shows its price too (the affordable language).
            costPill.gameObject.SetActive(!owned || affordable);
            if (icon != null)
            {
                // A texture keeps its own colors (white tint); a drawn shape or a letter keeps the branch color.
                Color full = icon is RawImage ? Color.white : UiKit.Lighten(branchColor, 0.25f);
                icon.color = locked ? new Color(full.r * 0.66f, full.g * 0.66f, full.b * 0.72f, 1f)
                           : owned || affordable ? full
                           : new Color(full.r * 0.86f, full.g * 0.86f, full.b * 0.88f, 1f);
            }
            if (owned)
            {
                frame.color = UiKit.Lighten(branchColor, 0.35f);
                glow.color = UiKit.WithAlpha(branchColor, 0.5f);
                costText.color = UiKit.Saffron;   // shown only while the next level is affordable
                costToken.color = Color.white;
                costBg.color = UiKit.WithAlpha(UiKit.Navy, 0.94f);
            }
            else if (locked)
            {
                frame.color = SkillTreeArt.LockedColor;
                glow.color = UiKit.WithAlpha(branchColor, 0f);
                costText.color = UiKit.WithAlpha(UiKit.Light, 0.55f);
                costToken.color = new Color(0.6f, 0.6f, 0.66f, 0.85f);
                costBg.color = UiKit.WithAlpha(UiKit.Navy, 0.8f);
            }
            else
            {
                frame.color = affordable ? branchColor : UiKit.Darken(branchColor, 0.22f);
                glow.color = UiKit.WithAlpha(branchColor, affordable ? 0.35f : 0f);
                costText.color = affordable ? UiKit.Saffron : UiKit.WithAlpha(UiKit.Light, 0.8f);
                costToken.color = Color.white;
                costBg.color = UiKit.WithAlpha(UiKit.Navy, 0.94f);
            }
            if (costToken is Image) costToken.color = locked ? SkillTreeArt.LockedColor : UiKit.Saffron;   // the drawn coin is a white mask
            glow.enabled = glow.color.a > 0.01f;
        }

        /// <summary>A short bounce (the node was just bought).</summary>
        public void Pop()
        {
            pop = 1f;
        }

        /// <summary>
        /// Designer request of 2026-12-04: the node under the pointer (or whose card is open) grows by HoverZoom, eased
        /// over HoverZoomSeconds both ways. The screen sets Highlighted.
        /// </summary>
        public const float HoverZoom = 0.3f, HoverZoomSeconds = 0.22f;

        /// <summary>True while the node is the one under the pointer or the one whose card is open (set by the screen).</summary>
        public bool Highlighted { get; set; }

        /// <summary>The eased share of the hover zoom now, 0 to 1 (tests).</summary>
        public float HoverShare => hoverZoom * hoverZoom * (3f - 2f * hoverZoom);

        private float hoverZoom;   // linear progress of the hover zoom, 0 to 1

        /// <summary>A node that was hidden grows from AppearScale to its size over AppearSeconds when it is revealed.</summary>
        public const float AppearSeconds = 0.28f, AppearScale = 0.55f;

        private float appear;      // 1 right after Appear, down to 0

        /// <summary>The node was just revealed (the line of the node under the pointer): it grows into place.</summary>
        public void Appear()
        {
            appear = 1f;
        }

        /// <summary>Pulse of an affordable node, the bounce of Pop and the hover zoom. 'clock' is the screen's running time.</summary>
        public void Tick(float dt, float clock)
        {
            float scale = 1f;
            hoverZoom = Mathf.MoveTowards(hoverZoom, Highlighted ? 1f : 0f, dt / HoverZoomSeconds);
            scale += HoverZoom * HoverShare;
            if (pop > 0f)
            {
                pop = Mathf.Max(0f, pop - dt / 0.45f);
                scale += 0.22f * Mathf.Sin(pop * Mathf.PI);
            }
            if (affordable)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(clock * 3.4f + phase);
                scale += 0.035f * wave;
                glow.color = UiKit.WithAlpha(branchColor, 0.25f + 0.4f * wave);
                float g = 1f + 0.1f * wave;
                glow.rectTransform.localScale = new Vector3(g, g, 1f);
            }
            if (appear > 0f)
            {
                appear = Mathf.Max(0f, appear - dt / AppearSeconds);
                scale *= Mathf.Lerp(1f, AppearScale, appear * appear);
            }
            visual.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
