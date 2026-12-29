using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Tierra húmeda del valle: wet soil with fine pebbles on Island_Extension, read from the water meshes.
    ///  - Layer 3 becomes Floor_WetGravel (in place of the grey scree: still 4 layers, one splat pass, height blend);
    ///    bed, pool and banks mix it with the pebbles, plus patches in the damp meadow and at the foot of the rock;
    ///  - the boulders next to the water are made smaller;
    ///  - ForestMaskBaker stores the wetness in the green channel of the terrain mask (darker, glossier ground).
    /// The paint starts from the current weights, so it runs once: with the layer already in place only the rest is redone.
    /// </summary>
    public static class ValleyWetSoil
    {
        const string Valley = "Island_Extension", WaterRoot = "Island_Extension_Water";
        const string SoilPath = "Assets/Art/Generated/Floor/Floor_WetGravel.terrainlayer";
        static float[,,] original;      // weights before the first paint of this editor session, to try other values

        internal class Water
        {
            public int w, h; public float texel; public Vector3 origin;
            public float[] dist, level;                 // metres to visible water (0 inside), height of that water
            public int Index(float x, float z) =>
                Mathf.Clamp((int)((z - origin.z) / texel), 0, h - 1) * w + Mathf.Clamp((int)((x - origin.x) / texel), 0, w - 1);
        }

        internal static Water ReadWater(Terrain t, int res)
        {
            var root = GameObject.Find(WaterRoot);
            if (root == null) return null;
            var g = new Water { w = res, h = res, texel = t.terrainData.size.x / res, origin = t.transform.position };
            g.dist = new float[res * res]; g.level = new float[res * res];
            for (int i = 0; i < res * res; i++) g.dist[i] = 1e4f;

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh; if (mesh == null) continue;
                var v = mesh.vertices; var tri = mesh.triangles;
                for (int i = 0; i < v.Length; i++) v[i] = mf.transform.TransformPoint(v[i]) - g.origin;
                for (int i = 0; i < tri.Length; i += 3)
                {
                    Vector3 a = v[tri[i]], b = v[tri[i + 1]], c = v[tri[i + 2]];
                    float area = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(area) < 1e-6f) continue;                            // vertical curtain
                    int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x, c.x) / g.texel)), x1 = Mathf.Min(res - 1, (int)(Mathf.Max(a.x, b.x, c.x) / g.texel));
                    int z0 = Mathf.Max(0, (int)(Mathf.Min(a.z, b.z, c.z) / g.texel)), z1 = Mathf.Min(res - 1, (int)(Mathf.Max(a.z, b.z, c.z) / g.texel));
                    for (int z = z0; z <= z1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float px = (x + 0.5f) * g.texel, pz = (z + 0.5f) * g.texel;
                            float u = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / area;
                            float s = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / area;
                            if (u < 0f || s < 0f || u + s > 1f) continue;
                            float y = u * a.y + s * b.y + (1f - u - s) * c.y + g.origin.y;
                            // the ribbon runs on under the banks: only where it is above the ground is it water
                            if (t.SampleHeight(new Vector3(px, 0f, pz) + g.origin) + g.origin.y > y + 0.08f) continue;
                            g.dist[z * res + x] = 0f; g.level[z * res + x] = y;
                        }
                }
            }

            // two-pass chamfer distance that carries the water level with it
            float S = g.texel, D = g.texel * 1.4142f;
            void Take(int i, int j, float step) { if (g.dist[j] + step < g.dist[i]) { g.dist[i] = g.dist[j] + step; g.level[i] = g.level[j]; } }
            for (int z = 1; z < res; z++)
                for (int x = 1; x < res - 1; x++) { int i = z * res + x; Take(i, i - 1, S); Take(i, i - res, S); Take(i, i - res - 1, D); Take(i, i - res + 1, D); }
            for (int z = res - 2; z >= 0; z--)
                for (int x = res - 2; x > 0; x--) { int i = z * res + x; Take(i, i + 1, S); Take(i, i + res, S); Take(i, i + res + 1, D); Take(i, i + res - 1, D); }
            return g;
        }

        internal static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        internal static float Noise(float x, float z, float scale, float seed) => Mathf.Clamp01(Mathf.PerlinNoise(x / scale + seed, z / scale + seed * 1.7f));

        /// <summary>0..1 per texel: gentle ground that lies lower than what surrounds it (some 9 m around), where water gathers.</summary>
        internal static float[] Hollows(Terrain t, int res)
        {
            var o = t.transform.position; float texel = t.terrainData.size.x / res;
            var y = new float[res * res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) y[z * res + x] = t.SampleHeight(new Vector3(o.x + (x + 0.5f) * texel, 0f, o.z + (z + 0.5f) * texel)) + o.y;
            int r = Mathf.Max(1, Mathf.RoundToInt(8.2f / texel));
            var mean = (float[])y.Clone();
            for (int pass = 0; pass < 4; pass++)                       // two box blurs in x and two in z
            {
                var to = new float[mean.Length]; int step = pass % 2 == 0 ? 1 : res, line = pass % 2 == 0 ? res : 1;
                for (int l = 0; l < res; l++)
                {
                    int At(int i) => l * line + Mathf.Clamp(i, 0, res - 1) * step;
                    double sum = 0; for (int i = -r; i <= r; i++) sum += mean[At(i)];
                    for (int i = 0; i < res; i++) { to[At(i)] = (float)(sum / (2 * r + 1)); sum += mean[At(i + r + 1)] - mean[At(i - r)]; }
                }
                mean = to;
            }
            var hollow = new float[res * res];
            for (int z = 1; z < res - 1; z++)
                for (int x = 1; x < res - 1; x++)
                {
                    int i = z * res + x; float dx = y[i + 1] - y[i - 1], dz = y[i + res] - y[i - res];
                    float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * texel)) * Mathf.Rad2Deg;
                    float wx = o.x + (x + 0.5f) * texel, wz = o.z + (z + 0.5f) * texel;
                    hollow[i] = Smooth(0.35f, 0.75f, mean[i] - y[i] + (Noise(wx, wz, 6f, 27.1f) - 0.5f) * 0.5f) * (1f - Smooth(9f, 17f, slope)) * Smooth(1f, 2f, y[i]) * (1f - Smooth(24f, 32f, y[i]));
                }
            return hollow;
        }

        /// <summary>Wetness 0..255 per mask texel (banks, stream, hollows, sea strand), or null for a terrain without river (Island).</summary>
        public static byte[] Wetness(Terrain t, int res)
        {
            if (t.name != Valley) return null;
            var g = ReadWater(t, res); if (g == null) return null;
            var hollow = Hollows(t, res);
            var wet = new byte[res * res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    float wx = g.origin.x + (x + 0.5f) * g.texel, wz = g.origin.z + (z + 0.5f) * g.texel;
                    float y = t.SampleHeight(new Vector3(wx, 0f, wz)) + g.origin.y;
                    int i = z * res + x;
                    float n = Noise(wx, wz, 5f, 11.3f);
                    float bank = (1f - Smooth(0.4f, 2.2f + 2.6f * n, g.dist[i])) * (1f - Smooth(0.35f, 1.3f, y - g.level[i]));
                    if (g.dist[i] == 0f) bank *= Mathf.Lerp(1f, 0.3f, Smooth(0.1f, 0.6f, g.level[i] - y));   // submerged: no sheen, stones stay readable
                    float shore = 0.8f * (1f - Smooth(0.2f, 0.7f + 0.9f * n, y));        // the strand along the sea (level 0)
                    wet[i] = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(Mathf.Max(Mathf.Max(bank, shore), g.dist[i] > 0f ? 0.7f * hollow[i] : 0f)));
                }
            return wet;
        }

        static string Paint(Terrain t, Water g)
        {
            var td = t.terrainData;
            var soil = AssetDatabase.LoadAssetAtPath<TerrainLayer>(SoilPath);
            var layers = td.terrainLayers;
            if (layers.Length != 4) return "Pintado: se esperaban 4 capas.";
            if (layers[3] == soil && original == null) return "Pintado: la capa ya está puesta, no se repinta.";
            int res = td.alphamapWidth;
            if (original == null) original = td.GetAlphamaps(0, 0, res, res);
            var a = (float[,,])original.Clone();

            // distance to the nearest rock face (layer 2), for the transition under the walls
            var rock = new float[res * res];
            float S = g.texel, D = g.texel * 1.4142f;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++) rock[z * res + x] = a[z, x, 2] > 0.6f ? 0f : 1e4f;
            for (int z = 1; z < res; z++)
                for (int x = 1; x < res - 1; x++) { int i = z * res + x; rock[i] = Mathf.Min(rock[i], Mathf.Min(rock[i - 1] + S, rock[i - res] + S, Mathf.Min(rock[i - res - 1], rock[i - res + 1]) + D)); }
            for (int z = res - 2; z >= 0; z--)
                for (int x = res - 2; x > 0; x--) { int i = z * res + x; rock[i] = Mathf.Min(rock[i], Mathf.Min(rock[i + 1] + S, rock[i + res] + S, Mathf.Min(rock[i + res + 1], rock[i + res - 1]) + D)); }

            var p = new float[4];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    int i = z * res + x;
                    float wx = g.origin.x + (x + 0.5f) * g.texel, wz = g.origin.z + (z + 0.5f) * g.texel;
                    float y = t.SampleHeight(new Vector3(wx, 0f, wz)) + g.origin.y;
                    for (int k = 0; k < 4; k++) p[k] = a[z, x, k];
                    float n1 = Noise(wx, wz, 9f, 3.1f), n2 = Noise(wx, wz, 2.3f, 7.7f), n3 = Noise(wx, wz, 4.5f, 19.9f);
                    // share of soil in a soil + pebbles mix: clumps of a few metres with a finer break-up
                    float mix = Mathf.Clamp(0.44f + (n3 - 0.5f) * 1.1f + (n2 - 0.5f) * 0.7f, 0.1f, 0.86f);
                    // under the water the stones have to show through it: less soil the deeper it is
                    if (g.dist[i] == 0f) mix *= Mathf.Lerp(1f, 0.55f, Smooth(0.1f, 0.6f, g.level[i] - y));

                    // talus (the old scree): stony, with soil between the stones
                    float scree = p[3], talus = Mathf.Clamp(mix, 0.2f, 0.65f);
                    p[3] = scree * talus; p[0] += scree * (1f - talus);

                    // damp meadow patches, and the foot of the rock walls: grass gives way to soil
                    float damp = Smooth(0.55f, 0.75f, Noise(wx, wz, 13f, 31.4f)) * (1f - Smooth(14f, 34f, g.dist[i])) * (1f - Smooth(2f, 4f, y - g.level[i])) * 0.65f;
                    float foot = (1f - Smooth(1.5f, 7f + 7f * n1, rock[i])) * Smooth(0.35f, 0.65f, n3) * 0.7f;
                    float take = p[1] * Mathf.Max(damp, foot);
                    p[1] -= take; p[3] += take * 0.7f; p[0] += take * 0.3f;

                    // bed, pool and banks: a wandering edge 2.5 to 8 m from the water
                    float reach = 2.5f + 5.5f * n1;
                    float bank = (1f - Smooth(reach * 0.3f, reach, g.dist[i] + (n2 - 0.5f) * 2.6f)) * (1f - Smooth(1.2f, 3.2f, y - g.level[i]));
                    float shore = (1f - Smooth(0.6f, 1.6f + 1.4f * n1, y)) * 0.8f;
                    float w = Mathf.Max(bank, shore) * (1f - 0.7f * p[2]);
                    p[0] = Mathf.Lerp(p[0], 1f - mix, w);
                    p[1] = Mathf.Lerp(p[1], 0f, w);
                    p[2] = Mathf.Lerp(p[2], 0f, w);
                    p[3] = Mathf.Lerp(p[3], mix, w);

                    float sum = p[0] + p[1] + p[2] + p[3];
                    for (int k = 0; k < 4; k++) a[z, x, k] = p[k] / sum;
                }

            layers[3] = soil;
            td.terrainLayers = layers;
            td.SetAlphamaps(0, 0, a);
            td.SetBaseMapDirty();
            EditorUtility.SetDirty(td);
            return "Pintado: " + res + " px, capa 3 = " + soil.name;
        }

        static string CapRocks(Terrain t, Water g)
        {
            var go = GameObject.Find("Rocks_Extension");
            var field = go != null ? go.GetComponent<CoverField>() : null;
            if (field == null) return "Rocas: no hay Rocks_Extension.";
            var data = field.data;
            var colliders = field.transform.Find("Colliders");
            var boxes = new List<BoxCollider>();
            if (colliders != null) colliders.GetComponentsInChildren(boxes);
            int shrunk = 0, removed = 0;
            for (int i = 0; i < data.positions.Length; i++)
            {
                var p = data.positions[i];
                float s = data.scale[i];
                if (s <= 0.7f || g.dist[g.Index(p.x, p.z)] > 5f) continue;
                float cap = 0.45f + 0.25f * Mathf.Repeat(p.x * 7.31f + p.z * 3.77f, 1f);
                float ground = t.SampleHeight(p) + g.origin.y;
                var q = new Vector3(p.x, ground + (p.y - ground) * cap / s, p.z);       // same share of it stays buried
                data.positions[i] = q; data.scale[i] = cap; shrunk++;
                foreach (var b in boxes)
                {
                    if (b == null || (b.transform.position - p).sqrMagnitude > 0.01f) continue;
                    if (b.size.y * cap * 0.97f <= 0.6f) { Object.DestroyImmediate(b.gameObject); removed++; }   // low enough to step over
                    else { b.transform.position = q; b.transform.localScale = Vector3.one * cap; }
                    break;
                }
            }
            EditorUtility.SetDirty(data);
            return $"Rocas junto al agua reducidas: {shrunk} (colisiones quitadas: {removed}).";
        }

        [MenuItem("Wilds/Tierra húmeda del valle (Island_Extension)")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var t = RiverSplineBuilder.ValleyTerrain();
            if (t == null) return "No está " + Valley;
            var g = ReadWater(t, t.terrainData.alphamapWidth);
            if (g == null) return "No está " + WaterRoot;
            int inside = 0; foreach (var d in g.dist) if (d == 0f) inside++;
            string report = $"Agua visible: {inside * g.texel * g.texel:0} m2\n" + Paint(t, g) + "\n" + CapRocks(t, g);
            ForestMaskBaker.Bake();
            EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
            return report;
        }
    }
}
