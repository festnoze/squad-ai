using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    /// <summary>
    /// The 3D Europe map of the Pays screen, rendered by its own camera into a texture (docs/europe/PROGRESSION.md).
    /// Extruded country meshes are tinted by campaign state: locked = dimmed slate, unlocked = map palette with a floating
    /// flag on a pole, won = the human's color with a gold medal. The selected country rises (LiftRiseSeconds, small
    /// overshoot, by a share of the view so the rise is as clear at every zoom; the lift is done in the vertex shader so
    /// its walls stretch up from the sea and turn gold toward a pale hot band under the top edge) and flashes pale gold,
    /// its contour gets a glowing golden ribbon (EuropeSelectionGlow) and it is framed by an easing camera; the previous one
    /// sinks back (LiftFallSeconds). A selected micro-state also gets a pulsing ring; newly unlocked flags rise in a short reveal.
    /// Every flag shares one cloth mesh, one pole mesh and one material: the cloth waves in the vertex shader
    /// (EuropeMap.shader) and each flag gets its texture and wave phase through a MaterialPropertyBlock, so nothing is
    /// rebuilt on the CPU per frame.
    /// Each time the Pays screen opens, an intro (PlayIntro) sweeps the camera from the widest zoom at a grazing IntroTilt
    /// down to the arrival framing at DefaultTilt; above the horizon of the curved map a sky quad (EuropeSky.shader) draws
    /// the atmosphere and the stars.
    /// </summary>
    public sealed class EuropeMapView : MonoBehaviour
    {
        private const float MapScale = 0.01f;
        private const float LandHeight = 0.52f;
        private const float CameraTiltFromVertical = 40f;   // designer, 2026-12-04 (35 before)
        /// <summary>The camera tilt when the map opens, in degrees from the vertical (0 = seen from straight above).</summary>
        public const float DefaultTilt = CameraTiltFromVertical;
        /// <summary>Range of the tilt the keyboard can set (PC): from the top view to a low, grazing view.</summary>
        public const float MinTilt = 0f, MaxTilt = 65f;
        /// <summary>
        /// Opening intro (PlayIntro, designer 2026-12-04): the camera starts at the widest zoom (MaxZoomOutSize) with this
        /// almost grazing tilt (beyond MaxTilt: only the intro goes there) and reaches the arrival pose (the framing of the
        /// selection, or of the revealed flags, at DefaultTilt) in IntroSeconds of unscaled time.
        /// </summary>
        public const float IntroTilt = 85f;
        public const float IntroSeconds = 1.5f;
        private const float CameraYaw = -8f;
        // A broad spherical cap keeps Europe recognisable while giving the horizon depth.
        private const float CurvatureRadius = 110f;
        /// <summary>
        /// Selection lift (map units): a share of the half height of the view that frames the country, so the rise reads
        /// as clearly for a large country seen from afar as for a small one seen close, within these two bounds.
        /// </summary>
        private const float LiftPerViewSize = 0.14f;
        private const float MinSelectedLift = 1.0f, MaxSelectedLift = 2.2f;
        /// <summary>Selection lift animation: rise (with a small overshoot) and fall times, in seconds.</summary>
        public const float LiftRiseSeconds = 0.65f;
        public const float LiftFallSeconds = 0.3f;
        /// <summary>Half width of the golden contour glow, as a fraction of the view's half height (constant on screen).</summary>
        private const float GlowWidthPerViewSize = 0.024f;
        /// <summary>Strength of the gold tint of the raised walls and outline of the selected country.</summary>
        private const float RimStrength = 1f;
        private static readonly Color RimColor = new Color(1f, 0.80f, 0.32f);
        /// <summary>The top face of a country flashes toward this color when it is selected, fading as it rises.</summary>
        private static readonly Color SelectFlashColor = new Color(1f, 0.97f, 0.86f);
        private const float SelectFlash = 0.6f;
        private const int MapLayer = 30;
        private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Wave = Shader.PropertyToID("_Wave");
        private static readonly int Phase = Shader.PropertyToID("_Phase");
        private static readonly int Cutout = Shader.PropertyToID("_Cutout");
        private static readonly int Lift = Shader.PropertyToID("_Lift");
        private static readonly int Rim = Shader.PropertyToID("_Rim");
        private static readonly int GlowWidth = Shader.PropertyToID("_Width");
        private static readonly int GlowIntensity = Shader.PropertyToID("_Intensity");

        /// <summary>Colors assigned to playable countries.</summary>
        private static readonly Color[] LandColors =
        {
            new Color32(53, 175, 160, 255), new Color32(229, 124, 101, 255),
            new Color32(232, 184, 90, 255), new Color32(84, 137, 199, 255),
            new Color32(140, 170, 98, 255)
        };
        public static readonly Color OceanBackground = new Color32(25, 70, 96, 255);
        /// <summary>Locked countries: light gray, with a brighter shade when selected.</summary>
        public static readonly Color LockedColor = new Color32(170, 179, 187, 255);
        public static readonly Color LockedSelectedColor = new Color32(208, 216, 222, 255);

        /// <summary>Focus framing: half height of the view around the selected country = extent * gain + margin...</summary>
        public const float FocusGain = 1.45f;
        public const float FocusMargin = 2.6f;
        /// <summary>...never closer than this (micro-states keep their region in view)...</summary>
        public const float MinFocusSize = 8.0f;
        /// <summary>...and reached with this exponential rate (1/s).</summary>
        public const float FocusRate = 6.0f;
        /// <summary>Half height of the view in close-up (SetCloseUp, EuropeShot's flag frames).</summary>
        public const float CloseUpSize = 4.5f;
        /// <summary>Countries whose footprint is below this (map units) are micro-states: pulsing ring, smaller flag.</summary>
        public const float SmallCountryExtent = 0.45f;
        /// <summary>Minimum and maximum longest side of the map render texture, in pixels.</summary>
        public const int DisplayMaxSide = 960;
        private const int DisplayResolutionLimit = 2560;

        /// <summary>Cloth height of a floating flag (map units; the width follows the texture's aspect).</summary>
        public const float FlagHeight = 0.86f;
        /// <summary>Pole height; each country gets 0.85x, 1x or 1.15x of it (from its code) so close flags stack.</summary>
        public const float PoleHeight = 1.65f;
        public const float MicroFlagScale = 0.6f;
        public const float SelectedFlagScale = 1.3f;
        // The pole and cloth lean together to keep the cloth's left edge attached to the pole.
        private const float FlagTilt = 20f;
        private const float FlagRoll = 4f;
        private const float FlagTopGap = 0.10f;
        public const float MedalSize = 1.15f;

        /// <summary>Reveal of a newly unlocked flag: rise time, and delay between two flags.</summary>
        public const float RevealRiseSeconds = 0.9f;
        public const float RevealStagger = 0.35f;
        /// <summary>Duration of the reveal of two flags (the usual case).</summary>
        public const float RevealSeconds = RevealRiseSeconds + RevealStagger;
        /// <summary>The camera keeps framing the revealed flags this long after the last one rose.</summary>
        public const float RevealHoldSeconds = 0.9f;
        /// <summary>RevealStart of a flag whose reveal waits for the end of the intro (re-timed by StartDeferredReveal).</summary>
        private const float RevealAfterIntro = 1e9f;

        /// <summary>The sky quad (EuropeSky.shader): its distance in front of the camera (inside farClipPlane) and its overscan.</summary>
        private const float SkyDistance = 220f;
        private const float SkyOverscan = 1.04f;
        /// <summary>Shader names of the sky quad and of the full screen backdrop (both include EuropeSkyCommon.hlsl).</summary>
        public const string SkyShaderName = "PainterIO/EuropeSky", BackdropShaderName = "PainterIO/EuropeSkyBackdrop";
        private static readonly int SkyGround = Shader.PropertyToID("_Ground");
        private static readonly int SkyOrigin = Shader.PropertyToID("_Origin");
        private static readonly int SkyCamPos = Shader.PropertyToID("_CamPos");
        private static readonly int SkyCamRight = Shader.PropertyToID("_CamRight");
        private static readonly int SkyCamUp = Shader.PropertyToID("_CamUp");
        private static readonly int SkyForward = Shader.PropertyToID("_Forward");
        private static readonly int SkyView = Shader.PropertyToID("_View");
        private static readonly int SkyPicture = Shader.PropertyToID("_Picture");
        private static readonly int SkyRadius = Shader.PropertyToID("_Radius");
        private static readonly int SkyOverscanId = Shader.PropertyToID("_Overscan");

        private sealed class Pin
        {
            public Transform Root;
            public EuropeFlagOrnaments Ornaments;
            public float RevealStart = -1f;
        }

        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<Texture2D> flags = new List<Texture2D>();
        private EuropeCatalog.Country[] entries;
        private Material material;
        private Camera mapCamera;
        private RenderTexture display;
        private MeshRenderer[] countries;
        private CountryProgress[] states;
        private int[] countryColors;
        private bool[] micro;
        private Pin[] pins;
        private MeshRenderer[] medals;
        private Transform flagRoot;
        private Mesh clothMesh, poleMesh, medalMesh;
        private Texture2D medalTexture;
        private Transform ring;
        private float[] liftNow, liftFrom, liftStart;   // per country: current lift, lift when its animation started, start time (-1 = idle)
        private Material glowMaterial;
        private MeshRenderer glow;
        private Mesh glowMesh;
        private int selected = -1;
        private float selectedLift = MinSelectedLift;   // lift of the selected country (LiftFor, set when the selection changes)
        private bool closeUp;
        private float revealFrameUntil = -1f;
        private float aspect = 1f;
        private Bounds overview;
        private Vector3 focusCenter, viewCenter;
        private float focusSize, viewSize;
        private float tilt = DefaultTilt;
        // Opening intro: start time (-1 = not playing), held on its first frame (probes), start pose, and the flags whose
        // reveal waits for its end.
        private float introStart = -1f;
        private bool introHeld;
        private Vector3 introFromCenter;
        private float introFromSize;
        private readonly List<int> deferredReveal = new List<int>();
        private Material skyMaterial;
        private MeshRenderer sky;
        // The full screen backdrop of the country screen (AttachBackdrop): its Image, the map picture's rect, its material.
        private UnityEngine.UI.Graphic backdrop;
        private RectTransform picture;
        private Material backdropMaterial;
        private bool backdropSky;
        private readonly Vector3[] corners = new Vector3[4];
        private float viewportPixels;   // screen pixels of the map viewport's height (SetAspect), 0 when unknown

        public RenderTexture Display => display;

        /// <summary>True while the opening intro (PlayIntro) moves the camera; FinishIntro or any gesture ends it.</summary>
        public bool IntroPlaying => introStart >= 0f;

        /// <summary>True while the intro is held on its first frame (HoldIntro, probes).</summary>
        public bool IntroHeld => introHeld;

        /// <summary>Half height of the orthographic view shown now (map units).</summary>
        public float ViewSize => viewSize;

        /// <summary>Half height the camera is heading for: the framing of the selection (or of a reveal, or a gesture zoom).</summary>
        public float TargetViewSize => focusSize;

        /// <summary>Centre of the view shown now, and the centre the camera is heading for (world).</summary>
        public Vector3 ViewCenter => viewCenter;
        public Vector3 TargetViewCenter => focusCenter;

        /// <summary>
        /// The widest view a pinch or the mouse wheel can reach (Zoom's limit), for the current aspect and the framing tilt
        /// (the arrival tilt during the intro). The intro starts there.
        /// </summary>
        public float MaxZoomOutSize => HalfHeight(overview, 1.10f, 1.0f);

        /// <summary>The sky behind the map (EuropeSky.shader), null when the shader is missing.</summary>
        public Renderer Sky => sky;

        /// <summary>True when part of the view looks above the horizon, so the sky quad is drawn (enabled).</summary>
        public bool SkyVisible => sky != null && sky.enabled;

        /// <summary>
        /// True when the attached full screen backdrop shows the sky (its Image has the EuropeSkyBackdrop material): part
        /// of the screen around the map, extended along the same camera rays, looks above the horizon.
        /// </summary>
        public bool BackdropSkyVisible => backdropSky;

        /// <summary>Width / height of the render texture (follows the screen's map viewport).</summary>
        public float Aspect => aspect;

        /// <summary>Floating flags currently shown (unlocked, not won countries).</summary>
        public int ActiveFlagCount => CountActive(pins);

        /// <summary>Medals currently shown (won countries).</summary>
        public int ActiveMedalCount
        {
            get
            {
                int n = 0;
                foreach (MeshRenderer m in medals) if (m != null && m.gameObject.activeSelf) n++;
                return n;
            }
        }

        /// <summary>True while a newly unlocked flag is still rising.</summary>
        public bool IsRevealing
        {
            get
            {
                foreach (Pin pin in pins) if (pin != null && pin.RevealStart >= 0f) return true;
                return false;
            }
        }

        /// <summary>True when the country of this list index shows a floating flag.</summary>
        public bool HasFlag(int index) => pins[index] != null && pins[index].Root.gameObject.activeSelf;

        public static EuropeMapView Create(Transform parent, EuropeCatalog.Country[] entries)
        {
            var go = new GameObject("Europe 3D");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0, 1000, 0);
            var view = go.AddComponent<EuropeMapView>();
            try
            {
                view.Build(entries);
                return view;
            }
            catch
            {
                Destroy(go);
                throw;
            }
        }

        private void Build(EuropeCatalog.Country[] list)
        {
            entries = list;
            countryColors = AssignCountryColors(list, EuropeProgress.Graph);
            var shader = Resources.Load<Shader>("Shaders/EuropeMap");
            if (shader == null) throw new System.InvalidOperationException("EuropeMap shader introuvable.");
            material = new Material(shader);
            countries = new MeshRenderer[entries.Length];
            states = new CountryProgress[entries.Length];
            micro = new bool[entries.Length];
            pins = new Pin[entries.Length];
            medals = new MeshRenderer[entries.Length];
            liftNow = new float[entries.Length];
            liftFrom = new float[entries.Length];
            liftStart = new float[entries.Length];
            for (int i = 0; i < entries.Length; i++) liftStart[i] = -1f;
            var bounds = new Bounds();
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                flags.Add(null);
                states[i] = CountryProgress.Locked;   // until ApplyStates
                countries[i] = AddMesh(transform, entry.code + " " + entry.name, BuildLand(entry));
                Vector3 footprint = countries[i].bounds.size;
                micro[i] = Mathf.Max(footprint.x, footprint.z) < SmallCountryExtent;
                if (i == 0) bounds = countries[i].bounds;
                else bounds.Encapsulate(countries[i].bounds);
            }

            mapCamera = new GameObject("Europe camera").AddComponent<Camera>();
            mapCamera.transform.SetParent(transform, false);
            mapCamera.transform.rotation = CameraRotation(tilt);
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = OceanBackground;
            mapCamera.orthographic = true;
            mapCamera.cullingMask = 1 << MapLayer;
            mapCamera.allowHDR = false;
            mapCamera.allowMSAA = false;
            mapCamera.nearClipPlane = 1;
            mapCamera.farClipPlane = 230;
            overview = bounds;
            BuildOcean(bounds);
            SetAspect(1f);

            flagRoot = new GameObject("Flags").transform;
            flagRoot.SetParent(transform, false);
            BuildSharedMeshes();
            BuildRing();
            BuildGlowRenderer();
            BuildSky();
            for (int i = 0; i < entries.Length; i++) RefreshCountry(i);
            focusCenter = viewCenter = overview.center;
            focusSize = viewSize = HalfHeight(overview, 1.10f, 1.0f);
            ApplyView();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Campaign state.

        /// <summary>
        /// Shows the campaign: one state per list index, and the human's color for the won countries. Flags and medals are
        /// created on first need and then only shown or hidden.
        /// </summary>
        public void ApplyStates(CountryProgress[] newStates, Color humanColor)
        {
            for (int i = 0; i < entries.Length && i < newStates.Length; i++) states[i] = newStates[i];
            for (int i = 0; i < entries.Length; i++) RefreshCountry(i);
        }

        /// <summary>The flags of these list indices rise one after the other (RevealStagger apart), their land flashing.</summary>
        /// <remarks>
        /// The camera frames all of them (and the selection) until RevealHoldSeconds after the last one rose. During the
        /// opening intro the flags stay hidden and only start rising when it ends (StartDeferredReveal); the intro then
        /// lands on that framing.
        /// </remarks>
        public void PlayReveal(IReadOnlyList<int> indices)
        {
            float now = Time.unscaledTime;
            bool defer = IntroPlaying;
            int k = 0;
            Bounds frame = default;
            foreach (int i in indices)
            {
                if (i < 0 || i >= entries.Length || states[i] != CountryProgress.Unlocked) continue;
                Pin pin = GetPin(i);
                pin.RevealStart = defer ? RevealAfterIntro : now + k * RevealStagger;
                pin.Root.localScale = Vector3.zero;
                if (defer) deferredReveal.Add(i);
                Bounds bounds = LandBounds(i);
                if (k == 0) frame = bounds;
                else frame.Encapsulate(bounds);
                k++;
            }
            if (k == 0) return;
            if (selected >= 0) frame.Encapsulate(LandBounds(selected));
            revealFrameUntil = defer ? RevealAfterIntro : now + (k - 1) * RevealStagger + RevealRiseSeconds + RevealHoldSeconds;
            float full = HalfHeight(overview, 1.10f, 1.0f);
            focusSize = Mathf.Clamp(HalfHeight(frame, 1.15f, FocusMargin + PoleHeight * 0.5f), MinFocusSize, full);
            focusCenter = new Vector3(frame.center.x, SurfaceHeight(frame.center.x - transform.position.x, frame.center.z - transform.position.z) + transform.position.y + LandHeight + PoleHeight * 0.4f, frame.center.z);
        }

        /// <summary>World bounds of a country's land, without the selection lift.</summary>
        private Bounds LandBounds(int index)
        {
            Bounds bounds = countries[index].bounds;
            bounds.center -= countries[index].transform.position - transform.position;
            return bounds;
        }

        /// <summary>Close framing of the selected country's flag (EuropeShot frames); false goes back to the region view.</summary>
        public void SetCloseUp(bool on)
        {
            FinishIntro();
            closeUp = on;
            if (selected >= 0) Focus(selected);
        }

        private Color ColorFor(int i)
        {
            bool isSelected = i == selected;
            if (states[i] == CountryProgress.Locked) return isSelected ? LockedSelectedColor : LockedColor;
            Color color = LandColors[countryColors[i]];
            return isSelected ? Color.Lerp(color, Color.white, 0.2f) : color;
        }

        private static int[] AssignCountryColors(EuropeCatalog.Country[] list, EuropeGraph graph)
        {
            var indices = new Dictionary<string, int>(System.StringComparer.Ordinal);
            for (int i = 0; i < list.Length; i++) indices[list[i].code] = i;
            var neighbors = new List<int>[list.Length];
            var colors = new int[list.Length];
            for (int i = 0; i < list.Length; i++)
            {
                colors[i] = -1;
                neighbors[i] = new List<int>();
                if (!graph.Contains(list[i].code)) continue;
                foreach (var neighbor in graph.Neighbors(list[i].code))
                    if (indices.TryGetValue(neighbor.Code, out int index)) neighbors[i].Add(index);
            }
            if (!ColorCountries(colors, neighbors, 0))
                throw new System.InvalidOperationException("Unable to color the Europe map with the available palette.");
            return colors;
        }

        private static bool ColorCountries(int[] colors, List<int>[] neighbors, int colored)
        {
            if (colored == colors.Length) return true;
            int chosen = -1, bestSaturation = -1, bestDegree = -1, chosenMask = 0;
            for (int i = 0; i < colors.Length; i++)
            {
                if (colors[i] >= 0) continue;
                int mask = 0;
                foreach (int neighbor in neighbors[i])
                    if (colors[neighbor] >= 0) mask |= 1 << colors[neighbor];
                int saturation = 0;
                for (int c = 0; c < LandColors.Length; c++)
                    if ((mask & (1 << c)) != 0) saturation++;
                if (saturation < bestSaturation || (saturation == bestSaturation && neighbors[i].Count <= bestDegree)) continue;
                chosen = i;
                chosenMask = mask;
                bestSaturation = saturation;
                bestDegree = neighbors[i].Count;
            }
            for (int c = 0; c < LandColors.Length; c++)
            {
                if ((chosenMask & (1 << c)) != 0) continue;
                colors[chosen] = c;
                if (ColorCountries(colors, neighbors, colored + 1)) return true;
            }
            colors[chosen] = -1;
            return false;
        }

        private void RefreshCountry(int i)
        {
            // The lift is applied in the vertex shader (the walls stretch up from the sea), never by moving the mesh.
            Vector3 lift = Vector3.up * liftNow[i];
            countries[i].transform.localPosition = Vector3.zero;
            TintMesh(countries[i], ColorFor(i));
            ApplyLift(i);

            if (states[i] != CountryProgress.Locked)
            {
                Pin pin = GetPin(i);
                pin.Ornaments.SetConquered(states[i] == CountryProgress.Won);
                pin.Root.gameObject.SetActive(true);
                pin.Root.localPosition = Position(entries[i].label, LandHeight) + lift;
                Vector3 p = pin.Root.localPosition;
                pin.Root.localRotation = Quaternion.FromToRotation(Vector3.up,
                    new Vector3(p.x / CurvatureRadius, 1f, p.z / CurvatureRadius).normalized);
                if (pin.RevealStart < 0f) pin.Root.localScale = Vector3.one * FlagScale(i);
            }
            else if (pins[i] != null)
            {
                pins[i].RevealStart = -1f;
                pins[i].Root.gameObject.SetActive(false);
            }

            if (medals[i] != null) medals[i].gameObject.SetActive(false);
        }

        private float FlagScale(int i) => (micro[i] ? MicroFlagScale : 1f) * (i == selected ? SelectedFlagScale : 1f);

        // ------------------------------------------------------------------------------------------------------------
        // Selection and camera.

        public Texture2D Select(int index, EuropeCatalog.Country entry)
        {
            int previous = selected;
            selected = index;
            if (previous >= 0 && previous != index)
            {
                StartLift(previous);
                RefreshCountry(previous);
            }
            if (previous != index)
            {
                selectedLift = LiftFor(index);
                StartLift(index);
                BuildSelectionGlow(index);
            }
            RefreshCountry(index);
            Focus(index);
            ring.gameObject.SetActive(micro[index]);
            ring.localPosition = Position(entry.label, LandHeight + liftNow[index] + 0.04f);
            return FlagTexture(index);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Selection lift and golden contour.

        /// <summary>
        /// The lift of a country when selected: LiftPerViewSize of the half height of the view that frames it (Focus),
        /// between MinSelectedLift and MaxSelectedLift.
        /// </summary>
        private float LiftFor(int index)
        {
            float full = HalfHeight(overview, 1.10f, 1.0f);
            float size = Mathf.Clamp(HalfHeight(LandBounds(index), FocusGain, FocusMargin), MinFocusSize, full);
            return Mathf.Clamp(size * LiftPerViewSize, MinSelectedLift, MaxSelectedLift);
        }

        /// <summary>Starts the country's lift animation toward its target (selectedLift when selected, else 0).</summary>
        private void StartLift(int i)
        {
            liftFrom[i] = liftNow[i];
            liftStart[i] = Time.unscaledTime;
        }

        /// <summary>
        /// Advances the running lift animations (rise with a small overshoot, plain ease-out fall). A rising country also
        /// flashes pale gold, fading as it rises (unless its flag reveal is tinting it).
        /// </summary>
        private void AnimateLift()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < liftStart.Length; i++)
            {
                if (liftStart[i] < 0f) continue;
                bool rising = i == selected;
                bool flashing = rising && (pins[i] == null || pins[i].RevealStart < 0f);
                float target = rising ? selectedLift : 0f;
                float t = (now - liftStart[i]) / (rising ? LiftRiseSeconds : LiftFallSeconds);
                if (t >= 1f)
                {
                    liftNow[i] = target;
                    liftStart[i] = -1f;
                    if (flashing) TintMesh(countries[i], ColorFor(i));
                }
                else
                {
                    float u = Mathf.Max(0f, t);
                    float e = rising ? EaseOutBack(u) : 1f - Mathf.Pow(1f - u, 3f);
                    liftNow[i] = Mathf.LerpUnclamped(liftFrom[i], target, e);
                    if (flashing) TintMesh(countries[i], Color.Lerp(ColorFor(i), SelectFlashColor, SelectFlash * (1f - u) * (1f - u)));
                }
                ApplyLift(i);
                if (pins[i] != null && pins[i].Root.gameObject.activeSelf)
                    pins[i].Root.localPosition = Position(entries[i].label, LandHeight) + Vector3.up * liftNow[i];
                if (i == selected && ring.gameObject.activeSelf)
                    ring.localPosition = Position(entries[i].label, LandHeight + liftNow[i] + 0.04f);
            }
        }

        /// <summary>Pushes the country's lift to its shader, with the gold rim of the walls fading in as it rises.</summary>
        private void ApplyLift(int i)
        {
            var properties = new MaterialPropertyBlock();
            countries[i].GetPropertyBlock(properties);
            properties.SetFloat(Lift, liftNow[i]);
            float rim = i == selected ? RimStrength * Mathf.Clamp01(liftNow[i] / selectedLift) : 0f;
            properties.SetColor(Rim, new Color(RimColor.r, RimColor.g, RimColor.b, rim));
            countries[i].SetPropertyBlock(properties);
        }

        /// <summary>Follows the selected country's lift with the glow; constant on-screen width and a soft shimmer.</summary>
        private void UpdateGlow()
        {
            if (glow == null) return;
            bool show = selected >= 0 && glowMesh != null;
            if (glow.gameObject.activeSelf != show) glow.gameObject.SetActive(show);
            if (!show) return;
            glow.transform.localPosition = Vector3.up * liftNow[selected];
            float progress = Mathf.Clamp01(liftNow[selected] / selectedLift);
            float shimmer = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 3.2f);
            glowMaterial.SetFloat(GlowWidth, viewSize * GlowWidthPerViewSize);
            glowMaterial.SetFloat(GlowIntensity, progress * shimmer);
        }

        private void BuildGlowRenderer()
        {
            var shader = Resources.Load<Shader>("Shaders/EuropeSelectionGlow");
            if (shader == null) return;   // no glow rather than a broken map
            glowMaterial = new Material(shader) { name = "Selection glow" };
            var go = new GameObject("Selection glow") { layer = MapLayer };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            glow = go.AddComponent<MeshRenderer>();
            glow.sharedMaterial = glowMaterial;
            glow.shadowCastingMode = ShadowCastingMode.Off;
            glow.receiveShadows = false;
            glow.lightProbeUsage = LightProbeUsage.Off;
            go.SetActive(false);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sky: atmosphere and stars above the horizon of the curved map.

        /// <summary>
        /// A quad child of the camera, filling its view behind everything (EuropeSky.shader, queue Background, no depth
        /// write). Each fragment is one camera ray (EuropeSkyCommon.hlsl): rays that meet the curved sea get the clear color
        /// (OceanBackground), rays that pass above it get the atmosphere (by their clearance above the limb) and the stars.
        /// </summary>
        private void BuildSky()
        {
            var shader = Resources.Load<Shader>("Shaders/EuropeSky");
            if (shader == null) return;   // the clear color above the horizon rather than a broken map
            skyMaterial = new Material(shader) { name = "Europe sky" };
            skyMaterial.SetColor(SkyGround, OceanBackground);
            skyMaterial.SetFloat(SkyRadius, CurvatureRadius);
            skyMaterial.SetFloat(SkyOverscanId, SkyOverscan);
            var mesh = new Mesh { name = "Sky quad" };
            mesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            meshes.Add(mesh);
            var go = new GameObject("Sky") { layer = MapLayer };
            go.transform.SetParent(mapCamera.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, SkyDistance);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            sky = go.AddComponent<MeshRenderer>();
            sky.sharedMaterial = skyMaterial;
            sky.shadowCastingMode = ShadowCastingMode.Off;
            sky.receiveShadows = false;
            sky.lightProbeUsage = LightProbeUsage.Off;
            sky.enabled = false;
        }

        /// <summary>
        /// The country screen's full screen backdrop (its flat ocean colored Image) and the map picture's rect: while part
        /// of the screen, extended along the same camera rays, looks above the horizon, the Image gets the
        /// EuropeSkyBackdrop material and continues the map's sky around the viewport; otherwise its material is reset to
        /// the default UI material, the flat color of before.
        /// </summary>
        public void AttachBackdrop(UnityEngine.UI.Graphic image, RectTransform mapPicture)
        {
            if (backdrop != null && backdropSky) backdrop.material = null;
            backdrop = image;
            picture = mapPicture;
            backdropSky = false;
            if (backdropMaterial == null)
            {
                var shader = Resources.Load<Shader>("Shaders/EuropeSkyBackdrop");
                if (shader != null)
                {
                    backdropMaterial = new Material(shader) { name = "Europe sky backdrop" };
                    backdropMaterial.SetColor(SkyGround, OceanBackground);
                    backdropMaterial.SetFloat(SkyRadius, CurvatureRadius);
                    backdropMaterial.SetFloat(SkyOverscanId, 1f);
                }
            }
            UpdateSky();
        }

        /// <summary>
        /// Fits the sky quad to the view, switches the sky of the quad and of the backdrop on or off, and feeds their
        /// shaders the same values (ApplyView, so in the frame the camera moves). A sky is drawn only when a corner of its
        /// area looks above the horizon: the rays that meet the sea form a convex region of the view plane, so with the
        /// four corners on the sea the whole area is, and the map and the screen render exactly as without a sky.
        /// </summary>
        private void UpdateSky()
        {
            if (sky == null) return;
            bool visible = SkyInPicture(-1f, -1f, 1f, 1f);
            if (sky.enabled != visible) sky.enabled = visible;
            bool behind = false;
            if (backdrop != null && backdropMaterial != null && BackdropArea(out Vector4 viewport, out Vector2 min, out Vector2 max))
            {
                behind = SkyInPicture(min.x, min.y, max.x, max.y);
                if (behind) backdropMaterial.SetVector(SkyPicture, viewport);
            }
            if (backdrop != null && behind != backdropSky) backdrop.material = behind ? backdropMaterial : null;
            backdropSky = behind;
            if (visible)
            {
                sky.transform.localScale = new Vector3(2f * viewSize * aspect * SkyOverscan, 2f * viewSize * SkyOverscan, 1f);
                FeedSky(skyMaterial);
            }
            if (behind) FeedSky(backdropMaterial);
        }

        /// <summary>The camera values both sky shaders read (EuropeSkyCommon.hlsl): the same for the quad and the backdrop.</summary>
        private void FeedSky(Material target)
        {
            Transform cam = mapCamera.transform;
            float pixels = viewportPixels > 0f ? viewportPixels * 0.5f : (display != null ? display.height * 0.25f : 500f);
            target.SetVector(SkyOrigin, transform.position);
            target.SetVector(SkyCamPos, cam.position);
            target.SetVector(SkyCamRight, cam.right);
            target.SetVector(SkyCamUp, cam.up);
            target.SetVector(SkyForward, cam.forward);
            target.SetVector(SkyView, new Vector4(viewSize * aspect, viewSize, pixels, tilt));
        }

        /// <summary>True when a corner of this area of the picture (picture coordinates, -1..1 across the view) looks above the horizon.</summary>
        private bool SkyInPicture(float xMin, float yMin, float xMax, float yMax)
        {
            Transform cam = mapCamera.transform;
            Vector3 forward = cam.forward;
            Vector3 origin = cam.position - transform.position;
            Vector3 right = cam.right * (viewSize * aspect);
            Vector3 up = cam.up * viewSize;
            return !(RayMeetsSea(origin + right * xMin + up * yMin, forward) && RayMeetsSea(origin + right * xMax + up * yMin, forward)
                     && RayMeetsSea(origin + right * xMin + up * yMax, forward) && RayMeetsSea(origin + right * xMax + up * yMax, forward));
        }

        /// <summary>
        /// The map viewport in the root canvas space (centre, half size: what the backdrop shader's vertices are measured
        /// in) and the backdrop's extent in picture coordinates. False while the layout is not there yet.
        /// </summary>
        private bool BackdropArea(out Vector4 viewport, out Vector2 min, out Vector2 max)
        {
            viewport = default;
            min = max = default;
            Canvas canvas = backdrop.canvas;
            if (canvas == null || picture == null) return false;
            Transform space = canvas.rootCanvas.transform;
            picture.GetWorldCorners(corners);
            Vector2 a = space.InverseTransformPoint(corners[0]), b = space.InverseTransformPoint(corners[2]);
            Vector2 centre = (a + b) * 0.5f, half = (b - a) * 0.5f;
            if (Mathf.Abs(half.x) < 0.001f || Mathf.Abs(half.y) < 0.001f) return false;
            backdrop.rectTransform.GetWorldCorners(corners);
            Vector2 c = space.InverseTransformPoint(corners[0]), d = space.InverseTransformPoint(corners[2]);
            min = new Vector2((c.x - centre.x) / half.x, (c.y - centre.y) / half.y);
            max = new Vector2((d.x - centre.x) / half.x, (d.y - centre.y) / half.y);
            viewport = new Vector4(centre.x, centre.y, half.x, half.y);
            return true;
        }

        /// <summary>
        /// True when the line through this point (relative to the view's origin) along the direction meets the curved sea
        /// (SurfaceHeight): its lowest clearance above the surface, c - b^2 / 4a as in Hit, is not positive.
        /// </summary>
        private static bool RayMeetsSea(Vector3 origin, Vector3 direction)
        {
            float a = (direction.x * direction.x + direction.z * direction.z) / (2f * CurvatureRadius);
            if (a < 0.000001f) return true;   // a vertical line always meets it
            float b = direction.y + (origin.x * direction.x + origin.z * direction.z) / CurvatureRadius;
            float c = origin.y + (origin.x * origin.x + origin.z * origin.z) / (2f * CurvatureRadius);
            return b * b - 4f * a * c >= 0f;
        }

        /// <summary>
        /// The glow ribbon along every outer ring of the country, on its top face: three vertices per contour point (inner
        /// halo edge, contour, outer halo edge), all at the point itself, with the mitered outward direction as NORMAL and the
        /// side (-1, 0, +1) in uv.x; EuropeSelectionGlow pushes them apart by _Width.
        /// </summary>
        private void BuildSelectionGlow(int index)
        {
            if (glow == null) return;
            if (glowMesh != null) Destroy(glowMesh);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            var points = new List<Vector2>();
            foreach (var part in entries[index].parts)
            {
                points.Clear();
                foreach (var p in part.outer)
                {
                    var q = new Vector2(p.x * MapScale, p.y * MapScale);
                    if (points.Count == 0 || (q - points[points.Count - 1]).sqrMagnitude > 1e-10f) points.Add(q);
                }
                if (points.Count > 1 && (points[0] - points[points.Count - 1]).sqrMagnitude <= 1e-10f) points.RemoveAt(points.Count - 1);
                int n = points.Count;
                if (n < 3) continue;
                int first = vertices.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector2 prev = points[(i + n - 1) % n], here = points[i], next = points[(i + 1) % n];
                    Vector2 e0 = (here - prev).normalized, e1 = (next - here).normalized;
                    Vector2 n0 = new Vector2(e0.y, -e0.x), n1 = new Vector2(e1.y, -e1.x);
                    Vector2 m = n0 + n1;
                    m = m.sqrMagnitude < 1e-6f ? n0 : m.normalized;
                    float miter = 1f / Mathf.Max(Vector2.Dot(m, n0), 0.7f);   // capped at 1.4x: a wide halo must not spike on sharp corners
                    var normal = new Vector3(m.x * miter, 0f, m.y * miter);
                    var center = new Vector3(here.x, SurfaceHeight(here.x, here.y) + LandHeight + 0.006f, here.y);
                    for (int s = -1; s <= 1; s++)
                    {
                        vertices.Add(center);
                        normals.Add(normal);
                        uvs.Add(new Vector2(s, 0f));
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    int a = first + i * 3, b = first + ((i + 1) % n) * 3;
                    Quad(indices, a, b, b + 1, a + 1);
                    Quad(indices, a + 1, b + 1, b + 2, a + 2);
                }
            }
            glowMesh = new Mesh { name = "Selection glow " + entries[index].code, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            glowMesh.SetVertices(vertices);
            glowMesh.SetNormals(normals);
            glowMesh.SetUVs(0, uvs);
            glowMesh.SetTriangles(indices, 0);
            Bounds b0 = glowMesh.bounds;
            b0.Expand(new Vector3(2f, MaxSelectedLift * 2.4f, 2f));   // the shader widens the ribbon and the transform lifts it
            glowMesh.bounds = b0;
            glow.GetComponent<MeshFilter>().sharedMesh = glowMesh;
        }

        private Texture2D FlagTexture(int index)
        {
            if (flags[index] == null) flags[index] = Resources.Load<Texture2D>("EuropeFlags/" + entries[index].code);
            return flags[index];
        }

        /// <summary>
        /// Matches the render texture to the screen's map viewport (width / height). Returns true when the texture was
        /// replaced (the caller re-binds Display).
        /// </summary>
        public bool SetAspect(float widthOverHeight, float viewportWidth = 0f, float viewportHeight = 0f)
        {
            widthOverHeight = Mathf.Clamp(widthOverHeight, 0.4f, 2.5f);
            if (viewportHeight > 0f) viewportPixels = viewportHeight;   // the stars' size on screen (FeedSky)
            // Supersampling smooths the cloth and its moving edges, even at the default window size.
            int limit = Mathf.Min(DisplayResolutionLimit, SystemInfo.maxTextureSize);
            int longestSide = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(viewportWidth, viewportHeight) * 2f / 64f) * 64,
                Mathf.Min(DisplayMaxSide, limit), limit);
            int width = widthOverHeight >= 1f ? longestSide : Mathf.RoundToInt(longestSide * widthOverHeight);
            int height = widthOverHeight >= 1f ? Mathf.RoundToInt(longestSide / widthOverHeight) : longestSide;
            if (display != null && display.width == width && display.height == height
                && Mathf.Abs(widthOverHeight - aspect) < 0.0001f) return false;
            aspect = widthOverHeight;
            RenderTexture old = display;
            display = new RenderTexture(width, height, 24) { name = "Europe map", antiAliasing = 1 };
            mapCamera.targetTexture = display;
            mapCamera.aspect = aspect;
            if (old != null)
            {
                old.Release();
                Destroy(old);
            }
            focusSize = Mathf.Min(focusSize, HalfHeight(overview, 1.10f, 1.0f));
            return true;
        }

        /// <summary>
        /// Half height of the orthographic view that frames the bounds, for the current aspect and the framing tilt: the
        /// camera's tilt, or during the intro the arrival tilt, so every framing computed meanwhile is the arrival one.
        /// </summary>
        private float HalfHeight(Bounds bounds, float gain, float margin)
        {
            Quaternion rotation = CameraRotation(IntroPlaying ? DefaultTilt : tilt);
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Vector3 half = bounds.extents;
            Vector3 xz = new Vector3(half.x, 0, half.z);
            float horizontal = Vector3.Dot(xz, new Vector3(Mathf.Abs(right.x), 0, Mathf.Abs(right.z)));
            float vertical = Vector3.Dot(xz, new Vector3(Mathf.Abs(up.x), 0, Mathf.Abs(up.z)));
            return Mathf.Max(horizontal / aspect, vertical) * gain + margin;
        }

        /// <summary>Frames the selected country and its region (or its flag in close-up); the view eases there.</summary>
        private void Focus(int index)
        {
            if (closeUp)
            {
                revealFrameUntil = -1f;
                float pole = PoleHeight * PoleFactor(entries[index].code) * FlagScale(index);
                focusSize = CloseUpSize;
                focusCenter = transform.position + Position(entries[index].label, LandHeight + selectedLift + pole * 0.8f);
                return;
            }
            revealFrameUntil = -1f;
            Bounds bounds = LandBounds(index);
            float full = HalfHeight(overview, 1.10f, 1.0f);
            focusSize = Mathf.Clamp(HalfHeight(bounds, FocusGain, FocusMargin), MinFocusSize, full);
            focusCenter = new Vector3(bounds.center.x, transform.position.y + SurfaceHeight(bounds.center.x - transform.position.x, bounds.center.z - transform.position.z) + LandHeight, bounds.center.z);
        }

        /// <summary>Jumps to the overview of the whole map; the next Select eases from there.</summary>
        public void ShowOverview()
        {
            viewCenter = overview.center;
            viewSize = HalfHeight(overview, 1.10f, 1.0f);
            ApplyView();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Opening intro.

        /// <summary>
        /// Starts the opening intro (EuropeScreen.OnShow, before Select and PlayReveal): the view jumps to the overview at
        /// the widest zoom (MaxZoomOutSize) with IntroTilt, then one eased parameter (smoothstep over IntroSeconds,
        /// unscaled) brings the centre, the zoom (interpolated on its logarithm) and the tilt together to the target the
        /// next Select / PlayReveal sets, at DefaultTilt, reached exactly. Framings computed meanwhile use DefaultTilt.
        /// </summary>
        public void PlayIntro()
        {
            FinishIntro();   // a previous intro still running (and its deferred reveal) ends first
            introStart = Time.unscaledTime;
            introHeld = false;
            introFromCenter = overview.center;
            introFromSize = HalfHeight(overview, 1.10f, 1.0f);
            focusCenter = viewCenter = introFromCenter;
            focusSize = viewSize = introFromSize;
            revealFrameUntil = -1f;
            tilt = IntroTilt;
            mapCamera.transform.rotation = CameraRotation(tilt);
            ApplyView();
        }

        /// <summary>
        /// Ends the intro at once: the arrival pose (the current target, DefaultTilt) is shown, and the flags waiting for
        /// the intro start rising. Nothing when no intro plays. Every gesture calls it before acting.
        /// </summary>
        public void FinishIntro()
        {
            if (!IntroPlaying) return;
            introStart = -1f;
            introHeld = false;
            tilt = DefaultTilt;
            mapCamera.transform.rotation = CameraRotation(tilt);
            viewCenter = focusCenter;
            viewSize = focusSize;
            ApplyView();
            StartDeferredReveal(Time.unscaledTime);
        }

        /// <summary>Holds the intro on its first frame while true (probes take the start pose); false lets it play from there.</summary>
        public void HoldIntro(bool hold)
        {
            if (!IntroPlaying) return;
            introHeld = hold;
            introStart = Time.unscaledTime;
        }

        /// <summary>Advances the intro (LateUpdate); ends it on the exact target pose.</summary>
        private void AnimateIntro()
        {
            float now = Time.unscaledTime;
            if (introHeld) introStart = now;
            float t = (now - introStart) / IntroSeconds;
            if (t >= 1f)
            {
                FinishIntro();
                return;
            }
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            tilt = Mathf.Lerp(IntroTilt, DefaultTilt, e);
            mapCamera.transform.rotation = CameraRotation(tilt);
            viewCenter = Vector3.Lerp(introFromCenter, focusCenter, e);
            viewSize = Mathf.Exp(Mathf.Lerp(Mathf.Log(introFromSize), Mathf.Log(focusSize), e));
            ApplyView();
        }

        /// <summary>The flags held back by PlayReveal during the intro rise from now, RevealStagger apart, framed as usual.</summary>
        private void StartDeferredReveal(float now)
        {
            int k = 0;
            foreach (int i in deferredReveal)
            {
                Pin pin = pins[i];
                if (pin == null || pin.RevealStart < RevealAfterIntro) continue;   // shown or hidden meanwhile
                pin.RevealStart = now + k * RevealStagger;
                k++;
            }
            deferredReveal.Clear();
            // With no flag left to raise, the framing expires at once (LateUpdate goes back to the selection).
            if (revealFrameUntil >= RevealAfterIntro)
                revealFrameUntil = k > 0 ? now + (k - 1) * RevealStagger + RevealRiseSeconds + RevealHoldSeconds : now;
        }

        /// <summary>Move the map with a pointer delta measured as a fraction of the viewport.</summary>
        public void Pan(Vector2 deltaViewport)
        {
            FinishIntro();
            revealFrameUntil = -1f;
            Vector3 right = mapCamera.transform.right;
            Vector3 up = mapCamera.transform.up;
            right.y = 0f;
            up.y = 0f;
            right.Normalize();
            up.Normalize();
            Vector3 offset = -right * (deltaViewport.x * 2f * viewSize * aspect)
                             -up * (deltaViewport.y * 2f * viewSize);
            focusCenter += offset;
            focusCenter.x = Mathf.Clamp(focusCenter.x, overview.min.x, overview.max.x);
            focusCenter.z = Mathf.Clamp(focusCenter.z, overview.min.z, overview.max.z);
            focusCenter.y = transform.position.y + SurfaceHeight(focusCenter.x - transform.position.x, focusCenter.z - transform.position.z) + LandHeight;
        }

        /// <summary>Zoom by logarithmic steps; positive values move closer.</summary>
        public void Zoom(float steps)
        {
            FinishIntro();
            revealFrameUntil = -1f;
            float full = HalfHeight(overview, 1.10f, 1.0f);
            focusSize = Mathf.Clamp(focusSize * Mathf.Exp(-steps * 0.16f), CloseUpSize, full);
        }

        /// <summary>
        /// The camera tilt in degrees from the vertical (0 = top view), between MinTilt and MaxTilt (from IntroTilt down to
        /// DefaultTilt while the intro plays).
        /// </summary>
        public float Tilt => tilt;

        /// <summary>Tilts the camera by some degrees (positive: lower, toward the horizon); the view keeps its centre and size.</summary>
        public void TiltBy(float degrees)
        {
            if (float.IsNaN(degrees) || degrees == 0f) return;
            FinishIntro();
            tilt = Mathf.Clamp(tilt + degrees, MinTilt, MaxTilt);
            mapCamera.transform.rotation = CameraRotation(tilt);
            ApplyView();
        }

        private static Quaternion CameraRotation(float degreesFromVertical) => Quaternion.Euler(90f - degreesFromVertical, CameraYaw, 0);

        private void ApplyView()
        {
            mapCamera.orthographicSize = viewSize;
            mapCamera.transform.position = viewCenter - mapCamera.transform.forward * 95;
            UpdateSky();
        }

        private void LateUpdate()
        {
            if (IntroPlaying) AnimateIntro();
            else
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                float k = 1f - Mathf.Exp(-FocusRate * dt);
                viewCenter = Vector3.Lerp(viewCenter, focusCenter, k);
                viewSize = Mathf.Lerp(viewSize, focusSize, k);
                ApplyView();
            }
            if (ring.gameObject.activeSelf)
            {
                float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 5f);
                float size = 0.11f * viewSize * pulse;
                ring.localScale = new Vector3(size, 1, size);
            }
            AnimateReveal();
            AnimateLift();
            UpdateGlow();
            if (revealFrameUntil > 0f && Time.unscaledTime > revealFrameUntil && selected >= 0) Focus(selected);
        }

        private void AnimateReveal()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < pins.Length; i++)
            {
                Pin pin = pins[i];
                if (pin == null || pin.RevealStart < 0f) continue;
                float t = (now - pin.RevealStart) / RevealRiseSeconds;
                if (t >= 1f)
                {
                    pin.RevealStart = -1f;
                    pin.Root.localScale = Vector3.one * FlagScale(i);
                    TintMesh(countries[i], ColorFor(i));
                    continue;
                }
                float rise = t <= 0f ? 0f : EaseOutBack(t);
                pin.Root.localScale = Vector3.one * (FlagScale(i) * rise);
                float flash = t <= 0f ? 0f : 1f - t;
                TintMesh(countries[i], Color.Lerp(ColorFor(i), new Color(0.96f, 1f, 0.97f), flash * 0.85f));
            }
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public int Pick(Vector2 uv, EuropeCatalog.Country[] list)
        {
            Ray ray = mapCamera.ViewportPointToRay(uv);
            // What is seen first: the raised top of the selected country, which hides a strip of the land behind it.
            if (selected >= 0 && selected < list.Length && liftNow[selected] > 0.01f
                && Hit(ray, LandHeight + liftNow[selected], out Vector2 raised) && Inside(list[selected], raised)) return selected;
            if (!Hit(ray, LandHeight, out Vector2 point)) return -1;
            int nearest = -1;
            float best = 110 * 110;
            for (int i = 0; i < list.Length; i++)
            {
                var entry = list[i];
                if (Inside(entry, point)) return i;
                float distance = (entry.label.Vector - point).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = i;
            }
            return nearest;
        }

        /// <summary>
        /// Where the ray meets the curved surface used for the land (rather than a flat plane), at that height above
        /// the sea, in catalog units. False when it misses.
        /// </summary>
        private bool Hit(Ray ray, float height, out Vector2 point)
        {
            point = default;
            Vector3 origin = ray.origin - transform.position;
            Vector3 direction = ray.direction;
            float a = (direction.x * direction.x + direction.z * direction.z) / (2f * CurvatureRadius);
            float b = direction.y + (origin.x * direction.x + origin.z * direction.z) / CurvatureRadius;
            float c = origin.y - height + (origin.x * origin.x + origin.z * origin.z) / (2f * CurvatureRadius);
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f || a < 0.000001f) return false;
            float hit = (-b - Mathf.Sqrt(discriminant)) / (2f * a);
            if (hit < 0f) hit = (-b + Mathf.Sqrt(discriminant)) / (2f * a);
            if (hit < 0f) return false;
            Vector3 world = ray.GetPoint(hit) - transform.position;
            point = new Vector2(world.x, world.z) / MapScale;
            return true;
        }

        /// <summary>True when the point (catalog units) is on the land of the country, holes excluded.</summary>
        private static bool Inside(EuropeCatalog.Country entry, Vector2 point)
        {
            foreach (var part in entry.parts)
            {
                if (!Contains(part.outer, point)) continue;
                bool inHole = false;
                foreach (var hole in part.holes) inHole |= Contains(hole.points, point);
                if (!inHole) return true;
            }
            return false;
        }

        private static bool Contains(EuropeCatalog.Point[] ring, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var a = ring[i];
                var b = ring[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Construction.

        private void BuildOcean(Bounds bounds)
        {
            const int segments = 112;
            const float unitsPerTile = 15f;
            // Extend the curved sea beyond the camera's widest framing, avoiding a visible rectangular edge: 80 units
            // (50 before 2026-12-04) so the grazing start of the intro (IntroTilt) sees sea down to the bottom of the view.
            const float margin = 80f;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            var colors = new List<Color32>();
            float minX = bounds.min.x - transform.position.x - margin;
            float maxX = bounds.max.x - transform.position.x + margin;
            float minZ = bounds.min.z - transform.position.z - margin;
            float maxZ = bounds.max.z - transform.position.z + margin;
            for (int z = 0; z <= segments; z++)
            for (int x = 0; x <= segments; x++)
            {
                float px = Mathf.Lerp(minX, maxX, x / (float)segments);
                float pz = Mathf.Lerp(minZ, maxZ, z / (float)segments);
                vertices.Add(new Vector3(px, SurfaceHeight(px, pz), pz));
                uvs.Add(new Vector2(px / unitsPerTile, pz / unitsPerTile));
                colors.Add(new Color32(255, 255, 255, 255));
                if (x < segments && z < segments)
                {
                    int i = z * (segments + 1) + x;
                    Quad(indices, i, i + segments + 1, i + segments + 2, i + 1);
                }
            }
            var mesh = new Mesh { name = "Curved ocean" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            var ocean = AddMesh(transform, "Ocean", mesh);
            var texture = Resources.Load<Texture2D>("EuropeOcean");
            var properties = new MaterialPropertyBlock();
            if (texture != null) properties.SetTexture(MainTexture, texture);
            properties.SetColor(Tint, texture != null ? new Color(1.65f, 1.55f, 1.4f, 1f) : OceanBackground);
            ocean.SetPropertyBlock(properties);
        }

        private Mesh BuildLand(EuropeCatalog.Country country)
        {
            var positions = new List<Vector3>();
            var indices = new List<int>();
            var outlines = new List<int>();
            var colors = new List<Color32>();
            var lifts = new List<Vector2>();   // (lift weight, rim weight), see EuropeMap.shader
            foreach (var part in country.parts)
            {
                int top = positions.Count;
                foreach (var point in part.vertices)
                {
                    positions.Add(Position(point, LandHeight));
                    colors.Add(new Color32(255, 255, 255, 255));
                    lifts.Add(new Vector2(1f, 0f));
                }
                foreach (int index in part.triangles) indices.Add(top + index);
                AddWall(part.outer, positions, colors, lifts, indices, outlines);
                foreach (var hole in part.holes) AddWall(hole.points, positions, colors, lifts, indices, outlines);
            }
            var mesh = new Mesh { name = country.code, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            mesh.SetUVs(1, lifts);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(indices, 0);
            mesh.SetIndices(outlines, MeshTopology.Lines, 1);
            // Room for the selection lift (applied in the vertex shader) so a raised country is never culled.
            Bounds bounds = mesh.bounds;
            bounds.Encapsulate(bounds.max + Vector3.up * (MaxSelectedLift * 1.2f));
            mesh.bounds = bounds;
            return mesh;
        }

        private static void AddWall(EuropeCatalog.Point[] points, List<Vector3> vertices, List<Color32> colors,
            List<Vector2> lifts, List<int> indices, List<int> outlines)
        {
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 a = Position(points[i], LandHeight);
                Vector3 b = Position(points[(i + 1) % points.Length], LandHeight);
                float length = Vector3.Distance(a, b);
                if (length < 0.00001f) continue;
                int first = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(new Vector3(b.x, SurfaceHeight(b.x, b.z), b.z));
                vertices.Add(new Vector3(a.x, SurfaceHeight(a.x, a.z), a.z));
                byte shade = (byte)(120 + 45 * Mathf.Abs((b.x - a.x) / length));
                for (int j = 0; j < 4; j++) colors.Add(new Color32(shade, shade, shade, 255));
                // Top edge rises with the land, the foot stays on the sea: the wall stretches up.
                lifts.Add(new Vector2(1f, 1f));
                lifts.Add(new Vector2(1f, 1f));
                lifts.Add(new Vector2(0f, 1f));
                lifts.Add(new Vector2(0f, 1f));
                Quad(indices, first, first + 1, first + 2, first + 3);
                outlines.Add(vertices.Count);
                vertices.Add(a + Vector3.up * 0.004f);
                outlines.Add(vertices.Count);
                vertices.Add(b + Vector3.up * 0.004f);
                colors.Add(new Color32(92, 108, 118, 255));
                colors.Add(new Color32(92, 108, 118, 255));
                lifts.Add(new Vector2(1f, 1f));
                lifts.Add(new Vector2(1f, 1f));
            }
        }

        /// <summary>The cloth (pole edge at u = 0, hanging from y = 0 to -1), the pole and the medal quad, shared by all flags.</summary>
        private void BuildSharedMeshes()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            const int segments = 16;
            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                vertices.Add(new Vector3(u, -1, 0));
                vertices.Add(new Vector3(u, 0, 0));
                uvs.Add(new Vector2(u, 0));
                uvs.Add(new Vector2(u, 1));
                if (i < segments) Quad(indices, i * 2, i * 2 + 2, i * 2 + 3, i * 2 + 1);
            }
            clothMesh = new Mesh { name = "Flag cloth" };
            clothMesh.SetVertices(vertices);
            clothMesh.SetUVs(0, uvs);
            clothMesh.SetTriangles(indices, 0);
            clothMesh.bounds = new Bounds(new Vector3(0.5f, -0.5f, 0), new Vector3(1.2f, 1.4f, 0.6f));   // room for the wave
            meshes.Add(clothMesh);

            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            poleMesh = Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);
            DestroyImmediate(primitive);   // never rendered by the game camera, not even for one frame
            var poleColors = new Color32[poleMesh.vertexCount];
            for (int i = 0; i < poleColors.Length; i++) poleColors[i] = new Color32(219, 228, 235, 255);
            poleMesh.colors32 = poleColors;
            poleMesh.name = "Flagpole";
            meshes.Add(poleMesh);

            medalMesh = new Mesh { name = "Medal" };
            medalMesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) });
            medalMesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            medalMesh.SetColors(new List<Color32> { Color.white, Color.white, Color.white, Color.white });
            medalMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            meshes.Add(medalMesh);
            medalTexture = BuildMedalTexture();
        }

        /// <summary>The conquered medal: a gold disc with a darker rim and a white check mark (alpha 0 outside the disc).</summary>
        private static Texture2D BuildMedalTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Europe medal", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            var gold = new Color32(250, 196, 60, 255);
            var rim = new Color32(166, 104, 22, 255);
            var check = new Color32(255, 255, 255, 255);
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            Vector2 a = new Vector2(18, 33), b = new Vector2(28, 22), c = new Vector2(46, 43);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float r = Vector2.Distance(p, center);
                Color32 color = new Color32(0, 0, 0, 0);
                if (r <= 30f)
                {
                    color = r > 25.5f ? rim : gold;
                    if (Mathf.Min(SegmentDistance(p, a, b), SegmentDistance(p, b, c)) < 3.4f) color = check;
                }
                pixels[y * size + x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>The floating flag of a country (created on first need): a pole and a GPU-waved cloth.</summary>
        private Pin GetPin(int i)
        {
            if (pins[i] != null) return pins[i];
            string code = entries[i].code;
            var root = new GameObject("Flag " + code) { layer = MapLayer }.transform;
            root.SetParent(flagRoot, false);
            float pole = PoleHeight * PoleFactor(code);
            Quaternion tilt = Quaternion.Euler(FlagTilt, 0, FlagRoll);
            Vector3 poleUp = tilt * Vector3.up;

            var poleRenderer = AddRenderer(root, "Pole", poleMesh);
            poleRenderer.transform.localPosition = poleUp * (pole * 0.5f);
            poleRenderer.transform.localRotation = tilt;
            poleRenderer.transform.localScale = new Vector3(0.09f, pole * 0.5f, 0.09f);

            Texture2D texture = FlagTexture(i);
            float width = texture != null ? FlagHeight * texture.width / texture.height : FlagHeight * 1.5f;
            var cloth = AddRenderer(root, "Cloth", clothMesh);
            cloth.transform.localPosition = poleUp * (pole - FlagTopGap);
            cloth.transform.localRotation = tilt;
            cloth.transform.localScale = new Vector3(width, FlagHeight, FlagHeight);
            var properties = new MaterialPropertyBlock();
            if (texture != null) properties.SetTexture(MainTexture, texture);
            properties.SetFloat(Wave, 1f);
            properties.SetFloat(Phase, (Hash(code) % 7) * 0.9f);
            properties.SetColor(Tint, Color.white);
            cloth.SetPropertyBlock(properties);

            pins[i] = new Pin { Root = root, Ornaments = EuropeFlagOrnaments.Attach(root, poleUp * pole, material) };
            return pins[i];
        }

        private MeshRenderer GetMedal(int i)
        {
            if (medals[i] != null) return medals[i];
            var medal = AddRenderer(flagRoot, "Medal " + entries[i].code, medalMesh);
            var properties = new MaterialPropertyBlock();
            properties.SetTexture(MainTexture, medalTexture);
            properties.SetFloat(Cutout, 1f);
            properties.SetColor(Tint, Color.white);
            medal.SetPropertyBlock(properties);
            medals[i] = medal;
            return medal;
        }

        /// <summary>0.85, 1 or 1.15, from the country code: neighboring flags stand at different heights.</summary>
        private static float PoleFactor(string code) => 0.85f + 0.15f * (Hash(code) % 3);

        private static int Hash(string code)
        {
            int h = 17;
            foreach (char ch in code) h = h * 31 + ch;
            return h & 0x7fffffff;
        }

        /// <summary>Flat pulsing ring that marks a selected micro-state (its land is a few pixels at most).</summary>
        private void BuildRing()
        {
            const int segments = 48;
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                vertices.Add(dir * 0.70f);
                vertices.Add(dir);
                colors.Add(new Color32(255, 255, 255, 255));
                colors.Add(new Color32(255, 255, 255, 255));
                if (i < segments) Quad(indices, i * 2, i * 2 + 1, i * 2 + 3, i * 2 + 2);
            }
            var mesh = new Mesh { name = "Selection ring" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            var renderer = AddMesh(transform, "Selection ring", mesh);
            TintMesh(renderer, new Color32(120, 255, 236, 255));
            ring = renderer.transform;
            ring.gameObject.SetActive(false);
        }

        private static void Quad(List<int> indices, int a, int b, int c, int d)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }

        /// <summary>A renderer of an owned mesh (destroyed with the view).</summary>
        private MeshRenderer AddMesh(Transform parent, string name, Mesh mesh)
        {
            meshes.Add(mesh);
            return AddRenderer(parent, name, mesh);
        }

        /// <summary>A renderer of a shared mesh, on the map layer, without shadows.</summary>
        private MeshRenderer AddRenderer(Transform parent, string name, Mesh mesh)
        {
            var go = new GameObject(name) { layer = MapLayer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = mesh.subMeshCount == 2 ? new[] { material, material } : new[] { material };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return renderer;
        }

        private static void TintMesh(Renderer renderer, Color color)
        {
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetColor(Tint, color);
            renderer.SetPropertyBlock(properties);
        }

        private static int CountActive(Pin[] list)
        {
            int n = 0;
            foreach (Pin pin in list) if (pin != null && pin.Root.gameObject.activeSelf) n++;
            return n;
        }

        private static float SurfaceHeight(float x, float z) => -(x * x + z * z) / (2f * CurvatureRadius);

        private static Vector3 Position(EuropeCatalog.Point point, float height)
        {
            float x = point.x * MapScale, z = point.y * MapScale;
            return new Vector3(x, SurfaceHeight(x, z) + height, z);
        }

        private void OnDestroy()
        {
            if (display != null)
            {
                display.Release();
                Destroy(display);
            }
            if (material != null) Destroy(material);
            if (medalTexture != null) Destroy(medalTexture);
            if (glowMaterial != null) Destroy(glowMaterial);
            if (glowMesh != null) Destroy(glowMesh);
            if (skyMaterial != null) Destroy(skyMaterial);
            if (backdrop != null && backdropSky) backdrop.material = null;   // the screen's Image goes back to its flat color
            if (backdropMaterial != null) Destroy(backdropMaterial);
            foreach (Mesh mesh in meshes) Destroy(mesh);
        }
    }
}
