// The land of the whole Earth that is not playable (every continent, Russia, the Middle East, Greenland, ...), shown in
// grey on the globe of the Pays screen around the playable European countries (docs/europe/GLOBE.md). Read from
// Resources/Europe/world_land.json, made by tools/generate_world.py from Natural Earth. Coordinates are geographic
// degrees (WGS84): x = longitude in [-180, 180], y = latitude in [-90, 90]. Every part is already triangulated and its
// edges are subdivided by the generator (at most about 2 degrees), so the globe only maps each vertex onto the sphere.
// Display only: the levels never read it.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    [Serializable]
    public sealed class WorldLand
    {
        public const string ResourcePath = "Europe/world_land";

        /// <summary>Where the outlines come from (source and version), for the record.</summary>
        public string source;
        public LandPart[] parts;

        [Serializable]
        public sealed class LandPart
        {
            /// <summary>A readable name of the part (continent or country group), for debugging only.</summary>
            public string name;
            /// <summary>Vertices as pairs: lon0, lat0, lon1, lat1, ... (degrees).</summary>
            public float[] v;
            /// <summary>Triangles: three vertex indices each, counter-clockwise seen from outside the Earth.</summary>
            public int[] t;
            /// <summary>The coastline rings (outer rings and holes), each as pairs lon, lat, not closed (last != first).</summary>
            public Ring[] rings;

            public int VertexCount => v == null ? 0 : v.Length / 2;
            public Vector2 Vertex(int i) => new Vector2(v[2 * i], v[2 * i + 1]);
        }

        [Serializable]
        public sealed class Ring
        {
            /// <summary>Points as pairs lon, lat (degrees).</summary>
            public float[] p;

            public int Count => p == null ? 0 : p.Length / 2;
            public Vector2 Point(int i) => new Vector2(p[2 * i], p[2 * i + 1]);
        }

        private static WorldLand loaded;
        private static bool tried;

        /// <summary>The world land, or null when the file is missing or unreadable (the globe then shows only Europe).</summary>
        public static WorldLand Load()
        {
            if (tried) return loaded;
            tried = true;
            TextAsset source = Resources.Load<TextAsset>(ResourcePath);
            if (source == null)
            {
                Debug.LogWarning("[PainterIO] Resources/" + ResourcePath + ".json is missing: no world land on the globe");
                return null;
            }
            try
            {
                loaded = JsonUtility.FromJson<WorldLand>(source.text);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Resources/" + ResourcePath + ".json is unreadable: " + e.Message);
                loaded = null;
            }
            Resources.UnloadAsset(source);
            return loaded;
        }
    }
}
