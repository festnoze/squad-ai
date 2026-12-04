// Rule v2.12 (docs/COUNTRY_SIZE.md, replaces the country size option of contract 34): each country gets its own play area,
// derived from the rank of its real area (CountrySizing, Core). This class reads the two parameters (Resources/Config/
// country_size.json, overridden by the launch flags -countryLargestArea and -countrySizeRatio, and by tests), ranks the
// catalog and sets the arena half size of a country round. Only GameSession.CreateRound with a country applies it: the
// classic square arena, the attract match, the bonus levels, the probe, DevShot and every Core default keep their sizes.
using System;
using System.Collections.Generic;
using System.Globalization;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class CountrySize
    {
        /// <summary>The config file, under Resources (without the .json extension).</summary>
        public const string ConfigResource = "Config/country_size";

        /// <summary>The keys of country_size.json (JsonUtility: the field names ARE the json keys; unknown keys are ignored).</summary>
        [Serializable]
        private sealed class FileValues
        {
            public double largestArea = CountrySizing.DefaultLargestArea;
            public double sizeRatio = CountrySizing.DefaultSizeRatio;
        }

        private static bool fileLoaded;
        private static double fileLargestArea = CountrySizing.DefaultLargestArea, fileSizeRatio = CountrySizing.DefaultSizeRatio;
        private static double? testLargestArea, testSizeRatio;

        private static EuropeCatalog.Country[] rankedFrom;
        private static Dictionary<EuropeCatalog.Country, int> ranks;

        /// <summary>
        /// Play area of the largest country, in classic arenas (4096 u2): the test value when set, else
        /// -countryLargestArea, else country_size.json, else CountrySizing.DefaultLargestArea. Always in [0.25, 4].
        /// </summary>
        public static double LargestArea => testLargestArea ?? LaunchArgs.CountryLargestArea ?? FileLargestArea;

        /// <summary>
        /// Play area of the largest country divided by that of the smallest: the test value when set, else -countrySizeRatio,
        /// else country_size.json, else CountrySizing.DefaultSizeRatio. Always in [1, 10].
        /// </summary>
        public static double SizeRatio => testSizeRatio ?? LaunchArgs.CountrySizeRatio ?? FileSizeRatio;

        /// <summary>largestArea of country_size.json (code default when the file or the key is missing or broken).</summary>
        public static double FileLargestArea
        {
            get
            {
                LoadFile();
                return fileLargestArea;
            }
        }

        /// <summary>sizeRatio of country_size.json (code default when the file or the key is missing or broken).</summary>
        public static double FileSizeRatio
        {
            get
            {
                LoadFile();
                return fileSizeRatio;
            }
        }

        /// <summary>Tests: both parameters (clamped to the Core ranges), over the file and the launch flags, until ResetForTests.</summary>
        public static void SetForTests(double largestArea, double sizeRatio)
        {
            testLargestArea = CountrySizing.ClampLargestArea(largestArea);
            testSizeRatio = CountrySizing.ClampSizeRatio(sizeRatio);
        }

        /// <summary>Tests: back to the launch flags and the file.</summary>
        public static void ResetForTests()
        {
            testLargestArea = null;
            testSizeRatio = null;
        }

        /// <summary>The number of countries of the catalog (N of the progression).</summary>
        public static int CountryCount => EuropeCatalog.Load().countries.Length;

        /// <summary>
        /// The rank of a country of the catalog by real area (EuropeCatalog.Country.MapArea): 0 = smallest, ties broken by
        /// the ordinal order of the codes. Cached. A country outside the catalog gets the rank it would have among them.
        /// </summary>
        public static int RankOf(EuropeCatalog.Country country)
        {
            if (country == null) throw new ArgumentNullException(nameof(country));
            EuropeCatalog.Country[] all = EuropeCatalog.Load().countries;
            if (rankedFrom != all || ranks == null) BuildRanks(all);
            if (ranks.TryGetValue(country, out int rank)) return rank;
            int below = 0;
            double area = country.MapArea;
            foreach (EuropeCatalog.Country other in all)
            {
                int c = other.MapArea.CompareTo(area);
                if (c < 0 || (c == 0 && string.CompareOrdinal(other.code, country.code) < 0)) below++;
            }
            return below;
        }

        /// <summary>The target play area (u2) of a country at the current parameters, before the guards.</summary>
        public static double TargetPlayArea(EuropeCatalog.Country country)
        {
            return CountrySizing.TargetPlayArea(RankOf(country), CountryCount, LargestArea, SizeRatio);
        }

        /// <summary>The arena half size (u) of a country round at the current parameters (both guards applied).</summary>
        public static double HalfSizeOf(EuropeCatalog.Country country, double cellSize = Tuning.CellSize)
        {
            return CountrySizing.HalfSizeFor(TargetPlayArea(country), country.LevelArea, cellSize);
        }

        /// <summary>The play area (u2) the country really gets at the current parameters (after the snap and the guards).</summary>
        public static double PlayAreaOf(EuropeCatalog.Country country, double cellSize = Tuning.CellSize)
        {
            return CountrySizing.PlayAreaFor(HalfSizeOf(country, cellSize), country.LevelArea);
        }

        /// <summary>Sets config.ArenaHalfSize for a round on the country (call before EuropeCatalog.Country.Configure).</summary>
        public static void Apply(SimConfig config, EuropeCatalog.Country country)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (country == null) throw new ArgumentNullException(nameof(country));
            config.ArenaHalfSize = HalfSizeOf(country, config.CellSize);
        }

        /// <summary>
        /// The two values of a country_size.json text over the code defaults (a key left out keeps its default, each value
        /// is clamped). A broken or empty text gives the defaults and says why in 'problem' (null when all went well).
        /// </summary>
        public static void Parse(string json, out double largestArea, out double sizeRatio, out string problem)
        {
            problem = null;
            largestArea = CountrySizing.DefaultLargestArea;
            sizeRatio = CountrySizing.DefaultSizeRatio;
            if (string.IsNullOrWhiteSpace(json))
            {
                problem = "empty text";
                return;
            }
            var values = new FileValues();
            try
            {
                JsonUtility.FromJsonOverwrite(json, values);
            }
            catch (Exception e)
            {
                problem = e.Message;
                return;
            }
            largestArea = CountrySizing.ClampLargestArea(values.largestArea);
            sizeRatio = CountrySizing.ClampSizeRatio(values.sizeRatio);
            if (largestArea != values.largestArea) problem = "largestArea " + Text(values.largestArea) + " out of range, " + Text(largestArea) + " used";
            if (sizeRatio != values.sizeRatio)
                problem = (problem == null ? "" : problem + "; ") + "sizeRatio " + Text(values.sizeRatio) + " out of range, " + Text(sizeRatio) + " used";
        }

        private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);

        /// <summary>Reads country_size.json again on the next use (tests, or after editing the file in the editor).</summary>
        public static void ReloadFile()
        {
            fileLoaded = false;
        }

        private static void LoadFile()
        {
            if (fileLoaded) return;
            fileLoaded = true;
            fileLargestArea = CountrySizing.DefaultLargestArea;
            fileSizeRatio = CountrySizing.DefaultSizeRatio;
            try
            {
                TextAsset asset = Resources.Load<TextAsset>(ConfigResource);
                if (asset == null)
                {
                    Debug.LogWarning("[CountrySize] Resources/" + ConfigResource + ".json is missing: code defaults");
                    return;
                }
                Parse(asset.text, out fileLargestArea, out fileSizeRatio, out string problem);
                if (problem != null) Debug.LogWarning("[CountrySize] Resources/" + ConfigResource + ".json: " + problem);
            }
            catch (Exception e)
            {
                fileLargestArea = CountrySizing.DefaultLargestArea;
                fileSizeRatio = CountrySizing.DefaultSizeRatio;
                Debug.LogWarning("[CountrySize] Resources/" + ConfigResource + ".json could not be read (" + e.Message + "): code defaults");
            }
        }

        private static void BuildRanks(EuropeCatalog.Country[] all)
        {
            var areas = new double[all.Length];
            var codes = new string[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                areas[i] = all[i].MapArea;
                codes[i] = all[i].code;
            }
            int[] r = CountrySizing.Ranks(areas, codes);
            var map = new Dictionary<EuropeCatalog.Country, int>(all.Length);
            for (int i = 0; i < all.Length; i++) map[all[i]] = r[i];
            ranks = map;
            rankedFrom = all;
        }
    }
}
