using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>Terrain shape (lake basin, sand beach, dry spawn meadow), layer painting, foliage details and the lake mesh.</summary>
    public static class WildsTerrain
    {
        public const float Size = 200f;
        public const float MaxH = 14f;
        public static readonly Vector2 Spawn = new Vector2(100f, 100f);
        public static readonly Vector2 LakeC = new Vector2(138f, 128f);
        public const float LakeR = 20f;
        public const float LakeLevel = 2.0f;
        public const float MeadowH = 4.6f;

        const string Imp = "Assets/Art/Imported";
        const string Gen = "Assets/Art/Generated";

        // Trail from the spawn meadow down to the lake shore.
        static readonly Vector2[] TrailPts =
        {
            new Vector2(100, 100), new Vector2(108, 105), new Vector2(116, 107), new Vector2(124, 113), new Vector2(129, 120)
        };

        // d < 1 inside the lake's shore line, d = 1 at the waterline. The shore radius wobbles with the angle (bays and points).
        public static float LakeD(float x, float z)
        {
            float dx = x - LakeC.x, dz = z - LakeC.y;
            float r = Mathf.Sqrt(dx * dx + dz * dz), a = Mathf.Atan2(dz, dx);
            float shore = LakeR * (1f + 0.22f * Mathf.Sin(3f * a + 1.3f) + 0.10f * Mathf.Sin(5f * a + 0.4f));
            return r / shore;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        public static float TrailDistance(float x, float z)
        {
            float best = float.MaxValue; var p = new Vector2(x, z);
            for (int i = 0; i < TrailPts.Length - 1; i++)
            {
                Vector2 a = TrailPts[i], b = TrailPts[i + 1], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        static float NaturalHeight(float x, float z)
        {
            float n = Mathf.PerlinNoise(x * 0.028f + 7.3f, z * 0.028f + 3.1f) * 0.65f + Mathf.PerlinNoise(x * 0.075f, z * 0.075f) * 0.15f;
            return 4.2f + n * 8f;
        }

        public static float HeightAt(float x, float z)
        {
            float h = NaturalHeight(x, z);
            float ds = Vector2.Distance(new Vector2(x, z), Spawn);
            h = Mathf.Lerp(MeadowH, h, Smooth(13f, 32f, ds));             // flat dry meadow at the spawn
            float d = LakeD(x, z);
            if (d < 1f) return LakeLevel - 3f * (1f - d * d);             // bowl
            float profile = LakeLevel + (d - 1f) * 1.6f;                    // gentle beach rising from the waterline
            return Mathf.Lerp(profile, h, Smooth(1f, 2.0f, d));
        }

        public static Terrain Create(Material unusedGrass)
        {
            Directory.CreateDirectory(Gen);
            const int res = 129;
            var data = new TerrainData { heightmapResolution = res, size = new Vector3(Size, MaxH, Size) };
            float cell = Size / (res - 1);
            var h = new float[res, res];
            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                    h[zi, xi] = Mathf.Clamp01(HeightAt(xi * cell, zi * cell) / MaxH);
            data.SetHeights(0, 0, h);

            data.terrainLayers = new[]
            {
                Layer("forest_ground", 2.5f), Layer("trail", 2.5f), Layer("rock", 6f), Layer("sand", 3f)
            };
            data.alphamapResolution = 256;

            AssetDatabase.DeleteAsset(Gen + "/TerrainData.asset");
            AssetDatabase.CreateAsset(data, Gen + "/TerrainData.asset");

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            var t = go.GetComponent<Terrain>();
            t.heightmapPixelError = 14; t.basemapDistance = 80; t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.drawTreesAndFoliage = true; t.detailObjectDistance = 40f; t.detailObjectDensity = 0.8f;
            Paint(t);
            return t;
        }

        static TerrainLayer Layer(string name, float tile)
        {
            string path = Gen + "/" + name + ".terrainlayer";
            AssetDatabase.DeleteAsset(path);
            var l = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Imp + "/Terrain/" + name + "_diff.jpg"),
                normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Imp + "/Terrain/" + name + "_nor.jpg"),
                tileSize = new Vector2(tile, tile), smoothness = 0f, metallic = 0f
            };
            AssetDatabase.CreateAsset(l, path);
            return l;
        }

        // Layers: 0 forest, 1 trail, 2 rock, 3 sand.
        static void Paint(Terrain t)
        {
            var d = t.terrainData; int n = d.alphamapResolution;
            var a = new float[n, n, 4];
            float cos35 = Mathf.Cos(35f * Mathf.Deg2Rad), cos25 = Mathf.Cos(25f * Mathf.Deg2Rad);
            for (int zi = 0; zi < n; zi++)
                for (int xi = 0; xi < n; xi++)
                {
                    float u = xi / (float)(n - 1), v = zi / (float)(n - 1);
                    float x = u * Size, z = v * Size;
                    float h = t.SampleHeight(new Vector3(x, 0, z));
                    float ny = d.GetInterpolatedNormal(u, v).y;
                    float bend = (Mathf.PerlinNoise(x * 0.2f, z * 0.2f) - 0.5f) * 0.9f;
                    float rock = Mathf.Max(1f - Smooth(cos35, cos25, ny), Smooth(9.5f, 11f, h));
                    float sand = (1f - Smooth(2.8f, 3.6f, h + bend)) * (1f - rock);
                    float trail = Smooth(0.2f, 0.9f, 1f - Mathf.Clamp01((TrailDistance(x, z) - 0.7f) / 1.4f)) * (1f - rock) * (1f - sand);
                    float forest = Mathf.Max(0f, 1f - rock - sand - trail);
                    float sum = forest + trail + rock + sand;
                    a[zi, xi, 0] = forest / sum; a[zi, xi, 1] = trail / sum; a[zi, xi, 2] = rock / sum; a[zi, xi, 3] = sand / sum;
                }
            d.SetAlphamaps(0, 0, a);
        }

        /// <summary>Scatter foliage meshes as terrain details (GPU-instanced, culled by distance).</summary>
        public static void Foliage(Terrain t, GameObject[] prefabs, float[] chance)
        {
            var d = t.terrainData;
            var protos = new DetailPrototype[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
                protos[i] = new DetailPrototype
                {
                    prototype = prefabs[i], usePrototypeMesh = true, useInstancing = true,
                    renderMode = DetailRenderMode.VertexLit, minWidth = 0.8f, maxWidth = 1.3f, minHeight = 0.8f, maxHeight = 1.3f,
                    noiseSpread = 0.4f, healthyColor = Color.white, dryColor = Color.white
                };
            d.detailPrototypes = protos;
            int n = 256;
            d.SetDetailResolution(n, 16);
            var al = d.GetAlphamaps(0, 0, d.alphamapResolution, d.alphamapResolution);
            var rnd = new System.Random(77);
            for (int p = 0; p < prefabs.Length; p++)
            {
                var layer = new int[n, n];
                for (int zi = 0; zi < n; zi++)
                    for (int xi = 0; xi < n; xi++)
                    {
                        float u = xi / (float)(n - 1), v = zi / (float)(n - 1);
                        float x = u * Size, z = v * Size;
                        int ax = Mathf.Clamp(Mathf.RoundToInt(u * (d.alphamapResolution - 1)), 0, d.alphamapResolution - 1);
                        int az = Mathf.Clamp(Mathf.RoundToInt(v * (d.alphamapResolution - 1)), 0, d.alphamapResolution - 1);
                        if (al[az, ax, 0] < 0.7f) continue;                     // forest floor only
                        float h = t.SampleHeight(new Vector3(x, 0, z));
                        if (h < 3.8f || d.GetInterpolatedNormal(u, v).y < 0.85f) continue;
                        if (Vector2.Distance(new Vector2(x, z), Spawn) < 6f) continue;
                        float cluster = Mathf.PerlinNoise(x * 0.07f + p * 13f, z * 0.07f + p * 7f);
                        if (cluster > 0.5f && rnd.NextDouble() < chance[p]) layer[zi, xi] = 1;
                    }
                d.SetDetailLayer(0, 0, p, layer);
            }
        }

        /// <summary>Builds the lake plane (32x32 grid, flat) plus its baked shore mask. Returns the water object.</summary>
        public static GameObject Water(Terrain t, Material mat)
        {
            const float ext = 34f; const int tex = 128;
            var img = new Texture2D(tex, tex, TextureFormat.RGBA32, false, true);
            for (int zi = 0; zi < tex; zi++)
                for (int xi = 0; xi < tex; xi++)
                {
                    float x = LakeC.x - ext + xi / (float)(tex - 1) * 2f * ext;
                    float z = LakeC.y - ext + zi / (float)(tex - 1) * 2f * ext;
                    float depth = LakeLevel - t.SampleHeight(new Vector3(x, 0, z));
                    float s = 1f - Mathf.Clamp01(depth / 1.6f);
                    img.SetPixel(xi, zi, new Color(s, s, s, 1));
                }
            img.Apply();
            string p = Gen + "/LakeShoreMask.png";
            File.WriteAllBytes(p, img.EncodeToPNG());
            Object.DestroyImmediate(img);
            AssetDatabase.ImportAsset(p);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
            mat.SetTexture("_ShoreMask", AssetDatabase.LoadAssetAtPath<Texture2D>(p));
            mat.SetVector("_MaskRect", new Vector4(LakeC.x - ext, LakeC.y - ext, 2f * ext, 2f * ext));

            const int g = 32;
            var verts = new Vector3[(g + 1) * (g + 1)]; var tris = new int[g * g * 6];
            for (int zi = 0; zi <= g; zi++)
                for (int xi = 0; xi <= g; xi++)
                    verts[zi * (g + 1) + xi] = new Vector3((xi / (float)g - 0.5f) * 2f * ext, 0, (zi / (float)g - 0.5f) * 2f * ext);
            int k = 0;
            for (int zi = 0; zi < g; zi++)
                for (int xi = 0; xi < g; xi++)
                {
                    int a = zi * (g + 1) + xi, b = a + 1, c = a + g + 1, e = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b; tris[k++] = b; tris[k++] = c; tris[k++] = e;
                }
            var mesh = new Mesh { name = "LakePlane", vertices = verts, triangles = tris };
            mesh.RecalculateBounds();
            AssetDatabase.DeleteAsset(Gen + "/LakePlane.asset");
            AssetDatabase.CreateAsset(mesh, Gen + "/LakePlane.asset");

            var go = new GameObject("Lake", typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            go.transform.position = new Vector3(LakeC.x, LakeLevel, LakeC.y);
            return go;
        }
    }
}
