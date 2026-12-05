// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5.2): the 3D treasure chest of the maze, built once in code (the
// bonus levels use no binary asset). Two meshes drawn by TreasureChestView with ChestLit.shader:
// - Body: the open box. Object space: x right, y up, z toward the BACK (the front face looks at -Z, toward the game
//   cameras, which look along +Z, like CoinMesh); the base centre is the origin, the box is BodyHeight tall. Its footprint
//   is a rounded rectangle (CornerRadius, CornerSegments per corner): rounded vertical edges, rounded gold bands with a
//   rolled top edge and a rounded inner lip, straps with a rounded section, a bevelled lock plate with rivets and a keyhole.
// - Lid: a domed lid (a straight gold trim, then a half ellipse of ArcSegments segments) whose two ends are rounded
//   (LidRound, LidRoundSegments), built in hinge space: origin on the hinge line (the body's back top edge, HingeOffset in
//   body space), closed it covers z in [-LidDepth, 0]; a positive rotation about +X opens it. Two rounded gold bands
//   follow the dome, a bevelled hasp hangs over the lock plate.
//
// Every actor draws with ZWrite Off and ZTest Always (no depth buffer), so the triangles are written in painter's order
// for the view TreasureChestView gives the chest (tilted toward the camera and turned 18 degrees, so every view ray goes
// DOWN, toward the back and toward -x in chest space, ViewDir). The rule that keeps it exact: each part is a convex
// piece (Cull Back hides its far faces, so its own order does not matter), and a part is written after every part it
// can cover. Parts that would be hidden behind the box for this pose are not built at all (the left strap, the bottom
// band's ledge on the left and the back, the back half of the lid's bands): drawn late they would show through.
// - Body: the dark outline (an expanded rounded box with its winding reversed: only its far faces are front facing, so
//   it covers the silhouette plus OutlineWidth), the inside (inner walls, the gold heap, then the loose coins and gems
//   sorted from the back to the front), the outer walls between the bands, the bands (the top one carries the rim), the
//   straps, the lock plate and its keyhole, the rivets. The inside stays below the rim, so the outer walls drawn after it
//   hide what they must, and nothing of the inside rises over the rim.
// - Lid (its renderer sorts after the body's): its outline, the convex rounded dome and its trim, its bands, the hasp,
//   and LAST its flat underside. The lid always sits above the rim plane, so it is nearer than the body on every ray
//   (draw it after); closed, its underside is back facing (culled); open, the underside is the face nearest the camera
//   and covers the rest of the lid.
// Vertex data: POSITION, NORMAL (smooth on every curved part, flat on the flat faces and the gem facets), COLOR (linear
// albedo; on the heap the alpha holds a twinkle phase), TEXCOORD0 = (material kind, weight of the light from inside),
// TEXCOORD1 = (u along the planks, v across them: plank i spans [i, i+1), ambient occlusion 0..1, plank seed).
using System.Collections.Generic;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class TreasureChestMesh
    {
        /// <summary>Box half width (x), half depth (z), height (y), wall thickness, in object units.</summary>
        public const float HalfWidth = 0.5f, HalfDepth = 0.32f, BodyHeight = 0.5f, Wall = 0.055f;
        /// <summary>Radius of the box's rounded vertical edges, and segments per corner.</summary>
        public const float CornerRadius = 0.07f;
        public const int CornerSegments = 5;
        /// <summary>The lid overhangs the box (and its bands) by this much at the front and the sides.</summary>
        public const float LidOverhang = 0.022f;
        /// <summary>Height of the lid's straight band, then of its dome.</summary>
        public const float LidStraight = 0.05f, LidDome = 0.2f;
        /// <summary>Depth of the lid (front to hinge) and its half width.</summary>
        public const float LidDepth = 2f * HalfDepth + LidOverhang, LidHalfWidth = HalfWidth + LidOverhang;
        /// <summary>Radius of the lid's rounded ends, and its segments.</summary>
        public const float LidRound = 0.08f;
        public const int LidRoundSegments = 4;
        /// <summary>Width of the dark outline around the box and the lid.</summary>
        public const float OutlineWidth = 0.036f;
        /// <summary>Top of the gold heap inside (its centre) and its lowest point (the corners), both under the rim.</summary>
        public const float HeapTop = 0.44f, HeapBase = 0.30f;
        /// <summary>Planks across the dome, and segments of the dome's arc.</summary>
        public const int LidPlanks = 5, ArcSegments = 18;

        /// <summary>Material kinds (TEXCOORD0.x), read by ChestLit.shader.</summary>
        public const float KindWood = 0f, KindGold = 1f, KindOutline = 2f, KindHeap = 3f, KindGem = 4f, KindDark = 5f;

        /// <summary>The hinge line's centre in body space (the back top edge of the box).</summary>
        public static readonly Vector3 HingeOffset = new Vector3(0f, BodyHeight, HalfDepth);

        /// <summary>The view direction in chest space for TreasureChestView's pose (the cameras look along world +Z).</summary>
        public static Vector3 ViewDir => Quaternion.Inverse(TreasureChestView.Pose) * Vector3.forward;

        private const float BandOut = 0.016f, BandRound = 0.006f, RimRound = 0.012f, LipRound = 0.008f;
        private const float StrapOut = 0.022f, StrapRound = 0.008f, StrapX = 0.29f, StrapHalf = 0.035f;
        private const float TopBand = 0.065f, BottomBand = 0.06f, PlankHeight = (BodyHeight - TopBand - BottomBand) / 3f;
        private const float PlateHalfW = 0.075f, PlateHalfH = 0.0975f, PlateY = 0.3325f, PlateOut = 0.024f, PlateBevel = 0.008f;
        private const float HaspOut = 0.028f, HaspBevel = 0.008f;
        private const float S45 = 0.70710678f;

        private static Mesh body, lid;

        /// <summary>The shared body mesh, built at the first call (and again if something destroyed it).</summary>
        public static Mesh Body
        {
            get
            {
                if (body == null) body = BuildBody();
                return body;
            }
        }

        /// <summary>The shared lid mesh (hinge space), built at the first call.</summary>
        public static Mesh Lid
        {
            get
            {
                if (lid == null) lid = BuildLid();
                return lid;
            }
        }

        // Palette (sRGB, turned linear when written: the project renders in linear space). The wood's plank tones, grain and
        // seams come from the shader (TEXCOORD1), so one albedo per part is enough.
        private static readonly Color Wood = Hex(0x9A4A20), WoodEnd = Hex(0x7E3818);
        private static readonly Color Inner = Hex(0x4A1C0C), UndersideColor = Hex(0x55220F);
        private static readonly Color Gold = Hex(0xF4C33F), GoldLow = Hex(0xD99A26), GoldHigh = Hex(0xFFE27A);
        private static readonly Color Ruby = Hex(0xE8264A), Sapphire = Hex(0x2F8CFF), Emerald = Hex(0x23D07A);
        private static readonly Color Keyhole = Hex(0x1A0A05), OutlineColor = Hex(0x24110A);

        // ------------------------------------------------------------------------------------------------------------
        // Body.

        public static Mesh BuildBody()
        {
            var b = new Builder();
            const float h = BodyHeight, t = Wall, y0 = BottomBand, y1 = BodyHeight - TopBand;
            var ring = new Ring(HalfWidth, HalfDepth, CornerRadius, CornerSegments);
            var up = new Frame(Vector3.zero, Vector3.right, Vector3.forward, Vector3.up);
            Vector3 view = ViewDir;
            var toCamera = new Vector2(-view.x, -view.z);

            // 1. Outline: the expanded rounded box, reversed (its far sides and its bottom).
            float o = OutlineWidth + BandOut, ob = -OutlineWidth * 0.6f;
            Sweep(b, ring, up, new[] { new PP(o, ob, 1f, 0f, 0f, 1f, 0f), new PP(o, h + OutlineWidth * 0.3f, 1f, 0f, 0f, 1f, 0f) },
                  OutlineColor, KindOutline, 0f, -1f, Vector2.zero, -2f);
            RingFan(b, ring, up, o, ob, Vector3.down, OutlineColor, KindOutline, 0f, -1f);

            // 2. The inside: inner walls (lit from the inside once open, dark low down), the gold heap, the coins and gems on it.
            const float floor = 0.1f;
            Sweep(b, ring, up, new[]
            {
                new PP(-t, floor, -1f, 0f, (floor - y0) / PlankHeight, 0.3f, 0.45f),
                new PP(-t, HeapBase - 0.02f, -1f, 0f, (HeapBase - 0.02f - y0) / PlankHeight, 0.55f, 0.45f),
                new PP(-t, h - LipRound, -1f, 0f, (h - LipRound - y0) / PlankHeight, 0.8f, 0.45f),
            }, Inner, KindWood, 5f, 1f, Vector2.zero, -2f);
            float ix = HalfWidth - t, iz = HalfDepth - t;
            Heap(b, ix, iz);
            HeapItems(b, ix, iz);

            // 3. Outer walls between the bands: three planks (seams, grain and tones in the shader), darker in the creases
            //    along the bands.
            const float crease = 0.04f;
            Sweep(b, ring, up, new[]
            {
                new PP(0f, y0, 1f, 0f, 0f, 0.5f, 0f),
                new PP(0f, y0 + crease, 1f, 0f, crease / PlankHeight, 1f, 0f),
                new PP(0f, y1 - crease, 1f, 0f, 3f - crease / PlankHeight, 1f, 0f),
                new PP(0f, y1, 1f, 0f, 3f, 0.62f, 0f),
            }, Wood, KindWood, 1f, 1f, Vector2.zero, -2f);

            // 4. The bands. The bottom one: a rounded section; its top ledge only where the wall faces the camera (elsewhere
            //    the box hides it). The top one: rounded, rolled over into the gold rim and a rounded inner lip, darker just
            //    under the lid's rim.
            const float br = BandRound, rr = RimRound, lr = LipRound;
            Sweep(b, ring, up, new[]
            {
                new PP(BandOut - br + br * S45, br - br * S45, S45, -S45, 0f, 0.8f, 0f),
                new PP(BandOut, br, 1f, 0f, 0f, 1f, 0f),
                new PP(BandOut, y0 - br, 1f, 0f, 0f, 1f, 0f),
                new PP(BandOut - br + br * S45, y0 - br + br * S45, S45, S45, 0f, 1f, 0f),
                new PP(BandOut - br, y0, 0f, 1f, 0f, 0.95f, 0f),
                new PP(0f, y0, 0f, 1f, 0f, 0.65f, 0f),
            }, Gold, KindGold, 0f, 1f, toCamera, -0.05f);
            Sweep(b, ring, up, new[]
            {
                new PP(BandOut - br + br * S45, y1 + br - br * S45, S45, -S45, 0f, 0.8f, 0f),
                new PP(BandOut, y1 + br, 1f, 0f, 0f, 0.95f, 0f),
                new PP(BandOut, h - rr, 1f, 0f, 0f, 0.72f, 0f),
                new PP(BandOut - rr + rr * S45, h - rr + rr * S45, S45, S45, 0f, 0.85f, 0f),
                new PP(BandOut - rr, h, 0f, 1f, 0f, 1f, 0.15f),
                new PP(-t + lr, h, 0f, 1f, 0f, 0.95f, 0.3f),
                new PP(-t + lr - lr * S45, h - lr + lr * S45, -S45, S45, 0f, 0.85f, 0.3f),
                new PP(-t, h - lr, -1f, 0f, 0f, 0.7f, 0.3f),
            }, Gold, KindGold, 0f, 1f, Vector2.zero, -2f);

            // 5. Straps with a rounded section: two on the front, one on the right side (the left one is hidden by the box).
            for (int s = -1; s <= 1; s += 2)
            {
                var path = new[] { new Vector3(s * StrapX, y0, -HalfDepth), new Vector3(s * StrapX, y1, -HalfDepth) };
                Strap(b, path, new[] { Vector3.back, Vector3.back }, Vector3.right, new[] { 0.85f, 0.8f }, false, true, path.Length);
            }
            var side = new[] { new Vector3(HalfWidth, y0, 0f), new Vector3(HalfWidth, y1, 0f) };
            Strap(b, side, new[] { Vector3.right, Vector3.right }, Vector3.forward, new[] { 0.85f, 0.8f }, false, true, side.Length);

            // 6. The lock: a bevelled rounded plate, its keyhole (a round hole and a flared slot).
            var plateRing = new Ring(PlateHalfW, PlateHalfH, 0.03f, 3);
            var plate = new Frame(new Vector3(0f, PlateY, -HalfDepth), Vector3.right, Vector3.up, Vector3.back);
            const float pb = PlateBevel;
            Sweep(b, plateRing, plate, new[]
            {
                new PP(0f, 0f, 1f, 0.1f, 0f, 0.55f, 0f),
                new PP(0f, PlateOut - pb, 1f, 0f, 0f, 0.95f, 0f),
                new PP(-pb + pb * S45, PlateOut - pb + pb * S45, S45, S45, 0f, 1f, 0f),
                new PP(-pb, PlateOut, 0f, 1f, 0f, 1f, 0f),
            }, GoldHigh, KindGold, 0f, 1f, Vector2.zero, -2f);
            RingFan(b, plateRing, plate, -pb, PlateOut, Vector3.back, GoldHigh, KindGold, 0f, 1f);
            float kz = -HalfDepth - PlateOut - 0.0015f, ky = PlateY + 0.012f;
            var hole = new List<Vector3>(10);
            for (int k = 0; k < 10; k++)
            {
                float a = k * Mathf.PI * 0.2f;
                hole.Add(new Vector3(0.019f * Mathf.Cos(a), ky + 0.019f * Mathf.Sin(a), kz));
            }
            b.Fan(hole, Vector3.back, Keyhole.linear, KindDark, 0f, 1f, 0f, Vector3.zero, Vector3.zero, 1f);
            b.QuadFlat(new Vector3(-0.007f, ky - 0.008f, kz), new Vector3(0.007f, ky - 0.008f, kz), new Vector3(0.012f, ky - 0.058f, kz),
                       new Vector3(-0.012f, ky - 0.058f, kz), Vector3.back, Keyhole.linear, KindDark, 0f);

            // 7. Rivets: on the straps near their ends and on the plate's corners.
            for (int s = -1; s <= 1; s += 2)
            {
                Rivet(b, new Vector3(s * StrapX, y0 + 0.03f, -HalfDepth - StrapOut), Vector3.back, 0.012f);
                Rivet(b, new Vector3(s * StrapX, y1 - 0.03f, -HalfDepth - StrapOut), Vector3.back, 0.012f);
                Rivet(b, new Vector3(s * 0.052f, PlateY - 0.075f, -HalfDepth - PlateOut), Vector3.back, 0.0095f);
                Rivet(b, new Vector3(s * 0.052f, PlateY + 0.072f, -HalfDepth - PlateOut), Vector3.back, 0.0095f);
            }
            Rivet(b, new Vector3(HalfWidth + StrapOut, y0 + 0.03f, 0f), Vector3.right, 0.012f);
            Rivet(b, new Vector3(HalfWidth + StrapOut, y1 - 0.03f, 0f), Vector3.right, 0.012f);

            return b.ToMesh("PIO_ChestBody");
        }

        /// <summary>Height of the gold heap at (x, z) inside the box (a paraboloid cap, convex: no self occlusion).</summary>
        public static float HeapHeight(float x, float z)
        {
            float u = x / (HalfWidth - Wall), v = z / (HalfDepth - Wall);
            return HeapTop - (HeapTop - HeapBase) / 1.2f * (0.7f * u * u + 0.5f * v * v);
        }

        private static Vector3 HeapNormal(float x, float z)
        {
            float ax = HalfWidth - Wall, az = HalfDepth - Wall, k = (HeapTop - HeapBase) / 1.2f;
            float dx = -k * 1.4f * x / (ax * ax), dz = -k * 1.0f * z / (az * az);
            return new Vector3(-dx, 1f, -dz).normalized;
        }

        private static void Heap(Builder b, float ix, float iz)
        {
            const int nx = 12, nz = 8;
            int first = b.Count;
            for (int j = 0; j <= nz; j++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    float u = -1f + 2f * i / nx, w = -1f + 2f * j / nz;
                    float x = u * ix, z = w * iz;
                    Color c = Color.Lerp(GoldLow, GoldHigh, Hash(i * 7.31f + j * 3.17f)).linear;
                    c.a = Hash(i * 1.93f + j * 5.71f + 2.5f);   // twinkle phase
                    float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(w));
                    b.Vert(new Vector3(x, HeapHeight(x, z), z), HeapNormal(x, z), c, KindHeap, 1f, new Vector4(0f, 0f, 1f - 0.5f * edge * edge * edge, 0f));
                }
            }
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int a = first + j * (nx + 1) + i;
                    b.Quad(a, a + 1, a + nx + 2, a + nx + 1, 1f);
                }
            }
        }

        private struct Item
        {
            public float U, V;
            public int Gem;   // 0 a coin, 1 ruby, 2 sapphire, 3 emerald
        }

        private static readonly Item[] Items =
        {
            new Item { U = -0.55f, V = 0.30f }, new Item { U = -0.12f, V = 0.62f }, new Item { U = 0.38f, V = 0.50f },
            new Item { U = 0.68f, V = 0.02f }, new Item { U = -0.72f, V = -0.22f }, new Item { U = 0.02f, V = -0.18f },
            new Item { U = 0.80f, V = 0.62f },
            new Item { U = 0.20f, V = 0.16f, Gem = 1 }, new Item { U = -0.36f, V = 0.00f, Gem = 2 }, new Item { U = 0.48f, V = -0.40f, Gem = 3 },
        };

        private static void HeapItems(Builder b, float ix, float iz)
        {
            // Back to front (larger z first): a nearer item may cover a farther one, never the reverse.
            var order = new List<Item>(Items);
            order.Sort((p, q) => q.V.CompareTo(p.V));
            foreach (Item it in order)
            {
                float x = it.U * ix, z = it.V * iz;
                Vector3 n = HeapNormal(x, z);
                Vector3 p = new Vector3(x, HeapHeight(x, z), z);
                if (it.Gem == 0) Coin(b, p + n * 0.002f, n, 0.052f);
                else Gem(b, p + n * 0.012f, it.Gem == 1 ? Ruby : it.Gem == 2 ? Sapphire : Emerald, 0.046f);
            }
        }

        /// <summary>A coin lying on the heap: a thin cylinder (its rim and its top face), convex.</summary>
        private static void Coin(Builder b, Vector3 centre, Vector3 n, float radius)
        {
            const int seg = 8;
            const float thick = 0.011f;
            Basis(n, out Vector3 t1, out Vector3 t2);
            Color gold = Gold.linear, rim = GoldLow.linear;
            var face = new List<Vector3>(seg);
            for (int k = 0; k < seg; k++)
            {
                float a0 = k * Mathf.PI * 2f / seg, a1 = (k + 1) * Mathf.PI * 2f / seg;
                Vector3 d0 = t1 * Mathf.Cos(a0) + t2 * Mathf.Sin(a0), d1 = t1 * Mathf.Cos(a1) + t2 * Mathf.Sin(a1);
                var s = new Vector4(0f, 0f, 0.8f, 0f);
                int i0 = b.Vert(centre + d0 * radius, d0, rim, KindGold, 1f, s);
                int i1 = b.Vert(centre + d1 * radius, d1, rim, KindGold, 1f, s);
                int i2 = b.Vert(centre + d1 * radius + n * thick, d1, rim, KindGold, 1f, s);
                int i3 = b.Vert(centre + d0 * radius + n * thick, d0, rim, KindGold, 1f, s);
                b.Quad(i0, i1, i2, i3, 1f);
                face.Add(centre + d0 * radius + n * thick);
            }
            b.Fan(face, n, gold, KindGold, 1f, 1f, 0f, Vector3.zero, Vector3.zero, 1f);
        }

        /// <summary>A cut gem: a girdle of six, a crown up to a small table, a pavilion down to the culet; flat facets.</summary>
        private static void Gem(Builder b, Vector3 centre, Color srgb, float r)
        {
            Color c = srgb.linear;
            var girdle = new Vector3[6];
            var table = new Vector3[6];
            for (int k = 0; k < 6; k++)
            {
                float a = (k + 0.5f) * Mathf.PI / 3f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                girdle[k] = centre + d * r;
                table[k] = centre + d * (r * 0.5f) + Vector3.up * (r * 0.5f);
            }
            Vector3 culet = centre - Vector3.up * r * 0.8f;
            for (int k = 0; k < 6; k++)
            {
                int m = (k + 1) % 6;
                b.Facet(girdle[k], girdle[m], table[m], centre, c, KindGem);
                b.Facet(girdle[k], table[m], table[k], centre, c, KindGem);
                b.Facet(girdle[k], girdle[m], culet, centre, c, KindGem);
            }
            b.Fan(new List<Vector3>(table), Vector3.up, c, KindGem, 1f, 1f, 0f, Vector3.zero, Vector3.zero, 1f);
        }

        /// <summary>
        /// A strap with a rounded section along a path (points on the surface it lies on, with that surface's outward
        /// normal), lateral across it; first 'count' path points used; caps where asked (their normal along the path).
        /// </summary>
        private static void Strap(Builder b, Vector3[] path, Vector3[] outward, Vector3 lateral, float[] pathAo, bool capStart, bool capEnd, int count)
        {
            const float w = StrapHalf, o = StrapOut, rs = StrapRound;
            float[] cl = { -w, -w + 0.3f * rs, -w + rs, w - rs, w - 0.3f * rs, w };
            float[] co = { 0f, o - 0.3f * rs, o, o, o - 0.3f * rs, 0f };
            float[] nl = { -1f, -0.75f, -0.2f, 0.2f, 0.75f, 1f };
            float[] no = { 0.1f, 0.66f, 0.98f, 0.98f, 0.66f, 0.1f };
            float[] ca = { 0.55f, 0.85f, 1f, 1f, 0.85f, 0.55f };
            Color gold = Gold.linear;
            for (int p = 0; p + 1 < count; p++)
            {
                for (int c = 0; c + 1 < cl.Length; c++)
                {
                    int i0 = StrapVert(b, path[p], outward[p], lateral, cl[c], co[c], nl[c], no[c], ca[c] * pathAo[p], gold);
                    int i1 = StrapVert(b, path[p], outward[p], lateral, cl[c + 1], co[c + 1], nl[c + 1], no[c + 1], ca[c + 1] * pathAo[p], gold);
                    int i2 = StrapVert(b, path[p + 1], outward[p + 1], lateral, cl[c + 1], co[c + 1], nl[c + 1], no[c + 1], ca[c + 1] * pathAo[p + 1], gold);
                    int i3 = StrapVert(b, path[p + 1], outward[p + 1], lateral, cl[c], co[c], nl[c], no[c], ca[c] * pathAo[p + 1], gold);
                    b.Quad(i0, i1, i2, i3, 1f);
                }
            }
            for (int end = 0; end < 2; end++)
            {
                if (end == 0 ? !capStart : !capEnd) continue;
                int p = end == 0 ? 0 : count - 1;
                Vector3 tangent = end == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2];
                var cap = new List<Vector3>(cl.Length);
                for (int c = 0; c < cl.Length; c++) cap.Add(path[p] + lateral * cl[c] + outward[p] * co[c]);
                b.Fan(cap, tangent.normalized, Gold.linear, KindGold, 0f, 0.9f, 0f, Vector3.zero, Vector3.zero, 1f);
            }
        }

        private static int StrapVert(Builder b, Vector3 p, Vector3 outward, Vector3 lateral, float l, float o, float nl, float no, float ao, Color c)
        {
            return b.Vert(p + lateral * l + outward * o, (lateral * nl + outward * no).normalized, c, KindGold, 0f, new Vector4(0f, 0f, ao, 0f));
        }

        /// <summary>A small domed rivet on a surface (base ring, shoulder ring, apex; smooth).</summary>
        private static void Rivet(Builder b, Vector3 centre, Vector3 n, float r)
        {
            const int seg = 6;
            Basis(n, out Vector3 t1, out Vector3 t2);
            Color c = GoldHigh.linear;
            float hgt = 0.55f * r;
            int apex = b.Vert(centre + n * hgt, n, c, KindGold, 0f, new Vector4(0f, 0f, 1f, 0f));
            int baseFirst = b.Count;
            for (int k = 0; k < seg; k++)
            {
                float a = k * Mathf.PI * 2f / seg;
                Vector3 d = t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a);
                b.Vert(centre + d * r, (n * 0.45f + d * 0.9f).normalized, c, KindGold, 0f, new Vector4(0f, 0f, 0.6f, 0f));
                b.Vert(centre + d * (0.6f * r) + n * (0.75f * hgt), (n * 0.85f + d * 0.55f).normalized, c, KindGold, 0f, new Vector4(0f, 0f, 0.95f, 0f));
            }
            for (int k = 0; k < seg; k++)
            {
                int m = (k + 1) % seg;
                int b0 = baseFirst + 2 * k, s0 = b0 + 1, b1 = baseFirst + 2 * m, s1 = b1 + 1;
                b.Quad(b0, b1, s1, s0, 1f);
                b.Tri(s0, s1, apex, 1f);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Lid (hinge space).

        /// <summary>A point of the lid's closed section at x = 0: position (z, y), outward normal (z, y), plank v, ao, bottom.</summary>
        private struct LP
        {
            public float Z, Y, NZ, NY, V, Ao;
            public bool Bottom;
        }

        public static Mesh BuildLid()
        {
            var b = new Builder();
            LP[] prof = LidProfile();
            int last = prof.Length - 1;
            float o = OutlineWidth;

            // 1. Outline: the same rounded solid grown by OutlineWidth, reversed (its far faces). Its bottom edges are pulled in, so
            //    under the lid's front it leaves only a thin dark seam on the body's top band.
            LidShell(b, prof, LidHalfWidth + o, o, -o * 0.35f, o * 0.6f, 2, true);

            // 2. The dome and its gold trim (front and back straight parts), with rounded ends; the flat end caps.
            LidShell(b, prof, LidHalfWidth, 0f, 0f, 0f, LidRoundSegments, false);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * LidHalfWidth;
                var n = new Vector3(side, 0f, 0f);
                var trim = new List<Vector3>(4)
                {
                    LidPoint(prof[0], x, -LidRound, 0f), LidPoint(prof[1], x, -LidRound, 0f),
                    LidPoint(prof[last - 1], x, -LidRound, 0f), LidPoint(prof[last], x, -LidRound, 0f),
                };
                b.Fan(trim, n, Gold.linear, KindGold, 0f, 0.85f, 0f, Vector3.zero, Vector3.zero, 1f);
                var arc = new List<Vector3>(ArcSegments + 1);
                for (int k = 1; k < last; k++) arc.Add(LidPoint(prof[k], x, -LidRound, 0f));
                b.Fan(arc, n, WoodEnd.linear, KindWood, 0f, 0.95f, 7f, Vector3.forward, Vector3.up * 14f, 1f);
            }

            // 3. Two rounded gold bands over the dome, continuing the body's straps (only the half the camera can see: the
            //    back slope is hidden by the dome's crest), their rivets; the hasp over the lock plate.
            int bandPoints = 2 + Mathf.RoundToInt(ArcSegments * (1f - 50f / 180f));
            for (int side = -1; side <= 1; side += 2)
            {
                var path = new Vector3[bandPoints];
                var outward = new Vector3[bandPoints];
                var ao = new float[bandPoints];
                for (int k = 0; k < bandPoints; k++)
                {
                    path[k] = new Vector3(side * StrapX, prof[k].Y, prof[k].Z);
                    outward[k] = new Vector3(0f, prof[k].NY, prof[k].NZ);
                    ao[k] = k == 0 ? 0.8f : 1f;
                }
                Strap(b, path, outward, Vector3.right, ao, true, true, bandPoints);
                Rivet(b, new Vector3(side * StrapX, LidStraight * 0.5f, -LidDepth - StrapOut), Vector3.back, 0.012f);
            }
            float haspTop = LidStraight + 0.02f, haspBottom = -0.1f, haspY = 0.5f * (haspTop + haspBottom);
            var haspRing = new Ring(0.048f, 0.5f * (haspTop - haspBottom), 0.028f, 2);
            var hasp = new Frame(new Vector3(0f, haspY, -LidDepth), Vector3.right, Vector3.up, Vector3.back);
            const float hb = HaspBevel;
            Sweep(b, haspRing, hasp, new[]
            {
                new PP(0f, 0f, 1f, 0.1f, 0f, 0.55f, 0f),
                new PP(0f, HaspOut - hb, 1f, 0f, 0f, 0.95f, 0f),
                new PP(-hb + hb * S45, HaspOut - hb + hb * S45, S45, S45, 0f, 1f, 0f),
                new PP(-hb, HaspOut, 0f, 1f, 0f, 1f, 0f),
            }, GoldHigh, KindGold, 0f, 1f, Vector2.zero, -2f);
            RingFan(b, haspRing, hasp, -hb, HaspOut, Vector3.back, GoldHigh, KindGold, 0f, 1f);
            float sz = -LidDepth - HaspOut - 0.0015f;
            b.QuadFlat(new Vector3(-0.016f, haspBottom + 0.022f, sz), new Vector3(0.016f, haspBottom + 0.022f, sz),
                       new Vector3(0.016f, haspBottom + 0.046f, sz), new Vector3(-0.016f, haspBottom + 0.046f, sz), Vector3.back, Keyhole.linear, KindDark, 0f);
            Rivet(b, new Vector3(0f, LidStraight - 0.004f, -LidDepth - HaspOut), Vector3.back, 0.011f);

            // 4. The underside, last: dark inner planks (seams in the shader), lit from the inside once open, darker at the edges.
            Underside(b);
            return b.ToMesh("PIO_ChestLid");
        }

        /// <summary>The closed lid's section: front bottom, front top (the trim), the arc over the dome, back top, back bottom.</summary>
        private static LP[] LidProfile()
        {
            float zc = -LidDepth * 0.5f, rz = LidDepth * 0.5f, ry = LidDome, s = LidStraight;
            var p = new LP[ArcSegments + 3];
            p[0] = new LP { Z = zc - rz, Y = 0f, NZ = -1f, NY = 0f, V = 0f, Ao = 0.78f, Bottom = true };
            for (int k = 0; k <= ArcSegments; k++)
            {
                float phi = Mathf.PI * (1f - k / (float)ArcSegments);
                var n = new Vector2(Mathf.Cos(phi) / rz, Mathf.Sin(phi) / ry).normalized;
                p[k + 1] = new LP { Z = zc + rz * Mathf.Cos(phi), Y = s + ry * Mathf.Sin(phi), NZ = n.x, NY = n.y, V = LidPlanks * k / (float)ArcSegments, Ao = 1f };
            }
            p[1].Ao = 0.92f;
            p[ArcSegments + 2] = new LP { Z = zc + rz, Y = 0f, NZ = 1f, NY = 0f, V = LidPlanks, Ao = 0.78f, Bottom = true };
            return p;
        }

        /// <summary>A section point at x, pushed 'grow' along its normal (the bottom points only along z, by grow - bottomPull, at height 'bottom').</summary>
        private static Vector3 LidPoint(LP p, float x, float grow, float bottom, float bottomPull = 0f)
        {
            return p.Bottom ? new Vector3(x, bottom, p.Z + p.NZ * (grow - bottomPull)) : new Vector3(x, p.Y + p.NY * grow, p.Z + p.NZ * grow);
        }

        /// <summary>
        /// The lid's swept surface between its two rounded ends: columns from the left end (theta 90 down to 0 degrees) to the
        /// right end (0 up to 90); a column at theta lies at x = +-(halfX - LidRound + LidRound sin theta), its section pushed
        /// grow - LidRound (1 - cos theta) along the normals, its normal tilted toward +-x by theta. The outline (reversed)
        /// also closes its ends and its bottom; the visible shell leaves the bottom to Underside.
        /// </summary>
        private static void LidShell(Builder b, LP[] prof, float halfX, float grow, float bottom, float bottomPull, int roundSegs, bool outline)
        {
            int cols = 2 * (roundSegs + 1);
            var cx = new float[cols];
            var cg = new float[cols];
            var cs = new float[cols];   // sin theta, signed by the side
            var cc = new float[cols];   // cos theta
            for (int c = 0; c < cols; c++)
            {
                int k = c <= roundSegs ? roundSegs - c : c - roundSegs - 1;
                float side = c <= roundSegs ? -1f : 1f;
                float th = 0.5f * Mathf.PI * k / roundSegs;
                cx[c] = side * (halfX - LidRound + LidRound * Mathf.Sin(th));
                cg[c] = grow - LidRound * (1f - Mathf.Cos(th));
                cs[c] = side * Mathf.Sin(th);
                cc[c] = Mathf.Cos(th);
            }
            float sign = outline ? -1f : 1f;
            Color wood = Wood.linear, gold = Gold.linear, dark = OutlineColor.linear;
            int last = prof.Length - 1;
            for (int i = 0; i < last; i++)
            {
                bool trim = i == 0 || i == last - 1;
                Color col = outline ? dark : trim ? gold : wood;
                float kind = outline ? KindOutline : trim ? KindGold : KindWood;
                for (int c = 0; c + 1 < cols; c++)
                {
                    int a = ShellVert(b, prof[i], cx[c], cg[c], cs[c], cc[c], bottom, bottomPull, col, kind);
                    int d = ShellVert(b, prof[i], cx[c + 1], cg[c + 1], cs[c + 1], cc[c + 1], bottom, bottomPull, col, kind);
                    int e = ShellVert(b, prof[i + 1], cx[c + 1], cg[c + 1], cs[c + 1], cc[c + 1], bottom, bottomPull, col, kind);
                    int f = ShellVert(b, prof[i + 1], cx[c], cg[c], cs[c], cc[c], bottom, bottomPull, col, kind);
                    b.Quad(a, d, e, f, sign);
                }
            }
            if (!outline) return;
            for (int side = 0; side < 2; side++)
            {
                int c = side == 0 ? 0 : cols - 1;
                var cap = new List<Vector3>(prof.Length);
                foreach (LP p in prof) cap.Add(LidPoint(p, cx[c], cg[c], bottom, bottomPull));
                b.Fan(cap, new Vector3(side == 0 ? -1f : 1f, 0f, 0f), dark, KindOutline, 0f, 1f, 0f, Vector3.zero, Vector3.zero, -1f);
            }
            for (int c = 0; c + 1 < cols; c++)
            {
                Vector3 p0 = LidPoint(prof[0], cx[c], cg[c], bottom, bottomPull), p1 = LidPoint(prof[0], cx[c + 1], cg[c + 1], bottom, bottomPull);
                Vector3 p2 = LidPoint(prof[last], cx[c + 1], cg[c + 1], bottom, bottomPull), p3 = LidPoint(prof[last], cx[c], cg[c], bottom, bottomPull);
                int a = b.Vert(p0, Vector3.down, dark, KindOutline, 0f, new Vector4(0f, 0f, 1f, 0f));
                b.Vert(p1, Vector3.down, dark, KindOutline, 0f, new Vector4(0f, 0f, 1f, 0f));
                b.Vert(p2, Vector3.down, dark, KindOutline, 0f, new Vector4(0f, 0f, 1f, 0f));
                b.Vert(p3, Vector3.down, dark, KindOutline, 0f, new Vector4(0f, 0f, 1f, 0f));
                b.Quad(a, a + 1, a + 2, a + 3, -1f);
            }
        }

        private static int ShellVert(Builder b, LP p, float x, float grow, float sinTh, float cosTh, float bottom, float bottomPull, Color col, float kind)
        {
            Vector3 pos = LidPoint(p, x, grow, bottom, bottomPull);
            var n = new Vector3(sinTh, p.NY * cosTh, p.NZ * cosTh);
            return b.Vert(pos, n.normalized, col, kind, 0f, new Vector4(x, p.V, p.Ao, 3f));
        }

        /// <summary>The flat underside at y = 0 (hinge space), its outline following the rounded ends; written last.</summary>
        private static void Underside(Builder b)
        {
            const int roundSegs = LidRoundSegments;
            int cols = 2 * (roundSegs + 1);
            float front = -LidDepth, back = 0f, mid = -LidDepth * 0.5f;
            Color c = UndersideColor.linear;
            int prev = -1;
            for (int col = 0; col < cols; col++)
            {
                int k = col <= roundSegs ? roundSegs - col : col - roundSegs - 1;
                float side = col <= roundSegs ? -1f : 1f;
                float th = 0.5f * Mathf.PI * k / roundSegs;
                float x = side * (LidHalfWidth - LidRound + LidRound * Mathf.Sin(th));
                float inset = LidRound * (1f - Mathf.Cos(th));
                float edgeAo = 0.6f - 0.15f * Mathf.Sin(th);
                int first = b.Count;
                b.Vert(new Vector3(x, 0f, front + inset), Vector3.down, c, KindWood, 0.85f, new Vector4(x, 0f, edgeAo, 9f));
                b.Vert(new Vector3(x, 0f, mid), Vector3.down, c, KindWood, 0.85f, new Vector4(x, 2f, 1f - 0.3f * Mathf.Sin(th), 9f));
                b.Vert(new Vector3(x, 0f, back - inset), Vector3.down, c, KindWood, 0.85f, new Vector4(x, 4f, edgeAo, 9f));
                if (prev >= 0)
                {
                    b.Quad(prev, first, first + 1, prev + 1, 1f);
                    b.Quad(prev + 1, first + 1, first + 2, prev + 2, 1f);
                }
                prev = first;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sweeps along a rounded rectangle.

        /// <summary>A rounded rectangle: per point the centre of its corner (a, c), its outward direction, its perimeter u.</summary>
        private sealed class Ring
        {
            public readonly Vector2[] Centre, Dir;
            public readonly float[] U;
            public readonly float Radius;

            public int Count => Centre.Length;

            public Ring(float halfA, float halfC, float radius, int segments)
            {
                Radius = radius;
                int n = 4 * (segments + 1);
                Centre = new Vector2[n];
                Dir = new Vector2[n];
                U = new float[n + 1];
                int i = 0;
                for (int corner = 0; corner < 4; corner++)
                {
                    float sa = corner == 0 || corner == 1 ? 1f : -1f, sc = corner == 1 || corner == 2 ? 1f : -1f;
                    var centre = new Vector2(sa * (halfA - radius), sc * (halfC - radius));
                    for (int k = 0; k <= segments; k++, i++)
                    {
                        float a = (corner * 90f - 90f + 90f * k / segments) * Mathf.Deg2Rad;
                        Centre[i] = centre;
                        Dir[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    }
                }
                for (int k = 0; k < n; k++)
                {
                    int m = (k + 1) % n;
                    U[k + 1] = U[k] + Vector2.Distance(Centre[k] + Dir[k] * radius, Centre[m] + Dir[m] * radius);
                }
            }
        }

        /// <summary>Where a ring lies: its two axes (a, c), the profile's height axis and origin.</summary>
        private readonly struct Frame
        {
            public readonly Vector3 Origin, A, C, Up;

            public Frame(Vector3 origin, Vector3 a, Vector3 c, Vector3 up)
            {
                Origin = origin;
                A = a;
                C = c;
                Up = up;
            }

            public Vector3 Point(Ring r, int i, float offset, float height)
            {
                Vector2 p = r.Centre[i] + r.Dir[i] * (r.Radius + offset);
                return Origin + A * p.x + C * p.y + Up * height;
            }

            public Vector3 Normal(Ring r, int i, float nd, float nh)
            {
                return ((A * r.Dir[i].x + C * r.Dir[i].y) * nd + Up * nh).normalized;
            }
        }

        /// <summary>A profile point of a sweep: offset out of the ring, height, normal (out, up), plank v, ao, light from inside.</summary>
        private readonly struct PP
        {
            public readonly float D, Y, ND, NY, V, Ao, Glow;

            public PP(float d, float y, float nd, float ny, float v, float ao, float glow)
            {
                D = d;
                Y = y;
                ND = nd;
                NY = ny;
                V = v;
                Ao = ao;
                Glow = glow;
            }
        }

        /// <summary>
        /// The profile swept around the ring (smooth normals). A ring segment is kept only when one of its ends faces 'keep'
        /// (the in-plane direction toward the camera) by at least keepMin (-2 keeps them all). sign -1 reverses (outline).
        /// </summary>
        private static void Sweep(Builder b, Ring ring, Frame f, PP[] prof, Color srgb, float kind, float seed, float sign, Vector2 keep, float keepMin)
        {
            Color col = srgb.linear;
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                if (Mathf.Max(Vector2.Dot(ring.Dir[i], keep), Vector2.Dot(ring.Dir[j], keep)) < keepMin) continue;
                for (int k = 0; k + 1 < prof.Length; k++)
                {
                    int a = SweepVert(b, ring, f, i, ring.U[i], prof[k], col, kind, seed);
                    int d = SweepVert(b, ring, f, j, ring.U[i + 1], prof[k], col, kind, seed);
                    int e = SweepVert(b, ring, f, j, ring.U[i + 1], prof[k + 1], col, kind, seed);
                    int g = SweepVert(b, ring, f, i, ring.U[i], prof[k + 1], col, kind, seed);
                    b.Quad(a, d, e, g, sign);
                }
            }
        }

        private static int SweepVert(Builder b, Ring ring, Frame f, int i, float u, PP p, Color col, float kind, float seed)
        {
            return b.Vert(f.Point(ring, i, p.D, p.Y), f.Normal(ring, i, p.ND, p.NY), col, kind, p.Glow, new Vector4(u, p.V, p.Ao, seed));
        }

        /// <summary>The flat face of a ring (offset, at a height) as a fan.</summary>
        private static void RingFan(Builder b, Ring ring, Frame f, float offset, float height, Vector3 normal, Color srgb, float kind, float glow, float sign)
        {
            var pts = new List<Vector3>(ring.Count);
            for (int i = 0; i < ring.Count; i++) pts.Add(f.Point(ring, i, offset, height));
            b.Fan(pts, normal, srgb.linear, kind, glow, 1f, 0f, Vector3.zero, Vector3.zero, sign);
        }

        // ------------------------------------------------------------------------------------------------------------

        private static Color Hex(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);

        private static float Hash(float v)
        {
            float h = Mathf.Sin(v * 12.9898f) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        private static void Basis(Vector3 n, out Vector3 t1, out Vector3 t2)
        {
            t1 = Vector3.Cross(n, Mathf.Abs(n.z) < 0.9f ? Vector3.forward : Vector3.right).normalized;
            t2 = Vector3.Cross(n, t1);
        }

        /// <summary>Mesh lists; every triangle is wound to face the sum of its vertex normals (times the sign).</summary>
        private sealed class Builder
        {
            private readonly List<Vector3> v = new List<Vector3>(8192);
            private readonly List<Vector3> n = new List<Vector3>(8192);
            private readonly List<Color> c = new List<Color>(8192);
            private readonly List<Vector2> u = new List<Vector2>(8192);
            private readonly List<Vector4> s = new List<Vector4>(8192);
            private readonly List<int> t = new List<int>(9600);

            public int Count => v.Count;

            /// <summary>A vertex whose colour is already linear; surf = (plank u, plank v, ao, seed).</summary>
            public int Vert(Vector3 p, Vector3 normal, Color linear, float kind, float glow, Vector4 surf)
            {
                v.Add(p);
                n.Add(normal);
                c.Add(linear);
                u.Add(new Vector2(kind, glow));
                s.Add(surf);
                return v.Count - 1;
            }

            public void Tri(int a, int b, int d, float sign)
            {
                Vector3 facing = (n[a] + n[b] + n[d]) * sign;
                Vector3 cross = Vector3.Cross(v[b] - v[a], v[d] - v[a]);
                t.Add(a);
                if (Vector3.Dot(cross, facing) >= 0f)
                {
                    t.Add(b);
                    t.Add(d);
                }
                else
                {
                    t.Add(d);
                    t.Add(b);
                }
            }

            /// <summary>A quad of four existing vertices in loop order (either way round).</summary>
            public void Quad(int a, int b, int d, int e, float sign)
            {
                Tri(a, b, d, sign);
                Tri(a, d, e, sign);
            }

            public void QuadFlat(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector3 normal, Color linear, float kind, float glow)
            {
                var surf = new Vector4(0f, 0f, 1f, 0f);
                int i = Vert(a, normal, linear, kind, glow, surf);
                Vert(b, normal, linear, kind, glow, surf);
                Vert(d, normal, linear, kind, glow, surf);
                Vert(e, normal, linear, kind, glow, surf);
                Quad(i, i + 1, i + 2, i + 3, 1f);
            }

            /// <summary>A flat facet of a convex solid around 'inside', its normal pointing away from it.</summary>
            public void Facet(Vector3 a, Vector3 b, Vector3 d, Vector3 inside, Color linear, float kind)
            {
                Vector3 normal = Vector3.Cross(b - a, d - a).normalized;
                if (Vector3.Dot(normal, (a + b + d) / 3f - inside) < 0f) normal = -normal;
                var surf = new Vector4(0f, 0f, 1f, 0f);
                int i = Vert(a, normal, linear, kind, 1f, surf);
                Vert(b, normal, linear, kind, 1f, surf);
                Vert(d, normal, linear, kind, 1f, surf);
                Tri(i, i + 1, i + 2, 1f);
            }

            /// <summary>A convex polygon as a fan around its centroid; plank (u, v) = (p.uAxis, p.vAxis).</summary>
            public void Fan(List<Vector3> ring, Vector3 normal, Color linear, float kind, float glow, float ao, float seed, Vector3 uAxis, Vector3 vAxis, float sign)
            {
                Vector3 centre = Vector3.zero;
                foreach (Vector3 p in ring) centre += p;
                centre /= ring.Count;
                int first = Vert(centre, normal, linear, kind, glow, new Vector4(Vector3.Dot(centre, uAxis), Vector3.Dot(centre, vAxis), ao, seed));
                foreach (Vector3 p in ring) Vert(p, normal, linear, kind, glow, new Vector4(Vector3.Dot(p, uAxis), Vector3.Dot(p, vAxis), ao, seed));
                for (int k = 0; k < ring.Count; k++) Tri(first, first + 1 + k, first + 1 + (k + 1) % ring.Count, sign);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetColors(c);
                m.SetUVs(0, u);
                m.SetUVs(1, s);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
