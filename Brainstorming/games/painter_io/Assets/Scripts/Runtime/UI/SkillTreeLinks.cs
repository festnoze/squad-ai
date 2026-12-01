// Skill tree screen (docs/skills/SKILLS_CONTRACT.md section 7): the connectors, the rims of the nodes and the frame of
// the core emblem, drawn as ONE picture of liquid paint in the style of the target art: thick glossy tubes that swell
// where they reach a node, melt into each other where a branch forks and into the ring of the central character, with
// pearls threaded on them and a halo around the bright ones.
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
        /// <summary>At most one pearl, and how far the pearls are moved toward the end (share of the visible length).</summary>
        public bool SingleBead;
        public float BeadShift;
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
        /// <summary>A pearl is this many times wider than its tube; distance between two pearls; visible lengths that give one or two.</summary>
        public const float BeadScale = 2.05f, BeadGap = 34f, OneBeadFrom = 34f, TwoBeadsFrom = 96f;
        /// <summary>Largest side of the picture (pixels).</summary>
        public const int MaxSide = 2048;

        private static readonly Vector3 Light = new Vector3(-0.45f, 0.65f, 0.62f).normalized;
        private static readonly Vector3 Half = (new Vector3(-0.45f, 0.65f, 0.62f).normalized + Vector3.forward).normalized;
        private static readonly Color BubbleFill = new Color(0.03f, 0.06f, 0.17f, 0.5f);
        private static readonly Color BeadEdge = new Color(0.03f, 0.05f, 0.14f, 0.9f);

        private struct Bead
        {
            public Vector2 At;
            public float Radius, Gloss;
            public Color Color;
        }

        /// <summary>Milliseconds the last uploaded picture took to paint (probes).</summary>
        public static float LastBuildMs { get; private set; }

        /// <summary>How many pearls a connector of that visible length carries.</summary>
        public static int BeadCount(float visibleLength)
        {
            return visibleLength >= TwoBeadsFrom ? 2 : visibleLength >= OneBeadFrom ? 1 : 0;
        }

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
            var beads = new List<Bead>();

            float[] scratch = null;
            var points = new List<Vector2>(48);
            var radii = new List<float>(48);
            var lengths = new List<float>(48);
            for (int k = 0; k < curves.Count; k++) AddCurve(curves[k], k, fs, fw, fh, sum, red, green, blue, glow, gloss, ref scratch, points, radii, lengths, beads);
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
            for (int k = 0; k < beads.Count; k++) PaintBead(pixels, tw, th, texScale, beads[k]);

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
                                     List<float> radii, List<float> lengths, List<Bead> beads)
        {
            if (!(c.HalfWidth > 0f)) return;
            // The polyline of the curve and its arc lengths.
            float rough = (c.P1 - c.P0).magnitude + (c.P2 - c.P1).magnitude + (c.P3 - c.P2).magnitude;
            int steps = Mathf.Clamp(Mathf.CeilToInt(rough / 7f), 10, 44);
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
            float flare = Mathf.Max(1f, c.EndFlare);
            float phase = index * 1.7f;
            float maxRadius = 0f;
            Vector2 lo = points[0], hi = points[0];
            for (int s = 0; s <= steps; s++)
            {
                // The tube swells toward each end, and its width wanders a little, as a line of paint does.
                float a = 1f - Mathf.Clamp01((lengths[s] - visibleFrom) / FlareLength);
                float b = 1f - Mathf.Clamp01((visibleTo - lengths[s]) / FlareLength);
                float f = Mathf.Max(a, b);
                f = f * f * (3f - 2f * f);
                float r = c.HalfWidth * (1f + (flare - 1f) * f) * (1f + 0.08f * Mathf.Sin(lengths[s] * 0.055f + phase));
                radii.Add(r);
                if (r > maxRadius) maxRadius = r;
                lo = Vector2.Min(lo, points[s]);
                hi = Vector2.Max(hi, points[s]);
            }

            // Hard minimum over the segments of this curve (a smooth one would thicken it at every joint), in a scratch
            // buffer the size of its bounding box, then merged with the other shapes.
            float margin = maxRadius + Reach;
            int bx0 = Mathf.Clamp(Mathf.FloorToInt((lo.x - margin) * fs), 0, fw - 1), bx1 = Mathf.Clamp(Mathf.CeilToInt((hi.x + margin) * fs), 0, fw - 1);
            int by0 = Mathf.Clamp(Mathf.FloorToInt((lo.y - margin) * fs), 0, fh - 1), by1 = Mathf.Clamp(Mathf.CeilToInt((hi.y + margin) * fs), 0, fh - 1);
            int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
            if (scratch == null || scratch.Length < bw * bh) scratch = new float[bw * bh];
            for (int i = 0; i < bw * bh; i++) scratch[i] = float.MaxValue;
            float inv = 1f / fs;
            for (int s = 0; s < steps; s++)
            {
                Vector2 a = points[s], b = points[s + 1];
                float ra = radii[s], rb = radii[s + 1];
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
                        if (d < scratch[i]) scratch[i] = d;
                    }
                }
            }
            for (int y = by0; y <= by1; y++)
            {
                for (int x = bx0; x <= bx1; x++)
                {
                    float d = scratch[(y - by0) * bw + (x - bx0)];
                    if (d > Reach) continue;
                    Fold(y * fw + x, d, c.Color, c.Glow, c.Gloss, sum, red, green, blue, glow, gloss);
                }
            }

            // Pearls, around the middle of the visible part.
            float visible = visibleTo - visibleFrom;
            int count = BeadCount(visible);
            if (count > 1 && c.SingleBead) count = 1;
            float middle = visibleFrom + visible * (0.5f + c.BeadShift);
            for (int k = 0; k < count; k++)
            {
                float at = count == 1 ? middle : middle + (k == 0 ? -0.5f : 0.5f) * BeadGap;
                beads.Add(new Bead { At = PointAt(points, lengths, at), Radius = c.HalfWidth * BeadScale, Color = c.Color, Gloss = c.Gloss });
            }
        }

        private static Vector2 PointAt(List<Vector2> points, List<float> lengths, float distance)
        {
            int last = lengths.Count - 1;
            if (distance <= 0f) return points[0];
            if (distance >= lengths[last]) return points[last];
            for (int s = 1; s <= last; s++)
            {
                if (lengths[s] < distance) continue;
                float span = lengths[s] - lengths[s - 1];
                return Vector2.Lerp(points[s - 1], points[s], span > 1e-5f ? (distance - lengths[s - 1]) / span : 0f);
            }
            return points[last];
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

        private static void PaintBead(Color32[] pixels, int tw, int th, float texScale, Bead bead)
        {
            float radius = bead.Radius * texScale, rim = radius + 1.8f * texScale + 0.6f;
            float cx = bead.At.x * texScale, cy = bead.At.y * texScale;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - rim - 1f)), x1 = Mathf.Min(tw - 1, Mathf.CeilToInt(cx + rim + 1f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - rim - 1f)), y1 = Mathf.Min(th - 1, Mathf.CeilToInt(cy + rim + 1f));
            Color body = Color.Lerp(bead.Color, Color.white, 0.22f);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float q = Mathf.Sqrt(dx * dx + dy * dy);
                    float outline = Mathf.Clamp01(0.5f - (q - rim));
                    if (outline <= 0f) continue;
                    Color32 was = pixels[y * tw + x];
                    float r = was.r / 255f, g = was.g / 255f, b = was.b / 255f, a = was.a / 255f;
                    Over(ref r, ref g, ref b, ref a, BeadEdge.r, BeadEdge.g, BeadEdge.b, BeadEdge.a * outline);
                    float cover = Mathf.Clamp01(0.5f - (q - radius));
                    if (cover > 0f)
                    {
                        // A small glossy ball.
                        float nx = dx / radius, ny = dy / radius;
                        float nz = Mathf.Sqrt(Mathf.Max(0.05f, 1f - nx * nx - ny * ny));
                        float nl = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                        nx /= nl; ny /= nl; nz /= nl;
                        float diffuse = Mathf.Max(0f, nx * Light.x + ny * Light.y + nz * Light.z);
                        float nh = Mathf.Max(0f, nx * Half.x + ny * Half.y + nz * Half.z);
                        float n2 = nh * nh, n4 = n2 * n2, n8 = n4 * n4, n16 = n8 * n8;
                        float spec = n16 * n4 * (0.3f + 0.6f * bead.Gloss);
                        float lit = 0.66f + 0.5f * diffuse;
                        Over(ref r, ref g, ref b, ref a, body.r * lit + spec, body.g * lit + spec, body.b * lit + spec, cover);
                    }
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
