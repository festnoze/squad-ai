// In-round mini-map, bottom left of the HUD (owned by Hud). On a transparent background it shows the contour of the country
// (the arena shape: the non-Void cells of the round's OwnerGrid), every player's domain in that player's color, and the
// human's position as a small 3D dart pointing where the human goes (MiniMapArrow).
//
// The map is a TextureSide x TextureSide RGBA32 texture drawn by a RawImage. The country's bounding box is centered in it
// and scaled to fill it (north up, as the round). At bind time each pixel gets the grid cell under its center and the
// contour is painted once: a light line astride the coast with a navy halo outside, so it reads over bright and dark
// beds alike. Then, at most every RefreshSeconds and only when OwnerGrid.Version changed, the land pixels are repainted
// from the grid: the owner's color, darker where a domain ends. It reads the grid itself, not the renderer's visual mask,
// so it never depends on the liquid renderer (the fill wave lag of 0.35 s does not matter at this scale).
//
// Nothing here takes input: the map never blocks steering. Its side comes from SaveData.MiniMapSize (Options).
using PainterIO.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    public sealed class MiniMap
    {
        public const int TextureSide = 256;
        /// <summary>Side of the map in reference pixels for SaveData.MiniMapSize 0 (small), 1 (medium), 2 (large).</summary>
        public static readonly float[] Sides = { 230f, 320f, 420f };
        public const int DefaultSize = 1;
        /// <summary>Distance from the safe area's left and bottom edges.</summary>
        public const float Margin = 26f;
        /// <summary>Texture pixels kept free around the country (room for the contour and its halo).</summary>
        public const float EdgePixels = 5f;
        /// <summary>The domains are repainted at most this often (seconds).</summary>
        public const float RefreshSeconds = 0.1f;
        public const float FillAlpha = 0.9f;
        /// <summary>Half size of the dart as a share of the map's side, and its bounds in reference pixels.</summary>
        public const float ArrowShare = 0.085f;
        public const float MinArrowHalf = 22f, MaxArrowHalf = 34f;

        private static readonly Color32 Clear = new Color32(0, 0, 0, 0);

        private readonly RectTransform root, arrowRect;
        private readonly RawImage image;
        private readonly MiniMapArrow arrow;
        private readonly Texture2D texture;
        private readonly Color32[] fixedPixels = new Color32[TextureSide * TextureSide];
        private readonly byte[] ownerPixels = new byte[TextureSide * TextureSide];
        private readonly Color[] colors = new Color[4];
        private readonly Color32[] fills = new Color32[5], edges = new Color32[5];
        // Land pixels and the grid cell under each; the first dynamicCount ones are repainted, the others carry the contour.
        private int[] landPixel = new int[0], landCell = new int[0];
        private int landCount, dynamicCount;

        private OwnerGrid grid;
        private int version;
        private float windowX, windowY, windowSpan = 1f;   // the square of the grid shown by the texture, in cells
        private float side = -1f, sinceRefresh;
        private bool shown = true;

        public MiniMap(RectTransform parent)
        {
            root = UiKit.Rect("MiniMap", parent);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = Vector2.zero;
            root.anchoredPosition = new Vector2(Margin, Margin);

            texture = new Texture2D(TextureSide, TextureSide, TextureFormat.RGBA32, false)
            {
                name = "PIO MiniMap",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                hideFlags = HideFlags.HideAndDontSave,
            };
            RectTransform imageRect = UiKit.Rect("Map", root);
            UiKit.Stretch(imageRect);
            image = imageRect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = Color.white;
            image.raycastTarget = false;

            arrowRect = UiKit.Rect("Player", root);
            arrow = arrowRect.gameObject.AddComponent<MiniMapArrow>();
            arrow.raycastTarget = false;

            ApplySize();
            Paint(null);
            SetShown(false);
        }

        /// <summary>True while the map is drawn (a round with a human).</summary>
        public bool Shown => shown;

        /// <summary>The map's rect (bottom left of the safe area) and its side in reference pixels.</summary>
        public RectTransform Rect => root;
        public float Side => side;

        /// <summary>The map texture and the player's dart (tests, screenshots).</summary>
        public Texture2D Texture => texture;
        public MiniMapArrow Arrow => arrow;
        public RectTransform ArrowRect => arrowRect;

        /// <summary>Binds the round's grid (null hides the map).</summary>
        public void Bind(GameSession s)
        {
            grid = null;
            if (s == null || s.IsAttract || s.HumanIndex < 0 || s.Sim == null)
            {
                SetShown(false);
                return;
            }
            Rebuild(s.Sim.Grid);
        }

        /// <summary>Per frame while the HUD runs: size, domains (throttled) and the dart.</summary>
        public void Tick(float dt, GameSession s)
        {
            if (s == null || s.IsAttract || s.HumanIndex < 0 || s.Sim == null)
            {
                SetShown(false);
                return;
            }
            Simulation sim = s.Sim;
            if (sim.Grid != grid) Rebuild(sim.Grid);
            SetShown(true);
            ApplySize();

            sinceRefresh += Mathf.Max(0f, dt);
            bool recolor = ReadColors();
            if (recolor || (grid.Version != version && sinceRefresh >= RefreshSeconds)) Paint(grid);

            int h = s.HumanIndex;
            PlayerState p = sim.Players[h];
            if (arrow.enabled != p.Alive) arrow.enabled = p.Alive;
            if (!p.Alive) return;
            Vector2 at = MapPoint(s.RenderPos(h));
            arrowRect.anchoredPosition = new Vector2((at.x - 0.5f) * side, (at.y - 0.5f) * side);
            arrow.Heading = (float)p.Heading;
            arrow.SideColor = Palette.ColorOf(h);
        }

        /// <summary>A world position in map coordinates: (0, 0) the map's lower left corner, (1, 1) its upper right one.</summary>
        public Vector2 MapPoint(Vector2 world)
        {
            if (grid == null) return new Vector2(0.5f, 0.5f);
            float cs = (float)grid.CellSize, origin = (float)grid.Origin;
            return new Vector2(((world.x - origin) / cs - windowX) / windowSpan, ((world.y - origin) / cs - windowY) / windowSpan);
        }

        private void SetShown(bool value)
        {
            if (shown == value) return;
            shown = value;
            root.gameObject.SetActive(value);
        }

        private void ApplySize()
        {
            float wanted = Sides[Mathf.Clamp(SaveData.MiniMapSize, 0, Sides.Length - 1)];
            if (Mathf.Approximately(wanted, side)) return;
            side = wanted;
            root.sizeDelta = new Vector2(side, side);
            float half = Mathf.Clamp(side * ArrowShare, MinArrowHalf, MaxArrowHalf);
            UiKit.Place(arrowRect, UiKit.Center, arrowRect.anchoredPosition, new Vector2(2f * half, 2f * half));
        }

        /// <summary>True when a player color changed since the last call (biome, color pick): the domains are repainted.</summary>
        private bool ReadColors()
        {
            bool changed = false;
            for (int i = 0; i < 4; i++)
            {
                Color c = Palette.ColorOf(i);
                if (c == colors[i] && fills[i + 1].a != 0) continue;
                colors[i] = c;
                fills[i + 1] = UiKit.WithAlpha(c, FillAlpha);
                edges[i + 1] = UiKit.WithAlpha(Color.Lerp(c, UiKit.Navy, 0.6f), 1f);
                changed = true;
            }
            return changed;
        }

        // Maps the texture on the country's bounding square and paints the contour (once per round).
        private void Rebuild(OwnerGrid g)
        {
            grid = g;
            int n = g.Size, tex = TextureSide;
            byte[] cells = g.Cells;
            int i0 = n, i1 = -1, j0 = n, j1 = -1;
            for (int j = 0; j < n; j++)
            {
                int row = j * n;
                for (int i = 0; i < n; i++)
                {
                    if (cells[row + i] == OwnerGrid.Void) continue;
                    if (i < i0) i0 = i;
                    if (i > i1) i1 = i;
                    if (j < j0) j0 = j;
                    if (j > j1) j1 = j;
                }
            }
            if (i1 < i0)
            {
                i0 = j0 = 0;
                i1 = j1 = n - 1;
            }
            windowSpan = Mathf.Max(i1 - i0 + 1, j1 - j0 + 1) / (1f - 2f * EdgePixels / tex);
            windowX = (i0 + i1 + 1) * 0.5f - windowSpan * 0.5f;
            windowY = (j0 + j1 + 1) * 0.5f - windowSpan * 0.5f;

            // The cell under each pixel center (-1 outside the grid or on a Void cell).
            int count = tex * tex;
            var cellOf = new int[count];
            int land = 0;
            for (int y = 0; y < tex; y++)
            {
                int j = Mathf.FloorToInt(windowY + (y + 0.5f) / tex * windowSpan);
                for (int x = 0; x < tex; x++)
                {
                    int i = Mathf.FloorToInt(windowX + (x + 0.5f) / tex * windowSpan);
                    int cell = i >= 0 && i < n && j >= 0 && j < n ? j * n + i : -1;
                    if (cell >= 0 && cells[cell] == OwnerGrid.Void) cell = -1;
                    cellOf[y * tex + x] = cell;
                    if (cell >= 0) land++;
                }
            }

            // Squared distance (in pixels, up to 3) from each pixel to the nearest pixel across the coast.
            if (landPixel.Length < land)
            {
                landPixel = new int[land];
                landCell = new int[land];
            }
            landCount = land;
            int front = 0, back = land;   // repainted pixels from the front, contour pixels from the back
            Color light = UiKit.Light, navy = UiKit.Navy;
            for (int y = 0; y < tex; y++)
            {
                for (int x = 0; x < tex; x++)
                {
                    int p = y * tex + x;
                    bool isLand = cellOf[p] >= 0;
                    int best = 100;
                    for (int dy = -3; dy <= 3; dy++)
                    {
                        int yy = y + dy;
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            int d2 = dx * dx + dy * dy;
                            if (d2 >= best) continue;
                            int xx = x + dx;
                            bool other = xx >= 0 && xx < tex && yy >= 0 && yy < tex && cellOf[yy * tex + xx] >= 0;
                            if (other != isLand) best = d2;
                        }
                    }
                    Color32 c = Clear;
                    if (isLand)
                    {
                        bool contour = best <= 2;
                        if (contour) c = UiKit.WithAlpha(light, best == 1 ? 1f : 0.85f);
                        int slot = contour ? --back : front++;
                        landPixel[slot] = p;
                        landCell[slot] = cellOf[p];
                    }
                    else if (best == 1) c = light;
                    else if (best == 2) c = Color.Lerp(navy, light, 0.55f);
                    else if (best <= 5) c = UiKit.WithAlpha(navy, 0.6f);
                    else if (best <= 9) c = UiKit.WithAlpha(navy, 0.28f);
                    fixedPixels[p] = c;
                }
            }
            dynamicCount = front;
            for (int i = 0; i < fills.Length; i++) fills[i] = Clear;   // forces ReadColors to refill the palette
            ReadColors();
            Paint(g);
        }

        // Uploads the contour and the domains. The owner of every land pixel is read first, so a repainted pixel can tell
        // whether it sits on the edge of its domain (all four neighbors of a repainted pixel are land pixels).
        private void Paint(OwnerGrid g)
        {
            NativeArray<Color32> px = texture.GetRawTextureData<Color32>();
            if (g == null)
            {
                for (int p = 0; p < px.Length; p++) px[p] = Clear;
                texture.Apply(false, false);
                return;
            }
            int tex = TextureSide;
            byte[] cells = g.Cells;
            px.CopyFrom(fixedPixels);
            for (int k = 0; k < landCount; k++)
            {
                byte o = cells[landCell[k]];
                ownerPixels[landPixel[k]] = o <= 4 ? o : (byte)0;
            }
            for (int k = 0; k < dynamicCount; k++)
            {
                int p = landPixel[k];
                byte o = ownerPixels[p];
                if (o == 0) continue;
                bool edge = ownerPixels[p - 1] != o || ownerPixels[p + 1] != o || ownerPixels[p - tex] != o || ownerPixels[p + tex] != o;
                px[p] = edge ? edges[o] : fills[o];
            }
            texture.Apply(false, false);
            version = g.Version;
            sinceRefresh = 0f;
        }
    }
}
