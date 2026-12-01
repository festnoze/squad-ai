// Owned by B2 (actors). Contract 12.3 Pearl, Exit pop and Home arrow pulse, 23.3 debounce: the pawn head as an analytic
// bead impostor (Bead graph, visible radius HeadRadius) plus a FieldBlob neck (A = 1.0, visible radius 0.8 HeadRadius)
// that forms the necks with its thread and puddle. Squash and stretch along the velocity (1.15 / 0.9 at most), springy
// wobble on turns, a 0.15 s pop when the detach becomes visible, a 0.2 s merge squash (1.15 / 0.85) exactly on the
// Return event (only for a Return with cells or after a visible detach), and the 1.0 to 1.08 pulse at 4 Hz while chased.
// Rule v2.1 (docs/skills/SKILLS_CONTRACT.md, biome mix): the character drawn over the bead is the one of
// GameSession.CharacterBiome(player), which may differ from the round's biome for a bot.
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
        private const int FaceSegments = 12;
        private readonly Vector3[] faceVertices = new Vector3[(FaceSegments + 1) * (FaceSegments + 1)];
        private readonly Color[] faceColors = new Color[(FaceSegments + 1) * (FaceSegments + 1)];
        private static readonly Sprite[] portraits = new Sprite[3];
        private static readonly Texture2D[] faces = new Texture2D[3];
        private static readonly string[] portraitNames = { "Liquid", "Fire", "Electric" };
        private static readonly float[] faceCenterY = { .09f, -.015f, .075f };

        private bool detachShown;
        private float popStart = -100f;
        private float mergeStart = -100f;
        private float spring, springVelocity;
        private float lastHeading;
        private bool hasHeading;
        private float chaseClock;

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

        /// <summary>Sets the body's recolor parameters for this player (Fire / Liquid / Electric rules of CharacterRecolor).</summary>
        private void ApplyRecolor(BiomeId biome)
        {
            CharacterRecolor.ParamsFor(biome, Palette.ColorIndexOf(player), Palette.ColorOf(player),
                out float recolor, out Vector4 hues, out Vector4 shade);
            portraitRenderer.GetPropertyBlock(portraitProperties);
            portraitProperties.SetFloat(RecolorId, recolor);
            portraitProperties.SetVector(HuesId, hues);
            portraitProperties.SetVector(ShadeId, shade);
            portraitRenderer.SetPropertyBlock(portraitProperties);
        }

        private static Sprite Portrait(BiomeId biome)
        {
            int index = (int)biome;
            if (index < 0 || index >= portraitNames.Length) return null;
            if (portraits[index] == null)
            {
                Texture2D texture = Resources.Load<Texture2D>("BiomeCharacters/" + portraitNames[index] + "/Body");
                if (texture != null)
                    portraits[index] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(.5f, .5f), texture.width);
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

        // The round bubble of each body image (centre x, centre y, safe radius) in sprite local units, by BiomeId: the
        // largest disc inscribed in Body.png, shrunk so the features stay off the liquid highlight ring and the electric
        // glass rim (x .93 / x .90), then a 4 % margin for the hull below being sparse.
        private static readonly Vector3[] faceBubble =
        {
            new Vector3(.002f, .010f, .2196f * .93f * .96f),
            new Vector3(-.014f, -.088f, .247f * .96f),
            new Vector3(.002f, -.023f, .2313f * .90f * .96f),
        };

        // Convex hull of the opaque features (eyes, brows, mouth) of each Face.png, in texture uv, by BiomeId.
        private static readonly Vector2[][] faceHull =
        {
            new[] { new Vector2(.205f, .438f), new Vector2(.217f, .385f), new Vector2(.240f, .344f), new Vector2(.479f, .215f),
                new Vector2(.518f, .215f), new Vector2(.756f, .338f), new Vector2(.779f, .379f), new Vector2(.791f, .421f),
                new Vector2(.791f, .485f), new Vector2(.748f, .762f), new Vector2(.268f, .774f), new Vector2(.205f, .474f) },
            new[] { new Vector2(.256f, .462f), new Vector2(.268f, .415f), new Vector2(.295f, .374f), new Vector2(.498f, .209f),
                new Vector2(.502f, .209f), new Vector2(.701f, .368f), new Vector2(.732f, .415f), new Vector2(.740f, .444f),
                new Vector2(.744f, .491f), new Vector2(.736f, .538f), new Vector2(.678f, .715f), new Vector2(.322f, .715f),
                new Vector2(.268f, .556f), new Vector2(.256f, .503f) },
            new[] { new Vector2(.209f, .438f), new Vector2(.217f, .391f), new Vector2(.229f, .362f), new Vector2(.268f, .321f),
                new Vector2(.486f, .191f), new Vector2(.510f, .191f), new Vector2(.729f, .321f), new Vector2(.768f, .362f),
                new Vector2(.783f, .403f), new Vector2(.787f, .432f), new Vector2(.775f, .750f), new Vector2(.764f, .768f),
                new Vector2(.236f, .774f), new Vector2(.217f, .744f) },
        };

        /// <summary>How far the face may slide back toward the centre to stay in the bubble before it shrinks instead.</summary>
        private const float FaceMaxContainShift = .08f;

        private readonly Vector2[] hullPoints = new Vector2[16];

        /// <summary>
        /// One face point (u, v centred, v scaled by the texture aspect) seen on a ball turned toward the direction of travel:
        /// the leading side is compressed and narrowed on both axes, rows bow when looking up or down.
        /// </summary>
        private static Vector2 WarpFace(float u, float v, Vector2 direction, float size, float travelX, float travelY, float centerY)
        {
            float sideways = Mathf.Abs(direction.x), vertical = Mathf.Abs(direction.y);
            float projectedX = u - .8f * direction.x * u * u;
            float projectedY = v - .9f * direction.y * v * v;
            float columnHeight = 1f - 1.1f * direction.x * u;
            float rowWidth = 1f - .45f * direction.y * v;
            return new Vector2(travelX * direction.x + size * projectedX * rowWidth * (1f - .12f * sideways),
                centerY + travelY * direction.y - .035f * sideways + .10f * direction.x * u - .10f * direction.y * u * u
                + size * projectedY * columnHeight * (1f - .22f * sideways) * (1f - .10f * vertical));
        }

        private void UpdateFace(Texture2D texture, BiomeId biome, Vector2 direction, Color tint)
        {
            // Narrow the leading side in both axes; blend continuously with the front view.
            float aspect = (float)texture.height / texture.width;
            int b = Mathf.Clamp((int)biome, 0, faceBubble.Length - 1);
            // The fire character's flames and hands occupy more of its image than its round body.
            bool fire = biome == BiomeId.Fire;
            float size = fire ? .52f : .60f;
            float travelX = fire ? .08f : .12f;
            float travelY = fire ? .07f : .10f;
            float centerY = faceCenterY[b];

            // Keep the features inside the bubble: slide the face back toward the bubble centre (up to FaceMaxContainShift),
            // then shrink it around that centre for what is still out (checked on the features' hull).
            Vector2[] hull = faceHull[b];
            int count = Mathf.Min(hull.Length, hullPoints.Length);
            for (int h = 0; h < count; h++)
                hullPoints[h] = WarpFace(hull[h].x - .5f, (hull[h].y - .5f) * aspect, direction, size, travelX, travelY, centerY);
            var centre = new Vector2(faceBubble[b].x, faceBubble[b].y);
            float radius = faceBubble[b].z;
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

            for (int y = 0; y <= FaceSegments; y++)
                for (int x = 0; x <= FaceSegments; x++)
                {
                    int i = y * (FaceSegments + 1) + x;
                    float u = (float)x / FaceSegments - .5f;
                    float v = ((float)y / FaceSegments - .5f) * aspect;
                    Vector2 p = centre + (WarpFace(u, v, direction, size, travelX, travelY, centerY) + shift - centre) * shrink;
                    faceVertices[i] = new Vector3(p.x, p.y, 0f);
                    faceColors[i] = tint;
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
            Texture2D faceTexture = SaveData.CharactersOn ? Face(biome) : null;
            Sprite sprite = faceTexture != null ? Portrait(biome) : null;
            portraitRenderer.sprite = sprite;
            portraitRenderer.enabled = sprite != null;
            faceRenderer.enabled = sprite != null;
            if (sprite != null)
            {
                portrait.transform.position = new Vector3(pos.x, pos.y, -0.02f);
                portrait.transform.rotation = Quaternion.identity;
                portrait.transform.localScale = Vector3.one * (radius * 5.2f);
                if (recolorMaterial != null)
                {
                    // Recolored in the shader; the eyes and mouth stay untinted.
                    portraitRenderer.color = Color.white;
                    ApplyRecolor(biome);
                    UpdateFace(faceTexture, biome, dir, Color.white);
                }
                else
                {
                    portraitRenderer.color = Palette.ColorIndexOf(player) == 0 ? Color.white : Color.Lerp(Color.white, Palette.ColorOf(player), .55f);
                    UpdateFace(faceTexture, biome, dir, portraitRenderer.color);
                }
            }
            else ctx.Pearls?.AddBead(pos, radius, dir, stretch, color, 1f, ShadowStrength, ctx.Lobes, HighlightBoost);

            float neckAmplitude = 1f + 0.45f * pop + 0.6f * merge;
            neck.Show(player, pos, radius * NeckRadiusFactor, neckAmplitude, stretch, heading);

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
