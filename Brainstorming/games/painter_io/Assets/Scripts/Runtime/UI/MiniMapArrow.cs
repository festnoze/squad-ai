// Mini-map (Hud, MiniMap.cs): the player's cursor, a dart drawn as a small 3D object. The dart has a raised ridge along its
// axis, so its two top faces are lit differently by a light fixed on the screen (upper left): turning the dart moves the
// light from one face to the other. It also has a thickness, drawn toward the bottom of the screen in the player's color,
// and a navy contour that keeps it readable over any domain. The rect never rotates: the heading is baked in the mesh,
// which is rebuilt when the heading or the colors change.
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    // Graphic itself does not require a CanvasRenderer (Image and Text each do): without it nothing is drawn, silently.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MiniMapArrow : MaskableGraphic
    {
        /// <summary>Thickness of the dart (drawn toward the bottom of the screen), as a share of its half size.</summary>
        public const float Thickness = 0.36f;
        /// <summary>Width of the navy contour, as a share of the half size.</summary>
        public const float Contour = 0.2f;
        /// <summary>The heading must change by this much (radians) before the mesh is rebuilt.</summary>
        public const float HeadingStep = 0.01f;

        // The dart pointing along +x, in half sizes: tip, left wing, notch, right wing.
        private static readonly Vector2[] Shape =
        {
            new Vector2(0.95f, 0f), new Vector2(-0.8f, 0.7f), new Vector2(-0.42f, 0f), new Vector2(-0.8f, -0.7f),
        };
        private static readonly Vector2 Centroid = new Vector2(-0.2f, 0f);
        // Light fixed on the screen, from the upper left.
        private static readonly Vector2 LightDir = new Vector2(-0.53f, 0.85f);
        private static readonly Color FaceLit = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        private static readonly Color FaceShade = new Color32(0x6F, 0x7E, 0xB4, 0xFF);

        private readonly Vector2[] top = new Vector2[4];
        private readonly Vector2[] wide = new Vector2[4];
        private float heading;
        private Color side = new Color32(0x33, 0x42, 0x73, 0xFF);

        /// <summary>The direction the dart points to, in radians (0 = right, counter-clockwise), as PlayerState.Heading.</summary>
        public float Heading
        {
            get => heading;
            set
            {
                if (Mathf.Abs(Mathf.DeltaAngle(heading * Mathf.Rad2Deg, value * Mathf.Rad2Deg)) < HeadingStep * Mathf.Rad2Deg) return;
                heading = value;
                SetVerticesDirty();
            }
        }

        /// <summary>The color of the dart's thickness (the player's color).</summary>
        public Color SideColor
        {
            get => side;
            set
            {
                if (side == value) return;
                side = value;
                SetVerticesDirty();
            }
        }

        /// <summary>
        /// The brightness of the two top faces (left, right of the heading), 0 = in the shade, 1 = fully lit. Public static
        /// for tests: the face turned toward the light is the brighter one.
        /// </summary>
        public static void FaceLight(float heading, out float left, out float right)
        {
            var leftNormal = new Vector2(-Mathf.Sin(heading), Mathf.Cos(heading));
            float d = Vector2.Dot(leftNormal, LightDir.normalized);
            left = Mathf.Clamp01(0.55f + 0.45f * d);
            right = Mathf.Clamp01(0.55f - 0.45f * d);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            float half = Mathf.Min(r.width, r.height) * 0.5f;
            if (half <= 0.5f) return;
            Vector2 center = r.center;
            float cos = Mathf.Cos(heading), sin = Mathf.Sin(heading);
            for (int k = 0; k < 4; k++)
            {
                Vector2 p = Shape[k];
                Vector2 q = p + (p - Centroid).normalized * Contour;
                top[k] = center + new Vector2(p.x * cos - p.y * sin, p.x * sin + p.y * cos) * half;
                wide[k] = center + new Vector2(q.x * cos - q.y * sin, q.x * sin + q.y * cos) * half;
            }
            // Half of the thickness goes up so the dart stays centered on the player's position.
            var lift = new Vector2(0f, Thickness * half * 0.5f);
            var drop = new Vector2(0f, -Thickness * half);
            float a = color.a;
            Color32 contour = Tint(UiKit.Navy, a);
            Sweep(vh, wide, lift, drop, contour);
            Sweep(vh, top, lift, drop, Tint(side, a));
            FaceLight(heading, out float left, out float right);
            Triangle(vh, top[0] + lift, top[1] + lift, top[2] + lift, Tint(Color.Lerp(FaceShade, FaceLit, left), a));
            Triangle(vh, top[0] + lift, top[2] + lift, top[3] + lift, Tint(Color.Lerp(FaceShade, FaceLit, right), a));
        }

        private static Color32 Tint(Color c, float alpha)
        {
            c.a *= alpha;
            return c;
        }

        /// <summary>The volume swept by the dart outline from its top (+ lift) down to top + lift + drop, in one color.</summary>
        private static void Sweep(VertexHelper vh, Vector2[] pts, Vector2 lift, Vector2 drop, Color32 c)
        {
            Vector2 low = lift + drop;
            Triangle(vh, pts[0] + lift, pts[1] + lift, pts[2] + lift, c);
            Triangle(vh, pts[0] + lift, pts[2] + lift, pts[3] + lift, c);
            Triangle(vh, pts[0] + low, pts[1] + low, pts[2] + low, c);
            Triangle(vh, pts[0] + low, pts[2] + low, pts[3] + low, c);
            for (int k = 0; k < 4; k++)
            {
                Vector2 p = pts[k], q = pts[(k + 1) % 4];
                Triangle(vh, p + lift, q + lift, q + low, c);
                Triangle(vh, p + lift, q + low, p + low, c);
            }
        }

        private static void Triangle(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Color32 c)
        {
            int i = vh.currentVertCount;
            vh.AddVert(p0, c, Vector2.zero);
            vh.AddVert(p1, c, Vector2.zero);
            vh.AddVert(p2, c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
        }
    }
}
