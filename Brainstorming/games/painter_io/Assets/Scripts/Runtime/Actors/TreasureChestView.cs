// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md sections 5 and 5.2): the treasure chest of the maze in the world, built
// by TreasureMazeDriver under the level's host object (destroyed with the session).
// - The chest is a 3D model built in code (TreasureChestMesh: a planked box with rounded edges, rounded gold bands, straps
//   and rivets, a bevelled lock plate, a heap of gold with coins and gems inside, and a rounded domed lid on a hinge), drawn
//   with ChestLit.shader (key light of the composites, smooth shading, ambient occlusion, a rim light, wood grain, gold
//   glints, a dark outline; no scene light). It is turned TiltDegrees toward the camera (the game cameras are orthographic
//   and look straight down the table along +Z) and YawDegrees about its own up axis, so its top, front and right side read
//   as a volume. About 3.6 u across (ChestScale); the glow, rays, flash, sparkles, shadow and bob scale with it
//   (SizeFactor). The two meshes are shared and built once (about 1600 + 1150 triangles).
// - Around it, sprites made from TreasureChestArt (no image file): a soft gold glow under the chest that breathes, a dark
//   contact shadow, a few sparkles twinkling on it, once open a fan of light rays rising from it and a flash of light out
//   of the opening. The rays are drawn on a worker thread at the level start and uploaded when ready (they are needed only
//   at the opening); the glow, the shadow and the sparkles are small and made here.
// - Closed, the chest bobs a little and gives a short wiggle every WiggleEvery seconds, so it reads as "the thing to get" at
//   a glance, also in the opening shot of the whole maze; its gold glints.
// - Opening (TreasureChestPayout's timing, unscaled seconds since the touch, so it plays while the level is frozen): during
//   the freeze an anticipation (the chest squashes, jiggles, the lid rattles), then the lid swings open on its hinge to
//   LidOpenDegrees over LidSeconds with an ease-out and an overshoot (LidAngleAt), the chest pops up (SquashAt), light
//   bursts from inside (the inside, the heap and the lid's underside light up, a flash, the rays rise), sparkles fly out.
// Draw order (sorting orders, like every actor): glow 23, rays 24, shadow 25 under the coins (26), the body 27, the lid 28,
// the sparkles and the flash 29, all under the pawn (30): the pawn passes over the chest.
using System;
using System.Threading;
using System.Threading.Tasks;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    public sealed class TreasureChestView
    {
        public const string ShaderName = "ChestLit";
        /// <summary>World units per object unit of TreasureChestMesh (the box is 1 wide: the chest is about 3.6 u across on screen).</summary>
        public const float ChestScale = 3.15f;
        /// <summary>The chest's size against the first 3D model (ChestScale 4.5): the effects around it scale with it.</summary>
        public const float SizeFactor = ChestScale / 4.5f;
        /// <summary>The chest turns its top toward the camera by TiltDegrees and its right side by YawDegrees.</summary>
        public const float TiltDegrees = 32f, YawDegrees = 18f;
        /// <summary>The lid's angle once open, the overshoot constant of its ease-out, its rattle during the freeze (degrees).</summary>
        public const float LidOpenDegrees = 110f, LidBack = 1.4f, RattleDegrees = 6f;
        /// <summary>World diameter of the glow, closed and open (a little over SizeFactor of the first ones: easy to spot).</summary>
        public const float GlowSize = 8f, GlowOpenSize = 12f;
        /// <summary>World height of the rays fan once open; world size of the flash at its widest.</summary>
        public const float RaysSize = 8.5f, FlashSize = 6.6f;
        /// <summary>World size of an idle sparkle, of a burst one and of one twinkling around the open chest.</summary>
        public const float IdleSparkleSize = 0.75f, BurstSparkleSize = 1f, OpenSparkleSize = 0.65f;
        /// <summary>World height of the idle bob.</summary>
        public const float BobHeight = 0.08f * SizeFactor;
        public const int GlowSorting = 23, RaysSorting = 24, ShadowSorting = 25, BodySorting = 27, LidSorting = 28, SparkleSorting = 29;
        /// <summary>Sparkles twinkling on the closed chest, and flying out of it at the opening.</summary>
        public const int IdleSparkles = 6, BurstSparkles = 14;
        public const float WiggleEvery = 2.6f, WiggleSeconds = 0.42f;

        private static readonly int InnerGlowId = Shader.PropertyToID("_InnerGlow");
        private static readonly int CentreId = Shader.PropertyToID("_ChestCentre");

        private readonly GameObject root;
        private readonly Vector2 centre;
        private readonly Transform chest, hinge;
        private readonly MeshRenderer bodyRenderer, lidRenderer;
        private readonly Material material;
        private readonly bool usesShader;
        private readonly float baseDrop, mouthRise;
        private readonly SpriteRenderer glow, rays, shadow, flash;
        private readonly SpriteRenderer[] sparkles = new SpriteRenderer[IdleSparkles + BurstSparkles];
        private readonly Vector2[] sparkleDir = new Vector2[IdleSparkles + BurstSparkles];
        private readonly float[] sparklePhase = new float[IdleSparkles + BurstSparkles];
        private readonly Texture2D[] textures = new Texture2D[3];   // glow, sparkle, rays
        private readonly Sprite[] sprites = new Sprite[3];
        // The worker's result: the rays, null until drawn.
        private byte[] raysPixels;
        private Task pending;
        private bool raysReady, faultLogged;
        private float clock, lidAngle, innerGlow = -1f;

        /// <summary>Builds the chest at that world point under parent (the level's host).</summary>
        public TreasureChestView(Transform parent, Vector2 centre)
        {
            this.centre = centre;
            root = new GameObject("Treasure chest");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.position = Vector3.zero;

            // The small glow and sparkle textures here (a few thousand pixels), the rays on the worker.
            textures[0] = MakeTexture(TreasureChestArt.GlowDisc(128), 128, "PIO ChestGlow");
            textures[1] = MakeTexture(TreasureChestArt.Sparkle(64), 64, "PIO ChestSparkle");
            sprites[0] = MakeSprite(textures[0], new Vector2(0.5f, 0.5f), 128f);
            sprites[1] = MakeSprite(textures[1], new Vector2(0.5f, 0.5f), 64f);
            try
            {
                pending = Task.Run(() => Volatile.Write(ref raysPixels, TreasureChestArt.Rays(256, 9)));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] TreasureChestView: no worker (" + e.Message + "), the rays are drawn on the main thread");
                pending = null;
                raysPixels = TreasureChestArt.Rays(256, 9);
            }

            glow = Renderer("Glow", sprites[0], GlowSorting);
            rays = Renderer("Rays", null, RaysSorting);
            rays.color = new Color(1f, 1f, 1f, 0f);
            shadow = Renderer("Shadow", sprites[0], ShadowSorting);
            shadow.color = new Color(0.03f, 0.015f, 0.01f, 0.55f);

            // The 3D chest: Chest (position, squash, wiggle) > Pose (tilt and yaw) > Body, Hinge > Lid.
            Quaternion pose = Pose;
            baseDrop = BaseDrop(pose);
            mouthRise = (pose * new Vector3(0f, TreasureChestMesh.BodyHeight, 0f)).y - VisualCentre(pose);
            chest = new GameObject("Chest").transform;
            chest.SetParent(root.transform, false);
            var poseT = new GameObject("Pose").transform;
            poseT.SetParent(chest, false);
            poseT.localRotation = pose;
            Shader shader = Resources.Load<Shader>("Shaders/" + ShaderName);
            usesShader = shader != null && shader.isSupported;
            if (!usesShader)
            {
                Debug.LogWarning("[PainterIO] TreasureChestView: shader Shaders/" + ShaderName + " missing or unsupported, unlit chest");
                shader = Shader.Find("Sprites/Default");
            }
            if (shader != null)
            {
                material = new Material(shader) { name = "PIO_Chest", renderQueue = QuadBatch.QueueSplash, hideFlags = HideFlags.HideAndDontSave };
                material.SetVector(CentreId, new Vector4(centre.x, centre.y + mouthRise * ChestScale * 0.5f, ChestScale * 1.2f, 0f));
            }
            bodyRenderer = MeshPart("Body", poseT, TreasureChestMesh.Body, BodySorting);
            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(poseT, false);
            hinge.localPosition = TreasureChestMesh.HingeOffset;
            lidRenderer = MeshPart("Lid", hinge, TreasureChestMesh.Lid, LidSorting);

            flash = Renderer("Flash", sprites[0], SparkleSorting);
            flash.color = new Color(1f, 0.95f, 0.8f, 0f);
            var rng = new System.Random(1234);
            for (int k = 0; k < sparkles.Length; k++)
            {
                sparkles[k] = Renderer("Sparkle" + k, sprites[1], SparkleSorting);
                sparkles[k].color = new Color(1f, 1f, 1f, 0f);
                float a = (float)(rng.NextDouble() * Math.PI * 2.0);
                sparkleDir[k] = SizeFactor * (k < IdleSparkles
                    ? new Vector2((float)(rng.NextDouble() * 2.0 - 1.0) * 2.1f, (float)(rng.NextDouble() * 2.6 - 1.4))
                    : new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.8f + 0.35f) * (3.5f + (float)rng.NextDouble() * 3f));
                sparklePhase[k] = (float)rng.NextDouble();
            }
            UploadRays();
            Place(0f, 0f, 0f, Vector2.one);
            SetLid(0f);
            SetInnerGlow(0f);
        }

        /// <summary>The rotation of the chest model: its top toward the camera, then its right side.</summary>
        public static Quaternion Pose => Quaternion.Euler(-TiltDegrees, 0f, 0f) * Quaternion.Euler(0f, YawDegrees, 0f);

        /// <summary>The lid's angle now (degrees, 0 closed), for tests.</summary>
        public float LidAngle => lidAngle;

        /// <summary>True when the chest is drawn with ChestLit (false: the unlit fallback).</summary>
        public bool UsesShader => usesShader;

        /// <summary>Triangles of the chest (body and lid), for tests.</summary>
        public static int TriangleCount => (int)(TreasureChestMesh.Body.GetIndexCount(0) + TreasureChestMesh.Lid.GetIndexCount(0)) / 3;

        /// <summary>The body and lid renderers (tests).</summary>
        public MeshRenderer BodyRenderer => bodyRenderer;
        public MeshRenderer LidRenderer => lidRenderer;

        /// <summary>True when everything is ready (the rays uploaded; the chest itself is built at once).</summary>
        public bool FramesReady => raysReady;

        /// <summary>True once the closed chest is on screen (at once: the mesh is built in the constructor).</summary>
        public bool ClosedReady => bodyRenderer != null;

        /// <summary>Tests and the shot: waits for the worker (at most 10 s) and uploads the rays now.</summary>
        public void CompleteFrames()
        {
            try
            {
                if (pending != null) pending.Wait(10000);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] TreasureChestView: the rays could not be drawn: " + e.Message);
            }
            UploadRays();
        }

        /// <summary>
        /// The lid's angle (degrees) at sequence time t (unscaled seconds since the touch; 0 while t is negative): it rattles
        /// a little during the freeze, then opens to LidOpenDegrees over TreasureChestPayout.LidSeconds with an ease-out
        /// that overshoots (about 7 %) and settles exactly at LidOpenDegrees.
        /// </summary>
        public static float LidAngleAt(float t)
        {
            if (!(t > 0f)) return 0f;
            float freeze = (float)TreasureChestPayout.FreezeSeconds;
            if (t < freeze)
            {
                float u = t / freeze;
                return RattleDegrees * Mathf.Abs(Mathf.Sin(u * Mathf.PI * 3f)) * u;
            }
            float v = Mathf.Clamp01((t - freeze) / (float)TreasureChestPayout.LidSeconds);
            float w = v - 1f;
            return LidOpenDegrees * (1f + (LidBack + 1f) * w * w * w + LidBack * w * w);
        }

        /// <summary>The chest's squash at sequence time t (x, y scale): squashed during the freeze, a pop up as the lid opens.</summary>
        public static Vector2 SquashAt(float t)
        {
            if (!(t > 0f)) return Vector2.one;
            float freeze = (float)TreasureChestPayout.FreezeSeconds;
            if (t < freeze)
            {
                float k = Mathf.Sin(t / freeze * Mathf.PI * 0.5f) * 0.1f;
                return new Vector2(1f + 0.6f * k, 1f - k);
            }
            float w = (t - freeze) / 0.32f;
            if (w >= 1f) return Vector2.one;
            // From the squash (1.06, 0.9) to a stretch and back to rest.
            float pop = Mathf.Sin(w * Mathf.PI) * (1f - w) * 0.16f;
            float rest = (1f - w) * (1f - w) * (1f - w);
            return new Vector2(1f + 0.06f * rest - 0.5f * pop, 1f - 0.1f * rest + pop);
        }

        /// <summary>
        /// One frame. sequence: unscaled seconds since the opening, negative while closed. Uses unscaled dt for the idle
        /// animation (it keeps living during the pause and the results).
        /// </summary>
        public void Tick(float dt, float sequence)
        {
            if (root == null) return;
            clock += Mathf.Max(0f, dt);
            UploadRays();
            if (sequence < 0f)
            {
                // Closed: bob, breathe, a short wiggle now and then, sparkles twinkling on the lid and the gold.
                float w = Mathf.Repeat(clock, WiggleEvery);
                float wiggle = w < WiggleSeconds ? Mathf.Sin(w / WiggleSeconds * Mathf.PI * 4f) * (1f - w / WiggleSeconds) : 0f;
                float bob = BobHeight * (0.5f + 0.5f * Mathf.Sin(clock * 2.3f));
                float s = 1f + 0.03f * Mathf.Abs(wiggle);
                Place(0f, bob, 4f * wiggle, new Vector2(s, s));
                SetLid(0f);
                SetInnerGlow(0f);
                float breathe = 0.5f + 0.5f * Mathf.Sin(clock * 2.2f);
                SetGlow(GlowSize * (0.95f + 0.08f * breathe), 0.42f + 0.18f * breathe);
                rays.color = new Color(1f, 1f, 1f, 0f);
                flash.color = new Color(1f, 0.95f, 0.8f, 0f);
                for (int k = 0; k < sparkles.Length; k++)
                {
                    if (k >= IdleSparkles)
                    {
                        sparkles[k].color = new Color(1f, 1f, 1f, 0f);
                        continue;
                    }
                    float u = Mathf.Repeat(clock * 0.7f + sparklePhase[k], 1f);
                    float sp = u < 0.35f ? Mathf.Sin(u / 0.35f * Mathf.PI) : 0f;
                    SetSparkle(k, centre + sparkleDir[k], IdleSparkleSize * sp, sp, clock * 90f);
                }
                return;
            }

            float t = sequence;
            const float freeze = (float)TreasureChestPayout.FreezeSeconds;
            // Anticipation: a jiggle during the freeze; the squash and pop of SquashAt; the lid of LidAngleAt.
            float calm = t < freeze ? 1f - t / freeze : 0f;
            float jiggle = Mathf.Sin(t * 62f) * 3.5f * calm;
            float shake = Mathf.Sin(t * 70f) * 0.08f * SizeFactor * calm;
            Place(shake, 0f, jiggle, SquashAt(t));
            SetLid(LidAngleAt(t));
            float lid = Mathf.Clamp01((t - freeze) / (float)TreasureChestPayout.LidSeconds);
            float eased = 1f - (1f - lid) * (1f - lid);
            // Light from inside: a glimmer through the rattling lid, then full as it opens, then a slow pulse.
            float glowPulse = 0.5f + 0.5f * Mathf.Sin(clock * 3.1f);
            float inner = t < freeze ? 0.25f * (lidAngle / RattleDegrees) : Mathf.Clamp01((t - freeze) / 0.25f) * (0.8f + 0.2f * glowPulse);
            SetInnerGlow(inner);
            float flare = Mathf.Clamp01(t / 0.3f);
            SetGlow(Mathf.Lerp(GlowSize, GlowOpenSize, eased) * (1f + 0.04f * glowPulse), Mathf.Lerp(0.55f, 0.95f, flare));
            Vector2 mouth = Mouth;
            // The flash: out of the opening as the lid passes about a third of its way, widening and fading over 0.5 s.
            float ft = (t - freeze - 0.08f) / 0.5f;
            if (ft > 0f && ft < 1f)
            {
                float fs = FlashSize * (0.25f + 0.75f * (1f - (1f - ft) * (1f - ft)));
                flash.transform.position = new Vector3(mouth.x, mouth.y, 0f);
                flash.transform.localScale = new Vector3(fs, fs * 0.8f, 1f);
                flash.color = new Color(1f, 0.95f, 0.8f, Mathf.Clamp01((1f - ft) * 1.4f) * Mathf.Clamp01(ft * 8f));
            }
            else flash.color = new Color(1f, 0.95f, 0.8f, 0f);
            // Rays rise from the opening, sway a little and keep pulsing.
            float rise = Mathf.Clamp01((t - freeze - 0.08f) / 0.45f);
            Transform rt = rays.transform;
            rt.position = new Vector3(mouth.x, mouth.y, 0f);
            rt.localRotation = Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(clock * 0.9f));
            float raysScale = RaysSize * (0.4f + 0.6f * (1f - (1f - rise) * (1f - rise))) * (1f + 0.03f * glowPulse);
            rt.localScale = new Vector3(raysScale, raysScale, 1f);
            rays.color = new Color(1f, 1f, 1f, rise * (0.75f + 0.25f * glowPulse));
            // Sparkles: the idle ones fade, the burst flies out of the opening.
            for (int k = 0; k < sparkles.Length; k++)
            {
                if (k < IdleSparkles)
                {
                    sparkles[k].color = new Color(1f, 1f, 1f, 0f);
                    continue;
                }
                float st = t - freeze - 0.05f * (k - IdleSparkles) * 0.3f;
                float u = Mathf.Clamp01(st / 0.9f);
                if (st < 0f || u >= 1f)
                {
                    // Afterwards a slow twinkle around the open chest.
                    float v = Mathf.Repeat(clock * 0.8f + sparklePhase[k], 1f);
                    float s2 = st >= 0f && v < 0.3f ? Mathf.Sin(v / 0.3f * Mathf.PI) : 0f;
                    SetSparkle(k, mouth + sparkleDir[k] * 0.6f + new Vector2(0f, 0.3f * SizeFactor), OpenSparkleSize * s2, s2, clock * 120f);
                    continue;
                }
                float e = 1f - (1f - u) * (1f - u);
                SetSparkle(k, mouth + sparkleDir[k] * e, BurstSparkleSize * (1f - u * 0.6f), 1f - u * u, clock * 200f);
            }
        }

        /// <summary>Destroys the objects, the material, the sprites and the textures, and drops the worker's result (the meshes are shared).</summary>
        public void Destroy()
        {
            pending = null;
            raysPixels = null;
            for (int k = 0; k < sprites.Length; k++)
            {
                Kill(sprites[k]);
                sprites[k] = null;
            }
            for (int k = 0; k < textures.Length; k++)
            {
                Kill(textures[k]);
                textures[k] = null;
            }
            Kill(material);
            Kill(root);
        }

        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The world point of the opening's centre (the rays and the flash start there).</summary>
        private Vector2 Mouth => new Vector2(chest.position.x, centre.y + mouthRise * ChestScale);

        /// <summary>Height (object units, on screen) of the middle of the closed chest above its base centre.</summary>
        private static float VisualCentre(Quaternion pose)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            float hw = TreasureChestMesh.HalfWidth, hd = TreasureChestMesh.HalfDepth;
            float top = TreasureChestMesh.BodyHeight + TreasureChestMesh.LidStraight + TreasureChestMesh.LidDome;
            float band = TreasureChestMesh.BodyHeight + TreasureChestMesh.LidStraight;
            // The box's base corners, the lid's straight band corners and the top of its dome, on both sides.
            for (int k = 0; k < 10; k++)
            {
                float x = (k & 1) == 0 ? -hw : hw;
                int corner = k >> 1;
                float front = -hd - TreasureChestMesh.LidOverhang;
                Vector3 p = corner == 0 ? new Vector3(x, 0f, -hd) : corner == 1 ? new Vector3(x, 0f, hd)
                          : corner == 2 ? new Vector3(x, band, front) : corner == 3 ? new Vector3(x, band, hd) : new Vector3(x, top, 0f);
                float y = (pose * p).y;
                lo = Mathf.Min(lo, y);
                hi = Mathf.Max(hi, y);
            }
            return 0.5f * (lo + hi);
        }

        /// <summary>World drop from the chest's centre (the touch point) to its base centre, for ChestScale.</summary>
        private static float BaseDrop(Quaternion pose) => VisualCentre(pose) * ChestScale;

        /// <summary>The chest at the centre moved by (dx, dy), turned by angle about the view axis, squashed by scale (about its base).</summary>
        private void Place(float dx, float dy, float angle, Vector2 scale)
        {
            chest.position = new Vector3(centre.x + dx, centre.y - baseDrop + dy, 0f);
            chest.localRotation = Quaternion.Euler(0f, 0f, angle);
            chest.localScale = new Vector3(ChestScale * scale.x, ChestScale * scale.y, ChestScale);
            // The contact shadow stays on the table, a little smaller and lighter as the chest rises.
            float lift = Mathf.Clamp01(dy / 0.3f);
            Transform s = shadow.transform;
            s.position = new Vector3(centre.x + 0.25f * SizeFactor + dx * 0.5f, centre.y - baseDrop - 0.1f * SizeFactor, 0f);
            float w = ChestScale * 1.45f * scale.x * (1f - 0.1f * lift);
            s.localScale = new Vector3(w, w * 0.32f, 1f);
            shadow.color = new Color(0.03f, 0.015f, 0.01f, 0.55f * (1f - 0.3f * lift));
        }

        private void SetLid(float degrees)
        {
            lidAngle = degrees;
            if (hinge != null) hinge.localRotation = Quaternion.Euler(degrees, 0f, 0f);
        }

        private void SetInnerGlow(float value)
        {
            if (material == null || Mathf.Abs(value - innerGlow) < 1e-3f) return;
            innerGlow = value;
            material.SetFloat(InnerGlowId, value);
        }

        private void SetGlow(float size, float alpha)
        {
            Transform t = glow.transform;
            t.position = new Vector3(centre.x, centre.y + 0.4f * SizeFactor, 0f);
            t.localScale = new Vector3(size, size * 0.86f, 1f);
            glow.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        }

        private void SetSparkle(int k, Vector2 pos, float size, float alpha, float angle)
        {
            SpriteRenderer s = sparkles[k];
            s.transform.position = new Vector3(pos.x, pos.y, 0f);
            s.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            float z = Mathf.Max(0.001f, size);
            s.transform.localScale = new Vector3(z, z, 1f);
            s.color = new Color(1f, 0.97f, 0.85f, Mathf.Clamp01(alpha));
        }

        /// <summary>Uploads the rays once the worker has drawn them.</summary>
        private void UploadRays()
        {
            if (pending != null && pending.IsFaulted && !faultLogged)
            {
                faultLogged = true;
                Exception e = pending.Exception != null ? pending.Exception.GetBaseException() : null;
                Debug.LogWarning("[PainterIO] TreasureChestView: the rays could not be drawn: " + (e != null ? e.Message : "?"));
            }
            if (raysReady) return;
            byte[] r = Volatile.Read(ref raysPixels);
            if (r == null) return;
            textures[2] = MakeTexture(r, 256, "PIO ChestRays");
            sprites[2] = MakeSprite(textures[2], new Vector2(0.5f, 0f), 256f);
            rays.sprite = sprites[2];
            raysPixels = null;
            raysReady = true;
        }

        private MeshRenderer MeshPart(string name, Transform parent, Mesh mesh, int sorting)
        {
            var go = new GameObject(name) { layer = 0 };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.sortingOrder = sorting;
            Configure(r);
            return r;
        }

        private SpriteRenderer Renderer(string name, Sprite sprite, int sorting)
        {
            var go = new GameObject(name) { layer = 0 };
            go.transform.SetParent(root.transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.sortingOrder = sorting;
            Configure(r);
            return r;
        }

        private static void Configure(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;
        }

        /// <summary>A sRGB texture with mipmaps from art pixels (rows bottom up), not readable once uploaded.</summary>
        private static Texture2D MakeTexture(byte[] pixels, int size, string name)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixelData(pixels, 0);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>A sprite of the whole texture, 1 world unit across (scaled by its renderer's transform).</summary>
        private static Sprite MakeSprite(Texture2D tex, Vector2 pivot, float pixelsPerUnit)
        {
            Sprite s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, pixelsPerUnit, 0, SpriteMeshType.FullRect);
            s.name = tex.name;
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
