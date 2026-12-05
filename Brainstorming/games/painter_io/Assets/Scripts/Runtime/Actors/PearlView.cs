// Owned by B2 (actors). Contract 12.3 Pearl, Exit pop and Home arrow pulse, 23.3 debounce: the pawn head as an analytic
// bead impostor (Bead graph, visible radius HeadRadius) plus a FieldBlob neck (A = 1.0, visible radius 0.8 HeadRadius)
// that forms the necks with its thread and puddle. Squash and stretch along the velocity (1.15 / 0.9 at most), springy
// wobble on turns, a 0.15 s pop when the detach becomes visible, a 0.2 s merge squash (1.15 / 0.85) exactly on the
// Return event (only for a Return with cells or after a visible detach), and the 1.0 to 1.08 pulse at 4 Hz while chased.
// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md, biome mix): the character drawn over the bead is the one of
// GameSession.CharacterBiome(player), which may differ from the round's biome for a bot.
// 2026-12-02: the Liquid body is drawn with the shader outline of CharacterRecolor (dark tinted rim outside the silhouette,
// thin light edge inside; its sprite is a cropped full quad so the rim is not clipped), and the face turns on a sphere for
// sideways headings (see "Face perspective" below; the up / down warp is unchanged).
// 2026-12-03: five characters (Air: a soap bubble, Virus: a spiked virus, both with the Electric Face.png). Their square
// bodies are drawn smaller (bodyScale) so their ball has the on-screen radius of the Liquid and Electric balls.
// 2026-12-05: the see-through Air bubble (SeeThroughPawn) fades its neck blob out while trailing, so the ground shows
// through it (the thread also stops short of it, ThreadView.HeadGap).
using System;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class PearlView
    {
        public const float NeckRadiusFactor = 0.8f;
        public const float PopSeconds = 0.15f;
        public const float MergeSeconds = 0.2f;
        public const float MaxStretch = 1.15f;
        public const float MinStretch = 0.88f;
        public const float MovingStretch = 1.04f;
        public const float ChasePulseHz = 4f;
        public const float ChasePulseScale = 1.08f;
        public const float ShadowStrength = 0.58f;
        public const float HighlightBoost = 0.7f;

        private readonly int player;
        private readonly FieldBlobDrawer neck;
        private readonly GameObject portrait;
        private readonly SpriteRenderer portraitRenderer;
        private readonly Mesh faceMesh;
        private readonly MeshRenderer faceRenderer;
        private readonly MaterialPropertyBlock faceProperties = new MaterialPropertyBlock();
        // 40 x 40 cells: fine enough for the gaze shift inside each eye (an eye is about 9 cells wide).
        private const int FaceSegments = 40;
        private readonly Vector3[] faceVertices = new Vector3[(FaceSegments + 1) * (FaceSegments + 1)];
        private readonly Color[] faceColors = new Color[(FaceSegments + 1) * (FaceSegments + 1)];
        private static readonly string[] portraitNames = { "Liquid", "Fire", "Electric", "Air", "Virus" };
        private static readonly Sprite[] portraits = new Sprite[5];
        private static readonly Texture2D[] faces = new Texture2D[5];

        // Face centre line of each body (texture-width units, y up from the texture centre), by BiomeId. Air and Virus:
        // the ball centre plus 0.426 ball radius, the ratio of the Electric character (same Face.png).
        private static readonly float[] faceCenterY = { .09f, -.015f, .075f, .0259f + .426f * AirBall, -.0124f + .426f * VirusBall };

        // ------------------------------------------------------------------------------------------------------------
        // Body scale (2026-12-03, Air and Virus). The three first bodies are drawn at one sprite unit per texture width.
        // The Air and Virus bodies are square (1254 x 1254) and their ball fills a larger share of the image, so their
        // sprite is made smaller (pixels per unit = texture width / bodyScale) until the ball has the radius of the
        // Liquid and Electric balls (ReferenceBall); the bubble's drops and the virus spikes extend beyond it. The face
        // tables below stay in texture-width units and are multiplied by bodyScale where they are used, while the face
        // size (.60) and its travel are sprite units, shared by every body.

        /// <summary>Radius of the largest disc inscribed in the Air Body.png (texture-width units).</summary>
        private const float AirBall = .3305f;

        /// <summary>Radius of the largest disc inscribed in the Virus Body.png (texture-width units).</summary>
        private const float VirusBall = .3117f;

        /// <summary>Ball radius the new bodies are brought to (sprite units): the mean of the Liquid and Electric balls.</summary>
        private const float ReferenceBall = (.2196f + .2313f) * .5f;

        /// <summary>Sprite units per texture width of each body, by BiomeId.</summary>
        private static readonly float[] bodyScale = { 1f, 1f, 1f, ReferenceBall / AirBall, ReferenceBall / VirusBall };

        /// <summary>The portrait is drawn at radius x PortraitScale sprite units per sprite unit.</summary>
        private const float PortraitScale = 5.2f;

        /// <summary>On-screen ball radius of a character over its pearl radius (ReferenceBall x PortraitScale, about 1.17).</summary>
        public const float BallRadiusFactor = ReferenceBall * PortraitScale;

        /// <summary>
        /// With a see-through body the neck blob fades out as the head leaves its puddle (scaled by 1 - Smooth(L_render /
        /// ball radius)) and comes back over NeckFadeSeconds once home, so no colour shows under the bubble's centre.
        /// </summary>
        public const float NeckFadeSeconds = 0.15f;

        /// <summary>
        /// True when the character drawn over this player's bead is see-through: the Air soap bubble, characters on, and
        /// not a pawn the bonus level draws itself. The thread then ends ThreadView.HeadGap behind the head and the neck
        /// blob fades out while trailing (designer request 2026-12-05). Opaque pawns hide the centre and are unchanged.
        /// </summary>
        public static bool SeeThroughPawn(GameSession session, int player)
        {
            if (session == null || !SaveData.CharactersOn || session.CharacterBiome(player) != BiomeId.Air) return false;
            BonusLevelView levelView = session.IsBonusLevel ? session.LevelView : null;
            return !(levelView != null && levelView.OwnPawn != null && levelView.OwnPawn(player));
        }

        /// <summary>Sprite units per texture width of the body of this biome (1 for Liquid, Fire and Electric).</summary>
        public static float BodyScale(BiomeId biome)
        {
            int index = (int)biome;
            return index >= 0 && index < bodyScale.Length ? bodyScale[index] : 1f;
        }

        private bool detachShown;
        private float popStart = -100f;
        private float mergeStart = -100f;
        private float spring, springVelocity;
        private float lastHeading;
        private bool hasHeading;
        private float chaseClock;
        private float neckFade = 1f;

        public PearlView(int player, Transform parent, Material blobMaterial)
        {
            this.player = player;
            neck = new FieldBlobDrawer("PearlNeck" + player, parent, blobMaterial);
            portrait = new GameObject("PearlPortrait" + player);
            portrait.transform.SetParent(parent, false);
            portraitRenderer = portrait.AddComponent<SpriteRenderer>();
            portraitRenderer.sortingOrder = 31;
            portraitRenderer.enabled = false;

            var face = new GameObject("PearlFace" + player);
            face.transform.SetParent(portrait.transform, false);
            face.transform.localPosition = new Vector3(0, 0, -.001f);
            faceMesh = new Mesh { name = "PearlFaceMesh" + player };
            faceMesh.MarkDynamic();
            var uv = new Vector2[faceVertices.Length];
            var triangles = new int[FaceSegments * FaceSegments * 6];
            for (int y = 0; y <= FaceSegments; y++)
                for (int x = 0; x <= FaceSegments; x++)
                    uv[y * (FaceSegments + 1) + x] = new Vector2((float)x / FaceSegments, (float)y / FaceSegments);
            int t = 0;
            for (int y = 0; y < FaceSegments; y++)
                for (int x = 0; x < FaceSegments; x++)
                {
                    int i = y * (FaceSegments + 1) + x;
                    triangles[t++] = i; triangles[t++] = i + FaceSegments + 1; triangles[t++] = i + 1;
                    triangles[t++] = i + 1; triangles[t++] = i + FaceSegments + 1; triangles[t++] = i + FaceSegments + 2;
                }
            faceMesh.vertices = faceVertices;
            faceMesh.uv = uv;
            faceMesh.triangles = triangles;
            face.AddComponent<MeshFilter>().sharedMesh = faceMesh;
            faceRenderer = face.AddComponent<MeshRenderer>();
            faceRenderer.sharedMaterial = portraitRenderer.sharedMaterial;
            faceRenderer.sortingOrder = 32;
            faceRenderer.enabled = false;
            // The body is recolored toward the player's color (CharacterRecolor); the face keeps the default sprite material.
            Material recolor = RecolorMaterial();
            if (recolor != null) portraitRenderer.sharedMaterial = recolor;
        }

        private static Material recolorMaterial;
        private static bool recolorLoaded;
        private static readonly int RecolorId = Shader.PropertyToID("_Recolor");
        private static readonly int HuesId = Shader.PropertyToID("_Hues");
        private static readonly int ShadeId = Shader.PropertyToID("_Shade");
        private static readonly int OutlineId = Shader.PropertyToID("_Outline");
        private static readonly int OutlineSizeId = Shader.PropertyToID("_OutlineSize");
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private readonly MaterialPropertyBlock portraitProperties = new MaterialPropertyBlock();

        /// <summary>The shared CharacterRecolor material, or null when the shader is missing (the old tint is used then).</summary>
        private static Material RecolorMaterial()
        {
            if (recolorLoaded) return recolorMaterial;
            recolorLoaded = true;
            Shader shader = Resources.Load<Shader>("Shaders/CharacterRecolor");
            if (shader != null && shader.isSupported) recolorMaterial = new Material(shader) { name = "Character recolor" };
            return recolorMaterial;
        }

        /// <summary>Sets the body's recolor parameters for this player (per-biome rules of CharacterRecolor).</summary>
        private void ApplyRecolor(BiomeId biome)
        {
            CharacterRecolor.ParamsFor(biome, Palette.ColorIndexOf(player), Palette.ColorOf(player),
                out float recolor, out Vector4 hues, out Vector4 shade);
            portraitRenderer.GetPropertyBlock(portraitProperties);
            portraitProperties.SetFloat(RecolorId, recolor);
            portraitProperties.SetVector(HuesId, hues);
            portraitProperties.SetVector(ShadeId, shade);
            // The Liquid outline (CharacterRecolor.OutlineFor; zero for the other biomes). SetColor converts the sRGB rim
            // to linear in a linear project.
            Texture2D body = portraitRenderer.sprite != null ? portraitRenderer.sprite.texture : null;
            CharacterRecolor.OutlineFor(biome, Palette.ColorOf(player), body != null ? body.width : 0, body != null ? body.height : 0,
                out Vector4 outline, out Vector4 outlineSize, out Color rim);
            portraitProperties.SetVector(OutlineId, outline);
            portraitProperties.SetVector(OutlineSizeId, outlineSize);
            portraitProperties.SetColor(OutlineColorId, rim);
            portraitRenderer.SetPropertyBlock(portraitProperties);
        }

        /// <summary>
        /// Part of the Liquid Body.png kept as its sprite (texture uv): the silhouette (x 316..1219, y 81..888 px of 1536 x
        /// 1024, y up) plus a margin wider than the outline rim. The outlined sprite is a full quad (a tight mesh hugs the
        /// alpha and would clip the rim drawn outside the silhouette); the crop keeps that quad small.
        /// </summary>
        private static readonly Rect OutlinedCrop = new Rect(.175f, .035f, .65f, .885f);

        private static Sprite Portrait(BiomeId biome)
        {
            int index = (int)biome;
            if (index < 0 || index >= portraitNames.Length) return null;
            if (portraits[index] == null)
            {
                Texture2D texture = Resources.Load<Texture2D>("BiomeCharacters/" + portraitNames[index] + "/Body");
                // One texture width = bodyScale sprite units, the pivot on the texture centre.
                float pixelsPerUnit = texture != null ? texture.width / BodyScale(biome) : 100f;
                if (texture != null && CharacterRecolor.HasOutline(biome))
                {
                    // Same scale and anchor as the full image: one texture width = bodyScale local units, the pivot stays
                    // on the texture centre, so the face placement (faceBubble, faceCenterY) is unchanged.
                    float x0 = Mathf.Clamp(Mathf.Floor(OutlinedCrop.xMin * texture.width), 0f, texture.width - 1f);
                    float y0 = Mathf.Clamp(Mathf.Floor(OutlinedCrop.yMin * texture.height), 0f, texture.height - 1f);
                    float x1 = Mathf.Clamp(Mathf.Ceil(OutlinedCrop.xMax * texture.width), x0 + 1f, texture.width);
                    float y1 = Mathf.Clamp(Mathf.Ceil(OutlinedCrop.yMax * texture.height), y0 + 1f, texture.height);
                    var rect = new Rect(x0, y0, x1 - x0, y1 - y0);
                    var pivot = new Vector2((texture.width * .5f - x0) / rect.width, (texture.height * .5f - y0) / rect.height);
                    portraits[index] = Sprite.Create(texture, rect, pivot, pixelsPerUnit, 0, SpriteMeshType.FullRect);
                }
                else if (texture != null)
                    portraits[index] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(.5f, .5f), pixelsPerUnit);
            }
            return portraits[index];
        }

        private static Texture2D Face(BiomeId biome)
        {
            int index = (int)biome;
            if (index < 0 || index >= portraitNames.Length) return null;
            if (faces[index] == null)
                faces[index] = Resources.Load<Texture2D>("BiomeCharacters/" + portraitNames[index] + "/Face");
            return faces[index];
        }

        // The round bubble of each body image (centre x, centre y, safe radius) in texture-width units (multiplied by
        // bodyScale when used), by BiomeId: the largest disc inscribed in Body.png, shrunk so the features stay off the
        // liquid highlight ring, the electric glass rim and the soap bubble's iridescent rim (x .93 / x .90 / x .90) and
        // the virus membrane (x .93), then a 4 % margin for the hull below being sparse.
        private static readonly Vector3[] faceBubble =
        {
            new Vector3(.002f, .010f, .2196f * .93f * .96f),
            new Vector3(-.014f, -.088f, .247f * .96f),
            new Vector3(.002f, -.023f, .2313f * .90f * .96f),
            new Vector3(-.0036f, .0259f, AirBall * .90f * .96f),
            new Vector3(-.0116f, -.0124f, VirusBall * .93f * .96f),
        };

        // Convex hull of the opaque features (eyes, brows, mouth) of each Face.png, in texture uv, by BiomeId. Air and Virus
        // use the Electric Face.png (same file), so they share its hull.
        private static readonly Vector2[] ElectricFaceHull =
        {
            new Vector2(.209f, .438f), new Vector2(.217f, .391f), new Vector2(.229f, .362f), new Vector2(.268f, .321f),
            new Vector2(.486f, .191f), new Vector2(.510f, .191f), new Vector2(.729f, .321f), new Vector2(.768f, .362f),
            new Vector2(.783f, .403f), new Vector2(.787f, .432f), new Vector2(.775f, .750f), new Vector2(.764f, .768f),
            new Vector2(.236f, .774f), new Vector2(.217f, .744f),
        };

        private static readonly Vector2[][] faceHull =
        {
            new[] { new Vector2(.205f, .438f), new Vector2(.217f, .385f), new Vector2(.240f, .344f), new Vector2(.479f, .215f),
                new Vector2(.518f, .215f), new Vector2(.756f, .338f), new Vector2(.779f, .379f), new Vector2(.791f, .421f),
                new Vector2(.791f, .485f), new Vector2(.748f, .762f), new Vector2(.268f, .774f), new Vector2(.205f, .474f) },
            new[] { new Vector2(.256f, .462f), new Vector2(.268f, .415f), new Vector2(.295f, .374f), new Vector2(.498f, .209f),
                new Vector2(.502f, .209f), new Vector2(.701f, .368f), new Vector2(.732f, .415f), new Vector2(.740f, .444f),
                new Vector2(.744f, .491f), new Vector2(.736f, .538f), new Vector2(.678f, .715f), new Vector2(.322f, .715f),
                new Vector2(.268f, .556f), new Vector2(.256f, .503f) },
            ElectricFaceHull,
            ElectricFaceHull,
            ElectricFaceHull,
        };

        /// <summary>How far the face may slide back toward the centre to stay in the bubble before it shrinks instead.</summary>
        private const float FaceMaxContainShift = .08f;

        private readonly Vector2[] hullPoints = new Vector2[16];

        // ------------------------------------------------------------------------------------------------------------
        // Face perspective (rework 2026-12-02, shared by every biome). The old warp narrowed the LEADING side of the
        // face with u - 0.8 dx u^2 and a column height 1 - 1.1 dx u: for a full sideways heading the leading eye (u = 0.176)
        // came out 0.72 x 0.81 of its size and the trailing one 1.28 x 1.19 (enlarged), then the whole face was scaled by
        // 0.88 x 0.78 (leading eye 0.63 x 0.63), tilted (+0.10 dx u), and pushed back and shrunk to stay inside the bubble,
        // so the leading eye ended near half its size. Now the up / down part of the warp is the old one unchanged (WarpVertical), and a sideways heading turns
        // the face on a sphere (TurnSideways): each column's offset from the ball centre is an arc of a "face sphere"
        // FaceSphereFactor times the ball radius, rotated by a yaw that brings the trailing (near) eye exactly in front, then
        // projected straight down. The near eye keeps its full size, the far eye is foreshortened by cos(phi) (about 0.72
        // wide for Liquid and Electric, 0.88 for Fire, and a little shorter: FaceFarHeightShare) and its outer part fades out
        // where it goes past the ball's rim (LimbFadeFrom) instead of being shrunk. The pupils shift toward the heading
        // inside each eye (GazeShiftX / GazeShiftY). Every sideways term is weighted by |dx|, so a pure up or down heading
        // draws exactly the old face (apart from the small vertical gaze shift).

        /// <summary>Radius of the face sphere over the ball radius: above 1 the face is flatter and the far eye keeps more width.</summary>
        public static float FaceSphereFactor = 1.45f;

        /// <summary>Share of the yaw that puts the near eye exactly in front, for a full sideways heading.</summary>
        public static float FaceYawShare = 1f;

        /// <summary>Share of the far side's foreshortening also applied to its height (0 = width only).</summary>
        public static float FaceFarHeightShare = .25f;

        /// <summary>Pupil shift toward the heading, in eye radii: sideways, and up or down.</summary>
        public static float GazeShiftX = .22f, GazeShiftY = .08f;

        /// <summary>Radius (in eye radii) inside which the gaze shift is whole; it falls to 0 at the eye's rim.</summary>
        public static float GazePlateau = .35f;

        /// <summary>A turned face fades out from this share of the ball radius to the ball's rim.</summary>
        public static float LimbFadeFrom = .9f;

        // Right eye of each Face.png (the left one mirrors it), by BiomeId: centre (u, v: texture uv centred on 0.5, v scaled
        // by the texture aspect) and radius in the same units, measured on the white of the eyes. Air and Virus: the
        // Electric Face.png.
        private static readonly Vector3[] faceEye =
        {
            new Vector3(.176f, -.017f, .115f),
            new Vector3(.146f, -.005f, .095f),
            new Vector3(.177f, -.024f, .106f),
            new Vector3(.177f, -.024f, .106f),
            new Vector3(.177f, -.024f, .106f),
        };

        // Radius of the round ball of each Body.png (texture-width units, multiplied by bodyScale when used), by BiomeId:
        // the limb a turned face goes around (inside the glass rim of the Electric ball and of the soap bubble).
        private static readonly float[] faceLimb = { .2196f, .247f, .2313f * .95f, AirBall * .95f, VirusBall };

        /// <summary>
        /// The front view and the up / down part of the face warp (the old warp with no sideways component): one face point
        /// (u, v centred, v scaled by the texture aspect) for a heading whose vertical component is dy. The leading side
        /// (top when going up) is compressed and narrowed, rows bow.
        /// </summary>
        private static Vector2 WarpVertical(float u, float v, float dy, float size, float travelY, float centerY)
        {
            float vertical = Mathf.Abs(dy);
            float projectedY = v - .9f * dy * v * v;
            float rowWidth = 1f - .45f * dy * v;
            return new Vector2(size * u * rowWidth,
                centerY + travelY * dy - .10f * dy * u * u + size * projectedY * (1f - .10f * vertical));
        }

        /// <summary>
        /// A point of the (flat, contained) face turned sideways on the face sphere: its horizontal offset from the ball centre
        /// is an arc of that sphere, rotated by yaw and projected straight down; its height above the face centre line shrinks
        /// a little with the foreshortening. blend 0 returns the flat point (front view), 1 the turned one.
        /// </summary>
        public static Vector2 TurnSideways(Vector2 p, Vector2 ballCentre, float faceCentreY, float sphere, float yaw, float blend)
        {
            if (!(sphere > 1e-5f) || blend <= 0f) return p;
            float phi = Mathf.Clamp((p.x - ballCentre.x) / sphere + yaw, -1.45f, 1.45f);
            float x = Mathf.Lerp(p.x - ballCentre.x, sphere * Mathf.Sin(phi), blend);
            float height = 1f - blend * FaceFarHeightShare * (1f - Mathf.Cos(phi));
            return new Vector2(ballCentre.x + x, faceCentreY + (p.y - faceCentreY) * height);
        }

        /// <summary>
        /// The gaze shift of a face point (u, v as in WarpVertical): whole inside the plateau of the nearer eye, smoothly 0 at
        /// that eye's rim and outside it. gaze is the shift in the same units.
        /// </summary>
        private static Vector2 GazeOffset(float u, float v, Vector3 eye, Vector2 gaze)
        {
            if (!(eye.z > 1e-5f)) return Vector2.zero;
            float du = u - (u >= 0f ? eye.x : -eye.x), dv = v - eye.y;
            float r = Mathf.Sqrt(du * du + dv * dv) / eye.z;
            float t = Mathf.Clamp01((r - GazePlateau) / Mathf.Max(1e-3f, 1f - GazePlateau));
            return gaze * (1f - t * t * (3f - 2f * t));
        }

        /// <summary>Visibility of a turned face point at distance d from the ball centre (limb radius limb): 1 inside, 0 past the rim.</summary>
        public static float LimbFade(float d, float limb)
        {
            if (!(limb > 1e-5f)) return 1f;
            float t = Mathf.Clamp01((d / limb - LimbFadeFrom) / Mathf.Max(1e-3f, 1f - LimbFadeFrom));
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>
        /// The yaw (radians) of a full sideways heading for a face of this size (sprite units per texture width), right eye
        /// centre eyeU and face sphere radius: the near eye's arc, so that eye faces the camera.
        /// </summary>
        public static float FullYaw(float size, float eyeU, float sphere)
        {
            return sphere > 1e-5f ? FaceYawShare * size * Mathf.Abs(eyeU) / sphere : 0f;
        }

        private void UpdateFace(Texture2D texture, BiomeId biome, Vector2 direction, Color tint)
        {
            float aspect = (float)texture.height / texture.width;
            int b = Mathf.Clamp((int)biome, 0, faceBubble.Length - 1);
            // The fire character's flames and hands occupy more of its image than its round body. Air and Virus keep the
            // common size: their bodies are scaled so their ball matches the Liquid and Electric balls (bodyScale).
            bool fire = biome == BiomeId.Fire;
            float size = fire ? .52f : .60f;
            float travelY = fire ? .07f : .10f;
            // The body tables are in texture-width units; the face is placed in sprite units.
            float scale = bodyScale[b];
            float centerY = faceCenterY[b] * scale;
            float dy = direction.y;
            float sideways = Mathf.Clamp01(Mathf.Abs(direction.x));
            Vector3 eye = faceEye[b];
            float limb = faceLimb[b] * scale;
            float sphere = FaceSphereFactor * limb;
            float yaw = Mathf.Clamp(direction.x, -1f, 1f) * FullYaw(size, eye.x, sphere);
            var gaze = new Vector2(Mathf.Clamp(direction.x, -1f, 1f) * GazeShiftX, Mathf.Clamp(dy, -1f, 1f) * GazeShiftY) * eye.z;

            // Keep the features inside the bubble: slide the face back toward the bubble centre (up to FaceMaxContainShift),
            // then shrink it around that centre for what is still out (checked on the features' hull). Only the front and
            // up / down warp is contained (as before for those headings); a sideways turn may go past the rim, where it fades.
            Vector2[] hull = faceHull[b];
            int count = Mathf.Min(hull.Length, hullPoints.Length);
            for (int h = 0; h < count; h++)
                hullPoints[h] = WarpVertical(hull[h].x - .5f, (hull[h].y - .5f) * aspect, dy, size, travelY, centerY);
            var centre = new Vector2(faceBubble[b].x, faceBubble[b].y) * scale;
            float radius = faceBubble[b].z * scale;
            Vector2 shift = Vector2.zero;
            float budget = FaceMaxContainShift;
            for (int pass = 0; pass < 6 && budget > 1e-5f; pass++)
            {
                Vector2 farthest = Vector2.zero;
                float distance = 0f;
                for (int h = 0; h < count; h++)
                {
                    Vector2 e = hullPoints[h] + shift - centre;
                    if (e.magnitude > distance) { distance = e.magnitude; farthest = e; }
                }
                float over = distance - radius;
                if (over <= 1e-5f) break;
                float step = Mathf.Min(over, budget);
                budget -= step;
                shift -= farthest / distance * step;
            }
            float reach = 0f;
            for (int h = 0; h < count; h++) reach = Mathf.Max(reach, (hullPoints[h] + shift - centre).magnitude);
            float shrink = reach > radius ? radius / reach : 1f;
            // The face centre line after the containment (the turned face keeps its height around it).
            float faceCentreY = centre.y + (centerY + travelY * dy + shift.y - centre.y) * shrink;

            for (int y = 0; y <= FaceSegments; y++)
                for (int x = 0; x <= FaceSegments; x++)
                {
                    int i = y * (FaceSegments + 1) + x;
                    float u = (float)x / FaceSegments - .5f;
                    float v = ((float)y / FaceSegments - .5f) * aspect;
                    // The texture point (u, v) is drawn where (u, v) + gaze would be: the pupils move toward the heading.
                    Vector2 g = GazeOffset(u, v, eye, gaze);
                    Vector2 p = centre + (WarpVertical(u + g.x, v + g.y, dy, size, travelY, centerY) + shift - centre) * shrink;
                    p = TurnSideways(p, centre, faceCentreY, sphere, yaw, sideways);
                    faceVertices[i] = new Vector3(p.x, p.y, 0f);
                    float visible = 1f - sideways * (1f - LimbFade((p - centre).magnitude, limb));
                    faceColors[i] = new Color(tint.r, tint.g, tint.b, tint.a * visible);
                }
            faceMesh.vertices = faceVertices;
            faceMesh.colors = faceColors;
            faceMesh.RecalculateBounds();
            faceProperties.SetTexture("_MainTex", texture);
            faceRenderer.SetPropertyBlock(faceProperties);
        }

        /// <summary>The bead was drawn in the last frame.</summary>
        public bool WasVisible { get; private set; }

        /// <summary>Where the bead was drawn in the last frame (world).</summary>
        public Vector2 LastPosition { get; private set; }

        /// <summary>Visible radius of the bead in the last frame (world units, pulses included).</summary>
        public float LastRadius { get; private set; } = (float)Tuning.HeadRadius;

        /// <summary>True between the Return event and the end of the merge squash.</summary>
        public bool Merging(float now) => now - mergeStart < MergeSeconds;

        public void Reset()
        {
            detachShown = false;
            popStart = mergeStart = -100f;
            spring = springVelocity = 0f;
            hasHeading = false;
            WasVisible = false;
            portraitRenderer.enabled = false;
            faceRenderer.enabled = false;
            neck.Hide();
        }

        public void Hide()
        {
            WasVisible = false;
            portraitRenderer.enabled = false;
            faceRenderer.enabled = false;
            neck.Hide();
        }

        public void Destroy()
        {
            neck.Destroy();
            if (Application.isPlaying) UnityEngine.Object.Destroy(faceMesh);
            else UnityEngine.Object.DestroyImmediate(faceMesh);
            if (Application.isPlaying) UnityEngine.Object.Destroy(portrait);
            else UnityEngine.Object.DestroyImmediate(portrait);
        }

        public void OnExit(SimEvent e)
        {
            detachShown = false;
        }

        /// <summary>23.3: the merge pulse plays only for a Return with cells or after a visible detach.</summary>
        public void OnReturn(GameSession session, SimEvent e, float now)
        {
            bool cells = e.Cells != null && e.Cells.Length > 0;
            if (cells || detachShown) mergeStart = now;
            detachShown = false;
        }

        public void OnEliminated()
        {
            WasVisible = false;
            portraitRenderer.enabled = false;
            faceRenderer.enabled = false;
            neck.Hide();
        }

        public void Tick(ActorContext ctx, bool chased)
        {
            Simulation sim = ctx.Sim;
            if (player >= sim.Players.Count)
            {
                Hide();
                return;
            }
            PlayerState p = sim.Players[player];
            if (!p.Alive)
            {
                Hide();
                return;
            }
            float now = ctx.Time;
            Vector2 pos = ctx.Session.RenderPos(player);

            // 23.3: the detach (pop) starts when the trail is longer than 0.35 u or the exit lasted 0.25 s.
            if (!p.Home && !detachShown && ctx.Session.HasVisibleDetach(player))
            {
                detachShown = true;
                popStart = now;
                springVelocity += 2.2f;
            }

            // Springy wobble driven by the turn rate.
            float heading = (float)p.Heading;
            float turnRate = 0f;
            if (hasHeading && ctx.Dt > 1e-5f) turnRate = Mathf.Abs(Mathf.DeltaAngle(lastHeading * Mathf.Rad2Deg, heading * Mathf.Rad2Deg)) * Mathf.Deg2Rad / ctx.Dt;
            lastHeading = heading;
            hasHeading = true;
            float target = (MovingStretch - 1f) - Mathf.Min(0.1f, 0.011f * turnRate);
            StepSpring(target, ctx.Dt);

            float pop = Envelope(now - popStart, PopSeconds);
            float merge = Envelope(now - mergeStart, MergeSeconds);
            float stretch = 1f + spring + 0.12f * pop + 0.15f * merge;
            stretch = Mathf.Clamp(stretch, MinStretch, MaxStretch);

            float scale = 1f;
            if (chased)
            {
                chaseClock += ctx.RealDt;
                scale = 1f + (ChasePulseScale - 1f) * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * ChasePulseHz * chaseClock));
            }
            else chaseClock = 0f;

            float radius = (float)sim.Config.HeadRadius * scale;
            var dir = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
            Color color = ctx.LinearColor(player);
            // Rule v2.1 (biome mix): the character (portrait, face texture, face geometry, recolor rules) is the one of this
            // player's character biome; everything else of the round keeps the round's biome.
            BiomeId biome = ctx.Session != null ? ctx.Session.CharacterBiome(player) : BiomeTheme.Current.Id;
            // Rule v2.15 (bonus piggy level): a pawn the level draws itself (BonusLevelView.OwnPawn) shows its bead only.
            BonusLevelView levelView = ctx.Session != null && ctx.Session.IsBonusLevel ? ctx.Session.LevelView : null;
            bool ownPawn = levelView != null && levelView.OwnPawn != null && levelView.OwnPawn(player);
            Texture2D faceTexture = SaveData.CharactersOn && !ownPawn ? Face(biome) : null;
            Sprite sprite = faceTexture != null ? Portrait(biome) : null;
            portraitRenderer.sprite = sprite;
            portraitRenderer.enabled = sprite != null;
            faceRenderer.enabled = sprite != null;
            if (sprite != null)
            {
                portrait.transform.position = new Vector3(pos.x, pos.y, -0.02f);
                portrait.transform.rotation = Quaternion.identity;
                portrait.transform.localScale = Vector3.one * (radius * PortraitScale);
                if (recolorMaterial != null)
                {
                    // Recolored in the shader; the eyes and mouth stay untinted.
                    portraitRenderer.color = Color.white;
                    ApplyRecolor(biome);
                    UpdateFace(faceTexture, biome, dir, Color.white);
                }
                else
                {
                    // The old tint, without the shader (white for the characters that always keep their image).
                    portraitRenderer.color = CharacterRecolor.FallbackTint(biome, Palette.ColorIndexOf(player), Palette.ColorOf(player));
                    UpdateFace(faceTexture, biome, dir, portraitRenderer.color);
                }
            }
            else ctx.Pearls?.AddBead(pos, radius, dir, stretch, color, 1f, ShadowStrength, ctx.Lobes, HighlightBoost);

            // See-through body (Air bubble): the neck blob fades out as the head leaves its puddle, back once home.
            float neckTarget = 1f;
            if (sprite != null && !p.Home && p.Trail.Count >= 2 && SeeThroughPawn(ctx.Session, player))
            {
                float away = (float)TrailCurve.RenderLength(p, pos);
                neckTarget = Mathf.SmoothStep(1f, 0f, away / (BallRadiusFactor * radius));
            }
            neckFade = Mathf.Min(neckTarget, Mathf.MoveTowards(neckFade, neckTarget, ctx.Dt / NeckFadeSeconds));
            float neckAmplitude = 1f + 0.45f * pop + 0.6f * merge;
            if (neckFade > 0.01f) neck.Show(player, pos, radius * NeckRadiusFactor * neckFade, neckAmplitude, stretch, heading);
            else neck.Hide();

            WasVisible = true;
            LastPosition = pos;
            LastRadius = radius;
        }

        private void StepSpring(float target, float dt)
        {
            // Critically under-damped spring (about 7 Hz, damping ratio 0.35), semi-implicit Euler in small substeps.
            const float omega = 2f * Mathf.PI * 7f;
            const float k = omega * omega;
            const float c = 2f * 0.35f * omega;
            float remaining = Mathf.Min(dt, 0.1f);
            while (remaining > 1e-6f)
            {
                float h = Mathf.Min(remaining, 1f / 240f);
                springVelocity += (-k * (spring - target) - c * springVelocity) * h;
                spring += springVelocity * h;
                remaining -= h;
            }
            if (float.IsNaN(spring) || float.IsNaN(springVelocity))
            {
                spring = 0f;
                springVelocity = 0f;
            }
        }

        /// <summary>sin(pi t / duration) on [0, duration], 0 elsewhere.</summary>
        private static float Envelope(float t, float duration)
        {
            if (t < 0f || t >= duration) return 0f;
            return Mathf.Sin(Mathf.PI * t / duration);
        }
    }
}
