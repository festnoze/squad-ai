// Ground pictures (2026-12-02): repeatable pictures of the free ground of a round (what no domain covers), drawn by the
// biome composites in place of their procedural ground (PIO_GroundPicture, CountryDistance.hlsl).
//
// The pictures are whatever textures sit in Assets/Resources/Backgrounds: the folder is scanned once, at the first use,
// so adding a picture to the game is dropping a repeatable PNG in that folder (no code change). The scan only keeps the
// names: one picture is loaded at a time, by the renderer.
//
// The option "Fond de carte" (SaveData.GroundPicture) holds a choice by name: Random, the default (another picture of the
// folder at every round), Auto (each biome shows its own picture, BiomePicture below), Classic (the procedural ground of
// before, no picture), or the file name of one picture for every biome. A picture can have settings in Known (translated
// name, side of a tile on the ground, brightness); a file that is not listed there works with the defaults and is named
// after its file.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class GroundPictures
    {
        /// <summary>The scanned folder, under Resources.</summary>
        public const string Folder = "Backgrounds";
        /// <summary>The choices that are not a picture.</summary>
        public const string Random = "random", Auto = "auto", Classic = "classic";
        public const string DefaultChoice = Random;
        /// <summary>Side of one tile on the ground of a picture without settings, in world units.</summary>
        public const float DefaultTileUnits = 16f;

        public sealed class Entry
        {
            /// <summary>File name in Resources/Backgrounds, without extension.</summary>
            public string File;
            /// <summary>Strings key of its name in the Options; null: named after its file.</summary>
            public string NameKey;
            /// <summary>Side of one tile on the ground, in world units (the default view is about 13 units wide).</summary>
            public float TileUnits = DefaultTileUnits;
            /// <summary>Brightness factor applied to the picture (1 = as painted).</summary>
            public float Brightness = 1f;
        }

        /// <summary>Optional settings of the pictures, by file name.</summary>
        public static readonly Entry[] Known =
        {
            // Removed from the folder on 2026-12-04 (designer's choice; the tiles stay in ArtHandoff/Backgrounds):
            // electronics-tile, embers-tile, brushed-metal-light-tile, copper-hex-tile.
            new Entry { File = "clouds-tile", NameKey = "ground.clouds", TileUnits = 20f },
            new Entry { File = "circuit-gold-tile", NameKey = "ground.circuit", TileUnits = 18f },
            new Entry { File = "brushed-metal-horizontal-tile", NameKey = "ground.brushed", TileUnits = 14f },
            new Entry { File = "water-ripples-tile", NameKey = "ground.water", TileUnits = 16f },
            new Entry { File = "clouds-light-tile", NameKey = "ground.clouds_light", TileUnits = 18f },
            new Entry { File = "embers-warm-tile", NameKey = "ground.embers_warm", TileUnits = 16f },
            new Entry { File = "cells-tile", NameKey = "ground.cells", TileUnits = 18f },
            // 2026-12-04: the frosted circuit has the dense mirrored pattern circuit-gold-tile had until that day (the gold
            // one is now a sparser asymmetric circuit under the same file name), hence the same scale.
            new Entry { File = "circuit-frost-tile", NameKey = "ground.circuit_frost", TileUnits = 18f },
            new Entry { File = "sandstone-tile", NameKey = "ground.sandstone", TileUnits = 16f },
            new Entry { File = "frost-tile", NameKey = "ground.frost", TileUnits = 16f },
        };

        /// <summary>
        /// The picture each biome shows with the Auto choice: file name by BiomeId (Liquid, Fire, Electric, Air, Virus).
        /// Since 2026-12-04 Fire shows the warm embers and Electric the gold circuit (their former pictures, embers-tile
        /// and electronics-tile, left the folder).
        /// </summary>
        public static readonly string[] BiomePicture =
        {
            "water-ripples-tile", "embers-warm-tile", "circuit-gold-tile", "clouds-tile", "cells-tile",
        };

        private static Entry[] entries;

        /// <summary>The pictures of the folder, sorted by file name (scanned at the first use).</summary>
        public static IReadOnlyList<Entry> Entries
        {
            get
            {
                if (entries == null) Scan();
                return entries;
            }
        }

        /// <summary>
        /// Lists the textures of Resources/Backgrounds. Resources has no directory listing, so the textures are loaded to
        /// read their names and unloaded at once (call it while no picture is in use: the renderer loads its own after).
        /// </summary>
        public static void Scan()
        {
            Texture2D[] found = Resources.LoadAll<Texture2D>(Folder);
            var names = new List<string>();
            foreach (Texture2D t in found)
            {
                if (t == null || string.IsNullOrEmpty(t.name) || names.Contains(t.name)) continue;
                names.Add(t.name);
            }
            foreach (Texture2D t in found)
            {
                if (t != null) Resources.UnloadAsset(t);
            }
            entries = BuildEntries(names);
        }

        /// <summary>The entries of a list of file names: sorted, each with its settings of Known or the defaults.</summary>
        public static Entry[] BuildEntries(IEnumerable<string> files)
        {
            var sorted = new List<string>(files);
            sorted.Sort(StringComparer.Ordinal);
            var list = new Entry[sorted.Count];
            for (int i = 0; i < list.Length; i++)
            {
                Entry known = Array.Find(Known, k => k.File == sorted[i]);
                list[i] = known ?? new Entry { File = sorted[i] };
            }
            return list;
        }

        /// <summary>Index of a picture by file name, -1 when the folder does not hold it.</summary>
        public static int IndexOf(string file)
        {
            IReadOnlyList<Entry> all = Entries;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].File == file) return i;
            }
            return -1;
        }

        /// <summary>A stored choice as a valid one (a picture that left the folder gives the default).</summary>
        public static string Canonical(string choice)
        {
            if (choice == Random || choice == Auto || choice == Classic) return choice;
            return !string.IsNullOrEmpty(choice) && IndexOf(choice) >= 0 ? choice : DefaultChoice;
        }

        /// <summary>The choice after this one in the Options: Random, Auto, Classic, then each picture, around.</summary>
        public static string Next(string choice)
        {
            choice = Canonical(choice);
            IReadOnlyList<Entry> all = Entries;
            if (choice == Random) return Auto;
            if (choice == Auto) return Classic;
            if (choice == Classic) return all.Count > 0 ? all[0].File : Random;
            int i = IndexOf(choice);
            return i + 1 < all.Count ? all[i + 1].File : Random;
        }

        /// <summary>The name of a choice in the Options, in the current language.</summary>
        public static string Label(string choice)
        {
            choice = Canonical(choice);
            if (choice == Random) return Strings.Get("ground.random");
            if (choice == Auto) return Strings.Get("ground.auto");
            if (choice == Classic) return Strings.Get("ground.classic");
            Entry entry = Entries[IndexOf(choice)];
            return entry.NameKey != null ? Strings.Get(entry.NameKey) : NameFromFile(entry.File);
        }

        /// <summary>A readable name from a file name: "water-ripples-tile" gives "Water ripples".</summary>
        public static string NameFromFile(string file)
        {
            if (string.IsNullOrEmpty(file)) return "";
            string s = file;
            if (s.EndsWith("-tile", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 5);
            s = s.Replace('-', ' ').Replace('_', ' ').Trim();
            return s.Length == 0 ? file : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>
        /// The index of the next random picture among count: never the previous one when there is a choice. roll is any
        /// number (the renderer gives a random one), so the draw itself can be tested.
        /// </summary>
        public static int PickRandom(int count, int previous, int roll)
        {
            if (count <= 0) return -1;
            roll = roll < 0 ? -(roll + 1) : roll;
            if (count == 1 || previous < 0 || previous >= count) return roll % count;
            return (previous + 1 + roll % (count - 1)) % count;
        }

        /// <summary>
        /// The picture a choice shows in a biome; null for the procedural ground. randomIndex is the picture drawn for the
        /// round (PickRandom), used by the Random choice.
        /// </summary>
        public static Entry Resolve(string choice, BiomeId biome, int randomIndex)
        {
            choice = Canonical(choice);
            if (choice == Classic) return null;
            IReadOnlyList<Entry> all = Entries;
            if (choice == Random) return randomIndex >= 0 && randomIndex < all.Count ? all[randomIndex] : null;
            if (choice == Auto)
            {
                int k = (int)BiomeTheme.Clamp((int)biome);
                int index = k < BiomePicture.Length ? IndexOf(BiomePicture[k]) : -1;
                return index >= 0 ? all[index] : null;
            }
            return all[IndexOf(choice)];
        }

        /// <summary>_PIO_GroundTexParams of a loaded picture (x = on, y = tiles per unit, z = brightness, w = texels per side).</summary>
        public static Vector4 ShaderParams(Entry entry, Texture texture)
        {
            if (entry == null || texture == null) return Vector4.zero;
            return new Vector4(1f, 1f / Mathf.Max(1f, entry.TileUnits), Mathf.Max(0f, entry.Brightness), Mathf.Max(1, texture.width));
        }
    }
}
