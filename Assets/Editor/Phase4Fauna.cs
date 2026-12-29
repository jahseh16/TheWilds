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
    ///  - Survivor: Quaternius "Universal Base Characters" male body (Humanoid, 2 bones per vertex, textures at 1024) with a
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
        const string CharSrc = "Assets/Art/Imported/Characters/Survivor";
        const string UalSrc = "Assets/Art/Imported/Characters/_UALSource";
        const string CharGen = "Assets/Art/Generated/Characters";
        const string ClipDir = CharGen + "/SurvivorClips";
        const string AnimalSrc = "Assets/Art/Imported/Animals";
        const string AnimalGen = "Assets/Art/Generated/Animals";
        const string Mats = "Assets/Art/Materials";
        const string Prefabs = "Assets/Prefabs";
        const string BodyFbx = CharSrc + "/Superhero_Male_FullBody.fbx";
        const string HairFbx = CharSrc + "/Hair_SimpleParted.fbx";
        const float SurvivorHeight = 1.75f;                 // CameraRig's eye height (1.62 m) was set for a 1.75 m survivor

        public static readonly string[] SurvivorClips =
        {
            "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Sprint_Loop", "Jump_Start", "Jump_Loop", "Jump_Land",
            "TreeChopping_Loop", "Punch_Jab", "Walk_Carry_Loop", "Farm_Harvest", "Swim_Idle_Loop", "Swim_Fwd_Loop",
        };
        // ground speed each clip was authored at (m/s): root displacement / length in UAL*_Standard_RM.glb
        const float WalkClip = 0.97f, JogClip = 5.36f, SprintClip = 8.25f, CarryClip = 0.65f, SwimClip = 2.18f;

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

        public static void ImportSurvivor()
        {
            Tex(CharSrc + "/Textures/T_Superhero_Male_Dark.png", false, 1024);
            Tex(CharSrc + "/Textures/T_Superhero_Male_Normal.png", true, 1024);
            Tex(CharSrc + "/Textures/T_Hair_1_BaseColor.png", false, 1024, true);
            Tex(CharSrc + "/Textures/T_Hair_1_Normal.png", true, 1024);
            Tex(CharSrc + "/Textures/T_Eye_Brown.png", false, 256);
            Model(BodyFbx, ModelImporterAnimationType.Human, null, false, false, false);
            Model(HairFbx, ModelImporterAnimationType.Generic, null, false, false, false);
            var avatar = BodyAvatar();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new Exception("Wilds: the survivor's Humanoid avatar did not build (bone mapping) - " + BodyFbx);
            Debug.Log("Wilds: survivor imported, Humanoid avatar valid");
        }

        static Avatar BodyAvatar() => AssetDatabase.LoadAllAssetsAtPath(BodyFbx).OfType<Avatar>().FirstOrDefault();

        /// <summary>Imports the two animation libraries as Humanoid on the survivor's avatar, keeps only the clips the game
        /// uses, copies them to .anim assets and deletes the library FBX files from Assets.</summary>
        public static void ExtractSurvivorClips()
        {
            var fbxs = new[] { UalSrc + "/UAL1_Standard.fbx", UalSrc + "/UAL2_Standard.fbx" };
            if (!fbxs.Any(File.Exists)) { Debug.Log("Wilds: no animation library in " + UalSrc + " (clips already extracted)"); return; }
            Folder(ClipDir);
            foreach (var fbx in fbxs)
            {
                if (!File.Exists(fbx)) continue;
                var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
                Common(mi);
                mi.animationType = ModelImporterAnimationType.Human;
                // the libraries' mannequin has other proportions than the body: its own avatar, the Humanoid clip is
                // retargeted onto the survivor (copying the body's avatar gives a bone-length mismatch error)
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = true;
                mi.animationCompression = ModelImporterAnimationCompression.Optimal;
                var keep = new List<ModelImporterClipAnimation>();
                foreach (var c in mi.defaultClipAnimations)
                {
                    string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                    if (!SurvivorClips.Contains(n) || keep.Any(k => k.name == n)) continue;
                    c.name = n;
                    c.loopTime = n.EndsWith("_Loop");
                    // in-place clips: every root motion component stays in the pose, based on the original root
                    c.lockRootRotation = true; c.keepOriginalOrientation = true;
                    c.lockRootHeightY = true; c.keepOriginalPositionY = true;
                    c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                    keep.Add(c);
                }
                mi.clipAnimations = keep.ToArray();
                mi.SaveAndReimport();
                foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>())
                {
                    if (clip.name.StartsWith("__preview__") || !SurvivorClips.Contains(clip.name)) continue;
                    var copy = Object.Instantiate(clip);
                    copy.name = clip.name;
                    var st = AnimationUtility.GetAnimationClipSettings(clip);
                    AnimationUtility.SetAnimationClipSettings(copy, st);
                    string outPath = ClipDir + "/" + clip.name + ".anim";
                    AssetDatabase.DeleteAsset(outPath);
                    AssetDatabase.CreateAsset(copy, outPath);
                }
            }
            AssetDatabase.SaveAssets();
            var missing = SurvivorClips.Where(n => Clip(n) == null).ToArray();
            if (missing.Length > 0) throw new Exception("Wilds: clips not found in the libraries: " + string.Join(", ", missing));
            foreach (var n in SurvivorClips)
                if (!Clip(n).humanMotion) throw new Exception("Wilds: clip " + n + " is not a Humanoid (muscle) clip");
            AssetDatabase.DeleteAsset(UalSrc);
            Debug.Log($"Wilds: {SurvivorClips.Length} survivor clips extracted to {ClipDir}; animation libraries removed from Assets");
        }

        static AnimationClip Clip(string n) => AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + "/" + n + ".anim");

        public static GameObject BuildSurvivor()
        {
            Folder(CharGen); Folder(Prefabs);
            var shader = Shader.Find("Wilds/CharacterLit");
            var skin = CharMat("SurvivorSkin", shader, CharSrc + "/Textures/T_Superhero_Male_Dark.png", CharSrc + "/Textures/T_Superhero_Male_Normal.png", false);
            // the hair texture is neutral grey without alpha (Quaternius tints it per material): dark brown, solid, both sides
            var hair = CharMat("SurvivorHair", shader, CharSrc + "/Textures/T_Hair_1_BaseColor.png", CharSrc + "/Textures/T_Hair_1_Normal.png", false, new Color(0.30f, 0.20f, 0.13f), true);
            var eyes = CharMat("SurvivorEyes", shader, CharSrc + "/Textures/T_Eye_Brown.png", null, false);

            var root = new GameObject("SurvivorHuman");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BodyFbx));
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);

            // the body FBX: "Face" = eyebrows (hair texture), "Face.001" = eyes, the rest = body
            SkinnedMeshRenderer body = null;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string mn = smr.sharedMesh.name;
                var m = mn == "Face" ? hair : mn == "Face.001" ? eyes : skin;
                if (m == skin) body = smr;
                Skinned(smr, m);
            }

            // hairstyle rigged to the head bone: its own copy of the skeleton is swapped for the body's bones (same names)
            var bones = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones.Add(t.name, t);
            var hairInst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HairFbx));
            PrefabUtility.UnpackPrefabInstance(hairInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var hs in hairInst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                hs.bones = hs.bones.Select(b => b != null && bones.TryGetValue(b.name, out var t) ? t : null).ToArray();
                if (hs.rootBone != null && bones.TryGetValue(hs.rootBone.name, out var rb)) hs.rootBone = rb;
                if (hs.bones.Any(b => b == null)) throw new Exception("Wilds: hair bone not found on the body skeleton");
                hs.transform.SetParent(model.transform, false);
                hs.gameObject.name = "Hair";
                Skinned(hs, hair);
            }
            Object.DestroyImmediate(hairInst);

            // height and feet on the ground, measured on the rest pose
            var rest = new Mesh(); body.BakeMesh(rest, false);
            var b0 = rest.bounds; Object.DestroyImmediate(rest);
            float h = b0.size.y * body.transform.lossyScale.y;
            float k = SurvivorHeight / Mathf.Max(0.1f, h);
            model.transform.localScale = Vector3.one * k;
            float feet = body.transform.TransformPoint(b0.min).y - root.transform.position.y;
            model.transform.localPosition = new Vector3(0f, -feet, 0f);

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.avatar = BodyAvatar();
            animator.runtimeAnimatorController = SurvivorController();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;   // no bone updates when neither seen nor casting a shadow
            animator.keepAnimatorStateOnDisable = true;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "/SurvivorHuman.prefab");
            Object.DestroyImmediate(root);
            Debug.Log($"Wilds: survivor prefab built (rest height {h:F2} m scaled x{k:F3} to {SurvivorHeight} m)");
            return prefab;
        }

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

        static AnimatorController SurvivorController()
        {
            string path = CharGen + "/Survivor.controller";
            AssetDatabase.DeleteAsset(path);
            var c = AnimatorController.CreateAnimatorControllerAtPath(path);
            c.AddParameter("Speed", AnimatorControllerParameterType.Float);
            c.AddParameter("Airborne", AnimatorControllerParameterType.Bool);
            c.AddParameter("Chop", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Punch", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Pickup", AnimatorControllerParameterType.Trigger);
            c.AddParameter("Carry", AnimatorControllerParameterType.Bool);
            c.AddParameter("Swim", AnimatorControllerParameterType.Bool);

            var sm = c.layers[0].stateMachine;
            var loco = Tree(c, "Locomotion", ("Idle_Loop", 0f), ("Walk_Loop", WalkClip), ("Jog_Fwd_Loop", JogClip), ("Sprint_Loop", SprintClip));
            var carry = Tree(c, "Carry", ("Idle_Loop", 0f), ("Walk_Carry_Loop", CarryClip));
            var swim = Tree(c, "Swim", ("Swim_Idle_Loop", 0f), ("Swim_Fwd_Loop", SwimClip));
            sm.defaultState = loco;
            var jStart = sm.AddState("JumpStart"); jStart.motion = Clip("Jump_Start"); jStart.speed = 1.5f;
            var jLoop = sm.AddState("JumpLoop"); jLoop.motion = Clip("Jump_Loop");
            var jLand = sm.AddState("JumpLand"); jLand.motion = Clip("Jump_Land"); jLand.speed = 1.4f;

            foreach (var ground in new[] { loco, carry })
                Cond(ground.AddTransition(jStart), 0.1f, ("Airborne", AnimatorConditionMode.If));
            Exit(jStart.AddTransition(jLoop), 0.85f, 0.15f);
            Cond(jStart.AddTransition(jLand), 0.1f, ("Airborne", AnimatorConditionMode.IfNot));
            Cond(jLoop.AddTransition(jLand), 0.1f, ("Airborne", AnimatorConditionMode.IfNot));
            Cond(jLand.AddTransition(jStart), 0.1f, ("Airborne", AnimatorConditionMode.If));
            Exit(jLand.AddTransition(loco), 0.45f, 0.25f);
            Cond(loco.AddTransition(carry), 0.25f, ("Carry", AnimatorConditionMode.If));
            Cond(carry.AddTransition(loco), 0.25f, ("Carry", AnimatorConditionMode.IfNot));
            Cond(loco.AddTransition(swim), 0.3f, ("Swim", AnimatorConditionMode.If));
            Cond(swim.AddTransition(loco), 0.3f, ("Swim", AnimatorConditionMode.IfNot));

            // upper body: chop / punch / pick up over whatever the legs are doing
            var mask = new AvatarMask { name = "SurvivorUpperBody" };
            for (int p = 0; p < (int)AvatarMaskBodyPart.LastBodyPart; p++)
            {
                var part = (AvatarMaskBodyPart)p;
                bool upper = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head || part == AvatarMaskBodyPart.LeftArm ||
                             part == AvatarMaskBodyPart.RightArm || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers ||
                             part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                mask.SetHumanoidBodyPartActive(part, upper);
            }
            string maskPath = CharGen + "/SurvivorUpperBody.mask";
            AssetDatabase.DeleteAsset(maskPath);
            AssetDatabase.CreateAsset(mask, maskPath);
            c.AddLayer("Actions");
            var layers = c.layers;
            layers[1].avatarMask = mask; layers[1].defaultWeight = 1f; layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            c.layers = layers;
            var asm = c.layers[1].stateMachine;
            var empty = asm.AddState("Empty");
            asm.defaultState = empty;
            foreach (var (trig, clip, speed) in new[] { ("Chop", "TreeChopping_Loop", 1.35f), ("Punch", "Punch_Jab", 1.2f), ("Pickup", "Farm_Harvest", 1.6f) })
            {
                var st = asm.AddState(trig); st.motion = Clip(clip); st.speed = speed;
                var t = asm.AddAnyStateTransition(st);
                t.canTransitionToSelf = true;                   // a new swing restarts the chop
                Cond(t, 0.08f, (trig, AnimatorConditionMode.If));
                Exit(st.AddTransition(empty), 0.92f, 0.2f);
            }
            AssetDatabase.SaveAssets();
            return c;
        }

        static AnimatorState Tree(AnimatorController c, string name, params (string clip, float threshold)[] kids)
        {
            var st = c.CreateBlendTreeInController(name, out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            foreach (var (clip, th) in kids) tree.AddChild(Clip(clip), th);
            return st;
        }

        static void Cond(AnimatorStateTransition t, float duration, params (string p, AnimatorConditionMode m)[] conds)
        {
            t.hasExitTime = false; t.duration = duration; t.hasFixedDuration = true;
            foreach (var (p, m) in conds) t.AddCondition(m, 0f, p);
        }

        static void Exit(AnimatorStateTransition t, float exitTime, float duration)
        {
            t.hasExitTime = true; t.exitTime = exitTime; t.duration = duration; t.hasFixedDuration = true;
        }

        static Material CharMat(string name, Shader shader, string albedo, string normal, bool cutout, Color? tint = null, bool twoSided = false)
        {
            string path = Mats + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
            bool nrm = normal != null;
            m.SetTexture("_BumpMap", nrm ? AssetDatabase.LoadAssetAtPath<Texture2D>(normal) : null);
            m.SetFloat("_UseNormalMap", nrm ? 1f : 0f);
            if (nrm) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            if (cutout) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", 0.5f);
            m.SetFloat("_Cull", cutout || twoSided ? 0f : 2f);
            m.SetColor("_BaseColor", tint ?? Color.white);
            m.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");
            m.renderQueue = cutout ? 2450 : 2000;
            EditorUtility.SetDirty(m);
            return m;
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
                if (ch.GetComponentInChildren<Animation>(true) != null || ch.name == "Survivor" || ch.name == "SurvivorHuman") old.Add(ch.gameObject);
            foreach (var o in old) Object.DestroyImmediate(o);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/SurvivorHuman.prefab");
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
