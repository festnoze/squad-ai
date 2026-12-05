// Five biomes (docs/NEW_BIOMES_AIR_VIRUS.md, task V3): EditMode checks of the pure parts of the Air (id 3) and Virus
// (id 4) biomes, modelled on FireBiomeTests:
// - the character recolor of section 3 of the brief: source hue, hue window, the palette index that keeps the original
//   image and the rotation direction hues.w per target color (the brief's table, Liquid palette); the three older
//   characters keep their values; since 2026-12-05 (designer request) the Air bubble keeps its original image for every
//   color (CharacterRecolor.AlwaysOriginal);
// - the body scale of the two larger bodies (their ball has the on-screen radius of the Liquid and Electric balls) and
//   the outline kept for Liquid only;
// - the two sound sets fill every slot (ambience and Grow included) with their expected lengths and names;
// - the effects components respect the particle cap, use overlay shape ids of their own, and the shape 3 of both overlay
//   shaders fits the 0.5 u glint quad of the actors package.
// The shaders and the look are judged on player screenshots, not here.
using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PainterIO.Tests
{
    public class AirVirusBiomeTests
    {
        private const float Deg = 1f / 360f;

        // ------------------------------------------------------------------------------------------------------------
        // Character recolor (brief section 3, task C3).

        [Test]
        public void Biomes5_RecolorTablesHaveFiveEntriesAndTheBriefsValues()
        {
            CollectionAssert.AreEqual(new[] { 5f, 30f, 48f, 215f, 315f }, CharacterRecolor.SourceHueDeg, "source hues by BiomeId");
            CollectionAssert.AreEqual(new[] { 50f, 60f, 40f, 50f, 180f }, CharacterRecolor.WindowDeg, "hue windows by BiomeId");
            CollectionAssert.AreEqual(new[] { 1f, 1f, 1f, -1f, 1f }, CharacterRecolor.BrightSide, "the bubble's bright side is the negative one");
            Assert.AreEqual(BiomeTheme.Count, CharacterRecolor.SourceHueDeg.Length);
            Assert.AreEqual(BiomeTheme.Count, CharacterRecolor.WindowDeg.Length);
            Assert.AreEqual(BiomeTheme.Count, CharacterRecolor.BrightSide.Length);
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(CharacterRecolor.KeepsOriginal(BiomeId.Air, i), "Air keeps its image for every color (2026-12-05), index " + i);
                Assert.AreEqual(i == 3, CharacterRecolor.KeepsOriginal(BiomeId.Virus, i), "Virus keeps its image for violet only, index " + i);
                Assert.AreEqual(i == 0, CharacterRecolor.KeepsOriginal(BiomeId.Liquid, i), "Liquid unchanged, index " + i);
                Assert.AreEqual(i == 0, CharacterRecolor.KeepsOriginal(BiomeId.Fire, i), "Fire unchanged, index " + i);
                Assert.AreEqual(i == 1 || i == 2, CharacterRecolor.KeepsOriginal(BiomeId.Electric, i), "Electric unchanged, index " + i);
            }
        }

        // The brief's table (section 3): expected hues.w per target of the Liquid palette (0 coral, 1 teal, 2 saffron,
        // 3 lilac); 0 marks the color that keeps the original image. Air: every color keeps it since 2026-12-05 (designer
        // request; the brief's directions were -1 on coral, saffron and lilac).
        [TestCase(BiomeId.Air, 0, 0f)]
        [TestCase(BiomeId.Air, 1, 0f)]
        [TestCase(BiomeId.Air, 2, 0f)]
        [TestCase(BiomeId.Air, 3, 0f)]
        [TestCase(BiomeId.Virus, 0, 1f)]
        [TestCase(BiomeId.Virus, 1, -1f)]
        [TestCase(BiomeId.Virus, 2, 1f)]
        [TestCase(BiomeId.Virus, 3, 0f)]
        public void Biomes5_RecolorParamsFollowTheBriefsTable(BiomeId biome, int colorIndex, float expectedDirection)
        {
            // Decision D3: both biomes draw with the Liquid palette.
            Color target = BiomeTheme.Get(biome).PlayerColors[colorIndex];
            Assert.AreEqual((Color32)Palette.Colors[colorIndex], (Color32)target, "the Liquid palette");
            CharacterRecolor.ParamsFor(biome, colorIndex, target, out float recolor, out Vector4 hues, out Vector4 _);
            float source = biome == BiomeId.Air ? 215f : 315f;
            float window = biome == BiomeId.Air ? 50f : 180f;
            Assert.AreEqual(source * Deg, hues.x, 1e-6f, "source hue");
            Color.RGBToHSV(target, out float targetHue, out _, out _);
            Assert.AreEqual(targetHue, hues.y, 1e-6f, "target hue");
            Assert.AreEqual(window * Deg, hues.z, 1e-6f, "hue window");
            if (expectedDirection == 0f)
            {
                Assert.AreEqual(0f, recolor, biome + " keeps its original image for palette index " + colorIndex);
                return;
            }
            Assert.AreEqual(1f, recolor, biome + " is recolored for palette index " + colorIndex);
            Assert.AreEqual(expectedDirection, hues.w, 1e-6f, biome + " rotation direction for palette index " + colorIndex);
        }

        [Test]
        public void Biomes5_TheOlderCharactersKeepTheirRecolorDirection()
        {
            // BrightSide is +1 for the three older images: their directions are those of the mirror rule alone.
            CharacterRecolor.ParamsFor(BiomeId.Liquid, 1, Palette.Colors[1], out _, out Vector4 liquidTeal, out _);
            Assert.AreEqual(-1f, liquidTeal.w, 1e-6f, "Liquid on teal: mirror");
            CharacterRecolor.ParamsFor(BiomeId.Fire, 3, Palette.Colors[3], out _, out Vector4 fireLilac, out _);
            Assert.AreEqual(1f, fireLilac.w, 1e-6f, "Fire on lilac: plain rotation");
            CharacterRecolor.ParamsFor(BiomeId.Electric, 0, Palette.Colors[0], out float elecRecolor, out Vector4 elecCoral, out _);
            Assert.AreEqual(1f, elecRecolor);
            Assert.AreEqual(1f, elecCoral.w, 1e-6f, "Electric on coral: plain rotation");
            Assert.AreEqual(48f * Deg, elecCoral.x, 1e-6f);
            Assert.AreEqual(40f * Deg, elecCoral.z, 1e-6f);
        }

        [Test]
        public void Biomes5_AirKeepsItsOriginalImageForEveryColor_TheOtherBiomesUnchanged()
        {
            // Designer request 2026-12-05: the soap bubble is drawn as its original picture whatever the color, the human's
            // and the rivals' alike; no hue rotation, no outline, no fallback tint. Only Air is concerned.
            Assert.IsTrue(CharacterRecolor.AlwaysOriginal(BiomeId.Air));
            foreach (BiomeId b in new[] { BiomeId.Liquid, BiomeId.Fire, BiomeId.Electric, BiomeId.Virus })
                Assert.IsFalse(CharacterRecolor.AlwaysOriginal(b), b + " is still recolored");

            for (int i = 0; i < Palette.Colors.Length; i++)
            {
                // Every biome's color of that index (a bot of the Air character may play in another biome's round) and the
                // Liquid one.
                for (int t = 0; t < BiomeTheme.Count; t++)
                {
                    Color color = BiomeTheme.Get((BiomeId)t).PlayerColors[i];
                    CharacterRecolor.ParamsFor(BiomeId.Air, i, color, out float recolor, out _, out _);
                    Assert.AreEqual(0f, recolor, "Air is not recolored, palette index " + i + " of biome " + (BiomeId)t);
                    Assert.AreEqual(Color.white, CharacterRecolor.FallbackTint(BiomeId.Air, i, color), "Air has no fallback tint, index " + i);
                }
                CharacterRecolor.OutlineFor(BiomeId.Air, Palette.Colors[i], 1254, 1254, out Vector4 outline, out _, out _);
                Assert.AreEqual(Vector4.zero, outline, "Air has no outline tinted with the player's color, index " + i);
            }

            // The other four characters keep the recolor table of 2026-12-01 / 2026-12-03 and the old fallback tint.
            var recolored = new (BiomeId biome, float[] byIndex)[]
            {
                (BiomeId.Liquid, new[] { 0f, 1f, 1f, 1f }),
                (BiomeId.Fire, new[] { 0f, 1f, 1f, 1f }),
                (BiomeId.Electric, new[] { 1f, 0f, 0f, 1f }),
                (BiomeId.Virus, new[] { 1f, 1f, 1f, 0f }),
            };
            foreach (var row in recolored)
                for (int i = 0; i < Palette.Colors.Length; i++)
                {
                    CharacterRecolor.ParamsFor(row.biome, i, Palette.Colors[i], out float recolor, out _, out _);
                    Assert.AreEqual(row.byIndex[i], recolor, row.biome + " recolor at palette index " + i);
                    Color expectedTint = i == 0 ? Color.white : Color.Lerp(Color.white, Palette.Colors[i], .55f);
                    Assert.AreEqual(expectedTint, CharacterRecolor.FallbackTint(row.biome, i, Palette.Colors[i]),
                        row.biome + " fallback tint at palette index " + i);
                }
        }

        [Test]
        public void Biomes5_TheLargerBodiesAreScaledToTheReferenceBall_AndOnlyLiquidHasTheOutline()
        {
            Assert.AreEqual(1f, PearlView.BodyScale(BiomeId.Liquid), 1e-6f);
            Assert.AreEqual(1f, PearlView.BodyScale(BiomeId.Fire), 1e-6f);
            Assert.AreEqual(1f, PearlView.BodyScale(BiomeId.Electric), 1e-6f);
            // ReferenceBall (.2196 + .2313) / 2 = .22545 over the measured balls .3305 (Air) and .3117 (Virus).
            Assert.AreEqual(0.22545f / 0.3305f, PearlView.BodyScale(BiomeId.Air), 2e-3f, "Air about .682");
            Assert.AreEqual(0.22545f / 0.3117f, PearlView.BodyScale(BiomeId.Virus), 2e-3f, "Virus about .723");
            Assert.That(PearlView.BodyScale(BiomeId.Air), Is.LessThan(PearlView.BodyScale(BiomeId.Virus)), "the bubble's ball is the larger one");

            Assert.IsTrue(CharacterRecolor.HasOutline(BiomeId.Liquid));
            foreach (BiomeId b in new[] { BiomeId.Fire, BiomeId.Electric, BiomeId.Air, BiomeId.Virus })
            {
                Assert.IsFalse(CharacterRecolor.HasOutline(b), b + " has no shader outline");
                CharacterRecolor.OutlineFor(b, Palette.Colors[0], 1254, 1254, out Vector4 outline, out Vector4 size, out _);
                Assert.AreEqual(Vector4.zero, outline, b + " outline off");
                Assert.AreEqual(Vector4.zero, size, b + " outline size");
            }
        }

        [Test]
        public void Biomes5_TheCharacterImagesOfTheNewBiomesExist()
        {
            foreach (string name in new[] { "Air", "Virus" })
            {
                Assert.IsNotNull(Resources.Load<Texture2D>("BiomeCharacters/" + name + "/Body"), name + "/Body");
                Assert.IsNotNull(Resources.Load<Texture2D>("BiomeCharacters/" + name + "/Face"), name + "/Face");
            }
            Assert.IsNotNull(Resources.Load<Texture2D>("BiomeCharacters/Virus"), "Cells.png renamed Virus.png (decision D1)");
            Assert.IsNull(Resources.Load<Texture2D>("BiomeCharacters/Cells"), "no Cells.png left");
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sound sets.

        [Test]
        public void Biomes5_AirClipSetFillsEverySlotWithItsClips()
        {
            var set = new AirSfx();
            Assert.AreEqual(BiomeId.Air, set.Biome);
            Assert.AreEqual(AirSfx.ClipCount, Enum.GetValues(typeof(AirSfx.Clip)).Length);
            Assert.IsTrue(AirSfx.IsLoop(AirSfx.Clip.Whistle) && AirSfx.IsLoop(AirSfx.Clip.Wind));
            Assert.AreEqual(SfxSynth.SparkLoopSeconds, AirSfx.DurationOf(AirSfx.Clip.Whistle), 1e-9, "the chase loop lasts like the liquid spark loop");
            set.Build(SfxSynth.SampleRate);
            AudioClip[] clips = { set.Exit, set.Return, set.Fill, set.Cut, set.TensionLoop, set.Caught, set.LoopLost, set.Ambient, set.Grow };
            try
            {
                foreach (AudioClip clip in clips) Assert.IsNotNull(clip);
                Assert.AreEqual("pio_air_Pop", set.Exit.name);
                Assert.AreEqual("pio_air_Wind", set.Ambient.name);
                Assert.AreEqual("pio_air_Drift", set.Grow.name);
                Assert.AreEqual(AirSfx.SampleCount(AirSfx.Clip.Gust, SfxSynth.SampleRate), set.Fill.samples);
                Assert.That(set.Fill.length, Is.GreaterThan(BiomeTheme.Get(BiomeId.Air).FillDuration), "the gust covers the air fill");
                Assert.AreEqual(SfxSynth.SampleRate, set.Ambient.frequency);
                Assert.AreEqual(6f, set.AccentMinSeconds, 1e-6f);
                Assert.AreEqual(12f, set.AccentMaxSeconds, 1e-6f);
            }
            finally
            {
                foreach (AudioClip clip in clips) if (clip != null) Object.DestroyImmediate(clip);
            }
            Assert.AreEqual(0.09f, Sfx.AirBedVolume, 1e-6f);
            Assert.AreEqual(Sfx.AirBedVolume, SfxScope.BedVolume(BiomeId.Air), 1e-6f);
        }

        [Test]
        public void Biomes5_VirusClipSetFillsEverySlotWithItsClips()
        {
            var set = new VirusSfx();
            Assert.AreEqual(BiomeId.Virus, set.Biome);
            Assert.AreEqual(VirusSfx.ClipCount, Enum.GetValues(typeof(VirusSfx.Clip)).Length);
            Assert.IsTrue(VirusSfx.IsLoop(VirusSfx.Clip.Throb) && VirusSfx.IsLoop(VirusSfx.Clip.Bed));
            Assert.AreEqual(SfxSynth.SparkLoopSeconds, VirusSfx.DurationOf(VirusSfx.Clip.Throb), 1e-9, "the chase loop lasts like the liquid spark loop");
            set.Build(SfxSynth.SampleRate);
            AudioClip[] clips = { set.Exit, set.Return, set.Fill, set.Cut, set.TensionLoop, set.Caught, set.LoopLost, set.Ambient, set.Grow };
            try
            {
                foreach (AudioClip clip in clips) Assert.IsNotNull(clip);
                Assert.AreEqual("pio_virus_Squelch", set.Exit.name);
                Assert.AreEqual("pio_virus_Bed", set.Ambient.name);
                Assert.AreEqual("pio_virus_Bud", set.Grow.name);
                Assert.AreEqual(VirusSfx.SampleCount(VirusSfx.Clip.Bubbling, SfxSynth.SampleRate), set.Fill.samples);
                Assert.That(set.Fill.length, Is.GreaterThan(BiomeTheme.Get(BiomeId.Virus).FillDuration), "the bubbling covers the virus fill");
                Assert.AreEqual(SfxSynth.SampleRate, set.Ambient.frequency);
                Assert.AreEqual(5f, set.AccentMinSeconds, 1e-6f);
                Assert.AreEqual(10f, set.AccentMaxSeconds, 1e-6f);
            }
            finally
            {
                foreach (AudioClip clip in clips) if (clip != null) Object.DestroyImmediate(clip);
            }
            Assert.AreEqual(0.11f, Sfx.VirusBedVolume, 1e-6f);
            Assert.AreEqual(Sfx.VirusBedVolume, SfxScope.BedVolume(BiomeId.Virus), 1e-6f);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Effects.

        [Test]
        public void Biomes5_EffectsRespectTheParticleCapAndUseShapesOfTheirOwn()
        {
            Assert.That(AirFx.MaxParticles, Is.LessThanOrEqualTo(200), "contract 25.5 particle cap");
            Assert.That(VirusFx.MaxParticles, Is.LessThanOrEqualTo(200), "contract 25.5 particle cap");
            Assert.AreEqual(typeof(AirFx), BiomeFx.ComponentTypeOf(BiomeId.Air));
            Assert.AreEqual(typeof(VirusFx), BiomeFx.ComponentTypeOf(BiomeId.Virus));
            // The shared views send shapes 0 to 5 and the trait shapes 16 to 21: a biome's own shapes sit between them.
            foreach (int shape in new[] { AirFx.ShapeBubble, AirFx.ShapePop, AirFx.ShapePuff, VirusFx.ShapeSpore, VirusFx.ShapePop, VirusFx.ShapeFlake })
            {
                Assert.That(shape, Is.InRange(6, 15), "biome shape " + shape);
            }
            Assert.That(AirFx.BubbleLifeMin, Is.GreaterThan(0f).And.LessThan(AirFx.BubbleLifeMax));
            Assert.That(VirusFx.SporeLifeMin, Is.GreaterThan(0f).And.LessThan(VirusFx.SporeLifeMax));
            Assert.That(VirusFx.FlakeLifeMin, Is.GreaterThan(0f).And.LessThan(VirusFx.FlakeLifeMax));
            Assert.That(AirFx.ChainPopDelayMin, Is.GreaterThan(0f).And.LessThan(AirFx.ChainPopDelayMax));
        }

        [Test]
        public void Biomes5_TheGlintOfBothOverlaysFitsTheActorsGlintQuad()
        {
            string air = File.ReadAllText(ShaderPath("AirOverlay.hlsl"));
            double gust = Define(air, "PIO_AIR_GUST_DISC");
            Assert.AreEqual(0.11, gust, 0.02, "the gust: a white disc of about 0.11 u");
            Assert.That(gust * 2.0, Is.LessThan(RetractionView.GlintHalfSize), "the disc sits well inside the glint quad");

            string virus = File.ReadAllText(ShaderPath("VirusOverlay.hlsl"));
            double disc = Define(virus, "PIOV_GLINT_DISC");
            double halo = Define(virus, "PIOV_GLINT_HALO");
            Assert.AreEqual(0.11, disc, 0.02, "the antibody pulse: a white disc of about 0.11 u");
            Assert.That(halo, Is.LessThanOrEqualTo(RetractionView.GlintHalfSize), "the halo fits the glint quad (cross-package value)");
            Assert.That(disc * 2.0, Is.LessThan(halo), "the disc sits well inside its halo");
        }

        private static string ShaderPath(string name)
        {
            return Path.Combine(Application.dataPath, "Resources", "Shaders", name);
        }

        private static double Define(string src, string name)
        {
            Match m = Regex.Match(src, @"#define\s+" + name + @"\s+([0-9.]+)");
            Assert.IsTrue(m.Success, name);
            return double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }
    }
}
