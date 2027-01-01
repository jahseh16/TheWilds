// Run only in an isolated Unity 6000.3 project with URP installed.
// Copy this file into that project's Assets/Editor, then call Run in batch mode.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

public sealed class TollsImportSettings : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith("Assets/TollsInput/") && !assetPath.StartsWith("Assets/Characters/")) return;
        var importer = (ModelImporter)assetImporter;
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.materialImportMode = assetPath.StartsWith("Assets/TollsInput/")
            ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportStandard;
        importer.importCameras = false;
        importer.importLights = false;
        importer.isReadable = false;
        importer.optimizeGameObjects = false;
        importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
    }
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Characters/")) return;
        var importer = (TextureImporter)assetImporter;
        importer.maxTextureSize = 1024;
        importer.textureCompression = TextureImporterCompression.Compressed;
        string name = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
        if (name.Contains("normal") || name.Contains("nmap")) importer.textureType = TextureImporterType.NormalMap;
        else if (name.Contains("rough") || name.Contains("metal") || name.Contains("gloss") || name.EndsWith("_ao")) importer.sRGBTexture = false;
    }
}

public static class TollsCharacterImport
{
    [Serializable] public class Job { public string source, output, sha256; public bool loop, model; }
    [Serializable] public class Jobs { public Job[] jobs; }
    [Serializable] public class Result { public string source, sourceHash, output, take; public float seconds; public int curves; public bool human, loop; }
    [Serializable] public class Report { public List<Result> clips = new(); public List<string> avatars = new(); public int retargetChecks; }
    static readonly Report report = new();
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Import(string path) => AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
    static void Folder(string path) { Directory.CreateDirectory(path); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); }
    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        return args[Array.IndexOf(args, name) + 1];
    }
    public static void Run()
    {
        try
        {
            EditorSettings.serializationMode = SerializationMode.ForceText;
            var jobs = JsonUtility.FromJson<Jobs>(File.ReadAllText(Argument("--jobs"))).jobs;
            foreach (var job in jobs.Where(j => !j.model)) Extract(job);
            foreach (var job in jobs.Where(j => j.model)) Character(job);
            AssetDatabase.SaveAssets();
            // Remove the last source and verify all clips survive without any FBX dependency.
            Check(!AssetDatabase.IsValidFolder("Assets/TollsInput"), "Animation input was not removed");
            foreach (var r in report.clips)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(r.output);
                Check(clip != null && clip.humanMotion && clip.length > 0, "Invalid independent clip " + r.output);
                Check(AssetDatabase.GetDependencies(r.output, true).All(p => p == r.output), "Source dependency " + r.output);
            }
            Retarget();
            File.WriteAllText("import-report.json", JsonUtility.ToJson(report, true));
            Debug.Log($"TOLLS PASS {report.clips.Count} independent Humanoid clips, {report.avatars.Count} valid avatars, {report.retargetChecks} retarget checks");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(2); }
    }
    public static void Validate()
    {
        try
        {
            JsonUtility.FromJsonOverwrite(File.ReadAllText("import-report.json"), report);
            foreach (string path in report.avatars)
            {
                Import(path);
                var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
                Check(avatar != null && avatar.isHuman && avatar.isValid, "Externalized avatar invalid " + path);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Check(renderer.sharedMesh != null, "Missing mesh " + path);
                    foreach (var material in renderer.sharedMaterials)
                    {
                        Check(material != null && material.shader.name == "Universal Render Pipeline/Lit", "Missing URP material " + path);
                        var texture = material.GetTexture("_BaseMap");
                        Check(texture != null && !AssetDatabase.GetAssetPath(texture).EndsWith(".fbx"), "Missing external color texture " + path);
                    }
                }
            }
            foreach (var result in report.clips)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(result.output);
                Check(clip != null && clip.humanMotion && clip.length > 0, "Invalid clip " + result.output);
                Check(AssetDatabase.GetDependencies(result.output, true).All(p => p == result.output), "Clip dependency " + result.output);
            }
            report.retargetChecks = 0;
            Retarget();
            File.WriteAllText("import-report.json", JsonUtility.ToJson(report, true));
            Debug.Log($"TOLLS FINAL PASS {report.clips.Count} independent Humanoid clips, {report.avatars.Count} externalized valid avatars, {report.retargetChecks} retarget checks");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(2); }
    }
    static void Extract(Job job)
    {
        Folder("Assets/TollsInput");
        const string input = "Assets/TollsInput/Source.fbx";
        File.Copy(job.source, input, true);
        Import(input);
        var importer = (ModelImporter)AssetImporter.GetAtPath(input);
        var takes = importer.defaultClipAnimations;
        var take = job.source.Contains("Ch11_nonPBR@")
            ? takes.FirstOrDefault(t => t.takeName.Contains("mixamo.com")) : takes.Single();
        Check(take != null, "Missing take in " + job.source);
        take.name = Path.GetFileNameWithoutExtension(job.output);
        take.loopTime = job.loop;
        take.loopPose = false;
        importer.clipAnimations = new[] { take };
        importer.SaveAndReimport();
        var avatar = AssetDatabase.LoadAllAssetsAtPath(input).OfType<Avatar>().FirstOrDefault();
        Check(avatar != null && avatar.isValid && avatar.isHuman, "Invalid source avatar " + job.source);
        var source = AssetDatabase.LoadAllAssetsAtPath(input).OfType<AnimationClip>()
            .Single(c => !c.name.StartsWith("__preview__"));
        Check(source.humanMotion, "Non-Humanoid source clip " + job.source);
        Folder(Path.GetDirectoryName(job.output));
        if (AssetDatabase.LoadMainAssetAtPath(job.output) != null) AssetDatabase.DeleteAsset(job.output);
        var copy = Object.Instantiate(source);
        copy.name = take.name;
        copy.hideFlags = HideFlags.None;
        AssetDatabase.CreateAsset(copy, job.output);
        report.clips.Add(new Result { source=Path.GetFileName(job.source), sourceHash=job.sha256,
            output=job.output, take=take.takeName, seconds=copy.length,
            curves=AnimationUtility.GetCurveBindings(copy).Length, human=copy.humanMotion, loop=job.loop });
        Debug.Log("TOLLS CLIP " + job.output + " " + copy.length + "s");
        AssetDatabase.SaveAssets();
        AssetDatabase.DeleteAsset("Assets/TollsInput");
        EditorUtility.UnloadUnusedAssetsImmediate();
    }
    static void Character(Job job)
    {
        Folder(Path.GetDirectoryName(job.output));
        File.Copy(job.source, job.output, true);
        Import(job.output);
        var importer = (ModelImporter)AssetImporter.GetAtPath(job.output);
        importer.importAnimation = false;
        importer.SaveAndReimport();
        var avatar = AssetDatabase.LoadAllAssetsAtPath(job.output).OfType<Avatar>().FirstOrDefault();
        Check(avatar != null && avatar.isValid && avatar.isHuman, "Invalid character avatar " + job.output);
        report.avatars.Add(job.output);
        // Embedded textures become shared external textures with mobile import settings.
        string textures = Path.GetDirectoryName(job.output) + "/Textures";
        Folder(textures);
        importer.ExtractTextures(textures);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Materials(job.output, textures);
        Debug.Log("TOLLS AVATAR " + job.output);
        EditorUtility.UnloadUnusedAssetsImmediate();
    }
    static void Materials(string model, string textures)
    {
        string folder = Path.GetDirectoryName(model) + "/Materials";
        Folder(folder);
        var importer = (ModelImporter)AssetImporter.GetAtPath(model);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        Check(shader != null, "URP Lit unavailable");
        foreach (var source in AssetDatabase.LoadAllAssetsAtPath(model).OfType<Material>())
        {
            string path = folder + "/" + source.name + ".mat";
            var material = new Material(shader) { name = source.name };
            var baseTexture = source.mainTexture;
            if (baseTexture != null)
            {
                string external = Directory.GetFiles(textures).FirstOrDefault(p =>
                    !p.EndsWith(".meta") && Path.GetFileNameWithoutExtension(p) == baseTexture.name);
                if (external != null) baseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(external);
                material.SetTexture("_BaseMap", baseTexture);
            }
            // Survivalist textures are external and are supplied next to the source model.
            if (baseTexture == null)
            {
                string key = source.name.Replace("Mat_", "T_");
                var candidates = Directory.GetFiles(textures,"*",SearchOption.AllDirectories)
                    .Where(p => !p.EndsWith(".meta") && (p.Contains("_color") || p.Contains("_albedo"))).ToArray();
                string family = key.Replace("_1", "1").Replace("_2", "2").Replace("_3", "3");
                var match = candidates.FirstOrDefault(p => Path.GetFileName(p).StartsWith(family + "_", StringComparison.OrdinalIgnoreCase));
                if (match != null) material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(match));
            }
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(material, path);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(source), material);
        }
        importer.SaveAndReimport();
    }
    static void Retarget()
    {
        foreach (string path in report.avatars)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            try
            {
                var animator = instance.GetComponent<Animator>();
                Check(animator != null && animator.avatar.isValid && animator.isHuman, "No working Animator " + path);
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var result in report.clips)
                {
                    var graph = PlayableGraph.Create("Tolls retarget check");
                    try
                    {
                        var playable = AnimationClipPlayable.Create(graph, AssetDatabase.LoadAssetAtPath<AnimationClip>(result.output));
                        var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
                        output.SetSourcePlayable(playable);
                        graph.Play();
                        playable.SetTime(result.seconds * .25f);
                        graph.Evaluate(0);
                        var bone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                        Check(bone != null && float.IsFinite(bone.position.x), "Invalid retarget " + result.output);
                        playable.SetTime(result.seconds * .75f);
                        graph.Evaluate(0);
                        Check(float.IsFinite(bone.position.x), "Invalid sampled pose " + result.output);
                        report.retargetChecks++;
                    }
                    finally { graph.Destroy(); }
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }
    }
}
