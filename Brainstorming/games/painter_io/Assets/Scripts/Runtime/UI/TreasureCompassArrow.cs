// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the needle of the golden compass of the treasure maze
// (TreasureMazeFx), a small gold dart drawn as a mesh: a navy contour, a raised ridge along its axis so its two faces are
// lit differently (light from the upper left of the dart's own frame), a darker gold thickness under it. It points
// along +x of its rect: the owner rotates the RectTransform toward the chest.
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    // Graphic itself does not require a CanvasRenderer: without it nothing is drawn, silently.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TreasureCompassArrow : MaskableGraphic
    {
        private static readonly Vector2[] Shape =
        {
            new Vector2(0.98f, 0f), new Vector2(-0.72f, 0.66f), new Vector2(-0.34f, 0f), new Vector2(-0.72f, -0.66f),
        };
        private static readonly Vector2 Centroid = new Vector2(-0.2f, 0f);
        public const float Contour = 0.2f, Thickness = 0.22f;
        private static readonly Color FaceLit = new Color32(0xFF, 0xF1, 0xA8, 0xFF);
        private static readonly Color FaceShade = new Color32(0xE0, 0x9A, 0x1E, 0xFF);
        private static readonly Color Side = new Color32(0x8A, 0x56, 0x0C, 0xFF);

        private readonly Vector2[] top = new Vector2[4];
        private readonly Vector2[] wide = new Vector2[4];

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            float half = Mathf.Min(r.width, r.height) * 0.5f;
            if (half <= 0.5f) return;
            Vector2 c = r.center;
            for (int k = 0; k < 4; k++)
            {
                Vector2 p = Shape[k];
                top[k] = c + p * half;
                wide[k] = c + (p + (p - Centroid).normalized * Contour) * half;
            }
            float a = color.a;
            var drop = new Vector2(0f, -Thickness * half);
            Quad(vh, wide, Vector2.zero, drop, Tint(UiKit.Navy, a));
            Quad(vh, top, Vector2.zero, drop, Tint(Side, a));
            Triangle(vh, top[0], top[1], top[2], Tint(FaceLit, a));
            Triangle(vh, top[0], top[2], top[3], Tint(FaceShade, a));
        }

        private static Color32 Tint(Color c, float alpha)
        {
            c.a *= alpha;
            return c;
        }

        /// <summary>The dart outline filled, and again lowered by drop with the sides between (its thickness).</summary>
        private static void Quad(VertexHelper vh, Vector2[] pts, Vector2 lift, Vector2 drop, Color32 c)
        {
            Vector2 low = lift + drop;
            Triangle(vh, pts[0] + low, pts[1] + low, pts[2] + low, c);
            Triangle(vh, pts[0] + low, pts[2] + low, pts[3] + low, c);
            for (int k = 0; k < 4; k++)
            {
                Vector2 p = pts[k], q = pts[(k + 1) % 4];
                Triangle(vh, p + lift, q + lift, q + low, c);
                Triangle(vh, p + lift, q + low, p + low, c);
            }
            Triangle(vh, pts[0] + lift, pts[1] + lift, pts[2] + lift, c);
            Triangle(vh, pts[0] + lift, pts[2] + lift, pts[3] + lift, c);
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
