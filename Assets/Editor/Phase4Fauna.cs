using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Phase 4: the new survivor and the forest animals (sources and licences in Assets/Art/Imported/CREDITS.md).
    ///  - Historical character pipeline replaced by CharacterMovementTestSetup.
    ///  - Previous implementation used Quaternius "Universal Base Characters" male body (Humanoid, 2 bones per vertex, textures at 1024) with a
    ///    hairstyle rigged to the head bone re-bound to the body's skeleton, and 13 clips of the "Universal Animation Library"
    ///    1 and 2 (the in-place files: no root motion, PlayerController moves the body). The clips are extracted to .anim assets
    ///    and the 48 MB library FBX files are removed from Assets afterwards (they stay in ASSETS_DESCARGADOS_REVISION).
    ///    Animator: 1D locomotion blend tree on Speed (thresholds = the speeds the clips were authored at, measured from the
    ///    root-motion versions), jump start/loop/land, and an upper-body layer (Avatar Mask) for chop, punch and pick up.
    ///  - Animals: Quaternius deer, stag, fox and wolf and the OpenGameArt rabbit, Generic rigs.
    ///    Each FBX holds every clip twice (Blender action + NLA copy): the take with the most curves is kept. Their flat material
    ///    colours (the rabbit: its skin texture) are baked into vertex colours and the submeshes merged, so each animal is one
    ///    skinned mesh with one Wilds/VertexColorLit material: one draw call (+ one shadow-caster draw).
    /// </summary>
    public static class Phase4Fauna
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string AnimalSrc = "Assets/Art/Imported/Animals";
        const string AnimalGen = "Assets/Art/Generated/Animals";
        const string Mats = "Assets/Art/Materials";
        const string Prefabs = "Assets/Prefabs";

        class AnimalDef
        {
            public string file, name, texture;
            public float height;                            // m, highest point of the rest pose
            public string idle, eat, walk, run, attack;     // clip (take) names
            public float walkSpeed, runSpeed;
            public bool day, night, predator;
            public int max; public float length, flee;
        }

        static readonly AnimalDef[] Animals =
        {
            new AnimalDef { file = "Deer.fbx", name = "Deer", height = 1.45f, idle = "Idle", eat = "Eating", walk = "Walk", run = "Gallop", attack = "Attack_Kick",
                            walkSpeed = 1.3f, runSpeed = 8.5f, day = true, max = 4, length = 1.6f, flee = 16f },
            new AnimalDef { file = "Stag.fbx", name = "Stag", height = 2.0f, idle = "Idle", eat = "Eating", walk = "Walk", run = "Gallop", attack = "Attack_Headbutt",
                            walkSpeed = 1.3f, runSpeed = 8.5f, day = true, max = 1, length = 1.8f, flee = 16f },
            new AnimalDef { file = "Fox.fbx", name = "Fox", height = 0.55f, idle = "Idle", eat = "Eating", walk = "Walk", run = "Gallop", attack = "Attack",
                            walkSpeed = 1.1f, runSpeed = 6.5f, day = true, night = true, max = 2, length = 0.9f, flee = 14f },
            new AnimalDef { file = "Wolf.fbx", name = "Wolf", height = 0.9f, idle = "Idle", eat = "Eating", walk = "Walk", run = "Gallop", attack = "Attack",
                            walkSpeed = 1.4f, runSpeed = 7.5f, night = true, predator = true, max = 3, length = 1.3f, flee = 12f },
            new AnimalDef { file = "rabbit.fbx", name = "Rabbit", height = 0.32f, idle = "Basic", eat = "Sitting.000", walk = "Running", run = "Running", attack = "Guard",
                            walkSpeed = 1.2f, runSpeed = 4.5f, day = true, night = true, max = 3, length = 0.4f, flee = 7f, texture = "Textures/rabbit-skinn.png" },
        };

        [MenuItem("Wilds/Phase 4 - Survivor and wildlife (keeps heightmap)")]
        public static void Apply()
        {
            ImportSurvivor();
            ExtractSurvivorClips();
            BuildSurvivor();
            BuildAnimals();
            PlaceInScene();
        }

        // ================================================================== survivor

        public static void ImportSurvivor() => CharacterMovementTestSetup.BuildPlayerVisual();
        public static void ExtractSurvivorClips() => Debug.Log("Wilds: using the 28 independent Humanoid clips in Assets/Animations");
        public static GameObject BuildSurvivor() => CharacterMovementTestSetup.BuildPlayerVisual();

        static void Skinned(SkinnedMeshRenderer smr, Material m)
        {
            smr.sharedMaterials = Enumerable.Repeat(m, Mathf.Max(1, smr.sharedMesh.subMeshCount)).ToArray();
            smr.quality = SkinQuality.Bone2;
            smr.updateWhenOffscreen = false;
            smr.skinnedMotionVectors = false;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            smr.receiveShadows = true;
            smr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            smr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        // ================================================================== animals

        public static void BuildAnimals()
        {
            Folder(AnimalGen); Folder(Prefabs);
            var vmat = AssetDatabase.LoadAssetAtPath<Material>(Mats + "/AnimalVertexColor.mat");
            if (vmat == null) { vmat = new Material(Shader.Find("Wilds/VertexColorLit")) { name = "AnimalVertexColor" }; AssetDatabase.CreateAsset(vmat, Mats + "/AnimalVertexColor.mat"); }
            vmat.enableInstancing = false;
            foreach (var d in Animals) BuildAnimal(d, vmat);
            AssetDatabase.SaveAssets();
        }

        static void BuildAnimal(AnimalDef d, Material vmat)
        {
            string fbx = AnimalSrc + "/" + d.file;
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);

            // ---- pass 1: full hierarchy, every take. The FBX are in centimetres with the 0.01 on the armature: the size can
            // only be measured with real bone transforms, and the parts are merged against the named bones.
            Common(mi);
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;   // read for their colours only
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.optimizeGameObjects = false;
            mi.importAnimation = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            mi.clipAnimations = new ModelImporterClipAnimation[0];
            mi.SaveAndReimport();

            // each clip exists twice ("Walk" and "AnimalArmature|Walk"): keep the take with the most animated curves
            var curves = new Dictionary<string, int>();
            foreach (var c in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>())
                if (!c.name.StartsWith("__preview__")) curves[c.name] = AnimationUtility.GetCurveBindings(c).Length;
            var keep = new List<ModelImporterClipAnimation>();
            foreach (var w in new[] { d.idle, d.eat, d.walk, d.run, d.attack }.Distinct())
            {
                var takes = mi.defaultClipAnimations.Where(c => Base(c.name) == w).ToArray();
                if (takes.Length == 0) throw new Exception($"Wilds: {d.name}: clip {w} not found");
                var best = takes.OrderByDescending(c => curves.TryGetValue(c.name, out var n) ? n : 0).ThenByDescending(c => c.name.Contains("|")).First();
                best.name = w;
                best.loopTime = w != d.attack;
                best.lockRootRotation = best.lockRootHeightY = best.lockRootPositionXZ = true;
                best.keepOriginalOrientation = best.keepOriginalPositionY = best.keepOriginalPositionXZ = true;
                keep.Add(best);
            }

            var probe = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            var smrs = probe.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh.triangles.Length).ToList();
            var main = smrs[0];
            string mainName = main.sharedMesh.name;
            // the rabbit: its second mesh is a fur shell of alpha cards - dropped; the Quaternius parts (antlers) are merged
            var parts = d.texture != null ? new List<SkinnedMeshRenderer> { main } : smrs;
            Texture2D tex = null;
            if (d.texture != null)
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                tex.LoadImage(File.ReadAllBytes(AnimalSrc + "/" + d.texture));
            }
            // rigid parts (the stag's antlers): MeshRenderers parented to a bone
            var rigid = d.texture != null ? new List<MeshFilter>() : probe.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToList();
            var mesh = MergeColoured(main, parts, rigid, tex, AnimalGen + "/" + d.name + ".mesh.asset");
            foreach (var f in rigid) { var mr = f.GetComponent<MeshRenderer>(); if (mr != null) mr.enabled = false; }
            if (tex != null) Object.DestroyImmediate(tex);
            main.sharedMesh = mesh;
            foreach (var r in parts) if (r != main) r.enabled = false;
            // rest pose relative to the renderer, without its transform scale: the FBX node and the armature both carry x100
            // and BakeMesh(useScale: true) applies it twice (measured: a deer of 4 cm)
            var rest = new Mesh(); main.BakeMesh(rest, false);
            var w2 = Matrix4x4.TRS(main.transform.position, main.transform.rotation, Vector3.one);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var v in rest.vertices) { float y = w2.MultiplyPoint3x4(v).y; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
            Object.DestroyImmediate(rest);
            Object.DestroyImmediate(probe);
            float h = hi - lo, k = d.height / Mathf.Max(0.001f, h);

            // ---- pass 2: only the chosen clips. The bone GameObjects stay (no Optimize Game Objects): the merged mesh is bound
            // by the bone order of this hierarchy, which an optimized import reorders; ~50 bones x 5 animals is cheap.
            mi.optimizeGameObjects = false;
            mi.clipAnimations = keep.ToArray();
            mi.SaveAndReimport();
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);

            var root = new GameObject(d.name);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            // the models look towards -Z and WildlifeField moves the root towards +Z: the half turn is on a node of its own,
            // because the Animator is on the model and its clips may write the model's own transform
            var visual = new GameObject(VisualNode); visual.transform.SetParent(root.transform, false); visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            model.transform.SetParent(visual.transform, false);
            SkinnedMeshRenderer body = null;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.sharedMesh != null && r.sharedMesh.name == mainName && body == null) body = r; else Object.DestroyImmediate(r.gameObject);
            foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
                if (f.gameObject != model) { Object.DestroyImmediate(f.GetComponent<MeshRenderer>()); Object.DestroyImmediate(f); }   // merged into the skinned mesh
            body.sharedMesh = mesh;                                  // same bind poses and bone order as the imported main mesh
            Skinned(body, vmat);
            // culling box in the root bone's space from the bind pose (the imported one is 100x too big: the Animator would
            // never stop animating), padded for the strides and the head going up and down
            int ri = Array.IndexOf(body.bones, body.rootBone);
            if (ri >= 0)
            {
                var bpr = mesh.bindposes[ri]; var mb = mesh.bounds; var lb = new Bounds(bpr.MultiplyPoint3x4(mb.center), Vector3.zero);
                for (int c = 0; c < 8; c++)
                    lb.Encapsulate(bpr.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1))));
                lb.Expand(lb.size.magnitude * 0.35f);
                body.localBounds = lb;
            }
            model.transform.localScale = model.transform.localScale * k;
            model.transform.localPosition = new Vector3(0f, -lo * k, 0f);

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = AnimalController(d, clips);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;      // nothing animates out of view
            animator.keepAnimatorStateOnDisable = false;

            PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "/Animal_" + d.name + ".prefab");
            Object.DestroyImmediate(root);
            Debug.Log($"Wilds: {d.name}: {parts.Count} skinned + {rigid.Count} rigid part(s) -> {mesh.triangles.Length / 3} tris, {mesh.vertexCount} verts, clips " +
                      string.Join(", ", keep.Select(c => c.name + "<-" + c.takeName)) + $", rest height {h:F2} x{k:F3}");
        }

        /// <summary>One mesh, one submesh: the parts (in the main mesh's bind space, bone indices remapped to the main
        /// renderer's bones by name), each vertex coloured by its material (sRGB to linear: the project renders in linear) times
        /// the texture at its UV when one is given. UVs and tangents are dropped (Wilds/VertexColorLit needs neither).</summary>
        static Mesh MergeColoured(SkinnedMeshRenderer main, List<SkinnedMeshRenderer> parts, List<MeshFilter> rigid, Texture2D tex, string path)
        {
            var index = new Dictionary<string, int>();
            for (int i = 0; i < main.bones.Length; i++) if (main.bones[i] != null && !index.ContainsKey(main.bones[i].name)) index.Add(main.bones[i].name, i);
            var bp = main.sharedMesh.bindposes;
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>(); var bw = new List<BoneWeight>(); var tris = new List<int>();
            foreach (var part in parts)
            {
                var m = part.sharedMesh;
                var map = part.bones.Select(b => b != null && index.TryGetValue(b.name, out var j) ? j : -1).ToArray();
                Matrix4x4 toMain = Matrix4x4.identity;
                if (part != main)
                {
                    int shared = Array.FindIndex(map, j => j >= 0);
                    if (shared < 0) throw new Exception("Wilds: " + m.name + " shares no bone with " + main.sharedMesh.name);
                    toMain = bp[map[shared]].inverse * m.bindposes[shared];
                }
                int start = pos.Count;
                var v = m.vertices; var n = m.normals; var uv = m.uv; var w = m.boneWeights;
                var cols = new Color[v.Length];
                var mats = part.sharedMaterials;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    Color c = s < mats.Length && mats[s] != null ? mats[s].color : Color.white;
                    var idx = m.GetIndices(s);
                    foreach (int i in idx)
                    {
                        var cc = c;
                        if (tex != null && uv != null && uv.Length == v.Length) cc *= tex.GetPixelBilinear(uv[i].x, uv[i].y);
                        cols[i] = cc.linear;
                    }
                    foreach (int i in idx) tris.Add(start + i);
                }
                for (int i = 0; i < v.Length; i++)
                {
                    pos.Add(toMain.MultiplyPoint3x4(v[i]));
                    nrm.Add(toMain.MultiplyVector(n[i]).normalized);
                    col.Add(cols[i]);
                    var b = w[i];
                    b.boneIndex0 = Remap(map, b.boneIndex0, b.weight0); b.boneIndex1 = Remap(map, b.boneIndex1, b.weight1);
                    b.boneIndex2 = Remap(map, b.boneIndex2, b.weight2); b.boneIndex3 = Remap(map, b.boneIndex3, b.weight3);
                    bw.Add(b);
                }
            }
            foreach (var f in rigid)
            {
                // fully weighted to the nearest ancestor bone of the main skeleton; into the main mesh's bind space through
                // that bone (the probe stands in its rest pose)
                var bone = f.transform.parent; int j = -1;
                while (bone != null && !index.TryGetValue(bone.name, out j)) bone = bone.parent;
                if (bone == null) throw new Exception("Wilds: rigid part " + f.name + " hangs from no bone of " + main.sharedMesh.name);
                var toMain = bp[j].inverse * bone.worldToLocalMatrix * f.transform.localToWorldMatrix;
                var m = f.sharedMesh; var mats = f.GetComponent<MeshRenderer>().sharedMaterials;
                int start = pos.Count;
                var v = m.vertices; var n = m.normals;
                var cols = new Color[v.Length];
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    Color c = s < mats.Length && mats[s] != null ? mats[s].color : Color.white;
                    var idx = m.GetIndices(s);
                    foreach (int i in idx) { cols[i] = c.linear; tris.Add(start + i); }
                }
                for (int i = 0; i < v.Length; i++)
                {
                    pos.Add(toMain.MultiplyPoint3x4(v[i])); nrm.Add(toMain.MultiplyVector(n[i]).normalized); col.Add(cols[i]);
                    bw.Add(new BoneWeight { boneIndex0 = j, weight0 = 1f });
                }
            }
            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(path)) };
            if (pos.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(pos); mesh.SetNormals(nrm); mesh.SetColors(col);
            mesh.boneWeights = bw.ToArray();
            mesh.bindposes = bp;
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static int Remap(int[] map, int i, float weight)
        {
            if (weight <= 0f) return 0;
            if (i < 0 || i >= map.Length || map[i] < 0) throw new Exception("Wilds: a weighted bone is missing from the main skeleton");
            return map[i];
        }

        static string Base(string take) => take.Contains("|") ? take.Substring(take.LastIndexOf('|') + 1) : take;

        static AnimatorController AnimalController(AnimalDef d, Dictionary<string, AnimationClip> clips)
        {
            string path = AnimalGen + "/" + d.name + ".controller";
            AssetDatabase.DeleteAsset(path);
            var c = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = c.layers[0].stateMachine;
            // states only: WildlifeField cross-fades between them by name
            foreach (var (state, clip) in new[] { ("Idle", d.idle), ("Eat", d.eat), ("Walk", d.walk), ("Run", d.run), ("Attack", d.attack) })
            {
                var st = sm.AddState(state);
                st.motion = clips[clip];
                if (state == "Idle") sm.defaultState = st;
            }
            return c;
        }

        // ================================================================== scene

        public const string VisualNode = "Visual";

        /// <summary>The species of WildlifeField with the prefabs built here.</summary>
        public static Wilds.WildlifeField.Species[] SpeciesTable() => Animals.Select(d => new Wilds.WildlifeField.Species
        {
            name = d.name, prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/Animal_" + d.name + ".prefab"),
            walkSpeed = d.walkSpeed, runSpeed = d.runSpeed, walkClipSpeed = d.walkSpeed, runClipSpeed = d.runSpeed,
            day = d.day, night = d.night, predator = d.predator, maxAlive = d.max, bodyLength = d.length, fleeDistance = d.flee,
        }).ToArray();

        public static void PlaceInScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var terrain = Object.FindFirstObjectByType<Terrain>();
            string before = Phase3A.HeightHash(terrain.terrainData);

            var pc = Object.FindFirstObjectByType<Wilds.PlayerController>();
            var animr = pc.GetComponent<Wilds.AvatarAnimator>();
            var old = new List<GameObject>();
            foreach (Transform ch in pc.transform)
                if (ch.GetComponentInChildren<Animation>(true) != null || ch.name == "Survivor" || ch.name == "SurvivorHuman" || ch.name == "Survivalist") old.Add(ch.gameObject);
            foreach (var o in old) Object.DestroyImmediate(o);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterMovementTestSetup.VisualPrefab);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, pc.transform);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
            animr.animator = inst.GetComponentInChildren<Animator>();
            EditorUtility.SetDirty(animr);

            var wf = Object.FindFirstObjectByType<Wilds.WildlifeField>();
            if (wf == null) wf = new GameObject("Wildlife").AddComponent<Wilds.WildlifeField>();
            wf.species = SpeciesTable();
            wf.player = pc.transform;
            wf.viewCamera = Camera.main;
            wf.trees = Object.FindFirstObjectByType<Wilds.TreeField>();
            wf.timeOfDay = Object.FindFirstObjectByType<Wilds.TimeOfDay>();
            EditorUtility.SetDirty(wf);

            string after = Phase3A.HeightHash(terrain.terrainData);
            if (after != before) throw new Exception("Wilds: heightmap changed!");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"Wilds: Phase 4 placed (removed {old.Count} old avatar object(s)); heightmap {after}");
        }

        // ================================================================== helpers

        static void Common(ModelImporter mi)
        {
            mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = true;
            mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false; mi.importVisibility = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.meshCompression = ModelImporterMeshCompression.Medium;
            mi.skinWeights = ModelImporterSkinWeights.Custom; mi.maxBonesPerVertex = 2; mi.minBoneWeight = 0.01f;
        }

        static void Model(string path, ModelImporterAnimationType type, Avatar copyFrom, bool anims, bool optimize, bool readable)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            Common(mi);
            mi.isReadable = readable;
            mi.animationType = type;
            if (copyFrom != null) { mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; mi.sourceAvatar = copyFrom; }
            else mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.optimizeGameObjects = optimize;
            mi.importAnimation = anims;
            mi.SaveAndReimport();
        }

        static void Tex(string path, bool normal, int max, bool alphaCut = false)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.maxTextureSize = max;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.mipmapEnabled = true;
            ti.alphaIsTransparency = alphaCut;
            var a = ti.GetPlatformTextureSettings("Android");
            a.overridden = true; a.maxTextureSize = max; a.textureCompression = TextureImporterCompression.Compressed; a.format = TextureImporterFormat.Automatic;
            ti.SetPlatformTextureSettings(a);
            ti.SaveAndReimport();
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
