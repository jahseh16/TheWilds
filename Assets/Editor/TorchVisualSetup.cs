using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    // Explicit authoring command. Never opens, regenerates or saves Main.
    public static class TorchVisualSetup
    {
        const string OldTorch = "Assets/Prefabs/Cannibals/Torch.prefab";
        const string Giant = "Assets/Art/Weapons/GiantTorch/GiantTorch.fbx";
        const string Craft = "Assets/Art/Weapons/CraftTorch/CraftTorch.fbx";
        const string PlayerDir = "Assets/Prefabs/Weapons";

        public static string Inspect()
        {
            var sb = new StringBuilder();
            foreach (string path in new[] { Giant, Craft })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) throw new InvalidOperationException("Missing model " + path);
                foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    var b = mf.GetComponent<Renderer>().bounds;
                    sb.AppendLine(mf.name + " tris=" + mf.sharedMesh.GetIndexCount(0) / 3 + " bounds=" + b.size +
                        " material=" + mf.GetComponent<Renderer>().sharedMaterial.name);
                }
            }
            return sb.ToString();
        }

        public static void PrepareReview()
        {
            Debug.Log(Prepare());
            BeginReview();
        }

        public static void BeginReview()
        {
            // An unsaved, empty test scene avoids loading world simulation in Play Mode.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("ReviewCamera", typeof(Camera), typeof(AudioListener));
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(0.15f, 1.65f, -3.1f);
            cam.transform.LookAt(new Vector3(0, 1.8f, 0));
            var lamp = new GameObject("Sun").AddComponent<Light>();
            lamp.type = LightType.Directional;
            RenderSettings.sun = lamp;
            var clock = new GameObject("ReviewClock").AddComponent<TimeOfDay>();
            clock.sun = lamp;
            clock.skyMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Sky.mat");
            clock.running = false;
            clock.time = TimeOfDay.MomentTimes[4];
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "ReviewFloor";
            floor.transform.localScale = Vector3.one * 2;
            floor.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Prefabs/Characters/TestFloor.mat");
        }

        [MenuItem("Wilds/Armas/Preparar antorchas importadas")]
        public static void PrepareMenu() => Debug.Log(Prepare());

        public static string Prepare()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Exit Play first.");
            string mainHash = Hash("Assets/Scenes/Main.unity");
            Directory.CreateDirectory(PlayerDir);
            // These states describe appearances. Burning is provided by a separate effect.
            MakePlayer("PlayerTorch_Fresh", Giant, "GiantTorch_01", 0.85f / 1.3f);
            MakePlayer("PlayerTorch_Used", Giant, "GiantTorch_02", 0.85f / 1.3f);
            MakePlayer("PlayerTorch_Charred", Giant, "GiantTorch_03", 0.85f / 1.3f);

            var root = PrefabUtility.LoadPrefabContents(OldTorch);
            try
            {
                // Preserve root identity, particles, renderers, materials and FireFlicker.
                // The leader prefab already nests this root at its measured hand grip.
                foreach (string old in new[] { "Handle", "Wrap", "GiantTorchVisual", "LeaderTorchVisual", "LightAnchor" })
                {
                    var child = root.transform.Find(old);
                    if (child != null) Object.DestroyImmediate(child.gameObject);
                }
                var visual = Visual(root, Craft, null, "LeaderTorchVisual", 0.90f / 0.85f);
                var fire = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name.StartsWith("FireSocket"));
                root.transform.Find("Flames").position = fire.position;
                root.transform.Find("Sparks").position = fire.position + Vector3.up * 0.05f;
                var anchor = new GameObject("LightAnchor").transform;
                anchor.SetParent(root.transform, false);
                anchor.position = fire.position + Vector3.up * 0.15f;
                root.transform.Find("Light").position = anchor.position;
                PrefabUtility.SaveAsPrefabAsset(root, OldTorch);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            if (mainHash != Hash("Assets/Scenes/Main.unity")) throw new InvalidOperationException("Main changed.");
            return "Leader uses CraftTorch at 0.90 m. Three human variants from GiantTorch at 0.85 m. Original fire retained. Main unchanged.";
        }

        static void MakePlayer(string name, string source, string child, float scale)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(name);
                SceneManager.MoveGameObjectToScene(root, scene);
                Visual(root, source, child, "Visual", scale);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerDir + "/" + name + ".prefab");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static GameObject Visual(GameObject root, string path, string childName, string name, float scale)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var copy = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.scene);
            PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var selected = childName == null ? copy.transform : copy.GetComponentsInChildren<Transform>(true).Single(t => t.name == childName);
            // Preserve the imported FBX basis and unit conversion, then reset the grip position.
            selected.SetParent(root.transform, true);
            selected.localPosition = Vector3.zero;
            selected.localScale *= scale;
            selected.name = name;
            var result = selected.gameObject;
            if (copy != result) Object.DestroyImmediate(copy);
            foreach (var r in result.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (r.sharedMaterial == null || r.sharedMaterial.shader.name != "Universal Render Pipeline/Lit")
                    throw new InvalidOperationException("Expected staged URP Lit material on " + r.name);
            }
            return result;
        }

        static string Hash(string file) => Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(file)));
    }
}
