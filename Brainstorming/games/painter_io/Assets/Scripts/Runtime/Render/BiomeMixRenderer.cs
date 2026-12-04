// "Biome mix" option (SkillProgress.BiomeMixOn): the DOMAIN of a bot follows the biome of its character
// (GameSession.CharacterBiome), not the round's. A fire bot in a liquid round owns burning ground; an electric bot in a
// fire round owns a circuit.
//
// How: the round's composite keeps drawing the ground, the frame of the arena and the players of the round's biome. For
// each OTHER biome a bot has, just before the main camera renders:
//   1. that biome's own composite is drawn into a picture of the camera's view (one render texture per biome), with that
//      biome's globals (palette, ground, parameters) and with _PIO_PlayerFade zeroed for every player that is not of that
//      biome, so the picture holds that biome's ground and only its players' beds (a faded-out player is not drawn: this
//      is what an elimination ends on);
//   2. the globals of the round come back, with _PIO_PlayerFade zeroed for the players of the other biomes, so the
//      round's composite does not draw their beds either;
//   3. a quad right after the composite (BiomeMixOverlay.shader) copies each picture where its players own the ground.
// The biome composites are not touched. The trail of a bot outside its domain stays drawn by the round's composite.
//
// Cost: one more full-screen composite per other biome present, only while the option is on and a bot's biome differs from
// the round's. With five biomes (2026-12-03) the bots of a round draw distinct biomes, so that is at most three in a round
// (three bots) and four in the attract match (four bots, no human); it was at most two with three biomes. Nothing is
// allocated otherwise. The overlay of biome k sits at OverlayQueue + k (DomainArea.RenderQueue + 1 to + BiomeTheme.Count,
// under BonusGround's + 10). Created by LiquidRenderer.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PainterIO.Runtime
{
    public sealed class BiomeMixRenderer : MonoBehaviour
    {
        /// <summary>Resources path of the overlay shader.</summary>
        public const string OverlayShaderPath = "Shaders/BiomeMixOverlay";
        /// <summary>The overlays are drawn right after the composite quad (DomainArea.RenderQueue).</summary>
        public const int OverlayQueue = DomainArea.RenderQueue + 1;
        /// <summary>
        /// Coverage of an overlay against the narrow domain field (0.5 on the contour): it starts at EdgeFrom (about
        /// 0.33 u outside the contour), is full from EdgeFull (about 0.13 u outside), and leaves a shared edge to the rival
        /// over 1 / RivalSharpness of field difference.
        /// </summary>
        public const float EdgeFrom = 0.02f, EdgeFull = 0.2f, RivalSharpness = 6f;

        private static readonly int IdColors = Shader.PropertyToID("_PIO_Colors");
        private static readonly int IdSecondary = Shader.PropertyToID("_PIO_SecondaryColors");
        private static readonly int IdGround = Shader.PropertyToID("_PIO_GroundColor");
        private static readonly int IdOutside = Shader.PropertyToID("_PIO_OutsideColor");
        private static readonly int IdBiomeParams = Shader.PropertyToID("_PIO_BiomeParams");
        private static readonly int IdFade = Shader.PropertyToID("_PIO_PlayerFade");
        private static readonly int IdMixTex = Shader.PropertyToID("_MixTex");
        private static readonly int IdMixRect = Shader.PropertyToID("_MixRect");
        private static readonly int IdMixMine = Shader.PropertyToID("_MixMine");
        private static readonly int IdMixOthers = Shader.PropertyToID("_MixOthers");
        private static readonly int IdMixEdge = Shader.PropertyToID("_MixEdge");

        // One per biome (indexed by BiomeId); built the first time a bot of that biome plays in a round of another one.
        private sealed class Slot
        {
            public BiomeTheme Theme;
            public Material Composite, Overlay;
            public int Pass;
            public RenderTexture Picture;
            public GameObject Quad;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Vector4 Mine;
        }

        private readonly Slot[] slots = new Slot[BiomeTheme.Count];
        private readonly Vector4[] colors = new Vector4[4], secondary = new Vector4[4];
        private CommandBuffer cmd;   // created on first use (a MonoBehaviour field initializer may not create one)
        private LiquidRenderer liquid;
        private GameDirector director;
        private Shader overlayShader;
        private bool overlayMissing, errorLogged;

        /// <summary>Biomes drawn over the round's composite during the last main camera render (0 when the mix is idle).</summary>
        public int ActiveBiomes { get; private set; }

        /// <summary>The picture of a biome's domains (null when that biome is not drawn), for tests.</summary>
        public RenderTexture PictureOf(BiomeId biome)
        {
            Slot s = slots[(int)BiomeTheme.Clamp((int)biome)];
            return s != null && s.Quad != null && s.Quad.activeSelf ? s.Picture : null;
        }

        public static BiomeMixRenderer Create(Transform parent, LiquidRenderer liquid, GameDirector director)
        {
            var go = new GameObject("BiomeMix");
            if (parent != null) go.transform.SetParent(parent, false);
            var mix = go.AddComponent<BiomeMixRenderer>();
            mix.liquid = liquid;
            mix.director = director;
            return mix;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }

        private void OnDestroy()
        {
            if (cmd != null) cmd.Release();
            cmd = null;
            for (int k = 0; k < slots.Length; k++)
            {
                Slot s = slots[k];
                if (s == null) continue;
                ReleasePicture(s);
                LiquidRenderer.SafeDestroy(s.Composite);
                LiquidRenderer.SafeDestroy(s.Overlay);
                slots[k] = null;
            }
        }

        /// <summary>
        /// The biome whose look the domain of that player takes: its character's biome with the mix on, else the round's.
        /// </summary>
        public static BiomeId DomainBiome(GameSession session, int player)
        {
            return session != null ? session.CharacterBiome(player) : BiomeTheme.Current.Id;
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            CameraRig rig = CameraRig.Current;
            if (rig == null || camera != rig.Camera) return;
            try
            {
                Render(camera);
            }
            catch (Exception e)
            {
                HideAll();
                if (errorLogged) return;
                errorLogged = true;
                Debug.LogError("[PainterIO] BiomeMixRenderer failed: " + e);
            }
        }

        private void Render(Camera camera)
        {
            GameSession session = director != null ? director.Session : null;
            DomainArea surface = liquid != null ? liquid.Surface : null;
            DomainField domain = liquid != null ? liquid.Domain : null;
            Simulation sim = session != null && !session.IsClosed ? session.Sim : null;
            if (sim == null || surface == null || domain == null || !SkillProgress.BiomeMixOn)
            {
                HideAll();
                return;
            }

            // Which players each biome draws.
            BiomeId round = BiomeTheme.Current.Id;
            int players = Mathf.Min(4, sim.Players.Count);
            Vector4 roundMask = Vector4.zero;
            for (int k = 0; k < slots.Length; k++)
                if (slots[k] != null) slots[k].Mine = Vector4.zero;
            int active = 0;
            for (int i = 0; i < players; i++)
            {
                BiomeId biome = DomainBiome(session, i);
                if (biome == round)
                {
                    roundMask[i] = 1f;
                    continue;
                }
                Slot slot = SlotFor(biome);
                if (slot == null)
                {
                    roundMask[i] = 1f;   // no overlay for that biome: its domain stays in the round's look
                    continue;
                }
                if (slot.Mine == Vector4.zero) active++;
                slot.Mine[i] = 1f;
            }
            if (active == 0)
            {
                HideAll();
                return;
            }

            // The picture covers exactly what the camera shows.
            float halfH = camera.orthographicSize, halfW = halfH * camera.aspect;
            Vector3 at = camera.transform.position;
            var rect = new Vector4(at.x - halfW, at.y - halfH, 2f * halfW, 2f * halfH);
            float scale = 1f;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null) scale = Mathf.Clamp(urp.renderScale, 0.25f, 2f);
            int width = Mathf.Max(16, Mathf.RoundToInt(camera.pixelWidth * scale));
            int height = Mathf.Max(16, Mathf.RoundToInt(camera.pixelHeight * scale));
            Matrix4x4 view = camera.worldToCameraMatrix, projection = camera.projectionMatrix;
            Mesh mesh = surface.GetComponent<MeshFilter>().sharedMesh;
            Vector4 fade = domain.PlayerFade;

            if (cmd == null) cmd = new CommandBuffer { name = "PIO BiomeMix" };
            cmd.Clear();
            ActiveBiomes = 0;
            for (int k = 0; k < slots.Length; k++)
            {
                Slot slot = slots[k];
                if (slot == null) continue;
                bool on = slot.Mine != Vector4.zero && mesh != null;
                if (slot.Quad.activeSelf != on) slot.Quad.SetActive(on);
                if (!on)
                {
                    ReleasePicture(slot);
                    continue;
                }
                EnsurePicture(slot, width, height);
                PublishTheme(slot.Theme);
                cmd.SetGlobalVector(IdFade, Vector4.Scale(fade, slot.Mine));
                cmd.SetRenderTarget(slot.Picture, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
                cmd.ClearRenderTarget(false, true, Color.clear);
                cmd.SetViewProjectionMatrices(view, projection);
                cmd.DrawMesh(mesh, Matrix4x4.identity, slot.Composite, 0, slot.Pass);

                if (slot.Filter.sharedMesh != mesh) slot.Filter.sharedMesh = mesh;
                slot.Overlay.SetTexture(IdMixTex, slot.Picture);
                slot.Overlay.SetVector(IdMixRect, rect);
                slot.Overlay.SetVector(IdMixMine, Vector4.Scale(fade, slot.Mine));
                slot.Overlay.SetVector(IdMixOthers, Vector4.Scale(fade, Vector4.one - slot.Mine));
                slot.Overlay.SetVector(IdMixEdge, new Vector4(EdgeFrom, EdgeFull, RivalSharpness, 0f));
                ActiveBiomes++;
            }
            // Back to the round: its globals, and its composite no longer draws the players shown by an overlay.
            PublishTheme(BiomeTheme.Current);
            cmd.SetGlobalVector(IdFade, Vector4.Scale(fade, roundMask));
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        // The per-biome globals a composite reads (what LiquidRenderer publishes for the round's biome).
        private void PublishTheme(BiomeTheme theme)
        {
            for (int i = 0; i < 4; i++)
            {
                int index = Palette.ColorIndexOf(i);
                colors[i] = Linear(theme.PlayerColors[index]);
                secondary[i] = Linear(theme.SecondaryColors[index]);
            }
            cmd.SetGlobalVectorArray(IdColors, colors);
            cmd.SetGlobalVectorArray(IdSecondary, secondary);
            cmd.SetGlobalVector(IdGround, Linear(theme.Ground));
            cmd.SetGlobalVector(IdOutside, Linear(theme.OutsideArena));
            cmd.SetGlobalVector(IdBiomeParams, theme.ShaderParams);
        }

        private static Vector4 Linear(Color c)
        {
            Color l = c.linear;
            return new Vector4(l.r, l.g, l.b, l.a);
        }

        private Slot SlotFor(BiomeId biome)
        {
            int k = (int)BiomeTheme.Clamp((int)biome);
            if (slots[k] != null) return slots[k];
            if (overlayMissing) return null;
            if (overlayShader == null)
            {
                overlayShader = Resources.Load<Shader>(OverlayShaderPath);
                if (overlayShader == null || !overlayShader.isSupported)
                {
                    overlayMissing = true;
                    Debug.LogError("[PainterIO] BiomeMix: " + OverlayShaderPath + " is missing or not supported; domains keep the round's look");
                    return null;
                }
            }
            BiomeTheme theme = BiomeTheme.Get(biome);
            Shader composite = theme.ResolveComposite();
            if (composite == null) return null;
            var slot = new Slot { Theme = theme };
            slot.Composite = new Material(composite) { name = "PIO BiomeMix " + theme.CommandName, hideFlags = HideFlags.HideAndDontSave };
            slot.Pass = ForwardPass(slot.Composite);
            slot.Overlay = new Material(overlayShader)
            {
                name = "PIO BiomeMixOverlay " + theme.CommandName,
                renderQueue = OverlayQueue + k,
                hideFlags = HideFlags.HideAndDontSave,
            };
            slot.Quad = new GameObject("BiomeMix " + theme.CommandName) { layer = 0 };
            slot.Quad.transform.SetParent(transform, false);
            slot.Quad.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            slot.Filter = slot.Quad.AddComponent<MeshFilter>();
            slot.Renderer = slot.Quad.AddComponent<MeshRenderer>();
            slot.Renderer.sharedMaterial = slot.Overlay;
            slot.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            slot.Renderer.receiveShadows = false;
            slot.Renderer.lightProbeUsage = LightProbeUsage.Off;
            slot.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            slot.Renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            slot.Renderer.allowOcclusionWhenDynamic = false;
            slot.Quad.SetActive(false);
            slots[k] = slot;
            return slot;
        }

        // The color pass of a Shader Graph composite (the first pass when no forward pass is named).
        private static int ForwardPass(Material material)
        {
            foreach (string name in new[] { "Universal Forward", "UniversalForward", "Forward", "UniversalForwardOnly" })
            {
                int pass = material.FindPass(name);
                if (pass >= 0) return pass;
            }
            return 0;
        }

        private static void EnsurePicture(Slot slot, int width, int height)
        {
            RenderTexture rt = slot.Picture;
            if (rt != null && rt.width == width && rt.height == height && rt.IsCreated()) return;
            ReleasePicture(slot);
            bool half = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            rt = half
                ? new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                : new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.name = "PIO BiomeMix " + slot.Theme.CommandName;
            rt.filterMode = FilterMode.Bilinear;
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.useMipMap = false;
            rt.antiAliasing = 1;
            rt.hideFlags = HideFlags.HideAndDontSave;
            rt.Create();
            slot.Picture = rt;
        }

        private static void ReleasePicture(Slot slot)
        {
            if (slot.Picture == null) return;
            slot.Picture.Release();
            LiquidRenderer.SafeDestroy(slot.Picture);
            slot.Picture = null;
        }

        private void HideAll()
        {
            ActiveBiomes = 0;
            for (int k = 0; k < slots.Length; k++)
            {
                Slot s = slots[k];
                if (s == null) continue;
                if (s.Quad != null && s.Quad.activeSelf) s.Quad.SetActive(false);
                ReleasePicture(s);
            }
        }
    }
}
