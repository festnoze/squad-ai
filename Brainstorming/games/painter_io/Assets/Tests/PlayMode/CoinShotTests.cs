// Bonus level, task T5 (docs/BONUS_LEVEL_PLAN.md 3g and 5) and rule v2.7 (section 9): the 3D coin, an all-gold "piece".
// - The mesh: exact counts, every triangle wound outward (Cull Back keeps the outside) and the solid convex (ZTest Always
//   with ZWrite Off draws it right without a depth buffer). The field mesh (CoinMesh.GetField) is the same coin after a
//   halo quad that comes first in the index buffer.
// - The shader compiles for GLES3, Vulkan and Direct3D 11 (editor only; ShaderCheck compiles only for the editor's API).
// - The world coin over a round in play of each biome, a pearl crossing it, at spins 0, 45 and 90 degrees:
//   TestResults/coin_<liquid|fire|electric|air|virus>_<0|45|90>.png. The same frame is rendered twice by hand, with and without the
//   coin, so every differing pixel is the coin's: enough of them around the coin, almost none elsewhere, warm (gold) on
//   average, and its dark halo darkens the ring just outside it. The flat fallback is drawn the same way
//   (TestResults/coin_fallback.png).
// - The UI atlas: 16 frames, each with an opaque centre and empty corners, the right coverage at 0, 90 and 180 degrees,
//   gold on average and without the cyan of the skill credit icon; TestResults/coin_ui.png shows it over the skill tree's
//   navy; CoinIcon.Add spins and falls back to the flat gold coin (never credit.png).
// The campaign, skills and bonus progress use test keys and the settings stay in memory, so the player's save is untouched.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class CoinShotTests
{
    private const string CampaignKey = "pio.europe.progress.coin-shot";
    private const string SkillsKey = "pio.skills.owned.coin-shot";
    private const string BonusKey = "pio.bonuslevel.coin-shot";
    private const float CoinRadius = 0.6f;
    private static readonly int[] Angles = { 0, 45, 90 };
    /// <summary>Where the coin sits relative to the human pawn: close enough for the pearl to cross it.</summary>
    private static readonly Vector2 CoinOffset = new Vector2(0.55f, 0.1f);

    // ----------------------------------------------------------------------------------------------------------------
    // Mesh

    [Test]
    public void CoinShot_Mesh_CountsOutwardWindingAndConvex()
    {
        Mesh mesh = CoinMesh.Get();
        Assert.That(mesh, Is.Not.Null);
        Assert.That(mesh.vertexCount, Is.EqualTo(CoinMesh.VertexCount));
        int[] triangles = mesh.triangles;
        Assert.That(triangles.Length, Is.EqualTo(CoinMesh.TriangleCount * 3));
        Assert.That(mesh.bounds.extents.x, Is.EqualTo(CoinMesh.Radius).Within(1e-4f));
        Assert.That(mesh.bounds.extents.z, Is.EqualTo(CoinMesh.HalfThickness).Within(1e-4f));
        Vector3[] vertices = mesh.vertices;
        Vector3[] normals = mesh.normals;
        Vector2[] uvs = mesh.uv;
        int faces = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            Assert.That(normals[i].magnitude, Is.EqualTo(1f).Within(1e-3f), "unit normal " + i);
            Assert.That(Vector3.Dot(normals[i], vertices[i]), Is.GreaterThan(0f), "normal " + i + " points outward");
            if (uvs[i].x > 0.5f) faces++;
        }
        Assert.That(faces, Is.EqualTo(2 * (1 + CoinMesh.Segments)), "uv0.x = 1 on the two caps only");
        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
            // Unity's front faces are clockwise seen from the viewer: Cross(b - a, c - a) is the outward normal.
            Vector3 n = Vector3.Cross(b - a, c - a);
            Assert.That(n.sqrMagnitude, Is.GreaterThan(0f), "degenerate triangle " + t / 3);
            n.Normalize();
            Assert.That(Vector3.Dot(n, (a + b + c) / 3f), Is.GreaterThan(0f), "triangle " + t / 3 + " faces inward (culled from outside)");
            for (int v = 0; v < vertices.Length; v++)
            {
                if (Vector3.Dot(n, vertices[v] - a) > 1e-4f)
                    Assert.Fail("not convex: vertex " + v + " lies outside the plane of triangle " + t / 3);
            }
        }
    }

    [Test]
    public void CoinShot_FieldMesh_HaloQuadFirstThenTheSameCoin()
    {
        Mesh coin = CoinMesh.Get();
        Mesh field = CoinMesh.GetField();
        Assert.That(field, Is.Not.Null);
        Assert.That(field, Is.Not.SameAs(coin));
        Assert.That(field.vertexCount, Is.EqualTo(CoinMesh.FieldVertexCount));
        int[] ft = field.triangles, ct = coin.triangles;
        Assert.That(ft.Length, Is.EqualTo(CoinMesh.FieldTriangleCount * 3));
        Vector3[] fv = field.vertices, cv = coin.vertices;
        Vector2[] fuv = field.uv, cuv = coin.uv;
        // The halo: 4 vertices flagged uv.y = 1, two triangles first, facing the camera (-Z) in table axes.
        for (int i = 0; i < 4; i++)
        {
            Assert.That(fuv[i].y, Is.EqualTo(1f), "halo vertex " + i + " flagged");
            Assert.That(Mathf.Abs(fv[i].x - CoinMesh.HaloOffset.x), Is.EqualTo(CoinMesh.HaloExtent).Within(1e-4f));
            Assert.That(Mathf.Abs(fv[i].y - CoinMesh.HaloOffset.y), Is.EqualTo(CoinMesh.HaloExtent).Within(1e-4f));
        }
        for (int t = 0; t < 6; t++) Assert.That(ft[t], Is.LessThan(4), "the halo's two triangles come first");
        for (int t = 0; t < 6; t += 3)
        {
            Vector3 n = Vector3.Cross(fv[ft[t + 1]] - fv[ft[t]], fv[ft[t + 2]] - fv[ft[t]]);
            Assert.That(n.z, Is.LessThan(0f), "halo triangle " + t / 3 + " faces the camera (-Z)");
        }
        // Then exactly the coin, shifted by the 4 halo vertices.
        for (int i = 0; i < cv.Length; i++)
        {
            Assert.That(fv[i + 4], Is.EqualTo(cv[i]), "coin vertex " + i);
            Assert.That(fuv[i + 4], Is.EqualTo(cuv[i]), "coin uv " + i);
            Assert.That(cuv[i].y, Is.EqualTo(0f), "no coin vertex is flagged as halo");
        }
        for (int t = 0; t < ct.Length; t++) Assert.That(ft[t + 6], Is.EqualTo(ct[t] + 4), "coin index " + t);
        Assert.That(field.bounds.extents.x, Is.GreaterThanOrEqualTo(CoinMesh.HaloRadius + 0.1f), "the bounds hold the halo at any spin");
        Assert.That(field.bounds.extents.z, Is.GreaterThanOrEqualTo(CoinMesh.HaloRadius + 0.1f), "the bounds hold the halo at any spin");
    }

#if UNITY_EDITOR
    // ----------------------------------------------------------------------------------------------------------------
    // Compile for the device APIs (a Windows editor compiles only Direct3D by itself).

    [Test]
    public void CoinShot_CoinLitCompilesForGles3VulkanAndDirect3D11()
    {
        const string path = "Assets/Resources/Shaders/CoinLit.shader";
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

    // ----------------------------------------------------------------------------------------------------------------
    // World coin

    [UnityTest]
    public IEnumerator CoinShot_WorldCoin_DrawnOverEachBiomeAtThreeSpins()
    {
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        PlayerPrefs.DeleteKey(BonusKey);
        BonusLevelProgress.StorageKey = BonusKey;
        SaveData.MemoryOnly = true;
        RenderTexture target = null;
        Texture2D with = null, without = null;
        GameObject root = null;
        CoinView coins = null;
        try
        {
            SkillProgress.BiomeMixOn = false;
            SaveData.AutoZoomOn = false;
            SaveData.CameraZoom = 2f;
            Shader shader = Resources.Load<Shader>("Shaders/" + CoinView.ShaderName);
            Assert.That(shader, Is.Not.Null, "Resources/Shaders/CoinLit.shader");
            Assert.That(shader.isSupported, Is.True, "CoinLit is not supported on this graphics API");
            target = new RenderTexture(540, 960, 24, RenderTextureFormat.ARGB32);
            with = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            without = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);

            foreach (BiomeId biome in new[] { BiomeId.Liquid, BiomeId.Fire, BiomeId.Electric, BiomeId.Air, BiomeId.Virus })
            {
                if (GameDirector.Instance != null)
                {
                    Object.Destroy(GameDirector.Instance.gameObject);
                    yield return null;
                }
                SaveData.Biome = (int)biome;
                SaveData.GroundPicture = GroundPictures.Classic;
                root = new GameObject("Coin shot test");
                GameDirector director = root.AddComponent<GameDirector>();
                director.SuppressAutoPause = true;
                yield return null;
                director.StartCountry(france);
                Assert.That(director.State, Is.EqualTo(GameState.Playing));
                GameSession session = director.Session;
                Camera camera = CameraRig.Current.Camera;
                camera.targetTexture = target;

                coins = new CoinView(root.transform);
                Assert.That(coins.UsesFallback, Is.False, "CoinView fell back although CoinLit is there");
                // Warm-up: the composite, the biome effects and the camera settle (the coin is drawn every frame).
                for (int k = 0; k < 20; k++)
                {
                    DrawOne(coins, CoinSpot(session), 0f);
                    yield return null;
                }

                string name = BiomeTheme.CommandNameOf(biome);
                foreach (int degrees in Angles)
                {
                    yield return null;
                    Vector2 at = CoinSpot(session);
                    RenderWithAndWithout(camera, coins, at, degrees / 360f, target, with, without);
                    Save(with, "coin_" + name + "_" + degrees + ".png");
                    AssertCoinDrawn(camera, target, with, without, at, degrees, name + " " + degrees + " deg", degrees == 0, true);
                    Assert.That(coins.DrawnCount, Is.EqualTo(0), "End hid the coin of the 'without' render");
                }

                if (biome == BiomeId.Liquid)
                {
                    // The flat fallback (CoinLit missing): a sprite coin, drawn and hidden the same way.
                    var flat = new CoinView(root.transform, true);
                    try
                    {
                        Assert.That(flat.UsesFallback, Is.True);
                        coins.Begin();
                        coins.End();
                        yield return null;
                        Vector2 at = CoinSpot(session);
                        RenderWithAndWithout(camera, flat, at, 0f, target, with, without);
                        Save(with, "coin_fallback.png");
                        AssertCoinDrawn(camera, target, with, without, at, 0, "fallback", false, false);
                    }
                    finally
                    {
                        flat.Destroy();
                    }
                }

                coins.Destroy();
                coins = null;
                camera.targetTexture = null;
                Object.Destroy(root);
                root = null;
                yield return null;
            }
        }
        finally
        {
            if (coins != null) coins.Destroy();
            if (CameraRig.Current != null && CameraRig.Current.Camera != null && CameraRig.Current.Camera.targetTexture == target)
                CameraRig.Current.Camera.targetTexture = null;
            if (root != null) Object.Destroy(root);
            if (with != null) Object.Destroy(with);
            if (without != null) Object.Destroy(without);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            PlayerPrefs.DeleteKey(BonusKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            BonusLevelProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    private static Vector2 CoinSpot(GameSession session)
    {
        return session.RenderPos(session.HumanIndex) + CoinOffset;
    }

    private static void DrawOne(CoinView coins, Vector2 at, float turns)
    {
        coins.Begin();
        coins.Draw(at, CoinRadius, turns);
        coins.End();
    }

    /// <summary>The same frame rendered twice by hand: once with the coin, once without (nothing else changes in between).</summary>
    private static void RenderWithAndWithout(Camera camera, CoinView coins, Vector2 at, float turns, RenderTexture target,
        Texture2D with, Texture2D without)
    {
        DrawOne(coins, at, turns);
        camera.Render();
        Read(target, with);
        coins.Begin();
        coins.End();
        camera.Render();
        Read(target, without);
    }

    private static void AssertCoinDrawn(Camera camera, RenderTexture target, Texture2D with, Texture2D without, Vector2 at,
        int degrees, string label, bool checkGold, bool checkHalo)
    {
        Vector3 centre = camera.WorldToScreenPoint(new Vector3(at.x, at.y, 0f));
        float ppu = target.height / (2f * camera.orthographicSize);
        float radiusPixels = CoinRadius * ppu;
        float half = radiusPixels * 1.8f;
        Color32[] a = with.GetPixels32(), b = without.GetPixels32();
        int width = with.width, inside = 0, outside = 0, ring = 0;
        long sumR = 0, sumB = 0, darkening = 0;
        float ringIn = radiusPixels * 1.1f, ringOut = radiusPixels * 1.35f;
        for (int y = 0; y < with.height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float dx = x - centre.x, dy = y - centre.y;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r >= ringIn && r <= ringOut)
                {
                    // The halo: just outside the coin, the "with" render is darker.
                    ring++;
                    darkening += (b[i].r + b[i].g + b[i].b) - (a[i].r + a[i].g + a[i].b);
                }
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d <= 24) continue;
                if (Mathf.Abs(x - centre.x) <= half && Mathf.Abs(y - centre.y) <= half)
                {
                    inside++;
                    sumR += a[i].r;
                    sumB += a[i].b;
                }
                else outside++;
            }
        }
        float silhouette = Mathf.Max(Mathf.Abs(Mathf.Cos(degrees * Mathf.Deg2Rad)), 0.12f);
        float expected = Mathf.PI * radiusPixels * radiusPixels * silhouette;
        Debug.Log("[CoinShot] " + label + ": " + inside + " coin pixels (disc estimate " + Mathf.RoundToInt(expected) + "), "
                  + outside + " elsewhere, ppu " + ppu.ToString("0.0"));
        Assert.That(inside, Is.GreaterThan(0.25f * expected), label + ": the coin is missing or too small");
        Assert.That(outside, Is.LessThan(a.Length / 500), label + ": drawing the coin changed pixels far from it");
        if (checkGold && inside > 0)
        {
            Assert.That(sumR / inside, Is.GreaterThan(sumB / inside + 25), label + ": the coin is not warm (gold) on average");
        }
        if (checkHalo && ring > 0)
        {
            float mean = darkening / (3f * ring);
            Debug.Log("[CoinShot] " + label + ": the halo darkens the ring around the coin by " + mean.ToString("0.0") + " levels");
            // 1.2 since 2026-12-05: the coins are shot over each biome's procedural ground (the Auto ground choice that
            // gave a picture was removed); over the dark Fire ground the halo darkens the ring by about 1.4 levels.
            Assert.That(mean, Is.GreaterThan(1.2f), label + ": no dark halo around the coin");
        }
    }

    // ----------------------------------------------------------------------------------------------------------------
    // UI atlas and icon

    [UnityTest]
    public IEnumerator CoinShot_UiAtlas_SixteenFramesAndASpinningIcon()
    {
        // A couple of frames first, so the render pipeline is up as it is when a screen builds its UI.
        yield return null;
        yield return null;
        CoinIcon.ForceFallback = false;
        CoinIcon.ResetAtlas();
        GameObject canvasObject = null;
        try
        {
            Texture2D atlas = CoinIcon.Atlas;
            Assert.That(atlas, Is.Not.Null, "the UI coin bake failed (see the [PainterIO] CoinIcon warning)");
            Assert.That(atlas.width, Is.EqualTo(CoinIcon.Columns * CoinIcon.CellPixels));
            Assert.That(atlas.height, Is.EqualTo(CoinIcon.Rows * CoinIcon.CellPixels));
            Color32[] pixels = atlas.GetPixels32();
            int w = atlas.width, cell = CoinIcon.CellPixels;
            var coverage = new int[CoinIcon.Frames];
            long sumR = 0, sumG = 0, sumB = 0;
            int bluish = 0;
            for (int f = 0; f < CoinIcon.Frames; f++)
            {
                Rect uv = CoinIcon.FrameRect(f);
                int x0 = Mathf.RoundToInt(uv.x * atlas.width), y0 = Mathf.RoundToInt(uv.y * atlas.height);
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        Color32 c = pixels[(y0 + y) * w + x0 + x];
                        if (c.a <= 128) continue;
                        coverage[f]++;
                        if (f == 0)
                        {
                            sumR += c.r;
                            sumG += c.g;
                            sumB += c.b;
                            if (c.b > c.r) bluish++;   // the credit icon's cyan ring would show here
                        }
                    }
                }
                Assert.That(pixels[(y0 + cell / 2) * w + x0 + cell / 2].a, Is.GreaterThan(200), "frame " + f + ": the centre is opaque");
                int[,] corners = { { 1, 1 }, { cell - 2, 1 }, { 1, cell - 2 }, { cell - 2, cell - 2 } };
                for (int k = 0; k < 4; k++)
                {
                    Color32 c = pixels[(y0 + corners[k, 1]) * w + x0 + corners[k, 0]];
                    Assert.That(c.a, Is.LessThan(16), "frame " + f + ": the corners are transparent (alpha of the bake)");
                }
            }
            float coinPixels = cell * CoinIcon.CoinShare * 0.5f;
            float disc = Mathf.PI * coinPixels * coinPixels;
            Debug.Log("[CoinShot] atlas coverage: " + string.Join(", ", coverage) + " (disc " + Mathf.RoundToInt(disc) + ")");
            Assert.That(coverage[0], Is.GreaterThan(0.75f * disc).And.LessThan(1.15f * disc), "spin 0: the whole face");
            Assert.That(coverage[CoinIcon.Frames / 4], Is.LessThan(0.35f * coverage[0]), "spin 90 degrees: edge-on");
            Assert.That(Mathf.Abs(coverage[CoinIcon.Frames / 2] - coverage[0]), Is.LessThan(0.1f * coverage[0]), "spin 180 degrees: the back face");
            for (int f = 1; f < CoinIcon.Frames / 4; f++)
                Assert.That(coverage[f], Is.LessThan(coverage[f - 1] + 0.02f * coverage[0]), "the face narrows from 0 to 90 degrees (frame " + f + ")");
            long n = System.Math.Max(1, coverage[0]);
            Assert.That(sumR / n, Is.GreaterThan(sumB / n + 40), "frame 0 is gold on average (red over blue)");
            Assert.That(sumG / n, Is.GreaterThan(sumB / n), "frame 0 is gold on average (green over blue)");
            Assert.That(bluish, Is.LessThan(n / 200 + 1), "an all-gold coin: no cyan ring like the skill credit icon (" + bluish + " bluish pixels)");
            SaveOverNavy(atlas, pixels, "coin_ui.png");

            // The spinning icon: a RawImage on the atlas whose frame follows the unscaled clock.
            canvasObject = new GameObject("Coin icon test canvas");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            GameObject icon = CoinIcon.Add(canvasObject.transform, "Coin", 120f);
            var raw = icon.GetComponent<RawImage>();
            Assert.That(raw, Is.Not.Null, "the UI coin is a RawImage on the atlas");
            Assert.That(raw.texture, Is.SameAs(atlas));
            Assert.That(((RectTransform)icon.transform).sizeDelta.x, Is.EqualTo(120f / CoinIcon.CoinShare).Within(0.01f), "the coin itself is 'size' across");
            Rect first = raw.uvRect;
            bool changed = false;
            float until = Time.realtimeSinceStartup + 1.5f;
            while (!changed && Time.realtimeSinceStartup < until)
            {
                yield return null;
                changed = raw.uvRect != first;
            }
            Assert.That(changed, Is.True, "the UI coin spins (its uvRect steps through the frames)");

            // The fallback: the flat gold coin, never the credit icon of the skill tree.
            CoinIcon.ForceFallback = true;
            GameObject flat = CoinIcon.Add(canvasObject.transform, "Flat", 120f);
            Assert.That(flat, Is.Not.Null);
            Assert.That(flat.GetComponent<Graphic>(), Is.Not.Null, "the fallback is a Graphic");
            var flatRaw = flat.GetComponent<RawImage>();
            Assert.That(flatRaw == null || flatRaw.texture != atlas, Is.True, "the fallback does not use the atlas");
            var flatImage = flat.GetComponent<Image>();
            Assert.That(flatImage, Is.Not.Null, "the fallback is an Image of the flat coin");
            Assert.That(flatImage.sprite, Is.SameAs(CoinView.FlatCoinSprite), "the fallback is the flat gold coin, not credit.png");
            Assert.That(((RectTransform)flat.transform).sizeDelta.x, Is.EqualTo(120f).Within(0.01f));
        }
        finally
        {
            CoinIcon.ForceFallback = false;
            if (canvasObject != null) Object.Destroy(canvasObject);
        }
        yield return null;
    }

    // ----------------------------------------------------------------------------------------------------------------

    private static void Read(RenderTexture rt, Texture2D into)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        into.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        into.Apply();
        RenderTexture.active = previous;
    }

    private static void Save(Texture2D texture, string file)
    {
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, file), texture.EncodeToPNG());
    }

    /// <summary>The atlas over the skill tree's navy (a broken alpha would show as dark squares).</summary>
    private static void SaveOverNavy(Texture2D atlas, Color32[] pixels, string file)
    {
        Color32 navy = SkillTreeArt.DiscColor;
        var composite = new Color32[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 c = pixels[i];
            float a = c.a / 255f;
            composite[i] = new Color32(
                (byte)Mathf.RoundToInt(c.r * a + navy.r * (1f - a)),
                (byte)Mathf.RoundToInt(c.g * a + navy.g * (1f - a)),
                (byte)Mathf.RoundToInt(c.b * a + navy.b * (1f - a)),
                255);
        }
        var shot = new Texture2D(atlas.width, atlas.height, TextureFormat.RGB24, false);
        try
        {
            shot.SetPixels32(composite);
            shot.Apply();
            Save(shot, file);
        }
        finally
        {
            Object.Destroy(shot);
        }
    }
}
