// EditMode tests of GroundPictures (contract 15.9): the random draw of a round, the entries built from a list of file
// names, the names read from the file names ("Nom français (English name)"), the order of the Options (by label of the
// language, ignoring case and accents), stored choices whose file left the folder, and the pictures of the folder. No test
// depends on which pictures the folder holds (the designer adds and removes them freely).
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;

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
        public void GroundPictures_TheLabelComesFromTheFileNameInBothLanguages()
        {
            Assert.That(GroundPictures.LabelOf("Mosaïque hexagonale (Hexagonal mosaic)", Strings.French), Is.EqualTo("Mosaïque hexagonale"));
            Assert.That(GroundPictures.LabelOf("Mosaïque hexagonale (Hexagonal mosaic)", Strings.English), Is.EqualTo("Hexagonal mosaic"));
            Assert.That(GroundPictures.LabelOf("Carrelage raccord (Tiles seamless)", Strings.French), Is.EqualTo("Carrelage raccord"));
            Assert.That(GroundPictures.LabelOf("Carrelage raccord (Tiles seamless)", Strings.English), Is.EqualTo("Tiles seamless"));
            // Without the form "French (English)", the whole name in both languages.
            foreach (string whole in new[] { "zebra-stripes-tile", "Lave", "Lave ()", "(Lava)", "Lave (Lava", "Lave(Lava)" })
            {
                Assert.That(GroundPictures.LabelOf(whole, Strings.French), Is.EqualTo(whole), whole);
                Assert.That(GroundPictures.LabelOf(whole, Strings.English), Is.EqualTo(whole), whole);
            }
            // A French name with its own parentheses: the last " (" separates the languages.
            Assert.That(GroundPictures.LabelOf("Pavés (ronds) (Cobblestones)", Strings.French), Is.EqualTo("Pavés (ronds)"));
            Assert.That(GroundPictures.LabelOf("Pavés (ronds) (Cobblestones)", Strings.English), Is.EqualTo("Cobblestones"));
            Assert.That(GroundPictures.LabelOf(null, Strings.French), Is.EqualTo(""));
            var entry = new GroundPictures.Entry { File = "Liège (Cork)" };
            Assert.That(entry.Label(Strings.French), Is.EqualTo("Liège"));
            Assert.That(entry.Label(Strings.English), Is.EqualTo("Cork"));
        }

        [Test]
        public void GroundPictures_EveryFileIsAChoiceWithTheSameScaleAndBrightness()
        {
            GroundPictures.Entry[] entries = GroundPictures.BuildEntries(new[] { "zebra-stripes-tile", "Nuages (Clouds)", "Lave (Lava)" });
            Assert.That(entries.Length, Is.EqualTo(3));
            // Sorted by file name (ordinal): the order of the random draw, the same in every language.
            Assert.That(entries[0].File, Is.EqualTo("Lave (Lava)"));
            Assert.That(entries[1].File, Is.EqualTo("Nuages (Clouds)"));
            Assert.That(entries[2].File, Is.EqualTo("zebra-stripes-tile"));
            // No picture has settings of its own (2026-12-05): one scale, brightness 1, whatever the name.
            var texture = new Texture2D(1024, 1024);
            try
            {
                foreach (GroundPictures.Entry e in entries)
                    Assert.That(GroundPictures.ShaderParams(e, texture), Is.EqualTo(new Vector4(1f, 1f / GroundPictures.TileUnits, 1f, 1024f)), e.File);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
            Assert.That(GroundPictures.ShaderParams(null, null), Is.EqualTo(Vector4.zero));
        }

        [Test]
        public void GroundPictures_TheOptionsAreInTheAlphabeticalOrderOfTheLanguageIgnoringCaseAndAccents()
        {
            Assert.That(GroundPictures.SortKey("Mosaïque hexagonale"), Is.EqualTo("mosaique hexagonale"));
            Assert.That(GroundPictures.SortKey("Tôle antidérapante"), Is.EqualTo("tole antiderapante"));
            Assert.That(GroundPictures.SortKey("Œillet Écrasé"), Is.EqualTo("oeillet ecrase"));
            Assert.That(GroundPictures.SortKey("Pavés"), Is.EqualTo("paves"), "a decomposed accent");
            GroundPictures.Entry[] entries = GroundPictures.BuildEntries(new[]
            {
                "Zinc (Zinc)", "Écume (foam)", "eau (Water)", "Œillet (Carnation)", "Acier brossé (Brushed steel)", "Lin (Linen)", "Liège (Cork)",
            });
            Assert.That(Labels(GroundPictures.SortForMenu(entries, Strings.French), Strings.French),
                        Is.EqualTo(new[] { "Acier brossé", "eau", "Écume", "Liège", "Lin", "Œillet", "Zinc" }));
            Assert.That(Labels(GroundPictures.SortForMenu(entries, Strings.English), Strings.English),
                        Is.EqualTo(new[] { "Brushed steel", "Carnation", "Cork", "foam", "Linen", "Water", "Zinc" }));
            // The variants of a material follow each other: "Carrelage", "Carrelage raccord", "Carrelage v2".
            GroundPictures.Entry[] variants = GroundPictures.BuildEntries(new[]
            {
                "Carrelage v2 (Tiles v2)", "Carrelage raccord (Tiles seamless)", "Carrelage (Tiles)", "Cellules (Cells)",
            });
            Assert.That(Labels(GroundPictures.SortForMenu(variants, Strings.French), Strings.French),
                        Is.EqualTo(new[] { "Carrelage", "Carrelage raccord", "Carrelage v2", "Cellules" }));
            Assert.That(Labels(GroundPictures.SortForMenu(variants, Strings.English), Strings.English),
                        Is.EqualTo(new[] { "Cells", "Tiles", "Tiles seamless", "Tiles v2" }));
        }

        [Test]
        public void GroundPictures_EveryPictureOfTheFolderIsAChoice()
        {
            // The names on disk are NFC (accents precomposed) so the same name compares equal on every platform.
            string folder = Path.Combine(Application.dataPath, "Resources", GroundPictures.Folder);
            var onDisk = new List<string>();
            foreach (string path in Directory.GetFiles(folder, "*.png"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                Assert.That(name.IsNormalized(NormalizationForm.FormC), Is.True, "not NFC: " + name);
                Assert.That(File.Exists(path + ".meta"), Is.True, "no meta: " + name);
                onDisk.Add(name);
            }
            Assert.That(onDisk.Count, Is.GreaterThan(0), "the folder holds pictures");
            Assert.That(GroundPictures.Entries.Count, Is.EqualTo(onDisk.Count), "the scan finds every PNG");
            foreach (string name in onDisk)
            {
                Assert.That(GroundPictures.IndexOf(name), Is.GreaterThanOrEqualTo(0), name);
                // Every picture follows the naming rule: a French and an English name.
                Assert.That(GroundPictures.LabelOf(name, Strings.French), Is.Not.EqualTo(name), "no English part: " + name);
            }

            // The random draw uses the ordinal file-name order, whatever the language.
            var ordinal = new List<string>(onDisk);
            ordinal.Sort(System.StringComparer.Ordinal);
            for (int i = 0; i < ordinal.Count; i++) Assert.That(GroundPictures.Entries[i].File, Is.EqualTo(ordinal[i]));

            // The menu order of the real pictures, in both languages (whatever pictures the folder holds).
            string[] french = Labels(GroundPictures.SortForMenu(GroundPictures.Entries, Strings.French), Strings.French);
            string[] english = Labels(GroundPictures.SortForMenu(GroundPictures.Entries, Strings.English), Strings.English);
            for (int i = 1; i < french.Length; i++)
            {
                Assert.That(string.CompareOrdinal(GroundPictures.SortKey(french[i - 1]), GroundPictures.SortKey(french[i])), Is.LessThanOrEqualTo(0), french[i]);
                Assert.That(string.CompareOrdinal(GroundPictures.SortKey(english[i - 1]), GroundPictures.SortKey(english[i])), Is.LessThanOrEqualTo(0), english[i]);
            }
        }

        [Test]
        public void GroundPictures_NextStepsThroughTheMenuOrderOfTheCurrentLanguage()
        {
            IReadOnlyList<GroundPictures.Entry> menu = GroundPictures.MenuOrder;
            Assert.That(menu.Count, Is.EqualTo(GroundPictures.Entries.Count));
            GroundPictures.Entry[] expected = GroundPictures.SortForMenu(GroundPictures.Entries, Strings.Language);
            for (int i = 0; i < menu.Count; i++) Assert.That(menu[i].File, Is.EqualTo(expected[i].File));
            Assert.That(GroundPictures.Next(GroundPictures.Random), Is.EqualTo(GroundPictures.Classic));
            string choice = GroundPictures.Classic;
            for (int i = 0; i < menu.Count; i++)
            {
                choice = GroundPictures.Next(choice);
                Assert.That(choice, Is.EqualTo(menu[i].File), "step " + i);
                Assert.That(GroundPictures.Label(choice), Is.EqualTo(GroundPictures.LabelOf(choice, Strings.Language)));
            }
            Assert.That(GroundPictures.Next(choice), Is.EqualTo(GroundPictures.Random), "around");
            // From a picture that left the folder, the step continues from Random.
            Assert.That(GroundPictures.Next("clouds-tile"), Is.EqualTo(GroundPictures.Classic));
        }

        [Test]
        public void GroundPictures_AStoredPictureThatLeftTheFolderGivesTheDefault()
        {
            // Former file names (renamed on 2026-12-05) and removed pictures are no longer choices: a save that holds
            // one shows Random, whatever the name.
            foreach (string gone in new[] { "clouds-tile", "cells-tile", "embers-tile", "Tôle antidérapante (Tread plate)", "Lave (Lava)" })
            {
                Assert.That(GroundPictures.IndexOf(gone), Is.EqualTo(-1), gone + " is not in the folder");
                Assert.That(GroundPictures.Canonical(gone), Is.EqualTo(GroundPictures.Random), "a save that held " + gone);
                Assert.That(GroundPictures.Label(gone), Is.EqualTo(GroundPictures.Label(GroundPictures.Random)), gone);
            }
            Assert.That(GroundPictures.Canonical(""), Is.EqualTo(GroundPictures.Random));
            Assert.That(GroundPictures.Canonical(null), Is.EqualTo(GroundPictures.Random));
            foreach (string kept in new[] { GroundPictures.Random, GroundPictures.Classic })
                Assert.That(GroundPictures.Canonical(kept), Is.EqualTo(kept));
            Assert.That(GroundPictures.Canonical("auto"), Is.EqualTo(GroundPictures.Random), "the Auto choice was removed");
            // Any picture of the folder stays as stored.
            foreach (GroundPictures.Entry e in GroundPictures.Entries)
                Assert.That(GroundPictures.Canonical(e.File), Is.EqualTo(e.File));
        }

        [Test]
        public void GroundPictures_EachChoiceResolvesToItsPicture()
        {
            // Classic: the procedural ground. Random: the picture drawn for the round. A picture: itself. The Auto choice
            // (removed on 2026-12-05) and a picture that left the folder act as Random.
            Assert.That(GroundPictures.Resolve(GroundPictures.Classic, 0), Is.Null);
            Assert.That(GroundPictures.Resolve(GroundPictures.Random, -1), Is.Null, "no picture drawn yet");
            for (int i = 0; i < GroundPictures.Entries.Count; i++)
            {
                GroundPictures.Entry e = GroundPictures.Entries[i];
                Assert.That(GroundPictures.Resolve(GroundPictures.Random, i), Is.SameAs(e));
                Assert.That(GroundPictures.Resolve(e.File, -1), Is.SameAs(e));
            }
            Assert.That(GroundPictures.Resolve("auto", 0), Is.SameAs(GroundPictures.Entries[0]));
            Assert.That(GroundPictures.Resolve("clouds-tile", 0), Is.SameAs(GroundPictures.Entries[0]));
        }

        private static string[] Labels(IReadOnlyList<GroundPictures.Entry> entries, int language)
        {
            var labels = new string[entries.Count];
            for (int i = 0; i < labels.Length; i++) labels[i] = entries[i].Label(language);
            return labels;
        }
    }
}
