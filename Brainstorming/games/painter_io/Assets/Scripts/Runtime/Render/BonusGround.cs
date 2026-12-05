// Bonus level (rule v2.7, docs/BONUS_LEVEL_PLAN.md 9): the animated ground. The human owns the whole arena of a bonus level, so
// the domain composite would show one flat fill of its colour, the arena frame and the outside: none of it may be seen.
// While the bound session is a bonus level (GameSession.IsBonusLevel):
// - a quad drawn with Resources/Shaders/BonusGround.shader covers the main camera's whole view (repositioned after the
//   camera moved: LateUpdate after CameraRig, and again at the start of every main camera render), opaque, at
//   RenderQueue = DomainArea.RenderQueue + 10, so after the composite and the "biome mix" overlays (DomainArea.RenderQueue
//   + 1 to + BiomeTheme.Count) and before every actor (transparent queues 3000 and up): the domain fill, the neon frame of the arena, the
//   light grey outside and the camera clear colour are all covered;
// - the composite quad (DomainArea) is not drawn at all (its renderer disabled), which saves its full-screen cost;
// - LiquidRenderer binds the DomainField to no session (Bind returns true), so no mask of the huge bonus arena is
//   uploaded or blurred: nothing reads it while the composite is off.
// Its pattern lives in world space (it scrolls under the pawn as the camera follows) and animates on _Clock, the unscaled
// seconds since the level started (it keeps breathing during the pause). Any other session: the quad is inactive, the
// composite renderer enabled again, nothing runs per frame (LateUpdate returns at once). The material is created at the
// first bonus level. When the shader is missing or unsupported, Bind returns false and the level keeps the v2.6 look.
// Built and bound by LiquidRenderer (Create in Build, Bind in OnSessionStarted).
// Rule v2.11 (docs/BONUS_LEVEL_PLAN.md 10): a level with walls (the maze, the runner track: BonusLevelView.Walls) gets a wall map,
// a single channel texture of the signed distance to the arena outline over BonusLevelView.Area (WallTexelsPerUnit texels per
// unit, distances within WallRange), built once when the level starts; the shader draws the walls, their edge line and a
// soft shadow on the floor from it. A level whose BonusLevelView.Ground is false (the loop level paints domains) keeps the
// composite: the ground does not cover it.
using System;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(160)]
    public sealed class BonusGround : MonoBehaviour
    {
        /// <summary>Resources path of the ground shader.</summary>
        public const string ShaderPath = "Shaders/BonusGround";

        /// <summary>Drawn after the composite (1900) and the biome mix overlays (1901 to 1903), before every actor.</summary>
        public const int RenderQueue = DomainArea.RenderQueue + 10;

        /// <summary>The quad covers the camera view grown by this share plus OverscanUnits on each axis (camera motion within a frame).</summary>
        public const float OverscanShare = 0.15f, OverscanUnits = 2f;

        /// <summary>_Clock wraps after this many seconds (float precision of the sines).</summary>
        public const double ClockWrap = 4096.0;

        private static readonly int IdClock = Shader.PropertyToID("_Clock");
        private static readonly int IdWallTex = Shader.PropertyToID("_WallTex");
        private static readonly int IdWallRect = Shader.PropertyToID("_WallRect");
        private static readonly int IdWallOn = Shader.PropertyToID("_WallOn");
        private static readonly int IdWallRange = Shader.PropertyToID("_WallRange");

        /// <summary>Wall map: texels per world unit, the distance (u) its values span on each side of the outline, and the margin (u) around the area.</summary>
        public const float WallTexelsPerUnit = 4f, WallRange = 2f, WallMargin = 2f;

        private Texture2D wallMap;

        /// <summary>True while the ground draws the walls of the bound level.</summary>
        public bool WallsOn { get; private set; }

        /// <summary>The wall map of the bound level (null without walls), for tests.</summary>
        public Texture2D WallMap => WallsOn ? wallMap : null;

        private GameDirector director;
        private DomainArea surface;
        private GameSession bound;
        private MeshRenderer quadRenderer;
        private Material material;
        private Shader shader;
        private bool shaderMissing, unsupportedLogged;
        private bool surfaceHidden;
        private double epoch;
        private bool hooked;

        /// <summary>The live ground (null when none exists).</summary>
        public static BonusGround Instance { get; private set; }

        /// <summary>True while the ground covers the bound session (a bonus level with the shader available).</summary>
        public bool Active { get; private set; }

        /// <summary>The ground's material (null before the first bonus level), for tests and tuning.</summary>
        public Material Material => material;

        /// <summary>The quad's renderer, for tests.</summary>
        public MeshRenderer Renderer => quadRenderer;

        /// <summary>The value of _Clock in the last frame (seconds since the level started), for tests.</summary>
        public float Clock { get; private set; }

        public static BonusGround Create(Transform parent, GameDirector director, DomainArea surface)
        {
            var go = new GameObject("BonusGround") { layer = 0 };
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.AddComponent<MeshFilter>().sharedMesh = LiquidLayers.QuadMesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
            r.enabled = false;
            var ground = go.AddComponent<BonusGround>();
            ground.director = director;
            ground.surface = surface;
            ground.quadRenderer = r;
            Instance = ground;
            return ground;
        }

        /// <summary>
        /// A new session (LiquidRenderer.OnSessionStarted): covers it when it is a bonus level (the clock restarts), else
        /// hides the ground and gives the composite back. True when the ground covers it (the domain field then stays
        /// unbound).
        /// </summary>
        public bool Bind(GameSession s)
        {
            bound = s;
            bool want = s != null && s.IsBonusLevel && (s.LevelView == null || s.LevelView.Ground) && EnsureMaterial();
            if (want)
            {
                epoch = Time.unscaledTimeAsDouble;
                Clock = 0f;
                material.SetFloat(IdClock, 0f);
                ApplyWalls(s);
            }
            SetActive(want);
            if (want) Follow(MainCamera());
            return want;
        }

        private void OnDestroy()
        {
            Unhook();
            ShowSurface();
            LiquidRenderer.SafeDestroy(material);
            material = null;
            LiquidRenderer.SafeDestroy(wallMap);
            wallMap = null;
            if (Instance == this) Instance = null;
        }

        private void LateUpdate()
        {
            if (!Active) return;
            try
            {
                GameSession s = director != null ? director.Session : bound;
                if (s != bound)
                {
                    // LiquidRenderer (earlier in the frame) rebinds on every session start; this only covers a missed one.
                    Bind(s);
                    if (!Active) return;
                }
                if (surface != null && surface.Renderer != null && surface.Renderer.enabled) surface.Renderer.enabled = false;
                double t = (Time.unscaledTimeAsDouble - epoch) % ClockWrap;
                Clock = t > 0.0 ? (float)t : 0f;
                material.SetFloat(IdClock, Clock);
                Follow(MainCamera());
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] BonusGround failed, back to the composite: " + e);
                SetActive(false);
            }
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Rule v2.11: builds the wall map of a level with walls (the signed distance to the arena outline at each texel
        /// centre, 0.5 on the outline, more inside the walls) and hands it to the shader; turns the walls off otherwise.
        /// </summary>
        private void ApplyWalls(GameSession s)
        {
            WallsOn = false;
            material.SetFloat(IdWallOn, 0f);
            BonusLevelView view = s.LevelView;
            if (view == null || !view.Walls || !(view.Area.width > 0f) || !(view.Area.height > 0f) || s.Sim == null) return;
            var rect = new Rect(view.Area.xMin - WallMargin, view.Area.yMin - WallMargin,
                                view.Area.width + 2f * WallMargin, view.Area.height + 2f * WallMargin);
            int w = Mathf.Clamp(Mathf.CeilToInt(rect.width * WallTexelsPerUnit), 4, 4096);
            int h = Mathf.Clamp(Mathf.CeilToInt(rect.height * WallTexelsPerUnit), 4, 4096);
            if (wallMap == null || wallMap.width != w || wallMap.height != h)
            {
                LiquidRenderer.SafeDestroy(wallMap);
                wallMap = new Texture2D(w, h, TextureFormat.R8, false, true)
                {
                    name = "PIO BonusGround walls", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            var values = new byte[w * h];
            Arena arena = s.Sim.Arena;
            Func<Vec2d, double> distance = view.WallDistance;   // rule v2.15: the slalom's long outline has a cheap one
            double stepX = rect.width / w, stepY = rect.height / h;
            for (int j = 0; j < h; j++)
            {
                double y = rect.yMin + (j + 0.5) * stepY;
                int row = j * w;
                for (int i = 0; i < w; i++)
                {
                    var p = new Vec2d(rect.xMin + (i + 0.5) * stepX, y);
                    double d = distance != null ? distance(p) : arena.SignedDistance(p);
                    values[row + i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + (float)d / (2f * WallRange)) * 255f);
                }
            }
            wallMap.LoadRawTextureData(values);
            wallMap.Apply(false, false);
            material.SetTexture(IdWallTex, wallMap);
            material.SetVector(IdWallRect, new Vector4(rect.xMin, rect.yMin, 1f / rect.width, 1f / rect.height));
            material.SetFloat(IdWallRange, WallRange);
            material.SetFloat(IdWallOn, 1f);
            WallsOn = true;
        }

        private void SetActive(bool on)
        {
            Active = on;
            if (quadRenderer != null && quadRenderer.enabled != on) quadRenderer.enabled = on;
            if (on)
            {
                HideSurface();
                Hook();
            }
            else
            {
                Unhook();
                ShowSurface();
            }
        }

        private void HideSurface()
        {
            if (surface == null || surface.Renderer == null) return;
            surface.Renderer.enabled = false;
            surfaceHidden = true;
        }

        private void ShowSurface()
        {
            if (!surfaceHidden) return;
            surfaceHidden = false;
            if (surface != null && surface.Renderer != null) surface.Renderer.enabled = true;
        }

        private void Hook()
        {
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void Unhook()
        {
            if (!hooked) return;
            hooked = false;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!Active || camera == null || camera != MainCamera()) return;
            try
            {
                Follow(camera);
            }
            catch (Exception)
            {
                // LateUpdate logs the failures.
            }
        }

        private static Camera MainCamera()
        {
            CameraRig rig = CameraRig.Current;
            Camera cam = rig != null ? rig.Camera : null;
            return cam != null ? cam : Camera.main;
        }

        /// <summary>Centres the quad on the camera and grows it over the camera's whole view.</summary>
        private void Follow(Camera cam)
        {
            if (cam == null) return;
            float halfH = cam.orthographic ? cam.orthographicSize : 60f;
            float halfW = halfH * Mathf.Max(0.1f, cam.aspect);
            float w = 2f * halfW * (1f + OverscanShare) + 2f * OverscanUnits;
            float h = 2f * halfH * (1f + OverscanShare) + 2f * OverscanUnits;
            Vector3 c = cam.transform.position;
            transform.SetPositionAndRotation(new Vector3(c.x, c.y, 0f), Quaternion.identity);
            transform.localScale = new Vector3(w, h, 1f);
        }

        private bool EnsureMaterial()
        {
            if (material != null) return true;
            if (shaderMissing) return false;
            if (shader == null) shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null || !shader.isSupported)
            {
                // A missing shader is final; an unsupported one is asked again at the next level (a "UniversalPipeline"
                // subshader reads as unsupported until the pipeline has rendered once).
                if (shader == null) shaderMissing = true;
                if (!unsupportedLogged)
                {
                    unsupportedLogged = true;
                    Debug.LogError("[PainterIO] BonusGround: " + ShaderPath + " is missing or not supported; the bonus level keeps the domain composite");
                }
                return false;
            }
            material = new Material(shader) { name = "PIO BonusGround", renderQueue = RenderQueue, hideFlags = HideFlags.HideAndDontSave };
            if (quadRenderer != null) quadRenderer.sharedMaterial = material;
            return true;
        }
    }
}
