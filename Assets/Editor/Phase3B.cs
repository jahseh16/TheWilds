using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Spec = Wilds.EditorTools.TreeGenerator.Spec;
using Form = Wilds.EditorTools.TreeGenerator.Form;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Phase 3B - the forest is rebuilt with branching trees (TreeGenerator) dressed in real CC0 textures, WITHOUT touching
    /// the terrain (hashes of the heightmap and of the alphamaps are compared before and after):
    ///  - 3 species x 2 variants with 3 LODs and a choppable near object each: beech (open crown on thick limbs), tall pine
    ///    (bare trunk, leaning tufted crown), irregular spruce; plus 2 broadleaf bushes and 4 saplings (beech, spruce, maple, oak);
    ///  - placed as groves with clearings (dart throwing with per-species spacing over a grove-noise density), species by
    ///    altitude, slope, lake shore and slow "stand" noise; sparse pines up the mountain;
    ///  - the ground cover and the logs/stumps are re-scattered around the new trunks (Phase3A.Rescatter, terrain read only).
    /// Menu: Wilds/Phase 3B - Trees (keeps heightmap and alphamaps).
    /// </summary>
    public static class Phase3B
    {
        const string CC0 = "Assets/Art/Imported/CC0";
        const string Gen = "Assets/Art/Generated/Trees";
        const string Mats = "Assets/Art/Materials";
        const string PrefabDir = "Assets/Prefabs/Trees";
        const string DataPath = "Assets/Art/Generated/TreeField.asset";
        const string ScenePath = "Assets/Scenes/Main.unity";

        // species: big trees (3 LODs + near object), then bushes and saplings (one mesh, fade out at 60 m)
        static Spec[] BigSpecs()
        {
            return new[]
            {
                new Spec { name = "Beech0", form = Form.Broadleaf, seed = 101, height = 17.5f, baseRadius = 0.42f, leafSize = 1.35f, barkTile = 1.4f, flare = 0.55f },
                new Spec { name = "Beech1", form = Form.Broadleaf, seed = 207, height = 20.5f, baseRadius = 0.50f, leafSize = 1.45f, barkTile = 1.4f, flare = 0.65f },
                new Spec { name = "Pine0", form = Form.Pine, seed = 311, height = 24f, baseRadius = 0.36f, leafSize = 1.3f, twigCells = new[] { 0, 1 }, tuftCell = 2, barkTile = 1.3f, flare = 0.35f },
                new Spec { name = "Pine1", form = Form.Pine, seed = 419, height = 27.5f, baseRadius = 0.42f, leafSize = 1.4f, twigCells = new[] { 0, 1 }, tuftCell = 2, barkTile = 1.3f, flare = 0.35f },
                new Spec { name = "Spruce0", form = Form.Spruce, seed = 523, height = 16.5f, baseRadius = 0.33f, leafSize = 1.4f, twigCells = new[] { 0, 1 }, tuftCell = 2, barkTile = 1.2f, flare = 0.45f },
                new Spec { name = "Spruce1", form = Form.Spruce, seed = 631, height = 19.5f, baseRadius = 0.38f, leafSize = 1.5f, twigCells = new[] { 0, 1 }, tuftCell = 2, barkTile = 1.2f, flare = 0.5f, doubleTop = true },
            };
        }
        static Spec[] SmallSpecs()
        {
            return new[]
            {
                new Spec { name = "Bush0", form = Form.Bush, seed = 701, height = 2.1f, baseRadius = 0.03f, leafSize = 0.80f, twigCells = new[] { 0, 2 }, barkTile = 0.6f },
                new Spec { name = "Bush1", form = Form.Bush, seed = 709, height = 1.6f, baseRadius = 0.03f, leafSize = 0.70f, twigCells = new[] { 1, 2 }, barkTile = 0.6f },
                new Spec { name = "SapBeech", form = Form.Broadleaf, seed = 801, height = 4.6f, baseRadius = 0.075f, leafSize = 0.95f, barkTile = 0.8f, flare = 0.2f },
                new Spec { name = "SapSpruce", form = Form.Spruce, seed = 809, height = 3.4f, baseRadius = 0.07f, leafSize = 0.85f, twigCells = new[] { 0, 1 }, tuftCell = 2, barkTile = 0.8f, flare = 0.1f },
                new Spec { name = "SapMaple", form = Form.Broadleaf, seed = 811, height = 3.9f, baseRadius = 0.065f, leafSize = 0.9f, twigCells = new[] { 0 }, barkTile = 0.8f, flare = 0.2f },
                new Spec { name = "SapOak", form = Form.Broadleaf, seed = 823, height = 3.5f, baseRadius = 0.065f, leafSize = 0.85f, twigCells = new[] { 1 }, barkTile = 0.8f, flare = 0.2f },
            };
        }
        const float SmallRange = 70f;    // bushes and saplings: drawn to 70 m, dithered out over the last metres
        const int Beech0 = 0, Beech1 = 1, Pine0 = 2, Pine1 = 3, Spruce0 = 4, Spruce1 = 5, Bush0 = 6, Bush1 = 7, SapBeech = 8, SapSpruce = 9, SapMaple = 10, SapOak = 11;

        /// <summary>
        /// Rebuilds ONLY the tree meshes and prefabs in place (same GUIDs): no tree is moved, the ground cover, the canopy gaps
        /// and the terrain stay as they are. For generator changes (leaf card scale per LOD, no trunk stubs).
        /// </summary>
        [MenuItem("Wilds/Rebuild tree meshes only (keeps placements)")]
        public static void RebuildMeshes()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var kinds = MakeKinds(out int[] tris);
            AssetDatabase.SaveAssets();
            ValidateNearPrefabs(kinds);
            var field = Object.FindFirstObjectByType<TreeField>();
            field.kinds = kinds;
            EditorUtility.SetDirty(field);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Wilds: tree meshes rebuilt (placements kept). LOD tris " + string.Join(",", tris));
        }

        [MenuItem("Wilds/Phase 3B - Trees (keeps heightmap and alphamaps)")]
        public static void Apply()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = Object.FindFirstObjectByType<Terrain>();
            var td = terrain.terrainData;
            string hBefore = Phase3A.HeightHash(td), aBefore = Phase3A.AlphaHash(td);

            // every import BEFORE anything in the scene changes
            Phase3A.SetupImports();
            // meshes are overwritten IN PLACE (same GUID): deleting and re-creating them left the loaded near-tree prefabs
            // pointing at the deleted meshes, so the trees within 32 m rendered nothing (only their colliders were there)
            if (!AssetDatabase.IsValidFolder(Gen)) AssetDatabase.CreateFolder("Assets/Art/Generated", "Trees");
            if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Prefabs", "Trees");
            var kinds = MakeKinds(out int[] tris);
            AssetDatabase.SaveAssets();
            ValidateNearPrefabs(kinds);

            IslandTerrain.PrepareAnalytic();
            var data = AssetDatabase.LoadAssetAtPath<TreeFieldData>(DataPath);
            if (data == null) { data = ScriptableObject.CreateInstance<TreeFieldData>(); AssetDatabase.CreateAsset(data, DataPath); }
            PlaceTrees(terrain, data);
            EditorUtility.SetDirty(data);
            var field = Object.FindFirstObjectByType<TreeField>();
            field.kinds = kinds; field.data = data;
            EditorUtility.SetDirty(field);
            AssetDatabase.SaveAssets();

            var (cover, debris) = Phase3A.Rescatter(terrain);
            RemoveOldTrees();

            var per = new int[kinds.Length]; foreach (var k in data.kind) per[k]++;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < kinds.Length; i++) sb.Append(kinds[i].name).Append('=').Append(per[i]).Append(' ');
            string hAfter = Phase3A.HeightHash(td), aAfter = Phase3A.AlphaHash(td);
            if (hBefore != hAfter || aBefore != aAfter) Debug.LogError("Wilds: Phase 3B CHANGED the terrain! height " + hBefore + " -> " + hAfter + ", alpha " + aBefore + " -> " + aAfter);
            else Debug.Log("Wilds: Phase 3B applied. Heightmap hash " + hAfter + " and alphamap hash " + aAfter + " unchanged. Trees: " + sb + "| LOD tris " + string.Join(",", tris) + " | cover " + cover + ", debris " + debris);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ------------------------------------------------------------------ assets

        static Texture2D T(string rel) { var t = AssetDatabase.LoadAssetAtPath<Texture2D>(CC0 + "/" + rel); if (t == null) throw new System.Exception("Missing " + rel); return t; }

        static Material Mat(string name, Texture tex, Texture nor, bool leaves, Color tint, Vector4 lodIn, Vector4 lodOut)
        {
            string p = Mats + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Wilds/Vegetation")); AssetDatabase.CreateAsset(m, p); }
            m.shader = Shader.Find("Wilds/Vegetation");
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tint);
            m.SetFloat("_Cutoff", leaves ? 0.45f : 0f); m.SetFloat("_Cull", (float)(leaves ? CullMode.Off : CullMode.Back));
            m.SetFloat("_Wind", 0.10f);                                   // the same for bark and leaves: twigs stay on their branches
            m.SetFloat("_FlipBackNormals", leaves ? 0f : 1f);
            m.SetFloat("_AOStrength", 1f);
            m.SetFloat("_TransStrength", leaves ? 0.85f : 0f); m.SetFloat("_TransPower", 3.5f);
            m.SetColor("_TransColor", new Color(0.70f, 0.86f, 0.36f));       // backlit leaves glow, but stay leaf-green (refs), not neon
            m.SetFloat("_TintVar", leaves ? 0.75f : 0f);
            m.SetVector("_LodIn", lodIn); m.SetVector("_LodOut", lodOut);
            if (nor != null) { m.SetTexture("_BumpMap", nor); m.SetFloat("_UseNormalMap", 1f); m.SetFloat("_BumpScale", 1.1f); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetFloat("_UseNormalMap", 0f); m.DisableKeyword("_NORMALMAP"); }
            m.SetFloat("_NoReceive", 1f); m.EnableKeyword("_RECEIVE_SHADOWS_OFF");   // shadows fall on the ground only, never as flickering blotches on bark or leaves
            m.renderQueue = leaves ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // conifer trunks stand in the shade of their own crown and do not receive shadows: less direct sun, a harder wrap
        static void ShadeBark(Material m) { m.SetFloat("_SunScale", 0.65f); m.SetFloat("_Wrap", 0.25f); }

        static Vector4 Band(float a, float b) { return new Vector4(a, b, 0, 0); }

        static Mesh Save(Mesh m)
        {
            string p = Gen + "/" + m.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(p);
            if (existing == null) { AssetDatabase.CreateAsset(m, p); return AssetDatabase.LoadAssetAtPath<Mesh>(p); }
            existing.Clear();
            EditorUtility.CopySerialized(m, existing);       // same asset, same GUID: every prefab and scene reference stays valid
            existing.name = m.name;
            Object.DestroyImmediate(m);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>Re-imports every near-tree prefab and fails loudly if one of them lost its mesh or materials.</summary>
        static void ValidateNearPrefabs(TreeField.Kind[] kinds)
        {
            foreach (var k in kinds)
            {
                if (k.nearPrefab == null) continue;
                string path = AssetDatabase.GetAssetPath(k.nearPrefab);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var mf = pf.GetComponentInChildren<MeshFilter>(); var mr = pf.GetComponentInChildren<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null || mr == null || System.Array.Exists(mr.sharedMaterials, m => m == null))
                    throw new System.Exception("Wilds: near-tree prefab " + path + " has no mesh or material after import");
                k.nearPrefab = pf;
            }
        }

        static TreeField.Kind[] MakeKinds(out int[] tris)
        {
            var beechLeaf = T("Foliage/Tree_BeechLeaves.png"); var bushLeaf = T("Foliage/Tree_BushLeaves.png"); var conLeaf = T("Foliage/Tree_ConiferTwigs.png");
            var barkTex = new Dictionary<Form, (Texture2D d, Texture2D n)>
            {
                { Form.Broadleaf, (T("Trees/beech_bark_diff.jpg"), T("Trees/beech_bark_nor.jpg")) },
                { Form.Pine, (T("Trees/pine_bark2_diff.jpg"), T("Trees/pine_bark2_nor.jpg")) },
                { Form.Spruce, (T("Trees/spruce_bark_diff.jpg"), T("Trees/spruce_bark_nor.jpg")) },
                { Form.Bush, (T("Trees/bush_bark_diff.jpg"), T("Trees/bush_bark_nor.jpg")) },
            };
            var barkTint = new Dictionary<Form, Color> { { Form.Broadleaf, new Color(0.78f, 0.80f, 0.78f) }, { Form.Pine, new Color(0.80f, 0.70f, 0.62f) }, { Form.Spruce, new Color(0.86f, 0.83f, 0.79f) }, { Form.Bush, new Color(0.9f, 0.88f, 0.84f) } };
            var leafTex = new Dictionary<Form, Texture2D> { { Form.Broadleaf, beechLeaf }, { Form.Pine, conLeaf }, { Form.Spruce, conLeaf } };
            var leafTint = new Dictionary<Form, Color> { { Form.Broadleaf, new Color(0.58f, 0.70f, 0.50f) }, { Form.Pine, new Color(0.98f, 1.04f, 0.80f) }, { Form.Spruce, new Color(0.80f, 0.90f, 0.80f) } };

            var bands = new[]
            {
                // overlapping dithers: the next LOD fades in over the first half of a band, the current one fades out over the
                // second half (one of them is always whole): LOD0 -> LOD1 at 40-48 m, LOD1 -> LOD2 at 88-100 m
                (Vector4.zero, Band(LodBands.NearMid, LodBands.NearEnd)),
                (Band(LodBands.NearStart, LodBands.NearMid), Band(LodBands.FarMid, LodBands.FarEnd)),
                (Band(LodBands.FarStart, LodBands.FarMid), Vector4.zero),
            };
            var logDrop = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/LogDrop.prefab");
            var kinds = new List<TreeField.Kind>(); var triList = new List<int>();
            var species = new Dictionary<Form, (Material[] bark, Material[] leaf)>();
            foreach (var form in new[] { Form.Broadleaf, Form.Pine, Form.Spruce })
            {
                string sp = form == Form.Broadleaf ? "Beech" : form.ToString();
                var bark = new Material[3]; var leaf = new Material[3];
                for (int l = 0; l < 3; l++)
                {
                    bark[l] = Mat("Tree_" + sp + "Bark_L" + l, barkTex[form].d, l == 0 ? barkTex[form].n : null, false, barkTint[form], bands[l].Item1, bands[l].Item2);
                    if (form == Form.Pine || form == Form.Spruce) ShadeBark(bark[l]);
                    leaf[l] = Mat("Tree_" + sp + "Leaves_L" + l, leafTex[form], null, true, leafTint[form], bands[l].Item1, bands[l].Item2);
                    if (l > 0) leaf[l].SetFloat("_Cull", (float)CullMode.Back);     // two-sided leaf cards only on LOD0: half the overdraw of the far crowns
                    if (form != Form.Broadleaf) { leaf[l].SetFloat("_TransStrength", 0.55f); leaf[l].SetFloat("_TintVar", 0.55f); }
                }
                species[form] = (bark, leaf);
            }
            foreach (var s in BigSpecs())
            {
                var mats = species[s.form];
                var lod0 = Save(TreeGenerator.Build(s, 0, "Tree_" + s.name + "_LOD0"));
                var lod1 = Save(TreeGenerator.Build(s, 1, "Tree_" + s.name + "_LOD1"));
                var lod2 = Save(TreeGenerator.Build(s, 2, "Tree_" + s.name + "_LOD2"));
                triList.Add((int)(lod0.triangles.Length / 3)); triList.Add(lod1.triangles.Length / 3); triList.Add(lod2.triangles.Length / 3);
                var go = new GameObject("Tree_" + s.name);
                var model = new GameObject("Model"); model.transform.SetParent(go.transform, false);
                model.AddComponent<MeshFilter>().sharedMesh = lod0;
                var mr = model.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { mats.bark[0], mats.leaf[0] }; mr.shadowCastingMode = ShadowCastingMode.Off;
                // its shadow comes from the LOD1 mesh (~4x fewer triangles in the shadow pass, same crown and trunk shape);
                // TreeField switches it off when the shadow cannot fall inside the view
                var shadow = new GameObject("Shadow"); shadow.transform.SetParent(go.transform, false);
                shadow.AddComponent<MeshFilter>().sharedMesh = lod1;
                var smr = shadow.AddComponent<MeshRenderer>(); smr.sharedMaterials = new[] { mats.bark[1], mats.leaf[1] };
                smr.shadowCastingMode = ShadowCastingMode.ShadowsOnly; smr.receiveShadows = false;
                var cc = go.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 3f, 0); cc.radius = s.baseRadius * 1.15f; cc.height = 6f;
                var rn = go.AddComponent<ResourceNode>(); rn.drop = ItemType.Log; rn.hitsToBreak = 6; rn.dropCount = 4; rn.dropPrefab = logDrop;
                var near = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/TreeNear_" + s.name + ".prefab");
                Object.DestroyImmediate(go);
                kinds.Add(new TreeField.Kind { name = s.name, lod1 = lod1, lod1Materials = new[] { mats.bark[1], mats.leaf[1] }, lod2 = lod2, lod2Materials = new[] { mats.bark[2], mats.leaf[2] }, nearPrefab = near });
            }
            // bushes and saplings: one mesh each, faded out (dither) over the last metres of their 60 m range
            var fade = Band(SmallRange - LodBands.SaplingFade, SmallRange);
            var sapLeaf = new Dictionary<string, Material>
            {
                { "beech", Mat("Tree_SapLeavesBeech", beechLeaf, null, true, leafTint[Form.Broadleaf], Vector4.zero, fade) },
                { "bush", Mat("Tree_SapLeavesBush", bushLeaf, null, true, new Color(0.68f, 0.80f, 0.58f), Vector4.zero, fade) },
                { "conifer", Mat("Tree_SapLeavesConifer", conLeaf, null, true, leafTint[Form.Spruce], Vector4.zero, fade) },
            };
            sapLeaf["conifer"].SetFloat("_TransStrength", 0.55f);
            var sapBark = new Dictionary<string, Material>
            {
                { "beech", Mat("Tree_SapBarkBeech", barkTex[Form.Broadleaf].d, null, false, barkTint[Form.Broadleaf], Vector4.zero, fade) },
                { "spruce", Mat("Tree_SapBarkSpruce", barkTex[Form.Spruce].d, null, false, barkTint[Form.Spruce], Vector4.zero, fade) },
                { "bush", Mat("Tree_SapBarkBush", barkTex[Form.Bush].d, null, false, barkTint[Form.Bush], Vector4.zero, fade) },
            };
            ShadeBark(sapBark["spruce"]);
            foreach (var s in SmallSpecs())
            {
                var mesh = Save(TreeGenerator.Build(s, 3, "Tree_" + s.name));
                triList.Add(mesh.triangles.Length / 3);
                Material b, l;
                if (s.form == Form.Bush) { b = sapBark["bush"]; l = sapLeaf["bush"]; }
                else if (s.form == Form.Spruce) { b = sapBark["spruce"]; l = sapLeaf["conifer"]; }
                else if (s.name == "SapBeech") { b = sapBark["beech"]; l = sapLeaf["beech"]; }
                else { b = sapBark["bush"]; l = sapLeaf["bush"]; }
                kinds.Add(new TreeField.Kind { name = s.name, lod1 = mesh, lod1Materials = new[] { b, l }, maxDistance = SmallRange });
            }
            tris = triList.ToArray();
            return kinds.ToArray();
        }

        /// <summary>The pre-3B pines and saplings (procedural needle and sapling textures): no longer referenced.</summary>
        static void RemoveOldTrees()
        {
            var paths = new List<string> { "Assets/Art/Generated/PineNeedles.png", "Assets/Art/Generated/SaplingAtlas.png" };
            for (int v = 0; v < 3; v++)
            {
                paths.Add("Assets/Prefabs/PineNear" + v + ".prefab");
                for (int l = 0; l < 3; l++) { paths.Add("Assets/Art/Generated/Pine" + v + "_LOD" + l + ".asset"); paths.Add(Mats + "/PineBark_L" + l + ".mat"); paths.Add(Mats + "/PineNeedles_L" + l + ".mat"); }
            }
            foreach (var n in new[] { "Cedar", "Maple", "Fig", "Azalea" }) paths.Add("Assets/Art/Generated/Sapling_" + n + ".asset");
            paths.Add(Mats + "/SaplingLeaves.mat"); paths.Add(Mats + "/SaplingBark.mat");
            foreach (var p in paths) if (AssetDatabase.LoadMainAssetAtPath(p) != null) AssetDatabase.DeleteAsset(p);
        }

        // ------------------------------------------------------------------ placement

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static void PlaceTrees(Terrain t, TreeFieldData data)
        {
            var rnd = new System.Random(3303);
            float R() => (float)rnd.NextDouble();
            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>(); var rad = new List<float>();
            const float G = 4f;
            var grid = new Dictionary<long, List<int>>();
            long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }
            bool Clear(float x, float z, float r)
            {
                int gx = Mathf.FloorToInt(x / G), gz = Mathf.FloorToInt(z / G);
                for (int ox = -2; ox <= 2; ox++) for (int oz = -2; oz <= 2; oz++)
                    if (grid.TryGetValue(Key(gx + ox, gz + oz), out var list))
                        foreach (var i in list)
                        {
                            float need = (r + rad[i]) * 0.5f, dx = pos[i].x - x, dz = pos[i].z - z;
                            if (dx * dx + dz * dz < need * need) return false;
                        }
                return true;
            }
            int Nearest(float x, float z, float within)
            {
                int best = -1; float bd = within * within;
                int gx = Mathf.FloorToInt(x / G), gz = Mathf.FloorToInt(z / G);
                for (int ox = -3; ox <= 3; ox++) for (int oz = -3; oz <= 3; oz++)
                    if (grid.TryGetValue(Key(gx + ox, gz + oz), out var list))
                        foreach (var i in list) { if (kind[i] > Spruce1) continue; float dx = pos[i].x - x, dz = pos[i].z - z, d = dx * dx + dz * dz; if (d < bd) { bd = d; best = i; } }
                return best;
            }
            void Add(float x, float z, int k, float s, float r)
            {
                pos.Add(new Vector3(x, IslandTerrain.WorldHeight(t, x, z) - 0.05f, z)); yaw.Add(R() * 360f); scale.Add(s); kind.Add((byte)k); rad.Add(r * s);
                long key = Key(Mathf.FloorToInt(x / G), Mathf.FloorToInt(z / G));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(pos.Count - 1);
            }
            bool Ok(float x, float z, float minH, float maxH, float minNy, float trail)
            {
                if (x < 4 || z < 4 || x > IslandTerrain.Size - 4 || z > IslandTerrain.Size - 4) return false;
                float h = IslandTerrain.WorldHeight(t, x, z);
                if (h < minH || h > maxH || IslandTerrain.NormalY(t, x, z) < minNy) return false;
                if (IslandTerrain.LakeD(x, z) < 1.8f) return false;
                if (IslandTerrain.TrailDistance(x, z, out _, out _, out _) < trail) return false;
                return Vector2.Distance(new Vector2(x, z), IslandTerrain.Spawn) >= 26f;
            }
            // spacing (m between trunks, before scale): beeches need room for their crowns, spruces stand closer
            float Spacing(int k) { return k <= Beech1 ? 7.0f : k <= Pine1 ? 5.4f : k <= Spruce1 ? 4.4f : k <= Bush1 ? 2.2f : 2.6f; }
            int Species(float x, float z, float h, float ny)
            {
                float stand = Mathf.PerlinNoise(x / 90f + 70f, z / 90f + 3f);              // slow noise: stands of one species
                float lowland = 1f - Smooth(30f, 58f, h);
                float wBeech = lowland * (0.9f + 1.8f * Smooth(0.36f, 0.62f, stand)) + (IslandTerrain.LakeD(x, z) < 2.8f ? 0.9f : 0f);   // beech-dominated lowlands (refs)
                float wPine = 0.15f + Smooth(30f, 65f, h) * 1.6f + Mathf.Clamp01((0.97f - ny) * 8f) * 0.7f + 0.5f * (1f - Smooth(0.20f, 0.45f, stand));
                float wSpruce = 0.25f + 0.55f * Mathf.Clamp01(1f - Mathf.Abs(stand - 0.38f) * 3f) + Smooth(18f, 45f, h) * 0.35f;
                float r = R() * (wBeech + wPine + wSpruce);
                if (r < wBeech) return R() < 0.55f ? Beech0 : Beech1;
                if (r < wBeech + wPine) return R() < 0.5f ? Pine0 : Pine1;
                return R() < 0.68f ? Spruce0 : Spruce1;
            }
            float BigScale() { return 0.82f + 0.38f * R(); }

            // a few trees close to the meadow, so the first logs are near
            for (int i = 0, guard = 0; i < 12 && guard < 600; guard++)
            {
                float a = R() * 6.283f, d = 27f + R() * 13f;
                float x = IslandTerrain.Spawn.x + Mathf.Cos(a) * d, z = IslandTerrain.Spawn.y + Mathf.Sin(a) * d;
                if (!Ok(x, z, 5f, 165f, 0.82f, 3.5f)) continue;
                int k = R() < 0.5f ? Beech0 : Spruce0; float s = 0.9f + 0.1f * R();
                if (!Clear(x, z, Spacing(k) * s)) continue;
                Add(x, z, k, s, Spacing(k)); i++;
            }
            // groves: dart throwing over a density = forest mask x grove noise (holes in it are the clearings)
            for (int c = 0; c < 140000; c++)
            {
                float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size;
                float f = IslandTerrain.ForestMask(x, z);
                float grove = Mathf.PerlinNoise(x / 75f + 41f, z / 75f + 13f) * 0.7f + Mathf.PerlinNoise(x / 26f + 7f, z / 26f + 29f) * 0.3f;
                float density = Smooth(0.12f, 0.40f, f) * Mathf.Lerp(0.08f, 1f, Smooth(0.34f, 0.58f, grove));
                if (R() > density) continue;
                if (!Ok(x, z, 5f, 165f, 0.82f, 3.5f)) continue;
                float h = IslandTerrain.WorldHeight(t, x, z), ny = IslandTerrain.NormalY(t, x, z);
                int k = Species(x, z, h, ny); float s = BigScale();
                if (!Clear(x, z, Spacing(k) * s)) continue;
                Add(x, z, k, s, Spacing(k));
            }
            // a scatter of lone pines up the mountain (above the forest mask's reach)
            for (int c = 0; c < 9000; c++)
            {
                float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size;
                if (!Ok(x, z, 45f, 150f, 0.80f, 3.5f)) continue;
                if (R() > 0.35f) continue;
                int k = R() < 0.5f ? Pine0 : Pine1; float s = 0.75f + 0.3f * R();
                if (!Clear(x, z, Spacing(k) * 2.2f * s)) continue;
                Add(x, z, k, s, Spacing(k));
            }
            int big = pos.Count;
            // saplings: in the forest and its gaps, of the species around them
            for (int c = 0, n = 0; c < 60000 && n < 700; c++)
            {
                float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size;
                float f = IslandTerrain.ForestMask(x, z);
                if (R() > 0.55f * Smooth(0.10f, 0.35f, f)) continue;
                if (!Ok(x, z, 4.5f, 150f, 0.84f, 2.5f)) continue;
                int near = Nearest(x, z, 14f);
                bool conifer = near >= 0 ? kind[near] >= Pine0 : R() < 0.5f;
                int k = conifer ? (R() < 0.75f ? SapSpruce : SapBeech) : (R() < 0.5f ? SapBeech : R() < 0.5f ? SapMaple : SapOak);
                float s = 0.75f + 0.5f * R();
                if (!Clear(x, z, Spacing(k) * s)) continue;
                Add(x, z, k, s, Spacing(k)); n++;
            }
            // broadleaf bushes: forest edges, clearings' rims and lake banks
            for (int c = 0, n = 0; c < 60000 && n < 420; c++)
            {
                float x = R() * IslandTerrain.Size, z = R() * IslandTerrain.Size;
                float f = IslandTerrain.ForestMask(x, z);
                float edge = Mathf.Max(Mathf.Clamp01(1f - Mathf.Abs(f - 0.24f) / 0.16f), IslandTerrain.LakeD(x, z) < 2.6f ? 0.8f : 0f);
                if (R() > 0.45f * edge) continue;
                if (!Ok(x, z, 4.0f, 120f, 0.84f, 2.2f)) continue;
                int k = R() < 0.5f ? Bush0 : Bush1; float s = 0.8f + 0.5f * R();
                if (!Clear(x, z, Spacing(k) * s)) continue;
                Add(x, z, k, s, Spacing(k)); n++;
            }
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray();
            Debug.Log("Wilds: placed " + big + " trees and " + (pos.Count - big) + " saplings/bushes");
        }
    }
}
