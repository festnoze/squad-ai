// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): one round node. A transparent button (the tap area,
// larger than the picture, so every node can be tapped in every state) holding: a soft glow, the skill icon masked to
// its disc, the ring tinted with the branch color (node-frame.png, never masked), a padlock when locked, a check mark
// when owned and a small cost label (credit token and number) while the node is not owned.
//
// States (SkillProgress.StateOf and CanBuy): owned = bright ring and glow in the branch color, check mark; available =
// branch colored ring, and when affordable a pulsing glow and a saffron cost; locked = grey ring, dimmed icon under a
// grey veil (the desaturated look, without shader) and a padlock.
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

        public readonly SkillNode Node;
        public readonly RectTransform Root;
        /// <summary>Whether the pointer is over the node's tap area (the screen shows the node's tooltip after a moment).</summary>
        public readonly UiHover Hover;
        /// <summary>Half the diameter of the ring, in the node's own units.</summary>
        public readonly float Radius;

        private readonly RectTransform visual, costPill;
        private readonly Image glow, veil, checkDisc, costBg;
        private readonly Graphic icon, frame, padlock, costToken;
        private readonly Text costText;
        private readonly Color branchColor;
        private readonly float phase;
        private float pop;
        private bool affordable;

        public SkillTreeNodeView(Transform parent, SkillNode node, Action<SkillNode> onTap)
        {
            Node = node;
            branchColor = SkillTreeArt.BranchColor(node.Branch);
            float size = node.UnlocksSkill ? BigSize : SmallSize;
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

            float discSize = SkillTreeArt.DiscDiameter(size);
            SkillTreeArt.AddSkillDisc(visual, node, discSize, branchColor, out icon);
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
            UiKit.Place(costPill, UiKit.Center, new Vector2(0f, -size * 0.5f + 2f), new Vector2(84f, CostHeight));
            costToken = SkillTreeArt.AddCredit(costPill, "Token", 30f);
            costToken.rectTransform.anchoredPosition = new Vector2(-20f, 0f);
            costText = UiKit.Label(costPill, "Number", 28, UiKit.Saffron, TextAnchor.MiddleCenter, false);
            UiKit.Place(costText.rectTransform, UiKit.Center, new Vector2(16f, 1f), new Vector2(44f, CostHeight));
            costText.text = node.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture);

            Refresh();
        }

        /// <summary>The state drawn by the last Refresh.</summary>
        public SkillState State { get; private set; }

        /// <summary>True when the last Refresh found the node buyable (available and affordable).</summary>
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

            veil.enabled = locked;
            padlock.enabled = locked;
            checkDisc.gameObject.SetActive(owned);
            costPill.gameObject.SetActive(!owned);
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

        /// <summary>Pulse of an affordable node and the bounce of Pop. 'clock' is the screen's running time.</summary>
        public void Tick(float dt, float clock)
        {
            float scale = 1f;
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
            visual.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
