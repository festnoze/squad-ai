// Bonus level (docs/BONUS_LEVEL_PLAN.md 3g, 8 and 9): the spinning coin of the UI, the icon of the coin currency (rule
// v2.7: an all-gold "piece", never the skill credit's orange and cyan). At the first use, the same mesh and
// shader as the world coin (CoinMesh, CoinLit, CoinView.Orientation) are rendered ONCE by a temporary orthographic camera
// on layer 29 (BakeLayer, excluded from the main camera by CameraRig) into a render texture: 16 frames of one turn in a
// 4 x 4 grid, rendered at twice the cell size and box-filtered down on the CPU (no MSAA needed). The coverage of every
// pixel is measured by rendering twice, over black and over white (alpha = 1 - (white - black)), so the atlas is right
// whatever the alpha channel of the camera target holds. The atlas is a plain Texture2D kept for the session.
// CoinIcon.Add returns a RawImage on that atlas whose uvRect steps through the frames (one turn per SecondsPerTurn,
// unscaled time, so it spins on pause and results screens too), driven from Canvas.willRenderCanvases: no MonoBehaviour.
// Fallback (shader missing or unsupported, no graphics device, a blank bake): an Image of CoinView.FlatCoinSprite, the drawn
// flat gold coin (not credit.png, which stays the skill credit's icon).
// A failed bake is not retried in the session (ResetAtlas, for tests, allows it again).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public static class CoinIcon
    {
        /// <summary>The private layer of the bake camera (CameraRig removes it from the main camera's culling mask).</summary>
        public const int BakeLayer = 29;
        /// <summary>Frames of one turn, laid out in Columns x Columns cells, frame 0 at the top left, row by row.</summary>
        public const int Frames = 16;
        public const int Columns = 4;
        public const int Rows = Frames / Columns;
        /// <summary>Pixels of one atlas cell (the bake renders at Supersample times this).</summary>
        public const int CellPixels = 128;
        public const int Supersample = 2;
        /// <summary>Seconds per turn of the UI coin (the world coin's suggested speed).</summary>
        public const float SecondsPerTurn = CoinView.SecondsPerTurn;
        /// <summary>World size of a bake cell for a coin of radius 1: the coin fills CoinShare of its cell.</summary>
        public const float CellWorld = 2.2f;
        public const float CoinShare = 2f * CoinMesh.Radius / CellWorld;

        private static Texture2D atlas;
        private static bool bakeFailed;
        private static readonly List<RawImage> spinning = new List<RawImage>();
        private static bool hooked;

        /// <summary>Tests: true makes Add use the fallback (the flat gold coin) without baking.</summary>
        public static bool ForceFallback { get; set; }

        /// <summary>The baked atlas (baked at the first call), null when the bake is impossible or failed.</summary>
        public static Texture2D Atlas => EnsureAtlas() ? atlas : null;

        /// <summary>The uv rectangle of a frame in the atlas (frame 0 = spin 0, at the top left).</summary>
        public static Rect FrameRect(int frame)
        {
            frame = ((frame % Frames) + Frames) % Frames;
            int col = frame % Columns, row = frame / Columns;
            return new Rect(col / (float)Columns, (Rows - 1 - row) / (float)Rows, 1f / Columns, 1f / Rows);
        }

        /// <summary>How far the UI coin swings to each side of facing the viewer, in turns (like the coins of the field).</summary>
        public const float SwingTurns = 0.15f;
        /// <summary>Seconds of one swing of the UI coin, there and back.</summary>
        public const float SwingSeconds = 2.6f;

        /// <summary>
        /// The frame shown at a time (seconds). The coin swings around its face-on frame instead of turning fully: a full
        /// turn shows the coin edge-on, a thin line, which reads as a missing icon next to a price or a counter.
        /// </summary>
        public static int FrameAt(float seconds)
        {
            float turns = SwingTurns * Mathf.Sin(2f * Mathf.PI * seconds / SwingSeconds);
            int frame = Mathf.RoundToInt(turns * Frames);
            return ((frame % Frames) + Frames) % Frames;
        }

        /// <summary>
        /// A spinning UI coin 'size' across (the coin itself, like SkillTreeArt.AddCredit), centred in parent. Returns the
        /// RawImage's GameObject, or the flat gold coin's Image when the atlas cannot be baked.
        /// </summary>
        public static GameObject Add(Transform parent, string name, float size)
        {
            if (ForceFallback || !EnsureAtlas())
            {
                Image flat = UiKit.Img(parent, name, CoinView.FlatCoinSprite, Color.white);
                UiKit.Place(flat.rectTransform, UiKit.Center, Vector2.zero, new Vector2(size, size));
                return flat.gameObject;
            }
            RectTransform rt = UiKit.Rect(name, parent);
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.texture = atlas;
            raw.uvRect = FrameRect(FrameAt(Time.unscaledTime));
            raw.raycastTarget = false;
            float side = size / CoinShare;
            UiKit.Place(rt, UiKit.Center, Vector2.zero, new Vector2(side, side));
            spinning.Add(raw);
            if (!hooked)
            {
                hooked = true;
                Canvas.willRenderCanvases += Spin;
            }
            return rt.gameObject;
        }

        /// <summary>Bakes the atlas if it is not there yet. False when the bake is impossible or failed (not retried).</summary>
        public static bool EnsureAtlas()
        {
            if (atlas != null) return true;
            if (bakeFailed) return false;
            try
            {
                atlas = Bake();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PainterIO] CoinIcon: bake failed: " + e.Message);
                atlas = null;
            }
            if (atlas == null) bakeFailed = true;
            return atlas != null;
        }

        /// <summary>Tests: drops the atlas and the failure flag (the next use bakes again).</summary>
        public static void ResetAtlas()
        {
            Kill(atlas);
            atlas = null;
            bakeFailed = false;
        }

        // ------------------------------------------------------------------------------------------------------------

        private static void Spin()
        {
            if (spinning.Count == 0) return;
            Rect rect = FrameRect(FrameAt(Time.unscaledTime));
            for (int i = spinning.Count - 1; i >= 0; i--)
            {
                RawImage raw = spinning[i];
                if (raw == null)
                {
                    spinning.RemoveAt(i);
                    continue;
                }
                if (!raw.isActiveAndEnabled || raw.texture != atlas) continue;
                if (raw.uvRect != rect) raw.uvRect = rect;
            }
        }

        private static Texture2D Bake()
        {
            Shader shader = Resources.Load<Shader>("Shaders/" + CoinView.ShaderName);
            if (shader == null)
            {
                Debug.LogWarning("[PainterIO] CoinIcon: shader Shaders/" + CoinView.ShaderName + " missing, flat coin fallback");
                return null;
            }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;

            int cell = CellPixels * Supersample;
            int width = Columns * cell, height = Rows * cell;
            GameObject root = null;
            Material material = null;
            RenderTexture rt = null;
            Texture2D readBack = null;
            Camera camera = null;
            try
            {
                // Far from every arena; only the bake camera sees BakeLayer anyway.
                root = new GameObject("PIO_CoinBake") { hideFlags = HideFlags.HideAndDontSave };
                root.transform.SetPositionAndRotation(new Vector3(5000f, 5000f, 0f), Quaternion.identity);
                material = new Material(shader) { name = "PIO_CoinBake", renderQueue = CoinView.RenderQueue, hideFlags = HideFlags.HideAndDontSave };
                // No sweeping highlight in the atlas (it would freeze on a few frames); the spin moves the reflections.
                material.SetFloat("_Sheen", 0f);
                Mesh mesh = CoinMesh.Get();
                for (int i = 0; i < Frames; i++)
                {
                    int col = i % Columns, row = i / Columns;
                    var go = new GameObject("PIO_CoinBake" + i) { layer = BakeLayer, hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = new Vector3((col - (Columns - 1) * 0.5f) * CellWorld, ((Rows - 1) * 0.5f - row) * CellWorld, 0f);
                    go.transform.localRotation = CoinView.Orientation(i / (float)Frames);
                    go.transform.localScale = Vector3.one * (1f / CoinMesh.Radius);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    renderer.allowOcclusionWhenDynamic = false;
                }

                var cameraGo = new GameObject("PIO_CoinBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
                cameraGo.transform.SetParent(root.transform, false);
                cameraGo.transform.localPosition = new Vector3(0f, 0f, -10f);
                cameraGo.transform.localRotation = Quaternion.identity;
                camera = cameraGo.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = Rows * CellWorld * 0.5f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 30f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 1 << BakeLayer;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.useOcclusionCulling = false;
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                if (data != null)
                {
                    data.renderPostProcessing = false;
                    data.renderShadows = false;
                    data.requiresDepthOption = CameraOverrideOption.Off;
                    data.requiresColorOption = CameraOverrideOption.Off;
                    data.antialiasing = AntialiasingMode.None;
                }

                // URP 17 (render graph) needs a depth buffer on a camera's output texture.
                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "PIO_CoinBake",
                    antiAliasing = 1,
                    filterMode = FilterMode.Point,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                rt.Create();
                camera.targetTexture = rt;
                camera.aspect = width / (float)height;
                readBack = new Texture2D(width, height, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };

                // Warm-up render, thrown away: it creates the URP pipeline if nothing has rendered yet (until then a
                // "UniversalPipeline" subshader reads as unsupported), and a first render can come out wrong while the
                // shader warms up (ShaderCheck does the same).
                camera.backgroundColor = new Color(0f, 0f, 0f, 1f);
                camera.Render();
                if (!shader.isSupported)
                {
                    Debug.LogWarning("[PainterIO] CoinIcon: shader Shaders/" + CoinView.ShaderName + " unsupported, flat coin fallback");
                    return null;
                }

                Color32[] overBlack = RenderOnce(camera, rt, readBack, new Color(0f, 0f, 0f, 1f));
                Color32[] overWhite = RenderOnce(camera, rt, readBack, new Color(1f, 1f, 1f, 1f));
                camera.targetTexture = null;

                Texture2D result = Downsample(overBlack, overWhite, width, height);
                if (!LooksBaked(result))
                {
                    Debug.LogWarning("[PainterIO] CoinIcon: the bake came out blank, flat coin fallback");
                    Kill(result);
                    return null;
                }
                return result;
            }
            finally
            {
                // Immediately: the bake may run in the middle of a frame, nothing of it must reach a later render.
                if (camera != null) camera.targetTexture = null;
                Kill(root);
                Kill(material);
                Kill(readBack);
                if (rt != null)
                {
                    rt.Release();
                    Kill(rt);
                }
            }
        }

        private static void Kill(Object o)
        {
            if (o != null) Object.DestroyImmediate(o);
        }

        private static Color32[] RenderOnce(Camera camera, RenderTexture rt, Texture2D readBack, Color clear)
        {
            camera.backgroundColor = clear;
            camera.Render();
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = rt;
                readBack.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            }
            finally
            {
                RenderTexture.active = previous;
            }
            return readBack.GetPixels32();
        }

        /// <summary>
        /// Coverage per supersample from the two renders (identical where the coin is opaque, black versus white where it
        /// is absent), then a Supersample x Supersample box filter with premultiplied colors, back to straight colors.
        /// </summary>
        private static Texture2D Downsample(Color32[] overBlack, Color32[] overWhite, int width, int height)
        {
            int outWidth = width / Supersample, outHeight = height / Supersample;
            var pixels = new Color32[outWidth * outHeight];
            float samples = Supersample * Supersample;
            for (int y = 0; y < outHeight; y++)
            {
                for (int x = 0; x < outWidth; x++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    for (int sy = 0; sy < Supersample; sy++)
                    {
                        int row = (y * Supersample + sy) * width;
                        for (int sx = 0; sx < Supersample; sx++)
                        {
                            int i = row + x * Supersample + sx;
                            Color32 k = overBlack[i], w = overWhite[i];
                            float gap = ((w.r - k.r) + (w.g - k.g) + (w.b - k.b)) / (3f * 255f);
                            float coverage = Mathf.Clamp01(1f - gap);
                            // Over black, the render is the coin's color times its coverage (premultiplied).
                            r += k.r;
                            g += k.g;
                            b += k.b;
                            a += coverage;
                        }
                    }
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(a / samples) * 255f);
                    if (a < 1e-3f)
                    {
                        pixels[y * outWidth + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    pixels[y * outWidth + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(r / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(g / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(b / a), 0, 255),
                        alpha);
                }
            }
            var texture = new Texture2D(outWidth, outHeight, TextureFormat.RGBA32, false, false)
            {
                name = "PIO_CoinAtlas",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);   // kept readable (tests read the frames; 1 MB of CPU copy)
            return texture;
        }

        /// <summary>The coin covers the centre of frame 0 and leaves its cell's corners empty.</summary>
        private static bool LooksBaked(Texture2D texture)
        {
            int cell = texture.width / Columns;
            int top = texture.height - cell;   // frame 0's cell is the top left one
            float centre = texture.GetPixel(cell / 2, top + cell / 2).a;
            float corner = texture.GetPixel(1, texture.height - 2).a;
            return centre > 0.5f && corner < 0.125f;
        }
    }
}
