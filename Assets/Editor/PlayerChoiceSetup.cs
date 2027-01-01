using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// The man / woman choice (menu Wilds/Personajes/Elección hombre-mujer; can be run again):
    /// Ch02 with its soles on the ground and its contact shadow like Ch42, NetworkPlayerWoman as a variant of NetworkPlayer, the two
    /// portraits of the menu, and the references of NetworkMenu in the open scene.
    /// </summary>
    public static class PlayerChoiceSetup
    {
        const string Woman = "Assets/Prefabs/Characters/Ch02.prefab", Man = CharacterMovementTestSetup.VisualPrefab;
        const string Network = "Assets/Prefabs/Network/NetworkPlayer.prefab", NetworkWoman = "Assets/Prefabs/Network/NetworkPlayerWoman.prefab";
        const string Portraits = "Assets/Art/UI/Characters/";

        [MenuItem("Wilds/Personajes/Elección hombre-mujer")]
        public static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Leave Play mode first");
            Materials();
            float height;
            var visual = PrefabUtility.LoadPrefabContents(Woman);
            try { height = CharacterGrounding.Setup(visual, CharacterGrounding.Shadow()); PrefabUtility.SaveAsPrefabAsset(visual, Woman); }
            finally { PrefabUtility.UnloadPrefabContents(visual); }

            var man = PrefabUtility.LoadPrefabContents(Network);
            try { AnimationSetup.Refresh(man.GetComponent<Unity.Netcode.Components.NetworkAnimator>()); PrefabUtility.SaveAsPrefabAsset(man, Network); }
            finally { PrefabUtility.UnloadPrefabContents(man); }
            NetworkVariant();
            AddToNetworkList();

            Directory.CreateDirectory(Portraits); AssetDatabase.Refresh();
            var manPicture = Portrait(Man, "Hombre"); var womanPicture = Portrait(Woman, "Mujer");

            var menu = Object.FindFirstObjectByType<NetworkMenu>(FindObjectsInactive.Include);
            if (menu == null) throw new Exception("Open Main.unity first");
            var so = new SerializedObject(menu);
            so.FindProperty("womanVisual").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Woman);
            so.FindProperty("womanPlayer").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkWoman);
            so.FindProperty("manPortrait").objectReferenceValue = manPicture;
            so.FindProperty("womanPortrait").objectReferenceValue = womanPicture;
            so.FindProperty("blurShader").objectReferenceValue = Shader.Find("Hidden/Wilds/Menu Blur");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
            AssetDatabase.SaveAssets();
            return $"PlayerChoiceSetup: Ch02 stands at {height:F3}, hashes {Hash(Network)} / {Hash(NetworkWoman)}";
        }

        /// <summary>The same finish as Ch42: cloth that does not shine, relief, and hair and lashes cut out by their alpha.</summary>
        static void Materials()
        {
            const string folder = "Assets/Characters/Humans/Ch02/";
            var body = AssetDatabase.LoadAssetAtPath<Material>(folder + "Materials/Ch02_body.mat"); var hair = AssetDatabase.LoadAssetAtPath<Material>(folder + "Materials/Ch02_hair.mat");
            body.SetFloat("_Smoothness", 0.2f); hair.SetFloat("_Smoothness", 0.2f);
            body.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "Textures/Ch02_1001_Normal.png")); body.EnableKeyword("_NORMALMAP");
            hair.SetFloat("_AlphaClip", 1f); hair.SetFloat("_Cutoff", 0.4f); hair.SetFloat("_Cull", 0f); hair.EnableKeyword("_ALPHATEST_ON");
            hair.SetOverrideTag("RenderType", "TransparentCutout"); hair.renderQueue = 2450;
            EditorUtility.SetDirty(body); EditorUtility.SetDirty(hair);
        }

        static uint Hash(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Unity.Netcode.NetworkObject>().PrefabIdHash;

        /// <summary>The same player with the other body: whatever changes in NetworkPlayer reaches it by itself.</summary>
        static void NetworkVariant()
        {
            if (!File.Exists(NetworkWoman))
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Network));
                try { PrefabUtility.SaveAsPrefabAsset(instance, NetworkWoman); }
                finally { Object.DestroyImmediate(instance); }
            }
            var root = PrefabUtility.LoadPrefabContents(NetworkWoman);
            try
            {
                if (root.transform.Find("Ch02") == null) LegacyCharacterMigration.ReplacePlayerVisual(root, AssetDatabase.LoadAssetAtPath<GameObject>(Woman));
                if (!root.TryGetComponent(out SurvivorVoice voice)) voice = root.AddComponent<SurvivorVoice>();
                voice.woman = true;
                AnimationSetup.Refresh(root.GetComponent<Unity.Netcode.Components.NetworkAnimator>());
                PrefabUtility.SaveAsPrefabAsset(root, NetworkWoman);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.ImportAsset(NetworkWoman, ImportAssetOptions.ForceUpdate);
        }

        static void AddToNetworkList()
        {
            var list = AssetDatabase.LoadAssetAtPath<Unity.Netcode.NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkWoman);
            if (!list.Contains(prefab)) list.Add(new Unity.Netcode.NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
        }

        /// <summary>The whole body, standing at ease, on a transparent background: rendered once here, a plain picture in the game.</summary>
        static Texture2D Portrait(string prefab, string name)
        {
            const int w = 512, h = 1024, big = 2;
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(w * big, h * big, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var ambient = (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog);
            try
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), scene);
                root.transform.rotation = Quaternion.Euler(0f, 18f, 0f);
                var animator = root.GetComponentInChildren<Animator>();
                CannibalSetup.Sample(animator, AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/Player/Locomotion/Demo_Idle.anim"), 0.4f);
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = new Mesh(); skin.BakeMesh(mesh, true);
                    var still = new GameObject(skin.name); still.transform.SetParent(skin.transform, false);
                    still.AddComponent<MeshFilter>().sharedMesh = mesh;
                    still.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials; skin.forceRenderingOff = true;
                    foreach (var v in mesh.vertices) { float y = still.transform.TransformPoint(v).y; low = Mathf.Min(low, y); high = Mathf.Max(high, y); }
                }
                void Lamp(float pitch, float yaw, float power, Color color)
                {
                    var l = new GameObject("Lamp").AddComponent<Light>(); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(l.gameObject, scene);
                    l.type = LightType.Directional; l.intensity = power; l.color = color; l.transform.rotation = Quaternion.Euler(pitch, yaw, 0f); l.shadows = LightShadows.None;
                }
                Lamp(28f, 205f, 1.5f, new Color(1f, 0.95f, 0.88f)); Lamp(15f, 120f, 0.5f, new Color(0.75f, 0.85f, 1f)); Lamp(20f, 340f, 0.9f, new Color(0.85f, 0.92f, 1f));
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.42f, 0.43f, 0.45f); RenderSettings.fog = false;
                var cam = new GameObject("Camera").AddComponent<Camera>(); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
                cam.scene = scene; cam.cameraType = CameraType.Preview; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.clear;
                cam.fieldOfView = 20f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 30f; cam.targetTexture = rt; cam.allowHDR = false;
                float middle = (low + high) * 0.5f, tall = (high - low) * 1.06f;
                cam.transform.position = new Vector3(0f, middle + 0.12f, tall * 0.5f / Mathf.Tan(10f * Mathf.Deg2Rad)); cam.transform.LookAt(new Vector3(0f, middle, 0f));
                // the same picture over black and over white gives a clean edge, whatever the shaders write in the alpha
                var black = Shoot(cam, rt, Color.black); var white = Shoot(cam, rt, Color.white);
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float r = 0f, g = 0f, b = 0f, a = 0f;
                        for (int j = 0; j < big; j++)
                            for (int i = 0; i < big; i++)
                            {
                                int k = (y * big + j) * w * big + x * big + i; Color32 d = black[k], l = white[k];
                                a += 1f - Mathf.Clamp01((l.g - d.g) / 255f); r += d.r; g += d.g; b += d.b;
                            }
                        float n = a > 0.001f ? 1f / a : 0f;
                        px[y * w + x] = new Color32((byte)Mathf.Min(255f, r * n), (byte)Mathf.Min(255f, g * n), (byte)Mathf.Min(255f, b * n), (byte)(a * 255f / (big * big)));
                    }
                var picture = new Texture2D(w, h, TextureFormat.RGBA32, false); picture.SetPixels32(px); picture.Apply();
                File.WriteAllBytes(Portraits + name + ".png", picture.EncodeToPNG()); Object.DestroyImmediate(picture);
                cam.targetTexture = null;
            }
            finally
            {
                (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog) = ambient;
                EditorSceneManager.ClosePreviewScene(scene); Object.DestroyImmediate(rt);
            }
            string path = Portraits + name + ".png";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var im = (TextureImporter)AssetImporter.GetAtPath(path);
            im.textureType = TextureImporterType.Default; im.alphaIsTransparency = true; im.mipmapEnabled = false; im.wrapMode = TextureWrapMode.Clamp; im.maxTextureSize = 1024; im.npotScale = TextureImporterNPOTScale.None;
            var android = im.GetPlatformTextureSettings("Android"); android.overridden = true; android.maxTextureSize = 1024; android.format = TextureImporterFormat.ASTC_5x5; im.SetPlatformTextureSettings(android);
            im.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color32[] Shoot(Camera cam, RenderTexture rt, Color behind)
        {
            cam.backgroundColor = behind; cam.Render();
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); RenderTexture.active = null;
            var px = t.GetPixels32(); Object.DestroyImmediate(t);
            return px;
        }
    }
}
