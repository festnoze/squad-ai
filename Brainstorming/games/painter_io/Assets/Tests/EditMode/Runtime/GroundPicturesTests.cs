// EditMode tests of the pure parts of GroundPictures (contract 15.9): the random draw of a round, the entries built from
// a list of file names and the name given to a picture without settings.
using NUnit.Framework;
using PainterIO.Runtime;

namespace PainterIO.Tests
{
    public class GroundPicturesTests
    {
        [Test]
        public void GroundPictures_RandomDrawNeverRepeatsAndReachesEveryPicture()
        {
            const int count = 11;
            var seen = new bool[count];
            int previous = -1;
            var rolls = new System.Random(12345);
            for (int i = 0; i < 500; i++)
            {
                int next = GroundPictures.PickRandom(count, previous, rolls.Next(1 << 20));
                Assert.That(next, Is.InRange(0, count - 1));
                Assert.That(next, Is.Not.EqualTo(previous), "draw " + i);
                seen[next] = true;
                previous = next;
            }
            Assert.That(seen, Has.All.True);
            // From one picture, every other one can come out, and only those.
            var reached = new bool[count];
            for (int roll = 0; roll < count - 1; roll++) reached[GroundPictures.PickRandom(count, 4, roll)] = true;
            for (int i = 0; i < count; i++) Assert.That(reached[i], Is.EqualTo(i != 4), "picture " + i);
            Assert.That(GroundPictures.PickRandom(0, -1, 5), Is.EqualTo(-1));
            Assert.That(GroundPictures.PickRandom(1, 0, 5), Is.EqualTo(0));
            Assert.That(GroundPictures.PickRandom(3, 1, -4), Is.InRange(0, 2));
        }

        [Test]
        public void GroundPictures_AFileWithoutSettingsGetsTheDefaults()
        {
            GroundPictures.Entry[] entries = GroundPictures.BuildEntries(new[] { "zebra-stripes-tile", "clouds-tile", "lava_flow" });
            Assert.That(entries.Length, Is.EqualTo(3));
            Assert.That(entries[0].File, Is.EqualTo("clouds-tile"));
            Assert.That(entries[0].NameKey, Is.EqualTo("ground.clouds"));
            Assert.That(entries[0].TileUnits, Is.EqualTo(20f));
            Assert.That(entries[2].File, Is.EqualTo("zebra-stripes-tile"));
            Assert.That(entries[2].NameKey, Is.Null);
            Assert.That(entries[2].TileUnits, Is.EqualTo(GroundPictures.DefaultTileUnits));
            Assert.That(entries[2].Brightness, Is.EqualTo(1f));
            Assert.That(GroundPictures.NameFromFile("zebra-stripes-tile"), Is.EqualTo("Zebra stripes"));
            Assert.That(GroundPictures.NameFromFile("lava_flow"), Is.EqualTo("Lava flow"));
            foreach (GroundPictures.Entry known in GroundPictures.Known)
            {
                Assert.That(Strings.Get(known.NameKey), Is.Not.EqualTo(known.NameKey), known.File);
            }
        }

        [Test]
        public void GroundPictures_EachOfTheFiveBiomesHasItsAutoPicture()
        {
            // Decision D5 of docs/NEW_BIOMES_AIR_VIRUS.md: Liquid moves to the water ripples, Air takes the clouds, Virus
            // the new dark cells tile. Since 2026-12-04 Fire shows the warm embers and Electricity the gold circuit: their
            // former pictures (embers-tile, electronics-tile) left the folder with brushed-metal-light and copper-hex.
            Assert.That(GroundPictures.BiomePicture.Length, Is.EqualTo(BiomeTheme.Count));
            Assert.That(GroundPictures.BiomePicture[(int)BiomeId.Liquid], Is.EqualTo("water-ripples-tile"));
            Assert.That(GroundPictures.BiomePicture[(int)BiomeId.Fire], Is.EqualTo("embers-warm-tile"));
            Assert.That(GroundPictures.BiomePicture[(int)BiomeId.Electric], Is.EqualTo("circuit-gold-tile"));
            foreach (string gone in new[] { "embers-tile", "electronics-tile", "brushed-metal-light-tile", "copper-hex-tile" })
            {
                Assert.That(GroundPictures.IndexOf(gone), Is.EqualTo(-1), gone + " is no longer a choice");
                Assert.That(System.Array.Exists(GroundPictures.Known, k => k.File == gone), Is.False, gone);
                Assert.That(GroundPictures.Canonical(gone), Is.EqualTo(GroundPictures.Random), "a save that held " + gone);
            }
            Assert.That(GroundPictures.BiomePicture[(int)BiomeId.Air], Is.EqualTo("clouds-tile"));
            Assert.That(GroundPictures.BiomePicture[(int)BiomeId.Virus], Is.EqualTo("cells-tile"));
            for (int b = 0; b < BiomeTheme.Count; b++)
            {
                string file = GroundPictures.BiomePicture[b];
                Assert.That(GroundPictures.IndexOf(file), Is.GreaterThanOrEqualTo(0), file + " is in Resources/Backgrounds");
                GroundPictures.Entry auto = GroundPictures.Resolve(GroundPictures.Auto, (BiomeId)b, -1);
                Assert.That(auto, Is.Not.Null, (BiomeId)b + ": Auto shows a picture");
                Assert.That(auto.File, Is.EqualTo(file), (BiomeId)b + ": Auto shows its own picture");
            }
            GroundPictures.Entry cells = System.Array.Find(GroundPictures.Known, k => k.File == "cells-tile");
            Assert.That(cells, Is.Not.Null, "the Virus tile has its settings");
            Assert.That(cells.NameKey, Is.EqualTo("ground.cells"));
            Assert.That(cells.TileUnits, Is.EqualTo(18f));
            Assert.That(Strings.Get("ground.cells", Strings.French), Is.EqualTo("Cellules"));
            Assert.That(Strings.Get("ground.cells", Strings.English), Is.EqualTo("Cells"));
        }
    }
}
