using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Phase 3A - a realistic forest floor, applied to the existing scene WITHOUT touching the heightmap (a hash of
    /// TerrainData.GetHeights is compared before and after):
    ///  - 4 Terrain Layers from downloaded CC0 PBR sets: dark leaf litter (the muddy tone of the original ground), forest moss
    ///    and short grass on damp earth (ambientCG Ground037; it replaced the wet-mud layer: Height-based Blend allows 4 layers),
    ///    mossy rock, forest sand. Mask maps are packed from the real AO / displacement / roughness maps, and the
    ///    Terrain Lit material uses Height-based Blend so the layers meet along the pebbles and leaves, not in soft gradients.
    ///  - the alphamaps are repainted (litter under the trees, moss and grass in clearings, on forest edges and banks - from the
    ///    real tree canopy - trails of sandy earth and litter, rock on steep and convex ground,
    ///    sand on beaches and lake banks);
    ///  - the ground cover is re-scattered in natural clusters (layered noise masks, separate per plant): olive and dry grass only
    ///    in clearings, on banks and along trails, ferns and broadleaf bushes under the trees, flat patches of real fallen leaves;
    ///    at most ~95 000 instances, thinned and shortened by the quality presets at run time;
    ///  - scanned CC0 logs and stumps (Poly Haven), simplified with Unity's MeshLodUtility, near water, trails and in the forest.
    /// Menu: Wilds/Phase 3A - Forest floor (keeps heightmap).
    /// </summary>
    public static class Phase3A
    {
        const string CC0 = "Assets/Art/Imported/CC0";
        const string Gen = "Assets/Art/Generated/Floor";
        const string Mats = "Assets/Art/Materials";
        const string ScenePath = "Assets/Scenes/Main.unity";
        const int MaxInstances = 95000;
        const int GrassBudget = 64000;         // grass tufts (olive, olive 2, dry) get at least this, plus whatever the other plants leave

        // terrain layer order (alphamap channels)
        const int Litter = 0, Moss = 1, Rock = 2, Sand = 3;

        [MenuItem("Wilds/Phase 3A - Forest floor (keeps heightmap)")]
        public static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = Object.FindFirstObjectByType<Terrain>();
            var td = terrain.terrainData;
            string before = HeightHash(td);

            // every import happens BEFORE the terrain data is modified (a re-import reloads unsaved assets from disk)
            Directory.CreateDirectory(Gen);
            SetupImports();
            var layers = MakeLayers();
            var terrainMat = MakeTerrainMaterial();
            MobileTerrainSamplerBudget();
            var cover = MakeCoverKinds();
            var debris = MakeDebris();
            AssetDatabase.SaveAssets();

            IslandTerrain.PrepareAnalytic();
            td.terrainLayers = layers;
            terrain.materialTemplate = terrainMat;
            terrain.drawInstanced = true;                     // Height-based Blend needs instanced drawing
            Paint(terrain);
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssetIfDirty(td);

            var data = AssetDatabase.LoadAssetAtPath<CoverFieldData>("Assets/Art/Generated/CoverField.asset");
            if (data == null) { data = ScriptableObject.CreateInstance<CoverFieldData>(); AssetDatabase.CreateAsset(data, "Assets/Art/Generated/CoverField.asset"); }
            int placed = PlaceCover(terrain, cover, data);
            EditorUtility.SetDirty(data);
            var field = Object.FindFirstObjectByType<CoverField>();
            if (field != null)
            {
                var kinds = new List<CoverField.Kind>();
                foreach (var k in cover) kinds.Add(new CoverField.Kind { name = k.name, mesh = k.mesh, material = k.material, radius = k.radius });
                field.kinds = kinds.ToArray(); field.data = data;
                EditorUtility.SetDirty(field);
            }
            int logs = PlaceDebris(terrain, debris);
            AssetDatabase.SaveAssets();

            string after = HeightHash(td);
            if (before != after) Debug.LogError("Wilds: Phase 3A CHANGED the heightmap! before " + before + " after " + after);
            else Debug.Log("Wilds: Phase 3A applied. Heightmap hash unchanged: " + after + ". Ground cover " + placed + " instances, debris " + logs + " pieces.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>
        /// Re-scatters the ground cover and the logs/stumps around the CURRENT trees (Phase 3B moves the trees). The terrain
        /// (heightmap and alphamaps) is only read.
        /// </summary>
        public static (int cover, int debris) Rescatter(Terrain terrain)
        {
            var cover = MakeCoverKinds();
            var debris = MakeDebris();
            AssetDatabase.SaveAssets();
            IslandTerrain.PrepareAnalytic();
            var data = AssetDatabase.LoadAssetAtPath<CoverFieldData>("Assets/Art/Generated/CoverField.asset");
            if (data == null) { data = ScriptableObject.CreateInstance<CoverFieldData>(); AssetDatabase.CreateAsset(data, "Assets/Art/Generated/CoverField.asset"); }
            int placed = PlaceCover(terrain, cover, data);
            EditorUtility.SetDirty(data);
            var field = Object.FindFirstObjectByType<CoverField>();
            if (field != null)
            {
                var kinds = new List<CoverField.Kind>();
                foreach (var k in cover) kinds.Add(new CoverField.Kind { name = k.name, mesh = k.mesh, material = k.material, radius = k.radius });
                field.kinds = kinds.ToArray(); field.data = data;
                EditorUtility.SetDirty(field);
            }
            int logs = PlaceDebris(terrain, debris);
            AssetDatabase.SaveAssets();
            return (placed, logs);
        }

        /// <summary>MD5 of the raw alphamap floats (the painted terrain layers).</summary>
        public static string AlphaHash(TerrainData td)
        {
            int r = td.alphamapResolution;
            var a = td.GetAlphamaps(0, 0, r, r);
            var bytes = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
            using (var md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>MD5 of the raw heightmap floats.</summary>
        public static string HeightHash(TerrainData td)
        {
            int r = td.heightmapResolution;
            var h = td.GetHeights(0, 0, r, r);
            var bytes = new byte[h.Length * 4];
            Buffer.BlockCopy(h, 0, bytes, 0, bytes.Length);
            using (var md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        // ---------------- imports ----------------

        internal static void SetupImports()
        {
            AssetDatabase.Refresh();
            foreach (var p in Directory.GetFiles(CC0, "*.*", SearchOption.AllDirectories))
            {
                string path = p.Replace('\\', '/');
                if (path.EndsWith(".fbx"))
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                    if (mi.materialImportMode != ModelImporterMaterialImportMode.None || !mi.isReadable || mi.animationType != ModelImporterAnimationType.None)
                    {
                        mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.isReadable = true; mi.importAnimation = false;
                        mi.animationType = ModelImporterAnimationType.None; mi.importCameras = false; mi.importLights = false;
                        mi.SaveAndReimport();
                    }
                    continue;
                }
                if (!(path.EndsWith(".png") || path.EndsWith(".jpg"))) continue;
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool normal = path.EndsWith("_nor.jpg"), mask = path.EndsWith("_mask.png"), foliage = path.Contains("/Foliage/");
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool srgb = !normal && !mask;
                var android = ti.GetPlatformTextureSettings("Android");
                bool ok = ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == 1024 && android.overridden && android.format == TextureImporterFormat.ASTC_6x6
                          && (!foliage || (ti.alphaIsTransparency && ti.mipMapsPreserveCoverage));
                if (ok) continue;
                ti.textureType = type; ti.sRGBTexture = srgb; ti.maxTextureSize = 1024; ti.mipmapEnabled = true;
                if (foliage) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.45f; ti.wrapMode = TextureWrapMode.Clamp; }
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6 });
                ti.SaveAndReimport();
            }
        }

        static Texture2D T(string rel) { var t = AssetDatabase.LoadAssetAtPath<Texture2D>(CC0 + "/" + rel); if (t == null) throw new Exception("Missing " + rel); return t; }

        // ---------------- terrain ----------------

        static TerrainLayer[] MakeLayers()
        {
            // tile sizes from the scanned real sizes (leaves 1.5 m, moss/grass 2 m, aerial rocks 50 m, sand 2 m), enlarged a little so
            // the repetition is less obvious; the smoothness range comes from each set's roughness
            return new[]
            {
                Layer("Floor_Litter", "forest_leaves_04", 3.0f, 0.00f, 0.32f),
                Layer("Floor_Moss", "ground037", 3.2f, 0.00f, 0.26f),
                Layer("Floor_MossyRock", "aerial_rocks_02", 14f, 0.00f, 0.30f),
                Layer("Floor_Sand", "forrest_sand_01", 2.5f, 0.00f, 0.22f),
            };
        }

        static TerrainLayer Layer(string name, string id, float tile, float smoothMin, float smoothMax)
        {
            string path = Gen + "/" + name + ".terrainlayer";
            var l = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            bool create = l == null;
            if (create) l = new TerrainLayer();
            l.diffuseTexture = T("Terrain/" + id + "_diff.png");
            l.normalMapTexture = T("Terrain/" + id + "_nor.jpg");
            l.maskMapTexture = T("Terrain/" + id + "_mask.png");
            l.normalScale = 1f;
            l.tileSize = new Vector2(tile, tile);
            l.metallic = 0f; l.smoothness = 0f;
            l.maskMapRemapMin = new Vector4(0, 0, 0, smoothMin);
            l.maskMapRemapMax = new Vector4(1, 1, 1, smoothMax);
            if (create) AssetDatabase.CreateAsset(l, path); else EditorUtility.SetDirty(l);
            return l;
        }

        /// <summary>
        /// OpenGL ES 3 drivers allow 16 textures per fragment shader. Terrain Lit with 4 layers, normal maps, mask maps and
        /// Height-based Blend already needs 13 (control + 4 x 3); on top of that come the per-pixel terrain normal (needed:
        /// without it the instanced terrain gets no ambient light), the main shadow map and the reflection cubemap = 16. Every
        /// other optional texture pushed it past 16 and the shader failed to link on the phone (flat, untextured ground):
        /// terrain holes, the second cubemap of reflection-probe blending and the light cookie atlas. None of them is used by
        /// this game, so they are switched off in every URP asset: 16 textures, the GLES limit. Vulkan has no such limit.
        /// </summary>
        public static void MobileTerrainSamplerBudget()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(path));
                foreach (var prop in new[] { "m_SupportsTerrainHoles", "m_ReflectionProbeBlending", "m_SupportsLightCookies" })
                {
                    var sp = so.FindProperty(prop);
                    if (sp == null) { Debug.LogWarning("Wilds: URP property not found: " + prop); continue; }
                    sp.boolValue = false;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(so.targetObject);
            }
            AssetDatabase.SaveAssets();
        }

        static Material MakeTerrainMaterial()
        {
            string path = Mats + "/TerrainForest.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Wilds/Terrain Lit")); AssetDatabase.CreateAsset(m, path); }
            // Wilds/Terrain Lit = URP Terrain Lit with the shared final look (height fog + ACES); same properties and samplers
            var wildsTerrain = Shader.Find("Wilds/Terrain Lit");
            if (wildsTerrain != null && m.shader != wildsTerrain) m.shader = wildsTerrain;
            m.SetFloat("_EnableHeightBlend", 1f); m.SetFloat("_HeightTransition", 0.35f); m.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            // the per-pixel normal must stay on: without it the instanced terrain got no ambient light (black in shade)
            m.SetFloat("_EnableInstancedPerPixelNormal", 1f); m.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_MASKMAP");
            EditorUtility.SetDirty(m);
            return m;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float N(float x, float z) { return IslandTerrain.Noise(x, z); }

        /// <summary>Concavity (m): mean height of a ring of radius r minus the height here; positive in hollows, negative on ridges.</summary>
        static float Concavity(Terrain t, float x, float z, float r)
        {
            float h = IslandTerrain.WorldHeight(t, x, z), s = 0;
            for (int k = 0; k < 6; k++) { float a = k * Mathf.PI / 3f; s += IslandTerrain.WorldHeight(t, x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r); }
            return s / 6f - h;
        }

        /// <summary>
        /// Canopy density from the real trees (3 m grid, each tree weighs within ~7.5 m; saplings and bushes count less).
        /// Returns a bilinear lookup. Without trees in the scene it is 0 everywhere.
        /// </summary>
        static Func<float, float, float> CanopyLookup()
        {
            var trees = Object.FindFirstObjectByType<TreeField>();
            const float cc = 3f; int cn = Mathf.CeilToInt(IslandTerrain.Size / cc) + 1;
            var canopy = new float[cn, cn];
            if (trees != null && trees.data != null && trees.data.positions != null)
                for (int i = 0; i < trees.data.positions.Length; i++)
                {
                    var p = trees.data.positions[i];
                    var tk = trees.data.kind[i] < trees.kinds.Length ? trees.kinds[trees.data.kind[i]] : null;
                    float w = tk != null && tk.nearPrefab != null ? 1f : 0.35f;
                    int gx = (int)(p.x / cc), gz = (int)(p.z / cc);
                    for (int ox = -3; ox <= 3; ox++) for (int oz = -3; oz <= 3; oz++)
                    {
                        int x = gx + ox, z = gz + oz; if (x < 0 || z < 0 || x >= cn || z >= cn) continue;
                        float dd = Mathf.Sqrt(ox * ox + oz * oz) * cc; if (dd > 7.5f) continue;
                        canopy[x, z] += w * (1f - dd / 7.5f);
                    }
                }
            return (x, z) =>
            {
                float fx = x / cc, fz = z / cc; int x0 = Mathf.Clamp((int)fx, 0, cn - 2), z0 = Mathf.Clamp((int)fz, 0, cn - 2); float tx = fx - x0, tz = fz - z0;
                float a0 = Mathf.Lerp(canopy[x0, z0], canopy[x0 + 1, z0], tx), a1 = Mathf.Lerp(canopy[x0, z0 + 1], canopy[x0 + 1, z0 + 1], tx);
                return Mathf.Lerp(a0, a1, tz);
            };
        }

        // Only the alphamaps (which texture goes where) are written; heights are read, never set.
        static void Paint(Terrain t)
        {
            var d = t.terrainData; int n = d.alphamapResolution; float size = IslandTerrain.Size;
            var a = new float[n, n, 4];
            var canopyAt = CanopyLookup();
            float cos38 = Mathf.Cos(38f * Mathf.Deg2Rad), cos24 = Mathf.Cos(24f * Mathf.Deg2Rad);
            float lake = IslandTerrain.LakeLevel;
            for (int zi = 0; zi < n; zi++)
                for (int xi = 0; xi < n; xi++)
                {
                    float x = xi / (float)(n - 1) * size, z = zi / (float)(n - 1) * size;
                    float h = IslandTerrain.WorldHeight(t, x, z), ny = IslandTerrain.NormalY(t, x, z);
                    float bend = (N(x * 0.15f, z * 0.15f) - 0.5f) * 1.2f;
                    float concave = h > 1f && h < 170f ? Concavity(t, x, z, 5f) : 0f;
                    // rock: steep slopes, the summit, and convex knobs and ridges on sloping ground
                    float rock = Mathf.Max(1f - Smooth(cos38, cos24, ny), Smooth(150f, 180f, h + bend * 14f));
                    rock = Mathf.Max(rock, Smooth(0.35f, 1.2f, -concave) * Smooth(0.97f, 0.90f, ny) * 0.85f);
                    // strata: ledges of bare rock every ~15 m of height on the mountain's slopes, wavering with noise - the
                    // mountain reads as layered relief from far away (only colour: the heightmap is not touched)
                    if (h > 50f)
                    {
                        float band = Mathf.Sin((h + bend * 6f + (N(x * 0.018f + 7f, z * 0.018f + 3f) - 0.5f) * 14f) * 0.42f);
                        float strata = Smooth(0.45f, 0.85f, band) * Smooth(50f, 80f, h) * Smooth(0.995f, 0.93f, ny);
                        rock = Mathf.Max(rock, strata * 0.9f);
                    }
                    // sand: sea beaches and the lake bank
                    float sand = (1f - Smooth(2.4f, 4.2f, h + bend)) * (1f - rock);
                    float lakeD = IslandTerrain.LakeD(x, z);
                    if (lakeD < 1.35f) sand = Mathf.Max(sand, (1f - Smooth(lake + 0.05f, lake + 0.30f, h + bend * 0.25f)) * (1f - rock) * (0.55f + 0.45f * N(x * 0.2f, z * 0.2f)));
                    // trails: packed sandy earth with litter on it (the sand layer is a brown forest sand)
                    float td = IslandTerrain.TrailDistance(x, z, out _, out float tw, out _);
                    float trail = 1f - Smooth(tw * 0.55f, tw + 1.4f, td + bend * 1.2f);
                    sand = Mathf.Max(sand, trail * 0.62f * (1f - rock));
                    // moss and short grass: wherever the canopy opens (clearings, forest edges, the meadow), on damp banks and in
                    // hollows, as loose patches under the trees; broken up by two noise scales so it mixes with the litter
                    float open = 1f - Smooth(0.2f, 1.1f, canopyAt(x, z));          // a single crown overhead already shades the moss out
                    float bank = lakeD < 1.9f ? (1f - Smooth(lake + 0.5f, lake + 1.6f, h + bend * 0.5f)) : 0f;
                    float beachEdge = Smooth(3.6f, 4.6f, h + bend) * (1f - Smooth(5f, 7f, h + bend));
                    float hollow = Smooth(0.18f, 0.7f, concave);
                    float mix = N(x * 0.045f + 11f, z * 0.045f + 5f) * 0.65f + N(x * 0.16f + 3f, z * 0.16f + 19f) * 0.35f;
                    float patch = Smooth(0.58f, 0.78f, mix);
                    float moss = open * Mathf.Lerp(0.45f, 1f, Smooth(0.30f, 0.62f, mix));
                    moss = Mathf.Max(moss, Mathf.Max(bank * 0.85f, Mathf.Max(beachEdge * 0.45f, Mathf.Max(hollow * 0.5f, patch * 0.45f))));
                    moss *= (1f - Smooth(110f, 150f, h + bend * 10f));                     // thins out up the mountain
                    moss *= (1f - rock) * (1f - sand) * (1f - trail * 0.9f);
                    float litter = Mathf.Max(0f, 1f - rock - sand - moss);
                    float sum = litter + moss + rock + sand + 1e-5f;
                    a[zi, xi, Litter] = litter / sum; a[zi, xi, Moss] = moss / sum; a[zi, xi, Rock] = rock / sum; a[zi, xi, Sand] = sand / sum;
                }
            d.SetAlphamaps(0, 0, a);
            EditorUtility.SetDirty(d);
        }

        // ---------------- ground cover ----------------

        class Kind
        {
            public string name; public Mesh mesh; public Material material; public float radius;
            public float scaleMin = 0.8f, scaleMax = 1.25f; public bool alignToGround; public float sink = 0.03f;
        }

        static Material Veg(string name, Texture tex, float cutoff, float wind, float trans, float fadeStart, float fadeEnd, Color tint)
        {
            string p = Mats + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Wilds/Vegetation")); AssetDatabase.CreateAsset(m, p); }
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tint); m.SetFloat("_Cutoff", cutoff); m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetFloat("_Wind", wind); m.SetFloat("_TransStrength", trans); m.SetFloat("_TransPower", 3f); m.SetFloat("_FlipBackNormals", 0f);
            m.SetFloat("_FadeStart", fadeStart); m.SetFloat("_FadeEnd", fadeEnd);
            m.renderQueue = (int)RenderQueue.AlphaTest; m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Mesh Save(Mesh m)
        {
            string p = Gen + "/" + m.name + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (old != null) { EditorUtility.CopySerialized(m, old); EditorUtility.SetDirty(old); Object.DestroyImmediate(m); return old; }
            AssetDatabase.CreateAsset(m, p);
            return AssetDatabase.LoadAssetAtPath<Mesh>(p);
        }

        [Serializable] class RectList { public Rect4[] rects; }
        [Serializable] class Rect4 { public string tag; public float u0, v0, u1, v1; }

        static List<Rect4> Rects(string jsonPath, params string[] tags)
        {
            var list = JsonUtility.FromJson<RectList>(File.ReadAllText(jsonPath));
            var res = new List<Rect4>();
            foreach (var r in list.rects) if (Array.IndexOf(tags, r.tag) >= 0) res.Add(r);
            return res;
        }

        /// <summary>
        /// A tuft of real grass blades / seed stalks (ambientCG photo atlases): each blade is a 2-segment strip that leans out of
        /// the tuft and bends; vertex colour r = AO (dark at the root), a = sway (tips move).
        /// </summary>
        static Mesh GrassTuft(string name, List<Rect4> blades, List<Rect4> stalks, int bladeCount, int stalkCount, float height, int seed, float spread = 0.16f)
        {
            var g = new MeshGeo(1); var rnd = new Rng(seed);
            void Blade(Rect4 r, bool alongU, float len, float width, float lean)
            {
                float yaw = rnd.Next() * 6.283f, rootR = spread * Mathf.Sqrt(rnd.Next());
                var outDir = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                var side = new Vector3(-outDir.z, 0, outDir.x);
                side = Quaternion.AngleAxis(rnd.Range(-35f, 35f), Vector3.up) * side;       // blades are not all edge-on to the centre
                var root = outDir * rootR;
                float curl = rnd.Range(0.10f, 0.35f);
                for (int k = 0; k <= 2; k++)
                {
                    float f = k / 2f;
                    var c = root + outDir * (Mathf.Sin(lean) * len * f + curl * len * f * f) + Vector3.up * (Mathf.Cos(lean) * len * f - curl * 0.5f * len * f * f);
                    var nrm = Vector3.Lerp(outDir, Vector3.up, 0.8f);
                    for (int s = 0; s < 2; s++)
                    {
                        var p = c + side * (width * (s - 0.5f));
                        Vector2 uv = alongU ? new Vector2(Mathf.Lerp(r.u0, r.u1, f), s == 0 ? r.v0 : r.v1) : new Vector2(s == 0 ? r.u0 : r.u1, Mathf.Lerp(r.v0, r.v1, f));
                        g.Vtx(p, nrm, uv, Mathf.Lerp(0.45f, 1f, f), f * f);
                    }
                }
                int b0 = g.Count - 6;
                for (int k = 0; k < 2; k++) { int i0 = b0 + k * 2; g.Tri(0, i0, i0 + 2, i0 + 1); g.Tri(0, i0 + 1, i0 + 2, i0 + 3); }
            }
            for (int i = 0; i < bladeCount; i++) Blade(blades[(int)(rnd.Next() * blades.Count) % blades.Count], true, height * rnd.Range(0.6f, 1.05f), rnd.Range(0.045f, 0.07f), rnd.Range(0.10f, 0.55f));
            for (int i = 0; i < stalkCount && stalks != null && stalks.Count > 0; i++) Blade(stalks[(int)(rnd.Next() * stalks.Count) % stalks.Count], false, height * rnd.Range(0.95f, 1.35f), 0.10f, rnd.Range(0.05f, 0.30f));
            return g.ToMesh(name);
        }

        /// <summary>
        /// Solid grass: the same tufts as GrassTuft (same seeds, counts, lean and curl), but each blade is a tapered solid
        /// blade - full width at the root, narrower half way, a point at the tip - so its outline comes from the geometry and
        /// not from an alpha test. The colour is the opaque centre of the same real CC0 blade scan (dark root, light tip). No
        /// discard anywhere: the GPU rejects hidden blades before shading them. The tangent holds the blade's half-width side
        /// vector (w = which edge) so the shader can widen far blades and keep them from shimmering below a pixel.
        /// </summary>
        static Mesh SolidGrassTuft(string name, List<Rect4> blades, List<Rect4> stalks, int bladeCount, int stalkCount, float height, int seed, float spread = 0.16f)
        {
            var g = new MeshGeo(1); var rnd = new Rng(seed);
            void Blade(Rect4 r, bool alongU, float len, float width, float lean)
            {
                float yaw = rnd.Next() * 6.283f, rootR = spread * Mathf.Sqrt(rnd.Next());
                var outDir = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                var side = new Vector3(-outDir.z, 0, outDir.x);
                side = Quaternion.AngleAxis(rnd.Range(-35f, 35f), Vector3.up) * side;
                var root = outDir * rootR;
                float curl = rnd.Range(0.10f, 0.35f);
                var nrm = Vector3.Lerp(outDir, Vector3.up, 0.8f);
                // the visible blade is ~55 % of the card width; the colour is read from the middle 30 % (always opaque)
                float w0 = width * 0.55f;
                float[] rowF = { 0f, 0.55f, 1f }, rowW = { 1f, 0.62f, 0f };
                int first = g.Count;
                for (int k = 0; k < 3; k++)
                {
                    float f = rowF[k], hw = w0 * 0.5f * rowW[k];
                    var c = root + outDir * (Mathf.Sin(lean) * len * f + curl * len * f * f) + Vector3.up * (Mathf.Cos(lean) * len * f - curl * 0.5f * len * f * f);
                    int sides = k == 2 ? 1 : 2;
                    for (int s = 0; s < sides; s++)
                    {
                        float across = sides == 1 ? 0.5f : (s == 0 ? 0.35f : 0.65f);
                        var p = c + side * (sides == 1 ? 0f : (s == 0 ? -hw : hw));
                        Vector2 uv = alongU ? new Vector2(Mathf.Lerp(r.u0, r.u1, Mathf.Min(f, 0.97f)), Mathf.Lerp(r.v0, r.v1, across))
                                            : new Vector2(Mathf.Lerp(r.u0, r.u1, across), Mathf.Lerp(r.v0, r.v1, Mathf.Min(f, 0.97f)));
                        var tan = new Vector4(side.x * hw, side.y * hw, side.z * hw, sides == 1 ? 0f : (s == 0 ? -1f : 1f));
                        g.Vtx(p, nrm, uv, Mathf.Lerp(0.45f, 1f, f), f * f, tan);
                    }
                }
                // rows: [first, first+1] root, [first+2, first+3] middle, [first+4] tip
                g.Tri(0, first, first + 2, first + 1); g.Tri(0, first + 1, first + 2, first + 3);
                g.Tri(0, first + 2, first + 4, first + 3);
            }
            for (int i = 0; i < bladeCount; i++) Blade(blades[(int)(rnd.Next() * blades.Count) % blades.Count], true, height * rnd.Range(0.6f, 1.05f), rnd.Range(0.045f, 0.07f), rnd.Range(0.10f, 0.55f));
            for (int i = 0; i < stalkCount && stalks != null && stalks.Count > 0; i++) Blade(stalks[(int)(rnd.Next() * stalks.Count) % stalks.Count], false, height * rnd.Range(0.95f, 1.35f), 0.05f, rnd.Range(0.05f, 0.30f));
            return g.ToMesh(name);
        }

        /// <summary>A grass material switched to solid blades: no alpha test, widened with distance.</summary>
        static Material Solid(Material m)
        {
            m.SetFloat("_Cutoff", 0f); m.EnableKeyword("_WILDS_SOLID"); m.SetFloat("_GrassWiden", 0.025f);
            m.renderQueue = (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Regenerates only the three grass tufts as solid blades (same assets, same scatter) and their materials. Optional:
        /// not applied yet (not measured on the device, and up close the solid blades look flatter than the scanned cards).
        /// </summary>
        [MenuItem("Wilds/Solid grass blades (no alpha test)")]
        public static void SolidGrass()
        {
            string gj = CC0 + "/Foliage/GrassAtlas_rects.json";
            var olive = Rects(gj, "olive"); var dry = Rects(gj, "dry"); var stalk = Rects(gj, "stalk");
            Save(SolidGrassTuft("Tuft_GrassOlive", olive, null, 30, 0, 0.55f, 11, 0.26f));
            Save(SolidGrassTuft("Tuft_GrassOlive2", olive, dry, 22, 0, 0.42f, 23, 0.22f));
            Save(SolidGrassTuft("Tuft_GrassDry", dry, stalk, 16, 6, 0.55f, 37, 0.22f));
            foreach (var n in new[] { "Floor_Grass", "Floor_DryGrass" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + "/" + n + ".mat");
                if (m != null) Solid(m);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Wilds: grass tufts rebuilt as solid blades");
        }

        /// <summary>A patch of real fallen leaves (ambientCG leaf scans) lying flat, overlapping, a few tilted up.</summary>
        static Mesh LeafPatch(string name, List<Rect4> leaves, int count, float radius, float leafLen, int seed)
        {
            var g = new MeshGeo(1); var rnd = new Rng(seed);
            for (int i = 0; i < count; i++)
            {
                var r = leaves[(int)(rnd.Next() * leaves.Count) % leaves.Count];
                bool alongU = (r.u1 - r.u0) > 2f * (r.v1 - r.v0);                // the atlas halves are squashed 2:1 vertically
                float a = rnd.Next() * 6.283f, dist = radius * Mathf.Sqrt(rnd.Next());
                var c = new Vector3(Mathf.Cos(a) * dist, 0.012f + i * 0.0025f, Mathf.Sin(a) * dist);
                float yaw = rnd.Next() * 6.283f, len = leafLen * rnd.Range(0.75f, 1.25f), wid = len * 0.48f;
                var fwd = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)); var side = new Vector3(-fwd.z, 0, fwd.x);
                var tilt = Vector3.up * rnd.Range(-0.02f, 0.05f) * len;       // a curled edge here and there
                var p0 = c - fwd * len * 0.5f - side * wid * 0.5f; var p1 = c + fwd * len * 0.5f - side * wid * 0.5f + tilt;
                var p2 = c - fwd * len * 0.5f + side * wid * 0.5f; var p3 = c + fwd * len * 0.5f + side * wid * 0.5f + tilt;
                float ao = rnd.Range(0.55f, 1f);
                Vector2 uv0, uv1, uv2, uv3;
                if (alongU) { uv0 = new Vector2(r.u0, r.v0); uv1 = new Vector2(r.u1, r.v0); uv2 = new Vector2(r.u0, r.v1); uv3 = new Vector2(r.u1, r.v1); }
                else { uv0 = new Vector2(r.u0, r.v0); uv1 = new Vector2(r.u0, r.v1); uv2 = new Vector2(r.u1, r.v0); uv3 = new Vector2(r.u1, r.v1); }
                int i0 = g.Vtx(p0, Vector3.up, uv0, ao, 0), i1 = g.Vtx(p1, Vector3.up, uv1, ao, 0), i2 = g.Vtx(p2, Vector3.up, uv2, ao, 0), i3 = g.Vtx(p3, Vector3.up, uv3, ao, 0);
                g.Tri(0, i0, i2, i1); g.Tri(0, i1, i2, i3);
            }
            return g.ToMesh(name);
        }

        static List<Kind> MakeCoverKinds()
        {
            var grassTex = T("Foliage/GrassAtlas.png"); var leafTex = T("Foliage/LeafAtlas.png");
            string gj = CC0 + "/Foliage/GrassAtlas_rects.json", lj = CC0 + "/Foliage/LeafAtlas_rects.json";
            var olive = Rects(gj, "olive"); var dry = Rects(gj, "dry"); var stalk = Rects(gj, "stalk");
            var oak = Rects(lj, "oak"); var brown = Rects(lj, "brown"); var allLeaves = Rects(lj, "oak", "brown");

            var mGrass = Veg("Floor_Grass", grassTex, 0.42f, 0.10f, 0.8f, 36f, 46f, new Color(0.86f, 1.0f, 0.76f));
            var mDry = Veg("Floor_DryGrass", grassTex, 0.42f, 0.11f, 0.9f, 36f, 46f, new Color(1f, 0.96f, 0.86f));
            var mLeaves = Veg("Floor_Leaves", leafTex, 0.45f, 0f, 0.3f, 26f, 34f, new Color(0.82f, 0.78f, 0.74f));
            var res = new List<Kind>
            {
                new Kind { name = "GrassOlive",  mesh = Save(GrassTuft("Tuft_GrassOlive", olive, null, 30, 0, 0.55f, 11, 0.26f)), material = mGrass, radius = 46f, scaleMin = 0.75f, scaleMax = 1.35f },
                new Kind { name = "GrassOlive2", mesh = Save(GrassTuft("Tuft_GrassOlive2", olive, dry, 22, 0, 0.42f, 23, 0.22f)), material = mGrass, radius = 46f, scaleMin = 0.75f, scaleMax = 1.3f },
                new Kind { name = "GrassDry",    mesh = Save(GrassTuft("Tuft_GrassDry", dry, stalk, 16, 6, 0.55f, 37, 0.22f)), material = mDry, radius = 46f, scaleMin = 0.8f, scaleMax = 1.4f },
                new Kind { name = "LeavesOak",   mesh = Save(LeafPatch("Patch_LeavesOak", oak, 18, 0.55f, 0.17f, 5)), material = mLeaves, radius = 34f, scaleMin = 0.8f, scaleMax = 1.5f, alignToGround = true, sink = 0.005f },
                new Kind { name = "LeavesMixed", mesh = Save(LeafPatch("Patch_LeavesMixed", allLeaves, 18, 0.6f, 0.15f, 9)), material = mLeaves, radius = 34f, scaleMin = 0.8f, scaleMax = 1.5f, alignToGround = true, sink = 0.005f },
            };
            // the photographed Poly Haven plant cards already in the project: ferns, broadleaf bushes and a weed
            var cardScale = new Dictionary<string, float> { { "weed_01", 2.0f }, { "shrub_01", 0.6f } };
            foreach (var name in new[] { "fern_01", "fern_02", "fern_03", "nettle_01", "shrub_01", "brush_01", "weed_01" })
            {
                var mesh = WildsBuilder.CardWithColors(name); mesh.name = "FloorCard_" + name;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Imported/Foliage/" + name + ".png");
                bool fern = name.StartsWith("fern");
                var mat = Veg("Floor_" + name, tex, 0.5f, fern ? 0.07f : 0.06f, 0.7f, fern ? 52f : 50f, fern ? 64f : 62f, fern ? new Color(0.80f, 0.86f, 0.72f) : new Color(0.85f, 0.9f, 0.8f));
                float s = cardScale.TryGetValue(name, out var cs) ? cs : 1f;
                res.Add(new Kind { name = name, mesh = Save(mesh), material = mat, radius = fern ? 64f : 62f, scaleMin = 0.8f * s, scaleMax = 1.35f * s });
            }
            return res;
        }

        struct Env { public float h, ny, litter, moss, rock, sand, under, open, shore, trailEdge, onTrail; }

        static int PlaceCover(Terrain t, List<Kind> kinds, CoverFieldData data)
        {
            var d = t.terrainData;
            int ar = d.alphamapResolution;
            var al = d.GetAlphamaps(0, 0, ar, ar);
            int K(string n) { return kinds.FindIndex(k => k.name == n); }
            int kOlive = K("GrassOlive"), kOlive2 = K("GrassOlive2"), kDry = K("GrassDry"), kOak = K("LeavesOak"), kMixed = K("LeavesMixed");
            int[] ferns = { K("fern_01"), K("fern_02"), K("fern_03") };
            int[] bushes = { K("nettle_01"), K("shrub_01"), K("brush_01") };
            int kWeed = K("weed_01");
            const int n = 500; float cell = IslandTerrain.Size / n;
            float lake = IslandTerrain.LakeLevel;

            // spatial lookup of the trees, so nothing grows inside a trunk
            var trees = Object.FindFirstObjectByType<TreeField>();
            var treeCells = new HashSet<long>();
            long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }
            if (trees != null && trees.data != null)
                foreach (var p in trees.data.positions) treeCells.Add(Key(Mathf.FloorToInt(p.x / 1.5f), Mathf.FloorToInt(p.z / 1.5f)));
            // canopy: "under the trees" comes from the real forest, not a noise mask
            var Canopy = CanopyLookup();

            Env Sample(float x, float z)
            {
                var e = new Env();
                e.h = IslandTerrain.WorldHeight(t, x, z); e.ny = IslandTerrain.NormalY(t, x, z);
                int ax = Mathf.Clamp((int)(x / IslandTerrain.Size * (ar - 1)), 0, ar - 1), az = Mathf.Clamp((int)(z / IslandTerrain.Size * (ar - 1)), 0, ar - 1);
                e.litter = al[az, ax, Litter]; e.moss = al[az, ax, Moss]; e.rock = al[az, ax, Rock]; e.sand = al[az, ax, Sand];
                e.under = Smooth(0.4f, 2.2f, Canopy(x, z)); e.open = 1f - e.under;
                float lakeD = IslandTerrain.LakeD(x, z);
                float lakeShore = lakeD < 2.2f ? Smooth(lake - 0.05f, lake + 0.35f, e.h) * (1f - Smooth(lake + 1.5f, lake + 3.5f, e.h)) : 0f;
                float seaShore = Smooth(3.2f, 4.2f, e.h) * (1f - Smooth(5.5f, 8f, e.h));
                e.shore = Mathf.Max(lakeShore, seaShore);
                float td = IslandTerrain.TrailDistance(x, z, out _, out float tw, out _);
                e.onTrail = td < tw * 0.65f ? 1f : 0f;
                e.trailEdge = Smooth(tw * 0.6f, tw + 0.6f, td) * (1f - Smooth(tw + 2.5f, tw + 5f, td));
                return e;
            }
            float Clump(float x, float z, float scale, float seed, float lo, float hi)
            {
                float v = N(x * scale + seed, z * scale + seed * 1.37f) * 0.75f + N(x * scale * 3.1f + seed * 2.1f, z * scale * 3.1f - seed) * 0.25f;
                return Smooth(lo, hi, v);
            }

            var pos = new List<Vector3>(); var yaw = new List<float>(); var scl = new List<float>(); var kind = new List<byte>(); var rot = new List<Quaternion>();
            int Run(float budget, bool write)
            {
                var rnd = new System.Random(77); int count = 0;
                void Add(int k, float cx, float cz, int many)
                {
                    for (int c = 0; c < many; c++)
                    {
                        float x = cx + ((float)rnd.NextDouble() - 0.5f) * cell, z = cz + ((float)rnd.NextDouble() - 0.5f) * cell;
                        float y = (float)rnd.NextDouble() * 360f, s = Mathf.Lerp(kinds[k].scaleMin, kinds[k].scaleMax, (float)rnd.NextDouble());
                        count++;
                        if (!write) continue;
                        float h = IslandTerrain.WorldHeight(t, x, z) - kinds[k].sink;
                        var q = Quaternion.Euler(0, y, 0);
                        if (kinds[k].alignToGround) q = Quaternion.FromToRotation(Vector3.up, d.GetInterpolatedNormal(x / IslandTerrain.Size, z / IslandTerrain.Size)) * q;
                        pos.Add(new Vector3(x, h, z)); yaw.Add(y); scl.Add(s); kind.Add((byte)k); rot.Add(q);
                    }
                }
                bool Roll(float p) { return rnd.NextDouble() < p * budget; }
                for (int zi = 0; zi < n; zi++)
                    for (int xi = 0; xi < n; xi++)
                    {
                        float cx = (xi + 0.5f) * cell, cz = (zi + 0.5f) * cell;
                        var e = Sample(cx, cz);
                        if (e.h < 0.6f || e.ny < 0.80f) continue;
                        if (IslandTerrain.LakeD(cx, cz) < 1.05f && e.h < lake + 0.1f) continue;          // under the lake
                        if (treeCells.Contains(Key(Mathf.FloorToInt(cx / 1.5f), Mathf.FloorToInt(cz / 1.5f)))) continue;
                        bool plantable = e.onTrail < 0.5f && e.h > 2.8f;
                        float soil = e.litter + e.moss;
                        if (plantable)
                        {
                            // grass: only in clearings, on banks and along trail edges, in irregular clumps (two noise masks)
                            // grass: clearings and forest edges (thickest where the moss/grass layer is), banks and trail edges
                            float grass = Mathf.Max(e.open * soil * (0.55f + 0.75f * e.moss), Mathf.Max(e.shore * 0.9f, e.trailEdge * 0.55f)) * (1f - e.rock);
                            float gClump = Clump(cx, cz, 0.065f, 3.1f, 0.30f, 0.52f);
                            if (Roll(1.25f * grass * gClump)) Add(rnd.NextDouble() < 0.6 ? kOlive : kOlive2, cx, cz, 1 + rnd.Next(2) + (gClump > 0.8f ? 2 : 0) + (e.moss > 0.6f && e.open > 0.7f ? 1 : 0));
                            float dry = Mathf.Max(e.open * 0.75f, Mathf.Max(e.sand * 0.7f, e.shore * 0.6f)) * (1f - e.rock);
                            if (Roll(0.85f * dry * Clump(cx, cz, 0.08f, 7.7f, 0.46f, 0.64f))) Add(kDry, cx, cz, 1 + rnd.Next(3));
                            // ferns under the canopy, in their own clumps
                            float fern = e.under * soil * (1f - e.rock * 0.7f);
                            if (Roll(0.62f * fern * Clump(cx, cz, 0.05f, 13.3f, 0.40f, 0.58f))) Add(ferns[rnd.Next(3)], cx, cz, 1 + rnd.Next(2));
                            // broadleaf bushes on forest edges and banks
                            float edge = Mathf.Max(1f - Mathf.Abs(e.under - 0.5f) * 2.2f, e.shore * 0.8f) * (1f - e.rock);
                            if (Roll(0.32f * edge * Clump(cx, cz, 0.06f, 21.9f, 0.45f, 0.64f))) Add(bushes[rnd.Next(3)], cx, cz, 1);
                            if (Roll(0.05f * (e.open * 0.5f + e.shore * 0.5f))) Add(kWeed, cx, cz, 1);
                        }
                        // fallen leaves: under the trees, on mud and trails (also on the trail itself), never on sand or bare rock
                        if (e.ny > 0.90f && e.h > 2.8f)
                        {
                            float leaves = Mathf.Clamp01(e.under * 0.9f + e.trailEdge * 0.5f + e.onTrail * 0.35f) * (1f - e.moss * 0.6f) * (1f - e.sand * 0.6f) * (1f - e.rock * 0.8f);
                            if (Roll(0.48f * leaves)) Add(rnd.NextDouble() < 0.5 ? kOak : kMixed, cx, cz, 1);
                        }
                    }
                return count;
            }
            // scatter at full density, then thin each group evenly to its share of the budget (an even thinning keeps the clumps;
            // scaling the roll probabilities instead clips in the densest clumps and overshoots): grass gets most of it, in the
            // clearings, the rest goes to ferns, bushes and leaf litter under the trees
            int estimate = Run(1f, true);
            bool IsGrass(int k) { return k == kOlive || k == kOlive2 || k == kDry; }
            int nGrass = 0; foreach (var k in kind) if (IsGrass(k)) nGrass++;
            int nOther = kind.Count - nGrass;
            float keepOther = Mathf.Min(1f, (MaxInstances - Mathf.Min(nGrass, GrassBudget)) / (float)Mathf.Max(1, nOther));
            int grassShare = Mathf.Max(GrassBudget, MaxInstances - Mathf.RoundToInt(nOther * keepOther));   // grass takes what the rest leaves
            float keepGrass = Mathf.Min(1f, grassShare / (float)Mathf.Max(1, nGrass));
            var thin = new System.Random(91);
            var fp = new List<Vector3>(); var fy = new List<float>(); var fs = new List<float>(); var fk = new List<byte>(); var fr = new List<Quaternion>();
            for (int i = 0; i < kind.Count; i++)
            {
                if (thin.NextDouble() >= (IsGrass(kind[i]) ? keepGrass : keepOther)) continue;
                fp.Add(pos[i]); fy.Add(yaw[i]); fs.Add(scl[i]); fk.Add(kind[i]); fr.Add(rot[i]);
            }
            pos = fp; yaw = fy; scl = fs; kind = fk; rot = fr;
            float factor = (float)pos.Count / Mathf.Max(1, estimate);
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scl.ToArray(); data.kind = kind.ToArray(); data.rotation = rot.ToArray();
            t.terrainData.detailPrototypes = new DetailPrototype[0];
            var per = new int[kinds.Count]; foreach (var k in kind) per[k]++;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < kinds.Count; i++) sb.Append(kinds[i].name).Append('=').Append(per[i]).Append(' ');
            Debug.Log("Wilds: ground cover estimate " + estimate + ", budget factor " + factor.ToString("F2") + ": " + sb);
            return pos.Count;
        }

        // ---------------- logs and stumps ----------------

        class Debris { public string name; public Mesh mesh; public Material material; public bool log; }

        static List<Debris> MakeDebris()
        {
            var res = new List<Debris>();
            foreach (var (id, log, target) in new[] { ("dead_tree_trunk", true, 1400), ("dead_tree_trunk_02", true, 1800), ("tree_stump_01", false, 1200), ("tree_stump_02", false, 1200) })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(CC0 + "/Debris/" + id + ".fbx");
                if (model == null) throw new Exception("Missing model " + id);
                var go = (GameObject)Object.Instantiate(model);
                try
                {
                    var mf = go.GetComponentInChildren<MeshFilter>();
                    var mesh = Simplify(mf.sharedMesh, mf.transform.localToWorldMatrix, target, "Debris_" + id);
                    var mat = DebrisMat("Debris_" + id, T("Debris/" + id + "_diff.png"), T("Debris/" + id + "_nor.jpg"));
                    res.Add(new Debris { name = id, mesh = Save(mesh), material = mat, log = log });
                }
                finally { Object.DestroyImmediate(go); }
            }
            return res;
        }

        // Opaque bark on Wilds/Vegetation (not URP Simple Lit): the logs and stumps get the same final look as the rest of the
        // forest (height fog + ACES, WildsGrade.hlsl), the depth prepass and the campfire light. No wind, no alpha test.
        static Material DebrisMat(string name, Texture diff, Texture nor)
        {
            string p = Mats + "/" + name + ".mat";
            var veg = Shader.Find("Wilds/Vegetation");
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(veg); AssetDatabase.CreateAsset(m, p); }
            if (m.shader != veg) m.shader = veg;
            m.SetTexture("_BaseMap", diff); m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", nor); m.SetFloat("_UseNormalMap", 1f); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 1f);
            m.SetFloat("_Cutoff", 0f); m.SetFloat("_Wind", 0f); m.SetFloat("_Cull", 2f); m.SetFloat("_FlipBackNormals", 1f);
            m.SetFloat("_AOStrength", 0f); m.SetFloat("_TransStrength", 0f); m.SetFloat("_TintVar", 0f);
            m.SetVector("_LodIn", Vector4.zero); m.SetVector("_LodOut", Vector4.zero); m.SetFloat("_FadeStart", 0f); m.SetFloat("_FadeEnd", 0f);
            m.renderQueue = 2000;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Moves the existing log and stump materials onto Wilds/Vegetation, keeping their CC0 textures.</summary>
        public static void DebrisToWildsShader()
        {
            foreach (var guid in AssetDatabase.FindAssets("Debris_ t:Material", new[] { Mats }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null) continue;
                DebrisMat(m.name, m.GetTexture("_BaseMap"), m.GetTexture("_BumpMap"));
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Simplifies a scanned mesh with Unity's own LOD generator (MeshLodUtility, which keeps UVs and normals), takes the
        /// first level under the triangle target, bakes the FBX node transform in, and puts the pivot at the base centre.
        /// </summary>
        static Mesh Simplify(Mesh src, Matrix4x4 xf, int target, string name)
        {
            var work = Object.Instantiate(src);
            MeshLodUtility.GenerateMeshLods(work, 10);
            int lods = work.lodCount;
            int[] idx = work.GetIndices(0);
            for (int lod = 0; lod < lods; lod++)
            {
                idx = work.GetIndices(0, lod, true);
                if (idx.Length / 3 <= target) break;
            }
            if (idx == null || idx.Length < 3) throw new Exception("Mesh simplification gave no triangles for " + name);
            var v = work.vertices; var nrm = work.normals; var uv = work.uv;
            var map = new Dictionary<int, int>(); var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var ni = new List<int>();
            foreach (var i in idx)
            {
                if (!map.TryGetValue(i, out int j))
                {
                    j = nv.Count; map[i] = j;
                    nv.Add(xf.MultiplyPoint3x4(v[i])); nn.Add(xf.MultiplyVector(nrm[i]).normalized); nu.Add(uv[i]);
                }
                ni.Add(j);
            }
            Object.DestroyImmediate(work);
            var b = new Bounds(nv[0], Vector3.zero); foreach (var p in nv) b.Encapsulate(p);
            var shift = new Vector3(b.center.x, b.min.y, b.center.z);
            for (int i = 0; i < nv.Count; i++) nv[i] -= shift;
            var m = new Mesh { name = name };
            if (nv.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(nv); m.SetNormals(nn); m.SetUVs(0, nu); m.SetTriangles(ni, 0);
            m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        static int PlaceDebris(Terrain t, List<Debris> debris)
        {
            var old = GameObject.Find("ForestDebris");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("ForestDebris");
            var rnd = new System.Random(4321);
            float R() => (float)rnd.NextDouble();
            float lake = IslandTerrain.LakeLevel;
            var trees = Object.FindFirstObjectByType<TreeField>();
            var taken = new HashSet<long>();
            long Key(float x, float z) { return ((long)Mathf.FloorToInt(x / 3f) << 32) ^ (uint)Mathf.FloorToInt(z / 3f); }
            if (trees != null && trees.data != null) foreach (var p in trees.data.positions) taken.Add(Key(p.x, p.z));
            var logs = debris.FindAll(x => x.log); var stumps = debris.FindAll(x => !x.log);
            int placed = 0;

            bool Try(Debris def, float x, float z)
            {
                if (x < 5 || z < 5 || x > IslandTerrain.Size - 5 || z > IslandTerrain.Size - 5) return false;
                float h = IslandTerrain.WorldHeight(t, x, z), ny = IslandTerrain.NormalY(t, x, z);
                if (ny < (def.log ? 0.90f : 0.86f) || h < 2.6f) return false;
                if (IslandTerrain.LakeD(x, z) < 1.1f && h < lake + 0.15f) return false;
                if (Vector2.Distance(new Vector2(x, z), IslandTerrain.Spawn) < 9f) return false;
                float td = IslandTerrain.TrailDistance(x, z, out _, out float tw, out _);
                if (td < tw + 0.6f) return false;                                   // never across a trail
                if (taken.Contains(Key(x, z))) return false;
                taken.Add(Key(x, z));
                var nrm = t.terrainData.GetInterpolatedNormal(x / IslandTerrain.Size, z / IslandTerrain.Size);
                var q = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, nrm, def.log ? 0.9f : 0.5f)) * Quaternion.Euler(0, R() * 360f, 0);
                float s = def.log ? Mathf.Lerp(0.8f, 1.25f, R()) : Mathf.Lerp(0.8f, 1.3f, R());
                var go = new GameObject(def.name);
                go.transform.SetParent(root.transform, false);
                var size = def.mesh.bounds.size * s;
                go.transform.SetPositionAndRotation(new Vector3(x, h - (def.log ? Mathf.Min(size.y, Mathf.Min(size.x, size.z)) * 0.18f : 0.06f), z), q);
                go.transform.localScale = Vector3.one * s;
                go.AddComponent<MeshFilter>().sharedMesh = def.mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = def.material; mr.shadowCastingMode = ShadowCastingMode.On;
                var b = def.mesh.bounds;
                var cap = go.AddComponent<CapsuleCollider>();
                if (def.log)
                {
                    bool alongX = b.size.x >= b.size.z;
                    cap.direction = alongX ? 0 : 2; cap.center = b.center;
                    cap.radius = Mathf.Min(b.size.y, alongX ? b.size.z : b.size.x) * 0.45f; cap.height = alongX ? b.size.x : b.size.z;
                }
                else { cap.direction = 1; cap.center = b.center; cap.radius = Mathf.Max(b.size.x, b.size.z) * 0.32f; cap.height = b.size.y; }
                var lg = go.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(def.log ? 0.012f : 0.018f, new Renderer[] { mr }) });
                placed++;
                return true;
            }
            void Scatter(List<Debris> set, int want, Func<(float, float)> pick, int guardMul = 60)
            {
                for (int i = 0, guard = 0; i < want && guard < want * guardMul; guard++)
                {
                    var (x, z) = pick();
                    if (Try(set[rnd.Next(set.Count)], x, z)) i++;
                }
            }
            // banks of the lake (a fallen log half in the reeds, an old stump)
            (float, float) LakeBank()
            {
                var lk = GameObject.Find("Lake") ?? GameObject.Find("LakeQuad");
                Vector3 c = lk != null ? lk.transform.position : new Vector3(300, 0, 245);
                float a = R() * 6.283f, r = 18f + R() * 22f;
                return (c.x + Mathf.Cos(a) * r, c.z + Mathf.Sin(a) * r);
            }
            Scatter(logs, 22, () => { var p = LakeBank(); return IslandTerrain.LakeD(p.Item1, p.Item2) < 2.2f ? p : (-1f, -1f); });
            Scatter(stumps, 14, () => { var p = LakeBank(); return IslandTerrain.LakeD(p.Item1, p.Item2) < 2.4f ? p : (-1f, -1f); });
            // along the trails
            (float, float) NearTrail()
            {
                for (int k = 0; k < 40; k++)
                {
                    float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size;
                    float td = IslandTerrain.TrailDistance(x, z, out _, out float tw, out _);
                    if (td > tw + 0.8f && td < tw + 5f) return (x, z);
                }
                return (-1f, -1f);
            }
            Scatter(logs, 45, NearTrail); Scatter(stumps, 55, NearTrail);
            // in the forest
            (float, float) InForest()
            {
                for (int k = 0; k < 40; k++)
                {
                    float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size;
                    if (IslandTerrain.ForestMask(x, z) > 0.4f) return (x, z);
                }
                return (-1f, -1f);
            }
            Scatter(logs, 70, InForest); Scatter(stumps, 110, InForest);
            // driftwood on the upper beach
            (float, float) Beach()
            {
                for (int k = 0; k < 60; k++)
                {
                    float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size * 0.4f;
                    var h = IslandTerrain.WorldHeight(t, x, z);
                    if (h > 2.8f && h < 4.4f) return (x, z);
                }
                return (-1f, -1f);
            }
            Scatter(logs, 14, Beach);
            return placed;
        }
    }
}
