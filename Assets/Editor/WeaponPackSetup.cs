using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Makes the "Low Poly Weapons" pack (Assets/WeaponsPack (LowPoly), or any folder whose name has "weapon" and "low poly" /
    /// "lowpoly") ready for the game on Android, and runs by itself whenever the pack's prefabs are (re-)imported:
    ///  - textures: Android override ASTC 6x6, max 512 (a held weapon is small on a phone screen), mipmaps on;
    ///  - materials: the built-in "Standard" shader (pink in URP) -> Wilds/PaletteLit, the game's opaque lit shader with the
    ///    final grade and GPU instancing (same as the other Island-2 props); albedo and colour carried over;
    ///  - Assets/Data/Weapons/WeaponLibrary.asset: every weapon prefab, pistols and revolvers first.
    /// The menu Wilds -> Armas -> Configurar Low Poly Weapons also gives the Player of the open scene (not Island 1, frozen) a
    /// WeaponSystem with a socket on its right hand.
    /// </summary>
    public class WeaponPackSetup : AssetPostprocessor
    {
        const string LibDir = "Assets/Data/Weapons";
        const string LibPath = LibDir + "/WeaponLibrary.asset";
        static bool scheduled;

        static bool IsPack(string path)
        {
            string p = path.ToLowerInvariant().Replace(" ", "");
            return p.Contains("weapon") && p.Contains("lowpoly") && !p.Contains("/demoscene/");
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (scheduled) return;
            if (!imported.Any(p => IsPack(p) && (p.EndsWith(".prefab") || p.EndsWith(".fbx")))) return;
            scheduled = true;
            EditorApplication.delayCall += () => { scheduled = false; Debug.Log(Setup(false)); };
        }

        [MenuItem("Wilds/Armas/Configurar Low Poly Weapons")]
        static void Menu() => Debug.Log(Setup(true));

        public static string Setup(bool wireScene)
        {
            var prefabs = AssetDatabase.FindAssets("t:Prefab").Select(AssetDatabase.GUIDToAssetPath).Where(IsPack).OrderBy(p => p).ToList();
            if (prefabs.Count == 0) return "Low Poly Weapons: the pack is not in Assets/ yet.";
            var folders = prefabs.Select(p => System.IO.Path.GetDirectoryName(p).Replace('\\', '/')).Distinct().ToArray();
            int tex = 0, mats = 0;

            // textures
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in AssetDatabase.FindAssets("t:Texture2D", folders).Select(AssetDatabase.GUIDToAssetPath).Where(IsPack))
                {
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                    var a = ti.GetPlatformTextureSettings("Android");
                    if (a.overridden && a.format == TextureImporterFormat.ASTC_6x6 && a.maxTextureSize == 512 && ti.mipmapEnabled) continue;
                    a.overridden = true; a.format = TextureImporterFormat.ASTC_6x6; a.maxTextureSize = 512;
                    ti.SetPlatformTextureSettings(a); ti.mipmapEnabled = true;
                    ti.SaveAndReimport(); tex++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }

            // materials
            var lit = Shader.Find("Wilds/PaletteLit");
            foreach (var path in AssetDatabase.FindAssets("t:Material", folders).Select(AssetDatabase.GUIDToAssetPath).Where(IsPack))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || lit == null || m.shader == lit) continue;
                var albedo = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                var color = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                m.shader = lit;
                m.SetTexture("_BaseMap", albedo); m.SetColor("_Tint", color);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m); mats++;
            }

            // library
            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder(LibDir)) AssetDatabase.CreateFolder("Assets/Data", "Weapons");
            var lib = AssetDatabase.LoadAssetAtPath<WeaponLibrary>(LibPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<WeaponLibrary>(); AssetDatabase.CreateAsset(lib, LibPath); }
            lib.weapons.Clear();
            foreach (var path in prefabs)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var b = new Bounds(); bool any = false;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                string n = go.name;
                lib.weapons.Add(new WeaponEntry { displayName = n, prefab = go, length = any ? b.size.z : 0.3f, oneHanded = n.Contains("Pistol") || n.Contains("Revolver") });
            }
            lib.weapons = lib.weapons.OrderBy(w => w.oneHanded ? 0 : 1).ThenBy(w => w.displayName).ToList();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            string scene = "";
            if (wireScene) scene = WirePlayer(lib);
            return $"Low Poly Weapons: {prefabs.Count} weapons in {LibPath}; textures set to ASTC 6x6 / 512 on Android: {tex}; materials to Wilds/PaletteLit: {mats}. {scene}";
        }

        static string WirePlayer(WeaponLibrary lib)
        {
            var sc = EditorSceneManager.GetActiveScene();
            if (sc.path.EndsWith("/Main.unity")) return "(Island 1 is frozen: no Player wired.)";
            var pc = Object.FindAnyObjectByType<PlayerController>();
            if (pc == null) return "(no Player in the open scene)";
            var hand = pc.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "hand_r");
            Transform socket = null;
            if (hand != null)
            {
                socket = hand.Find("WeaponSocket_R");
                if (socket == null) { socket = new GameObject("WeaponSocket_R").transform; socket.SetParent(hand, false); Undo.RegisterCreatedObjectUndo(socket.gameObject, "Weapon socket"); }
            }
            var ws = pc.GetComponent<WeaponSystem>();
            if (ws == null) ws = Undo.AddComponent<WeaponSystem>(pc.gameObject);
            var so = new SerializedObject(ws);
            so.FindProperty("library").objectReferenceValue = lib;
            so.FindProperty("handSocket").objectReferenceValue = socket;
            so.FindProperty("rig").objectReferenceValue = Object.FindAnyObjectByType<CameraRig>();
            so.FindProperty("actions").objectReferenceValue = pc.GetComponent<PlayerActions>();
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(sc);
            return $"Player '{pc.name}' wired (socket on {(hand != null ? "hand_r" : "nothing: hand_r not found")}).";
        }
    }
}
