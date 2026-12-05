// Character close-ups (2026-12-02): the Liquid character's new outline over its own domain and over the domain of the rival
// whose color is the closest to its own, heading right, left, up and down, plus one Fire and one Electric frame heading
// right (the face perspective is shared by the three biomes). Writes TestResults/character_<biome>_<heading>_<land>.png
// (close-ups cut out of a 1080 x 1920 render of the round camera and enlarged to at least 384 px) so the lead can look at
// the silhouettes and the eyes without building the player.
// Checks: the portrait and the face are drawn, the outline parameters are on for Liquid only, and the outline is really
// there: just outside the top of the Liquid silhouette the frame is clearly darker than the character's own domain further
// out (without the rim both read the same domain color).
// Five biomes (docs/NEW_BIOMES_AIR_VIRUS.md): the Air and Virus characters get one frame each (no shader outline, their
// portrait drawn at their body scale) and their outside close-up.
// Settings stay in memory (SaveData.MemoryOnly); the campaign and skill keys are test keys (as GroundPictureShotTests).
using System.Collections;
using System.IO;
using NUnit.Framework;
using PainterIO.Core;
using PainterIO.Runtime;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class CharacterShotTests
{
    private const string CampaignKey = "pio.europe.progress.character-shot";
    private const string SkillsKey = "pio.skills.owned.character-shot";
    private const int MinShotSize = 384;

    /// <summary>Top of the Liquid silhouette (60 to 120 degrees) from the sprite pivot, in sprite units (texture widths).</summary>
    private const float LiquidTopRadius = 0.2454f;

    /// <summary>Sprite scale of the portrait over the head radius (PearlView: localScale = radius x 5.2).</summary>
    private const float PortraitScale = 5.2f;

    private static readonly (string name, double angle)[] Headings =
    {
        ("right", 0.0), ("left", System.Math.PI), ("up", 0.5 * System.Math.PI), ("down", -0.5 * System.Math.PI),
    };

    [UnityTest]
    public IEnumerator CharacterShot_LiquidOutlineAndTheEyesOfEveryBiome()
    {
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        RenderTexture target = null;
        Texture2D pixels = null;
        GameObject root = null;
        try
        {
            SkillProgress.BiomeMixOn = false;
            SaveData.AutoZoomOn = false;
            SaveData.CameraZoom = SaveData.MaxCameraZoom;
            SaveData.CharactersOn = true;
            SaveData.ColorIndex = 0;
            SaveData.GroundPicture = GroundPictures.Classic;
            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);
            Shader recolor = Resources.Load<Shader>("Shaders/CharacterRecolor");
            Assert.That(recolor != null && recolor.isSupported, Is.True, "the CharacterRecolor shader draws the outline");
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);

            var plan = new (BiomeId biome, string name, bool full)[]
            {
                (BiomeId.Liquid, "liquid", true),
                (BiomeId.Fire, "fire", false),
                (BiomeId.Electric, "electric", false),
                (BiomeId.Air, "air", false),
                (BiomeId.Virus, "virus", false),
            };
            foreach (var step in plan)
            {
                if (GameDirector.Instance != null)
                {
                    Object.Destroy(GameDirector.Instance.gameObject);
                    yield return null;
                }
                SaveData.Biome = (int)step.biome;
                root = new GameObject("Character shot test");
                GameDirector director = root.AddComponent<GameDirector>();
                director.SuppressAutoPause = true;
                yield return null;
                director.StartCountry(france);
                Assert.That(director.State, Is.EqualTo(GameState.Playing));
                GameSession session = director.Session;
                Simulation sim = session.Sim;
                int h = session.HumanIndex;
                Assert.That(h, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.HumanController, Is.Not.Null);
                PlayerState me = sim.Players[h];
                Vec2d start = me.Pos;
                int startCell = me.Cell;

                // Open the ready gate with a heading, then freeze the simulation (the views keep drawing every frame) and put
                // the human back on its start position, in the middle of its own domain.
                session.HumanController.Desired = 0.0;
                for (int k = 0; k < 120 && session.AwaitingStart; k++) yield return null;
                session.Runner.Paused = true;
                me.Pos = start;
                me.PrevPos = start;
                me.Cell = startCell;

                Camera camera = CameraRig.Current.Camera;
                camera.targetTexture = target;
                float radius = (float)sim.Config.HeadRadius;
                bool first = true;

                string[] domains = step.full ? new[] { "ownland", "rivalland" } : new[] { "ownland" };
                foreach (string domain in domains)
                {
                    if (domain == "rivalland")
                    {
                        // The rival whose color is the closest to the human's, its domain painted under the human.
                        int rival = ClosestColor(sim, h);
                        Assert.That(rival, Is.GreaterThanOrEqualTo(0));
                        sim.Grid.FillDisc(start, 2.0, sim.Players[rival].Id);
                        Debug.Log("[CharacterShot] rival domain of player " + rival + " (palette " + Palette.ColorIndexOf(rival) + ")");
                    }
                    int headingCount = step.full ? Headings.Length : 1;
                    for (int k = 0; k < headingCount; k++)
                    {
                        (string headingName, double angle) = Headings[k];
                        me.Heading = angle;
                        me.DesiredHeading = angle;
                        session.HumanController.Desired = angle;
                        // The first frame waits for the camera to settle on the frozen head.
                        int frames = first ? 90 : 20;
                        first = false;
                        for (int f = 0; f < frames; f++) yield return null;

                        GameObject portrait = GameObject.Find("PearlPortrait" + h);
                        Assert.That(portrait, Is.Not.Null, "the human's portrait object");
                        var body = portrait.GetComponent<SpriteRenderer>();
                        Assert.That(body.enabled && body.sprite != null, Is.True, step.name + ": the portrait is drawn");
                        Transform face = portrait.transform.Find("PearlFace" + h);
                        Assert.That(face != null && face.GetComponent<MeshRenderer>().enabled, Is.True, step.name + ": the face is drawn");
                        var block = new MaterialPropertyBlock();
                        body.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_Outline").x, Is.EqualTo(step.biome == BiomeId.Liquid ? 1f : 0f),
                            step.name + ": the shader outline is for the Liquid character only");
                        // One texture width = BodyScale sprite units (Air and Virus are drawn smaller, about .68 and .72).
                        Assert.That(body.sprite.pixelsPerUnit, Is.EqualTo(body.sprite.texture.width / PearlView.BodyScale(step.biome)).Within(0.5f),
                            step.name + ": the portrait's body scale");

                        RenderTexture previous = RenderTexture.active;
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                        pixels.Apply();
                        RenderTexture.active = previous;

                        Vector2 head = session.RenderPos(h);
                        string file = "character_" + step.name + "_" + headingName + "_" + domain + ".png";
                        SaveCloseUp(camera, pixels, head, radius, Path.Combine(dir, file));

                        if (step.biome == BiomeId.Liquid && domain == "ownland" && headingName == "right")
                        {
                            // Just outside the top of the silhouette (inside the rim) against the own domain 2.2 radii out.
                            float rimAt = (LiquidTopRadius + 0.009f) * PortraitScale * radius;
                            float ring = MeanLuminance(camera, pixels, head, rimAt, 60f, 120f);
                            float domainLum = MeanLuminance(camera, pixels, head, 2.2f * radius, 60f, 120f);
                            Debug.Log($"[CharacterShot] liquid rim luminance {ring:0.000}, own domain {domainLum:0.000}");
                            Assert.That(ring, Is.LessThan(domainLum - 0.08f),
                                "the Liquid character has a dark rim that separates it from its own domain");
                        }
                    }
                }

                camera.targetTexture = null;
                Object.Destroy(root);
                root = null;
                yield return null;
            }
        }
        finally
        {
            if (CameraRig.Current != null && CameraRig.Current.Camera != null && CameraRig.Current.Camera.targetTexture == target)
                CameraRig.Current.Camera.targetTexture = null;
            if (root != null) Object.Destroy(root);
            if (pixels != null) Object.Destroy(pixels);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    /// <summary>Trail length (world units) the human lays outside its domain before the outside close-up.</summary>
    private const double OutsideTrail = 3.0;

    /// <summary>
    /// 2026-12-03 (designer feedback "remove the circle that turns around the character"): the human outside its domain with
    /// a trail and a lasso charge (PerExit: every pawn holds one outside its domain until its first pocket), the state in
    /// which the removed ChargeRing used to orbit the pearl, in the three biomes. Writes
    /// TestResults/character_&lt;biome&gt;_outside.png and checks that no Ring overlay quad is drawn around the pawn any more.
    /// </summary>
    [UnityTest]
    public IEnumerator CharacterShot_OutsideItsDomainWithATrail_NoRingAroundThePawn()
    {
        Assert.That(typeof(ActorViews).Assembly.GetType("PainterIO.Runtime.ChargeRing"), Is.Null,
            "the orbiting charge ring view is deleted");
        EuropeProgress.StorageKey = CampaignKey;
        EuropeProgress.ResetProgress();
        PlayerPrefs.DeleteKey(SkillsKey);
        SkillProgress.StorageKey = SkillsKey;
        SaveData.MemoryOnly = true;
        RenderTexture target = null;
        Texture2D pixels = null;
        GameObject root = null;
        try
        {
            SkillProgress.BiomeMixOn = false;
            SaveData.AutoZoomOn = false;
            SaveData.CameraZoom = SaveData.MaxCameraZoom;
            SaveData.CharactersOn = true;
            SaveData.ColorIndex = 0;
            SaveData.GroundPicture = GroundPictures.Classic;
            target = new RenderTexture(1080, 1920, 24, RenderTextureFormat.ARGB32);
            pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            EuropeCatalog.Country france = System.Array.Find(EuropeCatalog.Load().countries, c => c.code == "FR");
            Assert.That(france, Is.Not.Null);
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "TestResults");
            Directory.CreateDirectory(dir);

            var plan = new (BiomeId biome, string name)[]
            {
                (BiomeId.Liquid, "liquid"), (BiomeId.Fire, "fire"), (BiomeId.Electric, "electric"),
                (BiomeId.Air, "air"), (BiomeId.Virus, "virus"),
            };
            foreach (var step in plan)
            {
                if (GameDirector.Instance != null)
                {
                    Object.Destroy(GameDirector.Instance.gameObject);
                    yield return null;
                }
                SaveData.Biome = (int)step.biome;
                root = new GameObject("Character outside shot test");
                GameDirector director = root.AddComponent<GameDirector>();
                director.SuppressAutoPause = true;
                yield return null;
                director.StartCountry(france);
                Assert.That(director.State, Is.EqualTo(GameState.Playing));
                GameSession session = director.Session;
                Simulation sim = session.Sim;
                int h = session.HumanIndex;
                Assert.That(h, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.HumanController, Is.Not.Null);
                PlayerState me = sim.Players[h];

                // Head for the middle of the map (the grid is centered on the origin), so the trail runs over the country.
                double angle = me.Pos.X * me.Pos.X + me.Pos.Y * me.Pos.Y > 1e-6 ? System.Math.Atan2(-me.Pos.Y, -me.Pos.X) : 0.0;
                session.HumanController.Desired = angle;
                for (int k = 0; k < 120 && session.AwaitingStart; k++) yield return null;
                for (int f = 0; f < 1200 && me.Alive && !(!me.Home && me.Trail.Length >= OutsideTrail); f++)
                {
                    session.HumanController.Desired = angle;
                    yield return null;
                }
                Assert.That(me.Alive, Is.True, step.name + ": the human is still alive outside its domain");
                Assert.That(me.Home, Is.False, step.name + ": the human is outside its domain");
                Assert.That(me.Trail.Length, Is.GreaterThanOrEqualTo(OutsideTrail), step.name + ": the human lays a trail");
                session.Runner.Paused = true;
                // The state that drew the orbiting ring (ChargeRing drew it for every alive, Charged, visible pearl).
                me.Charged = true;

                Camera camera = CameraRig.Current.Camera;
                camera.targetTexture = target;
                for (int f = 0; f < 60; f++) yield return null;

                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                RenderTexture.active = previous;

                Vector2 head = session.RenderPos(h);
                float radius = (float)sim.Config.HeadRadius;
                SaveCloseUp(camera, pixels, head, radius, Path.Combine(dir, "character_" + step.name + "_outside.png"));

                int rings = RingQuadsAround(head, 2f * radius);
                Debug.Log("[CharacterShot] " + step.name + " outside: " + rings + " Ring overlay quad(s) centered on the pawn");
                Assert.That(rings, Is.EqualTo(0), step.name + ": no ring is drawn around the pawn outside its domain");

                camera.targetTexture = null;
                Object.Destroy(root);
                root = null;
                yield return null;
            }
        }
        finally
        {
            if (CameraRig.Current != null && CameraRig.Current.Camera != null && CameraRig.Current.Camera.targetTexture == target)
                CameraRig.Current.Camera.targetTexture = null;
            if (root != null) Object.Destroy(root);
            if (pixels != null) Object.Destroy(pixels);
            if (target != null) target.Release();
            EuropeProgress.ResetProgress();
            PlayerPrefs.DeleteKey(CampaignKey);
            PlayerPrefs.DeleteKey(SkillsKey);
            EuropeProgress.StorageKey = null;
            SkillProgress.StorageKey = null;
            SaveData.MemoryOnly = false;
        }
        yield return null;
    }

    /// <summary>
    /// Overlay quads of shape Ring (OverlayShape.Ring) whose center lies within maxDistance of a world point, read back from
    /// the mesh ActorViews uploaded last frame (its "Overlays" batch; UV1.x holds the shape id of each quad).
    /// </summary>
    private static int RingQuadsAround(Vector2 point, float maxDistance)
    {
        Assert.That(ActorViews.Instance, Is.Not.Null, "the actor views are live");
        Transform batch = ActorViews.Instance.transform.Find("Overlays");
        Assert.That(batch, Is.Not.Null, "the overlay batch of the actor views");
        Mesh mesh = batch.GetComponent<MeshFilter>().sharedMesh;
        if (mesh == null || mesh.vertexCount == 0) return 0;
        var vertices = new System.Collections.Generic.List<Vector3>();
        var shapes = new System.Collections.Generic.List<Vector4>();
        mesh.GetVertices(vertices);
        mesh.GetUVs(1, shapes);
        int count = 0;
        for (int q = 0; q + 3 < vertices.Count && q + 3 < shapes.Count; q += 4)
        {
            if (Mathf.Abs(shapes[q].x - (float)OverlayShape.Ring) > 0.5f) continue;
            Vector3 c = (vertices[q] + vertices[q + 1] + vertices[q + 2] + vertices[q + 3]) * 0.25f;
            if (((Vector2)c - point).sqrMagnitude <= maxDistance * maxDistance) count++;
        }
        return count;
    }

    /// <summary>The alive player (not the human) whose color is the closest to the human's, -1 when there is none.</summary>
    private static int ClosestColor(Simulation sim, int human)
    {
        Color mine = Palette.ColorOf(human);
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < sim.Players.Count; i++)
        {
            if (i == human || !sim.Players[i].Alive) continue;
            Color c = Palette.ColorOf(i);
            float d = (c.r - mine.r) * (c.r - mine.r) + (c.g - mine.g) * (c.g - mine.g) + (c.b - mine.b) * (c.b - mine.b);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Mean luminance (0..1, as stored in the frame) of 3 x 3 pixel patches on an arc around a world point.</summary>
    private static float MeanLuminance(Camera camera, Texture2D frame, Vector2 centre, float worldRadius, float fromDeg, float toDeg)
    {
        float sum = 0f;
        int count = 0;
        for (float deg = fromDeg; deg <= toDeg + 0.01f; deg += 10f)
        {
            float a = deg * Mathf.Deg2Rad;
            Vector3 world = new Vector3(centre.x + worldRadius * Mathf.Cos(a), centre.y + worldRadius * Mathf.Sin(a), 0f);
            Vector3 screen = camera.WorldToScreenPoint(world);
            int px = Mathf.RoundToInt(screen.x), py = Mathf.RoundToInt(screen.y);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = Mathf.Clamp(px + dx, 0, frame.width - 1), y = Mathf.Clamp(py + dy, 0, frame.height - 1);
                    Color c = frame.GetPixel(x, y);
                    sum += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    count++;
                }
        }
        return count > 0 ? sum / count : 0f;
    }

    /// <summary>Cuts a square around the head (2.4 head radii each way) out of the frame, enlarges it and writes it as PNG.</summary>
    private static void SaveCloseUp(Camera camera, Texture2D frame, Vector2 head, float radius, string path)
    {
        Vector3 centre = camera.WorldToScreenPoint(new Vector3(head.x, head.y, 0f));
        Vector3 edge = camera.WorldToScreenPoint(new Vector3(head.x + 2.4f * radius, head.y, 0f));
        int half = Mathf.Max(16, Mathf.RoundToInt(Mathf.Abs(edge.x - centre.x)));
        int size = 2 * half;
        int x0 = Mathf.RoundToInt(centre.x) - half, y0 = Mathf.RoundToInt(centre.y) - half;
        int scale = Mathf.Max(1, Mathf.CeilToInt(MinShotSize / (float)size));
        int outSize = size * scale;
        var shot = new Texture2D(outSize, outSize, TextureFormat.RGB24, false);
        var px = new Color[outSize * outSize];
        for (int y = 0; y < outSize; y++)
            for (int x = 0; x < outSize; x++)
            {
                float u = (x0 + (x + 0.5f) / scale) / frame.width;
                float v = (y0 + (y + 0.5f) / scale) / frame.height;
                px[y * outSize + x] = u < 0f || u > 1f || v < 0f || v > 1f ? Color.black : frame.GetPixelBilinear(u, v);
            }
        shot.SetPixels(px);
        shot.Apply();
        File.WriteAllBytes(path, shot.EncodeToPNG());
        Object.Destroy(shot);
        Debug.Log("[CharacterShot] wrote " + path + " (" + size + " px cut, x" + scale + ")");
    }
}
