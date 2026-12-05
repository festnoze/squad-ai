// Ground pictures (2026-12-02): repeatable pictures of the free ground of a round (what no domain covers), drawn by the
// biome composites in place of their procedural ground (PIO_GroundPicture, CountryDistance.hlsl).
//
// The pictures are whatever textures sit in Assets/Resources/Backgrounds: the folder is scanned once, at the first use,
// so adding a picture to the game is dropping a repeatable PNG in that folder (no code change). The scan only keeps the
// names: one picture is loaded at a time, by the renderer.
//
// Since 2026-12-05 the name shown in the Options comes from the file name, which holds both languages:
// "Nom français (English name).png" (LabelOf). The Options list the pictures in the alphabetical order of the label of the
// current language, ignoring case and accents (MenuOrder); the random draw uses the file-name order (Entries), which does
// not depend on the language.
//
// The option "Fond de carte" (SaveData.GroundPicture) holds a choice by name: Random, the default (another picture of the
// folder at every round), Classic (the procedural ground of each biome, no picture), or the file name of one picture for
// every biome. No picture has code of its own and the code names no picture: every picture is drawn at the same scale
// (TileUnits) and as painted, so adding, removing or renaming a file never needs a code change. A stored choice whose file
// left the folder gives Random. The Auto choice (each biome with its own picture) was removed on 2026-12-05: a stored
// "auto" gives Random too.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class GroundPictures
    {
        /// <summary>The scanned folder, under Resources.</summary>
        public const string Folder = "Backgrounds";
        /// <summary>The choices that are not a picture.</summary>
        public const string Random = "random", Classic = "classic";
        public const string DefaultChoice = Random;
        /// <summary>
        /// Side of one tile on the ground, in world units (the default view is about 13 units wide); the same for every
        /// picture: since 2026-12-05 no picture has settings of its own (scale and brightness are in the picture itself).
        /// </summary>
        public const float TileUnits = 16f;

        public sealed class Entry
        {
            /// <summary>File name in Resources/Backgrounds, without extension: "Nom français (English name)".</summary>
            public string File;

            /// <summary>Its name in the Options, in a language (Strings.French or Strings.English).</summary>
            public string Label(int language) => LabelOf(File, language);
        }

        private static Entry[] entries;
        private static Entry[] menuOrder;
        private static Entry[] menuSource;
        private static int menuLanguage = -1;

        /// <summary>The pictures of the folder, sorted by file name (ordinal; the order of the random draw).</summary>
        public static IReadOnlyList<Entry> Entries
        {
            get
            {
                if (entries == null) Scan();
                return entries;
            }
        }

        /// <summary>The pictures in the order of the Options: by label of the current language (SortForMenu).</summary>
        public static IReadOnlyList<Entry> MenuOrder
        {
            get
            {
                if (entries == null) Scan();
                int language = Strings.Language;
                if (menuOrder == null || menuSource != entries || menuLanguage != language)
                {
                    menuOrder = SortForMenu(entries, language);
                    menuSource = entries;
                    menuLanguage = language;
                }
                return menuOrder;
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

        /// <summary>The entries of a list of file names, sorted by file name (ordinal).</summary>
        public static Entry[] BuildEntries(IEnumerable<string> files)
        {
            var sorted = new List<string>(files);
            sorted.Sort(StringComparer.Ordinal);
            var list = new Entry[sorted.Count];
            for (int i = 0; i < list.Length; i++) list[i] = new Entry { File = sorted[i] };
            return list;
        }

        /// <summary>
        /// Entries sorted for the Options in a language: by label, ignoring case and accents (SortKey), then by file name
        /// so the order is total.
        /// </summary>
        public static Entry[] SortForMenu(IEnumerable<Entry> list, int language)
        {
            var sorted = new List<Entry>(list);
            var keys = new Dictionary<Entry, string>();
            foreach (Entry e in sorted) keys[e] = SortKey(e.Label(language));
            sorted.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(keys[a], keys[b]);
                return c != 0 ? c : string.CompareOrdinal(a.File, b.File);
            });
            return sorted.ToArray();
        }

        /// <summary>
        /// The name of a picture in a language, from its file name "Nom français (English name)": French gives the part
        /// before the last " (", English the part inside the parentheses. A name without that form (or with an empty
        /// part) is shown whole in both languages.
        /// </summary>
        public static string LabelOf(string file, int language)
        {
            if (string.IsNullOrEmpty(file)) return "";
            int open = file.LastIndexOf(" (", StringComparison.Ordinal);
            if (open > 0 && file[file.Length - 1] == ')')
            {
                string french = file.Substring(0, open).Trim();
                string english = file.Substring(open + 2, file.Length - open - 3).Trim();
                if (french.Length > 0 && english.Length > 0) return language == Strings.English ? english : french;
            }
            return file;
        }

        /// <summary>
        /// A label folded for sorting: lower case, the accents of the Latin letters removed (precomposed or combining),
        /// œ and æ spelled out. A fixed table rather than the culture's collation, so the order is the same everywhere.
        /// </summary>
        public static string SortKey(string label)
        {
            if (string.IsNullOrEmpty(label)) return "";
            var sb = new StringBuilder(label.Length);
            foreach (char ch in label)
            {
                if (ch >= '̀' && ch <= 'ͯ') continue;     // combining accents (a decomposed name)
                char c = char.ToLowerInvariant(ch);
                switch (c)
                {
                    case 'à': case 'á': case 'â': case 'ã': case 'ä': case 'å': sb.Append('a'); break;
                    case 'æ': sb.Append("ae"); break;
                    case 'ç': sb.Append('c'); break;
                    case 'è': case 'é': case 'ê': case 'ë': sb.Append('e'); break;
                    case 'ì': case 'í': case 'î': case 'ï': sb.Append('i'); break;
                    case 'ñ': sb.Append('n'); break;
                    case 'ò': case 'ó': case 'ô': case 'õ': case 'ö': case 'ø': sb.Append('o'); break;
                    case 'œ': sb.Append("oe"); break;
                    case 'ù': case 'ú': case 'û': case 'ü': sb.Append('u'); break;
                    case 'ý': case 'ÿ': sb.Append('y'); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Index of a picture in Entries by file name, -1 when the folder does not hold it.</summary>
        public static int IndexOf(string file)
        {
            return IndexIn(Entries, file);
        }

        private static int IndexIn(IReadOnlyList<Entry> list, string file)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].File == file) return i;
            }
            return -1;
        }

        /// <summary>
        /// A stored choice as a valid one: a picture the folder no longer holds (removed, renamed) or the former "auto"
        /// choice gives the default.
        /// </summary>
        public static string Canonical(string choice)
        {
            if (choice == Random || choice == Classic) return choice;
            if (string.IsNullOrEmpty(choice)) return DefaultChoice;
            return IndexOf(choice) >= 0 ? choice : DefaultChoice;
        }

        /// <summary>The choice after this one in the Options: Random, Classic, then each picture (MenuOrder), around.</summary>
        public static string Next(string choice)
        {
            choice = Canonical(choice);
            IReadOnlyList<Entry> menu = MenuOrder;
            if (choice == Random) return Classic;
            if (choice == Classic) return menu.Count > 0 ? menu[0].File : Random;
            int i = IndexIn(menu, choice);
            return i + 1 < menu.Count ? menu[i + 1].File : Random;
        }

        /// <summary>The name of a choice in the Options, in the current language.</summary>
        public static string Label(string choice)
        {
            choice = Canonical(choice);
            if (choice == Random) return Strings.Get("ground.random");
            if (choice == Classic) return Strings.Get("ground.classic");
            return LabelOf(choice, Strings.Language);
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
        /// The picture a choice shows (the same in every biome); null for the procedural ground. randomIndex is the picture
        /// drawn for the round (PickRandom, an index in Entries), used by the Random choice.
        /// </summary>
        public static Entry Resolve(string choice, int randomIndex)
        {
            choice = Canonical(choice);
            if (choice == Classic) return null;
            IReadOnlyList<Entry> all = Entries;
            if (choice == Random) return randomIndex >= 0 && randomIndex < all.Count ? all[randomIndex] : null;
            return all[IndexOf(choice)];
        }

        /// <summary>_PIO_GroundTexParams of a loaded picture (x = on, y = tiles per unit, z = brightness, w = texels per side).</summary>
        public static Vector4 ShaderParams(Entry entry, Texture texture)
        {
            if (entry == null || texture == null) return Vector4.zero;
            return new Vector4(1f, 1f / TileUnits, 1f, Mathf.Max(1, texture.width));
        }
    }
}
