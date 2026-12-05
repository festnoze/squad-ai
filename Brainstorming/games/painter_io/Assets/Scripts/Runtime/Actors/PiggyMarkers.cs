// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6): what the piggy banks of the bonus level CASSE-TIRELIRES look like, all
// drawn in code (Resources/Shaders/PiggyFx.shader over an atlas painted once in a Texture2D, no image file):
// - their trails: a gold ribbon along the simulation trail (points closer than MinPointGap merged), a darker rim, a light
//   core and a glint running along it; the actor field of the composite only has four channels, so the threads of a round
//   of nine players are drawn here (PiggyPaint draws the human's);
// - their bodies: a fat gold piggy bank seen from the side (ears, snout, eye, coin slot, legs, curly tail) over the pawn's
//   bead, facing the way it runs, waddling a little;
// - a burst: the body pops (grows and fades in BodyPopSeconds) and gold dust and coins fly from the body, the nest and all
//   along the trail (sparkles, glows, little coins, MaxParticles at most).
// Two dynamic meshes: the trails at sorting order TrailSortingOrder (under the pawns' beads, 30), the bodies and the dust at
// FxSortingOrder (over the beads, under the cut flash overlays, 40). Created by PiggyLevelDriver on the level's host
// object, destroyed with it.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(175)]
    public sealed class PiggyMarkers : MonoBehaviour
    {
        public const string ShaderPath = "Shaders/PiggyFx";
        public const int TrailSortingOrder = 20, FxSortingOrder = 36;

        /// <summary>Half width (u) of a drawn trail, and the least spacing of the points it follows.</summary>
        public const float TrailHalfWidth = 0.22f, MinPointGap = 0.12f;

        /// <summary>Width (u) of a piggy bank's body sprite (its body fills about 0.75 of it).</summary>
        public const float BodyWidth = 2.1f;

        /// <summary>Seconds the body of a burst piggy bank pops before it is gone.</summary>
        public const float BodyPopSeconds = 0.22f;

        public const int MaxParticles = 700;

        // Atlas: 256 x 128, the body in the left 128 x 128 cell, then four 64 x 64 cells.
        private const int AtlasW = 256, AtlasH = 128;
        private static readonly Rect BodyUv = new Rect(0f, 0f, 0.5f, 1f);
        private static readonly Rect SparkleUv = new Rect(0.5f, 0f, 0.25f, 0.5f);
        private static readonly Rect CoinUv = new Rect(0.75f, 0f, 0.25f, 0.5f);
        private static readonly Rect GlowUv = new Rect(0.5f, 0.5f, 0.25f, 0.5f);
        private static readonly Rect RibbonUv = new Rect(0.75f, 0.5f, 0.25f, 0.5f);

        private enum Kind { Sparkle, Glow, Coin }

        private struct Particle
        {
            public Vector2 Pos, Vel;
            public float Born, Life, Size, Spin, Angle;
            public Kind Kind;
            public Color Color;
        }

        private GameSession session;
        private Material material;
        private Texture2D atlas;
        private Mesh trailMesh, fxMesh;
        private MeshRenderer trailRenderer, fxRenderer;
        private readonly List<Vector3> verts = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> tris = new List<int>();
        private readonly List<Vector2> path = new List<Vector2>();
        private readonly List<Particle> particles = new List<Particle>();
        private float[] popStart = new float[0];
        private Vector2[] lastPos = new Vector2[0];
        private float[] lastFacing = new float[0];
        private List<Vector2>[] lastPaths = new List<Vector2>[0];
        private bool[] hasPos = new bool[0];
        private float now;
        private uint noise = 0x9E3779B9u;

        /// <summary>Live particles (tests).</summary>
        public int ParticleCount => particles.Count;

        /// <summary>Bodies drawn in the last frame (tests).</summary>
        public int BodiesDrawn { get; private set; }

        /// <summary>The markers of that session on host (null when the shader is missing).</summary>
        public static PiggyMarkers Create(GameObject host, GameSession s)
        {
            if (host == null || s == null || s.Sim == null) return null;
            Shader shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError("[PainterIO] PiggyMarkers: Resources/" + ShaderPath + " is missing");
                return null;
            }
            var go = new GameObject("Piggy markers") { layer = 0 };
            go.transform.SetParent(host.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var m = go.AddComponent<PiggyMarkers>();
            m.session = s;
            m.atlas = BuildAtlas();
            m.material = new Material(shader) { name = "PIO PiggyFx", hideFlags = HideFlags.HideAndDontSave };
            m.material.SetTexture("_MainTex", m.atlas);
            m.trailMesh = NewMesh("PIO Piggy trails");
            m.fxMesh = NewMesh("PIO Piggy fx");
            m.trailRenderer = NewRenderer(go.transform, "Trails", m.trailMesh, m.material, TrailSortingOrder);
            m.fxRenderer = NewRenderer(go.transform, "Bodies and dust", m.fxMesh, m.material, FxSortingOrder);
            int n = s.Sim.Players.Count;
            m.popStart = new float[n];
            m.lastPos = new Vector2[n];
            m.lastFacing = new float[n];
            m.lastPaths = new List<Vector2>[n];
            m.hasPos = new bool[n];
            for (int i = 0; i < n; i++)
            {
                m.popStart[i] = -100f;
                m.lastFacing[i] = 1f;
                m.lastPaths[i] = new List<Vector2>();
            }
            return m;
        }

        /// <summary>Where that piggy bank was drawn last (false before its first frame).</summary>
        public bool LastHead(int piggy, out Vector2 head)
        {
            bool ok = piggy >= 0 && piggy < hasPos.Length && hasPos[piggy];
            head = ok ? lastPos[piggy] : Vector2.zero;
            return ok;
        }

        /// <summary>The trail that piggy bank had in the last frame drawn (empty when it was home).</summary>
        public IReadOnlyList<Vector2> LastPath(int piggy)
        {
            return piggy >= 0 && piggy < lastPaths.Length ? lastPaths[piggy] : null;
        }

        private static Mesh NewMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            return mesh;
        }

        private static MeshRenderer NewRenderer(Transform parent, string name, Mesh mesh, Material material, int order)
        {
            var go = new GameObject(name) { layer = 0 };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            return r;
        }

        private void OnDestroy()
        {
            LiquidRenderer.SafeDestroy(trailMesh);
            LiquidRenderer.SafeDestroy(fxMesh);
            LiquidRenderer.SafeDestroy(material);
            LiquidRenderer.SafeDestroy(atlas);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Bursts.

        /// <summary>
        /// The burst of a piggy bank (its Eliminated event): its body pops and gold dust flies from the body (at), the nest
        /// and the trail it had (trailPoints, may be null).
        /// </summary>
        public void Burst(int piggy, Vector2 at, Vector2 nest, IReadOnlyList<Vector2> trailPoints)
        {
            if (piggy >= 0 && piggy < popStart.Length) popStart[piggy] = now;
            Color gold = PiggyLevel.PiggyColor().linear;
            Color pale = Color.Lerp(PiggyLevel.PiggyColor(), Color.white, 0.55f).linear;
            // The body: a ring of coins, glows and sparkles.
            for (int k = 0; k < 14; k++) Emit(at, 3.5f, 9.5f, Kind.Coin, Color.white, 0.55f, 0.75f, 0.9f);
            for (int k = 0; k < 18; k++) Emit(at, 2.0f, 8.0f, Kind.Sparkle, pale, 0.35f, 0.7f, 0.6f);
            for (int k = 0; k < 8; k++) Emit(at, 0.5f, 3.0f, Kind.Glow, gold, 1.2f, 2.2f, 0.45f);
            // The nest turns to gold dust.
            for (int k = 0; k < 16; k++)
            {
                Vector2 p = nest + RandomInDisc() * (float)BonusPiggyField.NestRadius;
                Emit(p, 0.3f, 2.2f, k % 3 == 0 ? Kind.Coin : Kind.Sparkle, k % 3 == 0 ? Color.white : pale, 0.3f, 0.55f, 0.9f);
            }
            // The trail sparkles away.
            if (trailPoints != null && trailPoints.Count > 1)
            {
                float walked = 0f, next = 0f;
                for (int k = 1; k < trailPoints.Count && particles.Count < MaxParticles; k++)
                {
                    Vector2 a = trailPoints[k - 1], b = trailPoints[k];
                    float len = Vector2.Distance(a, b);
                    while (next <= walked + len)
                    {
                        float t = len > 1e-5f ? (next - walked) / len : 0f;
                        Emit(Vector2.Lerp(a, b, t), 0.2f, 1.6f, Kind.Sparkle, pale, 0.28f, 0.5f, 0.7f);
                        next += 0.32f;
                    }
                    walked += len;
                }
            }
        }

        /// <summary>The jackpot: a fountain of coins and sparkles around a point (the human's pawn).</summary>
        public void Jackpot(Vector2 at)
        {
            Color pale = Color.Lerp(PiggyLevel.PiggyColor(), Color.white, 0.6f).linear;
            for (int k = 0; k < 40; k++) Emit(at, 4f, 13f, Kind.Coin, Color.white, 0.6f, 0.9f, 1.4f);
            for (int k = 0; k < 40; k++) Emit(at, 3f, 12f, Kind.Sparkle, pale, 0.4f, 0.8f, 1.1f);
        }

        private void Emit(Vector2 at, float minSpeed, float maxSpeed, Kind kind, Color color, float minSize, float maxSize, float life)
        {
            if (particles.Count >= MaxParticles) particles.RemoveAt(0);
            float angle = Random01() * Mathf.PI * 2f;
            float speed = Mathf.Lerp(minSpeed, maxSpeed, Random01());
            particles.Add(new Particle
            {
                Pos = at,
                Vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed,
                Born = now,
                Life = life * Mathf.Lerp(0.7f, 1.3f, Random01()),
                Size = Mathf.Lerp(minSize, maxSize, Random01()),
                Spin = Mathf.Lerp(-8f, 8f, Random01()),
                Angle = Random01() * 6.28f,
                Kind = kind,
                Color = color,
            });
        }

        private float Random01()
        {
            // xorshift32: the effects only, never the simulation.
            noise ^= noise << 13;
            noise ^= noise >> 17;
            noise ^= noise << 5;
            return (noise & 0xFFFFFF) / 16777216f;
        }

        private Vector2 RandomInDisc()
        {
            float a = Random01() * Mathf.PI * 2f, r = Mathf.Sqrt(Random01());
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Frame.

        private void LateUpdate()
        {
            try
            {
                GameSession s = session;
                GameDirector d = GameDirector.Instance;
                bool live = s != null && !s.IsClosed && s.Sim != null && (d == null || d.Session == s);
                if (trailRenderer.enabled != live) trailRenderer.enabled = live;
                if (fxRenderer.enabled != live) fxRenderer.enabled = live;
                if (!live) return;
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                now += dt;
                BuildTrails(s);
                BuildFx(s, dt);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] PiggyMarkers failed: " + e);
                enabled = false;
            }
        }

        private void BuildTrails(GameSession s)
        {
            Begin();
            Simulation sim = s.Sim;
            Color gold = PiggyLevel.PiggyColor().linear;
            for (int i = 0; i < sim.Players.Count; i++)
            {
                if (!BonusPiggyField.IsPiggy(i)) continue;
                PlayerState p = sim.Players[i];
                if (!p.Alive) continue;   // its last path stays for the burst's dust
                lastPaths[i].Clear();
                if (p.Home || p.Trail.Count < 1) continue;
                path.Clear();
                IReadOnlyList<Vec2d> points = p.Trail.Points;
                for (int k = 0; k < points.Count; k++)
                {
                    Vector2 v = ToVector(points[k]);
                    if (path.Count == 0 || (v - path[path.Count - 1]).sqrMagnitude >= MinPointGap * MinPointGap) path.Add(v);
                }
                Vector2 head = s.RenderPos(i);
                if (path.Count == 0 || (head - path[path.Count - 1]).sqrMagnitude > 1e-6f) path.Add(head);
                if (path.Count < 2) continue;
                lastPaths[i].AddRange(path);
                AddRibbon(path, TrailHalfWidth, gold, i);
            }
            Flush(trailMesh);
        }

        private void AddRibbon(List<Vector2> line, float half, Color color, int seed)
        {
            int start = verts.Count;
            float along = 0f;
            float u0 = RibbonUv.xMin + 0.02f, u1 = RibbonUv.xMax - 0.02f, v = RibbonUv.center.y;
            for (int k = 0; k < line.Count; k++)
            {
                Vector2 dir;
                if (k == 0) dir = line[1] - line[0];
                else if (k == line.Count - 1) dir = line[k] - line[k - 1];
                else dir = (line[k + 1] - line[k]).normalized + (line[k] - line[k - 1]).normalized;
                if (dir.sqrMagnitude < 1e-10f) dir = Vector2.right;
                dir.Normalize();
                var n = new Vector2(-dir.y, dir.x);
                if (k > 0) along += Vector2.Distance(line[k], line[k - 1]);
                // A glint running along the trail toward the piggy bank, and a soft taper at the start.
                float glint = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(along * 1.6f - now * 9f + seed), 6f);
                float taper = Mathf.Clamp01(along / 0.4f);
                // The atlas profile darkens the rim and the body (0.42, 0.8, the core 1): the colour is a lighter gold.
                Color c = Color.Lerp(color, Color.white, 0.18f + 0.5f * glint);
                c.a = 1f;
                float w = half * (0.55f + 0.45f * taper);
                verts.Add(new Vector3(line[k].x + n.x * w, line[k].y + n.y * w, 0f));
                verts.Add(new Vector3(line[k].x - n.x * w, line[k].y - n.y * w, 0f));
                colors.Add(c);
                colors.Add(c);
                uvs.Add(new Vector2(u0, v));
                uvs.Add(new Vector2(u1, v));
                if (k > 0)
                {
                    int a = start + 2 * (k - 1);
                    tris.Add(a);
                    tris.Add(a + 2);
                    tris.Add(a + 1);
                    tris.Add(a + 1);
                    tris.Add(a + 2);
                    tris.Add(a + 3);
                }
            }
        }

        private void BuildFx(GameSession s, float dt)
        {
            Begin();
            Simulation sim = s.Sim;
            int bodies = 0;
            float simDt = s.Runner != null && s.Runner.Paused ? 0f : dt;
            for (int i = 0; i < sim.Players.Count; i++)
            {
                if (!BonusPiggyField.IsPiggy(i)) continue;
                PlayerState p = sim.Players[i];
                float pop = now - popStart[i];
                bool popping = pop >= 0f && pop < BodyPopSeconds;
                if (!p.Alive && !popping) continue;
                Vector2 pos = p.Alive ? s.RenderPos(i) : lastPos[i];
                if (p.Alive)
                {
                    float cos = Mathf.Cos((float)p.Heading);
                    if (Mathf.Abs(cos) > 0.2f) lastFacing[i] = cos >= 0f ? 1f : -1f;
                    lastPos[i] = pos;
                    hasPos[i] = true;
                }
                float waddle = p.Alive && simDt > 0f ? 0.11f * Mathf.Sin(now * 11f + i * 1.7f) : 0f;
                float scale = 1f + 0.035f * Mathf.Sin(now * 5.5f + i);
                float alpha = 1f;
                if (popping)
                {
                    float t = pop / BodyPopSeconds;
                    scale = 1f + 0.6f * t;
                    alpha = 1f - t * t;
                }
                float w = BodyWidth * scale;
                // The body's centre sits 4 px under the cell centre (of 128): lifted so the body is centred on the head.
                AddQuad(pos + new Vector2(0f, 0.035f * w), new Vector2(w * lastFacing[i], w), waddle, BodyUv, new Color(1f, 1f, 1f, alpha));
                bodies++;
            }
            BodiesDrawn = bodies;

            // Particles: drag, a little gravity toward the bottom of the screen for the coins, shrink and fade.
            for (int k = particles.Count - 1; k >= 0; k--)
            {
                Particle q = particles[k];
                float age = now - q.Born;
                if (age >= q.Life)
                {
                    particles.RemoveAt(k);
                    continue;
                }
                float drag = Mathf.Exp(-3.2f * dt);
                q.Vel *= drag;
                if (q.Kind == Kind.Coin) q.Vel += new Vector2(0f, -4f) * dt;
                q.Pos += q.Vel * dt;
                q.Angle += q.Spin * dt;
                particles[k] = q;
                float t = age / q.Life;
                float size = q.Size * (q.Kind == Kind.Glow ? 1f + t : 1f - 0.6f * t);
                Color c = q.Color;
                c.a *= q.Kind == Kind.Glow ? 0.55f * (1f - t) : 1f - t * t;
                Rect uv = q.Kind == Kind.Coin ? CoinUv : q.Kind == Kind.Glow ? GlowUv : SparkleUv;
                float squash = q.Kind == Kind.Coin ? Mathf.Abs(Mathf.Cos(q.Angle)) * 0.85f + 0.15f : 1f;
                AddQuad(q.Pos, new Vector2(size * squash, size), q.Kind == Kind.Coin ? 0f : q.Angle, uv, c);
            }
            Flush(fxMesh);
        }

        private void AddQuad(Vector2 centre, Vector2 size, float angle, Rect uv, Color color)
        {
            float hx = 0.5f * size.x, hy = 0.5f * size.y;
            float cs = Mathf.Cos(angle), sn = Mathf.Sin(angle);
            var ax = new Vector2(cs, sn);
            var ay = new Vector2(-sn, cs);
            int b = verts.Count;
            Vector2 p0 = centre - ax * hx - ay * hy, p1 = centre + ax * hx - ay * hy;
            Vector2 p2 = centre - ax * hx + ay * hy, p3 = centre + ax * hx + ay * hy;
            verts.Add(p0);
            verts.Add(p1);
            verts.Add(p2);
            verts.Add(p3);
            for (int k = 0; k < 4; k++) colors.Add(color);
            uvs.Add(new Vector2(uv.xMin, uv.yMin));
            uvs.Add(new Vector2(uv.xMax, uv.yMin));
            uvs.Add(new Vector2(uv.xMin, uv.yMax));
            uvs.Add(new Vector2(uv.xMax, uv.yMax));
            tris.Add(b);
            tris.Add(b + 2);
            tris.Add(b + 1);
            tris.Add(b + 2);
            tris.Add(b + 3);
            tris.Add(b + 1);
        }

        private void Begin()
        {
            verts.Clear();
            colors.Clear();
            uvs.Clear();
            tris.Clear();
        }

        private void Flush(Mesh mesh)
        {
            mesh.Clear();
            if (verts.Count == 0) return;
            mesh.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(200f, 200f, 10f));
        }

        private static Vector2 ToVector(Vec2d v) => new Vector2((float)v.X, (float)v.Y);

        // ------------------------------------------------------------------------------------------------------------
        // The atlas, painted once (sRGB).

        /// <summary>The atlas of the effects: the piggy bank, a sparkle, a coin, a glow and the trail ribbon profile.</summary>
        public static Texture2D BuildAtlas()
        {
            var pixels = new Color32[AtlasW * AtlasH];
            for (int y = 0; y < AtlasH; y++)
            {
                for (int x = 0; x < AtlasW; x++)
                {
                    Color c;
                    if (x < 128) c = PiggyPixel(x + 0.5f, y + 0.5f);
                    else if (y < 64) c = x < 192 ? SparklePixel(x - 128 + 0.5f, y + 0.5f) : CoinPixel(x - 192 + 0.5f, y + 0.5f);
                    else c = x < 192 ? GlowPixel(x - 128 + 0.5f, y - 64 + 0.5f) : RibbonPixel(x - 192 + 0.5f);
                    pixels[y * AtlasW + x] = c;
                }
            }
            var tex = new Texture2D(AtlasW, AtlasH, TextureFormat.RGBA32, false, false)
            {
                name = "PIO PiggyFx atlas", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static readonly Color GoldLight = new Color(1.00f, 0.90f, 0.42f);
        private static readonly Color GoldMid = new Color(0.98f, 0.74f, 0.16f);
        private static readonly Color GoldDark = new Color(0.66f, 0.40f, 0.05f);
        private static readonly Color Outline = new Color(0.36f, 0.20f, 0.03f);
        private static readonly Color Snout = new Color(0.98f, 0.62f, 0.45f);

        /// <summary>Coverage of a signed distance (negative inside) with a one-pixel soft edge.</summary>
        private static float Cover(float d) => Mathf.Clamp01(0.5f - d);

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return (Mathf.Sqrt(dx * dx + dy * dy) - 1f) * Mathf.Min(rx, ry);
        }

        private static float Box(float x, float y, float x0, float y0, float x1, float y1, float r)
        {
            float cx = 0.5f * (x0 + x1), cy = 0.5f * (y0 + y1);
            float hx = 0.5f * (x1 - x0) - r, hy = 0.5f * (y1 - y0) - r;
            float qx = Mathf.Abs(x - cx) - hx, qy = Mathf.Abs(y - cy) - hy;
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float Triangle(float x, float y, Vector2 a, Vector2 b, Vector2 c)
        {
            var p = new Vector2(x, y);
            float d = Mathf.Max(Edge(p, a, b), Mathf.Max(Edge(p, b, c), Edge(p, c, a)));
            return d;
        }

        /// <summary>Signed distance to the line ab, positive on its right (outside for a counter-clockwise triangle).</summary>
        private static float Edge(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 e = b - a;
            var n = new Vector2(e.y, -e.x).normalized;
            return Vector2.Dot(p - a, n);
        }

        /// <summary>The piggy bank, facing right, in a 128 x 128 cell (y up).</summary>
        private static Color PiggyPixel(float x, float y)
        {
            // Shapes (signed distances, negative inside).
            float body = Ellipse(x, y, 62f, 60f, 44f, 34f);
            float head = Ellipse(x, y, 92f, 66f, 22f, 22f);
            float snout = Ellipse(x, y, 112f, 60f, 9f, 12f);
            float ear = Triangle(x, y, new Vector2(80f, 82f), new Vector2(98f, 84f), new Vector2(84f, 102f));
            float legs = Mathf.Min(Mathf.Min(Box(x, y, 30f, 18f, 42f, 36f, 4f), Box(x, y, 48f, 18f, 60f, 36f, 4f)),
                                   Mathf.Min(Box(x, y, 70f, 18f, 82f, 36f, 4f), Box(x, y, 86f, 18f, 98f, 36f, 4f)));
            float tailRing = Mathf.Abs(Ellipse(x, y, 14f, 70f, 7f, 7f)) - 2f;
            float tail = Mathf.Max(tailRing, x - 17f);   // the left part of a small ring, out of the body: a curl
            float shape = Mathf.Min(Mathf.Min(Mathf.Min(body, head), Mathf.Min(snout, ear)), Mathf.Min(legs, tail));
            float cover = Cover(shape);
            if (cover <= 0f) return new Color(0f, 0f, 0f, 0f);

            // Shading: light from the upper left, a highlight, a darker belly.
            float shade = Mathf.Clamp01(0.5f + (y - 60f) / 70f - (x - 62f) / 220f);
            Color c = Color.Lerp(GoldDark, GoldMid, Mathf.Clamp01(shade * 1.6f));
            c = Color.Lerp(c, GoldLight, Mathf.Clamp01((shade - 0.55f) * 2.2f));
            float shine = Cover(Ellipse(x, y, 46f, 76f, 14f, 7f) + 2f);
            c = Color.Lerp(c, Color.white, 0.55f * shine);
            if (legs < 0f && body > -1f) c = Color.Lerp(GoldDark, GoldMid, 0.4f);
            if (ear < 0f) c = Color.Lerp(GoldMid, Snout, 0.35f);
            if (snout < 0f)
            {
                c = Snout;
                float nostril = Mathf.Min(Ellipse(x, y, 110f, 64f, 1.8f, 2.6f), Ellipse(x, y, 110f, 56f, 1.8f, 2.6f));
                if (nostril < 0.5f) c = Color.Lerp(c, Outline, Cover(nostril));
            }
            if (tail < 0f && body > 0f) c = GoldDark;
            // The coin slot on the back (dark, with a light lip under it), the eye.
            float slot = Box(x, y, 46f, 82f, 72f, 88f, 3f);
            float lip = Box(x, y, 46f, 79f, 72f, 82f, 1.5f);
            c = Color.Lerp(c, GoldLight, 0.8f * Cover(lip));
            c = Color.Lerp(c, new Color(0.18f, 0.09f, 0.01f), Cover(slot));
            float eye = Ellipse(x, y, 96f, 74f, 3.2f, 4.2f);
            c = Color.Lerp(c, new Color(0.10f, 0.06f, 0.02f), Cover(eye));
            float glint = Ellipse(x, y, 97f, 76f, 1.1f, 1.1f);
            c = Color.Lerp(c, Color.white, Cover(glint));
            // A dark outline along the silhouette.
            float rim = Mathf.Clamp01((shape + 3.2f) / 2.2f);
            c = Color.Lerp(c, Outline, rim);
            c.a = cover;
            return c;
        }

        private static Color SparklePixel(float x, float y)
        {
            float dx = Mathf.Abs(x - 32f) / 30f, dy = Mathf.Abs(y - 32f) / 30f;
            float arms = Mathf.Clamp01(1f - dx - 7f * dy) + Mathf.Clamp01(1f - dy - 7f * dx);
            float core = Mathf.Clamp01(1f - 3f * Mathf.Sqrt(dx * dx + dy * dy));
            float a = Mathf.Clamp01(arms + core);
            return new Color(1f, 1f, 1f, a);
        }

        private static Color CoinPixel(float x, float y)
        {
            float r = Vector2.Distance(new Vector2(x, y), new Vector2(32f, 32f));
            float cover = Mathf.Clamp01(29f - r);
            if (cover <= 0f) return new Color(0f, 0f, 0f, 0f);
            Color c = Color.Lerp(GoldMid, GoldLight, Mathf.Clamp01((y - x) / 60f + 0.5f));
            if (r > 22f) c = Color.Lerp(GoldDark, GoldMid, Mathf.Clamp01((y - 20f) / 30f));
            if (Mathf.Abs(r - 22f) < 1.2f) c = Outline;
            // A small embossed star in the middle.
            float a = Mathf.Atan2(y - 32f, x - 32f);
            float star = 9f + 5f * Mathf.Cos(5f * (a - Mathf.PI * 0.5f));
            if (r < star) c = Color.Lerp(c, GoldLight, 0.7f);
            if (r > 27.5f) c = Outline;
            c.a = cover;
            return c;
        }

        private static Color GlowPixel(float x, float y)
        {
            float r = Vector2.Distance(new Vector2(x, y), new Vector2(32f, 32f)) / 31f;
            float a = Mathf.Clamp01(1f - r);
            return new Color(1f, 1f, 1f, a * a);
        }

        /// <summary>The trail profile across its width (x in [0, 64]): a dark rim, the body, a light core.</summary>
        private static Color RibbonPixel(float x)
        {
            float u = Mathf.Abs(x - 32f) / 32f;
            float a = Mathf.Clamp01((1f - u) * 7f);
            float v = u > 0.72f ? 0.42f : u < 0.25f ? 1f : 0.8f;
            return new Color(v, v, v, a);
        }
    }
}
