using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Ground = Wilds.EditorTools.IslandExtensionLife.Ground;
using Circles = Wilds.EditorTools.AlpineSpruce.Circles;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Suelo y pasto alpino: the forest floor of Island_Extension.
    ///  - layer 1 becomes a brown meadow scan (Floor_MeadowDirt) and the needle litter is laid under the spruces by the terrain
    ///    shader (_WILDS_NEEDLES, read from the forest mask: still 4 layers and 16 textures);
    ///  - bare soil: clearings of a few metres in the meadow, round the boulders and the logs, and mud along the water;
    ///  - fallen logs and stumps at the edge of the forest;
    ///  - ground cover: dense patches of grass (3D tufts near, a card further away) with bare ground in between, ferns under the
    ///    trees, nettles and brush by the rocks and the banks, few flowers, small stones, reeds in groups along the river.
    /// Repeatable. The paint starts from the weights found the first time: they are kept in Temp/ for the rest of the Editor
    /// session; in a later session the paint is left as it is and only the rest is redone. Rocks, trees and heights are only read.
    /// </summary>
    public static class AlpineGround
    {
        const string CC0 = "Assets/Art/Imported/CC0/Terrain", Gen = "Assets/Art/Generated", Mats = "Assets/Art/Materials";
        const string Flowers = "Assets/Art/Imported/Alpine/Flowers", RockMeshes = "Assets/Art/Imported/Alpine/Rocks";
        const string AtlasPath = "Assets/Art/Imported/Alpine/Grass/AlpineGrassAtlas.png";
        const string LayerDir = "Assets/Art/Imported/Alpine/Layers";
        const string CoverDataPath = Gen + "/CoverExtension.asset", CoverName = "GroundCover_Extension", DebrisName = "Debris_Extension";
        internal const string WeightCache = "Temp/AlpineGround_weights.bytes";
        const float ClearShare = 0.35f, PatchShare = 0.45f;     // of the meadow: bare soil, dense grass
        const int GrassCap = 95000;

        static float Smooth(float a, float b, float x) => ValleyWetSoil.Smooth(a, b, x);
        static float Noise(float x, float z, float scale, float seed) => ValleyWetSoil.Noise(x, z, scale, seed);
        static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) throw new System.Exception("Suelo alpino: falta " + path);
            return a;
        }

        [MenuItem("Wilds/Suelo y pasto alpino (Island_Extension)")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var t = RiverSplineBuilder.ValleyTerrain();
            if (t == null) return "Suelo alpino: no está Island_Extension en la escena.";
            var report = new StringBuilder();
            Populate(t, report);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
            return report.ToString();
        }

        /// <summary>Everything except the rocks and the trees, which must be in place (also called by IslandExtensionLife).</summary>
        internal static void Populate(Terrain t, StringBuilder report)
        {
            Imports();
            TerrainMaterial(t, report);
            var site = new Site(t);
            Debris(site, report);
            Paint(site, report);
            site.g = new Ground(t, IslandExtensionLife.ReadPath());        // the new weights
            Cover(site, report);
        }

        // ------------------------------------------------------------------ assets
        static void Imports()
        {
            AssetDatabase.Refresh();
            Import(CC0 + "/forrest_ground_01_diff.jpg", false, false);
            Import(CC0 + "/forrest_ground_01_nor.jpg", true, false);
            Import(CC0 + "/forrest_ground_03_diff.jpg", false, false);
            Import(AtlasPath, false, true);
        }

        static void Import(string path, bool normal, bool cutout)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) throw new System.Exception("Suelo alpino: falta " + path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            var a = ti.GetPlatformTextureSettings("Android");
            if (ti.textureType == type && ti.maxTextureSize == 1024 && a.overridden && a.format == TextureImporterFormat.ASTC_6x6 && ti.mipMapsPreserveCoverage == cutout) return;
            ti.textureType = type; ti.sRGBTexture = !normal; ti.maxTextureSize = 1024; ti.mipmapEnabled = true;
            ti.alphaIsTransparency = cutout; ti.mipMapsPreserveCoverage = cutout; ti.alphaTestReferenceValue = 0.42f;
            ti.wrapMode = cutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
        }

        static void TerrainMaterial(Terrain t, StringBuilder report)
        {
            var m = t.materialTemplate;
            m.SetTexture("_WildsNeedles", Load<Texture2D>(CC0 + "/forrest_ground_03_diff.jpg"));
            m.EnableKeyword("_WILDS_NEEDLES");
            EditorUtility.SetDirty(m);
            // the near pass projects layer 2 on the cliffs, the far pass _WildsCliffTex: they have to be the same scan
            foreach (var other in Terrain.activeTerrains)
            {
                var l = other.terrainData.terrainLayers;
                if (l.Length < 3 || l[2].diffuseTexture != other.materialTemplate.GetTexture("_WildsCliffTex"))
                    report.AppendLine("AVISO: la capa 2 de " + other.name + " no usa la misma textura que _WildsCliffTex: la pared cambiará con la distancia.");
            }
        }

        static TerrainLayer MeadowLayer()
        {
            string path = LayerDir + "/Floor_MeadowDirt.terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (l == null) { l = Object.Instantiate(Load<TerrainLayer>(LayerDir + "/Floor_AlpineGrass.terrainlayer")); l.name = "Floor_MeadowDirt"; AssetDatabase.CreateAsset(l, path); }
            l.diffuseTexture = Load<Texture2D>(CC0 + "/forrest_ground_01_diff.jpg");
            l.normalMapTexture = Load<Texture2D>(CC0 + "/forrest_ground_01_nor.jpg");
            l.maskMapTexture = null;                // its relief is its own brightness (terrain shader, _WILDS_NEEDLES)
            l.tileSize = new Vector2(2.3f, 2.3f); l.normalScale = 1f; l.smoothness = 0.05f; l.metallic = 0f;
            l.diffuseRemapMax = new Vector4(0.88f, 1f, 0.98f, 1f);      // a little greener: far away it stands for the grass that is no longer drawn
            EditorUtility.SetDirty(l);
            return l;
        }

        /// <summary>A cover material of the extension: the shared one copied once, darkened by the terrain's forest mask.</summary>
        static Material Plant(Site s, string name, string from, Color tint, float translucency, Texture atlas = null)
        {
            string path = from.StartsWith(Flowers) ? from : Mats + "/Alpine_" + name + ".mat";      // the flower cards are only used here
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Load<Material>(from)); AssetDatabase.CreateAsset(m, path); }
            if (atlas != null) m.SetTexture("_BaseMap", atlas);
            m.SetColor("_BaseColor", tint); m.SetFloat("_TransStrength", translucency);
            m.SetFloat("_UseShadeMask", 1f); m.EnableKeyword("_WILDS_SHADE_MASK");
            m.SetTexture("_ShadeMask", s.mask);
            m.SetVector("_ShadeRect", new Vector4(s.o.x, s.o.z, 1f / s.td.size.x, 1f / s.td.size.z));
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The far version of a tuft: three crossed quads with the pictures drawn by Tools/suelo/make.py (AlpineGrassAtlas).</summary>
        static Mesh FarTuft(string name, int card, float half, float height)
        {
            const float Size = 1024f, Top = 420f, Bottom = 538f, Width = 244f, Step = 254f, Left = 8f;
            var g = new MeshGeo(1);
            for (int q = 0; q < 3; q++)
            {
                float a = q * Mathf.PI / 3f + 0.2f;
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float x0 = Left + (card * 2 + q % 2) * Step;
                float u0 = (x0 + 0.5f) / Size, u1 = (x0 + Width - 0.5f) / Size, v0 = 1f - (Bottom - 0.5f) / Size, v1 = 1f - (Top + 0.5f) / Size;
                int first = g.Count;
                for (int k = 0; k < 2; k++)
                    for (int e = 0; e < 2; e++)
                    {
                        var p = side * (half * (e * 2 - 1)) + Vector3.up * (height * k);
                        g.Vtx(p, Vector3.Lerp(side * (e * 2 - 1), Vector3.up, 0.8f), new Vector2(e == 0 ? u0 : u1, k == 0 ? v0 : v1), k == 0 ? 0.45f : 1f, k);
                    }
                g.Tri(0, first, first + 2, first + 1); g.Tri(0, first + 1, first + 2, first + 3);
            }
            string path = Gen + "/Floor/" + name + ".asset";
            var mesh = g.ToMesh(name); var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, old); EditorUtility.SetDirty(old); Object.DestroyImmediate(mesh);
            return old;
        }

        /// <summary>
        /// A clump of reeds, 1.6 m tall: long blades that rise almost straight and lean out near the tip, and a few brown heads over
        /// them. Strips cut close to the pictures of AlpineGrassAtlas (ambientCG Foliage 005 and 002), so little of what is drawn is
        /// transparent. The far version has fewer and wider blades.
        /// </summary>
        static Mesh Reeds(string name, int blades, float width, int parts, int heads, float headWidth, int seed)
        {
            var rnd = new System.Random(seed); float R() => (float)rnd.NextDouble();
            var g = new MeshGeo(1);
            void Strip(Vector3 root, float yaw, float height, float half, float lean, int n, System.Func<float, float, Vector2> uv)
            {
                var side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                float to = R() * 6.283f; var dir = new Vector3(Mathf.Cos(to), 0f, Mathf.Sin(to)); var away = new Vector3(root.x, 0f, root.z);
                if (away.sqrMagnitude > 0.003f) dir = (dir * 0.6f + away.normalized).normalized;
                int first = g.Count;
                for (int k = 0; k <= n; k++)
                {
                    float f = k / (float)n; var p = root + Vector3.up * (height * (f - 0.10f * lean * f * f)) + dir * (height * lean * f * f * 0.55f);
                    for (int e = -1; e <= 1; e += 2)
                        g.Vtx(p + side * (half * e), Vector3.Lerp(side * e + dir * 0.4f, Vector3.up, 0.7f), uv(f, e * 0.5f + 0.5f), Mathf.Lerp(0.38f, 1f, Mathf.Clamp01(f * 1.6f)), f * f);
                }
                for (int k = 0; k < n; k++) { int a = first + k * 2; g.Tri(0, a, a + 2, a + 1); g.Tri(0, a + 1, a + 2, a + 3); }
            }
            Vector3 Root(float spread) { float a = R() * 6.283f, d = Mathf.Sqrt(R()) * spread; return new Vector3(Mathf.Cos(a) * d, -0.05f, Mathf.Sin(a) * d); }
            for (int i = 0; i < blades; i++)
            {
                bool dead = i % 7 == 6, wide = i % 2 == 0;                   // now and then a straw-coloured one
                float u0 = dead ? 0.160f : wide ? 0.105f : 0.170f, u1 = dead ? 0.800f : wide ? 0.940f : 0.890f, v0 = dead ? 0.598f : wide ? 0.870f : 0.735f, v1 = dead ? 0.634f : wide ? 0.914f : 0.771f;
                Strip(Root(0.34f), R() * 3.1416f, Mathf.Lerp(0.95f, 1.6f, Mathf.Sqrt(R())), width * (0.85f + 0.3f * R()), 0.14f + 0.62f * R() * R(), parts, (f, e) => new Vector2(Mathf.Lerp(u0, u1, f), Mathf.Lerp(v0, v1, e)));
            }
            float[] su0 = { 0.826f, 0.388f }, su1 = { 0.893f, 0.452f };
            for (int i = 0; i < heads; i++)
            {
                int q = i % 2;
                Strip(Root(0.26f), R() * 3.1416f, 1.45f + 0.35f * R(), headWidth, 0.06f + 0.14f * R(), 2, (f, e) => new Vector2(Mathf.Lerp(su0[q], su1[q], e), Mathf.Lerp(0.026f, 0.452f, f)));
            }
            string path = Gen + "/Floor/" + name + ".asset";
            var mesh = g.ToMesh(name); var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, old); EditorUtility.SetDirty(old); Object.DestroyImmediate(mesh);
            return old;
        }

        // ------------------------------------------------------------------ what the rules read
        class Site
        {
            public readonly Terrain t; public readonly TerrainData td; public readonly Vector3 o;
            public Ground g;
            public readonly ValleyWetSoil.Water water;
            public readonly Texture2D mask; readonly byte[] maskBytes; readonly int maskRes, maskStride;
            public readonly Circles boulders, trunks = new Circles(), logs = new Circles();
            public readonly List<Vector3> rocks = new List<Vector3>(), trees = new List<Vector3>(), bare = new List<Vector3>();   // x, z, radius
            const float Cell = 4f; readonly bool[] faces; readonly int n;

            public Site(Terrain terrain)
            {
                t = terrain; td = t.terrainData; o = t.transform.position;
                g = new Ground(t, IslandExtensionLife.ReadPath());
                water = ValleyWetSoil.ReadWater(t, td.alphamapWidth);
                if (water == null) throw new System.Exception("Suelo alpino: no está el agua de Island_Extension.");
                mask = t.materialTemplate.GetTexture("_WildsForestMask") as Texture2D;
                maskRes = mask.width; maskStride = mask.format == TextureFormat.RG16 ? 2 : 1; maskBytes = mask.GetPixelData<byte>(0).ToArray();
                boulders = AlpineSpruce.Boulders();

                var field = GameObject.Find("Rocks_Extension").GetComponent<CoverField>();
                for (int i = 0; i < field.data.positions.Length; i++)
                {
                    var e = field.kinds[field.data.kind[i]].mesh.bounds.extents; float s = field.data.scale[i];
                    var r = new Vector3(field.data.positions[i].x, field.data.positions[i].z, Mathf.Max(e.x, e.z) * s);
                    if (s > 0.6f) { rocks.Add(r); bare.Add(r); }
                }
                var forest = Object.FindAnyObjectByType<TreeField>().data;
                foreach (var p in forest.positions) if (p.x < 0f) { trees.Add(new Vector3(p.x, p.z, 0.35f)); trunks.Add(p.x, p.z, 0.35f); }

                n = Mathf.CeilToInt(td.size.x / Cell) + 1; faces = new bool[n * n];
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++) faces[z * n + x] = g.FacesValley(o.x + x * Cell, o.z + z * Cell);
            }

            public bool Faces(float x, float z) =>
                faces[Mathf.Clamp(Mathf.RoundToInt((z - o.z) / Cell), 0, n - 1) * n + Mathf.Clamp(Mathf.RoundToInt((x - o.x) / Cell), 0, n - 1)];
            /// <summary>0..1: under the crowns.</summary>
            public float Forest(float x, float z)
            {
                int px = Mathf.Clamp((int)((x - o.x) / td.size.x * maskRes), 0, maskRes - 1), pz = Mathf.Clamp((int)((z - o.z) / td.size.z * maskRes), 0, maskRes - 1);
                return maskBytes[(pz * maskRes + px) * maskStride] / 255f;
            }
            public float ToWater(float x, float z) => water.dist[water.Index(x, z)];
            public float AboveWater(float x, float z) => g.Height(x, z) - water.level[water.Index(x, z)];
        }

        static float ClearNoise(float x, float z) => 0.68f * Noise(x, z, 7f, 23.7f) + 0.32f * Noise(x, z, 2.7f, 57.1f);
        static float PatchNoise(float x, float z) => 0.62f * Noise(x, z, 6.5f, 91.3f) + 0.38f * Noise(x, z, 2.6f, 14.9f);

        static float Percentile(List<float> v, float share) { v.Sort(); return v.Count == 0 ? 1f : v[Mathf.Clamp((int)(v.Count * share), 0, v.Count - 1)]; }

        // ------------------------------------------------------------------ soil
        static float[,,] FirstWeights(TerrainData td, bool painted)
        {
            int w = td.alphamapWidth, h = td.alphamapHeight;
            if (painted)
            {
                if (!File.Exists(WeightCache)) return null;
                var bytes = File.ReadAllBytes(WeightCache); if (bytes.Length != w * h * 4 * 4) return null;
                var a = new float[h, w, 4]; System.Buffer.BlockCopy(bytes, 0, a, 0, bytes.Length); return a;
            }
            var now = td.GetAlphamaps(0, 0, w, h);
            var save = new byte[w * h * 4 * 4]; System.Buffer.BlockCopy(now, 0, save, 0, save.Length);
            File.WriteAllBytes(WeightCache, save);
            return now;
        }

        static void Paint(Site s, StringBuilder report)
        {
            var td = s.td; var layers = td.terrainLayers;
            if (layers.Length != 4) { report.AppendLine("Pintado: se esperaban 4 capas, no se toca."); return; }
            var meadow = MeadowLayer();
            var a = FirstWeights(td, layers[1] == meadow);
            if (a == null) { report.AppendLine("Pintado: ya estaba aplicado en otra sesión, se deja como está."); return; }
            int res = td.alphamapWidth; float texel = td.size.x / res;

            // bare ground round boulders and logs: distance to the nearest edge, stamped
            var edge = new float[res * res]; for (int i = 0; i < edge.Length; i++) edge[i] = 99f;
            foreach (var c in s.bare)
            {
                float reach = c.z + 2.2f;
                int x0 = Mathf.Max(0, (int)((c.x - reach - s.o.x) / texel)), x1 = Mathf.Min(res - 1, (int)((c.x + reach - s.o.x) / texel));
                int z0 = Mathf.Max(0, (int)((c.y - reach - s.o.z) / texel)), z1 = Mathf.Min(res - 1, (int)((c.y + reach - s.o.z) / texel));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = s.o.x + (x + 0.5f) * texel - c.x, dz = s.o.z + (z + 0.5f) * texel - c.y;
                        edge[z * res + x] = Mathf.Min(edge[z * res + x], Mathf.Sqrt(dx * dx + dz * dz) - c.z);
                    }
            }

            var hollow = ValleyWetSoil.Hollows(s.t, res);                  // damp low ground: more soil there
            float Clear(float x, float z, int i) => ClearNoise(x, z) + 0.10f * (1f - Smooth(3f, 14f, s.water.dist[i])) + 0.10f * hollow[i];
            var sample = new List<float>();
            for (int z = 0; z < res; z += 2)
                for (int x = 0; x < res; x += 2)
                    if (a[z, x, 1] > 0.5f)
                    {
                        float wx = s.o.x + (x + 0.5f) * texel, wz = s.o.z + (z + 0.5f) * texel;
                        if (s.Faces(wx, wz)) sample.Add(Clear(wx, wz, z * res + x));
                    }
            float limit = Percentile(sample, 1f - ClearShare);

            double before = 0, after = 0;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    int i = z * res + x;
                    float wx = s.o.x + (x + 0.5f) * texel, wz = s.o.z + (z + 0.5f) * texel, dist = s.water.dist[i];
                    float p0 = a[z, x, 0], p1 = a[z, x, 1], p2 = a[z, x, 2], p3 = a[z, x, 3];
                    before += p1;
                    float fine = Noise(wx, wz, 1.7f, 71.9f);
                    float soil = Smooth(limit - 0.035f, limit + 0.045f, Clear(wx, wz, i)) * 0.92f;
                    soil = Mathf.Max(soil, (1f - Smooth(0.1f, 0.7f + 1.3f * fine, edge[i])) * 0.85f);
                    float take = p1 * soil;
                    p1 -= take; p3 += take * 0.86f; p0 += take * 0.14f;
                    // mud: along the edge of the water the soil covers most of the pebbles
                    if (dist > 0f)
                    {
                        float mud = (1f - Smooth(0.7f, 1.6f + 1.4f * fine, dist)) * (1f - Smooth(0.5f, 1.2f, s.t.SampleHeight(new Vector3(wx, 0f, wz)) + s.o.y - s.water.level[i]));
                        take = p0 * mud * 0.65f; p0 -= take; p3 += take;
                    }
                    after += p1;
                    float sum = Mathf.Max(p0 + p1 + p2 + p3, 1e-4f);
                    a[z, x, 0] = p0 / sum; a[z, x, 1] = p1 / sum; a[z, x, 2] = p2 / sum; a[z, x, 3] = p3 / sum;
                }

            layers[1] = meadow; td.terrainLayers = layers;
            td.SetAlphamaps(0, 0, a); td.SetBaseMapDirty();
            EditorUtility.SetDirty(td);
            report.AppendLine($"Pintado: {res} px, capa 1 = {meadow.name}; tierra a costa del {100 * (1 - after / before):0} % de la pradera.");
        }

        // ------------------------------------------------------------------ logs and stumps
        static void Debris(Site s, StringBuilder report)
        {
            var old = GameObject.Find(DebrisName); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(DebrisName);
            string[] names = { "dead_tree_trunk", "dead_tree_trunk_02", "tree_stump_01", "tree_stump_02" };
            var rnd = new System.Random(7331); float R() => (float)rnd.NextDouble();
            int logs = 0, stumps = 0;
            for (int guard = 0; guard < 60000 && (logs < 24 || stumps < 16); guard++)
            {
                bool log = logs < 24 && (stumps >= 16 || R() < 0.6f);
                float x = -660f + R() * 640f, z = 100f + R() * 500f;
                float shade = s.Forest(x, z), h = s.g.Height(x, z);
                if (shade < 0.06f || shade > 0.5f || h < 2f || h > 42f || s.ToWater(x, z) < 4f || s.g.Paint(x, z, 2) > 0.2f || !s.Faces(x, z)) continue;
                if (Vector2.Distance(new Vector2(x, z), IslandExtensionLife.PoolCentre) < 18f) continue;
                var n = s.g.Normal(x, z);
                if (n.y < (log ? 0.95f : 0.90f)) continue;
                int id = (log ? 0 : 2) + rnd.Next(2);
                var mesh = Load<Mesh>(Gen + "/Floor/Debris_" + names[id] + ".asset"); var b = mesh.bounds;
                float size = 0.85f + 0.4f * R();
                var q = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, n, log ? 0.95f : 0.5f)) * Quaternion.Euler(0f, R() * 360f, 0f);
                bool alongX = b.size.x >= b.size.z;
                var axis = q * (alongX ? Vector3.right : Vector3.forward);
                float half = log ? Mathf.Max(b.extents.x, b.extents.z) * size : 0f, thick = log ? Mathf.Min(b.extents.x, b.extents.z) * size : Mathf.Max(b.extents.x, b.extents.z) * size * 0.8f;
                bool free = true;
                for (float d = -half; d <= half && free; d += 0.6f)
                    free = s.trunks.Free(x + axis.x * d, z + axis.z * d, thick, 1f) && s.boulders.Free(x + axis.x * d, z + axis.z * d, thick, 1f)
                           && s.logs.Free(x + axis.x * d, z + axis.z * d, 6f, 1f);
                if (!free) continue;

                var go = new GameObject(names[id]) { isStatic = false };
                go.transform.SetParent(root.transform, false);
                float sink = log ? Mathf.Min(b.size.y, Mathf.Min(b.size.x, b.size.z)) * size * 0.18f : 0.06f;
                go.transform.SetPositionAndRotation(new Vector3(x, h - sink, z), q); go.transform.localScale = Vector3.one * size;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Load<Material>(Mats + "/Debris_" + names[id] + ".mat"); mr.shadowCastingMode = ShadowCastingMode.On;
                var cap = go.AddComponent<CapsuleCollider>(); cap.center = b.center;       // as on Island (Phase3A)
                if (log) { cap.direction = alongX ? 0 : 2; cap.radius = Mathf.Min(b.size.y, alongX ? b.size.z : b.size.x) * 0.45f; cap.height = alongX ? b.size.x : b.size.z; }
                else { cap.direction = 1; cap.radius = Mathf.Max(b.size.x, b.size.z) * 0.32f; cap.height = b.size.y; }
                go.AddComponent<LODGroup>().SetLODs(new[] { new LOD(log ? 0.030f : 0.022f, new Renderer[] { mr }) });
                for (float d = -half; d <= half; d += 0.6f)
                {
                    var c = new Vector3(x + axis.x * d, z + axis.z * d, thick);
                    s.logs.Add(c.x, c.y, c.z); s.bare.Add(c);
                }
                if (log) logs++; else stumps++;
            }
            report.AppendLine($"Troncos {logs}, tocones {stumps}.");
        }

        // ------------------------------------------------------------------ ground cover
        static void Cover(Site s, StringBuilder report)
        {
            var g = s.g; var atlas = Load<Texture2D>(AtlasPath);
            var olive = Plant(s, "GrassOlive", Mats + "/Floor_Grass.mat", new Color(0.82f, 0.85f, 0.82f), 0.32f, atlas);
            var dry = Plant(s, "GrassDry", Mats + "/Floor_DryGrass.mat", new Color(0.74f, 0.77f, 0.76f), 0.30f, atlas);
            var farOlive = FarTuft("Tuft_FarOlive", 0, 0.52f, 0.52f); var farDry = FarTuft("Tuft_FarDry", 1, 0.53f, 0.635f);
            var farOlive2 = FarTuft("Tuft_FarOlive2", 0, 0.43f, 0.38f);
            Mesh Floor(string n) => Load<Mesh>(Gen + "/Floor/" + n + ".asset");
            Mesh Card(string n) => Load<Mesh>(Flowers + "/Card_" + n + ".asset");
            Material Flower(string n) => Plant(s, n, Flowers + "/" + n + ".mat", new Color(0.92f, 0.94f, 0.90f), 0.5f);
            var fern = new Color(0.74f, 0.80f, 0.62f); var weed = new Color(0.78f, 0.82f, 0.66f);
            CoverField.Kind K(string name, Mesh mesh, Material m, float radius, Mesh far = null) =>
                new CoverField.Kind { name = name, mesh = mesh, material = m, radius = radius, farMesh = far, farFrom = far != null ? 12f : 0f, farBlend = far != null ? 3f : 0f };
            const int Olive = 0, Olive2 = 1, Dry = 2, Fern2 = 3, Fern3 = 4, Fern = 5, Nettle = 6, Brush = 7, Gentian = 8, Yellow = 9, Edelweiss = 10, StoneA = 11, StoneB = 12, ReedA = 13, ReedB = 14;
            var reed = Plant(s, "Reed", Mats + "/Floor_Grass.mat", new Color(0.60f, 0.70f, 0.62f), 0.16f, atlas);
            var stone = Load<Material>(RockMeshes + "/Rock_Alpine.mat");
            var kinds = new[]
            {
                K("pasto_oliva", Floor("Tuft_GrassOlive"), olive, 34f, farOlive),
                K("pasto_oliva2", Floor("Tuft_GrassOlive2"), olive, 34f, farOlive2),
                K("pasto_seco", Floor("Tuft_GrassDry"), dry, 34f, farDry),
                K("fern_02", Floor("FloorCard_fern_02"), Plant(s, "fern_02", Mats + "/Floor_fern_02.mat", fern, 0.5f), 46f),
                K("fern_03", Floor("FloorCard_fern_03"), Plant(s, "fern_03", Mats + "/Floor_fern_03.mat", fern, 0.5f), 46f),
                K("helecho", Card("helecho_montana"), Plant(s, "helecho_montana", Flowers + "/helecho_montana.mat", fern, 0.5f), 46f),
                K("nettle_01", Floor("FloorCard_nettle_01"), Plant(s, "nettle_01", Mats + "/Floor_nettle_01.mat", weed, 0.5f), 34f),
                K("brush_01", Floor("FloorCard_brush_01"), Plant(s, "brush_01", Mats + "/Floor_brush_01.mat", weed, 0.4f), 34f),
                K("genciana", Card("genciana"), Flower("genciana"), 32f),
                K("flor_amarilla", Card("flor_amarilla"), Flower("flor_amarilla"), 38f),
                K("edelweiss", Card("edelweiss"), Flower("edelweiss"), 30f),
                K("piedra_a", Load<Mesh>(RockMeshes + "/Meshes/Rock_Alpine_1_LOD1.asset"), stone, 40f),
                K("piedra_b", Load<Mesh>(RockMeshes + "/Meshes/Rock_Alpine_3_LOD1.asset"), stone, 40f),
                K("junco_a", Reeds("Reed_A", 20, 0.034f, 3, 2, 0.062f, 61), reed, 62f, Reeds("Reed_A_Far", 10, 0.066f, 2, 2, 0.080f, 61)),
                K("junco_b", Reeds("Reed_B", 18, 0.031f, 3, 0, 0f, 87), reed, 62f, Reeds("Reed_B_Far", 9, 0.062f, 2, 0, 0f, 87)),
            };

            var rnd = new System.Random(5150); float R() => (float)rnd.NextDouble();
            var sc = new IslandExtensionLife.Scatter(); var per = new int[kinds.Length];
            bool Put(float x, float z, int k, float size, float bank, float sink = 0.03f, float tilt = 0.6f)
            {
                if (x < -698f || x > -2f || z < 2f || z > 698f) return false;
                float h = g.Height(x, z);
                if (h < 1.0f || h > 80f || s.ToWater(x, z) < bank || s.AboveWater(x, z) < 0.05f && s.ToWater(x, z) < 6f) return false;
                var n = g.Normal(x, z);
                if (n.y < 0.80f || !s.boulders.Free(x, z, 0f, 0.75f) || !s.logs.Free(x, z, 0f, 0.8f)) return false;
                float turn = R() * 360f;
                sc.Add(new Vector3(x, h - sink, z), turn, size, k, Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), tilt) * Quaternion.Euler(0f, turn, 0f));
                per[k]++;
                return true;
            }

            // grass: a jittered grid; dense patches of 3 to 8 m, almost nothing in between
            const float Cell = 0.63f;
            var spots = new List<(float x, float z, float want, float core)>(400000); var sample = new List<float>();
            for (float cz = 2f; cz < 698f; cz += Cell)
                for (float cx = -698f; cx < -2f; cx += Cell)
                {
                    float x = cx + R() * Cell, z = cz + R() * Cell;
                    if (!s.Faces(x, z)) continue;
                    float soil = g.Paint(x, z, 1); if (soil < 0.3f) continue;
                    float patch = PatchNoise(x, z);
                    spots.Add((x, z, Smooth(0.3f, 0.65f, soil), patch)); if (soil > 0.6f) sample.Add(patch);
                }
            float limit = Percentile(sample, 1f - PatchShare);
            var grass = new List<(float x, float z, float core)>();
            foreach (var p in spots)
            {
                float core = Smooth(limit - 0.02f, limit + 0.10f, p.core), inside = Smooth(limit - 0.025f, limit + 0.025f, p.core);
                float want = Mathf.Lerp(0.035f, 0.95f, inside) * p.want;
                want *= 1f - 0.92f * Smooth(0.15f, 0.5f, s.Forest(p.x, p.z));                                        // needles under the spruces
                want *= Mathf.Lerp(1f, 0.3f, Smooth(10f, 26f, g.Slope(p.x, p.z))) * Mathf.Lerp(1f, 0.4f, Smooth(70f, 140f, g.River(p.x, p.z)));   // dense where one walks
                if (R() < want) grass.Add((p.x, p.z, core));
            }
            float keep = Mathf.Min(1f, GrassCap / (float)Mathf.Max(1, grass.Count));
            foreach (var p in grass)
            {
                if (keep < 1f && R() > keep) continue;
                float straw = Noise(p.x, p.z, 24f, 19f) * 0.75f + Noise(p.x, p.z, 7f, 44f) * 0.25f;
                int k = R() < Mathf.Lerp(0.08f, 0.75f, Smooth(0.50f, 0.66f, straw)) ? Dry : R() < 0.35f ? Olive2 : Olive;
                Put(p.x, p.z, k, Mathf.Lerp(0.62f, 1.12f, p.core) * (0.82f + 0.4f * R()), 1.2f);
            }

            // tall straw, nettles and brush against the boulders and the logs
            foreach (var r in s.bare)
            {
                if (R() > (r.z > 0.6f ? 0.7f : 0.3f) || s.ToWater(r.x, r.y) < 1f) continue;
                int many = 2 + rnd.Next(4), weedKind = R() < 0.5f ? Nettle : Brush;
                float from = R() * 6.283f;                       // on one side of the stone, not a collar
                for (int m = 0; m < many; m++)
                {
                    float a = from + (R() - 0.5f) * 2.6f, d = r.z * 0.95f + R() * 0.7f, x = r.x + Mathf.Cos(a) * d, z = r.y + Mathf.Sin(a) * d;
                    if (g.Paint(x, z, 2) > 0.5f) continue;
                    if (R() < 0.6f) Put(x, z, Dry, 1.15f + 0.5f * R(), 1.2f); else Put(x, z, weedKind, 0.7f + 0.5f * R(), 1.2f);
                }
            }

            // gatherings of one plant: centres chosen by the ground, plants round them
            void Clumps(int k, int clumps, int least, int most, float spread, float small, float big, System.Func<float, float, bool> where, int second = -1)
            {
                for (int c = 0, n = 0; c < 200000 && n < clumps; c++)
                {
                    float x = -660f + R() * 650f, z = 100f + R() * 500f;
                    if (!s.Faces(x, z) || !where(x, z)) continue;
                    int many = least + rnd.Next(most - least + 1), done = 0;
                    for (int m = 0; m < many; m++)
                    {
                        float a = R() * 6.283f, d = Mathf.Sqrt(R()) * spread;
                        if (Put(x + Mathf.Cos(a) * d, z + Mathf.Sin(a) * d, second >= 0 && R() < 0.35f ? second : k, Mathf.Lerp(small, big, R()), 1.4f)) done++;
                    }
                    if (done > 0) n++;
                }
            }
            bool Meadow(float x, float z) => g.Paint(x, z, 1) > 0.5f && g.Slope(x, z) < 24f && s.Forest(x, z) < 0.3f;
            Clumps(Gentian, 130, 5, 12, 1.5f, 1.3f, 1.9f, (x, z) => Meadow(x, z) && (s.ToWater(x, z) < 26f || g.Cliff(x, z) < 40f));
            Clumps(Yellow, 63, 5, 12, 2.4f, 0.85f, 1.3f, (x, z) => Meadow(x, z) && Noise(x, z, 31f, 5f) > 0.45f);
            Clumps(Edelweiss, 60, 4, 9, 1.6f, 0.9f, 1.3f, (x, z) => g.Height(x, z) > 24f && g.Slope(x, z) < 34f && (g.Paint(x, z, 3) > 0.3f || g.Paint(x, z, 2) > 0.15f));
            Clumps(Nettle, 150, 5, 12, 1.5f, 0.7f, 1.15f, (x, z) => s.ToWater(x, z) > 1.5f && s.ToWater(x, z) < 9f && g.Paint(x, z, 2) < 0.3f && Noise(x, z, 17f, 63f) > 0.5f, Brush);
            Clumps(Brush, 90, 3, 7, 1.6f, 0.7f, 1.2f, (x, z) => { float f = s.Forest(x, z); return f > 0.05f && f < 0.4f && g.Paint(x, z, 2) < 0.3f; }, Nettle);

            // ferns at the feet of the spruces, more of them where the forest opens
            foreach (var t in s.trees)
            {
                if (g.Paint(t.x, t.y, 2) > 0.4f || R() > (s.Forest(t.x + 3f, t.y) < 0.45f ? 0.8f : 0.45f)) continue;
                int many = 1 + rnd.Next(4);
                float from = R() * 6.283f;
                for (int m = 0; m < many; m++)
                {
                    float a = from + (R() - 0.5f) * 3.4f, d = 0.7f + R() * 2.4f; float pick = R();
                    Put(t.x + Mathf.Cos(a) * d, t.y + Mathf.Sin(a) * d, pick < 0.4f ? Fern2 : pick < 0.7f ? Fern3 : Fern, pick < 0.7f ? 0.55f + 0.5f * R() : 0.8f + 0.7f * R(), 2f);
                }
            }

            Banks();

            // reeds: loose groups along the river, in the shallows and on the first metre of the bank, with open bank between them
            void Banks()
            {
                var v = RiverSplineBuilder.ReadValleyPath();
                for (int side = -1; side <= 1; side += 2) Along(v.x, v.z, v.water, side, 150, 8f, 7f, 30f, 5f, 22f, 2.2f, 1.4f, 0.80f, 1.30f);
                if (v.sx != null) for (int side = -1; side <= 1; side += 2) Along(v.sx, v.sz, v.swater, side, 60, 4f, 1.5f, 5f, 9f, 22f, 0.4f, 0.7f, 0.55f, 0.85f);
            }
            // samples are 0.5 to 0.9 m apart; `into` and `out` = how far a group reaches from the water's edge
            void Along(float[] px, float[] pz, float[] level, int side, int first, float last, float shortest, float longest, float gapLeast, float gapMost, float into, float outTo, float small, float big)
            {
                int n = px.Length; float step = Vector2.Distance(new Vector2(px[n / 2], pz[n / 2]), new Vector2(px[n / 2 + 1], pz[n / 2 + 1]));
                float at = first * step + R() * gapMost;
                while (at < (n - 1) * step - last)
                {
                    float length = Mathf.Lerp(shortest, longest, R() * R()), density = Mathf.Lerp(1.6f, 2.7f, R()), deep = Mathf.Lerp(0.5f, 1f, R());
                    int many = Mathf.RoundToInt(length * (into + outTo) * deep * density); bool tall = R() < 0.6f;
                    for (int m = 0; m < many; m++)
                    {
                        float f = (R() + R()) * 0.5f, across = R();                                  // thicker in the middle of the group
                        int i = Mathf.Clamp(Mathf.RoundToInt((at + f * length) / step), 6, n - 7);
                        var d = new Vector2(px[i + 6] - px[i - 6], pz[i + 6] - pz[i - 6]).normalized; var o = new Vector2(d.y, -d.x) * side;
                        float edge = 0.4f; while (edge < 13f && g.Height(px[i] + o.x * edge, pz[i] + o.y * edge) < level[i]) edge += 0.2f;
                        if (edge > 12.5f) continue;
                        float off = edge + Mathf.Lerp(-into, outTo, across) * Mathf.Lerp(1f, deep, 0.7f);
                        if (off < 0.35f) continue;
                        float x = px[i] + o.x * off, z = pz[i] + o.y * off, h = g.Height(x, z);
                        if (h < 0.9f || level[i] - h > 0.6f || h - level[i] > 0.7f || g.Paint(x, z, 2) > 0.4f || !s.boulders.Free(x, z, 0f, 0.9f) || !s.trunks.Free(x, z, 0.4f, 1f)) continue;
                        float size = Mathf.Lerp(small, big, R()) * Mathf.Lerp(1f, 0.78f, Mathf.Abs(f - 0.5f) * 2f), turn = R() * 360f;
                        int k = R() < (tall ? 0.75f : 0.25f) ? ReedA : ReedB;
                        sc.Add(new Vector3(x, h - 0.02f, z), turn, size, k, Quaternion.Euler(0f, turn, 0f)); per[k]++;
                    }
                    at += length + Mathf.Lerp(gapLeast, gapMost, R());
                }
            }

            // small stones on the banks and in the clearings
            for (int c = 0, n = 0; c < 60000 && n < 300; c++)
            {
                float x = -660f + R() * 650f, z = 100f + R() * 500f;
                bool bank = s.ToWater(x, z) < 5f;
                if (!s.Faces(x, z) || g.Paint(x, z, 2) > 0.3f || !(bank || g.Paint(x, z, 3) > 0.6f && R() < 0.35f)) continue;
                for (int m = 0, many = 1 + rnd.Next(3); m < many; m++)
                    if (Put(x + (R() - 0.5f) * 1.6f, z + (R() - 0.5f) * 1.6f, R() < 0.5f ? StoneA : StoneB, 0.08f + 0.14f * R() * R(), 0.2f, 0.025f, 1f)) n++;
            }

            var data = IslandExtensionLife.LoadOrCreate(CoverDataPath);
            sc.Fill(data); EditorUtility.SetDirty(data);
            var field = IslandExtensionLife.Field(CoverName);
            field.data = data; field.kinds = kinds; field.viewCamera = Camera.main;
            field.chunkSize = 16f; field.radiusScale = 1f; field.ditherFraction = 0.4f; field.shrinkFraction = 0.15f;
            EditorUtility.SetDirty(field);
            var sb = new StringBuilder();
            for (int i = 0; i < kinds.Length; i++) sb.Append(kinds[i].name).Append(' ').Append(per[i]).Append(", ");
            report.AppendLine($"Cobertura: {sc.pos.Count} = {sb.ToString().TrimEnd(' ', ',')} (pasto pedido {grass.Count}, se conserva {keep:0.00}).");
        }
    }
}
