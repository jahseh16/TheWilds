using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>Rescues two Conifers [BOTD] pines (Small, Medium) as light Island 2 tree prefabs: ONE material (bark + leaves share a 512 atlas,
    /// bark is a flat brown strip), "Wilds/Vegetation" shader, 2 LODs each, ASTC 6x6 on Android. Meshes are copied out of Assets/Forst so that
    /// folder can be deleted. Only adds Paint Trees prototypes - nothing is planted.</summary>
    public static class Island2Conifers
    {
        const string Src = "Assets/Forst/Conifers [BOTD]/Sources/";
        const string Out = "Assets/Prefabs/Island2/Conifers";
        const string TexDir = "Assets/Art/Generated/Island2/Conifers";
        const int Atlas = 512, Leaf = 448;   // leaves fill 448x448 (bottom-left starts at y = 64); the bottom 64 rows are the opaque bark strip

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            Folder(Path.GetDirectoryName(path).Replace('\\', '/')); AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }

        static Texture2D MakeAtlas(StringBuilder log)
        {
            string lp = Src + "Textures/BODT Conifer  Branches [Albedo] [Alpha].tif";
            var imp = (TextureImporter)AssetImporter.GetAtPath(lp);
            bool wasReadable = imp.isReadable; imp.isReadable = true; imp.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<Texture2D>(lp);
            var px = src.GetPixels32(); int sw = src.width, sh = src.height;
            imp.isReadable = wasReadable; imp.SaveAndReimport();

            var dst = new Color32[Atlas * Atlas];
            var bark = new Color32(70, 50, 34, 255);
            for (int y = 0; y < 64; y++) for (int x = 0; x < Atlas; x++) dst[y * Atlas + x] = bark;
            float k = (float)sw / Leaf; const int ss = 4;
            for (int y = 0; y < Leaf; y++)
                for (int x = 0; x < Leaf; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = 0; j < ss; j++)
                        for (int i = 0; i < ss; i++)
                        {
                            int sx = Mathf.Min(sw - 1, (int)((x + (i + 0.5f) / ss) * k)), sy = Mathf.Min(sh - 1, (int)((y + (j + 0.5f) / ss) * k));
                            var c = px[sy * sw + sx]; float ca = c.a / 255f; r += c.r * ca; g += c.g * ca; b += c.b * ca; a += ca;
                        }
                    var o = new Color32(0, 0, 0, 0);
                    if (a > 0.0001f) o = new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)Mathf.Clamp(a / (ss * ss) * 255f, 0, 255));
                    dst[(y + 64) * Atlas + x] = o;
                }
            var tex = new Texture2D(Atlas, Atlas, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(dst); tex.Apply();
            Folder(TexDir);
            string path = TexDir + "/I2_Conifer_Atlas.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 512;
            var a2 = ti.GetPlatformTextureSettings("Android"); a2.overridden = true; a2.maxTextureSize = 512; a2.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(a2);
            ti.SaveAndReimport();
            log.AppendLine("atlas " + path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Mesh Merge(Mesh s, string name)
        {
            var v = s.vertices; var n = s.normals; var uv = new List<Vector2>(); s.GetUVs(0, uv);
            var cols = new Color[v.Length]; var uvs = new Vector2[v.Length]; var tri = new List<int>();
            float h = Mathf.Max(0.01f, s.bounds.max.y);
            for (int sm = 0; sm < s.subMeshCount; sm++)
            {
                var idx = s.GetIndices(sm); tri.AddRange(idx);
                bool leaves = sm == 1;
                foreach (int i in idx)
                    uvs[i] = leaves ? new Vector2(uv[i].x * Leaf / Atlas, 64f / Atlas + uv[i].y * Leaf / Atlas) : new Vector2(0.5f, 32f / Atlas);
            }
            for (int i = 0; i < v.Length; i++)
            {
                float t = Mathf.Clamp01(v[i].y / h);
                cols[i] = new Color(0.55f + 0.45f * t, 0.5f, 0f, Mathf.SmoothStep(0.1f, 1f, t) * 0.8f);   // r = AO (darker low and inside), a = wind sway
            }
            var m = new Mesh { name = name };
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = v; m.normals = n; m.uv = uvs; m.colors = cols; m.triangles = tri.ToArray();
            m.RecalculateBounds(); m.Optimize();
            Folder(Out + "/Meshes");
            string p = Out + "/Meshes/" + name + ".asset";
            AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(m, p);
            return m;
        }

        static StringBuilder log;
        public static string Build()
        {
            log = new StringBuilder("Conifers:\n");
            Folder(Out);
            var atlas = MakeAtlas(log);
            var leafMat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("Island2_PineLeaves_L1 t:Material")[0]));
            string mp = Out + "/I2_Conifer.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (mat == null) { mat = new Material(leafMat); AssetDatabase.CreateAsset(mat, mp); }
            mat.shader = leafMat.shader; mat.CopyPropertiesFromMaterial(leafMat); mat.shaderKeywords = leafMat.shaderKeywords;
            mat.SetTexture("_BaseMap", atlas); mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_TintVar", 0f); mat.SetFloat("_TransStrength", 0f);
            mat.SetFloat("_UseNormalMap", 0f); mat.DisableKeyword("_NORMALMAP"); mat.SetFloat("_Wind", 0.1f);
            EditorUtility.SetDirty(mat);

            var pine = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Island2/TreesReady/I2_Tree_Pine0.prefab");
            var made = new List<GameObject>();
            foreach (var spec in new[] { ("Small", 0.30f, 6f), ("Medium", 0.45f, 12f) })
            {
                var m0 = Merge(AssetDatabase.LoadAssetAtPath<Mesh>(Src + "Conifer " + spec.Item1 + "/SM Conifer " + spec.Item1 + " LOD0.asset"), "I2_Conifer_" + spec.Item1 + "_LOD0");
                var m1 = Merge(AssetDatabase.LoadAssetAtPath<Mesh>(Src + "Conifer " + spec.Item1 + "/SM Conifer " + spec.Item1 + " LOD1.asset"), "I2_Conifer_" + spec.Item1 + "_LOD1");
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(pine);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "I2_Conifer_" + spec.Item1;
                var c0 = inst.transform.Find("LOD0"); var c1 = inst.transform.Find("LOD1");
                c0.GetComponent<MeshFilter>().sharedMesh = m0; c0.GetComponent<MeshRenderer>().sharedMaterials = new[] { mat };
                c1.GetComponent<MeshFilter>().sharedMesh = m1; c1.GetComponent<MeshRenderer>().sharedMaterials = new[] { mat };
                var cap = inst.GetComponent<CapsuleCollider>(); cap.radius = spec.Item2; cap.height = spec.Item3; cap.center = new Vector3(0, spec.Item3 * 0.5f, 0);
                var lg = inst.GetComponent<LODGroup>(); var lods = lg.GetLODs();
                lods[0].screenRelativeTransitionHeight = 0.12f; lods[1].screenRelativeTransitionHeight = 0.012f; lg.SetLODs(lods); lg.RecalculateBounds();
                string pp = Out + "/I2_Conifer_" + spec.Item1 + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(inst, pp); Object.DestroyImmediate(inst);
                made.Add(prefab);
                log.AppendLine($"  {pp}: LOD0 {m0.triangles.Length / 3} tris, LOD1 {m1.triangles.Length / 3} tris, 1 material");
            }
            // Paint Trees palette (nothing planted)
            var t = GameObject.Find("Island2_Terrain").GetComponent<Terrain>(); var td = t.terrainData;
            var protos = new List<TreePrototype>(td.treePrototypes);
            foreach (var pf in made) { bool has = false; foreach (var p in protos) if (p.prefab == pf) has = true; if (!has) protos.Add(new TreePrototype { prefab = pf }); }
            td.treePrototypes = protos.ToArray(); EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();
            log.AppendLine("  palette now " + td.treePrototypes.Length + " tree prototypes, planted " + td.treeInstanceCount);
            return log.ToString();
        }
    }
}
