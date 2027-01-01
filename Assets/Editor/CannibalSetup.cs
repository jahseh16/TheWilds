using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Everything the cannibals need before they can think. Can be run again at any time:
    ///  - the new sounds, with the same import settings as the rest of the game;
    ///  - the CC0 clips of Quaternius' Universal Animation Libraries (1 and 2), taken out of their FBX as standalone clips;
    ///  - an Animator controller with a "Torch" layer on one arm, and the torch itself with the campfire's flames;
    ///  - three prefabs: the thin one, the woman and the leader. Nothing is placed in a scene.
    /// </summary>
    public static class CannibalSetup
    {
        const string Root = "Assets/Characters/Cannibals/", Anims = Root + "Animations/", Prefabs = "Assets/Prefabs/Cannibals/";
        const string Tmp = "Assets/_TmpAnimationLibrary";
        public const string ControllerPath = Anims + "CannibalAI.controller", MalePath = Anims + "CannibalAI_Male.overrideController";
        const string TorchPath = Prefabs + "Torch.prefab", MaskPath = Anims + "TorchArm.mask", SpeedsPath = Anims + "speeds.txt";
        static readonly string[] AudioFolders = { "Assets/Audio/Canibales", "Assets/Audio/Jugador", "Assets/Audio/General", "Assets/Audio/Tension", "Assets/Audio/Cortes" };

        static readonly (string zip, string[] clips)[] Libraries =
        {
            ("02_Quaternius_UniversalAnimationLibrary_CC0.zip", new[] { "Idle_Torch_Loop", "Crouch_Idle_Loop", "Crouch_Fwd_Loop", "Sprint_Loop", "Punch_Cross", "Hit_Chest", "Death01" }),
            ("03_Quaternius_UniversalAnimationLibrary2_CC0.zip", new[] { "Zombie_Walk_Fwd_Loop", "Zombie_Scratch", "Hit_Knockback" }),
        };

        [MenuItem("Wilds/Caníbales/Preparar modelos, animaciones y antorcha")]
        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Leave Play mode first");
            foreach (var f in new[] { Anims, Prefabs }) Directory.CreateDirectory(f);
            AssetDatabase.Refresh();
            int audio = Audio();
            Textures();
            Clips();
            var mask = Mask(TorchArm());
            var controller = Controller(mask);
            var male = Male(controller);
            var torch = Torch();
            var shadow = CharacterGrounding.Shadow();
            Visual("Cannibal_Parasite", "Parasite/Parasite L Starkie.fbx", male, 1.75f, shadow, null, null);
            Visual("Cannibal_ZombieGirl", "ZombieGirl/Zombiegirl W Kurniawan.fbx", controller, 1.66f, shadow, null, null);
            Visual("Cannibal_Leader", "Parasite/Parasite L Starkie.fbx", male, 1.92f, shadow, torch, new Color(0.80f, 0.50f, 0.42f));
            if (File.Exists(Root + "Shaman/Shaman.fbx")) Shaman();
            AssetDatabase.SaveAssets();
            return $"CannibalSetup: {audio} sounds, torch in the {(TorchArm() == AvatarMaskBodyPart.LeftArm ? "left" : "right")} hand. Speeds: {File.ReadAllText(SpeedsPath).Replace('\n', ' ')}";
        }

        // ------------------------------------------------------------------ sounds
        internal static int Audio()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", AudioFolders);
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                float length = AssetDatabase.LoadAssetAtPath<AudioClip>(path).length;
                bool small = length < 1.5f;          // as the steps and the axe: decompressed once, no decoding while playing
                var s = importer.defaultSampleSettings;
                s.loadType = small ? AudioClipLoadType.DecompressOnLoad : AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = small ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.Vorbis;
                s.quality = 0.7f; s.preloadAudioData = small;
                importer.defaultSampleSettings = s;
                importer.SetOverrideSampleSettings("Android", s);
                importer.forceToMono = true; importer.loadInBackground = !small;
                var so = new SerializedObject(importer);
                var normalize = so.FindProperty("m_Normalize"); if (normalize != null) { normalize.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
                importer.SaveAndReimport();
            }
            return guids.Length;
        }

        // ------------------------------------------------------------------ textures: 2048 in the file, 512 on the phone
        static void Textures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "Parasite", Root + "ZombieGirl", Root + "Shaman" }.Where(AssetDatabase.IsValidFolder).ToArray()))
            {
                if (!(AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) is TextureImporter ti)) continue;
                var a = ti.GetPlatformTextureSettings("Android");
                if (a.overridden && a.maxTextureSize == 512) continue;
                a.overridden = true; a.maxTextureSize = 512; a.format = TextureImporterFormat.ASTC_6x6;
                ti.SetPlatformTextureSettings(a); ti.SaveAndReimport();
            }
        }

        // ------------------------------------------------------------------ clips
        static bool Loops(string name) => name.EndsWith("_Loop");
        static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>(Anims + name + ".anim");
        static AnimationClip Project(string path) => AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Cannibals/" + path + ".anim");

        static void Clips()
        {
            if (Libraries.SelectMany(l => l.clips).All(n => Clip(n) != null) && File.Exists(SpeedsPath)) return;
            var speeds = new List<string>();
            Extract(Libraries, Anims, speeds);
            File.WriteAllText(SpeedsPath, string.Join("\n", speeds));
            AssetDatabase.Refresh();
        }

        /// <summary>Takes clips out of the CC0 libraries as standalone in-place Humanoid clips. speeds: "name m/s" of the ones that walk.</summary>
        internal static void Extract((string zip, string[] clips)[] libraries, string into, List<string> speeds)
        {
            try
            {
                Directory.CreateDirectory(Tmp); Directory.CreateDirectory(into);
                foreach (var (zip, names) in libraries)
                {
                    string stem = zip.Substring(0, 2);
                    var files = new[] { ("_Standard.fbx", "Assets/_TmpAnimationLibrary/UAL" + stem + ".fbx"), ("_Standard_RM.fbx", "Assets/_TmpAnimationLibrary/UAL" + stem + "_RM.fbx") };
                    var walking = names.Where(n => n.Contains("Fwd") || n.Contains("Sprint") || n.Contains("Walk")).ToArray();
                    using (var stream = File.OpenRead("ASSETS_DESCARGADOS_REVISION/PERSONAJE_PROTAGONISTA/" + zip))
                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                        foreach (var (end, to) in files)
                        {
                            if (to.EndsWith("_RM.fbx") && walking.Length == 0) continue;
                            var entry = archive.Entries.First(e => e.FullName.EndsWith(end) && e.FullName.Contains("/Unity/") && !e.FullName.Contains("Mannequin"));
                            using var from = entry.Open();
                            using var file = File.Create(to);
                            from.CopyTo(file);
                        }
                    AssetDatabase.Refresh();

                    // in place: everything stays in the pose, the code moves the character
                    foreach (var c in Import(files[0].Item2, names, true))
                    {
                        var copy = Object.Instantiate(c); copy.name = c.name.Split('|').Last();
                        var target = into + copy.name + ".anim";
                        AssetDatabase.DeleteAsset(target); AssetDatabase.CreateAsset(copy, target);
                    }
                    // the root motion twin only tells how fast the feet go
                    if (walking.Length > 0)
                        foreach (var c in Import(files[1].Item2, walking, false))
                            speeds.Add($"{c.name.Split('|').Last()} {new Vector2(c.averageSpeed.x, c.averageSpeed.z).magnitude:F2}".Replace(',', '.'));
                }
            }
            finally { AssetDatabase.DeleteAsset(Tmp); }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            var missing = libraries.SelectMany(l => l.clips).Where(n => !(AssetDatabase.LoadAssetAtPath<AnimationClip>(into + n + ".anim") is AnimationClip c && c.humanMotion)).ToArray();
            if (missing.Length > 0) throw new Exception("Clips missing or not Humanoid: " + string.Join(", ", missing));
        }

        static List<AnimationClip> Import(string path, string[] names, bool inPlace)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.animationType = ModelImporterAnimationType.Human; mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importCameras = mi.importLights = false;
            mi.SaveAndReimport();
            var wanted = mi.defaultClipAnimations.Where(c => names.Contains(c.takeName.Split('|').Last())).ToArray();
            if (wanted.Length != names.Length) throw new Exception(path + ": takes " + string.Join(", ", mi.defaultClipAnimations.Select(c => c.takeName)));
            foreach (var c in wanted)
            {
                c.name = c.takeName.Split('|').Last();
                c.loopTime = Loops(c.name);
                c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = inPlace;
                c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
                c.heightFromFeet = false;
                if (inPlace) c.rotationOffset = 180f;   // the library's mannequin looks the other way from Mixamo's characters
            }
            mi.clipAnimations = wanted;
            mi.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) throw new Exception("Invalid Humanoid avatar: " + path);
            // the importer keeps hidden "__preview__" twins beside the real clips
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__") && names.Contains(c.name.Split('|').Last())).ToList();
        }

        static float Speed(string clip) => float.Parse(File.ReadAllLines(SpeedsPath).First(l => l.StartsWith(clip + " ")).Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ which arm holds the torch: the one the clip raises
        static AvatarMaskBodyPart TorchArm()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Parasite/Parasite L Starkie.fbx"));
            try
            {
                var a = go.GetComponent<Animator>();
                Sample(a, Clip("Idle_Torch_Loop"), 0.5f);
                return a.GetBoneTransform(HumanBodyBones.LeftHand).position.y > a.GetBoneTransform(HumanBodyBones.RightHand).position.y
                    ? AvatarMaskBodyPart.LeftArm : AvatarMaskBodyPart.RightArm;
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>Poses a Humanoid in edit mode: one clip on the body and, if given, a second one only where the mask says.</summary>
        public static void Sample(Animator animator, AnimationClip clip, float time, AnimationClip over = null, AvatarMask mask = null)
        {
            // an Animator that culls writes no bones when nothing looks at it: it would stay in the bind pose
            var culling = animator.cullingMode; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            var graph = PlayableGraph.Create("sample");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var mixer = AnimationLayerMixerPlayable.Create(graph, over != null ? 2 : 1);
            for (int i = 0; i < mixer.GetInputCount(); i++)
            {
                var p = AnimationClipPlayable.Create(graph, i == 0 ? clip : over);
                p.SetTime(i == 0 ? time : 0.5f);
                graph.Connect(p, 0, mixer, i); mixer.SetInputWeight(i, 1f);
            }
            if (over != null) mixer.SetLayerMaskFromAvatarMask(1, mask);
            var output = AnimationPlayableOutput.Create(graph, "out", animator);
            output.SetSourcePlayable(mixer);
            graph.Evaluate(0f);
            graph.Destroy();
            animator.cullingMode = culling;
        }

        static AvatarMask Mask(AvatarMaskBodyPart arm)
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, MaskPath); }
            var fingers = arm == AvatarMaskBodyPart.LeftArm ? AvatarMaskBodyPart.LeftFingers : AvatarMaskBodyPart.RightFingers;
            for (var p = AvatarMaskBodyPart.Root; p < AvatarMaskBodyPart.LastBodyPart; p++) mask.SetHumanoidBodyPartActive(p, p == arm || p == fingers);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        // ------------------------------------------------------------------ controller
        static AnimatorController Controller(AvatarMask mask)
        {
            // built once, so the prefabs and whatever refers to it keep their link; delete the file to build it again
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (existing != null) return existing;
            var c = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            c.AddParameter("Speed", AnimatorControllerParameterType.Float);
            foreach (var n in new[] { "Stalk", "Airborne", "Swim" }) c.AddParameter(n, AnimatorControllerParameterType.Bool);   // FootGrounding reads the last two
            foreach (var n in new[] { "Attack", "Punch", "Shout", "Hit", "Die", "DieBack" }) c.AddParameter(n, AnimatorControllerParameterType.Trigger);
            var sm = c.layers[0].stateMachine;

            AnimatorState Tree(string name, params (AnimationClip clip, float speed)[] steps)
            {
                var state = c.CreateBlendTreeInController(name, out var tree);
                tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
                foreach (var (clip, speed) in steps) tree.AddChild(clip, speed);
                return state;
            }
            var loco = Tree("Locomotion", (Project("Idle/Zombie_Idle"), 0f), (Clip("Zombie_Walk_Fwd_Loop"), Speed("Zombie_Walk_Fwd_Loop")), (Clip("Sprint_Loop"), Speed("Sprint_Loop")));
            var stalk = Tree("Stalk", (Clip("Crouch_Idle_Loop"), 0f), (Clip("Crouch_Fwd_Loop"), Speed("Crouch_Fwd_Loop")));
            sm.defaultState = loco;
            void Link(AnimatorState a, AnimatorState b, AnimatorConditionMode mode)
            {
                var t = a.AddTransition(b); t.hasExitTime = false; t.duration = 0.25f; t.hasFixedDuration = true; t.AddCondition(mode, 0, "Stalk");
            }
            Link(loco, stalk, AnimatorConditionMode.If); Link(stalk, loco, AnimatorConditionMode.IfNot);

            foreach (var (trigger, clip, ends) in new[]
            {
                ("Attack", Clip("Zombie_Scratch"), true), ("Punch", Clip("Punch_Cross"), true), ("Shout", Project("Roars/Zombie_Scream"), true),
                ("Hit", Clip("Hit_Chest"), true), ("Die", Clip("Death01"), false), ("DieBack", Clip("Hit_Knockback"), false),     // thrown on its back
            })
            {
                var state = sm.AddState(trigger); state.motion = clip;
                var t = sm.AddAnyStateTransition(state);
                t.hasExitTime = false; t.duration = 0.12f; t.hasFixedDuration = true; t.canTransitionToSelf = false;
                t.AddCondition(AnimatorConditionMode.If, 0, trigger);
                if (!ends) continue;
                var back = state.AddTransition(loco); back.hasExitTime = true; back.exitTime = 0.95f; back.duration = 0.15f; back.hasFixedDuration = true;
            }

            // the torch arm: over the whole body, only where the mask says; CannibalTorch raises the weight
            var torch = new AnimatorStateMachine { name = "Torch", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(torch, c);
            var hold = torch.AddState("Hold"); hold.motion = Clip("Idle_Torch_Loop"); torch.defaultState = hold;
            c.AddLayer(new AnimatorControllerLayer { name = "Torch", stateMachine = torch, avatarMask = mask, defaultWeight = 0f, blendingMode = AnimatorLayerBlendingMode.Override });
            EditorUtility.SetDirty(c);
            return c;
        }

        /// <summary>The men roar and breathe like the mutant; the woman keeps the zombie scream and idle.</summary>
        static AnimatorOverrideController Male(AnimatorController c)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(MalePath);
            if (existing != null && existing.runtimeAnimatorController == c) return existing;
            AssetDatabase.DeleteAsset(MalePath);
            var o = new AnimatorOverrideController(c);
            o[Project("Idle/Zombie_Idle")] = Project("Idle/Mutant_Breathing_Idle");
            o[Project("Roars/Zombie_Scream")] = Project("Roars/Mutant_Roaring");
            AssetDatabase.CreateAsset(o, MalePath);
            return o;
        }

        // ------------------------------------------------------------------ torch
        static GameObject Torch()
        {
            // Keep the approved imported visual and its existing campfire effects on rebuild.
            var upgraded = AssetDatabase.LoadAssetAtPath<GameObject>(TorchPath);
            if (upgraded != null && (upgraded.transform.Find("LeaderTorchVisual") != null || upgraded.transform.Find("GiantTorchVisual") != null)) return upgraded;
            var root = new GameObject("Torch");
            try
            {
                var cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");        // 1 m wide, 2 m tall
                void Part(string name, Material material, float y, float length, float width)
                {
                    var go = new GameObject(name); go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = new Vector3(0f, y, 0f); go.transform.localScale = new Vector3(width, length * 0.5f, width);
                    go.AddComponent<MeshFilter>().sharedMesh = cylinder;
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
                    r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                Part("Handle", Flat("Torch_Handle", new Color(0.16f, 0.10f, 0.055f)), 0.12f, 0.56f, 0.040f);   // grip at the origin
                Part("Wrap", Flat("Torch_Wrap", new Color(0.10f, 0.05f, 0.025f)), 0.43f, 0.12f, 0.075f);

                var campfire = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Campfire.prefab").transform.Find("FirePoint");
                var flames = Object.Instantiate(campfire.Find("Llamas").gameObject, root.transform);
                flames.name = "Flames"; flames.transform.localPosition = new Vector3(0f, 0.47f, 0f);
                var ps = flames.GetComponent<ParticleSystem>();
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.3f);
                main.startSizeX = new ParticleSystem.MinMaxCurve(0.15f, 0.20f); main.startSizeY = new ParticleSystem.MinMaxCurve(0.28f, 0.40f);
                main.maxParticles = 6;
                var emission = ps.emission; emission.rateOverTime = 5f;
                var shape = ps.shape; shape.radius = 0.02f;

                var sparks = Object.Instantiate(campfire.Find("Chispas").gameObject, root.transform);
                sparks.name = "Sparks"; sparks.transform.localPosition = new Vector3(0f, 0.52f, 0f);
                ps = sparks.GetComponent<ParticleSystem>();
                main = ps.main; main.maxParticles = 6; main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
                emission = ps.emission; emission.rateOverTime = 2.5f;
                shape = ps.shape; shape.radius = 0.03f;

                var lamp = new GameObject("Light").AddComponent<Light>();
                lamp.transform.SetParent(root.transform, false); lamp.transform.localPosition = new Vector3(0f, 0.62f, 0f);
                lamp.type = LightType.Point; lamp.color = new Color32(0xFF, 0x8A, 0x2B, 0xFF); lamp.intensity = 3.5f; lamp.range = 9f;
                lamp.shadows = LightShadows.None;
                var flicker = lamp.gameObject.AddComponent<FireFlicker>(); flicker.portable = true; flicker.flickerAmount = 0.2f;

                return PrefabUtility.SaveAsPrefabAsset(root, TorchPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>Unlit: the torch's own light is a hand's width away and would bleach a lit material.</summary>
        static Material Flat(string name, Color colour)
        {
            string path = Prefabs + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", colour);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ the shaman: skeleton made in Blender, staff on its back
        [MenuItem("Wilds/Caníbales/Preparar el chamán")]
        public static string Shaman()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Leave Play mode first");
            const string dir = Root + "Shaman/";
            var male = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(MalePath);
            if (male == null) throw new Exception("Build the cannibals first: " + MalePath + " is missing");
            Textures();
            var material = AssetDatabase.LoadAssetAtPath<Material>(dir + "Shaman.mat");
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Shaman_Albedo.jpg"));
                material.SetFloat("_Smoothness", 0.2f); material.SetFloat("_Metallic", 0f);
                AssetDatabase.CreateAsset(material, dir + "Shaman.mat");
            }
            Model(dir + "Shaman.fbx", ModelImporterAnimationType.Human, material);
            Model(dir + "Shaman_Staff.fbx", ModelImporterAnimationType.None, material);
            Visual("Cannibal_Shaman", "Shaman/Shaman.fbx", male, 1.78f, CharacterGrounding.Shadow(), null, null,
                   AssetDatabase.LoadAssetAtPath<GameObject>(dir + "Shaman_Staff.fbx"));
            AssetDatabase.SaveAssets();
            return "CannibalSetup: Cannibal_Shaman ready";
        }

        static void Model(string path, ModelImporterAnimationType rig, Material material)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.animationType = rig;
            if (rig == ModelImporterAnimationType.Human) mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = mi.importCameras = mi.importLights = mi.importBlendShapes = mi.importVisibility = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.SaveAndReimport();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>()) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(m), material);
            mi.SaveAndReimport();
        }

        // ------------------------------------------------------------------ prefabs
        static void Visual(string name, string modelPath, RuntimeAnimatorController controller, float height, Material shadow, GameObject torch, Color? tint, GameObject back = null)
        {
            var root = new GameObject(name);
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + modelPath), root.transform);
                var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                foreach (var skin in skins)
                {
                    skin.quality = SkinQuality.Bone2; skin.updateWhenOffscreen = false; skin.skinnedMotionVectors = false;
                    var baked = new Mesh(); skin.BakeMesh(baked, true);
                    foreach (var v in baked.vertices) { float y = skin.transform.localToWorldMatrix.MultiplyPoint3x4(v).y; low = Mathf.Min(low, y); high = Mathf.Max(high, y); }
                    Object.DestroyImmediate(baked);
                    if (tint == null) continue;
                    skin.sharedMaterials = skin.sharedMaterials.Select(m => Tinted(m, tint.Value)).ToArray();
                }
                model.transform.localScale *= height / (high - low);
                var animator = model.GetComponent<Animator>();
                if (animator == null || !animator.isHuman) throw new Exception("Not Humanoid: " + modelPath);
                animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullCompletely;        // the brain moves the body, not the clips
                CharacterGrounding.Setup(root, shadow);                           // soles on the ground and the dark under them

                if (back != null)
                {
                    // modelled in the same space as the body: it goes where it was, then the upper chest carries it, unbent
                    var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                    if (chest == null) throw new Exception("No UpperChest: " + modelPath);
                    var carried = (GameObject)PrefabUtility.InstantiatePrefab(back, model.transform);
                    // slung across the back: upright, the head goes through it as soon as the body leans to run or strike
                    carried.transform.RotateAround(chest.position, Vector3.forward, -24f);
                    Candle(carried);
                    carried.transform.SetParent(chest, true);
                }

                if (torch != null)
                {
                    var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
                    bool left = mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm);
                    var hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    var finger = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                    // measured in the holding pose: upright, a little forward, through the closed hand
                    var bind = model.GetComponentsInChildren<Transform>().Select(t => (t, t.localPosition, t.localRotation)).ToArray();
                    Sample(animator, Project("Idle/Mutant_Breathing_Idle"), 0f, Clip("Idle_Torch_Loop"), mask);   // the leader's own idle
                    var held = (GameObject)PrefabUtility.InstantiatePrefab(torch, root.transform);
                    held.transform.position = finger != null ? Vector3.Lerp(hand.position, finger.position, 0.8f) : hand.position;
                    held.transform.rotation = Quaternion.Euler(12f, 0f, 0f);
                    held.transform.SetParent(hand, true);
                    var s = hand.lossyScale; held.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
                    foreach (var (t, p, r) in bind) { t.localPosition = p; t.localRotation = r; }
                    root.AddComponent<CannibalTorch>().Configure(animator, held);
                }
                PrefabUtility.SaveAsPrefabAsset(root, Prefabs + name + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>A stub of wax on top of the skull, where the axis of the staff leaves it, with a flame and a soft light. SkullCandle lights it.</summary>
        static void Candle(GameObject staff)
        {
            var axis = Quaternion.AngleAxis(-24f, Vector3.forward) * Vector3.up;
            var points = staff.GetComponentsInChildren<MeshFilter>().SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v))).ToArray();
            float high = points.Max(p => Vector3.Dot(p, axis));
            var skull = points.Where(p => Vector3.Dot(p, axis) > high - 0.18f).ToArray();
            var middle = Vector3.ProjectOnPlane(skull.Aggregate(Vector3.zero, (s, p) => s + p) / skull.Length, axis);
            float crown = skull.Where(p => (Vector3.ProjectOnPlane(p, axis) - middle).magnitude < 0.03f).Select(p => Vector3.Dot(p, axis)).DefaultIfEmpty(high).Max();
            var candle = new GameObject("Candle").transform;
            candle.SetPositionAndRotation(middle + axis * (crown - 0.004f), Quaternion.FromToRotation(Vector3.up, axis));

            string path = Root + "Shaman/Candle_Wax.mat";
            var wax = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (wax == null) { wax = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(wax, path); }
            wax.SetColor("_BaseColor", new Color(0.42f, 0.35f, 0.25f)); wax.SetFloat("_Smoothness", 0.35f); EditorUtility.SetDirty(wax);
            var stub = new GameObject("Wax"); stub.transform.SetParent(candle, false);
            stub.AddComponent<MeshFilter>().sharedMesh = Wax();
            var r = stub.AddComponent<MeshRenderer>(); r.sharedMaterial = wax;
            r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;

            var fire = new GameObject("Fire"); fire.transform.SetParent(candle, false); fire.transform.localPosition = new Vector3(0f, 0.056f, 0f);
            var flames = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Campfire.prefab").transform.Find("FirePoint/Llamas").gameObject, fire.transform);
            flames.name = "Flame"; flames.transform.localPosition = new Vector3(0f, 0.005f, 0f);
            var ps = flames.GetComponent<ParticleSystem>();
            var main = ps.main; main.maxParticles = 4; main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.03f);
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.055f, 0.07f); main.startSizeY = new ParticleSystem.MinMaxCurve(0.12f, 0.16f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;      // it goes with him when he runs
            var emission = ps.emission; emission.rateOverTime = 4f;
            var shape = ps.shape; shape.radius = 0.004f;
            var lamp = new GameObject("Light").AddComponent<Light>();
            lamp.transform.SetParent(fire.transform, false); lamp.transform.localPosition = new Vector3(0f, 0.20f, 0f);
            lamp.type = LightType.Point; lamp.color = new Color32(0xFF, 0x96, 0x3C, 0xFF); lamp.intensity = 1.5f; lamp.range = 5f; lamp.shadows = LightShadows.None;
            var flicker = lamp.gameObject.AddComponent<FireFlicker>(); flicker.portable = flicker.silent = true; flicker.flickerAmount = 0.18f; flicker.shaderGain = 0.35f;
            fire.SetActive(false);
            candle.SetParent(staff.transform, true);
            candle.gameObject.AddComponent<SkullCandle>().Configure(fire, lamp);
        }

        /// <summary>Melted wax: wide and uneven where it ran down over the bone, thin on top. 110 triangles.</summary>
        static Mesh Wax()
        {
            const string path = Root + "Shaman/Candle_Wax.asset"; const int sides = 11;
            float[] high = { -0.045f, -0.008f, 0.004f, 0.018f, 0.050f, 0.046f }, wide = { 0.030f, 0.030f, 0.021f, 0.0145f, 0.0125f, 0.0001f }, drip = { 0.3f, 0.3f, 0.25f, 0.12f, 0.06f, 0f };
            var points = new List<Vector3>(); var faces = new List<int>();
            for (int y = 0; y < high.Length; y++)
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, uneven = 1f + drip[y] * Mathf.Sin(a * 3f + 0.7f) * Mathf.Cos(a * 2f);
                    points.Add(new Vector3(Mathf.Cos(a) * wide[y] * uneven, high[y] + (y == 4 ? 0.003f * Mathf.Sin(a * 2f) : 0f), Mathf.Sin(a) * wide[y] * uneven));
                    if (y == 0) continue;
                    int p = y * sides + i, q = y * sides + (i + 1) % sides;
                    faces.AddRange(new[] { p - sides, p, q - sides, q - sides, p, q });
                }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); bool fresh = mesh == null;
            if (fresh) mesh = new Mesh { name = "Candle_Wax" };
            mesh.Clear(); mesh.SetVertices(points); mesh.SetTriangles(faces, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // ------------------------------------------------------------------ the AI in the scene
        [MenuItem("Wilds/Caníbales/Poner la IA en la escena")]
        public static string InScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Leave Play mode first");
            T Find<T>() where T : Object => Object.FindFirstObjectByType<T>(FindObjectsInactive.Include) ?? throw new Exception("Open Main.unity first: no " + typeof(T).Name);
            GameObject Prefab(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + n + ".prefab") ?? throw new Exception("Missing prefab " + n);
            var life = Find<WildlifeField>(); var audio = Find<GameAudio>();
            var director = Object.FindFirstObjectByType<CannibalDirector>(FindObjectsInactive.Include);
            if (director == null) director = new GameObject("Cannibals").AddComponent<CannibalDirector>();
            director.Configure(new[]
            {
                new CannibalType { kind = CannibalKind.Leader, prefab = Prefab("Cannibal_Leader"), hp = 150, damage = 20, speed = 4.6f, pool = 1, strike = CannibalAct.Heavy, other = CannibalAct.Scratch },
                new CannibalType { kind = CannibalKind.Normal, prefab = Prefab("Cannibal_Parasite"), hp = 80, damage = 12, speed = 5.0f, pool = 3 },
                new CannibalType { kind = CannibalKind.Woman, prefab = Prefab("Cannibal_ZombieGirl"), hp = 60, damage = 10, speed = 5.3f, pool = 2, woman = true },
                new CannibalType { kind = CannibalKind.Shaman, prefab = Prefab("Cannibal_Shaman"), hp = 50, damage = 8, speed = 6.2f, pool = 1, strike = CannibalAct.Punch, other = CannibalAct.Scratch },
            }, life.sites, life.trees, life.timeOfDay, audio, Find<BuildSystem>(), Find<Inventory>(), Find<Unity.Netcode.NetworkManager>());
            EditorUtility.SetDirty(director);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            return "CannibalSetup: CannibalDirector in " + director.gameObject.scene.name;
        }

        static Material Tinted(Material source, Color tint)
        {
            string path = Anims.Replace("Animations/", "LeaderMaterials/") + "Leader_" + source.name + ".mat";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { AssetDatabase.Refresh(); m = new Material(source); AssetDatabase.CreateAsset(m, path); }
            m.CopyPropertiesFromMaterial(source);
            m.SetColor("_BaseColor", source.GetColor("_BaseColor") * tint);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
