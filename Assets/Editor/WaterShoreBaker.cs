using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Bakes the shore map of Wilds/Water Natural from every terrain of the open scene and from the rocks and props
    /// that stand in the water. R = depth below the surface (square-root encoded around 0.5, +-16 m), G = distance to the nearest
    /// shore or rock (0..16 m). Run it again after sculpting a shore, moving a lake or putting rocks in the water; it only
    /// writes the map and the materials' map slots, never the terrain or the scene.
    /// </summary>
    public static class WaterShoreBaker
    {
        public const string Dir = "Assets/Art/Water";
        const string MapPath = Dir + "/Water_ShoreMap.png";
        const string BeachPath = Dir + "/Water_Beach.png";
        const float Range = 16f, Margin = 16f, Texel = 0.72f;        // m; the heightmap has a sample every 0.68 m
        const int Super = 2;                                         // the distance is solved on a finer grid, then averaged

        [MenuItem("Wilds/Agua/Rehornear orillas (espuma y profundidad)")]
        public static void BakeMenu() => Debug.Log(Bake());

        public static string Bake()
        {
            if (Application.isPlaying) return "Sal de Play antes de rehornear las orillas.";
            var water = Object.FindAnyObjectByType<WildsWater>();
            var terrains = Terrain.activeTerrains;
            if (water == null || terrains.Length == 0) return "La escena no tiene WildsWater o no tiene terreno.";
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var area = new Rect(terrains[0].transform.position.x, terrains[0].transform.position.z, 0f, 0f);
            foreach (var t in terrains)
            {
                Vector3 o = t.transform.position, s = t.terrainData.size;
                area = Rect.MinMaxRect(Mathf.Min(area.xMin, o.x), Mathf.Min(area.yMin, o.z), Mathf.Max(area.xMax, o.x + s.x), Mathf.Max(area.yMax, o.z + s.z));
            }
            area = Rect.MinMaxRect(area.xMin - Margin, area.yMin - Margin, area.xMax + Margin, area.yMax + Margin);
            int w = Mathf.Min(4096, Mathf.CeilToInt(area.width / Texel / 4f) * 4), h = Mathf.Min(4096, Mathf.CeilToInt(area.height / Texel / 4f) * 4);
            int fw = w * Super, fh = h * Super;
            float cx = area.width / fw, cz = area.height / fh;

            // surface height per fine cell: the sea, or the lake whose sheet (plus a margin for its banks) covers it
            var level = new float[fw * fh];
            for (int i = 0; i < level.Length; i++) level[i] = water.seaLevel;
            foreach (var mf in water.lakes) if (mf != null && mf.sharedMesh != null) StampLake(mf, level, fw, fh, area, cx, cz);

            // depth over the ground
            var depth = new float[fw * fh];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.NaN;
            foreach (var t in terrains)
            {
                var td = t.terrainData; Vector3 o = t.transform.position; int n = td.heightmapResolution;
                var hm = td.GetHeights(0, 0, n, n);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((o.x - area.xMin) / cx)), x1 = Mathf.Min(fw - 1, Mathf.CeilToInt((o.x + td.size.x - area.xMin) / cx));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((o.z - area.yMin) / cz)), z1 = Mathf.Min(fh - 1, Mathf.CeilToInt((o.z + td.size.z - area.yMin) / cz));
                for (int z = z0; z <= z1; z++)
                {
                    float v = (area.yMin + (z + 0.5f) * cz - o.z) / td.size.z * (n - 1);
                    if (v < 0f || v > n - 1) continue;
                    int vi = Mathf.Min((int)v, n - 2); float vf = v - vi;
                    for (int x = x0; x <= x1; x++)
                    {
                        float u = (area.xMin + (x + 0.5f) * cx - o.x) / td.size.x * (n - 1);
                        if (u < 0f || u > n - 1) continue;
                        int ui = Mathf.Min((int)u, n - 2); float uf = u - ui;
                        float g = Mathf.Lerp(Mathf.Lerp(hm[vi, ui], hm[vi, ui + 1], uf), Mathf.Lerp(hm[vi + 1, ui], hm[vi + 1, ui + 1], uf), vf) * td.size.y + o.y;
                        depth[z * fw + x] = level[z * fw + x] - g;
                    }
                }
            }

            var solid = new bool[fw * fh];
            for (int i = 0; i < solid.Length; i++) solid[i] = depth[i] <= 0f;          // NaN (open sea beyond the tiles) is water
            int rocks = StampObjects(water, solid, depth, level, fw, fh, area, cx, cz);
            BakeBeaches(water.seaLevel, solid, depth, level, fw, fh, cx, cz);
            var dist = Distance(solid, fw, fh, cx, cz);

            var px = new Color32[w * h];
            for (int z = 0; z < h; z++)
                for (int x = 0; x < w; x++)
                {
                    float dSum = 0f, sSum = 0f; int dn = 0;
                    for (int j = 0; j < Super; j++)
                        for (int i = 0; i < Super; i++)
                        {
                            int k = (z * Super + j) * fw + x * Super + i;
                            if (!float.IsNaN(depth[k])) { dSum += depth[k]; dn++; }
                            sSum += dist[k];
                        }
                    float d = dn > 0 ? dSum / dn : 7f, s = sSum / (Super * Super);
                    float e = Mathf.Sign(d) * Mathf.Sqrt(Mathf.Min(1f, Mathf.Abs(d) / Range));
                    px[z * w + x] = new Color32((byte)Mathf.RoundToInt((e * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(s / Range) * 255f), 0, 255);
                }
            // the border is what the clamped sampler repeats out to the horizon: open, deep sea
            for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) if (x == 0 || z == 0 || x == w - 1 || z == h - 1) px[z * w + x] = new Color32(212, 255, 0, 255);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px); tex.Apply();
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(MapPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(MapPath);
            ImportMap(MapPath, TextureImporterFormat.RG16);

            var map = AssetDatabase.LoadAssetAtPath<Texture2D>(MapPath);
            var beach = AssetDatabase.LoadAssetAtPath<Texture2D>(BeachPath);
            var rect = new Vector4(area.xMin, area.yMin, 1f / area.width, 1f / area.height);
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Dir }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (!m.HasTexture("_ShoreMap") || m.IsKeywordEnabled("_WATER_RIVER") || m.IsKeywordEnabled("_WATER_FALL")) continue;
                if (m.IsKeywordEnabled("_WATER_SEA")) m.SetTexture("_BeachMap", beach);
                m.SetTexture("_ShoreMap", map); m.SetVector("_ShoreRect", rect);
                EditorUtility.SetDirty(m); AssetDatabase.SaveAssetIfDirty(m);
            }
            return $"Orillas rehorneadas: {w} x {h}, {terrains.Length} terrenos, {water.lakes.Length} lagos, {rocks} objetos en el agua, {watch.ElapsedMilliseconds / 1000f:0.0} s";
        }

        // A water-solid contact alone never grants permission. Each R8 texel must
        // actually see dry terrain, shallow sea and a gentle bank within 4 m.
        // The guard exceeds the bilinear footprint, even at the coarser resolution.
        static void BakeBeaches(float sea, bool[] solid, float[] depth, float[] level, int w, int h, float dx, float dz)
        {
            const int stride = 2 * Super;
            int width = w / stride, height = h / stride;
            int rx = Mathf.CeilToInt(4f / dx), rz = Mathf.CeilToInt(4f / dz);
            var mask = new byte[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    int u = x * stride + stride / 2, v = z * stride + stride / 2;
                    if (u <= rx || v <= rz || u >= w - rx - 1 || v >= h - rz - 1) continue;
                    int center = v * w + u;
                    if (level[center] != sea || !(depth[center] > -0.4f && depth[center] < 1.1f)) continue;
                    bool dry = false, wet = false;
                    float maxSlope2 = 0;
                    for (int j = -rz; j <= rz && maxSlope2 < 0.09f; j++)
                        for (int i = -rx; i <= rx; i++)
                        {
                            if (i * i * dx * dx + j * j * dz * dz > 16f) continue;
                            int k = center + j * w + i;
                            float d = depth[k];
                            if (level[k] != sea || float.IsNaN(d) || (solid[k] && d > 0f))
                            { maxSlope2 = 1f; break; } // rock or prop over a wet cell
                            dry |= d <= 0f;
                            wet |= d > 0.02f;
                            float sx = (depth[k + 1] - depth[k - 1]) / (2 * dx);
                            float sz = (depth[k + w] - depth[k - w]) / (2 * dz);
                            maxSlope2 = Mathf.Max(maxSlope2, sx * sx + sz * sz);
                        }
                    if (wet && dry && maxSlope2 < 0.09f)
                        mask[z * width + x] = (byte)Mathf.RoundToInt(255f * Mathf.InverseLerp(0.30f, 0.17f, Mathf.Sqrt(maxSlope2)));
                }
            var tex = new Texture2D(width, height, TextureFormat.R8, false, true);
            tex.SetPixelData(mask, 0);
            tex.Apply();
            File.WriteAllBytes(BeachPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(BeachPath);
            ImportMap(BeachPath, TextureImporterFormat.R8);
        }

        static void ImportMap(string path, TextureImporterFormat format)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.alphaSource = TextureImporterAlphaSource.None;
            ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear; ti.npotScale = TextureImporterNPOTScale.None; ti.maxTextureSize = 4096;
            // Raw data channels. Block compression would introduce jagged edges.
            foreach (var platform in new[] { "Standalone", "Android" })
            {
                var s = ti.GetPlatformTextureSettings(platform);
                s.overridden = true; s.maxTextureSize = 4096; s.format = format;
                ti.SetPlatformTextureSettings(s);
            }
            ti.SaveAndReimport();
        }

        static void StampLake(MeshFilter mf, float[] level, int fw, int fh, Rect area, float cx, float cz)
        {
            var v = mf.sharedMesh.vertices; var tr = mf.sharedMesh.triangles; var mat = mf.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = mat.MultiplyPoint3x4(v[i]);
            const float bank = 4f; int r = Mathf.CeilToInt(bank / Mathf.Min(cx, cz));
            float y = float.MinValue; foreach (var p in v) y = Mathf.Max(y, p.y);
            for (int k = 0; k < tr.Length; k += 3)
            {
                Vector3 a = v[tr[k]], b = v[tr[k + 1]], c = v[tr[k + 2]];
                int x0 = Cell(Mathf.Min(a.x, b.x, c.x), area.xMin, cx, fw) - r, x1 = Cell(Mathf.Max(a.x, b.x, c.x), area.xMin, cx, fw) + r;
                int z0 = Cell(Mathf.Min(a.z, b.z, c.z), area.yMin, cz, fh) - r, z1 = Cell(Mathf.Max(a.z, b.z, c.z), area.yMin, cz, fh) + r;
                for (int z = Mathf.Max(0, z0); z <= Mathf.Min(fh - 1, z1); z++)
                    for (int x = Mathf.Max(0, x0); x <= Mathf.Min(fw - 1, x1); x++) level[z * fw + x] = y;
            }
        }

        static int Cell(float p, float min, float size, int n) => Mathf.Clamp(Mathf.FloorToInt((p - min) / size), 0, n - 1);

        // Rocks, trunks, piers: every mesh that crosses a water surface. A ray from above tells which cells it covers.
        static int StampObjects(WildsWater water, bool[] solid, float[] depth, float[] level, int fw, int fh, Rect area, float cx, float cz)
        {
            int count = 0;
            var player = GameObject.FindWithTag("Player");
            var skip = new HashSet<Renderer>();
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                var lods = g.GetLODs();
                for (int i = 1; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r != null) skip.Add(r);
            }
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || skip.Contains(mr) || mr.sharedMaterial == null || mr.sharedMaterial.renderQueue >= 2900) continue;
                if (player != null && mr.transform.IsChildOf(player.transform)) continue;
                var b = mr.bounds;
                if (b.size.x > 60f || b.size.z > 60f) continue;
                float y = level[Cell(b.center.z, area.yMin, cz, fh) * fw + Cell(b.center.x, area.xMin, cx, fw)];
                if (b.min.y > y + 0.05f || b.max.y < y + 0.02f) continue;
                var go = new GameObject("~shore") { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation); go.transform.localScale = mr.transform.lossyScale;
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh;
                bool any = false;
                for (int z = Cell(b.min.z, area.yMin, cz, fh); z <= Cell(b.max.z, area.yMin, cz, fh); z++)
                    for (int x = Cell(b.min.x, area.xMin, cx, fw); x <= Cell(b.max.x, area.xMin, cx, fw); x++)
                    {
                        int k = z * fw + x;
                        if (solid[k] || float.IsNaN(depth[k])) continue;
                        var ray = new Ray(new Vector3(area.xMin + (x + 0.5f) * cx, b.max.y + 0.5f, area.yMin + (z + 0.5f) * cz), Vector3.down);
                        if (mc.Raycast(ray, out _, b.max.y + 0.5f - y)) { solid[k] = true; any = true; }
                    }
                Object.DestroyImmediate(go);
                if (any) count++;
            }
            return count;
        }

        // Exact Euclidean distance to the nearest solid cell (Felzenszwalb and Huttenlocher), in metres
        static float[] Distance(bool[] solid, int w, int h, float cx, float cz)
        {
            const float inf = 1e12f;
            var d = new float[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = solid[i] ? 0f : inf;
            System.Threading.Tasks.Parallel.For(0, w, x =>
            {
                var f = new float[h]; for (int z = 0; z < h; z++) f[z] = d[z * w + x];
                var o = Line(f, h, cz); for (int z = 0; z < h; z++) d[z * w + x] = o[z];
            });
            System.Threading.Tasks.Parallel.For(0, h, z =>
            {
                var f = new float[w]; System.Array.Copy(d, z * w, f, 0, w);
                var o = Line(f, w, cx); for (int x = 0; x < w; x++) d[z * w + x] = Mathf.Sqrt(o[x]);
            });
            return d;
        }

        static float[] Line(float[] f, int n, float cell)
        {
            var o = new float[n]; var v = new int[n]; var z = new double[n + 1]; int k = 0; double c2 = (double)cell * cell;
            v[0] = 0; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                double s;
                while (true)
                {
                    int p = v[k];
                    s = ((f[q] + c2 * q * q) - (f[p] + c2 * p * p)) / (2.0 * c2 * (q - p));
                    if (s > z[k] || k == 0) break;
                    k--;
                }
                if (s <= z[k]) { v[k] = q; z[k + 1] = double.PositiveInfinity; continue; }
                k++; v[k] = q; z[k] = s; z[k + 1] = double.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                double dq = q - v[k];
                o[q] = (float)System.Math.Min(c2 * dq * dq + f[v[k]], 1e12);
            }
            return o;
        }
    }
}
