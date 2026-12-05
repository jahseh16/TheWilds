using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Multijugador -> Animaciones de combate: brings the pistol, hit and death clips of Quaternius' Universal
    /// Animation Library 1 (CC0) into Survivor.controller. Only UAL1_Standard.fbx is taken from the zip (no body pack,
    /// no _RM files); it is imported as Humanoid like Phase4Fauna did for the other clips (the survivor is the Humanoid
    /// Universal Base Character), the needed clips are copied to .anim assets and the FBX is deleted again.
    /// Controller changes (existing clips and states are untouched, safe to run again):
    ///  - Actions layer (upper-body mask): Aim (blend tree on AimPitch: aim down / neutral / up) while a firearm is out,
    ///    Shoot, Reload (R key) and Hit reactions over whatever the legs do;
    ///  - Base layer: Death (Die trigger), back to Locomotion on Revive.
    /// </summary>
    public static class CombatAnimSetup
    {
        const string Zip = "ASSETS_DESCARGADOS_REVISION/PERSONAJE_PROTAGONISTA/02_Quaternius_UniversalAnimationLibrary_CC0.zip";
        const string ZipEntry = "Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx";
        const string SrcDir = "Assets/Art/Imported/Characters/_UALSource";
        const string Fbx = SrcDir + "/UAL1_Standard.fbx";
        const string ClipDir = "Assets/Art/Generated/Characters/SurvivorClips";
        const string ControllerPath = "Assets/Art/Generated/Characters/Survivor.controller";
        static readonly string[] Clips =
        {
            "Pistol_Aim_Neutral", "Pistol_Aim_Up", "Pistol_Aim_Down", "Pistol_Shoot", "Pistol_Reload",
            "Hit_Chest", "Hit_Head", "Death01",
        };

        [MenuItem("Wilds/Multijugador/Animaciones de combate")]
        public static void Setup()
        {
            ExtractClips();
            var c = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (c == null) { Debug.LogError("[Anim] Falta " + ControllerPath); return; }
            if (c.parameters.Any(p => p.name == "Aim")) { Debug.Log("[Anim] El controlador ya tiene las animaciones de combate"); return; }
            BuildController(c);
            AssetDatabase.SaveAssets();
            Debug.Log("[Anim] Controlador listo: Aim/Shoot/Reload/Hit en la capa Actions, Death en la base");
        }

        static void ExtractClips()
        {
            if (Clips.All(n => Clip(n) != null)) return;
            if (!File.Exists(Fbx))
            {
                if (!File.Exists(Zip)) throw new FileNotFoundException(Zip);
                Directory.CreateDirectory(SrcDir);
                using (var z = ZipFile.OpenRead(Zip))
                {
                    var e = z.GetEntry(ZipEntry) ?? throw new FileNotFoundException(ZipEntry);
                    e.ExtractToFile(Fbx, true);
                }
                AssetDatabase.ImportAsset(Fbx, ImportAssetOptions.ForceSynchronousImport);
            }
            var mi = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;   // retargeted onto the survivor, as the other clips
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            var keep = new System.Collections.Generic.List<ModelImporterClipAnimation>();
            foreach (var c in mi.defaultClipAnimations)
            {
                string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                if (!Clips.Contains(n) || keep.Any(k => k.name == n)) continue;
                c.name = n;
                c.loopTime = n.StartsWith("Pistol_Aim");          // the aim poses are held
                c.lockRootRotation = true; c.keepOriginalOrientation = true;
                c.lockRootHeightY = true; c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                keep.Add(c);
            }
            mi.clipAnimations = keep.ToArray();
            mi.SaveAndReimport();
            if (!AssetDatabase.IsValidFolder(ClipDir)) throw new DirectoryNotFoundException(ClipDir);
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>())
            {
                if (clip.name.StartsWith("__preview__") || !Clips.Contains(clip.name)) continue;
                var copy = Object.Instantiate(clip);
                copy.name = clip.name;
                AnimationUtility.SetAnimationClipSettings(copy, AnimationUtility.GetAnimationClipSettings(clip));
                AssetDatabase.CreateAsset(copy, ClipDir + "/" + clip.name + ".anim");
            }
            AssetDatabase.SaveAssets();
            var missing = Clips.Where(n => Clip(n) == null).ToArray();
            if (missing.Length > 0) throw new System.Exception("[Anim] Faltan clips en UAL1: " + string.Join(", ", missing));
            foreach (var n in Clips)
                if (!Clip(n).humanMotion) throw new System.Exception("[Anim] " + n + " no es un clip Humanoid");
            AssetDatabase.DeleteAsset(SrcDir);                     // the 24 MB library does not stay in Assets
        }

        static AnimationClip Clip(string n) => AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipDir + "/" + n + ".anim");

        static void BuildController(AnimatorController c)
        {
            c.AddParameter("Aim", AnimatorControllerParameterType.Bool);
            c.AddParameter("AimPitch", AnimatorControllerParameterType.Float);
            foreach (var t in new[] { "Shoot", "Reload", "Hit", "HitHead", "Die", "Revive" })
                c.AddParameter(t, AnimatorControllerParameterType.Trigger);

            // base layer: dead on the floor until revived
            var bsm = c.layers[0].stateMachine;
            var loco = bsm.states.Select(s => s.state).First(s => s.name == "Locomotion");
            var death = bsm.AddState("Death"); death.motion = Clip("Death01");
            Cond(bsm.AddAnyStateTransition(death), 0.1f, ("Die", AnimatorConditionMode.If));
            Cond(death.AddTransition(loco), 0.3f, ("Revive", AnimatorConditionMode.If));

            // upper-body layer
            var asm = c.layers[1].stateMachine;
            var empty = asm.states.Select(s => s.state).First(s => s.name == "Empty");
            var aim = c.CreateBlendTreeInController("Aim", out var tree, 1);
            tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "AimPitch"; tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("Pistol_Aim_Down"), -1f); tree.AddChild(Clip("Pistol_Aim_Neutral"), 0f); tree.AddChild(Clip("Pistol_Aim_Up"), 1f);
            Cond(empty.AddTransition(aim), 0.15f, ("Aim", AnimatorConditionMode.If));
            Cond(aim.AddTransition(empty), 0.15f, ("Aim", AnimatorConditionMode.IfNot));

            // one-shots: back to the aim pose when a firearm is out, else to empty hands
            OneShot(asm, "Shoot", "Pistol_Shoot", 1f, 0.03f, true, aim, empty);
            OneShot(asm, "Reload", "Pistol_Reload", 1f, 0.12f, true, aim, empty);
            OneShot(asm, "Hit", "Hit_Chest", 1.2f, 0.06f, false, aim, empty);
            OneShot(asm, "HitHead", "Hit_Head", 1.2f, 0.06f, false, aim, empty);
            EditorUtility.SetDirty(c);
        }

        static void OneShot(AnimatorStateMachine sm, string trigger, string clip, float speed, float blend, bool needsAim, AnimatorState aim, AnimatorState empty)
        {
            var st = sm.AddState(trigger); st.motion = Clip(clip); st.speed = speed;
            var any = sm.AddAnyStateTransition(st);
            any.canTransitionToSelf = true;                       // the next shot restarts the pose
            if (needsAim) Cond(any, blend, (trigger, AnimatorConditionMode.If), ("Aim", AnimatorConditionMode.If));
            else Cond(any, blend, (trigger, AnimatorConditionMode.If));
            var toAim = st.AddTransition(aim); toAim.hasExitTime = true; toAim.exitTime = 0.9f; toAim.duration = 0.1f; toAim.hasFixedDuration = true;
            toAim.AddCondition(AnimatorConditionMode.If, 0f, "Aim");
            var toEmpty = st.AddTransition(empty); toEmpty.hasExitTime = true; toEmpty.exitTime = 0.9f; toEmpty.duration = 0.15f; toEmpty.hasFixedDuration = true;
            toEmpty.AddCondition(AnimatorConditionMode.IfNot, 0f, "Aim");
        }

        static void Cond(AnimatorStateTransition t, float duration, params (string p, AnimatorConditionMode m)[] conds)
        {
            t.hasExitTime = false; t.duration = duration; t.hasFixedDuration = true;
            foreach (var (p, m) in conds) t.AddCondition(m, 0f, p);
        }
    }
}
