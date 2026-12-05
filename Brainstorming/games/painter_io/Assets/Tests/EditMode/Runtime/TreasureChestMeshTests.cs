// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 5.2): the 3D treasure chest of the maze. The two meshes built in code
// (TreasureChestMesh: size, valid and non-degenerate triangles wound to face their normals, the painter's order the
// depth-less actor draws rely on: the inside of the box under the rim and before the outer walls, the lid's underside last),
// the opening curves (LidAngleAt: closed, overshoot, settled at LidOpenDegrees; SquashAt back to rest) and the view built
// and driven without the game (ChestLit found, sorting orders, the lid closed then open, nothing left behind).
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public sealed class TreasureChestMeshTests
    {
        [Test]
        public void ChestMeshes_AreSmallValidAndFaceTheirNormals()
        {
            int total = 0;
            foreach (Mesh m in new[] { TreasureChestMesh.BuildBody(), TreasureChestMesh.BuildLid() })
            {
                try
                {
                    Vector3[] v = m.vertices;
                    Vector3[] n = m.normals;
                    var uv = new System.Collections.Generic.List<Vector2>();
                    m.GetUVs(0, uv);
                    var surf = new System.Collections.Generic.List<Vector4>();
                    m.GetUVs(1, surf);
                    int[] t = m.triangles;
                    Assert.AreEqual(v.Length, n.Length, m.name);
                    Assert.AreEqual(v.Length, uv.Count, m.name);
                    Assert.AreEqual(v.Length, surf.Count, m.name + ": plank coordinates and ambient occlusion on every vertex");
                    foreach (Vector4 s in surf) Assert.That(s.z, Is.InRange(0f, 1f), m.name + ": ambient occlusion");
                    Assert.AreEqual(v.Length, m.colors.Length, m.name);
                    Assert.AreEqual(0, t.Length % 3);
                    total += t.Length / 3;
                    for (int k = 0; k < t.Length; k += 3)
                    {
                        int a = t[k], b = t[k + 1], c = t[k + 2];
                        Assert.That(a, Is.InRange(0, v.Length - 1));
                        Assert.That(b, Is.InRange(0, v.Length - 1));
                        Assert.That(c, Is.InRange(0, v.Length - 1));
                        Vector3 cross = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                        Assert.That(cross.magnitude, Is.GreaterThan(1e-9f), m.name + " triangle " + k / 3 + " is degenerate");
                        if (Mathf.Approximately(uv[a].x, TreasureChestMesh.KindOutline)) continue;   // reversed on purpose
                        Vector3 normal = n[a] + n[b] + n[c];
                        Assert.That(Vector3.Dot(cross, normal), Is.GreaterThan(0f), m.name + " triangle " + k / 3 + " is wound against its normal");
                    }
                    Bounds bounds = m.bounds;
                    Assert.That(bounds.size.x, Is.LessThan(1.2f), m.name);
                    Assert.That(bounds.size.y, Is.LessThan(0.8f), m.name);
                    Assert.That(bounds.size.z, Is.LessThan(0.9f), m.name);
                }
                finally
                {
                    Object.DestroyImmediate(m);
                }
            }
            Assert.That(total, Is.InRange(2000, 3200), "about 2700 triangles (rounded edges, dome, bands, rivets)");
        }

        [Test]
        public void ChestMeshes_KeepThePaintersOrderOfTheDepthlessDraws()
        {
            Mesh body = TreasureChestMesh.BuildBody(), lid = TreasureChestMesh.BuildLid();
            try
            {
                // Body: every triangle lit from inside (inner walls, heap, coins, gems) lies under the rim and comes before the
                // first outer wall (wood, not lit from inside, after the outline).
                Vector3[] v = body.vertices;
                var uv = new System.Collections.Generic.List<Vector2>();
                body.GetUVs(0, uv);
                int[] t = body.triangles;
                int firstWall = -1, lastInside = -1;
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector2 info = uv[t[k]];
                    // The inner walls (wood lit from inside), the heap, the coins on it (gold fully lit from inside), the gems.
                    bool inside = info.x == TreasureChestMesh.KindHeap || info.x == TreasureChestMesh.KindGem
                                  || (info.x == TreasureChestMesh.KindGold && info.y > 0.99f)
                                  || (info.x == TreasureChestMesh.KindWood && info.y > 0.4f);
                    if (inside)
                    {
                        lastInside = k;
                        for (int j = 0; j < 3; j++)
                            Assert.That(v[t[k + j]].y, Is.LessThanOrEqualTo(TreasureChestMesh.BodyHeight + 1e-5f), "the inside stays under the rim");
                    }
                    if (firstWall < 0 && info.x == TreasureChestMesh.KindWood && info.y == 0f) firstWall = k;
                }
                Assert.That(lastInside, Is.GreaterThan(0));
                Assert.That(firstWall, Is.GreaterThan(lastInside), "the outer walls are drawn after the inside");
                Assert.AreEqual(TreasureChestMesh.KindOutline, uv[t[0]].x, "the outline comes first");

                // Lid: the outline first, the flat underside (y = 0, facing down) last.
                Vector3[] lv = lid.vertices;
                Vector3[] ln = lid.normals;
                var luv = new System.Collections.Generic.List<Vector2>();
                lid.GetUVs(0, luv);
                int[] lt = lid.triangles;
                Assert.AreEqual(TreasureChestMesh.KindOutline, luv[lt[0]].x, "the lid's outline comes first");
                int last = lt.Length - 3;
                for (int j = 0; j < 3; j++)
                {
                    Assert.That(lv[lt[last + j]].y, Is.EqualTo(0f).Within(1e-5f), "the underside is the last face");
                    Assert.That(ln[lt[last + j]].y, Is.LessThan(-0.99f));
                }
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(lid);
            }
        }

        [Test]
        public void LidCurve_ClosedThenOvershootsAndSettlesOpen()
        {
            float freeze = (float)TreasureChestPayout.FreezeSeconds, lidEnd = freeze + (float)TreasureChestPayout.LidSeconds;
            Assert.AreEqual(0f, TreasureChestView.LidAngleAt(-1f));
            Assert.AreEqual(0f, TreasureChestView.LidAngleAt(0f));
            Assert.That(TreasureChestView.LidAngleAt(freeze * 0.5f), Is.LessThanOrEqualTo(TreasureChestView.RattleDegrees), "only a rattle during the freeze");
            Assert.That(TreasureChestView.LidAngleAt(freeze + 1e-4f), Is.LessThan(2f), "the swing starts from closed");
            float peak = 0f, previous = 0f;
            bool rising = true;
            for (int k = 1; k <= 200; k++)
            {
                float t = freeze + (lidEnd - freeze) * k / 200f;
                float a = TreasureChestView.LidAngleAt(t);
                if (k <= 60 && a < previous) rising = false;
                previous = a;
                peak = Mathf.Max(peak, a);
            }
            Assert.IsTrue(rising, "an ease-out: it rises fast at first");
            Assert.That(peak, Is.GreaterThan(TreasureChestView.LidOpenDegrees + 3f), "it overshoots");
            Assert.That(peak, Is.LessThan(TreasureChestView.LidOpenDegrees * 1.12f), "a little");
            Assert.That(TreasureChestView.LidAngleAt(lidEnd), Is.EqualTo(TreasureChestView.LidOpenDegrees).Within(1e-3f));
            Assert.That(TreasureChestView.LidAngleAt(3f), Is.EqualTo(TreasureChestView.LidOpenDegrees).Within(1e-3f));

            Assert.AreEqual(Vector2.one, TreasureChestView.SquashAt(-0.5f));
            Vector2 squashed = TreasureChestView.SquashAt(freeze * 0.9f);
            Assert.That(squashed.y, Is.LessThan(0.95f), "squashed before the lid moves");
            Assert.That(squashed.x, Is.GreaterThan(1.02f));
            Assert.AreEqual(Vector2.one, TreasureChestView.SquashAt(lidEnd + 0.1f), "back to rest");
        }

        [Test]
        public void ChestView_BuildsTheModelAndOpensItsLid()
        {
            var host = new GameObject("Chest view test");
            TreasureChestView view = null;
            try
            {
                view = new TreasureChestView(host.transform, new Vector2(3f, -2f));
                Assert.IsTrue(view.UsesShader, "Shaders/ChestLit is found and supported");
                Assert.IsTrue(view.ClosedReady);
                Assert.AreEqual(TreasureChestView.BodySorting, view.BodyRenderer.sortingOrder);
                Assert.That(view.LidRenderer.sortingOrder, Is.GreaterThan(view.BodyRenderer.sortingOrder), "the lid draws after the body");
                Assert.That(TreasureChestView.TriangleCount, Is.InRange(2000, 3200));
                view.Tick(0.02f, -1f);
                Assert.AreEqual(0f, view.LidAngle, "closed");
                Bounds b = view.BodyRenderer.bounds;
                Assert.That(b.center.x, Is.EqualTo(3f).Within(1f), "around its centre");
                // The box is about 3.6 u across on screen; the renderer's box also holds the outline and the turned depth.
                Assert.That(b.size.x, Is.InRange(3f, 4.8f), "about 3.6 u across (70 % of the first model)");
                Assert.That(TreasureChestView.ChestScale * (2f * TreasureChestMesh.HalfWidth), Is.LessThan((float)TreasureChestPayout.Reach * 2f),
                            "the box fits inside the touch reach, which does not change");
                Assert.AreEqual(2.6, TreasureChestPayout.Reach, 1e-9, "the logic distance is unchanged");
                view.Tick(0.02f, 1.2f);
                Assert.That(view.LidAngle, Is.EqualTo(TreasureChestView.LidOpenDegrees).Within(0.01f), "open");
                view.CompleteFrames();
                Assert.IsTrue(view.FramesReady, "the rays are uploaded");
            }
            finally
            {
                if (view != null) view.Destroy();
                Object.DestroyImmediate(host);
            }
        }
    }
}
