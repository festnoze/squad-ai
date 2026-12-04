// Skill tree screen (docs/skills/EVOLVING_SKILLS.md section 7, design "B5" chosen by the designer on 2026-12-04): the
// scalloped crown of an EVOLVING node, which is also its level gauge. A closed wavy line around the medallion, radius
// RadiusShare x the node radius with an undulation of Wave x the radius, Scallops scallops (one scallop = one period of
// the wave, from one valley to the next; the first starts at the top and they follow each other clockwise). The gauge is
// divided into Parts equal parts (designer correction of 2026-12-04: five), Scallops / Parts scallops each: level 1
// lights the first fifth from the top, clockwise, level 2 two fifths, ... level 5 the whole crown; beyond level 5 the
// crown stays fully lit (the level badge carries the exact number). At the node's safety stop the whole crown is lit
// whatever the stop is: a rule for a stop under level 5, which no node has since 2026-12-04 (the lowest stop is killspeed's,
// 5; most evolving nodes have no stop at all), kept so a future low stop still ends on a full crown.
// The EMPTY part (designer request 2026-12-04: clearly visible on the dark tree at the opening zoom of a phone) is a pale
// champagne metal line (UnlitColor) over a thin dark under-stroke that keeps it readable over a bright limb, without
// glow. The FILLED part is saturated gold (Gold), wider (GoldWidth against UnlitWidth), with a soft golden glow and a
// pale highlight along its middle. So empty and filled differ by hue, width and glow at once. The colours are the same
// on every branch, never tinted by the branch colour.
//
// Drawn as one generated mesh (no texture, no binary asset): each line is a strip whose edges fade over Feather units
// (antialiasing), the glow a wider strip whose alpha falls from the middle to nothing. The mesh is rebuilt only when the
// number of lit scallops, the radius or the tint changes; the hover zoom and the appear animation scale the node's
// visual, which carries the crown. A locked node dims it through the Graphic's colour (multiplied into every vertex).
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillTreeCrown : MaskableGraphic
    {
        /// <summary>The parts of the gauge (one per level up to level 5) and the scallops of the crown (three per part, so a part ends between two scallops).</summary>
        public const int Parts = 5, Scallops = 15;
        /// <summary>The crown's mean radius and its undulation, as shares of the node radius (the mockup's 1.22 and 0.055).</summary>
        public const float RadiusShare = 1.22f, Wave = 0.055f;

        // The EMPTY part (unlit scallops), widths as shares of the node radius. An evolving node is about 148 units across
        // (radius 74), so at the opening scale of a phone (0.835) the pale line is about 3.7 px wide (the bronze line of
        // before was 3.1 px) and the dark under-stroke shows about 1.1 px on each side of it.
        /// <summary>Width of the pale line of the empty part (0.05 before 2026-12-04).</summary>
        public const float UnlitWidth = 0.06f;
        /// <summary>Width of the dark under-stroke drawn under the pale line (wider than it, narrower than the gold line).</summary>
        public const float UnlitStrokeWidth = 0.095f;
        /// <summary>Opacity of the pale line and of its under-stroke.</summary>
        public const float UnlitAlpha = 0.95f, UnlitStrokeAlpha = 0.7f;

        // The FILLED part (lit scallops), widths as shares of the node radius.
        /// <summary>Width of the gold line: wider than the pale line, and than its under-stroke (0.07 before 2026-12-04).</summary>
        public const float GoldWidth = 0.1f;
        /// <summary>Width of the glow, the softness of its edge, and the width of the pale highlight along the gold line.</summary>
        public const float GlowWidth = 0.11f, GlowSoftness = 0.13f, HighlightWidth = 0.03f;
        /// <summary>Opacity at the middle of the glow.</summary>
        public const float GlowAlpha = 0.5f;

        /// <summary>Points per scallop, and the width (units) over which the edge of a line fades.</summary>
        public const int Steps = 10;
        public const float Feather = 1.1f;

        /// <summary>
        /// The colours of the gauge, never the branch colour. Empty: a pale champagne metal, light and barely saturated
        /// (it was a dim bronze, 126 98 52, too dark on the tree), over a dark brown under-stroke. Filled: saturated gold
        /// and its pale highlight.
        /// </summary>
        public static readonly Color UnlitColor = new Color32(205, 198, 180, 255);
        public static readonly Color UnlitStroke = new Color32(22, 16, 10, 255);
        public static readonly Color Gold = new Color32(255, 200, 70, 255);
        public static readonly Color GoldHighlight = new Color32(255, 240, 170, 255);

        private float nodeRadius = 66f;
        private int lit;

        /// <summary>The radius of the node the crown goes around (its ring's outer radius, in the crown's own units).</summary>
        public float NodeRadius
        {
            get => nodeRadius;
            set
            {
                if (Mathf.Approximately(nodeRadius, value)) return;
                nodeRadius = Mathf.Max(1f, value);
                SetVerticesDirty();
            }
        }

        /// <summary>The number of lit parts (0 to Parts).</summary>
        public int Lit => lit;

        /// <summary>The lit share of the crown, 0 to 1 (Lit / Parts).</summary>
        public float LitShare => lit / (float)Parts;

        /// <summary>The number of lit scallops (Scallops / Parts per lit part).</summary>
        public int LitScallops => lit * Scallops / Parts;

        /// <summary>Lights that many parts from the top, clockwise (clamped to 0 .. Parts); the mesh is rebuilt only on a change.</summary>
        public void SetLit(int parts)
        {
            parts = Mathf.Clamp(parts, 0, Parts);
            if (parts == lit) return;
            lit = parts;
            SetVerticesDirty();
        }

        /// <summary>
        /// The parts lit for a node at that level: one per level up to Parts (the crown stays full beyond), all of them at
        /// its safety stop, none at level 0 or for a unique node.
        /// </summary>
        public static int LitFor(PainterIO.Core.SkillNode node, int level)
        {
            if (node == null || !node.IsEvolving || level <= 0) return 0;
            return node.IsAtStop(level) ? Parts : Mathf.Min(level, Parts);
        }

        /// <summary>The outer edge of the crown's line (its widest point) for a node of that radius.</summary>
        public static float LineOuterRadius(float nodeRadius) => nodeRadius * (RadiusShare + Wave + GoldWidth * 0.5f);

        /// <summary>The outer edge of the glow of the lit scallops for a node of that radius (the crown's whole footprint).</summary>
        public static float GlowOuterRadius(float nodeRadius) => nodeRadius * (RadiusShare + Wave + GlowWidth * 0.5f + GlowSoftness);

        /// <summary>A point of the crown, 't' scallops clockwise from the top (relative to the node's centre, y up).</summary>
        public static Vector2 Point(float nodeRadius, float t)
        {
            float a = 2f * Mathf.PI * t / Scallops;
            float r = nodeRadius * (RadiusShare - Wave * Mathf.Cos(Scallops * a));
            return new Vector2(r * Mathf.Sin(a), r * Mathf.Cos(a));
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float r = nodeRadius;
            int scallops = LitScallops;
            if (scallops < Scallops)
            {
                // The empty part: the dark under-stroke first, the pale line over it; no glow.
                Band(vh, scallops, Scallops, r * UnlitStrokeWidth, UnlitStroke, UnlitStrokeAlpha);
                Band(vh, scallops, Scallops, r * UnlitWidth, UnlitColor, UnlitAlpha);
            }
            if (scallops <= 0) return;
            Glow(vh, 0, scallops, r * (GlowWidth * 0.5f + GlowSoftness), Gold);
            Band(vh, 0, scallops, r * GoldWidth, Gold, 1f);
            Band(vh, 0, scallops, r * HighlightWidth, GoldHighlight, 0.95f);
        }

        /// <summary>The points of the scallops from..to and the unit normal (outward) at each.</summary>
        private void Path(int from, int to, out Vector2[] points, out Vector2[] normals)
        {
            int count = (to - from) * Steps + 1;
            points = new Vector2[count];
            normals = new Vector2[count];
            for (int k = 0; k < count; k++) points[k] = Point(nodeRadius, from + k / (float)Steps);
            for (int k = 0; k < count; k++)
            {
                Vector2 before = k > 0 ? points[k - 1] : Point(nodeRadius, from - 1f / Steps);
                Vector2 after = k < count - 1 ? points[k + 1] : Point(nodeRadius, to + 1f / Steps);
                Vector2 tangent = (after - before).normalized;
                normals[k] = new Vector2(tangent.y, -tangent.x);   // clockwise path: this side points away from the centre
            }
        }

        /// <summary>A line of that width along the scallops, its edges fading over Feather.</summary>
        private void Band(VertexHelper vh, int from, int to, float width, Color tint, float alpha)
        {
            Path(from, to, out Vector2[] points, out Vector2[] normals);
            float half = width * 0.5f, inner = Mathf.Max(0f, half - Feather * 0.5f), outer = half + Feather * 0.5f;
            Strip(vh, points, normals, new[] { -outer, -inner, inner, outer }, new[] { 0f, alpha, alpha, 0f }, tint);
        }

        /// <summary>The soft glow: a strip whose alpha falls from GlowAlpha at the middle to nothing at 'reach' on each side.</summary>
        private void Glow(VertexHelper vh, int from, int to, float reach, Color tint)
        {
            Path(from, to, out Vector2[] points, out Vector2[] normals);
            Strip(vh, points, normals, new[] { -reach, -reach * 0.45f, 0f, reach * 0.45f, reach },
                  new[] { 0f, GlowAlpha * 0.38f, GlowAlpha, GlowAlpha * 0.38f, 0f }, tint);
        }

        /// <summary>Rows of vertices at those offsets along the normal, with those alphas, joined by quads.</summary>
        private void Strip(VertexHelper vh, Vector2[] points, Vector2[] normals, float[] offsets, float[] alphas, Color tint)
        {
            int start = vh.currentVertCount, rows = offsets.Length;
            Color c = tint * color;
            for (int k = 0; k < points.Length; k++)
            {
                for (int j = 0; j < rows; j++)
                {
                    Color v = c;
                    v.a = c.a * alphas[j];
                    vh.AddVert(points[k] + normals[k] * offsets[j], v, Vector2.zero);
                }
            }
            for (int k = 0; k + 1 < points.Length; k++)
            {
                int a = start + k * rows, b = a + rows;
                for (int j = 0; j + 1 < rows; j++)
                {
                    vh.AddTriangle(a + j, b + j, b + j + 1);
                    vh.AddTriangle(a + j, b + j + 1, a + j + 1);
                }
            }
        }
    }
}
