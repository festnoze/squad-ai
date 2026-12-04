using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    [Serializable]
    public sealed class EuropeCatalog
    {
        public Country[] countries;
        private static EuropeCatalog loaded;

        public static EuropeCatalog Load()
        {
            if (loaded != null) return loaded;
            TextAsset source = Resources.Load<TextAsset>("Europe/countries");
            if (source == null) throw new InvalidOperationException("Europe/countries.json est introuvable.");
            return loaded = JsonUtility.FromJson<EuropeCatalog>(source.text);
        }

        [Serializable]
        public sealed class Point
        {
            public float x, y;
            public Vector2 Vector => new Vector2(x, y);
            public Vec2d Scale(double factor) => new Vec2d(x * factor, y * factor);
        }

        [Serializable]
        public sealed class Ring
        {
            public Point[] points;
        }

        [Serializable]
        public sealed class Part
        {
            public Point[] outer, vertices;
            public Ring[] holes;
            public int[] triangles;
        }

        [Serializable]
        public sealed class Country
        {
            public string code, name;
            public Part[] parts;
            public Point[] level;
            public Point label, levelCenter;

            // Rule v2.12 (docs/COUNTRY_SIZE.md): cached areas, computed on first use (not serialized).
            [NonSerialized] private bool areasComputed;
            [NonSerialized] private double levelArea, mapArea;

            /// <summary>
            /// Rule v2.12: the normalised area of the level outline (shoelace on 'level', the polygon Configure scales by
            /// ArenaHalfSize - 1.2). Cached.
            /// </summary>
            public double LevelArea
            {
                get
                {
                    ComputeAreas();
                    return levelArea;
                }
            }

            /// <summary>
            /// Rule v2.12: the real area of the country on the map (sum of the outer rings of 'parts' minus their holes,
            /// close to km2), which ranks the countries for the country size. Cached.
            /// </summary>
            public double MapArea
            {
                get
                {
                    ComputeAreas();
                    return mapArea;
                }
            }

            private void ComputeAreas()
            {
                if (areasComputed) return;
                levelArea = CountrySizing.PolygonArea(ToVec(level));
                double sum = 0.0;
                if (parts != null)
                {
                    foreach (Part part in parts)
                    {
                        if (part == null) continue;
                        sum += CountrySizing.PolygonArea(ToVec(part.outer));
                        if (part.holes == null) continue;
                        foreach (Ring hole in part.holes)
                        {
                            if (hole != null) sum -= CountrySizing.PolygonArea(ToVec(hole.points));
                        }
                    }
                }
                mapArea = Math.Max(0.0, sum);
                areasComputed = true;
            }

            private static Vec2d[] ToVec(Point[] points)
            {
                if (points == null) return new Vec2d[0];
                return Array.ConvertAll(points, point => point.Scale(1.0));
            }

            public string DisplayName
            {
                get
                {
                    if (Strings.Language == 0) return name;
                    if (code == "XK") return "Kosovo";
                    if (code == "TR") return "Türkiye";
                    try { return new System.Globalization.RegionInfo(code).EnglishName; }
                    catch (ArgumentException) { return name; }
                }
            }

            /// <summary>
            /// The country arena of a round: the level polygon scaled to config.ArenaHalfSize - 1.2 (so a bigger arena,
            /// contract 34, gives a bigger country in u), the start positions spread over it and the start disc radius
            /// (config.StartDiscRadius in u, reduced only where the country is too narrow).
            /// </summary>
            public void Configure(SimConfig config, SimSetup setup)
            {
                double scale = config.ArenaHalfSize - 1.2;
                Vec2d center = levelCenter.Scale(scale);
                var polygon = new ArenaPolygon(Array.ConvertAll(level, point => point.Scale(scale)), center);
                config.ArenaBoundary = polygon;

                // Candidates on a 1 u lattice with their clearance (computed once: about 20 000 lattice points at x 5).
                var candidates = new List<Vec2d>();
                var clearances = new List<double>();
                double inset = config.ArenaMargin + 0.3;
                double dc = polygon.Distance(center, out _);
                if (dc < -inset)
                {
                    candidates.Add(center);
                    clearances.Add(-dc);
                }
                for (double y = -scale; y <= scale; y += 1.0)
                for (double x = -scale; x <= scale; x += 1.0)
                {
                    var p = new Vec2d(x, y);
                    double d = polygon.Distance(p, out _);
                    if (d < -inset)
                    {
                        candidates.Add(p);
                        clearances.Add(-d);
                    }
                }

                // Give each pawn room to turn, favouring separated starts and the deeper parts of narrow countries.
                var starts = new Vec2d[setup.PlayerCount];
                var headings = new double[starts.Length];
                double safeRadius = config.StartDiscRadius;
                for (int player = 0; player < starts.Length; player++)
                {
                    double best = double.NegativeInfinity;
                    for (int c = 0; c < candidates.Count; c++)
                    {
                        Vec2d candidate = candidates[c];
                        double clearance = clearances[c];
                        double separation = double.PositiveInfinity;
                        for (int i = 0; i < player; i++)
                            separation = Math.Min(separation, Vec2d.Distance(starts[i], candidate));
                        double score = Math.Min(separation * 0.5, clearance * 2.5);
                        if (score <= best) continue;
                        best = score;
                        starts[player] = candidate;
                    }
                    if (!(best > 0)) throw new InvalidOperationException($"Départs impossibles pour {code}.");
                    headings[player] = (center - starts[player]).Angle();
                    double edgeRoom = -polygon.Distance(starts[player], out _) - 0.15;
                    safeRadius = Math.Min(safeRadius, Math.Min(edgeRoom, best * 0.8));
                }
                config.StartDiscRadius = safeRadius;
                setup.StartPositions = starts;
                setup.StartHeadings = headings;
            }
        }
    }
}
