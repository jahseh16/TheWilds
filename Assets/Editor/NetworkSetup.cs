using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Multijugador -> Configurar escena: turns Island2_Pines into the co-op setup.
    ///  1. The scene's Player becomes the prefab Assets/Prefabs/Network/NetworkPlayer.prefab with NetworkObject,
    ///     NetworkTransform and NetworkAnimator (both owner authority) and NetworkPlayer; its gameplay components are saved
    ///     disabled (NetworkPlayer enables them on spawn). The scene Player is removed: every survivor is spawned by Netcode.
    ///  2. A NetworkManager (Unity Transport, connection approval, 30 Hz tick) with that prefab as the Player Prefab.
    ///  3. The room menu (NetworkMenu), with the old Player position as the spawn spot.
    ///  4. The scene camera's CameraRig starts disabled with no target, so it keeps its authored view behind the menu.
    /// Safe to run again: it reuses what already exists.
    /// </summary>
    public static class NetworkSetup
    {
        const string PrefabDir = "Assets/Prefabs/Network";
        const string PrefabPath = PrefabDir + "/NetworkPlayer.prefab";

        [MenuItem("Wilds/Multijugador/Configurar escena")]
        public static void Setup()
        {
            var scene = EditorSceneManager.GetActiveScene();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var scenePlayer = Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            Vector3 spawn = new Vector3(560f, 3f, 150f); float yaw = 0f;

            if (scenePlayer != null && !PrefabUtility.IsPartOfPrefabInstance(scenePlayer.gameObject))
            {
                var go = scenePlayer.gameObject;
                spawn = go.transform.position; yaw = go.transform.eulerAngles.y;
                prefab = MakePrefab(go);
                Undo.DestroyObjectImmediate(go);
            }
            else if (scenePlayer != null) { spawn = scenePlayer.transform.position; yaw = scenePlayer.transform.eulerAngles.y; Undo.DestroyObjectImmediate(PrefabUtility.GetOutermostPrefabInstanceRoot(scenePlayer.gameObject)); }
            if (prefab == null) { Debug.LogError("[Red] No hay Player en la escena ni prefab en " + PrefabPath); return; }

            // NetworkManager
            var nm = Object.FindAnyObjectByType<NetworkManager>(FindObjectsInactive.Include);
            if (nm == null)
            {
                var go = new GameObject("NetworkManager");
                Undo.RegisterCreatedObjectUndo(go, "NetworkManager");
                nm = go.AddComponent<NetworkManager>();
            }
            var utp = nm.GetComponent<UnityTransport>();
            if (utp == null) utp = nm.gameObject.AddComponent<UnityTransport>();
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.PlayerPrefab = prefab;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.NetworkConfig.TickRate = 30;
            utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
            utp.ConnectTimeoutMS = 1000; utp.MaxConnectAttempts = 10;   // a wrong IP gives up after ~10 s, not a minute
            EditorUtility.SetDirty(nm); EditorUtility.SetDirty(utp);

            // room menu
            var menu = Object.FindAnyObjectByType<NetworkMenu>(FindObjectsInactive.Include);
            if (menu == null)
            {
                var go = new GameObject("NetworkMenu");
                Undo.RegisterCreatedObjectUndo(go, "NetworkMenu");
                menu = go.AddComponent<NetworkMenu>();
            }
            var so = new SerializedObject(menu);
            so.FindProperty("network").objectReferenceValue = nm;
            so.FindProperty("hud").objectReferenceValue = Object.FindAnyObjectByType<TouchUI>(FindObjectsInactive.Include);
            if (scenePlayer != null)
            {
                so.FindProperty("spawnCenter").vector3Value = spawn;
                so.FindProperty("spawnYaw").floatValue = yaw;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            // scene objects that pointed at the old Player wait for the local survivor (NetworkPlayer binds them)
            var rig = Object.FindAnyObjectByType<CameraRig>(FindObjectsInactive.Include);
            if (rig != null) { Undo.RecordObject(rig, "CameraRig"); rig.target = null; rig.enabled = false; }
            var hud = Object.FindAnyObjectByType<TouchUI>(FindObjectsInactive.Include);
            if (hud != null) { Undo.RecordObject(hud, "TouchUI"); hud.actions = null; }
            var build = Object.FindAnyObjectByType<BuildSystem>(FindObjectsInactive.Include);
            if (build != null) { Undo.RecordObject(build, "BuildSystem"); build.player = null; }

            AddCombat(prefab);
            BuildRange(Object.FindAnyObjectByType<NetworkMenu>(FindObjectsInactive.Include));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Red] Escena lista: NetworkManager + NetworkMenu, prefab " + PrefabPath + ", aparición en " + spawn);
        }

        const string FxDir = "Assets/Art/Generated/FX";

        /// <summary>Wilds -> Multijugador -> Añadir combate: vida + disparo en el prefab y el campo de tiro en la escena.</summary>
        [MenuItem("Wilds/Multijugador/Añadir combate (vida, disparos, campo de tiro)")]
        public static void SetupCombat()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("[Red] Falta " + PrefabPath + ": usa antes Configurar escena"); return; }
            AddCombat(prefab);
            BuildRange(Object.FindAnyObjectByType<NetworkMenu>(FindObjectsInactive.Include));
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Red] Combate listo: PlayerHealth + PlayerShooter en el prefab, campo de tiro en la escena");
        }

        static void AddCombat(GameObject prefab)
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var health = root.GetComponent<PlayerHealth>(); if (health == null) health = root.AddComponent<PlayerHealth>();
                var shooter = root.GetComponent<PlayerShooter>(); if (shooter == null) shooter = root.AddComponent<PlayerShooter>();
                var so = new SerializedObject(shooter);
                so.FindProperty("weapons").objectReferenceValue = root.GetComponent<WeaponSystem>();
                so.FindProperty("actions").objectReferenceValue = root.GetComponent<PlayerActions>();
                so.FindProperty("health").objectReferenceValue = health;
                so.FindProperty("player").objectReferenceValue = root.GetComponent<NetworkPlayer>();
                so.FindProperty("fxMaterial").objectReferenceValue = FxMaterial();
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>URP Particles/Unlit, additive, with the built-in soft particle dot: muzzle flash, tracer and spark.</summary>
        static Material FxMaterial()
        {
            string path = FxDir + "/ShotFx.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            if (!AssetDatabase.IsValidFolder("Assets/Art/Generated")) AssetDatabase.CreateFolder("Assets/Art", "Generated");
            if (!AssetDatabase.IsValidFolder(FxDir)) AssetDatabase.CreateFolder("Assets/Art/Generated", "FX");
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);              // transparent, additive
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material TargetMaterial()
        {
            string path = FxDir + "/ShootingTarget.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", new Color(0.86f, 0.80f, 0.68f));
            m.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Three practice targets 14 m in front of the spawn spot, on the ground (rebuilt when run again).</summary>
        static void BuildRange(NetworkMenu menu)
        {
            var old = GameObject.Find("CampoDeTiro");
            if (old != null) Undo.DestroyObjectImmediate(old);
            Vector3 c = new Vector3(560f, 3f, 150f); float yaw = 0f;
            if (menu != null)
            {
                var so = new SerializedObject(menu);
                c = so.FindProperty("spawnCenter").vector3Value; yaw = so.FindProperty("spawnYaw").floatValue;
            }
            var range = new GameObject("CampoDeTiro");
            Undo.RegisterCreatedObjectUndo(range, "CampoDeTiro");
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var mat = TargetMaterial();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = c + rot * new Vector3((i - 1) * 3.5f, 0f, 14f);
                var ter = Terrain.activeTerrain;
                if (ter != null) p.y = ter.SampleHeight(p) + ter.transform.position.y;
                var t = new GameObject("Diana " + (i + 1));
                t.transform.SetParent(range.transform, false);
                t.transform.SetPositionAndRotation(p, rot * Quaternion.Euler(0f, 180f, 0f));   // faces the spawn spot
                var pivot = new GameObject("Pivot").transform; pivot.SetParent(t.transform, false);
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Poste"; post.transform.SetParent(pivot, false);
                post.transform.localPosition = new Vector3(0f, 0.55f, 0f); post.transform.localScale = new Vector3(0.12f, 0.55f, 0.12f);
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Cuerpo"; body.transform.SetParent(pivot, false);
                body.transform.localPosition = new Vector3(0f, 1.45f, 0f); body.transform.localScale = new Vector3(0.55f, 0.5f, 0.3f);
                foreach (var r in new[] { post.GetComponent<Renderer>(), body.GetComponent<Renderer>() }) r.sharedMaterial = mat;
                var lgo = new GameObject("Puntos"); lgo.transform.SetParent(t.transform, false);
                lgo.transform.localPosition = new Vector3(0f, 2.25f, 0f); lgo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                var tm = lgo.AddComponent<TextMesh>(); tm.font = font; tm.fontSize = 48; tm.characterSize = 0.04f;
                tm.anchor = TextAnchor.LowerCenter; tm.alignment = TextAlignment.Center; tm.text = "0 / 100";
                var lr = lgo.GetComponent<MeshRenderer>(); lr.sharedMaterial = font.material;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var st = t.AddComponent<ShootingTarget>();
                st.Id = i;
                var sso = new SerializedObject(st);
                sso.FindProperty("pivot").objectReferenceValue = pivot;
                sso.FindProperty("label").objectReferenceValue = tm;
                var arr = sso.FindProperty("flashRenderers"); arr.arraySize = 2;
                arr.GetArrayElementAtIndex(0).objectReferenceValue = post.GetComponent<Renderer>();
                arr.GetArrayElementAtIndex(1).objectReferenceValue = body.GetComponent<Renderer>();
                sso.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static GameObject MakePrefab(GameObject player)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs")) AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder(PrefabDir)) AssetDatabase.CreateFolder("Assets/Prefabs", "Network");

            // work on a copy so the scene object stays untouched until it is removed
            var copy = Object.Instantiate(player);
            copy.name = "NetworkPlayer";
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                if (copy.GetComponent<NetworkObject>() == null) copy.AddComponent<NetworkObject>();

                var nt = copy.GetComponent<NetworkTransform>(); if (nt == null) nt = copy.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;   // each player moves its own survivor, no input lag
                nt.SyncRotAngleX = false; nt.SyncRotAngleZ = false;           // the body only turns around Y
                nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
                nt.InLocalSpace = false;
                nt.Interpolate = true;

                var avatar = copy.GetComponent<AvatarAnimator>();
                var na = copy.GetComponent<NetworkAnimator>(); if (na == null) na = copy.AddComponent<NetworkAnimator>();
                na.AuthorityMode = NetworkAnimator.AuthorityModes.Owner;
                if (avatar != null) { na.Animator = avatar.animator; avatar.netAnimator = na; }

                var pc = copy.GetComponent<PlayerController>();
                var pa = copy.GetComponent<PlayerActions>();
                var ws = copy.GetComponent<WeaponSystem>();
                // scene references cannot live in a prefab: NetworkPlayer binds them on spawn
                pc.input = null; pc.rig = null;
                pa.input = null; pa.inventory = null;
                if (ws != null)
                {
                    var wso = new SerializedObject(ws);
                    wso.FindProperty("rig").objectReferenceValue = null;
                    wso.FindProperty("actions").objectReferenceValue = pa;
                    wso.ApplyModifiedPropertiesWithoutUndo();
                }
                pc.enabled = false; pa.enabled = false;
                if (avatar != null) avatar.enabled = false;
                if (ws != null) ws.enabled = false;

                var np = copy.GetComponent<NetworkPlayer>(); if (np == null) np = copy.AddComponent<NetworkPlayer>();
                var so = new SerializedObject(np);
                so.FindProperty("controller").objectReferenceValue = pc;
                so.FindProperty("actions").objectReferenceValue = pa;
                so.FindProperty("avatar").objectReferenceValue = avatar;
                so.FindProperty("weapons").objectReferenceValue = ws;
                so.FindProperty("netTransform").objectReferenceValue = nt;
                so.ApplyModifiedPropertiesWithoutUndo();

                var prefab = PrefabUtility.SaveAsPrefabAsset(copy, PrefabPath, out bool ok);
                if (!ok) Debug.LogError("[Red] No se pudo guardar " + PrefabPath);
                return prefab;
            }
            finally { Object.DestroyImmediate(copy); }
        }
    }
}
