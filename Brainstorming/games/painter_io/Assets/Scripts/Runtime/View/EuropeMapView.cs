using System.Collections.Generic;
using System.Threading.Tasks;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    /// <summary>
    /// The 3D globe of the Pays screen, rendered by its own camera into a texture (docs/europe/GLOBE.md,
    /// docs/europe/PROGRESSION.md). The Earth is a sphere of its real radius in map units (GlobeRadius, 6371 km at
    /// MapScale); the playable countries stand on it at their true place (catalog coordinates, EPSG:3035, turned back to
    /// latitude and longitude by EuropeGlobe), extruded radially by LandHeight, and the rest of the world (WorldLand) lies
    /// lower in neutral grey, never selectable. The ocean is the sphere itself; around it, a sky quad (EuropeSky.shader)
    /// draws the atmosphere as a limb glow and the stars.
    /// Countries are tinted by campaign state: locked = dimmed slate, unlocked = map palette with a floating flag on a
    /// pole, won = the human's color. The selected country rises (LiftRiseSeconds, small overshoot, by a share of the view
    /// so the rise is as clear at every zoom; the lift is done radially in the vertex shader so its walls stretch up from
    /// the sea and turn gold toward a pale hot band under the top edge) and flashes pale gold, its contour gets a glowing
    /// golden ribbon (EuropeSelectionGlow) and the globe turns (eased) to bring it to the view centre; the previous one
    /// sinks back (LiftFallSeconds). A selected micro-state also gets a pulsing ring; newly unlocked flags rise in a short
    /// reveal. Every flag shares one cloth mesh, one pole mesh and one material: the cloth waves in the vertex shader
    /// (EuropeMap.shader) and each flag gets its texture and wave phase through a MaterialPropertyBlock, so nothing is
    /// rebuilt on the CPU per frame.
    /// The camera (perspective, north always up) orbits the globe: it looks at a view centre given by its latitude and
    /// longitude, from a distance set by the zoom (ViewSize, the half height of the view at that point) and with a tilt
    /// from the local vertical. A drag turns the globe under the pointer (Rotate, with a short fling on release), a pinch
    /// or the wheel zooms (Zoom) from a close view out to the whole planet. Each time the Pays screen opens, an intro
    /// (PlayIntro) starts with the whole globe in view and swoops down to the arrival framing.
    /// </summary>
    public sealed class EuropeMapView : MonoBehaviour
    {
        /// <summary>Map units per km of the catalog (the countries and the globe share it).</summary>
        public const float MapScale = 0.01f;
        /// <summary>Radius of the globe (map units): the mean Earth radius, 6371 km, at MapScale (63.71).</summary>
        public static readonly float GlobeRadius = (float)(EuropeGlobe.EarthRadiusKm * MapScale);
        /// <summary>Height of the top of the playable countries above the ocean sphere (map units).</summary>
        public const float LandHeight = 0.52f;
        /// <summary>Height of the grey world land: lower, so the playable countries stand above it along shared borders.</summary>
        public const float GreyLandHeight = 0.16f;
        private const float CameraTiltFromVertical = 40f;   // designer, 2026-12-05 evening (50 earlier that day, 40 on 2026-12-04, 35 before)
        /// <summary>The camera tilt when the map opens, in degrees from the local vertical (0 = seen from straight above).</summary>
        public const float DefaultTilt = CameraTiltFromVertical;
        /// <summary>Range of the tilt the keyboard can set (PC): from the top view to a low, grazing view.</summary>
        public const float MinTilt = 0f, MaxTilt = 65f;
        /// <summary>
        /// Opening intro (PlayIntro): the camera starts with the whole globe in view (MaxZoomOutSize) looking straight at
        /// it (this tilt), centred IntroLatitudeOffset / IntroLongitudeOffset degrees away from the middle of Europe, and
        /// reaches the arrival pose (the framing of the selection, or of the revealed flags, at DefaultTilt) in
        /// IntroSeconds of unscaled time: the planet first, then a swoop down to the country.
        /// </summary>
        public const float IntroTilt = 0f;
        public const float IntroSeconds = 3f;
        public const float IntroLatitudeOffset = -12f, IntroLongitudeOffset = -35f;
        /// <summary>Vertical field of view of the map camera (degrees).</summary>
        public const float FieldOfView = 30f;
        /// <summary>The latitude of the view centre stays within this (degrees), so north stays up.</summary>
        public const float MaxViewLatitude = 80f;
        /// <summary>
        /// The tilt fades out as the view widens, so the whole planet is seen face on: full below TiltFadeStart and none
        /// at TiltFadeEnd (shares of MaxZoomOutSize). The keys still set Tilt; this is only what the camera applies.
        /// </summary>
        public const float TiltFadeStart = 0.35f, TiltFadeEnd = 0.95f;
        /// <summary>Fling after a drag: exponential decay rate (1/s), speed cap and stop speed (degrees per second).</summary>
        public const float FlingDamping = 4.5f, FlingMaxSpeed = 240f, FlingMinSpeed = 1.5f;
        /// <summary>A release later than this after the last drag move does not fling (the finger had stopped).</summary>
        public const float FlingStaleSeconds = 0.08f;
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
        private static readonly int Triplanar = Shader.PropertyToID("_Triplanar");
        private static readonly int GlowWidth = Shader.PropertyToID("_Width");
        private static readonly int GlowIntensity = Shader.PropertyToID("_Intensity");
        private static readonly int GlowLift = Shader.PropertyToID("_Lift");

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
        /// <summary>The grey world land (not playable): neutral, darker than the bluish slate of the locked countries.</summary>
        public static readonly Color32 GreyLandColor = new Color32(118, 118, 115, 255);
        private static readonly Color32 GreyCoastColor = new Color32(150, 150, 146, 255);
        /// <summary>Ocean texture tiling: one tile per this many map units, as on the flat map.</summary>
        private const float OceanUnitsPerTile = 15f;
        /// <summary>Cells per cube face edge of the ocean sphere (6 x 32 x 32 x 2 triangles).</summary>
        private const int OceanCells = 32;

        /// <summary>Focus framing: half height of the view around the selected country = extent * gain + margin...</summary>
        public const float FocusGain = 1.45f;
        public const float FocusMargin = 2.6f;
        /// <summary>...never closer than this (micro-states keep their region in view)...</summary>
        public const float MinFocusSize = 8.0f;
        /// <summary>...and reached with this exponential rate (1/s).</summary>
        public const float FocusRate = 6.0f;
        /// <summary>Half height of the view in close-up (SetCloseUp, EuropeShot's flag frames); also the closest zoom.</summary>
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

        /// <summary>The sky quad (EuropeSky.shader) overscan around the view.</summary>
        private const float SkyOverscan = 1.04f;
        /// <summary>The widest view keeps this much room around the globe (its atmosphere and a margin), as a share of its radius.</summary>
        private const float GlobeFitMargin = 1.14f;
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

        private static readonly MaterialPropertyBlock SharedBlock = new MaterialPropertyBlock();
        private static readonly float TanHalfFov = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);

        private sealed class Pin
        {
            public Transform Root;
            public EuropeFlagOrnaments Ornaments;
            public float RevealStart = -1f;
        }

        /// <summary>Where a country (or a group of them) lies on the globe: centre direction and half extents (map units).</summary>
        private struct Footprint
        {
            public Vector3 Direction;
            public float HalfEast, HalfNorth;
        }

        /// <summary>The grey world land of one mesh, built on a worker thread (BuildGreyLand) and uploaded on the main thread.</summary>
        private sealed class GreyChunk
        {
            public Vector3[] Positions;
            public Color32[] Colors;
            public int[] Triangles, Lines;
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
        private Vector3[][] topDirections;   // per country: unit directions of its top face vertices (framing)
        private Vector3[] centroids;         // per country: unit direction of the mean of its top face
        private Footprint[] footprints;
        private Vector3[] labelDirections;
        private Quaternion[] labelRotations;
        private Footprint overview;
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
        // The framing area (SetFramingArea): the part of the picture left free by the screen's cards. areaShift is the
        // height of its centre in normalized device coordinates (-1 bottom .. 1 top, 0 = the picture's centre): the camera's
        // axis is shifted there (an off-centre projection). areaFraction is its share of the picture's height.
        private float areaShift;
        private float areaFraction = 1f;
        // The camera orbit: the view centre (latitude, longitude in degrees, altitude above the ocean sphere), the zoom
        // (half height of the view at that point) and the target the view eases to.
        private float viewLatitude, viewLongitude, viewAltitude = LandHeight, viewSize;
        private float focusLatitude, focusLongitude, focusAltitude = LandHeight, focusSize;
        private float tilt = DefaultTilt;
        // Fling after a drag (degrees per second of latitude and longitude) and the time of the last drag move.
        private float flingLatitude, flingLongitude, lastDragTime = -1f;
        private bool flinging;
        // Opening intro: start time (-1 = not playing), held on its first frame (probes), start pose, and the flags whose
        // reveal waits for its end.
        private float introStart = -1f;
        private bool introHeld;
        private float introFromLatitude, introFromLongitude, introFromSize;
        private readonly List<int> deferredReveal = new List<int>();
        private readonly List<int> frameIndices = new List<int>();
        private readonly Dictionary<Vector2, Vector3> directionCache = new Dictionary<Vector2, Vector3>();
        private Material skyMaterial;
        private MeshRenderer sky;
        // The full screen backdrop of the country screen (AttachBackdrop): its Image, the map picture's rect, its material.
        private UnityEngine.UI.Graphic backdrop;
        private RectTransform picture;
        private Material backdropMaterial;
        private bool backdropSky;
        private readonly Vector3[] corners = new Vector3[4];
        private float viewportPixels;   // screen pixels of the map viewport's height (SetAspect), 0 when unknown
        private Task<List<GreyChunk>> greyJob;
        private int greyTriangles;

        public RenderTexture Display => display;

        /// <summary>True while the opening intro (PlayIntro) moves the camera; FinishIntro or any gesture ends it.</summary>
        public bool IntroPlaying => introStart >= 0f;

        /// <summary>True while the intro is held on its first frame (HoldIntro, probes).</summary>
        public bool IntroHeld => introHeld;

        /// <summary>Half height of the view shown now, at the view centre (map units): the zoom.</summary>
        public float ViewSize => viewSize;

        /// <summary>Half height the camera is heading for: the framing of the selection (or of a reveal, or a gesture zoom).</summary>
        public float TargetViewSize => focusSize;

        /// <summary>Centre of the view shown now, and the centre the camera is heading for (world points on the globe).</summary>
        public Vector3 ViewCenter => SurfacePoint(viewLatitude, viewLongitude, viewAltitude);
        public Vector3 TargetViewCenter => SurfacePoint(focusLatitude, focusLongitude, focusAltitude);

        /// <summary>Latitude and longitude of the view centre (degrees).</summary>
        public float ViewLatitude => viewLatitude;
        public float ViewLongitude => viewLongitude;

        /// <summary>Centre of the globe (world).</summary>
        public Vector3 GlobeCenter => transform.position;

        /// <summary>True while the view keeps turning after a drag (fling).</summary>
        public bool Flinging => flinging;

        /// <summary>Triangles of the grey world land (0 until its worker-thread build is uploaded, or without the file).</summary>
        public int GreyLandTriangles => greyTriangles;

        /// <summary>True while the grey world land is still being built on a worker thread.</summary>
        public bool GreyLandPending => greyJob != null;

        /// <summary>
        /// The widest view a pinch or the mouse wheel can reach (Zoom's limit): the whole globe, with its atmosphere, in
        /// view for the current aspect. The intro starts there.
        /// </summary>
        public float MaxZoomOutSize
        {
            get
            {
                // The camera axis may be shifted (SetFramingArea): the globe then has less room on one side.
                float halfAngle = Mathf.Min(Mathf.Atan(TanHalfFov * (1f - Mathf.Abs(areaShift))), Mathf.Atan(TanHalfFov * aspect));
                float distance = GlobeRadius * GlobeFitMargin / Mathf.Sin(halfAngle) - (GlobeRadius + LandHeight);
                return distance * TanHalfFov;
            }
        }

        /// <summary>The sky around the globe (EuropeSky.shader), null when the shader is missing.</summary>
        public Renderer Sky => sky;

        /// <summary>True when part of the view looks past the globe, so the sky quad is drawn (enabled).</summary>
        public bool SkyVisible => sky != null && sky.enabled;

        /// <summary>
        /// True when the attached full screen backdrop shows the sky (its Image has the EuropeSkyBackdrop material): part
        /// of the screen around the map, extended along the same camera rays, looks past the globe.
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
            int count = entries.Length;
            countries = new MeshRenderer[count];
            states = new CountryProgress[count];
            micro = new bool[count];
            pins = new Pin[count];
            medals = new MeshRenderer[count];
            liftNow = new float[count];
            liftFrom = new float[count];
            liftStart = new float[count];
            topDirections = new Vector3[count][];
            centroids = new Vector3[count];
            footprints = new Footprint[count];
            labelDirections = new Vector3[count];
            labelRotations = new Quaternion[count];
            for (int i = 0; i < count; i++) liftStart[i] = -1f;
            for (int i = 0; i < count; i++)
            {
                var entry = entries[i];
                flags.Add(null);
                states[i] = CountryProgress.Locked;   // until ApplyStates
                countries[i] = AddMesh(transform, entry.code + " " + entry.name, BuildLand(i, entry));
                frameIndices.Clear();
                frameIndices.Add(i);
                footprints[i] = Frame(frameIndices);
                micro[i] = Mathf.Max(footprints[i].HalfEast, footprints[i].HalfNorth) * 2f < SmallCountryExtent;
                labelDirections[i] = EuropeGlobe.CatalogDirection(entry.label.x, entry.label.y);
                labelRotations[i] = EuropeGlobe.StandingRotation(labelDirections[i]);
            }
            frameIndices.Clear();
            for (int i = 0; i < count; i++) frameIndices.Add(i);
            overview = Frame(frameIndices);

            mapCamera = new GameObject("Europe camera").AddComponent<Camera>();
            mapCamera.transform.SetParent(transform, false);
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = OceanBackground;
            mapCamera.orthographic = false;
            mapCamera.fieldOfView = FieldOfView;
            mapCamera.cullingMask = 1 << MapLayer;
            mapCamera.allowHDR = false;
            mapCamera.allowMSAA = false;
            BuildOcean();
            StartGreyLand();
            SetAspect(1f);

            flagRoot = new GameObject("Flags").transform;
            flagRoot.SetParent(transform, false);
            BuildSharedMeshes();
            BuildRing();
            BuildGlowRenderer();
            BuildSky();
            for (int i = 0; i < count; i++) RefreshCountry(i);
            SetViewTo(overview, HalfHeight(overview, 1.10f, 1.0f));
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
            frameIndices.Clear();
            foreach (int i in indices)
            {
                if (i < 0 || i >= entries.Length || states[i] != CountryProgress.Unlocked) continue;
                Pin pin = GetPin(i);
                pin.RevealStart = defer ? RevealAfterIntro : now + k * RevealStagger;
                pin.Root.localScale = Vector3.zero;
                if (defer) deferredReveal.Add(i);
                frameIndices.Add(i);
                k++;
            }
            if (k == 0) return;
            if (selected >= 0) frameIndices.Add(selected);
            Footprint frame = Frame(frameIndices);
            revealFrameUntil = defer ? RevealAfterIntro : now + (k - 1) * RevealStagger + RevealRiseSeconds + RevealHoldSeconds;
            flinging = false;
            focusSize = Mathf.Clamp(HalfHeight(frame, 1.15f, FocusMargin + PoleHeight * 0.5f), FramedMinSize, MaxZoomOutSize);
            SetFocusDirection(frame.Direction, LandHeight + PoleHeight * 0.4f);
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
            countries[i].transform.localPosition = Vector3.zero;
            TintMesh(countries[i], ColorFor(i));
            ApplyLift(i);

            if (states[i] != CountryProgress.Locked)
            {
                Pin pin = GetPin(i);
                pin.Ornaments.SetConquered(states[i] == CountryProgress.Won);
                pin.Root.gameObject.SetActive(true);
                pin.Root.localPosition = LabelPoint(i, LandHeight + liftNow[i]);
                pin.Root.localRotation = labelRotations[i];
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
            ring.localPosition = LabelPoint(index, LandHeight + liftNow[index] + 0.04f);
            ring.localRotation = labelRotations[index];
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
            // The size measured in the framing area, so the lift keeps its proportion to the country whatever the cards cover.
            float size = Mathf.Clamp(HalfHeight(footprints[index], FocusGain, FocusMargin), FramedMinSize, MaxZoomOutSize) * areaFraction;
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
                    pins[i].Root.localPosition = LabelPoint(i, LandHeight + liftNow[i]);
                if (i == selected && ring.gameObject.activeSelf)
                    ring.localPosition = LabelPoint(i, LandHeight + liftNow[i] + 0.04f);
            }
        }

        /// <summary>Pushes the country's lift to its shader, with the gold rim of the walls fading in as it rises.</summary>
        private void ApplyLift(int i)
        {
            countries[i].GetPropertyBlock(SharedBlock);
            SharedBlock.SetFloat(Lift, liftNow[i]);
            float rim = i == selected ? RimStrength * Mathf.Clamp01(liftNow[i] / selectedLift) : 0f;
            SharedBlock.SetColor(Rim, new Color(RimColor.r, RimColor.g, RimColor.b, rim));
            countries[i].SetPropertyBlock(SharedBlock);
        }

        /// <summary>Follows the selected country's lift with the glow; constant on-screen width and a soft shimmer.</summary>
        private void UpdateGlow()
        {
            if (glow == null) return;
            bool show = selected >= 0 && glowMesh != null;
            if (glow.gameObject.activeSelf != show) glow.gameObject.SetActive(show);
            if (!show) return;
            float progress = Mathf.Clamp01(liftNow[selected] / selectedLift);
            float shimmer = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 3.2f);
            glowMaterial.SetFloat(GlowLift, liftNow[selected]);
            // Per unit of distance to the camera: the shader scales it by each vertex's distance (perspective).
            glowMaterial.SetFloat(GlowWidth, GlowWidthPerViewSize * TanHalfFov);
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
        // Sky: the atmosphere around the globe and the stars.

        /// <summary>
        /// A quad child of the camera, filling its view behind everything (EuropeSky.shader, queue Background, no depth
        /// write). Each fragment is one camera ray (EuropeSkyCommon.hlsl): rays that meet the globe get the clear color
        /// (OceanBackground, hidden by the ocean sphere drawn over it), rays that pass beside it get the atmosphere (by
        /// their clearance above the limb) and the stars.
        /// </summary>
        private void BuildSky()
        {
            var shader = Resources.Load<Shader>("Shaders/EuropeSky");
            if (shader == null) return;   // the clear color around the globe rather than a broken map
            skyMaterial = new Material(shader) { name = "Europe sky" };
            skyMaterial.SetColor(SkyGround, OceanBackground);
            skyMaterial.SetFloat(SkyRadius, GlobeRadius);
            skyMaterial.SetFloat(SkyOverscanId, SkyOverscan);
            var mesh = new Mesh { name = "Sky quad" };
            mesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            meshes.Add(mesh);
            var go = new GameObject("Sky") { layer = MapLayer };
            go.transform.SetParent(mapCamera.transform, false);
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
        /// of the screen, extended along the same camera rays, looks past the globe, the Image gets the EuropeSkyBackdrop
        /// material and continues the map's sky around the viewport; otherwise its material is reset to the default UI
        /// material, the flat color of before.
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
                    backdropMaterial.SetFloat(SkyRadius, GlobeRadius);
                    backdropMaterial.SetFloat(SkyOverscanId, 1f);
                }
            }
            UpdateSky();
        }

        /// <summary>
        /// Fits the sky quad to the view, switches the sky of the quad and of the backdrop on or off, and feeds their
        /// shaders the same values (ApplyView, so in the frame the camera moves). A sky is drawn only when a corner of its
        /// area looks past the globe: the rays that meet a sphere form a convex region of the view plane, so with the four
        /// corners on the globe the whole area is, and the map and the screen render exactly as without a sky.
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
                // Halfway between the clip planes, scaled to fill the frustum there (the quad writes no depth).
                float distance = 0.5f * (mapCamera.nearClipPlane + mapCamera.farClipPlane);
                float half = distance * TanHalfFov * SkyOverscan;
                // Centred on the picture, which lies below the shifted camera axis by areaShift (SetFramingArea).
                sky.transform.localPosition = new Vector3(0f, -areaShift * distance * TanHalfFov, distance);
                sky.transform.localScale = new Vector3(2f * half * aspect, 2f * half, 1f);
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
            target.SetVector(SkyView, new Vector4(TanHalfFov * aspect, TanHalfFov, pixels, areaShift * TanHalfFov));
        }

        /// <summary>True when a corner of this area of the picture (picture coordinates, -1..1 across the view) looks past the globe.</summary>
        private bool SkyInPicture(float xMin, float yMin, float xMax, float yMax)
        {
            Transform cam = mapCamera.transform;
            Vector3 forward = cam.forward;
            Vector3 origin = cam.position - transform.position;
            Vector3 right = cam.right * (TanHalfFov * aspect);
            Vector3 up = cam.up * TanHalfFov;
            yMin -= areaShift;   // picture heights measured from the shifted camera axis (SetFramingArea)
            yMax -= areaShift;
            return !(RayMeetsGlobe(origin, forward + right * xMin + up * yMin) && RayMeetsGlobe(origin, forward + right * xMax + up * yMin)
                     && RayMeetsGlobe(origin, forward + right * xMin + up * yMax) && RayMeetsGlobe(origin, forward + right * xMax + up * yMax));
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

        /// <summary>True when the ray from this point (relative to the globe centre) along the direction meets the ocean sphere.</summary>
        private static bool RayMeetsGlobe(Vector3 origin, Vector3 direction)
        {
            float b = Vector3.Dot(origin, direction);
            float c = origin.sqrMagnitude - GlobeRadius * GlobeRadius;
            if (c <= 0f) return true;    // inside the sphere
            if (b >= 0f) return false;   // pointing away from it
            return b * b - direction.sqrMagnitude * c >= 0f;
        }

        /// <summary>
        /// The glow ribbon along every outer ring of the country, on its top face: three vertices per contour point (inner
        /// halo edge, contour, outer halo edge), all at the point itself, with the mitered outward direction (tangent to
        /// the globe) as NORMAL and the side (-1, 0, +1) in uv.x; EuropeSelectionGlow lifts them radially by _Lift and
        /// pushes them apart by a width proportional to their distance to the camera.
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
            var directions = new List<Vector3>();
            float top = GlobeRadius + LandHeight + 0.006f;
            foreach (var part in entries[index].parts)
            {
                points.Clear();
                foreach (var p in part.outer)
                {
                    var q = new Vector2(p.x, p.y);
                    if (points.Count == 0 || (q - points[points.Count - 1]).sqrMagnitude > 1e-6f) points.Add(q);
                }
                if (points.Count > 1 && (points[0] - points[points.Count - 1]).sqrMagnitude <= 1e-6f) points.RemoveAt(points.Count - 1);
                int n = points.Count;
                if (n < 3) continue;
                directions.Clear();
                foreach (Vector2 p in points) directions.Add(DirectionOf(p.x, p.y));
                int first = vertices.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector3 prev = directions[(i + n - 1) % n], here = directions[i], next = directions[(i + 1) % n];
                    Vector3 e0 = (here - prev).normalized, e1 = (next - here).normalized;
                    // Right of the edge seen from above (outward for the counter-clockwise outer rings of the catalog).
                    Vector3 n0 = Vector3.Cross(here, e0).normalized, n1 = Vector3.Cross(here, e1).normalized;
                    Vector3 m = n0 + n1;
                    m = m.sqrMagnitude < 1e-6f ? n0 : m.normalized;
                    float miter = 1f / Mathf.Max(Vector3.Dot(m, n0), 0.7f);   // capped at 1.4x: a wide halo must not spike on sharp corners
                    Vector3 normal = m * miter;
                    Vector3 center = here * top;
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
            b0.Expand(2f * (MaxSelectedLift * 1.2f + 2f));   // the shader lifts the ribbon and widens it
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
            focusSize = Mathf.Min(focusSize, MaxZoomOutSize);
            return true;
        }

        /// <summary>
        /// Half height of the view that frames the footprint, for the current aspect and the framing tilt: the camera's
        /// tilt, or during the intro the arrival tilt, so every framing computed meanwhile is the arrival one. The
        /// north-south extent is foreshortened by the tilt.
        /// </summary>
        private float HalfHeight(Footprint footprint, float gain, float margin)
        {
            // The footprint must fit the framing area (SetFramingArea): its full width, but only areaFraction of the
            // picture's height, so the north-south extent and the margin are divided by it.
            float framingTilt = (IntroPlaying ? DefaultTilt : tilt) * Mathf.Deg2Rad;
            return Mathf.Max(footprint.HalfEast / aspect, footprint.HalfNorth * Mathf.Cos(framingTilt) / areaFraction) * gain
                + margin / areaFraction;
        }

        /// <summary>The closest framing of a selection (MinFocusSize measured in the framing area).</summary>
        private float FramedMinSize => MinFocusSize / areaFraction;

        /// <summary>Share of the picture's height and centre (normalized device coordinates) of the framing area.</summary>
        public float FramingFraction => areaFraction;
        public float FramingShift => areaShift;

        /// <summary>
        /// The part of the picture the framings fill (fractions of its height from the bottom, 0..1): the map now covers the
        /// whole screen and the screen's cards cover its top and bottom. The camera axis is shifted to the middle of that
        /// area (an off-centre projection, so the selection is centred between the cards) and the framings (Focus,
        /// PlayReveal) fit their footprint in it. The view in progress is kept; the next framing uses the new area.
        /// </summary>
        public void SetFramingArea(float bottom, float top)
        {
            bottom = Mathf.Clamp01(bottom);
            top = Mathf.Clamp(top, bottom + 0.2f, 1f);
            bottom = Mathf.Min(bottom, top - 0.2f);
            float shift = bottom + top - 1f;
            float fraction = top - bottom;
            if (Mathf.Abs(shift - areaShift) < 0.001f && Mathf.Abs(fraction - areaFraction) < 0.001f) return;
            areaShift = shift;
            areaFraction = fraction;
            focusSize = Mathf.Min(focusSize, MaxZoomOutSize);
            if (mapCamera != null) ApplyView();
        }

        /// <summary>
        /// The footprint of these countries on the globe: from the mean of their centroids, the local east and north
        /// extents of their top faces (map units at the land top) and the direction of the middle of those extents.
        /// </summary>
        private Footprint Frame(List<int> indices)
        {
            Vector3 sum = Vector3.zero;
            foreach (int i in indices) sum += centroids[i];
            Vector3 c = sum.sqrMagnitude > 1e-12f ? sum.normalized : Vector3.up;
            EuropeGlobe.ToGeo(c, out double latitude, out double longitude);
            Vector3 east = EuropeGlobe.East(longitude), north = EuropeGlobe.North(latitude, longitude);
            float minE = float.MaxValue, maxE = float.MinValue, minN = float.MaxValue, maxN = float.MinValue;
            foreach (int i in indices)
                foreach (Vector3 v in topDirections[i])
                {
                    float e = Vector3.Dot(v, east), n = Vector3.Dot(v, north);
                    if (e < minE) minE = e;
                    if (e > maxE) maxE = e;
                    if (n < minN) minN = n;
                    if (n > maxN) maxN = n;
                }
            if (minE > maxE) return new Footprint { Direction = c };
            float midE = 0.5f * (minE + maxE), midN = 0.5f * (minN + maxN);
            Vector3 middle = c * Mathf.Sqrt(Mathf.Max(0f, 1f - midE * midE - midN * midN)) + east * midE + north * midN;
            float radius = GlobeRadius + LandHeight;
            return new Footprint
            {
                Direction = middle.normalized,
                HalfEast = 0.5f * (maxE - minE) * radius,
                HalfNorth = 0.5f * (maxN - minN) * radius
            };
        }

        /// <summary>Frames the selected country and its region (or its flag in close-up); the globe turns there, eased.</summary>
        private void Focus(int index)
        {
            revealFrameUntil = -1f;
            flinging = false;
            if (closeUp)
            {
                float pole = PoleHeight * PoleFactor(entries[index].code) * FlagScale(index);
                focusSize = CloseUpSize / areaFraction;
                SetFocusDirection(labelDirections[index], LandHeight + selectedLift + pole * 0.8f);
                return;
            }
            focusSize = Mathf.Clamp(HalfHeight(footprints[index], FocusGain, FocusMargin), FramedMinSize, MaxZoomOutSize);
            SetFocusDirection(footprints[index].Direction, LandHeight);
        }

        private void SetFocusDirection(Vector3 direction, float altitude)
        {
            EuropeGlobe.ToGeo(direction, out double latitude, out double longitude);
            focusLatitude = Mathf.Clamp((float)latitude, -MaxViewLatitude, MaxViewLatitude);
            focusLongitude = (float)longitude;
            focusAltitude = altitude;
        }

        /// <summary>Jumps the view and its target to this footprint at this zoom (clamped to the widest view).</summary>
        private void SetViewTo(Footprint footprint, float size)
        {
            SetFocusDirection(footprint.Direction, LandHeight);
            viewLatitude = focusLatitude;
            viewLongitude = focusLongitude;
            viewAltitude = focusAltitude;
            focusSize = viewSize = Mathf.Min(size, MaxZoomOutSize);
        }

        /// <summary>Jumps to the overview of all the playable countries; the next Select eases from there.</summary>
        public void ShowOverview()
        {
            flinging = false;
            float keepFocus = focusSize;
            float keepLatitude = focusLatitude, keepLongitude = focusLongitude, keepAltitude = focusAltitude;
            SetViewTo(overview, HalfHeight(overview, 1.10f, 1.0f));
            // Only the view jumps: the target stays where it was.
            focusSize = keepFocus;
            focusLatitude = keepLatitude;
            focusLongitude = keepLongitude;
            focusAltitude = keepAltitude;
            ApplyView();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Opening intro.

        /// <summary>
        /// Starts the opening intro (EuropeScreen.OnShow, before Select and PlayReveal): the view jumps to the whole globe
        /// (MaxZoomOutSize, IntroTilt), centred IntroLatitudeOffset / IntroLongitudeOffset degrees from the middle of the
        /// playable countries; then one eased parameter (smoothstep over IntroSeconds, unscaled) brings the latitude and
        /// longitude, the zoom (interpolated on its logarithm) and the tilt together to the target the next Select /
        /// PlayReveal sets, at DefaultTilt, reached exactly. Framings computed meanwhile use DefaultTilt.
        /// </summary>
        public void PlayIntro()
        {
            FinishIntro();   // a previous intro still running (and its deferred reveal) ends first
            introStart = Time.unscaledTime;
            introHeld = false;
            flinging = false;
            EuropeGlobe.ToGeo(overview.Direction, out double latitude, out double longitude);
            introFromLatitude = Mathf.Clamp((float)latitude + IntroLatitudeOffset, -MaxViewLatitude, MaxViewLatitude);
            introFromLongitude = (float)EuropeGlobe.WrapLongitude(longitude + IntroLongitudeOffset);
            introFromSize = MaxZoomOutSize;
            focusLatitude = viewLatitude = introFromLatitude;
            focusLongitude = viewLongitude = introFromLongitude;
            focusAltitude = viewAltitude = LandHeight;
            focusSize = viewSize = introFromSize;
            revealFrameUntil = -1f;
            tilt = IntroTilt;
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
            viewLatitude = focusLatitude;
            viewLongitude = focusLongitude;
            viewAltitude = focusAltitude;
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
            viewLatitude = Mathf.Lerp(introFromLatitude, focusLatitude, e);
            viewLongitude = WrapDegrees(introFromLongitude + Mathf.DeltaAngle(introFromLongitude, focusLongitude) * e);
            viewAltitude = Mathf.Lerp(LandHeight, focusAltitude, e);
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

        // ------------------------------------------------------------------------------------------------------------
        // Gestures: rotation, fling, zoom, tilt.

        /// <summary>
        /// Turns the globe under a drag, given as a pointer delta in fractions of the viewport (x right, y up): the point
        /// under the pointer follows it. The delta becomes a distance on the globe at the view centre (the view spans
        /// 2 ViewSize in height there), divided by the globe's radius for an angle; a vertical drag is stretched back by
        /// the tilt's foreshortening, a horizontal one turns the longitude by that angle over the cosine of the latitude.
        /// North stays up and the latitude of the view centre stays within MaxViewLatitude. The view follows at once (no
        /// easing) and the speed is measured for the fling (Fling).
        /// </summary>
        public void Rotate(Vector2 deltaViewport)
        {
            if (float.IsNaN(deltaViewport.x) || float.IsNaN(deltaViewport.y)) return;
            FinishIntro();
            revealFrameUntil = -1f;
            float radius = GlobeRadius + viewAltitude;
            float dx = deltaViewport.x * 2f * viewSize * aspect;
            float dy = deltaViewport.y * 2f * viewSize;
            float foreshortening = Mathf.Max(Mathf.Cos(EffectiveTilt() * Mathf.Deg2Rad), 0.35f);
            float dLatitude = -dy / foreshortening / radius * Mathf.Rad2Deg;
            float dLongitude = -dx / (radius * Mathf.Max(Mathf.Cos(viewLatitude * Mathf.Deg2Rad), 0.17f)) * Mathf.Rad2Deg;

            float now = Time.unscaledTime;
            float since = now - lastDragTime;
            if (lastDragTime < 0f || since > 0.1f) flingLatitude = flingLongitude = 0f;   // a new drag, or one resumed after a pause
            float dt = Mathf.Max(since, 1f / 240f);
            flingLatitude = Mathf.Lerp(flingLatitude, dLatitude / dt, 0.5f);
            flingLongitude = Mathf.Lerp(flingLongitude, dLongitude / dt, 0.5f);
            lastDragTime = now;

            flinging = false;
            viewLatitude = Mathf.Clamp(viewLatitude + dLatitude, -MaxViewLatitude, MaxViewLatitude);
            viewLongitude = WrapDegrees(viewLongitude + dLongitude);
            focusLatitude = viewLatitude;
            focusLongitude = viewLongitude;
            ApplyView();
        }

        /// <summary>
        /// The drag was released: the globe keeps turning at the measured speed (capped at FlingMaxSpeed), decaying with
        /// FlingDamping. Nothing when the pointer had stopped before the release (FlingStaleSeconds).
        /// </summary>
        public void Fling()
        {
            float now = Time.unscaledTime;
            if (lastDragTime < 0f || now - lastDragTime > FlingStaleSeconds) return;
            float speed = Mathf.Sqrt(flingLatitude * flingLatitude + flingLongitude * flingLongitude);
            if (speed < FlingMinSpeed * 2f) return;
            if (speed > FlingMaxSpeed)
            {
                flingLatitude *= FlingMaxSpeed / speed;
                flingLongitude *= FlingMaxSpeed / speed;
            }
            flinging = true;
        }

        /// <summary>Stops a fling at once (a new touch on the map).</summary>
        public void StopFling()
        {
            flinging = false;
            flingLatitude = flingLongitude = 0f;
        }

        private void AdvanceFling(float dt)
        {
            float latitude = viewLatitude + flingLatitude * dt;
            if (latitude > MaxViewLatitude || latitude < -MaxViewLatitude) flingLatitude = 0f;
            viewLatitude = Mathf.Clamp(latitude, -MaxViewLatitude, MaxViewLatitude);
            viewLongitude = WrapDegrees(viewLongitude + flingLongitude * dt);
            focusLatitude = viewLatitude;
            focusLongitude = viewLongitude;
            float decay = Mathf.Exp(-FlingDamping * dt);
            flingLatitude *= decay;
            flingLongitude *= decay;
            if (Mathf.Abs(flingLatitude) + Mathf.Abs(flingLongitude) < FlingMinSpeed) flinging = false;
        }

        /// <summary>Zoom by logarithmic steps (camera distance); positive values move closer, from CloseUpSize to the whole globe.</summary>
        public void Zoom(float steps)
        {
            FinishIntro();
            revealFrameUntil = -1f;
            focusSize = Mathf.Clamp(focusSize * Mathf.Exp(-steps * 0.16f), CloseUpSize, MaxZoomOutSize);
        }

        /// <summary>
        /// The camera tilt in degrees from the local vertical (0 = top view), between MinTilt and MaxTilt (from IntroTilt
        /// to DefaultTilt while the intro plays). The camera applies it faded out on the widest views (EffectiveTilt).
        /// </summary>
        public float Tilt => tilt;

        /// <summary>Tilts the camera by some degrees (positive: lower, toward the horizon); the view keeps its centre and size.</summary>
        public void TiltBy(float degrees)
        {
            if (float.IsNaN(degrees) || degrees == 0f) return;
            FinishIntro();
            tilt = Mathf.Clamp(tilt + degrees, MinTilt, MaxTilt);
            ApplyView();
        }

        /// <summary>The tilt the camera applies: Tilt, faded out between TiltFadeStart and TiltFadeEnd of the widest view.</summary>
        public float EffectiveTilt()
        {
            float widest = MaxZoomOutSize;
            float fade = Mathf.InverseLerp(TiltFadeStart * widest, TiltFadeEnd * widest, viewSize);
            return tilt * (1f - fade * fade * (3f - 2f * fade));
        }

        /// <summary>
        /// Places the camera: it looks at the view centre from ViewSize / tan(FieldOfView / 2) away, tilted from the local
        /// vertical toward the south (so it looks north), with north up on screen. The clip planes follow the distance.
        /// </summary>
        private void ApplyView()
        {
            float t = EffectiveTilt() * Mathf.Deg2Rad;
            Vector3 n = EuropeGlobe.Direction(viewLatitude, viewLongitude);
            Vector3 north = EuropeGlobe.North(viewLatitude, viewLongitude);
            Vector3 back = n * Mathf.Cos(t) - north * Mathf.Sin(t);
            Vector3 up = north * Mathf.Cos(t) + n * Mathf.Sin(t);
            float distance = viewSize / TanHalfFov;
            Vector3 position = transform.position + n * (GlobeRadius + viewAltitude) + back * distance;
            mapCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-back, up));
            float fromCentre = (position - transform.position).magnitude;
            mapCamera.nearClipPlane = Mathf.Max(0.05f, distance * 0.02f);
            // Beyond the globe's centre nothing can be seen (the near hemisphere hides the far one).
            mapCamera.farClipPlane = fromCentre + 4f;
            // The camera axis meets the picture at the middle of the framing area (SetFramingArea): normalized device
            // height areaShift, i.e. m12 = -areaShift in the projection (picking goes through the camera, so it follows).
            if (Mathf.Abs(areaShift) < 1e-4f) mapCamera.ResetProjectionMatrix();
            else
            {
                Matrix4x4 projection = Matrix4x4.Perspective(FieldOfView, aspect, mapCamera.nearClipPlane, mapCamera.farClipPlane);
                projection.m12 = -areaShift;
                mapCamera.projectionMatrix = projection;
            }
            UpdateSky();
        }

        private void LateUpdate()
        {
            if (greyJob != null && greyJob.IsCompleted) FinishGreyLand();
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (IntroPlaying) AnimateIntro();
            else
            {
                if (flinging) AdvanceFling(dt);
                float k = 1f - Mathf.Exp(-FocusRate * dt);
                viewLatitude = Mathf.Lerp(viewLatitude, focusLatitude, k);
                float turn = Mathf.DeltaAngle(viewLongitude, focusLongitude);
                if (turn != 0f) viewLongitude = WrapDegrees(viewLongitude + turn * k);   // reached: left exactly as is
                viewAltitude = Mathf.Lerp(viewAltitude, focusAltitude, k);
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

        private static float WrapDegrees(float degrees) => Mathf.Repeat(degrees + 180f, 360f) - 180f;

        /// <summary>
        /// The playable country under a viewport point, or -1 (the sea, the grey world land, space). The raised top of
        /// the selected country is tested first (it hides a strip of the land behind it); otherwise the ray's hit on the
        /// land top sphere is turned back into catalog coordinates (EuropeGlobe.GeoToCatalog) and tested against the
        /// outlines, with the nearest label within 110 km as a fallback.
        /// </summary>
        public int Pick(Vector2 uv, EuropeCatalog.Country[] list)
        {
            Ray ray = mapCamera.ViewportPointToRay(uv);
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
        /// Where the ray first meets the sphere at that height above the ocean, in catalog units (km, EPSG:3035 relative to
        /// the catalog origin). False when it misses.
        /// </summary>
        private bool Hit(Ray ray, float height, out Vector2 point)
        {
            point = default;
            float radius = GlobeRadius + height;
            Vector3 origin = ray.origin - transform.position;
            Vector3 direction = ray.direction;
            float b = Vector3.Dot(origin, direction);
            float c = origin.sqrMagnitude - radius * radius;
            float discriminant = b * b - c;
            if (discriminant < 0f) return false;
            float root = Mathf.Sqrt(discriminant);
            float hit = -b - root;
            if (hit < 0f) hit = -b + root;
            if (hit < 0f) return false;
            Vector3 local = origin + direction * hit;
            EuropeGlobe.ToGeo(local, out double latitude, out double longitude);
            EuropeGlobe.GeoToCatalog(latitude, longitude, out double x, out double y);
            point = new Vector2((float)x, (float)y);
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

        /// <summary>
        /// The ocean: a cube sphere of radius GlobeRadius (OceanCells x OceanCells cells per face, vertices on the sphere),
        /// textured with EuropeOcean.png by triplanar projection in EuropeMap.shader (_Triplanar, one tile per
        /// OceanUnitsPerTile map units as on the flat map), with a pale haze toward the limb.
        /// </summary>
        private void BuildOcean()
        {
            int side = OceanCells + 1;
            var vertices = new List<Vector3>(6 * side * side);
            var colors = new List<Color32>(6 * side * side);
            var indices = new List<int>(6 * OceanCells * OceanCells * 6);
            Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (Vector3 normal in normals)
            {
                Vector3 axisU = new Vector3(normal.y, normal.z, normal.x);
                Vector3 axisV = Vector3.Cross(normal, axisU);
                int first = vertices.Count;
                for (int v = 0; v <= OceanCells; v++)
                for (int u = 0; u <= OceanCells; u++)
                {
                    float a = u * 2f / OceanCells - 1f, b = v * 2f / OceanCells - 1f;
                    vertices.Add((normal + axisU * a + axisV * b).normalized * GlobeRadius);
                    colors.Add(new Color32(255, 255, 255, 255));
                    if (u < OceanCells && v < OceanCells)
                    {
                        int i = first + v * side + u;
                        Quad(indices, i, i + side, i + side + 1, i + 1);
                    }
                }
            }
            var mesh = new Mesh { name = "Ocean sphere" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            var ocean = AddMesh(transform, "Ocean", mesh);
            var texture = Resources.Load<Texture2D>("EuropeOcean");
            ocean.GetPropertyBlock(SharedBlock);
            if (texture != null) SharedBlock.SetTexture(MainTexture, texture);
            SharedBlock.SetColor(Tint, texture != null ? new Color(1.65f, 1.55f, 1.4f, 1f) : OceanBackground);
            SharedBlock.SetFloat(Triplanar, 1f / OceanUnitsPerTile);
            ocean.SetPropertyBlock(SharedBlock);
        }

        /// <summary>
        /// The unit direction of a catalog point, projected once: the outline points are also vertices of the top face,
        /// and the glow ribbon reuses them, so each is turned back to latitude and longitude a single time.
        /// </summary>
        private Vector3 DirectionOf(float x, float y)
        {
            var key = new Vector2(x, y);
            if (!directionCache.TryGetValue(key, out Vector3 direction))
            {
                direction = EuropeGlobe.CatalogDirection(x, y);
                directionCache[key] = direction;
            }
            return direction;
        }

        /// <summary>The label point of a country at this height above the ocean (local space).</summary>
        private Vector3 LabelPoint(int index, float height) => labelDirections[index] * (GlobeRadius + height);

        /// <summary>A world point above the globe at this latitude, longitude (degrees) and height.</summary>
        private Vector3 SurfacePoint(float latitude, float longitude, float height) =>
            transform.position + EuropeGlobe.Direction(latitude, longitude) * (GlobeRadius + height);

        /// <summary>
        /// One country: its top face at GlobeRadius + LandHeight (the catalog's triangulation, each vertex turned back to
        /// latitude and longitude), walls down to the ocean sphere along every ring, and the outline. Edges are short
        /// enough (catalog triangles: at most about 570 km, a sag of 6 km, an eighth of LandHeight) that the flat
        /// triangles never cut below the surface, so nothing is subdivided.
        /// </summary>
        private Mesh BuildLand(int country, EuropeCatalog.Country entry)
        {
            var positions = new List<Vector3>();
            var indices = new List<int>();
            var outlines = new List<int>();
            var colors = new List<Color32>();
            var lifts = new List<Vector2>();   // (lift weight, rim weight), see EuropeMap.shader
            var tops = new List<Vector3>();
            Vector3 sum = Vector3.zero;
            foreach (var part in entry.parts)
            {
                int top = positions.Count;
                foreach (var point in part.vertices)
                {
                    Vector3 direction = DirectionOf(point.x, point.y);
                    tops.Add(direction);
                    sum += direction;
                    positions.Add(direction * (GlobeRadius + LandHeight));
                    colors.Add(new Color32(255, 255, 255, 255));
                    lifts.Add(new Vector2(1f, 0f));
                }
                foreach (int index in part.triangles) indices.Add(top + index);
                AddWall(part.outer, positions, colors, lifts, indices, outlines);
                foreach (var hole in part.holes) AddWall(hole.points, positions, colors, lifts, indices, outlines);
            }
            topDirections[country] = tops.ToArray();
            centroids[country] = sum.sqrMagnitude > 1e-12f ? sum.normalized : Vector3.up;
            var mesh = new Mesh { name = entry.code, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            mesh.SetUVs(1, lifts);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(indices, 0);
            mesh.SetIndices(outlines, MeshTopology.Lines, 1);
            // Room for the selection lift (applied radially in the vertex shader) so a raised country is never culled.
            Bounds bounds = mesh.bounds;
            foreach (Vector3 direction in tops) bounds.Encapsulate(direction * (GlobeRadius + LandHeight + MaxSelectedLift * 1.2f));
            mesh.bounds = bounds;
            return mesh;
        }

        private void AddWall(EuropeCatalog.Point[] points, List<Vector3> vertices, List<Color32> colors,
            List<Vector2> lifts, List<int> indices, List<int> outlines)
        {
            int count = points.Length;
            if (count < 2) return;
            Vector3 firstDirection = DirectionOf(points[0].x, points[0].y);
            Vector3 da = firstDirection;
            for (int i = 0; i < count; i++)
            {
                var pa = points[i];
                var pb = points[(i + 1) % count];
                Vector3 db = i + 1 < count ? DirectionOf(pb.x, pb.y) : firstDirection;
                float dx = pb.x - pa.x, dy = pb.y - pa.y;
                float length = Mathf.Sqrt(dx * dx + dy * dy);
                if (length < 0.001f)
                {
                    da = db;
                    continue;
                }
                Vector3 a = da * (GlobeRadius + LandHeight), b = db * (GlobeRadius + LandHeight);
                int first = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(db * GlobeRadius);
                vertices.Add(da * GlobeRadius);
                byte shade = (byte)(120 + 45 * Mathf.Abs(dx / length));
                for (int j = 0; j < 4; j++) colors.Add(new Color32(shade, shade, shade, 255));
                // Top edge rises with the land, the foot stays on the sea: the wall stretches up.
                lifts.Add(new Vector2(1f, 1f));
                lifts.Add(new Vector2(1f, 1f));
                lifts.Add(new Vector2(0f, 1f));
                lifts.Add(new Vector2(0f, 1f));
                Quad(indices, first, first + 1, first + 2, first + 3);
                outlines.Add(vertices.Count);
                vertices.Add(a + da * 0.004f);
                outlines.Add(vertices.Count);
                vertices.Add(b + db * 0.004f);
                colors.Add(new Color32(92, 108, 118, 255));
                colors.Add(new Color32(92, 108, 118, 255));
                lifts.Add(new Vector2(1f, 1f));
                lifts.Add(new Vector2(1f, 1f));
                da = db;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Grey world land (WorldLand): built on a worker thread, uploaded when ready.

        /// <summary>
        /// Reads the world land (main thread: Resources) and starts building its meshes on a worker thread. Without the
        /// file (WorldLand.Load returns null) the globe shows only the playable countries.
        /// </summary>
        private void StartGreyLand()
        {
            WorldLand land = WorldLand.Load();
            if (land == null || land.parts == null || land.parts.Length == 0) return;
            float radius = GlobeRadius;
            greyJob = Task.Run(() => BuildGreyLand(land, radius));
        }

        /// <summary>Uploads the worker thread's grey land (LateUpdate, once): one renderer per chunk, never on a pick path.</summary>
        private void FinishGreyLand()
        {
            Task<List<GreyChunk>> job = greyJob;
            greyJob = null;
            if (job.Status != TaskStatus.RanToCompletion)
            {
                Debug.LogWarning("[PainterIO] the grey world land could not be built: " + job.Exception?.GetBaseException().Message);
                return;
            }
            var root = new GameObject("World land").transform;
            root.SetParent(transform, false);
            int n = 0;
            foreach (GreyChunk chunk in job.Result)
            {
                var mesh = new Mesh { name = "World land " + n, indexFormat = chunk.Positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = chunk.Positions;
                mesh.colors32 = chunk.Colors;
                mesh.subMeshCount = 2;
                mesh.SetTriangles(chunk.Triangles, 0);
                mesh.SetIndices(chunk.Lines, MeshTopology.Lines, 1);
                greyTriangles += chunk.Triangles.Length / 3;
                AddMesh(root, "World land " + n, mesh);
                n++;
            }
        }

        /// <summary>
        /// The grey land meshes (worker thread, pure math): each part's top face at radius + GreyLandHeight (its
        /// triangulation as given, every vertex mapped onto the sphere), walls down to the ocean sphere along its
        /// coastline rings and a thin coastline on the top edge. Chunks stay under 65000 vertices (16-bit indices) unless
        /// one part alone is larger.
        /// </summary>
        private static List<GreyChunk> BuildGreyLand(WorldLand land, float radius)
        {
            const int ChunkVertices = 65000;
            var chunks = new List<GreyChunk>();
            var positions = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            var lines = new List<int>();
            float top = radius + GreyLandHeight;
            foreach (WorldLand.LandPart part in land.parts)
            {
                int vertexCount = part.VertexCount;
                if (vertexCount < 3 || part.t == null || part.t.Length < 3) continue;
                if (positions.Count > 0 && positions.Count + vertexCount > ChunkVertices) Flush(chunks, positions, colors, triangles, lines);
                int first = positions.Count;
                for (int i = 0; i < vertexCount; i++)
                {
                    Vector2 v = part.Vertex(i);
                    positions.Add(EuropeGlobe.Direction(v.y, v.x) * top);
                    colors.Add(GreyLandColor);
                }
                for (int i = 0; i + 2 < part.t.Length; i += 3)
                {
                    int a = part.t[i], b = part.t[i + 1], c = part.t[i + 2];
                    if ((uint)a >= vertexCount || (uint)b >= vertexCount || (uint)c >= vertexCount) continue;
                    triangles.Add(first + a);
                    triangles.Add(first + b);
                    triangles.Add(first + c);
                }
                if (part.rings == null) continue;
                foreach (WorldLand.Ring r in part.rings)
                {
                    int count = r.Count;
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 pa = r.Point(i), pb = r.Point((i + 1) % count);
                        if (IsCutEdge(pa, pb)) continue;
                        // Walls are independent quads: a new chunk can start between two of them.
                        if (positions.Count + 6 > ChunkVertices) Flush(chunks, positions, colors, triangles, lines);
                        Vector3 da = EuropeGlobe.Direction(pa.y, pa.x), db = EuropeGlobe.Direction(pb.y, pb.x);
                        float dx = Mathf.DeltaAngle(pa.x, pb.x) * Mathf.Cos(pa.y * Mathf.Deg2Rad), dy = pb.y - pa.y;
                        float length = Mathf.Sqrt(dx * dx + dy * dy);
                        if (length < 1e-6f) continue;
                        int w = positions.Count;
                        positions.Add(da * top);
                        positions.Add(db * top);
                        positions.Add(db * radius);
                        positions.Add(da * radius);
                        byte shade = (byte)(84 + 22 * Mathf.Abs(dx / length));
                        for (int j = 0; j < 4; j++) colors.Add(new Color32(shade, shade, (byte)(shade - 3), 255));
                        triangles.Add(w); triangles.Add(w + 1); triangles.Add(w + 2);
                        triangles.Add(w); triangles.Add(w + 2); triangles.Add(w + 3);
                        lines.Add(positions.Count);
                        positions.Add(da * (top + 0.003f));
                        lines.Add(positions.Count);
                        positions.Add(db * (top + 0.003f));
                        colors.Add(GreyCoastColor);
                        colors.Add(GreyCoastColor);
                    }
                }
            }
            if (positions.Count > 0) Flush(chunks, positions, colors, triangles, lines);
            return chunks;
        }

        /// <summary>
        /// True for a ring segment that is not a real coast but a cut of the generator (docs/europe/WORLD_LAND.md): along
        /// the antimeridian (lon +-180) or along Antarctica's clip at lat -85, both ends within 0.01 degree of that line.
        /// It gets neither a wall nor a coastline.
        /// </summary>
        private static bool IsCutEdge(Vector2 a, Vector2 b)
        {
            const float Tolerance = 0.01f;
            bool antimeridian = Mathf.Abs(Mathf.Abs(a.x) - 180f) < Tolerance && Mathf.Abs(Mathf.Abs(b.x) - 180f) < Tolerance;
            bool southClip = Mathf.Abs(a.y + 85f) < Tolerance && Mathf.Abs(b.y + 85f) < Tolerance;
            return antimeridian || southClip;
        }

        private static void Flush(List<GreyChunk> chunks, List<Vector3> positions, List<Color32> colors, List<int> triangles, List<int> lines)
        {
            chunks.Add(new GreyChunk
            {
                Positions = positions.ToArray(),
                Colors = colors.ToArray(),
                Triangles = triangles.ToArray(),
                Lines = lines.ToArray()
            });
            positions.Clear();
            colors.Clear();
            triangles.Clear();
            lines.Clear();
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
            Quaternion lean = Quaternion.Euler(FlagTilt, 0, FlagRoll);
            Vector3 poleUp = lean * Vector3.up;

            var poleRenderer = AddRenderer(root, "Pole", poleMesh);
            poleRenderer.transform.localPosition = poleUp * (pole * 0.5f);
            poleRenderer.transform.localRotation = lean;
            poleRenderer.transform.localScale = new Vector3(0.09f, pole * 0.5f, 0.09f);

            Texture2D texture = FlagTexture(i);
            float width = texture != null ? FlagHeight * texture.width / texture.height : FlagHeight * 1.5f;
            var cloth = AddRenderer(root, "Cloth", clothMesh);
            cloth.transform.localPosition = poleUp * (pole - FlagTopGap);
            cloth.transform.localRotation = lean;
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
            renderer.GetPropertyBlock(SharedBlock);
            SharedBlock.SetColor(Tint, color);
            renderer.SetPropertyBlock(SharedBlock);
        }

        private static int CountActive(Pin[] list)
        {
            int n = 0;
            foreach (Pin pin in list) if (pin != null && pin.Root.gameObject.activeSelf) n++;
            return n;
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
