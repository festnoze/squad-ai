// Bonus level (docs/BONUS_LEVEL_PLAN.md 3g, 8 and 9): the world renderer of the 3D coins ("pieces"). Immediate mode over a
// pool of MeshRenderers: Begin once per frame, Draw per visible coin, End hides what was not drawn. Rule v2.7 lays thousands
// of coins, so:
// - ONE renderer per coin and ONE draw call per coin: the mesh is CoinMesh.GetField(), the coin with its soft dark halo in
//   the same index buffer (halo first), so no separate shadow object is needed;
// - every coin shares the mesh and the material (CoinLit) and a fully opaque coin carries NO MaterialPropertyBlock, so the
//   SRP Batcher keeps the per-draw cost low; only a coin that fades (a pickup pop) gets a block with its _Alpha, removed as
//   soon as it is drawn opaque again;
// - the pool grows on demand (Reserve pre-creates entries, e.g. at a level start behind the ready gate) up to MaxCoins
//   drawn per frame; renderers beyond the frame's count are disabled by End. No managed allocation per frame once the pool
//   reached its size. GPU instancing is NOT used on purpose: the project strips unused instancing variants
//   (GraphicsSettings "Instancing Variants: Strip Unused") and a runtime material never keeps them in a player build.
// - Orientation: spinTurns turns about the vertical axis (world Y, the screen's vertical), then a fixed 15 degree tilt
//   about X that turns the face up toward the key light (and shows a sliver of the lower rim).
// - Bob: CoinView lifts the coin itself, from spinTurns, so callers pass the REST position; the halo stays centred on the
//   coin (it is drawn by the coin's own draw).
// - Sweep phase: each coin is placed at z = a hash of its rest position in [0, 1); CoinLit reads it as the phase of its
//   sweeping highlight, so neighbouring coins never flash together. z changes nothing else (orthographic cameras, every
//   actor drawn with ZTest Always; coins never overlap one another).
// - Draw order: render queue 3002 (QuadBatch.QueueSplash) and sorting order 26, so a coin draws over the ground, the
//   composite, the droplets (10), the splash (20) and the fire particles (25), and under the pearls (30) and the overlays
//   (40): the pawn passes over a coin. Sorting order decides before the render queue (as for every actor batch).
// - Layer: every coin renderer is on Layer (28), seen by the main camera only (tests render without it to isolate the coins).
// - Fallback when CoinLit is missing or unsupported: a flat SpriteRenderer of a drawn gold coin (FlatCoinSprite: gold face,
//   five-point star, darker rim, never the skill credit's orange and cyan), squashed horizontally with the spin, over a soft
//   round shadow sprite.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    public sealed class CoinView
    {
        public const string ShaderName = "CoinLit";
        public const int RenderQueue = QuadBatch.QueueSplash;
        public const int SortingOrder = 26;
        public const int ShadowSortingOrder = 22;

        /// <summary>Layer of every coin renderer: in the main camera's culling mask, in no other camera's.</summary>
        public const int Layer = 28;

        /// <summary>Most coins drawn in one frame (pool cap). The widest view (about 30 x 66 u in a 9:20 portrait at zoom 1,
        /// 59 x 33 u in 16:9 landscape) holds at most about 1100 coins 1.6 u apart in a hexagonal packing.</summary>
        public const int MaxCoins = 1400;

        /// <summary>The spin speed the plan suggests to callers (seconds per turn).</summary>
        public const float SecondsPerTurn = 1.6f;
        /// <summary>Tilt of the face toward the key light (degrees about world X).</summary>
        public const float TiltDegrees = 15f;
        /// <summary>Bob amplitude as a share of the drawn radius (peak to peak).</summary>
        public const float BobShare = 0.1f;
        /// <summary>Height of the coin above the table as a share of the drawn radius (sets the fallback shadow offset).</summary>
        public const float HoverShare = 0.22f;
        /// <summary>Opacity of the fallback shadow under a fully opaque coin.</summary>
        public const float ShadowOpacity = 0.4f;
        /// <summary>Where a shadow falls per unit of height: -L.xy / L.z for the key light L = (-0.45, 0.6, 0.66).</summary>
        public static readonly Vector2 ShadowDirection = new Vector2(0.6818f, -0.9091f);

        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static Sprite flatCoin;
        private static Texture2D flatCoinTexture;

        private sealed class Entry
        {
            public Transform Coin;
            public Renderer CoinRenderer;
            public SpriteRenderer FallbackSprite;
            public Transform Shadow;
            public SpriteRenderer ShadowRenderer;
            public MaterialPropertyBlock Block;
            public bool HasBlock;
            public bool Visible;
        }

        private readonly GameObject root;
        private readonly Material material;
        private readonly Mesh mesh;
        private readonly bool fallback;
        private readonly List<Entry> pool = new List<Entry>(64);
        private Texture2D shadowTexture;
        private Sprite shadowSprite;
        private int used;
        private bool destroyed;

        public CoinView(Transform parent) : this(parent, false, true)
        {
        }

        /// <summary>Tests: forceFallback draws the flat sprite coin even when CoinLit exists.</summary>
        public CoinView(Transform parent, bool forceFallback) : this(parent, forceFallback, true)
        {
        }

        /// <summary>halo false draws the bare coin (CoinMesh.Get) without its dark halo.</summary>
        public CoinView(Transform parent, bool forceFallback, bool halo)
        {
            root = new GameObject("Coins");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            Shader shader = forceFallback ? null : Resources.Load<Shader>("Shaders/" + ShaderName);
            if (shader != null && shader.isSupported)
            {
                material = new Material(shader) { name = "PIO_Coin", renderQueue = RenderQueue };
                mesh = halo ? CoinMesh.GetField() : CoinMesh.Get();
            }
            else
            {
                fallback = true;
                if (!forceFallback) Debug.LogWarning("[PainterIO] CoinView: shader Shaders/" + ShaderName + " missing or unsupported, flat coin fallback");
                BuildShadowSprite();
            }
        }

        /// <summary>True when the coins are drawn as flat sprites (CoinLit missing, unsupported or forced off).</summary>
        public bool UsesFallback => fallback;

        /// <summary>Coins drawn since the last Begin.</summary>
        public int DrawnCount => used;

        /// <summary>Entries in the pool (renderers created so far).</summary>
        public int PoolSize => pool.Count;

        /// <summary>Coins refused since the view was built because MaxCoins were already drawn in their frame.</summary>
        public int DroppedCount { get; private set; }

        /// <summary>The coin's rotation for a spin of 'turns' turns: the spin about Y, then the tilt toward the light.</summary>
        public static Quaternion Orientation(float turns)
        {
            float t = turns - Mathf.Floor(turns);
            return Quaternion.Euler(TiltDegrees, 0f, 0f) * Quaternion.Euler(0f, t * 360f, 0f);
        }

        /// <summary>The phase of a coin's sweeping highlight in [0, 1): a hash of its rest position (stable while it bobs).</summary>
        public static float PhaseAt(Vector2 rest)
        {
            float h = Mathf.Sin(rest.x * 12.9898f + rest.y * 78.233f) * 43758.5453f;
            h -= Mathf.Floor(h);
            return h >= 0f && h < 1f ? h : 0f;
        }

        /// <summary>
        /// A flat gold coin sprite (the fallback of the 3D coin, here and in CoinIcon): gold face, a lighter five-point star,
        /// a darker rim ring. Built once.
        /// </summary>
        public static Sprite FlatCoinSprite
        {
            get
            {
                if (flatCoin == null) BuildFlatCoin();
                return flatCoin;
            }
        }

        /// <summary>Pre-creates pool entries so that 'count' coins (at most MaxCoins) can be drawn without creating renderers.</summary>
        public void Reserve(int count)
        {
            if (destroyed || root == null) return;
            count = Mathf.Min(count, MaxCoins);
            while (pool.Count < count) pool.Add(CreateEntry(pool.Count));
        }

        /// <summary>Once per frame, before the draws.</summary>
        public void Begin()
        {
            used = 0;
        }

        /// <summary>
        /// One coin at the rest position pos (world units), of face radius radius x scale, spun by spinTurns turns,
        /// with the given opacity. Nothing is drawn for a null radius or opacity, nor beyond MaxCoins in a frame.
        /// </summary>
        public void Draw(Vector2 pos, float radius, float spinTurns, float alpha = 1f, float scale = 1f)
        {
            if (destroyed || root == null) return;
            float r = radius * scale;
            alpha = Mathf.Clamp01(alpha);
            if (!(r > 1e-4f) || !(alpha > 0.002f) || float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(spinTurns)) return;
            if (used >= MaxCoins)
            {
                DroppedCount++;
                return;
            }
            Entry e = Acquire();
            float turns = spinTurns - Mathf.Floor(spinTurns);
            float bob = BobShare * r * (0.5f + 0.5f * Mathf.Sin(spinTurns * Mathf.PI));
            float width = Mathf.Abs(Mathf.Cos(turns * 2f * Mathf.PI));

            if (fallback)
            {
                Vector2 size = (Vector2)FlatCoinSprite.bounds.size;
                float sx = 2f * r * Mathf.Max(width, 0.08f) / Mathf.Max(size.x, 1e-4f);
                float sy = 2f * r / Mathf.Max(size.y, 1e-4f);
                e.Coin.SetPositionAndRotation(new Vector3(pos.x, pos.y + bob, 0f), Quaternion.identity);
                e.Coin.localScale = new Vector3(sx, sy, 1f);
                e.FallbackSprite.color = new Color(1f, 1f, 1f, alpha);
                if (e.ShadowRenderer != null)
                {
                    Vector2 shadow = pos + ShadowDirection * (HoverShare * r + bob);
                    // The shadow sprite is 1 unit across; a spinning coin casts a narrower shadow, never thinner than its rim.
                    e.Shadow.SetPositionAndRotation(new Vector3(shadow.x, shadow.y, 0f), Quaternion.identity);
                    e.Shadow.localScale = new Vector3(2.4f * r * Mathf.Max(width, 0.3f), 2.3f * r, 1f);
                    e.ShadowRenderer.color = new Color(0f, 0f, 0f, ShadowOpacity * alpha);
                }
            }
            else
            {
                e.Coin.SetPositionAndRotation(new Vector3(pos.x, pos.y + bob, PhaseAt(pos)), Orientation(turns));
                float s = r * (1f / CoinMesh.Radius);
                e.Coin.localScale = new Vector3(s, s, s);
                if (alpha < 0.999f)
                {
                    if (e.Block == null) e.Block = new MaterialPropertyBlock();
                    e.Block.SetFloat(AlphaId, alpha);
                    e.CoinRenderer.SetPropertyBlock(e.Block);
                    e.HasBlock = true;
                }
                else if (e.HasBlock)
                {
                    // Opaque again: no block, so the SRP Batcher batches it with the others.
                    e.CoinRenderer.SetPropertyBlock(null);
                    e.HasBlock = false;
                }
            }

            if (!e.Visible)
            {
                e.Visible = true;
                e.CoinRenderer.enabled = true;
                if (e.ShadowRenderer != null) e.ShadowRenderer.enabled = true;
            }
        }

        /// <summary>Hides the pooled coins not drawn since Begin.</summary>
        public void End()
        {
            for (int i = used; i < pool.Count; i++)
            {
                Entry e = pool[i];
                if (!e.Visible) continue;
                e.Visible = false;
                if (e.CoinRenderer != null) e.CoinRenderer.enabled = false;
                if (e.ShadowRenderer != null) e.ShadowRenderer.enabled = false;
            }
        }

        /// <summary>Destroys the pool, its material and its sprites (the shared mesh and the flat coin sprite stay).</summary>
        public void Destroy()
        {
            destroyed = true;
            pool.Clear();
            used = 0;
            Kill(root);
            Kill(material);
            Kill(shadowSprite);
            Kill(shadowTexture);
            shadowSprite = null;
            shadowTexture = null;
        }

        // ------------------------------------------------------------------------------------------------------------

        private Entry Acquire()
        {
            if (used < pool.Count) return pool[used++];
            Entry e = CreateEntry(pool.Count);
            pool.Add(e);
            used++;
            return e;
        }

        private Entry CreateEntry(int index)
        {
            var e = new Entry();
            if (fallback && shadowSprite != null)
            {
                var shadowGo = new GameObject("CoinShadow" + index) { layer = Layer };
                shadowGo.transform.SetParent(root.transform, false);
                e.Shadow = shadowGo.transform;
                e.ShadowRenderer = shadowGo.AddComponent<SpriteRenderer>();
                e.ShadowRenderer.sprite = shadowSprite;
                e.ShadowRenderer.sortingOrder = ShadowSortingOrder;
                Configure(e.ShadowRenderer);
                e.ShadowRenderer.enabled = false;
            }

            var coinGo = new GameObject("Coin" + index) { layer = Layer };
            coinGo.transform.SetParent(root.transform, false);
            e.Coin = coinGo.transform;
            if (fallback)
            {
                e.FallbackSprite = coinGo.AddComponent<SpriteRenderer>();
                e.FallbackSprite.sprite = FlatCoinSprite;
                e.CoinRenderer = e.FallbackSprite;
            }
            else
            {
                coinGo.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = coinGo.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                e.CoinRenderer = renderer;
            }
            e.CoinRenderer.sortingOrder = SortingOrder;
            Configure(e.CoinRenderer);
            e.CoinRenderer.enabled = false;
            return e;
        }

        private static void Configure(Renderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.allowOcclusionWhenDynamic = false;
        }

        /// <summary>A soft round shadow, 1 world unit across: opaque in its middle, smoothly fading to its edge.</summary>
        private void BuildShadowSprite()
        {
            const int size = 64;
            shadowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "PIO_CoinShadow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float t = Mathf.Clamp01((1f - d) / 0.6f);
                    float a = t * t * (3f - 2f * t);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            shadowTexture.SetPixels32(pixels);
            shadowTexture.Apply(false, true);
            // FullRect: a tight mesh would need a readable texture.
            shadowSprite = Sprite.Create(shadowTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            shadowSprite.name = "PIO_CoinShadow";
        }

        /// <summary>The drawn flat gold coin: 128 px, 1 world unit across, sRGB colors, kept for the session.</summary>
        private static void BuildFlatCoin()
        {
            const int size = 128;
            const float half = size * 0.5f;
            var pixels = new Color32[size * size];
            Color rim = new Color32(0xB8, 0x7A, 0x12, 0xFF);
            Color face = new Color32(0xF2, 0xB8, 0x2E, 0xFF);
            Color light = new Color32(0xFF, 0xE6, 0x8A, 0xFF);
            Color star = new Color32(0xFF, 0xF1, 0xB8, 0xFF);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f - half) / half, py = (y + 0.5f - half) / half;   // [-1, 1], y up
                    float d = Mathf.Sqrt(px * px + py * py);
                    float cover = Mathf.Clamp01((1f - d) * half + 0.5f);
                    if (cover <= 0f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    // Face lit from the top left, a darker rim ring, a lighter star.
                    float lit = Mathf.Clamp01(0.5f + 0.35f * (-px + py));
                    Color c = Color.Lerp(face, light, lit * 0.6f);
                    float ring = Mathf.Clamp01((d - 0.78f) * half + 0.5f);
                    c = Color.Lerp(c, rim, ring * 0.85f);
                    float inStar = Mathf.Clamp01(-StarDistance(px, py, 0.55f, 0.46f) * half + 0.5f);
                    c = Color.Lerp(c, star, inStar);
                    pixels[y * size + x] = new Color(c.r, c.g, c.b, cover);
                }
            }
            flatCoinTexture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = "PIO_FlatCoin",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            flatCoinTexture.SetPixels32(pixels);
            flatCoinTexture.Apply(true, true);
            flatCoin = Sprite.Create(flatCoinTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            flatCoin.name = "PIO_FlatCoin";
            flatCoin.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        /// <summary>Signed distance to a five-point star with a point up (the same sdStar5 as CoinLit.shader).</summary>
        private static float StarDistance(float x, float y, float radius, float inner)
        {
            const float k1x = 0.809016994375f, k1y = -0.587785252292f;
            const float k2x = -k1x, k2y = k1y;
            x = Mathf.Abs(x);
            float d1 = Mathf.Max(k1x * x + k1y * y, 0f) * 2f;
            x -= d1 * k1x;
            y -= d1 * k1y;
            float d2 = Mathf.Max(k2x * x + k2y * y, 0f) * 2f;
            x -= d2 * k2x;
            y -= d2 * k2y;
            x = Mathf.Abs(x);
            y -= radius;
            float bax = inner * -k1y, bay = inner * k1x - 1f;
            float h = Mathf.Clamp((x * bax + y * bay) / (bax * bax + bay * bay), 0f, radius);
            float qx = x - bax * h, qy = y - bay * h;
            return Mathf.Sqrt(qx * qx + qy * qy) * Mathf.Sign(y * bax - x * bay);
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
