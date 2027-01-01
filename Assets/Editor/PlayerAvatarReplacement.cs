using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Wilds.Gameplay;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;

namespace Wilds.EditorTools
{
    // Applies only to the newly approved model. Other character import settings are untouched.
    sealed class Ch42ImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if(assetPath!=PlayerAvatarReplacement.Model) return;
            var importer=(ModelImporter)assetImporter;
            importer.animationType=ModelImporterAnimationType.Human;
            importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation=false;
            importer.importCameras=false;importer.importLights=false;importer.isReadable=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
        }
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith(PlayerAvatarReplacement.Folder+"/Textures/"))return;
            var importer=(TextureImporter)assetImporter;
            importer.maxTextureSize=1024;importer.textureCompression=TextureImporterCompression.Compressed;
            string name=Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            if(name.Contains("normal"))importer.textureType=TextureImporterType.NormalMap;
            else if(name.Contains("specular")||name.Contains("gloss"))importer.sRGBTexture=false;
        }
    }
    public static class PlayerAvatarReplacement
    {
        public const string Folder="Assets/Characters/Player/Ch42";
        public const string Model=Folder+"/Ch42_nonPBR.fbx";
        const string Military="Assets/Characters/Player/Survivalist";
        const string MilitaryPrefab="Assets/Prefabs/Characters/Survivalist.prefab";
        const string Network="Assets/Prefabs/Network/NetworkPlayer.prefab";
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        static void Import(string path)=>AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
        static void MakeFolder(string path){Directory.CreateDirectory(path);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);}
        public static void Run()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode,"Stop Play Mode before replacing the avatar");
            string source=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Descargas/TOLLS/nuevo-perzonaje/Ch42_nonPBR.fbx");
            Check(File.Exists(source),"New model not found");
            MakeFolder(Folder);
            File.Copy(source,Model,true);Import(Model);
            ValidateAvatar();
            string textures=Folder+"/Textures";MakeFolder(textures);MakeFolder(Folder+"/Materials");
            var importer=(ModelImporter)AssetImporter.GetAtPath(Model);
            importer.ExtractTextures(textures);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var shader=Shader.Find("Universal Render Pipeline/Lit");Check(shader!=null,"Missing URP Lit");
            foreach(var original in AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Material>())
            {
                var color=original.mainTexture;
                Check(color!=null,"Missing source color texture "+original.name);
                string colorPath=Directory.GetFiles(textures).Single(p=>!p.EndsWith(".meta")&&Path.GetFileNameWithoutExtension(p)==color.name);
                var material=new Material(shader){name=original.name};
                material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath));
                material.SetFloat("_Smoothness",.2f);
                string normal=Directory.GetFiles(textures).FirstOrDefault(p=>!p.EndsWith(".meta")&&Path.GetFileNameWithoutExtension(p)==color.name.Replace("Diffuse","Normal"));
                if(normal!=null){material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normal));material.EnableKeyword("_NORMALMAP");}
                if(original.name.IndexOf("hair",StringComparison.OrdinalIgnoreCase)>=0)
                {material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",.4f);material.SetFloat("_Cull",0);material.EnableKeyword("_ALPHATEST_ON");material.SetOverrideTag("RenderType","TransparentCutout");material.renderQueue=2450;}
                string path=Folder+"/Materials/"+original.name+".mat";
                Check(!File.Exists(path),"New material already exists. Review before repeating import "+path);
                AssetDatabase.CreateAsset(material,path);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(original),material);
            }
            importer.SaveAndReimport();AssetDatabase.SaveAssets();
            Finish();
        }
        public static void Finish()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode,"Stop Play Mode before replacing the avatar");
            ValidateAvatar();
            // Only strips embedded images after verifying identical external image hashes.
            var info=new ProcessStartInfo("/usr/bin/python3","Tools/CharacterImport/externalize.py "+Folder)
                {UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Directory.GetCurrentDirectory()};
            using(var process=Process.Start(info))
            {
                string output=process.StandardOutput.ReadToEnd(),errors=process.StandardError.ReadToEnd();process.WaitForExit();
                Check(process.ExitCode==0,"Externalization failed "+errors);Debug.Log(output);
            }
            Import(Model);ValidateAvatar();
            var prefab=CharacterMovementTestSetup.BuildPlayerVisual();
            Check(prefab!=null,"Could not create new player visual");
            var network=PrefabUtility.LoadPrefabContents(Network);
            try{LegacyCharacterMigration.ReplacePlayerVisual(network);PrefabUtility.SaveAsPrefabAsset(network,Network);}
            finally{PrefabUtility.UnloadPrefabContents(network);}
            var main=EditorSceneManager.OpenScene("Assets/Scenes/Main.unity",OpenSceneMode.Single);
            var player=Object.FindFirstObjectByType<Wilds.PlayerController>(FindObjectsInactive.Include);
            Check(player!=null,"Main player missing");
            LegacyCharacterMigration.ReplacePlayerVisual(player.gameObject);
            Check(EditorSceneManager.SaveScene(main),"Main save failed");
            var scene=EditorSceneManager.OpenScene(CharacterMovementTestSetup.ScenePath,OpenSceneMode.Single);
            var test=Object.FindFirstObjectByType<HumanoidMovementTest>(FindObjectsInactive.Include);
            Check(test!=null && test.models.Length==5,"Movement test missing");
            var old=test.models[0];
            var replacement=(GameObject)PrefabUtility.InstantiatePrefab(prefab,old.transform.parent);
            replacement.name=prefab.name;replacement.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
            replacement.SetActive(old.activeSelf);test.models[0]=replacement;
            test.characterMenu.options[0].text="Ch42";test.characterMenu.RefreshShownValue();
            if(test.status!=null)test.status.text=test.status.text.Replace("Survivalist","Ch42");
            Object.DestroyImmediate(old);EditorUtility.SetDirty(test);EditorUtility.SetDirty(test.characterMenu);
            Check(EditorSceneManager.SaveScene(scene),"Test scene save failed");
            AssetDatabase.SaveAssets();
            foreach(string path in new[]{"Assets/Scenes/Main.unity",Network,CharacterMovementTestSetup.ScenePath})
                foreach(string dependency in AssetDatabase.GetDependencies(path,true))
                    Check(!dependency.StartsWith(Military+"/")&&dependency!=MilitaryPrefab,"Military asset still used "+dependency);
            Check(AssetDatabase.DeleteAsset(MilitaryPrefab),"Could not remove military prefab");
            Check(AssetDatabase.DeleteAsset(Military),"Could not remove military model and materials");
            AssetDatabase.SaveAssets();
            Debug.Log("CH42 REPLACEMENT PASS Humanoid valid, URP materials, scenes and network migrated, Survivalist assets removed");
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorApplication.isPlaying=true;
        }
        static void ValidateAvatar()
        {
            var avatar=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Avatar>().FirstOrDefault();
            Check(avatar!=null&&avatar.isValid&&avatar.isHuman,"Ch42 Humanoid avatar invalid");
        }
    }
}
