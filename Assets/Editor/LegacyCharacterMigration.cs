using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    // Explicit operation after approval of Tools/CharacterMovement/LEGACY_CHARACTER_REVIEW.md.
    // Keeps the player roots, gameplay components and NetworkPlayer prefab GUID.
    public static class LegacyCharacterMigration
    {
        [Serializable] class Entry { public string path, guid; }
        [Serializable] class Audit { public Entry[] items; }
        const string Main = "Assets/Scenes/Main.unity";
        const string Network = "Assets/Prefabs/Network/NetworkPlayer.prefab";
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        public static void Run()
        {
            try { Migrate(); EditorApplication.Exit(0); }
            catch(Exception error) { Debug.LogException(error); EditorApplication.Exit(2); }
        }
        public static void Migrate()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode before migrating");
            {
                var audit = JsonUtility.FromJson<Audit>("{\"items\":" + File.ReadAllText("Tools/CharacterMovement/legacy-audit.json") + "}").items;
                Check(audit.Length == 43, "Expected the approved 43-asset audit");
                foreach (var row in audit)
                {
                    Check(!row.path.StartsWith("Assets/Characters/") && !row.path.StartsWith("Assets/Animations/"), "Protected asset " + row.path);
                    Check(AssetDatabase.AssetPathToGUID(row.path) == row.guid, "Audit changed " + row.path);
                }
                Check(AssetDatabase.LoadAssetAtPath<GameObject>(CharacterMovementTestSetup.VisualPrefab) != null, "Prepare and verify test prefabs first");
                string networkGuid = AssetDatabase.AssetPathToGUID(Network);
                var root = PrefabUtility.LoadPrefabContents(Network);
                try
                {
                    var components = root.GetComponents<Component>().Select(c => c.GetType().FullName).ToArray();
                    ReplacePlayerVisual(root);
                    Check(components.SequenceEqual(root.GetComponents<Component>().Select(c=>c.GetType().FullName)), "Network root components changed");
                    PrefabUtility.SaveAsPrefabAsset(root, Network);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                Check(AssetDatabase.AssetPathToGUID(Network)==networkGuid, "Network prefab GUID changed");
                var scene = EditorSceneManager.OpenScene(Main, OpenSceneMode.Single);
                var player = Object.FindFirstObjectByType<Wilds.PlayerController>(FindObjectsInactive.Include);
                Check(player != null && player.gameObject.scene == scene, "Main player not found");
                var playerPosition = player.transform.position;
                var playerRotation = player.transform.rotation;
                ReplacePlayerVisual(player.gameObject);
                Check(player.transform.position==playerPosition && player.transform.rotation==playerRotation, "Player root moved");
                EditorSceneManager.MarkSceneDirty(scene);
                Check(EditorSceneManager.SaveScene(scene), "Could not save Main");
                AssetDatabase.SaveAssets();
                var oldGuids = audit.Select(a=>a.guid).ToHashSet();
                foreach(var file in new[]{Main,Network})
                    foreach(var dependency in AssetDatabase.GetDependencies(file,true))
                        Check(!oldGuids.Contains(AssetDatabase.AssetPathToGUID(dependency)), "Still referenced " + dependency + " in " + file);
                // All references have been migrated before deleting any old asset.
                foreach(var row in audit) Check(AssetDatabase.DeleteAsset(row.path), "Failed deletion " + row.path);
                foreach(var directory in audit.Select(r=>Path.GetDirectoryName(r.path)).Distinct().OrderByDescending(s=>s.Length))
                {
                    var path=directory;
                    while(path.StartsWith("Assets/Art/") && Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                    { AssetDatabase.DeleteAsset(path); path=Path.GetDirectoryName(path); }
                }
                AssetDatabase.SaveAssets();
                Check(AssetDatabase.FindAssets("t:AnimationClip",new[]{"Assets/Animations"}).Length==28,"New clips altered");
                Debug.Log("LEGACY MIGRATION PASS 43 assets retired, Player and NetworkPlayer use the active Humanoid, gameplay roots preserved");
                EditorSceneManager.OpenScene(CharacterMovementTestSetup.ScenePath, OpenSceneMode.Single);
            }
        }
        internal static void ReplacePlayerVisual(GameObject root, GameObject with = null)
        {
            var driver=root.GetComponent<Wilds.AvatarAnimator>();
            Check(driver!=null && driver.animator!=null,"Missing old animator on " + root.name);
            var oldAnimator=driver.animator;
            Transform visual=oldAnimator.transform;
            while(visual.parent!=root.transform) { visual=visual.parent;Check(visual!=null,"Old visual outside player"); }
            var prefab=with!=null?with:AssetDatabase.LoadAssetAtPath<GameObject>(CharacterMovementTestSetup.VisualPrefab);
            var replacement=(GameObject)PrefabUtility.InstantiatePrefab(prefab,root.transform);
            replacement.name=prefab.name;
            replacement.transform.localPosition=Vector3.zero;
            replacement.transform.localRotation=Quaternion.identity;
            var animator=replacement.GetComponentInChildren<Animator>(true);
            // Root references are held by AvatarAnimator and NetworkAnimator. Preserve other gameplay references.
            foreach(var component in root.GetComponents<Component>())
            {
                if(component==null)continue;
                var serialized=new SerializedObject(component);
                var property=serialized.GetIterator();
                while(property.Next(true))
                    if(property.propertyType==SerializedPropertyType.ObjectReference && property.objectReferenceValue==oldAnimator)
                        property.objectReferenceValue=animator;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            driver.animator=animator;
            var network=root.GetComponent<Unity.Netcode.Components.NetworkAnimator>();
            if(network!=null)
            {
                network.Animator=animator;
                typeof(Unity.Netcode.Components.NetworkAnimator).GetMethod("OnValidate",BindingFlags.NonPublic|BindingFlags.Instance)?.Invoke(network,null);
                EditorUtility.SetDirty(network);
            }
            Object.DestroyImmediate(visual.gameObject);
            Check(driver.animator!=null && driver.animator.avatar.isHuman,"New animator invalid");
            EditorUtility.SetDirty(driver);
        }
    }
}
