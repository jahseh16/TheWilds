using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Bakes the far trees of Island as impostors: each kind's LOD0 (the detailed tree) seen from the side into one atlas of
    /// colour and one of normals, plus a 2-triangle quad and a material per kind, all in Resources/Impostors. The normals let
    /// the sun and the sky light each crown at run time. The scene is not touched. The first set (Imp_*, baked from the LOD2
    /// crown masses, without normals) stays beside it for PerfProbe "impold".
    /// </summary>
    public static class TreeImpostors
    {
        static readonly string[] Names = { "Beech0", "Beech1", "Pine0", "Pine1", "Spruce0", "Spruce1" };
        const string Out = "Assets/Resources/Impostors", Atlas = Out + "/ImpostorAtlasLit.png", NormalAtlas = Out + "/ImpostorAtlasLit_N.png";
        const int SourceLod = 0;
        const float BackShade = 0.45f;                        // how dark the far side of a crown gets (seen through its gaps)
        const int Size = 1024, CellW = 256, CellH = 512, Pad = 6, Super = 4;

        [MenuItem("Wilds/Impostores de los árboles lejanos (Island)")]
        public static void Bake()
        {
            Directory.CreateDirectory(Out);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/ImpostorBake.shader");
            var pixels = new Color32[Size * Size]; var normals = new Color32[Size * Size];
            var quads = new Rect[Names.Length];
            for (int i = 0; i < Names.Length; i++)
            {
                var mesh = Load<Mesh>($"Assets/Art/Generated/Trees/Tree_{Names[i]}_LOD{SourceLod}.asset");
                var mats = Materials(Names[i], SourceLod);
                // the quad covers the tree plus a margin of Pad texels, so mips never bleed into the next cell
                var b = mesh.bounds;
                float half = Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), lo = b.min.y, hi = b.max.y;
                half *= CellW / (float)(CellW - 2 * Pad);
                float margin = (hi - lo) * Pad / (CellH - 2 * Pad);
                lo -= margin; hi += margin;
                quads[i] = Rect.MinMaxRect(-half, lo, half, hi);
                Blit(Render(mesh, mats, shader, quads[i], b, 0), pixels, (i % 4) * CellW, (i / 4) * CellH);
                Blit(Render(mesh, mats, shader, quads[i], b, 1), normals, (i % 4) * CellW, (i / 4) * CellH);
            }
            Dilate(pixels, 24); Dilate(normals, 24);
            WriteAtlas(pixels, Atlas, false); WriteAtlas(normals, NormalAtlas, true);
            var atlas = Load<Texture2D>(Atlas); var normalAtlas = Load<Texture2D>(NormalAtlas);
            for (int i = 0; i < Names.Length; i++)
            {
                SaveMesh(Names[i], quads[i], new Rect((i % 4) * CellW / (float)Size, (i / 4) * CellH / (float)Size, CellW / (float)Size, CellH / (float)Size));
                SaveMaterial(Names[i], atlas, normalAtlas);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Wilds: impostors baked into " + Out);
        }

        static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) throw new FileNotFoundException("Wilds impostors: missing " + path);
            return a;
        }

        static Material[] Materials(string name, int lod)
        {
            string species = name.TrimEnd('0', '1');
            return new[] { Load<Material>($"Assets/Art/Materials/Tree_{species}Bark_L{lod}.mat"), Load<Material>($"Assets/Art/Materials/Tree_{species}Leaves_L{lod}.mat") };
        }

        /// <summary>The tree from the side, supersampled; alpha = covered or not. Pass 0 = unlit colour, 1 = normals.</summary>
        static Color32[] Render(Mesh mesh, Material[] mats, Shader shader, Rect r, Bounds b, int pass)
        {
            var rt = new RenderTexture(CellW * Super, CellH * Super, 24, RenderTextureFormat.ARGB32, pass == 0 ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            var cmd = new CommandBuffer();
            cmd.SetRenderTarget(rt);
            cmd.ClearRenderTarget(true, true, Color.clear);
            float depth = b.size.z + 4f;
            var eye = new Vector3(0f, 0f, b.min.z - 2f);
            var view = Matrix4x4.TRS(eye, Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
            cmd.SetViewProjectionMatrices(view, Matrix4x4.Ortho(r.xMin, r.xMax, r.yMin, r.yMax, 0.1f, depth));
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                var src = mats[s];
                var m = new Material(shader);
                m.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
                m.SetColor("_BaseColor", src.GetColor("_BaseColor"));
                foreach (var f in new[] { "_Cutoff", "_AOStrength", "_TintVar", "_SunScale", "_FlipBackNormals" }) m.SetFloat(f, src.GetFloat(f));
                m.SetColor("_TintDark", src.GetColor("_TintDark"));
                m.SetColor("_TintLight", src.GetColor("_TintLight"));
                m.SetFloat("_Cull", src.GetFloat("_Cull"));      // the same faces as the tree it replaces: same density
                m.SetVector("_Depth", new Vector4(b.min.z, 1f / Mathf.Max(0.1f, b.size.z), src.GetFloat("_Cutoff") > 0.001f ? BackShade : 0f, 0f));
                cmd.DrawMesh(mesh, Matrix4x4.identity, m, s, pass);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = null;
            var big = tex.GetPixels32();
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt); cmd.Release();
            return big;
        }

        /// <summary>Box filter into the atlas cell: colour = mean of the covered samples, alpha = how many are covered.</summary>
        static void Blit(Color32[] big, Color32[] atlas, int x0, int y0)
        {
            int bw = CellW * Super;
            for (int y = 0; y < CellH; y++)
                for (int x = 0; x < CellW; x++)
                {
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int j = 0; j < Super; j++)
                        for (int i = 0; i < Super; i++)
                        {
                            var c = big[(y * Super + j) * bw + x * Super + i];
                            if (c.a < 128) continue;
                            r += c.r; g += c.g; b += c.b; n++;
                        }
                    if (n > 0) atlas[(y0 + y) * Size + x0 + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(255 * n / (Super * Super)));
                }
        }

        /// <summary>Spreads the leaf colour into the empty texels, so small mips do not blend the silhouette towards black.</summary>
        static void Dilate(Color32[] p, int passes)
        {
            var filled = new bool[p.Length];
            for (int i = 0; i < p.Length; i++) filled[i] = p[i].a > 0;
            var next = new bool[p.Length];
            for (int pass = 0; pass < passes; pass++)
            {
                filled.CopyTo(next, 0);
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        int i = y * Size + x;
                        if (filled[i]) continue;
                        int r = 0, g = 0, b = 0, n = 0;
                        void Take(int j) { if (!filled[j]) return; r += p[j].r; g += p[j].g; b += p[j].b; n++; }
                        if (x > 0) Take(i - 1);
                        if (x < Size - 1) Take(i + 1);
                        if (y > 0) Take(i - Size);
                        if (y < Size - 1) Take(i + Size);
                        if (n == 0) continue;
                        p[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 0);
                        next[i] = true;
                    }
                next.CopyTo(filled, 0);
            }
        }

        static void WriteAtlas(Color32[] pixels, string file, bool normal)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(file);
            var ti = (TextureImporter)AssetImporter.GetAtPath(file);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;                   // the colour is already spread (Dilate)
            ti.mipmapEnabled = true;
            ti.mipMapsPreserveCoverage = !normal;                // the silhouette does not thin out far away
            ti.alphaTestReferenceValue = 0.4f;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.anisoLevel = 1;
            ti.maxTextureSize = Size;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = Size; android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        static void SaveMesh(string name, Rect r, Rect uv)
        {
            // normals in the quad's own frame (x = right, y = up, z = towards the camera): a rounded crown under the light
            var mesh = new Mesh { name = "ImpLit_" + name };
            mesh.vertices = new[] { new Vector3(r.xMin, r.yMin), new Vector3(r.xMax, r.yMin), new Vector3(r.xMin, r.yMax), new Vector3(r.xMax, r.yMax) };
            mesh.uv = new[] { new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMin, uv.yMax), new Vector2(uv.xMax, uv.yMax) };
            mesh.normals = new[] { new Vector3(-0.65f, 0.35f, 0.65f).normalized, new Vector3(0.65f, 0.35f, 0.65f).normalized,
                                   new Vector3(-0.5f, 0.75f, 0.45f).normalized, new Vector3(0.5f, 0.75f, 0.45f).normalized };
            var c = new Color32(255, 128, 0, 0);
            mesh.colors32 = new[] { c, c, c, c };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            string path = $"{Out}/ImpLit_{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return; }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
        }

        static void SaveMaterial(string name, Texture atlas, Texture normalAtlas)
        {
            var leaf = Materials(name, 2)[1];
            string path = $"{Out}/ImpLitMat_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(leaf.shader); AssetDatabase.CreateAsset(m, path); }
            m.CopyPropertiesFromMaterial(leaf);               // same light, translucency and LOD dither as the LOD2 it replaces
            m.SetTexture("_BaseMap", atlas);
            m.SetTexture("_BumpMap", normalAtlas); m.SetFloat("_BumpScale", 1f);
            m.SetFloat("_UseNormalMap", 1f); m.EnableKeyword("_NORMALMAP");
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Cutoff", 0.4f);                       // a little fuller: one view is thinner than crossed cards
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetFloat("_Wind", 0f);
            m.SetFloat("_FlipBackNormals", 0f);
            m.SetFloat("_AOStrength", 0f);                    // baked into the atlas
            m.SetFloat("_TintVar", 0.45f);                     // on top of the baked one: a different green per tree
            m.SetFloat("_Billboard", 1f);
            m.EnableKeyword("_WILDS_BILLBOARD");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Check picture (opens an empty scene, nothing is saved): every kind's real LOD1 (left) beside its impostor (right), same light, empty scene.</summary>
        public static void Preview(string file)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.55f);
            const float step = 14f;
            for (int i = 0; i < Names.Length; i++)
            {
                float x = (i - (Names.Length - 1) * 0.5f) * step * 2f;
                Place(Load<Mesh>($"Assets/Art/Generated/Trees/Tree_{Names[i]}_LOD1.asset"), Materials(Names[i], 1), x - step * 0.5f);
                Place(Load<Mesh>($"{Out}/ImpLit_{Names[i]}.asset"), new[] { Load<Material>($"{Out}/ImpLitMat_{Names[i]}.mat") }, x + step * 0.5f);
            }
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.72f, 0.86f);
            cam.transform.position = new Vector3(0f, 12f, -400f);
            cam.fieldOfView = 6.5f; cam.farClipPlane = 900f;
            var rt = new RenderTexture(2400, 420, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            RenderPipeline.SubmitRenderRequest(cam, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Debug.Log("Wilds: impostor preview " + file);
        }

        static void Place(Mesh mesh, Material[] mats, float x)
        {
            var go = new GameObject(mesh.name);
            go.transform.position = new Vector3(x, 0f, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var copies = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                copies[i] = new Material(mats[i]);
                copies[i].SetVector("_LodIn", Vector4.zero); copies[i].SetVector("_LodOut", Vector4.zero);
                copies[i].SetFloat("_Wind", 0f);
            }
            go.AddComponent<MeshRenderer>().sharedMaterials = copies;
        }
    }
}
