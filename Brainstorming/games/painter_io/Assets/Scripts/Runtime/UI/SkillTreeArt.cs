// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): its art. The images live in Resources/SkillTree (copies
// of ArtHandoff/SkillTree, the large icons resized to 512 px squares) and are loaded as plain Texture2D and shown with
// RawImage, so they need no sprite import settings. EVERY file is optional: a missing or unreadable one falls back to
// something drawn in code (TraitIcons shapes, a letter, a ring, a padlock, a coin, a flat line), never to an exception or
// an empty node. Also the four branch colors and the small drawn sprites of the screen (glow, padlock, coin).
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public static class SkillTreeArt
    {
        /// <summary>Resources folders of the screen's images.</summary>
        public const string Folder = "SkillTree/";
        public const string IconFolder = "SkillTree/Icons/";

        public const string BackgroundFile = "background-portrait";
        public const string CoreFile = "core-four-biomes";
        public const string CreditFile = "credit";
        public const string FrameFile = "node-frame";
        public const string LockFile = "lock";

        /// <summary>
        /// Width over height of the background picture (941 x 1672). A constant because the imported texture may be
        /// rescaled to a power of two, which loses the aspect.
        /// </summary>
        public const float BackgroundAspect = 941f / 1672f;
        /// <summary>The bright star of the background, in uv (from the bottom left): the core emblem is drawn over it.</summary>
        public static readonly Vector2 BackgroundStar = new Vector2(0.5f, 0.375f);

        /// <summary>node-frame.png: the outer radius of its ring and the radius of its hole, as shares of the image width.</summary>
        public const float FrameOuterShare = 0.383f;
        public const float FrameHoleShare = 0.3125f;
        /// <summary>The part of credit.png and lock.png their drawing fills (uv rectangle: the margins are cropped).</summary>
        public static readonly Rect CreditCrop = new Rect(0.144f, 0.151f, 0.69f, 0.69f);
        public static readonly Rect LockCrop = new Rect(0.195f, 0.205f, 0.6f, 0.6f);

        /// <summary>Fill of a node's disc, behind its icon.</summary>
        public static readonly Color DiscColor = new Color32(0x10, 0x19, 0x38, 0xFF);
        /// <summary>Ring, connector and texts of a locked node.</summary>
        public static readonly Color LockedColor = new Color32(0x6B, 0x76, 0x8E, 0xFF);

        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private static readonly HashSet<string> missing = new HashSet<string>(StringComparer.Ordinal);
        private static Sprite glow, padlock, coin;

        /// <summary>The color of a branch: Mobility #42C9FF, Expansion #44E7AE, Clash #FFC64B, Protection #7F8CFF.</summary>
        public static Color BranchColor(SkillBranch branch)
        {
            switch (branch)
            {
                case SkillBranch.Mobility: return new Color32(0x42, 0xC9, 0xFF, 0xFF);
                case SkillBranch.Expansion: return new Color32(0x44, 0xE7, 0xAE, 0xFF);
                case SkillBranch.Clash: return new Color32(0xFF, 0xC6, 0x4B, 0xFF);
                case SkillBranch.Protection: return new Color32(0x7F, 0x8C, 0xFF, 0xFF);
                default: return UiKit.Light;
            }
        }

        /// <summary>The icon file of a skill (a SkillIds constant), without folder or extension.</summary>
        public static string IconFile(string skill)
        {
            switch (skill)
            {
                case SkillIds.Conduction: return "conduction";
                case SkillIds.BoostBonus: return "boost";
                case SkillIds.Coalescence: return "coalescence";
                case SkillIds.Propagation: return "propagation";
                case SkillIds.Lasso: return "lasso";
                case SkillIds.ArcReach: return "arc-reach";
                case SkillIds.KillInheritance: return "inheritance";
                case SkillIds.ShieldBonus: return "shield";
                case SkillIds.SelfCross: return "selfcross";
                case SkillIds.KillSpeedBoost: return "killspeed";
                case SkillIds.KillShield: return "killshield";
                case SkillIds.BorderRide: return "border-speed-1";
                default: return string.IsNullOrEmpty(skill) ? "unknown" : skill.ToLowerInvariant();
            }
        }

        /// <summary>
        /// How much a skill icon is enlarged inside its disc: the icons delivered as 512 px squares keep a wide transparent
        /// margin (the resized ones were trimmed to their drawing), so they are zoomed to look as large as the others.
        /// </summary>
        public static float IconZoom(string skill)
        {
            switch (skill)
            {
                case SkillIds.SelfCross: return 1.2f;
                case SkillIds.KillSpeedBoost: return 1.15f;
                case SkillIds.KillShield: return 1.4f;
                case SkillIds.BorderRide: return 1.1f;
                default: return 1f;
            }
        }

        /// <summary>A texture of Resources (path without extension), cached. Null when missing or unreadable; never throws.</summary>
        public static Texture2D Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (textures.TryGetValue(path, out Texture2D cached) && cached != null) return cached;
            if (missing.Contains(path)) return null;
            Texture2D texture = null;
            try
            {
                texture = Resources.Load<Texture2D>(path);
                if (texture != null) texture.wrapMode = TextureWrapMode.Clamp;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Skill tree image " + path + " failed to load: " + e.Message);
                texture = null;
            }
            if (texture == null)
            {
                missing.Add(path);
                textures.Remove(path);
                return null;
            }
            textures[path] = texture;
            return texture;
        }

        /// <summary>The icon of a skill, null when its file is missing (see AddSkillDisc for the fallback).</summary>
        public static Texture2D SkillIcon(string skill) => Load(IconFolder + IconFile(skill));

        /// <summary>
        /// The icon file of a NODE when its skill has one picture per level, else null (the node then shows the icon of
        /// its skill). The border ride has three: "border-speed-1" to "border-speed-3", stronger at each level.
        /// </summary>
        public static string NodeIconFile(SkillNode node)
        {
            if (node == null) return null;
            if (node.Skill == SkillIds.BorderRide) return "border-speed-" + Mathf.Clamp(node.Level, 1, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>The icon of a node: its own picture when it has one and the file exists, else the icon of its skill.</summary>
        public static Texture2D NodeIcon(SkillNode node)
        {
            if (node == null) return null;
            string own = NodeIconFile(node);
            Texture2D texture = own != null ? Load(IconFolder + own) : null;
            return texture != null ? texture : SkillIcon(node.Skill);
        }

        public static Texture2D Background => Load(Folder + BackgroundFile);
        public static Texture2D Core => Load(IconFolder + CoreFile);
        public static Texture2D Credit => Load(IconFolder + CreditFile);
        public static Texture2D Frame => Load(IconFolder + FrameFile);
        public static Texture2D Lock => Load(IconFolder + LockFile);

        /// <summary>
        /// The procedural drawing of a skill without icon file (the drawings of the skills page, TraitIcons), or null when
        /// the skill has none: the node then shows the first letter of the skill.
        /// </summary>
        public static Sprite DrawnIcon(string skill)
        {
            try
            {
                return TraitIcons.PowerHasOwnShape(skill) ? TraitIcons.ForPower(skill) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Builders (every Graphic is non interactive).

        /// <summary>
        /// The round picture of a skill: a dark disc of the given diameter that masks the icon (aspect fit inside the
        /// circle). Without icon file: the drawn shape of the skill tinted with the branch color, else its first letter.
        /// 'icon' is the Graphic to dim for a locked node.
        /// </summary>
        public static Image AddSkillDisc(Transform parent, string skill, float diameter, Color branchColor, out Graphic icon)
        {
            return AddSkillDisc(parent, skill, SkillIcon(skill), diameter, branchColor, out icon);
        }

        /// <summary>The round picture of a NODE: as the skill's, with the node's own picture when it has one (NodeIcon).</summary>
        public static Image AddSkillDisc(Transform parent, SkillNode node, float diameter, Color branchColor, out Graphic icon)
        {
            return AddSkillDisc(parent, node.Skill, NodeIcon(node), diameter, branchColor, out icon);
        }

        private static Image AddSkillDisc(Transform parent, string skill, Texture2D texture, float diameter, Color branchColor, out Graphic icon)
        {
            Image disc = UiKit.Img(parent, "Disc", UiKit.CircleSprite, DiscColor);
            UiKit.Place(disc.rectTransform, UiKit.Center, Vector2.zero, new Vector2(diameter, diameter));
            if (texture != null)
            {
                // Only the skill icon is masked to the circle.
                Mask mask = disc.gameObject.AddComponent<Mask>();
                mask.showMaskGraphic = true;
                RawImage raw = AddRaw(disc.transform, "Icon", texture, Color.white);
                float side = diameter * 0.94f;
                UiKit.Place(raw.rectTransform, UiKit.Center, Vector2.zero, new Vector2(side, side));
                float zoom = Mathf.Max(1f, IconZoom(skill));
                raw.uvRect = new Rect(0.5f - 0.5f / zoom, 0.5f - 0.5f / zoom, 1f / zoom, 1f / zoom);
                icon = raw;
                return disc;
            }
            Sprite drawn = DrawnIcon(skill);
            if (drawn != null)
            {
                Image shape = UiKit.Img(disc.transform, "Icon", drawn, UiKit.Lighten(branchColor, 0.25f));
                UiKit.Place(shape.rectTransform, UiKit.Center, Vector2.zero, new Vector2(diameter * 0.6f, diameter * 0.6f));
                icon = shape;
                return disc;
            }
            Text letter = UiKit.Label(disc.transform, "Icon", Mathf.RoundToInt(diameter * 0.5f), UiKit.Lighten(branchColor, 0.25f),
                                      TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch(letter.rectTransform);
            letter.text = Letter(skill);
            icon = letter;
            return disc;
        }

        /// <summary>The first letter of a skill id ("?" for an empty one).</summary>
        public static string Letter(string skill)
        {
            return string.IsNullOrEmpty(skill) ? "?" : skill.Substring(0, 1).ToUpperInvariant();
        }

        /// <summary>
        /// The ring around a node, 'diameter' across its outer edge and tinted: node-frame.png (never masked), else a
        /// drawn ring.
        /// </summary>
        public static Graphic AddFrame(Transform parent, float diameter, Color tint)
        {
            Texture2D texture = Frame;
            if (texture != null)
            {
                RawImage raw = AddRaw(parent, "Frame", texture, tint);
                float side = diameter / (2f * FrameOuterShare);
                UiKit.Place(raw.rectTransform, UiKit.Center, Vector2.zero, new Vector2(side, side));
                return raw;
            }
            Image ring = UiKit.Img(parent, "Frame", UiKit.RingSprite, tint);
            UiKit.Place(ring.rectTransform, UiKit.Center, Vector2.zero, new Vector2(diameter, diameter));
            return ring;
        }

        /// <summary>The diameter of the disc that tucks under a frame of the given outer diameter.</summary>
        public static float DiscDiameter(float frameDiameter)
        {
            return frameDiameter * (FrameHoleShare + 0.02f) / FrameOuterShare;
        }

        /// <summary>The credit token, 'size' across: credit.png, else a drawn saffron coin.</summary>
        public static Graphic AddCredit(Transform parent, string name, float size)
        {
            Texture2D texture = Credit;
            Graphic g;
            if (texture != null)
            {
                RawImage raw = AddRaw(parent, name, texture, Color.white);
                raw.uvRect = CreditCrop;
                g = raw;
            }
            else g = UiKit.Img(parent, name, CoinSprite, UiKit.Saffron);
            UiKit.Place(g.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size, size));
            return g;
        }

        /// <summary>The padlock of a locked node, 'size' across: lock.png, else a drawn padlock.</summary>
        public static Graphic AddLock(Transform parent, string name, float size)
        {
            Texture2D texture = Lock;
            Graphic g;
            if (texture != null)
            {
                RawImage raw = AddRaw(parent, name, texture, Color.white);
                raw.uvRect = LockCrop;
                g = raw;
            }
            else g = UiKit.Img(parent, name, PadlockSprite, UiKit.Lighten(LockedColor, 0.45f));
            UiKit.Place(g.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size, size));
            return g;
        }

        // The connectors, the rims of the nodes and the ring of the core emblem are one painted picture (SkillTreeLiquid in
        // SkillTreeLinks.cs); link.png is not used.

        private static RawImage AddRaw(Transform parent, string name, Texture texture, Color color)
        {
            RectTransform rt = UiKit.Rect(name, parent);
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.texture = texture;
            raw.color = color;
            raw.raycastTarget = false;
            return raw;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Drawn sprites (white alpha masks tinted by the Image color, made once with UiKit.MakeSprite).

        /// <summary>A soft round glow: opaque at its centre, fading to nothing at its edge.</summary>
        public static Sprite GlowSprite
        {
            get
            {
                if (glow == null)
                {
                    const int size = 128;
                    glow = UiKit.MakeSprite("PIO_SkillGlow", size, size, (x, y) =>
                    {
                        float d = Mathf.Sqrt((x - 64f) * (x - 64f) + (y - 64f) * (y - 64f)) / 64f;
                        float t = Mathf.Clamp01(1f - d);
                        return t * t * (3f - 2f * t);
                    }, Vector4.zero, false);
                }
                return glow;
            }
        }

        /// <summary>A padlock: a rounded body and its shackle (fallback of lock.png).</summary>
        public static Sprite PadlockSprite
        {
            get
            {
                if (padlock == null)
                {
                    const int size = 96;
                    padlock = UiKit.MakeSprite("PIO_SkillLock", size, size, (x, y) =>
                    {
                        float u = x / size, v = y / size;
                        // Body: a rounded box in the lower half.
                        float bx = Mathf.Max(0f, Mathf.Abs(u - 0.5f) - 0.2f), by = Mathf.Max(0f, Mathf.Abs(v - 0.33f) - 0.15f);
                        float body = Mathf.Sqrt(bx * bx + by * by) - 0.07f;
                        // Shackle: the upper half of a ring, with two straight legs down to the body.
                        float ring = Mathf.Abs(Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.6f) * (v - 0.6f)) - 0.17f) - 0.045f;
                        if (v < 0.6f) ring = Mathf.Max(Mathf.Abs(Mathf.Abs(u - 0.5f) - 0.17f) - 0.045f, 0.4f - v);
                        return Mathf.Clamp01(0.5f - Mathf.Min(body, ring) * size);
                    }, Vector4.zero, true);
                }
                return padlock;
            }
        }

        /// <summary>A coin: a disc with a groove near its rim (fallback of credit.png).</summary>
        public static Sprite CoinSprite
        {
            get
            {
                if (coin == null)
                {
                    const int size = 96;
                    coin = UiKit.MakeSprite("PIO_SkillCoin", size, size, (x, y) =>
                    {
                        float d = Mathf.Sqrt((x - 48f) * (x - 48f) + (y - 48f) * (y - 48f));
                        float disc = Mathf.Clamp01(45f - d + 0.5f);
                        float groove = Mathf.Clamp01(3f - Mathf.Abs(d - 33f) + 0.5f);
                        return disc * (1f - 0.45f * groove);
                    }, Vector4.zero, true);
                }
                return coin;
            }
        }
    }
}
