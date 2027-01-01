using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Puts the survivor's soles on the ground, at every place where they were lifted:
    ///  - the CharacterController rests its skin, not its capsule, on the ground: thinner skin, and the capsule raised by it,
    ///    so the character's own height is the ground's;
    ///  - the Ch42 model stands at the height measured on its mesh (not on the padded bounds of the renderer);
    ///  - clips that stay on the ground keep their up and down movement in the pose (Root Transform Position Y, Bake Into Pose);
    ///  - FootGrounding and ContactShadow on the visual prefab, so the scene Player and NetworkPlayer get them alike.
    /// </summary>
    public static class CharacterGrounding
    {
        const string Visual = CharacterMovementTestSetup.VisualPrefab, Network = "Assets/Prefabs/Network/NetworkPlayer.prefab";
        const string ShadowTexture = "Assets/Art/Generated/ContactShadow.png", ShadowMaterial = "Assets/Art/Materials/ContactShadow.mat";
        const float Skin = 0.035f;                   // 10 % of the radius, as the manual asks

        // these clips leave the ground or take their height from somewhere else (water, the arms of another character)
        static readonly string[] OwnHeight = { "Demo_Jump", "Jump", "Swimming", "Swimming_To_Edge", "Floating", "Being_Carried" };

        [MenuItem("Wilds/Personajes/Apoyar suelas (Ch42)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Leave Play mode first");
            int clips = BakeHeight();
            var material = Shadow();
            var prefab = PrefabUtility.LoadPrefabContents(Visual);
            float height;
            try { height = Setup(prefab, material); PrefabUtility.SaveAsPrefabAsset(prefab, Visual); }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }

            var net = PrefabUtility.LoadPrefabContents(Network);
            try { Capsule(net.GetComponent<CharacterController>()); PrefabUtility.SaveAsPrefabAsset(net, Network); }
            finally { PrefabUtility.UnloadPrefabContents(net); }

            var player = Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
            if (player != null)
            {
                Capsule(player.GetComponent<CharacterController>());
                var t = WildsTerrain.At(player.transform.position);
                var p = player.transform.position; p.y = t.SampleHeight(p) + t.transform.position.y; player.transform.position = p;
                EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
            }
            Sun();
            AssetDatabase.SaveAssets();
            Debug.Log($"CharacterGrounding: {clips} clips baked, model height {height:F3}, scene player {(player != null ? "set" : "missing")}");
        }

        /// <summary>
        /// One 1024 cascade over 30 m: the pipeline's normal bias (0.8 texels) shrank the legs out of the sun's shadow, which
        /// then began half a metre from the shoes. The sun carries its own bias; the pipeline asset stays as it is.
        /// </summary>
        static void Sun()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.type != LightType.Directional || l.shadows == LightShadows.None) continue;
                var d = l.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                if (d == null) continue;
                d.usePipelineSettings = false; l.shadowBias = 1f; l.shadowNormalBias = 0f;
                EditorUtility.SetDirty(l); EditorUtility.SetDirty(d); EditorSceneManager.MarkSceneDirty(l.gameObject.scene);
            }
        }

        static void Capsule(CharacterController cc)
        {
            cc.skinWidth = Skin;
            cc.center = new Vector3(0f, cc.height * 0.5f + Skin, 0f);
            EditorUtility.SetDirty(cc);
        }

        static int BakeHeight()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets/Animations" }))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (clip == null || !clip.humanMotion || OwnHeight.Contains(clip.name)) continue;
                var s = AnimationUtility.GetAnimationClipSettings(clip);
                n++;
                if (s.loopBlendPositionY && s.keepOriginalPositionY) continue;
                s.loopBlendPositionY = true; s.keepOriginalPositionY = true; s.heightFromFeet = false;
                AnimationUtility.SetAnimationClipSettings(clip, s);
                EditorUtility.SetDirty(clip);
            }
            return n;
        }

        internal static Material Shadow()
        {
            if (!File.Exists(ShadowTexture))
            {
                const int n = 64;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float r = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).magnitude, a = Mathf.Clamp01(1f - r);
                        t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                    }
                File.WriteAllBytes(ShadowTexture, t.EncodeToPNG()); Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(ShadowTexture, ImportAssetOptions.ForceSynchronousImport);
                var im = (TextureImporter)AssetImporter.GetAtPath(ShadowTexture);
                im.wrapMode = TextureWrapMode.Clamp; im.alphaIsTransparency = true; im.maxTextureSize = n; im.SaveAndReimport();
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(ShadowMaterial);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));       // takes the vertex alpha
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ShadowTexture));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_QueueOffset", -10f); m.renderQueue = 2990;                    // right after the ground, before water, fire and smoke
            m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
            AssetDatabase.CreateAsset(m, ShadowMaterial);
            return m;
        }

        internal static float Setup(GameObject root, Material material)
        {
            var animator = root.GetComponentInChildren<Animator>();
            var model = animator.transform;
            var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var p = model.localPosition; p.y = 0f; model.localPosition = p;
            // the prefab stands in its bind pose, soles flat: everything is read from the real mesh
            FootGrounding.Sole[] Shoe(HumanBodyBones foot, HumanBodyBones toes, out float low)
            {
                var bones = new List<Transform> { animator.GetBoneTransform(foot) };
                var toe = animator.GetBoneTransform(toes); if (toe != null) bones.Add(toe);
                var found = new List<(Transform bone, Vector3 world)>();
                foreach (var skin in skins)
                {
                    var mesh = new Mesh(); skin.BakeMesh(mesh, true);
                    var v = mesh.vertices; var w = skin.sharedMesh.boneWeights; var b = skin.bones;
                    for (int i = 0; i < v.Length && i < w.Length; i++)
                    {
                        var on = b[w[i].boneIndex0];
                        foreach (var t in bones) if (on == t || (t == bones[bones.Count - 1] && on.IsChildOf(t))) { found.Add((t, skin.transform.localToWorldMatrix.MultiplyPoint3x4(v[i]))); break; }
                    }
                    Object.DestroyImmediate(mesh);
                }
                float lowest = found.Min(f => f.world.y); low = lowest;
                var res = new List<FootGrounding.Sole>();
                foreach (var t in bones)
                {
                    var under = found.Where(f => f.bone == t && f.world.y < lowest + 0.02f).Select(f => f.world).ToList();
                    if (under.Count == 0) continue;
                    // the four ends of this part of the sole
                    foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                        res.Add(new FootGrounding.Sole { bone = t, point = t.InverseTransformPoint(under.OrderByDescending(u => Vector3.Dot(u, dir)).First()) });
                }
                return res.ToArray();
            }
            var l = Shoe(HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, out float ll);
            var r = Shoe(HumanBodyBones.RightFoot, HumanBodyBones.RightToes, out float lr);
            float height = root.transform.position.y - Mathf.Min(ll, lr);
            p.y = height; model.localPosition = p;

            T Get<T>() where T : Component => root.TryGetComponent(out T c) ? c : root.AddComponent<T>();
            var body = skins.OrderByDescending(s => s.sharedMesh.vertexCount).First();
            var grounding = Get<FootGrounding>(); grounding.Configure(animator, body, l, r, height);
            Get<ContactShadow>().Configure(grounding, material);
            return height;
        }
    }
}
