// Rule v2.15 (docs/BONUS_LEVELS_V3.md section 6, principle 7): the paint of the bonus level CASSE-TIRELIRES over the animated
// bonus ground. In a bonus level the BonusGround quad covers the biome's composite (and the composite is not drawn at all),
// so neither the human's domain nor its thread would show. This layer paints them again over the ground with
// Resources/Shaders/PiggyPaint.shader, plus the gold nests of the piggy banks:
// - an ownership mask (Size x Size RGBA32, linear, bilinear, one texel per grid cell) rebuilt only when OwnerGrid.Version
//   changed (a capture, a burst), about 0.5 MB for the 352 x 352 grid: R / G = a narrow blur of the human's cells / of the
//   nests (its 0.5 level is a smooth edge, no grid step), B / A = a wide blur of the same (the volume and the drop shadow).
//   The blurs are separable box filters with running sums on the CPU (about 2.5 million integer steps per rebuild, a few
//   per level);
// - the human's thread and neck read by the shader from the actor field of ActorFieldCamera (channel R = player 0);
// - one quad over the arena square, at RenderQueue = BonusGround.RenderQueue + 1 (after the ground, before every actor).
// The piggy banks' trails are drawn by PiggyMarkers (the actor field has four channels: a round of nine players cannot
// carry their threads). Created by PiggyLevelDriver on the level's host object, destroyed with it.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(170)]
    public sealed class PiggyPaint : MonoBehaviour
    {
        /// <summary>Resources path of the paint shader.</summary>
        public const string ShaderPath = "Shaders/PiggyPaint";

        /// <summary>Right after the animated bonus ground, before every actor.</summary>
        public const int RenderQueue = BonusGround.RenderQueue + 1;

        private static readonly int IdMask = Shader.PropertyToID("_MaskTex");
        private static readonly int IdMaskRect = Shader.PropertyToID("_MaskRect");
        private static readonly int IdHuman = Shader.PropertyToID("_HumanColor");
        private static readonly int IdGold = Shader.PropertyToID("_GoldColor");
        private static readonly int IdClock = Shader.PropertyToID("_Clock");

        private static Shader shader;
        private static bool searched;

        /// <summary>True when the paint shader exists in Resources (the level then keeps the bonus ground under its paint).</summary>
        public static bool ShaderFound
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    try
                    {
                        shader = Resources.Load<Shader>(ShaderPath);
                    }
                    catch (Exception)
                    {
                        shader = null;
                    }
                }
                return shader != null;
            }
        }

        /// <summary>
        /// The two blurs of the ownership mask (box half width in cells, passes per axis): narrow (sigma about 2 cells, 0.25 u)
        /// for a smooth edge without grid steps, wide (sigma about 3.5 cells, 0.43 u) for the volume and the drop shadow.
        /// </summary>
        public const int NarrowRadius = 2, NarrowPasses = 2, WideRadius = 3, WidePasses = 3;

        private GameSession session;
        private Material material;
        private Texture2D mask;
        private byte[] pixels;
        private int[] mineMask, nestMask, narrow, wide, scratch;
        private MeshRenderer quad;
        private int version = int.MinValue;
        private float clock;

        /// <summary>The mask uploads so far (tests).</summary>
        public int Uploads { get; private set; }

        /// <summary>The ownership mask (tests).</summary>
        public Texture2D Mask => mask;

        /// <summary>The quad's renderer (tests).</summary>
        public MeshRenderer Renderer => quad;

        /// <summary>
        /// The paint of that session on host (null when the level does not show the bonus ground, the shader is missing, or
        /// it failed). The quad covers the arena square.
        /// </summary>
        public static PiggyPaint Create(GameObject host, GameSession s)
        {
            if (host == null || s == null || s.Sim == null || s.LevelView == null || !s.LevelView.Ground || !ShaderFound) return null;
            var go = new GameObject("Piggy paint") { layer = 0 };
            go.transform.SetParent(host.transform, false);
            float side = (float)(2.0 * s.Sim.Arena.HalfSize);
            go.transform.SetPositionAndRotation(new Vector3(0f, 0f, 0f), Quaternion.identity);
            go.transform.localScale = new Vector3(side, side, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = LiquidLayers.QuadMesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            var paint = go.AddComponent<PiggyPaint>();
            paint.session = s;
            paint.quad = r;
            paint.material = new Material(shader) { name = "PIO PiggyPaint", renderQueue = RenderQueue, hideFlags = HideFlags.HideAndDontSave };
            r.sharedMaterial = paint.material;
            paint.Rebuild();
            return paint;
        }

        private void OnDestroy()
        {
            LiquidRenderer.SafeDestroy(material);
            LiquidRenderer.SafeDestroy(mask);
            material = null;
            mask = null;
        }

        private void LateUpdate()
        {
            try
            {
                GameSession s = session;
                GameDirector d = GameDirector.Instance;
                bool live = s != null && !s.IsClosed && s.Sim != null && (d == null || d.Session == s);
                if (quad != null && quad.enabled != live) quad.enabled = live;
                if (!live) return;
                if (s.Sim.Grid.Version != version) Rebuild();
                clock += Time.unscaledDeltaTime;
                if (clock > 4096f) clock -= 4096f;
                material.SetFloat(IdClock, clock);
                int h = Math.Max(0, s.HumanIndex);
                material.SetColor(IdHuman, Palette.LinearColorOf(h));
                material.SetColor(IdGold, PiggyLevel.PiggyColor().linear);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] PiggyPaint failed: " + e);
                enabled = false;
            }
        }

        /// <summary>Writes the ownership mask from the grid and hands it to the shader.</summary>
        private void Rebuild()
        {
            Simulation sim = session.Sim;
            OwnerGrid grid = sim.Grid;
            int size = grid.Size;
            if (mask == null || mask.width != size)
            {
                LiquidRenderer.SafeDestroy(mask);
                mask = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
                {
                    name = "PIO PiggyPaint mask", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                pixels = new byte[size * size * 4];
                float span = (float)(size * grid.CellSize);
                material.SetTexture(IdMask, mask);
                material.SetVector(IdMaskRect, new Vector4((float)grid.Origin, (float)grid.Origin, 1f / span, 1f / span));
            }
            int human = session.HumanIndex;
            byte humanId = human >= 0 && human < sim.Players.Count ? sim.Players[human].Id : (byte)0;
            byte[] cells = grid.Cells;
            int count = cells.Length;
            if (mineMask == null || mineMask.Length != count)
            {
                mineMask = new int[count];
                nestMask = new int[count];
                narrow = new int[count];
                wide = new int[count];
                scratch = new int[count];
            }
            for (int c = 0; c < count; c++)
            {
                byte o = cells[c];
                bool mine = o == humanId && humanId != 0;
                bool nest = !mine && o != OwnerGrid.Neutral && o != OwnerGrid.Void;
                mineMask[c] = mine ? 255 : 0;
                nestMask[c] = nest ? 255 : 0;
            }
            // R / G: the narrow blur of the human's cells / of the nests (the smooth edge at its 0.5 level); B / A: the wide
            // blur of the same (the volume: 0.5 at the edge rising to 1 about 0.6 u inside, and the soft drop shadow).
            Blur(mineMask, narrow, size, NarrowRadius, NarrowPasses);
            Blur(mineMask, wide, size, WideRadius, WidePasses);
            for (int c = 0, k = 0; c < count; c++, k += 4)
            {
                pixels[k] = (byte)narrow[c];
                pixels[k + 2] = (byte)wide[c];
            }
            Blur(nestMask, narrow, size, NarrowRadius, NarrowPasses);
            Blur(nestMask, wide, size, WideRadius, WidePasses);
            for (int c = 0, k = 0; c < count; c++, k += 4)
            {
                pixels[k + 1] = (byte)narrow[c];
                pixels[k + 3] = (byte)wide[c];
            }
            mask.LoadRawTextureData(pixels);
            mask.Apply(false, false);
            version = grid.Version;
            Uploads++;
        }

        /// <summary>
        /// dst = src blurred by 'passes' box filters of half width 'radius' cells along each axis (an approximate Gaussian),
        /// cells outside the grid counting as 0. Running sums: O(cells x passes), no allocation. Values stay in [0, 255].
        /// </summary>
        private void Blur(int[] src, int[] dst, int size, int radius, int passes)
        {
            Array.Copy(src, dst, src.Length);
            for (int p = 0; p < passes; p++)
            {
                BoxPass(dst, scratch, size, radius, true);
                BoxPass(scratch, dst, size, radius, false);
            }
        }

        private static void BoxPass(int[] src, int[] dst, int size, int radius, bool rows)
        {
            int width = 2 * radius + 1;
            int half = width / 2;
            for (int line = 0; line < size; line++)
            {
                int start = rows ? line * size : line;
                int step = rows ? 1 : size;
                int sum = 0;
                for (int k = 0; k <= radius && k < size; k++) sum += src[start + k * step];
                for (int i = 0; i < size; i++)
                {
                    dst[start + i * step] = (sum + half) / width;
                    int add = i + radius + 1, sub = i - radius;
                    if (add < size) sum += src[start + add * step];
                    if (sub >= 0) sum -= src[start + sub * step];
                }
            }
        }
    }
}
