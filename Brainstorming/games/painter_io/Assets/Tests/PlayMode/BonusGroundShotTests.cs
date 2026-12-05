// Bonus level, rule v2.7 (docs/BONUS_LEVEL_PLAN.md 9): the animated ground (BonusGround + BonusGround.shader) and the coins
// on it (CollectibleView, CoinView). Starts a real bonus level through GameDirector.StartBonusLevel(true, false), freezes
// the run (the pawn and the camera stay put, the ground keeps animating on its unscaled clock) and renders the main camera
// into a 540 x 960 target at two zooms (2, the default, and 1, the widest) and three moments 3 s apart:
//   TestResults/bonus_ground_z2_0s.png, _z2_3s.png, _z2_6s.png, _z1_0s.png, _z1_3s.png, _z1_6s.png
//   TestResults/bonus_ground_nocoins.png      the first frame without the coin layer
//   TestResults/bonus_ground_country.png      a normal country round before the level (the domain composite)
//   TestResults/bonus_ground_country_after.png the country round after the level (the composite is back)
// with real assertions:
// - the flat fill of the player's colour is gone: the colour of the human's domain, measured in the country round around
//   its pawn (the median of a ring), covers almost no pixel of the bonus level (coins hidden, the pawn left out), and
//   neither does the light grey outside of the arena (the camera clear colour);
// - the ground changes over time but slowly: frames 1 s apart differ, by a bounded mean, with no global brightness jump;
// - the coins are visible: the same frame rendered with and without the coin layer (CoinView.Layer) differs by at least a
//   coin's worth of warm (gold) pixels at both zooms, and the pool never drops a coin;
// - the ground is absent from a normal country round, before and after the level (quad off, composite on, domain field
//   bound), and present only in the level (quad on, composite off, domain field unbound).
// Runs on test storage keys only (set BEFORE any campaign change, restored in teardown) with SaveData in memory: the player's
// save is never touched.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BonusGroundShotTests
{
    private const string CampaignKey = "pio.europe.progress.bonus-ground-shot";
    private const string SkillsKey = "pio.skills.owned.bonus-ground-shot";
    private const string BonusKey = "pio.bonuslevel.bonus-ground-shot";
    private const int Width = 540, Height = 960;
    /// <summary>A pixel "is" a colour when no channel differs by more than this (0..255).</summary>
    private const int Tolerance = 24;
    /// <summary>Ring around the pawn where the country round shows the human's start domain (u): inside the 3.5 u disc, outside the pawn.</summary>
    private const float RingIn = 1.4f, RingOut = 3.0f;
    /// <summary>Disc around the pawn left out of the bonus level checks (its body, face and effects are in the player colour).</summary>
    private const float PawnClear = 1.6f;

#if UNITY_EDITOR
    [Test]
    public void BonusGround_CompilesForGles3VulkanAndDirect3D11()
    {
        const string path = "Assets/Resources/Shaders/BonusGround.shader";
        var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(path);
        Assert.IsNotNull(shader, path);
        UnityEditor.ShaderData data = UnityEditor.ShaderUtil.GetShaderData(shader);
        Assert.IsNotNull(data, path);
        var targets = new (UnityEditor.Rendering.ShaderCompilerPlatform platform, UnityEditor.BuildTarget build)[]
        {
            (UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.BuildTarget.Android),
            (UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, UnityEditor.BuildTarget.Android),
            (UnityEditor.Rendering.ShaderCompilerPlatform.D3D, UnityEditor.BuildTarget.StandaloneWindows64),
        };
        int compiled = 0;
        var failures = new List<string>();
        for (int s = 0; s < data.SubshaderCount; s++)
        {
            UnityEditor.ShaderData.Subshader sub = data.GetSubshader(s);
            for (int p = 0; p < sub.PassCount; p++)
            {
                UnityEditor.ShaderData.Pass pass = sub.GetPass(p);
                foreach (var target in targets)
                {
                    foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                    {
                        if (!pass.HasShaderStage(stage)) continue;
                        UnityEditor.ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, new string[0], target.platform, target.build);
                        compiled++;
                        if (info.Success) continue;
                        var msg = new System.Text.StringBuilder();
                        foreach (UnityEditor.ShaderMessage m in info.Messages) msg.Append(m.message).Append(" (line ").Append(m.line).Append(") ");
                        failures.Add("pass '" + pass.Name + "' " + stage + " " + target.platform + ": " + msg);
                    }
                }
            }
        }
        Assert.IsEmpty(failures, string.Join("\n", failures));
        Assert.That(compiled, Is.EqualTo(6), "one pass, vertex and fragment, three APIs");
    }
#endif

    [UnityTest]
    public IEnumerator BonusGround_CoversTheFieldAnimatesSlowlyAndShowsTheCoins()
    {
        if (GameDirector.Instance != null)
        {
            Object.Destroy(GameDirector.Instance.gameObject);
            yield return null;
        }
        // Storage isolation first, before any campaign change (BonusLevelProgress listens to EuropeProgress.Changed).
        PlayerPrefs.DeleteKey(BonusKey);
        BonusLevelProgress.StorageKey = BonusKey;
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        SaveData.ResetTestSettings();
        BonusLevelProgress.Reset();

        var root = new GameObject("Bonus ground shot test");
        RenderTexture target = null;
        Texture2D scratch = null;
        Camera camera = null;
        try
        {
            BonusLevelSession.ForcedMode = BonusLevelMode.Field;   // the open field of rule v2.7 (v2.11 added other games)
            SkillProgress.BiomeMixOn = false;
            SaveData.AutoZoomOn = false;
            SaveData.CameraZoom = 2f;
            SaveData.Biome = (int)BiomeId.Liquid;
            SaveData.GroundPicture = GroundPictures.Classic;
            Palette.HumanColor = 0;   // coral: a fixed reference (memory only)
            GameDirector director = root.AddComponent<GameDirector>();
            director.SuppressAutoPause = true;
            yield return null;

            LiquidRenderer liquid = LiquidRenderer.Instance;
            Assert.That(liquid, Is.Not.Null, "the director builds the liquid renderer");
            BonusGround ground = liquid.BonusGround;
            Assert.That(ground, Is.Not.Null, "LiquidRenderer builds the bonus ground");
            Assert.That(liquid.Surface, Is.Not.Null);
            MeshRenderer composite = liquid.Surface.Renderer;

            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            scratch = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            camera = CameraRig.Current.Camera;
            camera.targetTexture = target;
            int allLayers = camera.cullingMask;
            int noCoins = allLayers & ~(1 << CoinView.Layer);

            // 1. A normal country round: no ground, the composite draws the human's domain; its colour is the reference.
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);
            director.StartCountry(france);
            for (int k = 0; k < 4; k++) yield return null;
            GameSession country = director.Session;
            Assert.That(country.IsBonusLevel, Is.False);
            country.Runner.Paused = true;
            for (int k = 0; k < 10; k++) yield return null;
            AssertGroundAbsent(ground, composite, liquid, country, "country round");
            Color32[] countryShot = RenderNow(camera, target, scratch, allLayers);
            Save(countryShot, "bonus_ground_country.png");
            Color32 fill = RingMedian(countryShot, camera, country.RenderPos(country.HumanIndex));
            float ringShare = RingShare(countryShot, camera, country.RenderPos(country.HumanIndex), fill);
            Debug.Log("[BonusGroundShot] domain fill colour " + fill + ", " + (ringShare * 100f).ToString("0.0") + " % of the ring");
            Assert.That(ringShare, Is.GreaterThan(0.3f), "the country round shows the human's domain around its pawn (the reference colour)");
            director.ToMenu();
            yield return null;

            // 2. The bonus level: the ground covers the field.
            Assert.That(director.StartBonusLevel(true, false), Is.True, "the forced bonus level starts from the menu");
            GameSession level = director.Session;
            Assert.That(level.IsBonusLevel, Is.True);
            for (int k = 0; k < 3; k++) yield return null;
            level.Begin();                // open the ready gate now: left waiting, it opens by itself after 3 s and unpauses the run
            level.Runner.Paused = true;   // the pawn and the camera stay put; the ground keeps its unscaled clock
            Assert.That(ground.Active, Is.True, "the ground covers a bonus level");
            Assert.That(ground.Renderer.enabled, Is.True);
            Assert.That(composite.enabled, Is.False, "the composite is not drawn under the ground");
            Assert.That(liquid.Domain.Session, Is.Null, "the domain field is not bound to the bonus level");
            Assert.That(ground.Material, Is.Not.Null);
            Assert.That(ground.Material.renderQueue, Is.EqualTo(BonusGround.RenderQueue));
            Assert.That(level.Sim.Collectibles.Count, Is.GreaterThan(0), "the level lays coins");

            CollectibleView view = ActorViews.Instance != null ? ActorViews.Instance.Collectibles : null;
            Assert.That(view, Is.Not.Null, "ActorViews builds the coin view");
            // The pop-in of the coins (PopInSpread + the pop) is over.
            yield return new WaitForSecondsRealtime(CollectibleView.PopInSpread + 0.8f);
            Vector2 pawn = level.RenderPos(level.HumanIndex);

            foreach (float zoom in new[] { 2f, 1f })
            {
                float before = camera.orthographicSize;
                SaveData.CameraZoom = zoom;
                yield return new WaitForSecondsRealtime(0.8f);
                if (zoom < 2f) Assert.That(camera.orthographicSize, Is.GreaterThan(before * 1.2f), "zoom 1 shows a wider view");
                string z = "z" + Mathf.RoundToInt(zoom);

                for (int moment = 0; moment < 3; moment++)
                {
                    // Moments 0, 3 and 6 s (the 1 s check after moment 0 takes one of the three seconds).
                    if (moment > 0) yield return new WaitForSecondsRealtime(moment == 1 ? 2f : 3f);
                    Color32[] with = RenderNow(camera, target, scratch, allLayers);
                    Color32[] bare = RenderNow(camera, target, scratch, noCoins);
                    string label = z + " at " + (3 * moment) + " s";
                    Save(with, "bonus_ground_" + z + "_" + (3 * moment) + "s.png");
                    if (moment == 0 && zoom == 2f) Save(bare, "bonus_ground_nocoins.png");
                    AssertNoFlatFill(bare, camera, pawn, fill, label);
                    AssertCoinsVisible(with, bare, camera, label);
                    Assert.That(view.DrawnItems, Is.GreaterThan(0), label + ": coins drawn on the field");
                    Assert.That(view.Coins, Is.Not.Null);
                    Assert.That(view.Coins.DroppedCount, Is.EqualTo(0), label + ": the pool never drops a coin");
                    if (moment == 0)
                    {
                        float firstClock = ground.Clock;
                        // 1 s later: the ground moved, slowly.
                        yield return new WaitForSecondsRealtime(1f);
                        Color32[] later = RenderNow(camera, target, scratch, noCoins);
                        Assert.That(ground.Clock - firstClock, Is.GreaterThan(0.8f), "the ground's clock runs on unscaled time during the pause");
                        AssertSlowChange(bare, later, camera, pawn, label);
                    }
                }
                Debug.Log("[BonusGroundShot] " + z + ": " + view.DrawnItems + " coins drawn, pool " + view.Coins.PoolSize
                          + ", peak estimate " + view.PeakVisibleEstimate + ", buckets " + view.BucketCount);
                Assert.That(view.Coins.PoolSize, Is.LessThanOrEqualTo(CoinView.MaxCoins));
            }

            // 3. Back to a country round: the ground is gone, the composite and the domain field are back.
            director.ToMenu();
            yield return null;
            director.StartCountry(france);
            for (int k = 0; k < 4; k++) yield return null;
            GameSession after = director.Session;
            after.Runner.Paused = true;
            SaveData.CameraZoom = 2f;
            for (int k = 0; k < 10; k++) yield return null;
            AssertGroundAbsent(ground, composite, liquid, after, "country round after the level");
            Color32[] afterShot = RenderNow(camera, target, scratch, allLayers);
            Save(afterShot, "bonus_ground_country_after.png");
            Assert.That(RingShare(afterShot, camera, after.RenderPos(after.HumanIndex), fill), Is.GreaterThan(0.3f),
                        "the composite draws the human's domain again after the level");
        }
        finally
        {
            if (camera != null && camera.targetTexture == target) camera.targetTexture = null;
            if (scratch != null) Object.Destroy(scratch);
            Object.Destroy(root);
            if (target != null) target.Release();
            BonusLevelSession.ForcedMode = null;
            BonusLevelProgress.Reset();          // still on the test key
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(BonusKey);
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            BonusLevelProgress.StorageKey = null;
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    // ----------------------------------------------------------------------------------------------------------------

    private static void AssertGroundAbsent(BonusGround ground, MeshRenderer composite, LiquidRenderer liquid, GameSession s, string label)
    {
        Assert.That(ground.Active, Is.False, label + ": no bonus ground");
        Assert.That(ground.Renderer.enabled, Is.False, label + ": the ground quad is off");
        Assert.That(composite.enabled, Is.True, label + ": the composite draws the field");
        Assert.That(liquid.Domain.Session, Is.SameAs(s), label + ": the domain field follows the round");
    }

    /// <summary>The fill colour is (almost) nowhere outside the pawn, and neither is the light grey outside of the arena.</summary>
    private static void AssertNoFlatFill(Color32[] px, Camera camera, Vector2 pawn, Color32 fill, string label)
    {
        Vector3 centre = camera.WorldToScreenPoint(new Vector3(pawn.x, pawn.y, 0f));
        float ppu = Height / (2f * camera.orthographicSize);
        float clear = PawnClear * ppu;
        Color32 outside = Palette.OutsideArena;
        int counted = 0, fillHits = 0, outsideHits = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float dx = x - centre.x, dy = y - centre.y;
                if (dx * dx + dy * dy < clear * clear) continue;
                Color32 c = px[y * Width + x];
                counted++;
                if (Near(c, fill, Tolerance)) fillHits++;
                if (Near(c, outside, 12)) outsideHits++;
            }
        }
        float fillShare = fillHits / (float)Mathf.Max(1, counted);
        float outsideShare = outsideHits / (float)Mathf.Max(1, counted);
        Debug.Log("[BonusGroundShot] " + label + ": fill colour on " + (fillShare * 100f).ToString("0.00") + " %, outside grey on "
                  + (outsideShare * 100f).ToString("0.00") + " % of the pixels");
        // A flat fill would cover most of the view (it did in v2.6). The ground's own red and pink bands pass within the tolerance
        // of a coral player colour on a thin fringe, hence a few percent of allowance; the composite renderer being off is
        // asserted separately.
        Assert.That(fillShare, Is.LessThan(0.05f), label + ": the flat player colour fill shows through the ground");
        Assert.That(outsideShare, Is.LessThan(0.01f), label + ": the outside of the arena (or the clear colour) shows");
    }

    /// <summary>The coin layer adds at least a coin's worth of warm pixels.</summary>
    private static void AssertCoinsVisible(Color32[] with, Color32[] bare, Camera camera, string label)
    {
        float ppu = Height / (2f * camera.orthographicSize);
        float coinPixels = 0.6f * CollectibleView.DrawShare * ppu;
        float oneCoin = Mathf.PI * coinPixels * coinPixels;
        int changed = 0;
        long sumR = 0, sumB = 0;
        for (int i = 0; i < with.Length; i++)
        {
            Color32 a = with[i], b = bare[i];
            int d = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
            if (d <= Tolerance) continue;
            changed++;
            sumR += a.r;
            sumB += a.b;
        }
        Debug.Log("[BonusGroundShot] " + label + ": the coin layer changes " + changed + " pixels (one coin about "
                  + Mathf.RoundToInt(oneCoin) + ")");
        Assert.That(changed, Is.GreaterThan(0.5f * oneCoin), label + ": no coin is visible on the ground");
        if (changed > 0) Assert.That(sumR / changed, Is.GreaterThan(sumB / changed + 30), label + ": the coins are not gold on the ground");
    }

    /// <summary>Frames 1 s apart: some change, a bounded mean change, no global brightness jump (the pawn left out).</summary>
    private static void AssertSlowChange(Color32[] a, Color32[] b, Camera camera, Vector2 pawn, string label)
    {
        Vector3 centre = camera.WorldToScreenPoint(new Vector3(pawn.x, pawn.y, 0f));
        float ppu = Height / (2f * camera.orthographicSize);
        float clear = PawnClear * ppu;
        double diff = 0.0, lumA = 0.0, lumB = 0.0;
        int n = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float dx = x - centre.x, dy = y - centre.y;
                if (dx * dx + dy * dy < clear * clear) continue;
                Color32 p = a[y * Width + x], q = b[y * Width + x];
                diff += (Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b)) / 3.0;
                lumA += 0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b;
                lumB += 0.2126 * q.r + 0.7152 * q.g + 0.0722 * q.b;
                n++;
            }
        }
        n = Mathf.Max(1, n);
        float mean = (float)(diff / n);
        float jump = Mathf.Abs((float)((lumA - lumB) / n));
        Debug.Log("[BonusGroundShot] " + label + ": mean change over 1 s " + mean.ToString("0.00") + " levels, brightness change "
                  + jump.ToString("0.00"));
        Assert.That(mean, Is.GreaterThan(0.3f), label + ": the ground does not change over time");
        Assert.That(mean, Is.LessThan(12f), label + ": the ground changes too fast (mean change over 1 s)");
        Assert.That(jump, Is.LessThan(4f), label + ": the ground pulses in brightness");
    }

    /// <summary>The per-channel median of the ring RingIn..RingOut around the pawn: the colour of its domain in a round.</summary>
    private static Color32 RingMedian(Color32[] px, Camera camera, Vector2 pawn)
    {
        var r = new List<byte>();
        var g = new List<byte>();
        var b = new List<byte>();
        ForRing(px, camera, pawn, c =>
        {
            r.Add(c.r);
            g.Add(c.g);
            b.Add(c.b);
        });
        Assert.That(r.Count, Is.GreaterThan(100), "the ring around the pawn is on screen");
        r.Sort();
        g.Sort();
        b.Sort();
        return new Color32(r[r.Count / 2], g[g.Count / 2], b[b.Count / 2], 255);
    }

    private static float RingShare(Color32[] px, Camera camera, Vector2 pawn, Color32 fill)
    {
        int total = 0, hits = 0;
        ForRing(px, camera, pawn, c =>
        {
            total++;
            if (Near(c, fill, Tolerance)) hits++;
        });
        return hits / (float)Mathf.Max(1, total);
    }

    private static void ForRing(Color32[] px, Camera camera, Vector2 pawn, System.Action<Color32> visit)
    {
        Vector3 centre = camera.WorldToScreenPoint(new Vector3(pawn.x, pawn.y, 0f));
        float ppu = Height / (2f * camera.orthographicSize);
        float rin = RingIn * ppu, rout = RingOut * ppu;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(centre.x - rout)), x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(centre.x + rout));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(centre.y - rout)), y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(centre.y + rout));
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - centre.x, dy = y - centre.y;
                float d2 = dx * dx + dy * dy;
                if (d2 < rin * rin || d2 > rout * rout) continue;
                visit(px[y * Width + x]);
            }
        }
    }

    private static bool Near(Color32 a, Color32 b, int tolerance)
    {
        return Mathf.Abs(a.r - b.r) <= tolerance && Mathf.Abs(a.g - b.g) <= tolerance && Mathf.Abs(a.b - b.b) <= tolerance;
    }

    /// <summary>Renders the main camera now with the given culling mask (restored after) and reads the target.</summary>
    private static Color32[] RenderNow(Camera camera, RenderTexture target, Texture2D scratch, int mask)
    {
        int keep = camera.cullingMask;
        camera.cullingMask = mask;
        try
        {
            camera.Render();
        }
        finally
        {
            camera.cullingMask = keep;
        }
        RenderTexture previous = RenderTexture.active;
        try
        {
            RenderTexture.active = target;
            scratch.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            scratch.Apply();
        }
        finally
        {
            RenderTexture.active = previous;
        }
        return scratch.GetPixels32();
    }

    private static void Save(Color32[] pixels, string file)
    {
        var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        try
        {
            tex.SetPixels32(pixels);
            tex.Apply();
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        }
        finally
        {
            Object.Destroy(tex);
        }
    }
}
