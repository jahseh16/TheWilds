using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Multijugador -> Configurar escena: gives the open scene the start menu and the rooms.
    ///  1. A NetworkManager (Unity Transport, connection approval, 30 Hz tick) with NetworkPlayer.prefab as the Player Prefab.
    ///  2. The menu (NetworkMenu), which finds the survivor, the camera and the HUD of the scene by itself.
    /// The scene's Player stays: it is the one who plays alone, and its place is where the survivors of a room appear. The
    /// prefab is only made (from a copy of that Player) when it does not exist; an existing one is never overwritten.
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
            if (prefab == null && scenePlayer != null) prefab = MakePrefab(scenePlayer.gameObject);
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
            // one scene that every device already has open, and nothing networked placed in it: joining must not load it again
            nm.NetworkConfig.EnableSceneManagement = false;
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (list != null && !nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(list)) nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);
            utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
            utp.ConnectTimeoutMS = 1000; utp.MaxConnectAttempts = 8;    // a wrong code gives up after ~8 s, not a minute
            utp.DisconnectTimeoutMS = 10000;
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
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Red] Escena lista: NetworkManager + NetworkMenu, prefab " + PrefabPath );
        }

        /// <summary>Wilds -> Multijugador -> Añadir vida: PlayerHealth on the network prefab.</summary>
        [MenuItem("Wilds/Multijugador/Añadir vida al jugador")]
        public static void SetupHealth()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) { Debug.LogError("[Red] Falta " + PrefabPath + ": usa antes Configurar escena"); return; }
            AddHealth();
            Debug.Log("[Red] PlayerHealth en el prefab");
        }

        static void AddHealth()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (root.GetComponent<PlayerHealth>() == null) { root.AddComponent<PlayerHealth>(); PrefabUtility.SaveAsPrefabAsset(root, PrefabPath); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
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
                // scene references cannot live in a prefab: NetworkPlayer binds them on spawn
                pc.input = null; pc.rig = null;
                pa.input = null; pa.inventory = null;
                pc.enabled = false; pa.enabled = false;
                if (avatar != null) avatar.enabled = false;

                var np = copy.GetComponent<NetworkPlayer>(); if (np == null) np = copy.AddComponent<NetworkPlayer>();
                var so = new SerializedObject(np);
                so.FindProperty("controller").objectReferenceValue = pc;
                so.FindProperty("actions").objectReferenceValue = pa;
                so.FindProperty("avatar").objectReferenceValue = avatar;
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
