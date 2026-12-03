// Bonus level (docs/BONUS_LEVEL_PLAN.md 3g, option 3): the convex bevelled credit coin, built once in code.
// Object space: the coin's axis is Z, its front face looks at -Z (toward the game cameras, which look along +Z), radius 1.
// Profile: a flat front cap out to FaceRadius, a rounded rim (a quarter circle of EdgeRadius, a short straight side wall,
// another quarter circle) and a flat back cap. The solid is convex, so Cull Back with ZWrite Off and ZTest Always draws it
// correctly without a depth buffer, like every other actor draw. The embossed star, the inner ring and the raised gold lip
// are NOT geometry (they would break convexity): CoinLit.shader derives their normals from a height function of the cap.
// Vertex data: POSITION, NORMAL (smooth around the axis, continuous between the caps and the rim) and TEXCOORD0.x = 1 on
// the two caps (where the shader applies the emboss) and 0 on the rim; TEXCOORD0.y = 0.
// Rule v2.7 (field coins): GetField() is the same coin with a HALO quad in front of it in the index buffer (its two
// triangles come first, so within the one draw call the halo is rasterized before the coin and the coin covers it). The
// halo vertices carry TEXCOORD0.y = 1: CoinLit.shader places them flat on the table, around the coin's centre, ignoring the
// coin's rotation (only its world position and uniform scale), and shades them as a soft dark disc. Get() (the UI bake,
// the tests of the convex solid) has no halo.
using System.Collections.Generic;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class CoinMesh
    {
        /// <summary>Radius of the coin in object units (CoinView scales the transform by the world radius).</summary>
        public const float Radius = 1f;
        /// <summary>Half the thickness (object units): the coin is 0.22 thick for a diameter of 2.</summary>
        public const float HalfThickness = 0.11f;
        /// <summary>Radius of the rounded rim's quarter circles.</summary>
        public const float EdgeRadius = 0.07f;
        /// <summary>Where the flat caps meet the rounded rim (CoinLit.shader PIO_COIN_FACE_R uses the same value).</summary>
        public const float FaceRadius = Radius - EdgeRadius;
        /// <summary>Segments around the axis.</summary>
        public const int Segments = 48;
        /// <summary>Segments of each quarter circle of the rim.</summary>
        public const int EdgeSteps = 3;

        /// <summary>Vertices and triangles of the built mesh (tests).</summary>
        public const int VertexCount = 2 * (1 + Segments) + 2 * (EdgeSteps + 1) * Segments;
        public const int TriangleCount = 2 * Segments + (2 * (EdgeSteps + 1) - 1) * Segments * 2;

        /// <summary>Half side of the halo quad of GetField (object units, coin radius 1; the halo shading fades out by HaloRadius).</summary>
        public const float HaloExtent = 1.5f;
        /// <summary>Radius where the halo has faded out (CoinLit.shader PIO_COIN_HALO_R uses the same value).</summary>
        public const float HaloRadius = 1.42f;
        /// <summary>Offset of the halo's centre on the table (object units): a little away from the key light, like a shadow.</summary>
        public static readonly Vector2 HaloOffset = new Vector2(0.07f, -0.1f);
        /// <summary>Vertices and triangles of GetField (the coin plus the halo quad).</summary>
        public const int FieldVertexCount = VertexCount + 4;
        public const int FieldTriangleCount = TriangleCount + 2;

        private static Mesh mesh, fieldMesh;

        /// <summary>The shared coin mesh, built at the first call (and again if something destroyed it).</summary>
        public static Mesh Get()
        {
            if (mesh == null) mesh = Build(false);
            return mesh;
        }

        /// <summary>The coin of the field: the halo quad first, then the coin (one draw call). Built at the first call.</summary>
        public static Mesh GetField()
        {
            if (fieldMesh == null) fieldMesh = Build(true);
            return fieldMesh;
        }

        private static Mesh Build(bool halo)
        {
            var vertices = new List<Vector3>(FieldVertexCount);
            var normals = new List<Vector3>(FieldVertexCount);
            var uvs = new List<Vector2>(FieldVertexCount);
            var triangles = new List<int>(FieldTriangleCount * 3);

            if (halo)
            {
                // The halo quad, table axes (x right, y up), facing the camera (-Z): (0, 2, 1) and (2, 3, 1) are clockwise
                // seen from the camera, as the DomainArea quad. Its z is 0 (the shader replaces the position anyway).
                for (int k = 0; k < 4; k++)
                {
                    float x = HaloOffset.x + ((k & 1) == 0 ? -HaloExtent : HaloExtent);
                    float y = HaloOffset.y + ((k & 2) == 0 ? -HaloExtent : HaloExtent);
                    vertices.Add(new Vector3(x, y, 0f));
                    normals.Add(Vector3.back);
                    uvs.Add(new Vector2(0f, 1f));
                }
                triangles.Add(0);
                triangles.Add(2);
                triangles.Add(1);
                triangles.Add(2);
                triangles.Add(3);
                triangles.Add(1);
            }
            var cos = new float[Segments];
            var sin = new float[Segments];
            for (int i = 0; i < Segments; i++)
            {
                float a = 2f * Mathf.PI * i / Segments;
                cos[i] = Mathf.Cos(a);
                sin[i] = Mathf.Sin(a);
            }

            // Front cap (z = -H, normal -Z). Seen from -Z (x right, y up), (center, p(a + da), p(a)) is clockwise: front facing.
            int front = vertices.Count;
            AddVertex(vertices, normals, uvs, new Vector3(0f, 0f, -HalfThickness), Vector3.back, 1f);
            for (int i = 0; i < Segments; i++)
                AddVertex(vertices, normals, uvs, new Vector3(FaceRadius * cos[i], FaceRadius * sin[i], -HalfThickness), Vector3.back, 1f);
            for (int i = 0; i < Segments; i++)
            {
                int next = (i + 1) % Segments;
                triangles.Add(front);
                triangles.Add(front + 1 + next);
                triangles.Add(front + 1 + i);
            }

            // Back cap (z = +H, normal +Z). Seen from +Z the x axis is mirrored, so the order flips.
            int back = vertices.Count;
            AddVertex(vertices, normals, uvs, new Vector3(0f, 0f, HalfThickness), Vector3.forward, 1f);
            for (int i = 0; i < Segments; i++)
                AddVertex(vertices, normals, uvs, new Vector3(FaceRadius * cos[i], FaceRadius * sin[i], HalfThickness), Vector3.forward, 1f);
            for (int i = 0; i < Segments; i++)
            {
                int next = (i + 1) % Segments;
                triangles.Add(back);
                triangles.Add(back + 1 + i);
                triangles.Add(back + 1 + next);
            }

            // Rim profile in (r, z), from the front cap's edge to the back cap's edge, with its normals (nr, nz).
            int profileCount = 2 * (EdgeSteps + 1);
            var pr = new float[profileCount];
            var pz = new float[profileCount];
            var nr = new float[profileCount];
            var nz = new float[profileCount];
            for (int s = 0; s <= EdgeSteps; s++)
            {
                // Front quarter circle: centre (FaceRadius, -H + E), angle -90 to 0 degrees.
                float t = -0.5f * Mathf.PI + 0.5f * Mathf.PI * s / EdgeSteps;
                nr[s] = Mathf.Cos(t);
                nz[s] = Mathf.Sin(t);
                pr[s] = FaceRadius + EdgeRadius * nr[s];
                pz[s] = -HalfThickness + EdgeRadius + EdgeRadius * nz[s];
                // Back quarter circle: centre (FaceRadius, H - E), angle 0 to 90 degrees.
                int k = EdgeSteps + 1 + s;
                float u = 0.5f * Mathf.PI * s / EdgeSteps;
                nr[k] = Mathf.Cos(u);
                nz[k] = Mathf.Sin(u);
                pr[k] = FaceRadius + EdgeRadius * nr[k];
                pz[k] = HalfThickness - EdgeRadius + EdgeRadius * nz[k];
            }
            int rim = vertices.Count;
            for (int k = 0; k < profileCount; k++)
            {
                for (int i = 0; i < Segments; i++)
                {
                    AddVertex(vertices, normals, uvs,
                        new Vector3(pr[k] * cos[i], pr[k] * sin[i], pz[k]),
                        new Vector3(nr[k] * cos[i], nr[k] * sin[i], nz[k]), 0f);
                }
            }
            // Strips between consecutive profile rings. With A = (ring k, segment i), B = (k, i + 1), C = (k + 1, i + 1),
            // D = (k + 1, i), z growing with k: (A, B, C) and (A, C, D) are clockwise seen from outside.
            for (int k = 0; k + 1 < profileCount; k++)
            {
                for (int i = 0; i < Segments; i++)
                {
                    int next = (i + 1) % Segments;
                    int a = rim + k * Segments + i;
                    int b = rim + k * Segments + next;
                    int c = rim + (k + 1) * Segments + next;
                    int d = rim + (k + 1) * Segments + i;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(d);
                }
            }

            var m = new Mesh { name = halo ? "PIO_CoinFieldMesh" : "PIO_CoinMesh", hideFlags = HideFlags.DontUnloadUnusedAsset };
            m.SetVertices(vertices);
            m.SetNormals(normals);
            m.SetUVs(0, uvs);
            m.SetTriangles(triangles, 0);
            m.RecalculateBounds();
            // The halo stays flat on the table whatever the coin's spin: a cube around every halo point (the AABB of the
            // rotated cube still contains its inscribed sphere), so the renderer is never culled while its halo shows.
            if (halo) m.bounds = new Bounds(Vector3.zero, Vector3.one * (2f * (HaloExtent + 0.25f)));
            return m;
        }

        private static void AddVertex(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, Vector3 position, Vector3 normal, float face)
        {
            vertices.Add(position);
            normals.Add(normal);
            uvs.Add(new Vector2(face, 0f));
        }
    }
}
