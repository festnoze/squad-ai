// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the connectors, the rims of the nodes and the frame of
// the core emblem, drawn as ONE picture of liquid paint in the style of the target art: thick glossy tubes that swell
// where they reach a node, melt into each other where a branch forks and into the ring of the central character, with
// a halo around the bright ones. Each branch of the tree has its own style of limb (SkillTreeLimbStyle); the pearls that
// were threaded on the limbs are gone (designer request of 2026-12-04).
//
// How: every shape (a tube with a radius that varies along its curve, the rim of a node, the ring of the core) is a
// signed distance; the shapes are merged with a smooth union (so two tubes that meet grow one fillet instead of
// overlapping), which gives one distance field for the whole tree, computed at half resolution. The picture is then
// shaded from that field as a rounded, lit surface (a light from the upper left, a specular shine, a darker edge), with
// the color of the nearest shapes blended at the junctions. No shader and no mesh: the result is a plain texture shown by
// a RawImage, so it is clipped and scrolled like any other image of the screen. It is rebuilt only when the layout or the
// state of a node changes.
using System.Collections.Generic;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>One connector: a cubic Bezier curve, in units measured from the bottom left corner of the content.</summary>
    public struct SkillTreeCurve
    {
        public Vector2 P0, P1, P2, P3;
        /// <summary>Half of the width of the tube along its middle part.</summary>
        public float HalfWidth;
        /// <summary>How many times wider the tube is where it reaches a node or the ring (the swelling of each end).</summary>
        public float EndFlare;
        /// <summary>Length hidden at each end (the radius of the node, or of the ring, that covers it).</summary>
        public float TrimStart, TrimEnd;
        public Color Color;
        /// <summary>Strength of the halo around the tube (0: none) and of its shine (0: mat, 1: glossy).</summary>
        public float Glow, Gloss;
        /// <summary>The look of the limb (one per branch of the tree): what is drawn along and beside the tube.</summary>
        public SkillTreeLimbStyle Style;
        /// <summary>The tube gets thinner along its length: at its end it has lost this share of its width (0: the same width all along).</summary>
        public float Taper;
        /// <summary>No swelling at the start, or at the end, of the tube.</summary>
        public bool PlainStart, PlainEnd;
    }

    /// <summary>
    /// The looks of a limb (designer request of 2026-12-04: each branch of the tree has its own style, not only its own
    /// colour). The style shows along the middle of a limb and fades into a plain tube where the limb meets a node.
    /// </summary>
    public enum SkillTreeLimbStyle
    {
        /// <summary>A plain tube of paint.</summary>
        Plain = 0,
        /// <summary>Smooth, thinning to a point, with a thin streak beside it (speed).</summary>
        Sleek = 1,
        /// <summary>A stem that winds from side to side, with leaves (growth).</summary>
        Vine = 2,
        /// <summary>A stem with sharp thorns slanted forward (fight).</summary>
        Thorn = 3,
        /// <summary>Two strands twisted around each other (cunning).</summary>
        Braid = 4,
        /// <summary>Armour plates: a tube cut by narrow grooves (protection).</summary>
        Plates = 5,
        /// <summary>Two parallel rails joined by rungs (the bonuses that come along the way).</summary>
        Rails = 6,
        /// <summary>One drop of paint stretched along the limb, thick in its middle (merging).</summary>
        Drop = 7,
    }

    /// <summary>A ring of paint: the rim around a node, or the frame of the core emblem.</summary>
    public struct SkillTreeRim
    {
        public Vector2 Centre;
        /// <summary>Radius of the middle of the rim, and half its width.</summary>
        public float Radius, HalfWidth;
        public Color Color;
        public float Glow, Gloss;
        /// <summary>The frame of the core emblem: its color follows the corner each side faces (the four colors below) and it is filled like a bubble.</summary>
        public bool Core;
        public Color UpLeft, UpRight, DownLeft, DownRight;
    }

    public static class SkillTreeLiquid
    {
        /// <summary>The distance field has this many cells per content unit (the picture itself has one pixel per unit).</summary>
        public const float FieldScale = 0.5f;
        /// <summary>Softness of the union of two shapes: the larger, the rounder the fillet where they meet (units).</summary>
        public const float Blend = 6f;
        /// <summary>The halo of a bright shape fades over this distance (units).</summary>
        public const float GlowReach = 20f;
        /// <summary>The field is kept exact up to this distance outside a shape.</summary>
        public const float Reach = GlowReach + 6f;
        /// <summary>Depth, from its edge, at which a shape reaches its full height (the roundness of a tube).</summary>
        public const float ProfileDepth = 5.5f;
        /// <summary>A tube swells toward its end over this length.</summary>
        public const float FlareLength = 34f;
        /// <summary>The style of a limb starts StyleInset after the limb leaves a node and fades in over StyleFade (units), the same before the next node.</summary>
        public const float StyleInset = 6f, StyleFade = 22f;
        /// <summary>Room kept beside a styled limb for what its style draws there, in half widths of the limb.</summary>
        public const float StyleRoom = 4f;
        /// <summary>Sleek: the limb has lost at least this share of its width at its end; distance of the streak from its edge (units).</summary>
        public const float SleekTaper = 0.5f, StreakAside = 5f;
        /// <summary>Vine: swing of the stem (half widths, plus 3 units), length of one wave, length and belly of a leaf (half widths).</summary>
        public const float VineSwing = 0.4f, VineLength = 92f, LeafLength = 1.5f, LeafBelly = 0.95f;
        /// <summary>Thorn: the stem zigzags, one corner every ThornEvery (units), by ThornSwing half widths (plus 3 units) to each side; a thorn of ThornLength half widths (plus 8 units) sticks out of each corner.</summary>
        public const float ThornEvery = 30f, ThornLength = 1.5f, ThornSwing = 0.45f;
        /// <summary>Braid: swing of a strand (half widths, plus 3.5 units), length of one twist, width of a strand (share of the limb).</summary>
        public const float BraidSwing = 0.5f, BraidLength = 62f, BraidStrand = 0.58f;
        /// <summary>Plates: length of a plate (units), depth of the groove between two plates and bulge of a plate (shares of the width).</summary>
        public const float PlateLength = 27f, PlateGroove = 0.42f, PlateBulge = 0.08f;
        /// <summary>Rails: distance of a rail from the middle (radii, plus 4.5 units), width of a rail (share of the limb), distance between two rungs.</summary>
        public const float RailAside = 0.45f, RailStrand = 0.36f, RungEvery = 30f;
        /// <summary>Drop: how much thicker the limb is in its middle.</summary>
        public const float DropSwell = 0.5f;
        /// <summary>Largest side of the picture (pixels).</summary>
        public const int MaxSide = 2048;

        private static readonly Vector3 Light = new Vector3(-0.45f, 0.65f, 0.62f).normalized;
        private static readonly Vector3 Half = (new Vector3(-0.45f, 0.65f, 0.62f).normalized + Vector3.forward).normalized;
        private static readonly Color BubbleFill = new Color(0.03f, 0.06f, 0.17f, 0.5f);


        /// <summary>Milliseconds the last uploaded picture took to paint (probes).</summary>
        public static float LastBuildMs { get; private set; }


        /// <summary>The pixels of a painted picture (Paint), ready for Upload.</summary>
        public sealed class Picture
        {
            public int Width, Height;
            public Color32[] Pixels;
            public float Milliseconds;
        }

        /// <summary>
        /// Paints the tubes and the rims over a content of that size (units). Pure computation on its arguments (no
        /// Unity object is touched), so it may run on a worker thread; Upload then makes the texture on the main thread.
        /// </summary>
        public static Picture Paint(Vector2 contentSize, IList<SkillTreeCurve> curves, IList<SkillTreeRim> rims)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            float texScale = Mathf.Min(1f, MaxSide / Mathf.Max(1f, Mathf.Max(contentSize.x, contentSize.y)));
            int tw = Mathf.Max(4, Mathf.CeilToInt(contentSize.x * texScale)), th = Mathf.Max(4, Mathf.CeilToInt(contentSize.y * texScale));
            float fs = FieldScale * texScale;   // field cells per unit
            int fw = Mathf.CeilToInt(contentSize.x * fs) + 2, fh = Mathf.CeilToInt(contentSize.y * fs) + 2;
            int n = fw * fh;
            // Accumulators of the smooth union: the sum of exp(-d / Blend) and the same sum weighted by each shape's color,
            // glow and gloss. The merged distance is -Blend x ln(sum).
            var sum = new float[n];
            var red = new float[n];
            var green = new float[n];
            var blue = new float[n];
            var glow = new float[n];
            var gloss = new float[n];


            float[] scratch = null;
            var points = new List<Vector2>(48);
            var radii = new List<float>(48);
            var lengths = new List<float>(48);
            for (int k = 0; k < curves.Count; k++) AddCurve(curves[k], k, fs, fw, fh, sum, red, green, blue, glow, gloss, ref scratch, points, radii, lengths);
            for (int k = 0; k < rims.Count; k++) AddRim(rims[k], fs, fw, fh, sum, red, green, blue, glow, gloss);

            // The merged distance and its gradient (per unit), at field resolution.
            var dist = new float[n];
            for (int i = 0; i < n; i++) dist[i] = sum[i] > 1e-12f ? -Blend * Mathf.Log(sum[i]) : Reach * 2f;
            var gradX = new float[n];
            var gradY = new float[n];
            for (int y = 0; y < fh; y++)
            {
                int y0 = y > 0 ? y - 1 : y, y1 = y < fh - 1 ? y + 1 : y;
                for (int x = 0; x < fw; x++)
                {
                    int x0 = x > 0 ? x - 1 : x, x1 = x < fw - 1 ? x + 1 : x;
                    int i = y * fw + x;
                    if (dist[i] > Reach) continue;
                    gradX[i] = (dist[y * fw + x1] - dist[y * fw + x0]) * fs / Mathf.Max(1, x1 - x0);
                    gradY[i] = (dist[y1 * fw + x] - dist[y0 * fw + x]) * fs / Mathf.Max(1, y1 - y0);
                }
            }

            var pixels = new Color32[tw * th];
            SkillTreeRim? core = null;
            for (int k = 0; k < rims.Count; k++)
            {
                if (rims[k].Core) core = rims[k];
            }
            Shade(pixels, tw, th, texScale, fs, fw, fh, dist, gradX, gradY, sum, red, green, blue, glow, gloss, core);


            return new Picture { Width = tw, Height = th, Pixels = pixels, Milliseconds = (float)watch.Elapsed.TotalMilliseconds };
        }

        /// <summary>
        /// The texture of a painted picture: 'reuse' when it has the right size, else a new one (the caller destroys the
        /// one it no longer shows). Main thread only.
        /// </summary>
        public static Texture2D Upload(Picture picture, Texture2D reuse)
        {
            Texture2D texture = reuse;
            if (texture == null || texture.width != picture.Width || texture.height != picture.Height)
            {
                texture = new Texture2D(picture.Width, picture.Height, TextureFormat.RGBA32, false)
                {
                    name = "PIO_SkillTreeLinks",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            texture.SetPixels32(picture.Pixels);
            texture.Apply(false, false);
            LastBuildMs = picture.Milliseconds;
            return texture;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Shapes.

        private static void AddCurve(SkillTreeCurve c, int index, float fs, int fw, int fh, float[] sum, float[] red, float[] green,
                                     float[] blue, float[] glow, float[] gloss, ref float[] scratch, List<Vector2> points,
                                     List<float> radii, List<float> lengths)
        {
            if (!(c.HalfWidth > 0f)) return;
            // The polyline of the curve and its arc lengths.
            float rough = (c.P1 - c.P0).magnitude + (c.P2 - c.P1).magnitude + (c.P3 - c.P2).magnitude;
            // A limb that winds (vine, zigzag, braid) needs closer samples than a smooth one.
            bool winds = c.Style == SkillTreeLimbStyle.Vine || c.Style == SkillTreeLimbStyle.Thorn || c.Style == SkillTreeLimbStyle.Braid;
            int steps = winds ? Mathf.Clamp(Mathf.CeilToInt(rough / 5f), 12, 80) : Mathf.Clamp(Mathf.CeilToInt(rough / 7f), 10, 44);
            points.Clear();
            radii.Clear();
            lengths.Clear();
            float run = 0f;
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps, u = 1f - t;
                Vector2 p = u * u * u * c.P0 + 3f * u * u * t * c.P1 + 3f * u * t * t * c.P2 + t * t * t * c.P3;
                if (s > 0) run += (p - points[s - 1]).magnitude;
                points.Add(p);
                lengths.Add(run);
            }
            float total = run;
            float visibleFrom = c.TrimStart, visibleTo = total - c.TrimEnd;
            float visible = Mathf.Max(1f, visibleTo - visibleFrom);
            float flare = Mathf.Max(1f, c.EndFlare);
            float phase = index * 1.7f;
            SkillTreeLimbStyle style = c.Style;
            float taper = Mathf.Clamp01(c.Taper);
            if (style == SkillTreeLimbStyle.Sleek) taper = Mathf.Max(taper, SleekTaper);
            // The paint of an organic limb wanders a little in width; the drawn ones (sleek, plates, rails, braid) do not.
            bool wanders = style == SkillTreeLimbStyle.Plain || style == SkillTreeLimbStyle.Vine || style == SkillTreeLimbStyle.Thorn
                           || style == SkillTreeLimbStyle.Drop;
            float maxRadius = 0f;
            Vector2 lo = points[0], hi = points[0];
            var inside = new float[steps + 1];   // 0 at both ends of the visible part, 1 along its middle: where the style shows
            for (int s = 0; s <= steps; s++)
            {
                // The tube swells toward each end.
                float a = c.PlainStart ? 0f : 1f - Mathf.Clamp01((lengths[s] - visibleFrom) / FlareLength);
                float b = c.PlainEnd ? 0f : 1f - Mathf.Clamp01((visibleTo - lengths[s]) / FlareLength);
                float f = Mathf.Max(a, b);
                f = f * f * (3f - 2f * f);
                // A limb also gets thinner as it grows (Taper), from its start to its end.
                float thin = 1f - taper * (total > 1e-3f ? lengths[s] / total : 0f);
                float r = c.HalfWidth * thin * (1f + (flare - 1f) * f);
                if (wanders) r *= 1f + 0.08f * Mathf.Sin(lengths[s] * 0.055f + phase);
                float fromStart = Mathf.Clamp01((lengths[s] - visibleFrom - StyleInset) / StyleFade);
                float toEnd = Mathf.Clamp01((visibleTo - StyleInset - lengths[s]) / StyleFade);
                float share = Mathf.Min(fromStart, toEnd);
                share = share * share * (3f - 2f * share);
                inside[s] = share;
                if (style == SkillTreeLimbStyle.Plates)
                {
                    // Armour plates: a narrow groove every PlateLength, a slight bulge between two grooves.
                    float groove = 0.5f + 0.5f * Mathf.Cos(lengths[s] * (2f * Mathf.PI / PlateLength));
                    groove *= groove;
                    groove *= groove * groove;
                    r *= 1f + share * (PlateBulge - (PlateBulge + PlateGroove) * groove);
                }
                else if (style == SkillTreeLimbStyle.Drop)
                {
                    // One drop of paint stretched along the limb: thick in its middle.
                    float along = Mathf.Sin(Mathf.PI * Mathf.Clamp01((lengths[s] - visibleFrom) / visible));
                    r *= 1f + share * DropSwell * along * along;
                }
                radii.Add(r);
                if (r > maxRadius) maxRadius = r;
                lo = Vector2.Min(lo, points[s]);
                hi = Vector2.Max(hi, points[s]);
            }

            // Hard minimum over the shapes of this curve (a smooth one would thicken it at every joint), in a scratch
            // buffer the size of its bounding box (with room for what the style adds beside the tube), then merged with
            // the other shapes.
            float margin = maxRadius + Reach + (style == SkillTreeLimbStyle.Plain ? 0f : StyleRoom * c.HalfWidth + 16f);
            int bx0 = Mathf.Clamp(Mathf.FloorToInt((lo.x - margin) * fs), 0, fw - 1), bx1 = Mathf.Clamp(Mathf.CeilToInt((hi.x + margin) * fs), 0, fw - 1);
            int by0 = Mathf.Clamp(Mathf.FloorToInt((lo.y - margin) * fs), 0, fh - 1), by1 = Mathf.Clamp(Mathf.CeilToInt((hi.y + margin) * fs), 0, fh - 1);
            int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
            if (scratch == null || scratch.Length < bw * bh) scratch = new float[bw * bh];
            float[] buffer = scratch;
            for (int i = 0; i < bw * bh; i++) buffer[i] = float.MaxValue;
            float inv = 1f / fs;

            // One straight piece of tube, from a (radius ra) to b (radius rb).
            void Stamp(Vector2 a, Vector2 b, float ra, float rb)
            {
                float m = Mathf.Max(ra, rb) + Reach;
                int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, b.x) - m) * fs), bx0, bx1), x1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.x, b.x) + m) * fs), bx0, bx1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.y, b.y) - m) * fs), by0, by1), y1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.y, b.y) + m) * fs), by0, by1);
                Vector2 ab = b - a;
                float len2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                for (int y = y0; y <= y1; y++)
                {
                    float py = y * inv;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x * inv;
                        float u = Mathf.Clamp01(((px - a.x) * ab.x + (py - a.y) * ab.y) / len2);
                        float dx = px - (a.x + ab.x * u), dy = py - (a.y + ab.y * u);
                        float d = Mathf.Sqrt(dx * dx + dy * dy) - (ra + (rb - ra) * u);
                        int i = (y - by0) * bw + (x - bx0);
                        if (d < buffer[i]) buffer[i] = d;
                    }
                }
            }

            Vector2 Tangent(int s)
            {
                Vector2 t = points[Mathf.Min(s + 1, steps)] - points[Mathf.Max(s - 1, 0)];
                float m = t.magnitude;
                return m > 1e-5f ? t / m : Vector2.up;
            }

            Vector2 Normal(int s)
            {
                Vector2 t = Tangent(s);
                return new Vector2(-t.y, t.x);
            }

            // The first sample at or after that arc length.
            int SampleAt(float length)
            {
                for (int s = 0; s <= steps; s++)
                    if (lengths[s] >= length) return s;
                return steps;
            }

            switch (style)
            {
                case SkillTreeLimbStyle.Braid:
                {
                    // Two strands twisted around each other; they join into one tube at both ends.
                    float amplitude = BraidSwing * c.HalfWidth + 3.5f;
                    for (int strand = -1; strand <= 1; strand += 2)
                    {
                        Vector2 previous = points[0];
                        float previousRadius = radii[0];
                        for (int s = 1; s <= steps; s++)
                        {
                            float swing = strand * inside[s] * amplitude * Mathf.Sin(lengths[s] * (2f * Mathf.PI / BraidLength));
                            Vector2 p = points[s] + Normal(s) * swing;
                            float r = Mathf.Lerp(radii[s], Mathf.Max(BraidStrand * radii[s], 2.4f), inside[s]);
                            Stamp(previous, p, previousRadius, r);
                            previous = p;
                            previousRadius = r;
                        }
                    }
                    break;
                }
                case SkillTreeLimbStyle.Rails:
                {
                    // Two parallel rails joined by rungs, like a track; one tube at both ends.
                    for (int rail = -1; rail <= 1; rail += 2)
                    {
                        Vector2 previous = points[0];
                        float previousRadius = radii[0];
                        for (int s = 1; s <= steps; s++)
                        {
                            float aside = rail * inside[s] * (RailAside * radii[s] + 4.5f);
                            Vector2 p = points[s] + Normal(s) * aside;
                            float r = Mathf.Lerp(radii[s], Mathf.Max(RailStrand * radii[s], 2.2f), inside[s]);
                            Stamp(previous, p, previousRadius, r);
                            previous = p;
                            previousRadius = r;
                        }
                    }
                    for (float at = visibleFrom + StyleInset + StyleFade; at < visibleTo - StyleInset - StyleFade; at += RungEvery)
                    {
                        int s = SampleAt(at);
                        float aside = inside[s] * (RailAside * radii[s] + 4.5f);
                        float r = Mathf.Max(RailStrand * radii[s] * 0.8f, 1.9f);
                        Stamp(points[s] - Normal(s) * aside, points[s] + Normal(s) * aside, r, r);
                    }
                    break;
                }
                case SkillTreeLimbStyle.Vine:
                {
                    // A stem that winds from side to side, with a leaf at the outside of every bend.
                    float amplitude = VineSwing * c.HalfWidth + 3f;
                    Vector2 previous = points[0];
                    for (int s = 1; s <= steps; s++)
                    {
                        Vector2 p = points[s] + Normal(s) * (inside[s] * amplitude * Mathf.Sin(lengths[s] * (2f * Mathf.PI / VineLength)));
                        Stamp(previous, p, radii[s - 1], radii[s]);
                        previous = p;
                    }
                    int leaf = 0;
                    for (float at = visibleFrom + StyleInset + StyleFade + VineLength * 0.25f; at < visibleTo - StyleInset - StyleFade; at += VineLength * 0.5f, leaf++)
                    {
                        int s = SampleAt(at);
                        if (inside[s] < 0.9f) continue;
                        float side = Mathf.Sin(lengths[s] * (2f * Mathf.PI / VineLength)) >= 0f ? 1f : -1f;
                        Vector2 from = points[s] + Normal(s) * (side * amplitude);
                        Vector2 dir = (Normal(s) * side + Tangent(s) * 0.75f).normalized;
                        float length = LeafLength * c.HalfWidth + 10f, belly = LeafBelly * c.HalfWidth + 2.4f;
                        Vector2 middle = from + dir * (length * 0.45f);
                        Stamp(from, middle, radii[s] * 0.5f, belly);
                        Stamp(middle, from + dir * length, belly, 0.5f);
                    }
                    break;
                }
                case SkillTreeLimbStyle.Thorn:
                {
                    // A stem that zigzags like a blade, with a sharp thorn at the outside of every corner.
                    float amplitude = ThornSwing * c.HalfWidth + 3f;
                    float turn = Mathf.PI / ThornEvery;   // one corner every ThornEvery
                    Vector2 previous = points[0];
                    for (int s = 1; s <= steps; s++)
                    {
                        float zig = (2f / Mathf.PI) * Mathf.Asin(Mathf.Sin(lengths[s] * turn));   // a triangle wave, -1 to 1
                        Vector2 p = points[s] + Normal(s) * (inside[s] * amplitude * zig);
                        Stamp(previous, p, radii[s - 1], radii[s]);
                        previous = p;
                    }
                    for (float at = (Mathf.Floor((visibleFrom + StyleInset + StyleFade) / ThornEvery) + 1.5f) * ThornEvery; at < visibleTo - StyleInset - StyleFade; at += ThornEvery)
                    {
                        int s = SampleAt(at);
                        if (inside[s] < 0.9f) continue;
                        float side = Mathf.Sin(at * turn) >= 0f ? 1f : -1f;
                        Vector2 from = points[s] + Normal(s) * (side * amplitude);
                        Vector2 dir = (Normal(s) * side + Tangent(s) * 0.55f).normalized;
                        float length = ThornLength * c.HalfWidth + 8f;
                        Stamp(from, from + dir * length, radii[s] * 0.6f + 0.8f, 0.3f);
                    }
                    break;
                }
                case SkillTreeLimbStyle.Sleek:
                {
                    // A smooth limb that thins to a point, with a thin streak running beside it: speed.
                    for (int s = 0; s < steps; s++) Stamp(points[s], points[s + 1], radii[s], radii[s + 1]);
                    float side = (index & 1) == 0 ? 1f : -1f;
                    int from = SampleAt(visibleFrom + visible * 0.22f), to = SampleAt(visibleFrom + visible * 0.78f);
                    for (int s = from; s < to; s++)
                    {
                        float u0 = (s - from) / (float)Mathf.Max(1, to - from), u1 = (s + 1 - from) / (float)Mathf.Max(1, to - from);
                        float r0 = (0.2f * c.HalfWidth + 1.2f) * Mathf.Sin(Mathf.PI * u0) + 0.4f, r1 = (0.2f * c.HalfWidth + 1.2f) * Mathf.Sin(Mathf.PI * u1) + 0.4f;
                        Vector2 a = points[s] + Normal(s) * (side * (radii[s] + StreakAside));
                        Vector2 b = points[s + 1] + Normal(s + 1) * (side * (radii[s + 1] + StreakAside));
                        Stamp(a, b, r0, r1);
                    }
                    break;
                }
                default:
                    // Plain, Plates and Drop: one tube (the last two differ by their width along the limb).
                    for (int s = 0; s < steps; s++) Stamp(points[s], points[s + 1], radii[s], radii[s + 1]);
                    break;
            }

            for (int y = by0; y <= by1; y++)
            {
                for (int x = bx0; x <= bx1; x++)
                {
                    float d = buffer[(y - by0) * bw + (x - bx0)];
                    if (d > Reach) continue;
                    Fold(y * fw + x, d, c.Color, c.Glow, c.Gloss, sum, red, green, blue, glow, gloss);
                }
            }
        }

        private static void AddRim(SkillTreeRim rim, float fs, int fw, int fh, float[] sum, float[] red, float[] green, float[] blue,
                                   float[] glow, float[] gloss)
        {
            if (!(rim.Radius > 0f) || !(rim.HalfWidth > 0f)) return;
            float margin = rim.Radius + rim.HalfWidth + Reach;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((rim.Centre.x - margin) * fs), 0, fw - 1), x1 = Mathf.Clamp(Mathf.CeilToInt((rim.Centre.x + margin) * fs), 0, fw - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt((rim.Centre.y - margin) * fs), 0, fh - 1), y1 = Mathf.Clamp(Mathf.CeilToInt((rim.Centre.y + margin) * fs), 0, fh - 1);
            float inv = 1f / fs;
            for (int y = y0; y <= y1; y++)
            {
                float dy = y * inv - rim.Centre.y;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x * inv - rim.Centre.x;
                    float q = Mathf.Sqrt(dx * dx + dy * dy);
                    float d = Mathf.Abs(q - rim.Radius) - rim.HalfWidth;
                    if (d > Reach) continue;
                    Color color = rim.Core && q > 1e-3f ? CornerColor(rim, dx / q, dy / q) : rim.Color;
                    Fold(y * fw + x, d, color, rim.Glow, rim.Gloss, sum, red, green, blue, glow, gloss);
                }
            }
        }

        /// <summary>The color of the core frame toward that direction: the color of the corner it faces, blended between two corners.</summary>
        private static Color CornerColor(SkillTreeRim rim, float x, float y)
        {
            const float d = 0.70710678f;
            float a = Mathf.Max(0f, (-x + y) * d), b = Mathf.Max(0f, (x + y) * d), c = Mathf.Max(0f, (-x - y) * d), e = Mathf.Max(0f, (x - y) * d);
            a *= a * a; b *= b * b; c *= c * c; e *= e * e;
            float total = a + b + c + e;
            if (!(total > 1e-6f)) return rim.Color;
            return (rim.UpLeft * a + rim.UpRight * b + rim.DownLeft * c + rim.DownRight * e) / total;
        }

        private static void Fold(int i, float d, Color color, float glowStrength, float glossStrength, float[] sum, float[] red,
                                 float[] green, float[] blue, float[] glow, float[] gloss)
        {
            float w = Mathf.Exp(-Mathf.Max(d, -Blend * 8f) / Blend);
            sum[i] += w;
            red[i] += w * color.r;
            green[i] += w * color.g;
            blue[i] += w * color.b;
            glow[i] += w * glowStrength;
            gloss[i] += w * glossStrength;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Shading.

        private static void Shade(Color32[] pixels, int tw, int th, float texScale, float fs, int fw, int fh, float[] dist, float[] gradX,
                                  float[] gradY, float[] sum, float[] red, float[] green, float[] blue, float[] glow, float[] gloss,
                                  SkillTreeRim? core)
        {
            float toField = fs / texScale;   // field cells per pixel
            float invScale = 1f / texScale;  // units per pixel
            // The cells of each field row that hold paint or halo: a row of the picture is only shaded between them.
            var rowFrom = new int[fh];
            var rowTo = new int[fh];
            for (int y = 0; y < fh; y++)
            {
                int from = fw, to = -1;
                for (int x = 0; x < fw; x++)
                {
                    if (dist[y * fw + x] >= GlowReach) continue;
                    if (x < from) from = x;
                    to = x;
                }
                rowFrom[y] = from;
                rowTo[y] = to;
            }
            for (int y = 0; y < th; y++)
            {
                float fy = y * toField;
                int cy = Mathf.Min(fh - 2, (int)fy);
                float ty = fy - cy;
                int cellFrom = Mathf.Min(rowFrom[cy], rowFrom[cy + 1]), cellTo = Mathf.Max(rowTo[cy], rowTo[cy + 1]);
                int xFrom = cellTo < 0 ? tw : Mathf.Max(0, Mathf.FloorToInt((cellFrom - 1) / toField));
                int xTo = cellTo < 0 ? -1 : Mathf.Min(tw - 1, Mathf.CeilToInt((cellTo + 1) / toField));
                if (core.HasValue)
                {
                    // The bubble of the core is filled even where no paint lies.
                    SkillTreeRim frame = core.Value;
                    if (Mathf.Abs(y * invScale - frame.Centre.y) < frame.Radius)
                    {
                        xFrom = Mathf.Min(xFrom, Mathf.Max(0, Mathf.FloorToInt((frame.Centre.x - frame.Radius) * texScale)));
                        xTo = Mathf.Max(xTo, Mathf.Min(tw - 1, Mathf.CeilToInt((frame.Centre.x + frame.Radius) * texScale)));
                    }
                }
                for (int x = xFrom; x <= xTo; x++)
                {
                    float fx = x * toField;
                    int cx = Mathf.Min(fw - 2, (int)fx);
                    float tx = fx - cx;
                    int i00 = cy * fw + cx, i10 = i00 + 1, i01 = i00 + fw, i11 = i01 + 1;

                    // The bubble of the core emblem lies under everything.
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    if (core.HasValue)
                    {
                        SkillTreeRim rim = core.Value;
                        float dx = x * invScale - rim.Centre.x, dy = y * invScale - rim.Centre.y;
                        float q2 = dx * dx + dy * dy;
                        if (q2 < rim.Radius * rim.Radius)
                        {
                            float q = Mathf.Sqrt(q2) / rim.Radius;
                            // A dark glass ball: darker toward its edge, with a pale crescent where the light falls.
                            float shine = 0f;
                            if (q > 1e-3f)
                            {
                                float facing = Mathf.Max(0f, (-0.55f * dx + 0.83f * dy) / (q * rim.Radius));
                                float band = Mathf.Clamp01(1f - Mathf.Abs(q - 0.8f) / 0.14f);
                                shine = facing * facing * facing * band * band * 0.3f;
                            }
                            a = BubbleFill.a * (0.6f + 0.4f * q * q);
                            r = BubbleFill.r + shine;
                            g = BubbleFill.g + shine;
                            b = BubbleFill.b + shine;
                            a = Mathf.Min(1f, a + shine);
                        }
                    }

                    float d00 = dist[i00], d10 = dist[i10], d01 = dist[i01], d11 = dist[i11];
                    float near = Mathf.Min(Mathf.Min(d00, d10), Mathf.Min(d01, d11));
                    if (near < GlowReach)
                    {
                        float w00 = (1f - tx) * (1f - ty), w10 = tx * (1f - ty), w01 = (1f - tx) * ty, w11 = tx * ty;
                        float d = d00 * w00 + d10 * w10 + d01 * w01 + d11 * w11;
                        float s = sum[i00] * w00 + sum[i10] * w10 + sum[i01] * w01 + sum[i11] * w11;
                        if (s > 1e-12f && d < GlowReach)
                        {
                            float inv = 1f / s;
                            float cr = (red[i00] * w00 + red[i10] * w10 + red[i01] * w01 + red[i11] * w11) * inv;
                            float cg = (green[i00] * w00 + green[i10] * w10 + green[i01] * w01 + green[i11] * w11) * inv;
                            float cb = (blue[i00] * w00 + blue[i10] * w10 + blue[i01] * w01 + blue[i11] * w11) * inv;
                            float glowHere = (glow[i00] * w00 + glow[i10] * w10 + glow[i01] * w01 + glow[i11] * w11) * inv;
                            float glossHere = (gloss[i00] * w00 + gloss[i10] * w10 + gloss[i01] * w01 + gloss[i11] * w11) * inv;

                            // Halo outside the surface.
                            if (d > 0f && glowHere > 0.004f)
                            {
                                float fade = 1f - d / GlowReach;
                                float ga = glowHere * fade * fade;
                                Over(ref r, ref g, ref b, ref a, cr, cg, cb, ga);
                            }
                            // The surface: one pixel of soft edge.
                            float cover = Mathf.Clamp01(0.5f - d * texScale);
                            if (cover > 0f)
                            {
                                float gx = gradX[i00] * w00 + gradX[i10] * w10 + gradX[i01] * w01 + gradX[i11] * w11;
                                float gy = gradY[i00] * w00 + gradY[i10] * w10 + gradY[i01] * w01 + gradY[i11] * w11;
                                float gl = Mathf.Sqrt(gx * gx + gy * gy);
                                if (gl > 1e-4f)
                                {
                                    gx /= gl;
                                    gy /= gl;
                                }
                                // A rounded profile: the surface faces sideways at its edge and up from ProfileDepth inward.
                                float u = Mathf.Clamp01(-d / ProfileDepth);
                                float side = 1f - u;
                                float nz = Mathf.Sqrt(Mathf.Max(0.06f, 1f - side * side));
                                float nx = gx * side, ny = gy * side;
                                float nl = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                                nx /= nl; ny /= nl; nz /= nl;
                                float diffuse = Mathf.Max(0f, nx * Light.x + ny * Light.y + nz * Light.z);
                                float nh = Mathf.Max(0f, nx * Half.x + ny * Half.y + nz * Half.z);
                                float n2 = nh * nh, n4 = n2 * n2, n8 = n4 * n4, n16 = n8 * n8;
                                float spec = n16 * n8 * (0.2f + 0.6f * glossHere);          // nh to the 24th
                                float lit = 0.74f + 0.42f * diffuse;
                                float edge = 1f - 0.24f * (1f - Mathf.Clamp01(u / 0.3f));   // a darker outline
                                float sr = cr * lit * edge + spec, sg = cg * lit * edge + spec, sb = cb * lit * edge + spec;
                                Over(ref r, ref g, ref b, ref a, sr, sg, sb, cover);
                            }
                        }
                    }
                    if (a <= 0f) continue;
                    pixels[y * tw + x] = new Color32(Byte(r), Byte(g), Byte(b), Byte(a));
                }
            }
        }

        /// <summary>Lays a color of that opacity over a pixel (straight alpha).</summary>
        private static void Over(ref float r, ref float g, ref float b, ref float a, float sr, float sg, float sb, float sa)
        {
            if (sa <= 0f) return;
            if (sa > 1f) sa = 1f;
            float keep = a * (1f - sa);
            float outA = sa + keep;
            if (outA <= 1e-5f) return;
            r = (sr * sa + r * keep) / outA;
            g = (sg * sa + g * keep) / outA;
            b = (sb * sa + b * keep) / outA;
            a = outA;
        }

        private static byte Byte(float v)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
        }
    }
}
