using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PainterIO.Runtime
{
    /// <summary>Shared, lightweight crown and ground glow for a conquered flag.</summary>
    public sealed class EuropeFlagOrnaments : MonoBehaviour
    {
        private static Mesh crownMesh, glowMesh;
        private static Material glowMaterial;
        private static int users;
        private GameObject crown, glow;

        public static EuropeFlagOrnaments Attach(Transform root, Vector3 poleTip, Material mapMaterial)
        {
            var result = root.gameObject.AddComponent<EuropeFlagOrnaments>();
            if (users++ == 0) BuildShared();
            result.crown = Part(root, "Crown", crownMesh, mapMaterial);
            result.crown.transform.localPosition = poleTip;
            result.crown.transform.localRotation = Quaternion.Euler(43f, 0, 0);
            result.crown.transform.localScale = Vector3.one * 1.8f;
            result.glow = Part(root, "Conquest glow", glowMesh, glowMaterial);
            result.glow.transform.localPosition = Vector3.up * 0.025f;
            result.SetConquered(false);
            return result;
        }

        public void SetConquered(bool conquered)
        {
            crown.SetActive(conquered);
            glow.SetActive(conquered);
        }

        private static GameObject Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return go;
        }

        private static void BuildShared()
        {
            const int segments = 10;
            const float rimWidth = 0.023f;
            Color rimGold = new Color32(133, 71, 16, 255);
            Color baseGold = new Color32(157, 85, 19, 255);
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                float b = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 x = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 y = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                bool peak = i % 2 == 0;
                Vector3 bottomX = x * 0.11f, bottomY = y * 0.11f;
                Vector3 topX = x * 0.14f + Vector3.up * (peak ? 0.105f : 0.22f);
                Vector3 topY = y * 0.14f + Vector3.up * (peak ? 0.22f : 0.105f);
                Vector3 baseX = Vector3.Lerp(bottomX, topX, rimWidth / topX.y);
                Vector3 baseY = Vector3.Lerp(bottomY, topY, rimWidth / topY.y);
                Vector3 rimX = Vector3.Lerp(topX, bottomX, rimWidth / topX.y);
                Vector3 rimY = Vector3.Lerp(topY, bottomY, rimWidth / topY.y);
                Color gold = peak ? new Color(1f, 0.73f, 0.19f) : new Color(0.78f, 0.48f, 0.08f);
                AddCrownBand(vertices, colors, triangles, bottomX, bottomY, baseY, baseX, baseGold);
                AddCrownBand(vertices, colors, triangles, baseX, baseY, rimY, rimX, gold);
                AddCrownBand(vertices, colors, triangles, rimX, rimY, topY, topX, rimGold);
            }
            crownMesh = new Mesh { name = "Shared conquest crown" };
            crownMesh.SetVertices(vertices); crownMesh.SetColors(colors); crownMesh.SetTriangles(triangles, 0);

            vertices.Clear(); colors.Clear(); triangles.Clear();
            vertices.Add(Vector3.zero); colors.Add(new Color(1f, 0.68f, 0.17f, 0.26f));
            const int glowSegments = 20;
            for (int i = 0; i <= glowSegments; i++)
            {
                float a = i * Mathf.PI * 2f / glowSegments;
                vertices.Add(new Vector3(Mathf.Cos(a) * 0.65f, 0, Mathf.Sin(a) * 0.65f));
                colors.Add(new Color(1f, 0.68f, 0.17f, 0f));
                if (i > 0) { triangles.Add(0); triangles.Add(i); triangles.Add(i + 1); }
            }
            glowMesh = new Mesh { name = "Shared conquest glow" };
            glowMesh.SetVertices(vertices); glowMesh.SetColors(colors); glowMesh.SetTriangles(triangles, 0);
            var shader = Resources.Load<Shader>("Shaders/EuropeFlagGlow");
            if (shader != null) glowMaterial = new Material(shader) { name = "Shared conquest glow" };
        }

        private static void AddCrownBand(List<Vector3> vertices, List<Color> colors, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            int n = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            for (int i = 0; i < 4; i++) colors.Add(color);
            triangles.Add(n); triangles.Add(n + 2); triangles.Add(n + 1);
            triangles.Add(n); triangles.Add(n + 3); triangles.Add(n + 2);
        }

        private void OnDestroy()
        {
            if (--users != 0) return;
            Destroy(crownMesh); Destroy(glowMesh); Destroy(glowMaterial);
            crownMesh = null; glowMesh = null; glowMaterial = null;
        }
    }
}
