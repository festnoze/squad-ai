// Owned by BI (wave B-2). Contract 25.1: the small animated preview of each biome card in the menu, painted in C# into a
// tiny texture (no asset, no extra shader): a glossy liquid puddle with a bobbing pearl (Liquide), an ember bed with
// licking flames (Feu), a neon plasma field on a hex circuit with a flickering arc (Électricité), a bank of drifting mist
// with a bobbing soap bubble (Air) and a breathing colony of packed cells beside a small spiked cell (Virus). Colors come
// from the biome's theme. Wave C (perf-08): MenuScreen repaints only the selected card's tile (15 times per second) while
// the menu is visible; the other cards keep a still frame. The rounded-corner alpha mask is computed once for all tiles.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class BiomePreview
    {
        public const int Width = 128;
        public const int Height = 80;
        public const int CornerRadius = 12;

        private static byte[] cornerMask;

        private readonly BiomeId biome;
        private readonly Texture2D texture;
        private readonly Color32[] pixels = new Color32[Width * Height];

        /// <summary>Paint calls since construction (the constructor's first frame included). Tests count repaints with it.</summary>
        internal int PaintCount { get; private set; }

        public BiomePreview(BiomeId biome)
        {
            this.biome = biome;
            texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "PIO BiomePreview " + biome,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            Sprite = Sprite.Create(texture, new Rect(0, 0, Width, Height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            Sprite.name = texture.name;
            Paint(0f);
        }

        public BiomeId Biome => biome;

        public Sprite Sprite { get; }

        /// <summary>Repaints the tile for the animation time t (seconds) and uploads it.</summary>
        public void Paint(float t)
        {
            PaintCount++;
            BiomeTheme theme = BiomeTheme.Get(biome);
            switch (biome)
            {
                case BiomeId.Fire: PaintFire(theme, t); break;
                case BiomeId.Electric: PaintElectric(theme, t); break;
                case BiomeId.Air: PaintAir(theme, t); break;
                case BiomeId.Virus: PaintVirus(theme, t); break;
                default: PaintLiquid(theme, t); break;
            }
            RoundCorners();
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
        }

        public void Destroy()
        {
            if (Sprite != null) UnityEngine.Object.Destroy(Sprite);
            if (texture != null) UnityEngine.Object.Destroy(texture);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Liquide: a glossy coral puddle (two metaballs) lit from the upper left with a soft lower-right shadow, and a
        // teal pearl orbiting next to it with a thin thread back to the puddle.

        private void PaintLiquid(BiomeTheme th, float t)
        {
            Color ground = th.Ground, puddle = th.PlayerColors[0], pearlC = th.PlayerColors[1];
            float wob = Mathf.Sin(t * 2.1f) * 1.2f;
            Vector2 a = new Vector2(46f, 38f), b = new Vector2(66f + wob, 46f);
            float ang = t * 1.6f;
            Vector2 pearl = new Vector2(98f + Mathf.Cos(ang) * 10f, 40f + Mathf.Sin(ang) * 14f);
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    float grain = (Hash(x * 7 + y * 131) - 0.5f) * 0.03f;
                    Color c = ground * (1f + grain);
                    // Shadow of the puddle and the pearl (offset to the lower right).
                    float fs = Field(x - 3f, y + 4f, a, b);
                    float ds = Vector2.Distance(new Vector2(x - 2f, y + 3f), pearl);
                    float shadow = Mathf.Max(Smooth(0.7f, 1.1f, fs) * 0.45f, (1f - Smooth(6f, 9f, ds)) * 0.4f);
                    c *= 1f - shadow;
                    // Puddle.
                    float f = Field(x, y, a, b);
                    if (f > 0.75f)
                    {
                        float cover = Smooth(0.95f, 1.05f, f);
                        float gx = Field(x + 1, y, a, b) - Field(x - 1, y, a, b);
                        float gy = Field(x, y + 1, a, b) - Field(x, y - 1, a, b);
                        float rim = 1f - Smooth(1.0f, 1.9f, f);
                        var n = new Vector3(-gx * 6f * rim, -gy * 6f * rim, 1f).normalized;
                        Color shaded = Shade(puddle, n);
                        c = Color.Lerp(c, shaded, cover);
                    }
                    // Thread from the puddle edge to the pearl.
                    float dl = SegmentDistance(new Vector2(x, y), new Vector2(76f, 44f), pearl);
                    if (dl < 2.4f) c = Color.Lerp(c, Shade(pearlC, new Vector3(0f, 0f, 1f)), 1f - Smooth(1.4f, 2.4f, dl));
                    // Pearl.
                    float dp = Vector2.Distance(new Vector2(x, y), pearl);
                    if (dp < 7.5f)
                    {
                        Vector2 q = (new Vector2(x, y) - pearl) / 7f;
                        float z = Mathf.Sqrt(Mathf.Max(0f, 1f - q.sqrMagnitude));
                        c = Color.Lerp(c, Shade(pearlC, new Vector3(q.x, q.y, z)), 1f - Smooth(6.5f, 7.5f, dp));
                    }
                    pixels[y * Width + x] = c;
                }
            }
        }

        private static float Field(float x, float y, Vector2 a, Vector2 b)
        {
            float da = (x - a.x) * (x - a.x) + (y - a.y) * (y - a.y);
            float db = (x - b.x) * (x - b.x) + (y - b.y) * (y - b.y);
            return 380f / Mathf.Max(1f, da) + 260f / Mathf.Max(1f, db);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Feu: charred stone with faint cracks, a bed of breathing embers (cellular crust) and flame tongues licking up
        // from its edge, hot core near the coals.

        private void PaintFire(BiomeTheme th, float t)
        {
            Color ground = th.Ground, flame = th.PlayerColors[0], core = th.SecondaryColors[0];
            Color crust = Color.Lerp(ground, flame, 0.15f) * 0.6f;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    float crack = Mathf.Abs(Noise(x * 0.09f, y * 0.09f) - 0.5f) < 0.02f ? 0.06f : 0f;
                    Color c = ground * (1f + (Hash(x * 3 + y * 977) - 0.5f) * 0.05f) + new Color(crack, crack * 0.5f, 0f, 0f);
                    // Ember bed: an ellipse in the lower part of the tile.
                    float ex = (x - 64f) / 50f, ey = (y - 26f) / 20f;
                    float bed = ex * ex + ey * ey;
                    float edgeNoise = (Noise(x * 0.12f, t * 0.8f) - 0.5f) * 0.25f;
                    if (bed < 1f + edgeNoise)
                    {
                        // Cellular coals: bright cells with a dark crust between them, breathing slowly.
                        float cell = Cellular(x * 0.16f, y * 0.16f);
                        float breathe = 0.75f + 0.25f * Mathf.Sin(t * 2.2f + x * 0.05f);
                        float glow = Mathf.Clamp01((cell - 0.18f) * 2.2f) * breathe;
                        Color coal = Color.Lerp(crust, Color.Lerp(flame, core, glow * 0.6f), glow);
                        c = Color.Lerp(c, coal, Smooth(1f + edgeNoise, 0.85f + edgeNoise, bed));
                    }
                    // Flames above the bed edge (screen up = +y in the texture).
                    float top = 26f + 20f * Mathf.Sqrt(Mathf.Max(0f, 1f - ex * ex));
                    float h = y - top + 4f;
                    if (h > 0f && Mathf.Abs(ex) < 1.05f)
                    {
                        float warp = Noise(x * 0.07f, y * 0.05f - t * 2.4f);
                        float tongue = Noise(x * 0.18f + warp * 1.6f, y * 0.09f - t * 3.4f);
                        float height = 26f * tongue * (1f - Mathf.Abs(ex) * 0.6f);
                        float k = Mathf.Clamp01(1f - h / Mathf.Max(1f, height));
                        if (k > 0f)
                        {
                            Color fc = Color.Lerp(flame, core, k * k);
                            c = Color.Lerp(c, fc, Smooth(0f, 0.35f, k));
                        }
                    }
                    pixels[y * Width + x] = c;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Électricité: blue-black board with a faint hex circuit grid, a neon plasma field with a flowing hex pattern and
        // a bright rim, and a jagged arc that hops along the border.

        private void PaintElectric(BiomeTheme th, float t)
        {
            Color ground = th.Ground, neon = th.PlayerColors[1], core = th.SecondaryColors[1];
            int step = Mathf.FloorToInt(t * 12f);
            float arcAngle = Hash(step * 17 + 3) * Mathf.PI * 2f;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    float hex = HexEdge(x / 9f, y / 9f);
                    Vector2 p = new Vector2(x - 60f, y - 40f);
                    float r = new Vector2(p.x / 38f, p.y / 26f).magnitude;
                    float near = 1f - Smooth(1f, 1.8f, r);
                    Color c = ground + neon * (Smooth(0.9f, 1f, hex) * (0.05f + 0.12f * near));
                    if (r < 1.06f)
                    {
                        float flow = HexEdge(x / 7f + t * 0.6f, y / 7f - t * 0.3f);
                        Color field = Color.Lerp(neon * 0.55f, neon, Smooth(0.85f, 1f, flow) * 0.6f);
                        float rimK = Smooth(0.82f, 1f, r);
                        float crawl = Noise(Mathf.Atan2(p.y, p.x) * 5f + t * 6f, r * 3f);
                        field = Color.Lerp(field, Color.Lerp(neon, core, 0.6f), rimK * (0.6f + 0.4f * crawl));
                        c = Color.Lerp(c, field, 1f - Smooth(1f, 1.06f, r));
                    }
                    // Arc: a jagged lightning bolt from the rim outward, redrawn 12 times per second.
                    Vector2 start = new Vector2(Mathf.Cos(arcAngle) * 38f, Mathf.Sin(arcAngle) * 26f);
                    Vector2 end = start * 1.45f + new Vector2(Hash(step * 5 + 1) - 0.5f, Hash(step * 5 + 2) - 0.5f) * 20f;
                    float d = JaggedDistance(p, start, end, step);
                    if (d < 3.5f)
                    {
                        float k = 1f - Smooth(0.6f, 3.5f, d);
                        c = Color.Lerp(c, d < 1.0f ? Color.white : Color.Lerp(neon, core, 0.5f), k);
                    }
                    pixels[y * Width + x] = c;
                }
            }
        }

        private static float JaggedDistance(Vector2 p, Vector2 a, Vector2 b, int step)
        {
            const int segments = 5;
            Vector2 prev = a;
            Vector2 dir = b - a;
            Vector2 normal = new Vector2(-dir.y, dir.x).normalized;
            float best = float.MaxValue;
            for (int k = 1; k <= segments; k++)
            {
                float u = k / (float)segments;
                Vector2 next = Vector2.Lerp(a, b, u);
                if (k < segments) next += normal * ((Hash(step * 31 + k * 7) - 0.5f) * 9f);
                best = Mathf.Min(best, SegmentDistance(p, prev, next));
                prev = next;
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Air: a dusk sky (a touch lighter toward the top) with a faint lilac wisp drifting high up, a bank of teal mist
        // rolling slowly to the left with puffy lit tops in the pale sky accent, a soap bubble bobbing over the bank (pale
        // inside, a thin iridescent rim whose hues run around it, two white glints) and a tiny bubble rising on the left.

        private void PaintAir(BiomeTheme th, float t)
        {
            Color ground = th.Ground, mist = th.PlayerColors[1], wisp = th.PlayerColors[3], accent = th.UiAccent;
            Color sky = Color.Lerp(ground, accent, 0.12f);
            Color mistDeep = Color.Lerp(ground, mist, 0.5f), mistLit = Color.Lerp(mist, accent, 0.55f);
            const float bubbleR = 13f;
            Vector2 bubble = new Vector2(88f + Mathf.Sin(t * 0.9f) * 4f, 50f + Mathf.Sin(t * 1.7f) * 5f);
            Vector2 tiny = new Vector2(30f + Mathf.Sin(t * 1.3f) * 4f, Mod(t * 9f, 100f) - 10f);
            float swirl = t * 0.35f;
            for (int y = 0; y < Height; y++)
            {
                float skyK = y / (float)(Height - 1);
                for (int x = 0; x < Width; x++)
                {
                    var p = new Vector2(x, y);
                    float grain = (Hash(x * 5 + y * 233) - 0.5f) * 0.03f;
                    Color c = Color.Lerp(ground, sky, skyK) * (1f + grain);
                    // Far wisp: a thin noisy lilac band drifting the other way.
                    float wn = Noise(x * 0.05f + t * 0.3f, y * 0.11f);
                    float band = 1f - Smooth(0f, 9f, Mathf.Abs(y - 64f - (wn - 0.5f) * 14f));
                    c = Color.Lerp(c, wisp, band * Smooth(0.45f, 0.8f, wn) * 0.35f);
                    // Mist bank: two octaves of drifting noise fray its top edge; puffs are lit, the depths darker.
                    float n = Noise(x * 0.07f + t * 0.6f, y * 0.09f) * 0.65f
                              + Noise(x * 0.16f + t * 1.1f, y * 0.18f - t * 0.25f) * 0.35f;
                    float top = 40f + 7f * Mathf.Sin(x * 0.06f + t * 0.7f);
                    float depth = top - y + (n - 0.5f) * 26f;   // > 0 inside the bank
                    if (depth > -4f)
                    {
                        float dens = Smooth(-4f, 8f, depth);
                        float lit = Mathf.Clamp01(n * 1.3f - 0.15f) * (0.55f + 0.45f * (1f - Smooth(0f, 18f, depth)));
                        c = Color.Lerp(c, Color.Lerp(mistDeep, mistLit, lit), dens * 0.92f);
                    }
                    // Tiny rising bubble: a pale ring only.
                    float dTiny = Vector2.Distance(p, tiny);
                    if (dTiny < 4.2f) c = Color.Lerp(c, accent, Smooth(1.8f, 2.9f, dTiny) * (1f - Smooth(3.3f, 4.2f, dTiny)) * 0.8f);
                    // Soap bubble.
                    float d = Vector2.Distance(p, bubble);
                    if (d < bubbleR + 1f)
                    {
                        Vector2 q = (p - bubble) / bubbleR;
                        float inside = 1f - Smooth(bubbleR - 0.5f, bubbleR + 0.5f, d);
                        c = Color.Lerp(c, Color.Lerp(c, accent, 0.18f), inside);
                        float hue = Mod(Mathf.Atan2(q.y, q.x) / (2f * Mathf.PI) + swirl + q.y * 0.25f, 1f);
                        Color film = Color.HSVToRGB(hue, 0.5f, 1f);
                        float rim = Smooth(bubbleR - 4.5f, bubbleR - 1f, d) * (1f - Smooth(bubbleR - 0.2f, bubbleR + 1f, d));
                        c = Color.Lerp(c, film, rim * 0.85f);
                        // Glints: a big one at the upper left (+y is up in the texture), a small one at the lower right.
                        float g1 = Vector2.Distance(q, new Vector2(-0.38f, 0.42f));
                        float g2 = Vector2.Distance(q, new Vector2(0.42f, -0.4f));
                        float glint = Mathf.Max(1f - Smooth(0.08f, 0.2f, g1), (1f - Smooth(0.04f, 0.11f, g2)) * 0.6f);
                        c = Color.Lerp(c, Color.white, glint * inside);
                    }
                    pixels[y * Width + x] = c;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Virus: a dark plum culture medium with faint specks, a colony of packed lilac cells (bright membranes between
        // them, a dark nucleus in each) that breathes as a whole while every cell pulses on its own phase, buds swelling
        // and travelling along its border inside a soft glow, and a small coral spiked cell turning slowly beside it.

        private void PaintVirus(BiomeTheme th, float t)
        {
            Color ground = th.Ground, tissue = th.PlayerColors[3], spikedColor = th.PlayerColors[0];
            Color membrane = th.SecondaryColors != null && th.SecondaryColors.Length > 3
                ? th.SecondaryColors[3] : Color.Lerp(tissue, Color.white, 0.5f);
            Color deep = Color.Lerp(ground, tissue, 0.35f);
            float breathe = 1f + 0.035f * Mathf.Sin(t * 1.8f);
            var colony = new Vector2(54f, 40f);
            const float spikedR = 7.5f;
            const int spikes = 8;
            const float spikeStep = 2f * Mathf.PI / spikes;
            Vector2 spiked = new Vector2(106f, 24f + Mathf.Sin(t * 1.4f) * 3f);
            float spin = t * 0.6f;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var p = new Vector2(x, y);
                    float speck = Hash(x * 13 + y * 7919) > 0.985f ? 0.08f : 0f;
                    Color c = ground * (1f + (Hash(x * 3 + y * 571) - 0.5f) * 0.05f) + new Color(speck, speck * 0.6f, speck, 0f);
                    // Colony: an ellipse whose border carries buds (bulges travelling around it).
                    Vector2 e = (p - colony) / breathe;
                    float ex = e.x / 44f, ey = e.y / 27f;
                    float r = Mathf.Sqrt(ex * ex + ey * ey);
                    float a = Mathf.Atan2(ey, ex);
                    float edge = 1f + 0.06f * Mathf.Sin(a * 7f + t * 0.9f) + 0.04f * Mathf.Sin(a * 11f - t * 1.3f);
                    if (r < edge + 0.25f)
                    {
                        // Soft membrane glow around the colony.
                        c = Color.Lerp(c, tissue, (1f - Smooth(edge, edge + 0.25f, r)) * 0.18f);
                    }
                    if (r < edge + 0.04f)
                    {
                        Cells(e.x * 0.11f, e.y * 0.11f, out float f1, out float f2, out float cellId);
                        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 2.6f + cellId * 6.2831853f);
                        float wall = 1f - Smooth(0.04f, 0.14f + 0.04f * pulse, f2 - f1);
                        float nucleus = 1f - Smooth(0.14f, 0.24f + 0.05f * pulse, f1);
                        float body = 1f - Smooth(0f, 0.6f, f1);
                        Color cell = Color.Lerp(deep, tissue, 0.5f + 0.35f * body + 0.15f * pulse);
                        cell = Color.Lerp(cell, deep * 0.8f, nucleus * 0.7f);
                        cell = Color.Lerp(cell, membrane, wall * (0.6f + 0.4f * pulse));
                        cell = Color.Lerp(cell, membrane, Smooth(edge - 0.12f, edge - 0.02f, r) * 0.8f);   // the colony's rim
                        c = Color.Lerp(c, cell, 1f - Smooth(edge - 0.01f, edge + 0.04f, r));
                    }
                    // Spiked cell: a shaded ball with eight knobbed spikes (only the nearest spike is tested).
                    Vector2 sp = p - spiked;
                    float sd = sp.magnitude;
                    if (sd < spikedR + 7f)
                    {
                        float k = Mathf.Round((Mathf.Atan2(sp.y, sp.x) - spin) / spikeStep);
                        float dir = k * spikeStep + spin;
                        var u = new Vector2(Mathf.Cos(dir), Mathf.Sin(dir));
                        float ds = SegmentDistance(sp, u * (spikedR - 1f), u * (spikedR + 3.5f));
                        float knob = Vector2.Distance(sp, u * (spikedR + 4.2f));
                        float spikeK = Mathf.Max(1f - Smooth(0.8f, 1.6f, ds), 1f - Smooth(1.3f, 2.1f, knob));
                        if (spikeK > 0f)
                            c = Color.Lerp(c, Shade(spikedColor * 0.85f, new Vector3(u.x * 0.6f, u.y * 0.6f, 0.55f).normalized), spikeK);
                        if (sd < spikedR + 0.8f)
                        {
                            Vector2 q = sp / spikedR;
                            float z = Mathf.Sqrt(Mathf.Max(0f, 1f - q.sqrMagnitude));
                            c = Color.Lerp(c, Shade(spikedColor, new Vector3(q.x, q.y, z)), 1f - Smooth(spikedR - 0.6f, spikedR + 0.8f, sd));
                        }
                    }
                    pixels[y * Width + x] = c;
                }
            }
        }

        /// <summary>
        /// Packed cells (cellular noise with points kept near the cell centers so the cells stay of similar size): the
        /// distances to the nearest and second nearest point, and a [0, 1) id of the nearest one.
        /// </summary>
        private static void Cells(float x, float y, out float f1, out float f2, out float id)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float b1 = 9f, b2 = 9f;
            id = 0f;
            for (int j = -1; j <= 1; j++)
            {
                for (int i = -1; i <= 1; i++)
                {
                    int cx = ix + i, cy = iy + j;
                    float px = cx + 0.15f + 0.7f * Hash(cx * 92837 + cy * 689287);
                    float py = cy + 0.15f + 0.7f * Hash(cx * 283923 + cy * 12893 + 7);
                    float d = (px - x) * (px - x) + (py - y) * (py - y);
                    if (d < b1)
                    {
                        b2 = b1;
                        b1 = d;
                        id = Hash(cx * 1619 + cy * 31337);
                    }
                    else if (d < b2)
                    {
                        b2 = d;
                    }
                }
            }
            f1 = Mathf.Sqrt(b1);
            f2 = Mathf.Sqrt(b2);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        private static Color Shade(Color albedo, Vector3 n)
        {
            var l = new Vector3(-0.45f, 0.6f, 0.66f).normalized;
            var h = (l + Vector3.forward).normalized;
            float diffuse = Mathf.Lerp(0.55f, 1.05f, Mathf.Clamp01((Vector3.Dot(n, l) + 0.25f) / 1.25f));
            float spec = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(n, h)), 60f) * 0.9f;
            Color c = albedo * diffuse;
            c.r += spec;
            c.g += spec;
            c.b += spec;
            c.a = 1f;
            return c;
        }

        private void RoundCorners()
        {
            byte[] mask = CornerMask;
            for (int i = 0; i < pixels.Length; i++) pixels[i].a = mask[i];
        }

        /// <summary>The rounded-corner alpha of every pixel of a tile, computed once (perf-08).</summary>
        internal static byte[] CornerMask
        {
            get
            {
                if (cornerMask != null) return cornerMask;
                var mask = new byte[Width * Height];
                for (int y = 0; y < Height; y++)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        float dx = Mathf.Max(0f, Mathf.Max(CornerRadius - x - 0.5f, x + 0.5f - (Width - CornerRadius)));
                        float dy = Mathf.Max(0f, Mathf.Max(CornerRadius - y - 0.5f, y + 0.5f - (Height - CornerRadius)));
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        mask[y * Width + x] = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(CornerRadius - d + 0.5f));
                    }
                }
                cornerMask = mask;
                return mask;
            }
        }

        private static float Smooth(float e0, float e1, float x)
        {
            float k = Mathf.Clamp01((x - e0) / (e1 - e0));
            return k * k * (3f - 2f * k);
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float k = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * k);
        }

        /// <summary>Deterministic hash of an integer to [0, 1).</summary>
        private static float Hash(int k)
        {
            unchecked
            {
                uint h = (uint)k * 2654435761u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Smooth value noise in [0, 1].</summary>
        private static float Noise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix * 374761 + iy * 668265), b = Hash((ix + 1) * 374761 + iy * 668265);
            float c = Hash(ix * 374761 + (iy + 1) * 668265), d = Hash((ix + 1) * 374761 + (iy + 1) * 668265);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        /// <summary>Distance to the nearest jittered cell point (cellular noise), about [0, 0.9].</summary>
        private static float Cellular(float x, float y)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float best = 9f;
            for (int j = -1; j <= 1; j++)
            {
                for (int i = -1; i <= 1; i++)
                {
                    int cx = ix + i, cy = iy + j;
                    float px = cx + Hash(cx * 92837 + cy * 689287), py = cy + Hash(cx * 283923 + cy * 12893 + 7);
                    float d = (px - x) * (px - x) + (py - y) * (py - y);
                    if (d < best) best = d;
                }
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>1 on the edges of a hexagonal grid, 0 at the cell centers (cell size 1).</summary>
        private static float HexEdge(float x, float y)
        {
            const float s = 1.7320508f;
            float ax = x, ay = y;
            float bx = x - 0.5f * s, by = y - 0.5f;
            ax = Mod(ax, s) - 0.5f * s;
            ay = Mod(ay, 1f) - 0.5f;
            bx = Mod(bx, s) - 0.5f * s;
            by = Mod(by, 1f) - 0.5f;
            float da = ax * ax + ay * ay, db = bx * bx + by * by;
            float hx = da < db ? ax : bx, hy = da < db ? ay : by;
            hx = Mathf.Abs(hx);
            hy = Mathf.Abs(hy);
            float edge = Mathf.Max(hx * 0.8660254f + hy * 0.5f, hy);
            return Mathf.Clamp01(edge * 2f);
        }

        private static float Mod(float a, float m)
        {
            float r = a - m * Mathf.Floor(a / m);
            return r < 0f ? r + m : r;
        }
    }
}
