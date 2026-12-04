// Owned by BI since wave B-2 (written by B1). Contract 11.1 entry point of the liquid renderer and 12.1-12.4: builds the
// DomainField (VisualMask, fill waves, evaporation, pockets, blur passes, reveal times), the ActorFieldCamera, the static
// DomainArea composite quad, applies the QualityTier and its FPS watchdog, publishes the shared shader globals and checks
// the default volume profile. Rebinds on GameDirector.SessionStarted (also raised on attract restarts).
// Contract 25.2: the composite shader, the table colors, the palette and the bloom follow BiomeTheme.Current and re-bind
// live on BiomeTheme.Changed (no restart). Bloom: on the High tier when the biome has BloomOnHigh, through the main
// camera's renderPostProcessing (HDR on) and a runtime global Volume (Bloom threshold >= 1.1, Tonemapping None).
// Wave C (infra-perf): in the player, the active URP asset's renderScale follows QualityTier.RenderScaleFor (the tier's
// render height cap) at Create, on a tier change and when Screen.height changes; the watchdog only measures real rounds
// in Playing and only real rounds re-arm it; _PIO_Time counts from the current session start (wraps at 4096 s).
using System;
using System.Globalization;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PainterIO.Runtime
{
    public sealed class LiquidRenderer : MonoBehaviour
    {
        /// <summary>Seconds a capture takes to fill in (same as DomainField.FillDuration; the HUD syncs on it).</summary>
        public const float FillDuration = DomainField.FillDuration;

        /// <summary>FillDuration of the current biome (BiomeTheme.Current.FillDuration; 0.35 s in Liquide).</summary>
        public static float CurrentFillDuration => DomainField.CurrentFillDuration;

        /// <summary>Resources path of the composite graph.</summary>
        public const string CompositeShaderPath = "Shaders/LiquidComposite";
        /// <summary>Resources path of the domain blur shader.</summary>
        public const string BlurShaderPath = "Shaders/DomainBlur";

        private static readonly int IdColors = Shader.PropertyToID("_PIO_Colors");
        private static readonly int IdShadowOffset = Shader.PropertyToID("_PIO_ShadowOffset");
        private static readonly int IdQuality = Shader.PropertyToID("_PIO_Quality");
        private static readonly int IdGround = Shader.PropertyToID("_PIO_GroundColor");
        private static readonly int IdOutside = Shader.PropertyToID("_PIO_OutsideColor");
        private static readonly int IdArenaShape = Shader.PropertyToID("_PIO_ArenaShape");
        private static readonly int IdCountryDistance = Shader.PropertyToID("_PIO_CountryDistance");
        private Texture2D countryDistance;

        /// <summary>Contract 34: texels per world unit of the country border distance texture (384 over the default 64 u).</summary>
        public const double CountryDistanceTexelsPerUnit = 6.0;
        /// <summary>Smallest and largest side of the country border distance texture.</summary>
        public const int CountryDistanceMinSize = 384, CountryDistanceMaxSize = 2048;
        private static readonly int IdTime = Shader.PropertyToID("_PIO_Time");
        private static readonly int IdSecondary = Shader.PropertyToID("_PIO_SecondaryColors");
        private static readonly int IdBiomeParams = Shader.PropertyToID("_PIO_BiomeParams");
        private static readonly int IdGroundTex = Shader.PropertyToID("_PIO_GroundTex");
        private static readonly int IdGroundTexParams = Shader.PropertyToID("_PIO_GroundTexParams");
        private GroundPictures.Entry groundEntry;
        private Texture2D groundTexture;
        private bool groundMissing;
        private int groundRandom = -1;
        private int groundRollFrame = -1;

        /// <summary>0.12 * normalize(L.xy) with L = normalize(-0.45, 0.6, 0.66): (-0.072, 0.096) u, toward the light.</summary>
        public static readonly Vector4 ShadowOffset = new Vector4(-0.072f, 0.096f, 0f, 0f);

        /// <summary>_PIO_Time wraps at this many seconds after the session start (float precision stays below 0.5 ms).</summary>
        public const double ShaderTimeWrap = 4096.0;

        private double timeEpoch;
#if !UNITY_EDITOR
        private int renderScaleHeight = -1;
        private float appliedRenderScale = -1f;
#endif

        private readonly Vector4[] colors = new Vector4[4];
        private readonly Vector4[] secondary = new Vector4[4];
        private Camera boundCamera;
        private Volume bloomVolume;
        private VolumeProfile bloomProfile;
        private Bloom bloom;
        private bool bloomOn;
        private GameDirector director;
        private GameSession boundSession;
        private DomainField domain;
        private ActorFieldCamera actorField;
        private DomainArea surface;
        private BiomeMixRenderer biomeMix;
        private BonusGround bonusGround;
        private DebugBlobs debugBlobs;
        private bool updateErrorLogged;

        /// <summary>The live renderer (null when none exists).</summary>
        public static LiquidRenderer Instance { get; private set; }

        /// <summary>The domain field (null if it failed to build).</summary>
        public DomainField Domain => domain;

        /// <summary>The actor field camera (null if it failed to build).</summary>
        public ActorFieldCamera ActorField => actorField;

        /// <summary>The composite quad (null if it failed to build).</summary>
        public DomainArea Surface => surface;

        /// <summary>The "biome mix" overlays (null if they failed to build).</summary>
        public BiomeMixRenderer BiomeMix => biomeMix;

        /// <summary>Rule v2.7: the animated ground of the bonus level (null if it failed to build).</summary>
        public BonusGround BonusGround => bonusGround;

        /// <summary>True while the bloom of the current biome is on (High tier and BiomeTheme.Current.BloomOnHigh).</summary>
        public bool BloomActive => bloomOn;

        /// <summary>The session the renderer is bound to.</summary>
        public GameSession BoundSession => boundSession;

        public static LiquidRenderer Create(GameDirector d)
        {
            var go = new GameObject("LiquidRenderer");
            var r = go.AddComponent<LiquidRenderer>();
            r.director = d;
            Instance = r;
            r.Build();
            if (d != null)
            {
                d.SessionStarted += r.OnSessionStarted;
                d.StateChanged += r.OnStateChanged;
                if (d.Session != null) r.OnSessionStarted(d.Session);
            }
            return r;
        }

        private void Build()
        {
            timeEpoch = Time.unscaledTimeAsDouble;
            Guard("QualityTier", () =>
            {
                QualityTier.Refresh();
                QualityTier.Changed += OnTierChanged;
                SaveData.Changed += OnSaveDataChanged;
                BiomeTheme.Changed += OnBiomeChanged;
            });
            Guard("render scale", ApplyRenderScale);
            Guard("globals", PublishStaticGlobals);
            Guard("DomainField", () => domain = new DomainField(LoadShader(BlurShaderPath)));
            Guard("ActorFieldCamera", () => actorField = ActorFieldCamera.Create(transform));
            Guard("DomainArea", () => surface = DomainArea.Create(transform, LoadComposite(BiomeTheme.Current)));
            // "Biome mix": the domain of a bot of another biome is drawn by that biome's composite (idle otherwise).
            Guard("BiomeMix", () => biomeMix = BiomeMixRenderer.Create(transform, this, director));
            // Rule v2.7: the animated ground that covers the composite during a bonus level (idle otherwise).
            Guard("BonusGround", () => bonusGround = BonusGround.Create(transform, director, surface));
            Guard("VolumeProfileCheck", CheckVolumeProfile);
            Guard("DebugBlobs", () => debugBlobs = DebugBlobs.TryCreate(transform, director));
            Guard("RenderLab", () => RenderLab.TryCreate(transform, director, this));
            Guard("frame globals", PublishFrameGlobals);
            Guard("camera theme", ApplyCameraTheme);
            Guard("ground picture", ApplyGroundPicture);
        }

        private void OnDestroy()
        {
            if (director != null)
            {
                director.SessionStarted -= OnSessionStarted;
                director.StateChanged -= OnStateChanged;
            }
            if (boundSession != null) boundSession.EventRaised -= OnSimEvent;
            boundSession = null;
            QualityTier.Changed -= OnTierChanged;
            SaveData.Changed -= OnSaveDataChanged;
            BiomeTheme.Changed -= OnBiomeChanged;
            SafeDestroy(bloomProfile);
            SafeDestroy(countryDistance);
            // The next renderer (or an edit-mode test) starts from the procedural ground until it publishes its own picture.
            Shader.SetGlobalVector(IdGroundTexParams, Vector4.zero);
            if (domain != null) domain.Dispose();
            domain = null;
            if (Instance == this) Instance = null;
        }

        private void OnSessionStarted(GameSession s)
        {
            if (boundSession != null) boundSession.EventRaised -= OnSimEvent;
            boundSession = s;
            if (s != null) s.EventRaised += OnSimEvent;
            // Only a real round re-arms the watchdog: the attract restarts behind the menu are never measured, so they
            // must not grant another step either (contract 12.4: at most one step per real session).
            if (s != null && !s.IsAttract) QualityTier.BeginSession();
            // Every session start rebuilds the domain field (round start, REJOUER, menu return, attract restart), so
            // the shader clock restarting here is never seen, and it never reaches the wrap in practice.
            timeEpoch = Time.unscaledTimeAsDouble;
            // Rule v2.11: the outline of a walled bonus level (maze, runner track) is drawn by the BonusGround's own wall
            // map, never by the composite: no country border texture is built for it.
            bool walled = s != null && s.IsBonusLevel && s.LevelView != null && s.LevelView.Walls;
            Guard("Country border", () => UpdateCountryBorder(walled ? null : s?.Sim.Arena));
            // Contract 34: the composite quad covers the round's arena (a bigger country grows it, the square keeps 40 u).
            Guard("DomainArea.FitArena", () => surface?.FitArena(s != null ? s.Sim.Arena.HalfSize : Tuning.ArenaHalfSize));
            // Rule v2.7: a bonus level is covered by the BonusGround (composite off), so its domain field stays unbound.
            bool groundOn = false;
            Guard("BonusGround.Bind", () => groundOn = bonusGround != null && bonusGround.Bind(s));
            Guard("DomainField.Bind", () => domain?.Bind(groundOn ? null : s));
            // Random ground picture: every session start draws another one (round start, REJOUER, attract restart).
            // Not twice in a frame: the renderer already drew one when it was built.
            Guard("ground picture", () =>
            {
                if (Time.frameCount != groundRollFrame) RollGroundPicture();
                ApplyGroundPicture();
            });
            if (debugBlobs != null) debugBlobs.Bind(s);
        }

        private void OnStateChanged(GameState state)
        {
            // Nothing state-specific: the field follows the bound session in every state (menu attract included).
        }

        private void OnSimEvent(SimEvent e)
        {
            if (domain != null) domain.OnSimEvent(e);
        }

        private void OnTierChanged()
        {
            Guard("render scale", ApplyRenderScale);
            PublishFrameGlobals();
            Guard("camera theme", ApplyCameraTheme);
        }

        /// <summary>
        /// Player only: sets the active URP asset's renderScale to QualityTier.RenderScaleFor(Screen.height, tier, android),
        /// computed from scratch (GameDirector's earlier 1920 px Android cap gives the same value on High). Never in the
        /// editor, so the asset on disk is never dirtied. Logs once per change of the applied value.
        /// </summary>
        private void ApplyRenderScale()
        {
#if !UNITY_EDITOR
            int height = Screen.height;
            renderScaleHeight = height;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            RenderTier tier = QualityTier.Current;
            float scale = QualityTier.RenderScaleFor(height, tier, Application.platform == RuntimePlatform.Android);
            if (Mathf.Abs(urp.renderScale - scale) > 1e-4f) urp.renderScale = scale;
            if (Mathf.Abs(appliedRenderScale - scale) > 1e-4f)
            {
                appliedRenderScale = scale;
                Debug.Log("[PainterIO] render scale " + scale.ToString("0.000", CultureInfo.InvariantCulture) + " (tier " + tier
                          + ", height " + height.ToString(CultureInfo.InvariantCulture) + ")");
            }
#endif
        }

        /// <summary>
        /// _PIO_Time: seconds since the session epoch, wrapped at ShaderTimeWrap (4096 s, where a float still resolves
        /// 0.5 ms), never negative.
        /// </summary>
        internal static float ShaderTimeFor(double now, double epoch)
        {
            double t = (now - epoch) % ShaderTimeWrap;
            if (!(t >= 0.0)) t = t < 0.0 ? t + ShaderTimeWrap : 0.0;
            return (float)t;
        }

        /// <summary>Contract 25.2: re-binds the composite, the table colors and the bloom of the new biome (no restart).</summary>
        private void OnBiomeChanged(BiomeTheme theme)
        {
            if (this == null)
            {
                BiomeTheme.Changed -= OnBiomeChanged;   // destroyed in edit mode without OnDestroy
                return;
            }
            Guard("biome composite", () =>
            {
                if (surface != null) surface.SetShader(LoadComposite(theme));
            });
            Guard("globals", PublishStaticGlobals);
            Guard("frame globals", PublishFrameGlobals);
            Guard("camera theme", ApplyCameraTheme);
            Guard("ground picture", ApplyGroundPicture);
        }

        private void OnSaveDataChanged()
        {
            // Quality forced from the options, the human's color or the ground picture changed.
            QualityTier.Refresh();
            PublishFrameGlobals();
            Guard("ground picture", ApplyGroundPicture);
        }

        private void LateUpdate()
        {
            try
            {
                GameSession s = director != null ? director.Session : boundSession;
                if (s != null && s != boundSession) OnSessionStarted(s);
                // Measured: real rounds in Playing only (never the menu attract nor Results).
                bool running = s != null && !s.IsAttract && director != null && director.State == GameState.Playing
                               && !s.IsClosed && !s.Runner.Paused && !s.Sim.Ended && !s.AwaitingStart;
                QualityTier.Tick(Time.unscaledDeltaTime, running);
#if !UNITY_EDITOR
                if (Screen.height != renderScaleHeight) Guard("render scale", ApplyRenderScale);
#endif
                PublishFrameGlobals();
                if (Camera.main != boundCamera) ApplyCameraTheme();
                if (domain != null) domain.Update(Time.unscaledDeltaTime);
            }
            catch (Exception e)
            {
                if (updateErrorLogged) return;
                updateErrorLogged = true;
                Debug.LogError("[PainterIO] LiquidRenderer update failed: " + e);
            }
        }

        private void PublishStaticGlobals()
        {
            Shader.SetGlobalVector(IdShadowOffset, ShadowOffset);
            BiomeTheme theme = BiomeTheme.Current;
            Shader.SetGlobalVector(IdGround, ToVector(theme.Ground.linear));
            Shader.SetGlobalVector(IdOutside, ToVector(theme.OutsideArena.linear));
            Shader.SetGlobalVector(IdBiomeParams, theme.ShaderParams);
            // The bound round's arena (contract 34: a country can be bigger than Tuning's), Tuning's before any session.
            Arena a = boundSession != null && boundSession.Sim != null ? boundSession.Sim.Arena : null;
            Shader.SetGlobalVector(IdArenaShape, a != null
                ? new Vector4((float)a.HalfSize, (float)a.CornerRadius, countryDistance != null ? 1f : 0f, 0f)
                : new Vector4((float)Tuning.ArenaHalfSize, (float)Tuning.ArenaCornerRadius, 0f, 0f));
        }

        private void PublishFrameGlobals()
        {
            for (int i = 0; i < 4; i++)
            {
                colors[i] = ToVector(Palette.LinearColorOf(i));
                secondary[i] = ToVector(Palette.SecondaryColorOf(i).linear);
            }
            Shader.SetGlobalVectorArray(IdColors, colors);
            Shader.SetGlobalVectorArray(IdSecondary, secondary);
            Shader.SetGlobalVector(IdQuality, QualityTier.ShaderFlags);
            float t = ShaderTimeFor(Time.unscaledTimeAsDouble, timeEpoch);
            Shader.SetGlobalVector(IdTime, new Vector4(t, 0f, 0f, 0f));
            GameSession s = boundSession;
            if (s != null && s.Sim != null)
            {
                Arena a = s.Sim.Arena;
                Shader.SetGlobalVector(IdArenaShape, new Vector4((float)a.HalfSize, (float)a.CornerRadius,
                    countryDistance != null ? 1f : 0f, 0f));
            }
        }

        private void UpdateCountryBorder(Arena arena)
        {
            SafeDestroy(countryDistance);
            countryDistance = null;
            if (arena?.Polygon == null) return;

            // Contract 34: the same texel density on every arena (384 texels over the default 64 u, 1/6 u per texel), so a
            // bigger country keeps its border as sharp (858 texels at x 5), capped at CountryDistanceMaxSize.
            int size = Mathf.Clamp(Mathf.CeilToInt((float)(2.0 * arena.HalfSize * CountryDistanceTexelsPerUnit)),
                                   CountryDistanceMinSize, CountryDistanceMaxSize);
            var pixels = new Color32[size * size];
            double cell = 2 * arena.HalfSize / size;
            // The stored value saturates beyond +-2 u (distance * 0.25 + 0.5 clamped): the signed distance is
            // 1-Lipschitz, so a block of texels whose center lies farther than 2 u + its half diagonal from the border is
            // filled without a per-texel distance (the same bytes, a fraction of the polygon distance calls).
            const int block = 8;
            var outside = new Color32(255, 255, 255, 255);
            var inside = new Color32(0, 0, 0, 255);
            for (int by = 0; by < size; by += block)
            for (int bx = 0; bx < size; bx += block)
            {
                int x1 = Mathf.Min(size, bx + block), y1 = Mathf.Min(size, by + block);
                double cx = (0.5 * (bx + x1)) * cell - arena.HalfSize, cy = (0.5 * (by + y1)) * cell - arena.HalfSize;
                double hx = 0.5 * (x1 - bx - 1) * cell, hy = 0.5 * (y1 - by - 1) * cell;
                double reach = Math.Sqrt(hx * hx + hy * hy);
                double dc = arena.SignedDistance(new Vec2d(cx, cy));
                bool saturated = dc - reach >= 2.0 + 1e-6 || dc + reach <= -2.0 - 1e-6;
                for (int y = by; y < y1; y++)
                for (int x = bx; x < x1; x++)
                {
                    if (saturated)
                    {
                        pixels[y * size + x] = dc > 0.0 ? outside : inside;
                        continue;
                    }
                    var p = new Vec2d((x + 0.5) * cell - arena.HalfSize, (y + 0.5) * cell - arena.HalfSize);
                    float distance = (float)arena.SignedDistance(p);
                    byte value = (byte)Mathf.RoundToInt(Mathf.Clamp01(distance * 0.25f + 0.5f) * 255);
                    pixels[y * size + x] = new Color32(value, value, value, 255);
                }
            }
            countryDistance = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "Country border distance",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            countryDistance.SetPixels32(pixels);
            countryDistance.Apply(false, true);
            Shader.SetGlobalTexture(IdCountryDistance, countryDistance);
        }

        /// <summary>
        /// The main camera follows the biome: clear color = the theme's OutsideArena; on the High tier with a BloomOnHigh
        /// biome, HDR + renderPostProcessing on and the runtime bloom Volume enabled with the theme's settings (contract
        /// 12.1: threshold >= 1.1, no tonemapping); otherwise post-processing off (the saturated liquid stays exact).
        /// </summary>
        private void ApplyCameraTheme()
        {
            BiomeTheme theme = BiomeTheme.Current;
            Camera cam = Camera.main;
            boundCamera = cam;
            bool wantBloom = theme.BloomOnHigh && QualityTier.BloomAllowed;
            if (cam != null)
            {
                cam.backgroundColor = theme.OutsideArena;
                cam.allowHDR = wantBloom;
                UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = wantBloom;
            }
            if (wantBloom) EnsureBloomVolume(theme);
            if (bloomVolume != null) bloomVolume.enabled = wantBloom;
            if (wantBloom != bloomOn) Debug.Log("[PainterIO] bloom " + (wantBloom ? "on (" + theme.CommandName + ")" : "off"));
            bloomOn = wantBloom;
        }

        private void EnsureBloomVolume(BiomeTheme theme)
        {
            if (bloomVolume == null)
            {
                var go = new GameObject("BiomeBloomVolume") { layer = 0 };
                go.transform.SetParent(transform, false);
                bloomProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                bloomProfile.name = "PIO BiomeBloom";
                bloomProfile.hideFlags = HideFlags.HideAndDontSave;
                bloom = bloomProfile.Add<Bloom>(true);
                Tonemapping tone = bloomProfile.Add<Tonemapping>(true);
                tone.mode.Override(TonemappingMode.None);
                bloomVolume = go.AddComponent<Volume>();
                bloomVolume.isGlobal = true;
                bloomVolume.priority = 100f;
                bloomVolume.weight = 1f;
                bloomVolume.sharedProfile = bloomProfile;
            }
            bloom.active = true;
            bloom.threshold.Override(Mathf.Max(1.1f, theme.BloomThreshold));
            bloom.intensity.Override(Mathf.Max(0f, theme.BloomIntensity));
            bloom.scatter.Override(Mathf.Clamp01(theme.BloomScatter));
        }

        /// <summary>The ground picture in use (null: the biome's procedural ground), for tests.</summary>
        public GroundPictures.Entry GroundPicture => groundEntry;

        /// <summary>Draws the picture of the Random choice for the coming round: another one of the folder than the last.</summary>
        private void RollGroundPicture()
        {
            groundRandom = GroundPictures.PickRandom(GroundPictures.Entries.Count, groundRandom, UnityEngine.Random.Range(0, 1 << 20));
            groundRollFrame = Time.frameCount;
        }

        /// <summary>
        /// Publishes the ground picture of the option for the current biome (_PIO_GroundTex, _PIO_GroundTexParams), or none.
        /// Called when the renderer is built, when the biome changes and when the option changes; the picture is loaded only
        /// when it changes and the previous one is unloaded. A missing file falls back to the procedural ground (logged once).
        /// </summary>
        private void ApplyGroundPicture()
        {
            if (groundRandom < 0) RollGroundPicture();
            GroundPictures.Entry entry = GroundPictures.Resolve(SaveData.GroundPicture, BiomeTheme.Current.Id, groundRandom);
            if (entry != groundEntry || (entry != null && groundTexture == null && !groundMissing))
            {
                Texture2D previous = groundTexture;
                groundEntry = entry;
                groundTexture = null;
                groundMissing = false;
                if (entry != null)
                {
                    groundTexture = Resources.Load<Texture2D>(GroundPictures.Folder + "/" + entry.File);
                    if (groundTexture == null)
                    {
                        groundMissing = true;
                        Debug.LogWarning("[PainterIO] ground picture Resources/" + GroundPictures.Folder + "/" + entry.File + " not found: procedural ground");
                    }
                    else
                    {
                        groundTexture.wrapMode = TextureWrapMode.Repeat;
                        groundTexture.filterMode = FilterMode.Trilinear;
                    }
                }
                if (previous != null && previous != groundTexture) Resources.UnloadAsset(previous);
            }
            if (groundTexture != null) Shader.SetGlobalTexture(IdGroundTex, groundTexture);
            Shader.SetGlobalVector(IdGroundTexParams, GroundPictures.ShaderParams(groundEntry, groundTexture));
        }

        private static Shader LoadComposite(BiomeTheme theme)
        {
            Shader s = theme != null ? theme.ResolveComposite() : null;
            return s != null ? s : LoadShader(CompositeShaderPath);
        }
        // Contract 12.1: the shipped DefaultVolumeProfile has Tonemapping None and Bloom intensity 0 (verified on the asset
        // by B1). At runtime the cameras render without post-processing; this logs if the default stack ever changes.
        private static void CheckVolumeProfile()
        {
            VolumeStack stack;
            try
            {
                VolumeManager vm = VolumeManager.instance;
                if (vm == null || !vm.isInitialized) return;
                stack = vm.stack;
            }
            catch (Exception e)
            {
                Debug.Log("[PainterIO] volume profile check skipped: " + e.Message);
                return;
            }
            if (stack == null) return;
            var tone = stack.GetComponent<Tonemapping>();
            if (tone != null && tone.mode.value != TonemappingMode.None)
            {
                Debug.LogWarning("[PainterIO] default volume profile: tonemapping " + tone.mode.value + " (contract 12.1 wants None)");
            }
            var bloom = stack.GetComponent<Bloom>();
            if (bloom != null && bloom.intensity.value > 0f)
            {
                Debug.LogWarning("[PainterIO] default volume profile: bloom intensity " + bloom.intensity.value + " (contract 12.1 wants 0)");
            }
        }

        private static Shader LoadShader(string path)
        {
            var s = Resources.Load<Shader>(path);
            if (s == null) throw new InvalidOperationException("Resources.Load<Shader>(\"" + path + "\") returned null");
            return s;
        }

        private static Vector4 ToVector(Color c)
        {
            return new Vector4(c.r, c.g, c.b, c.a);
        }

        private static void Guard(string part, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] LiquidRenderer " + part + " failed: " + e);
            }
        }

        /// <summary>Destroy in play mode, DestroyImmediate in edit mode (tests); null-safe.</summary>
        public static void SafeDestroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
