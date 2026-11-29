using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Wilds.EditorTools
{
    /// <summary>Generates the mobile-optimised first playable scene, prefabs and materials. Menu: Wilds/Build First Playable.</summary>
    public static class WildsBuilder
    {
        const string Art = "Assets/Art";
        const string Mats = "Assets/Art/Materials";
        const string Prefabs = "Assets/Prefabs";

        // Art bible: low-poly stylised forest, flat matte colours, muted greens and warm browns, orange fire as the only bright accent.
        static readonly Color Grass = new Color(0.36f, 0.50f, 0.25f);
        static readonly Color Trunk = new Color(0.40f, 0.28f, 0.18f);
        static readonly Color Leaf = new Color(0.18f, 0.40f, 0.22f);
        static readonly Color LogC = new Color(0.55f, 0.37f, 0.22f);
        static readonly Color Sand = new Color(0.76f, 0.66f, 0.47f);
        static readonly Color Coal = new Color(0.20f, 0.19f, 0.18f);
        static readonly Color Skin = new Color(0.85f, 0.65f, 0.45f);
        static readonly Color Cloth = new Color(0.25f, 0.38f, 0.60f);

        [MenuItem("Wilds/Build First Playable")]
        public static void Build()
        {
            Directory.CreateDirectory(Mats); Directory.CreateDirectory(Prefabs); Directory.CreateDirectory("Assets/Scenes");

            SetupImports();
            foreach (var old in new[] { Prefabs + "/RockNode.prefab", Prefabs + "/StoneDrop.prefab", Prefabs + "/Tree.prefab", Mats + "/Rock.mat", Mats + "/Grass.mat", Art + "/GrassLayer.terrainlayer", Art + "/GrassTex.png", Art + "/TerrainData.asset" })
                AssetDatabase.DeleteAsset(old);

            var mTrunk = Mat("Trunk", Trunk); var mLog = Mat("Log", LogC); var mSand = Mat("Foundation", Sand);
            var mCoal = Mat("Coal", Coal); var mSkin = Mat("Skin", Skin); var mCloth = Mat("Cloth", Cloth);
            var mFire = Mat("Fire", new Color(1f, 0.55f, 0.15f), true);
            var ghostOk = Ghost("GhostOK", new Color(0.2f, 1f, 0.3f, 0.5f));
            var ghostBad = Ghost("GhostBad", new Color(1f, 0.2f, 0.2f, 0.5f));

            // ---------- prefabs ----------
            var logDrop = SavePrefab("LogDrop", () =>
            {
                var g = new GameObject("LogDrop");
                var m = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.15f, 0), new Vector3(0.3f, 0.45f, 0.3f), mLog, true);
                m.localRotation = Quaternion.Euler(0, 0, 90);
                var sc = g.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.radius = 0.5f; sc.center = new Vector3(0, 0.3f, 0);
                var it = g.AddComponent<Wilds.ItemPickup>(); it.type = Wilds.ItemType.Log;
                return g;
            });
            var pine = MakePine(logDrop);
            var campfire = SavePrefab("Campfire", () =>
            {
                var g = new GameObject("Campfire");
                for (int i = 0; i < 6; i++)            // ring of short logs (no stones anywhere in the game)
                {
                    float a = i * Mathf.PI * 2f / 6f;
                    var lg = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(Mathf.Cos(a) * 0.5f, 0.12f, Mathf.Sin(a) * 0.5f), new Vector3(0.16f, 0.22f, 0.16f), mLog, true);
                    lg.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 90);
                }
                var l1 = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.2f, 0), new Vector3(0.14f, 0.4f, 0.14f), mCoal, true); l1.localRotation = Quaternion.Euler(0, 0, 70);
                var l2 = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.2f, 0), new Vector3(0.14f, 0.4f, 0.14f), mCoal, true); l2.localRotation = Quaternion.Euler(70, 0, 0);
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 0.45f, 0), new Vector3(0.35f, 0.6f, 0.35f), mFire, true);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.25f, 0); bc.size = new Vector3(1.1f, 0.5f, 1.1f);
                var lgo = new GameObject("FireLight"); lgo.transform.SetParent(g.transform, false); lgo.transform.localPosition = new Vector3(0, 0.8f, 0);
                var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.color = new Color(1f, 0.6f, 0.25f); li.intensity = 2.5f; li.range = 9f; li.shadows = LightShadows.None;
                return g;
            });
            var foundation = SavePrefab("Foundation", () =>
            {
                var g = new GameObject("Foundation");
                Prim(PrimitiveType.Cube, g.transform, new Vector3(0, 0.1f, 0), new Vector3(3f, 0.4f, 3f), mSand, false);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.1f, 0); bc.size = new Vector3(3f, 0.4f, 3f);
                return g;
            });
            var foliage = new[] { "fern_02", "fern_03", "nettle_01", "brush_01" };
            var foliagePrefabs = new GameObject[foliage.Length];
            for (int i = 0; i < foliage.Length; i++) foliagePrefabs[i] = MakeFoliage(foliage[i]);
            var waterMat = new Material(Shader.Find("Wilds/LightWater")) { name = "LakeWater" };
            AssetDatabase.DeleteAsset(Mats + "/LakeWater.mat");
            AssetDatabase.CreateAsset(waterMat, Mats + "/LakeWater.mat");

            // ---------- scene ----------
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main; var sun = Object.FindFirstObjectByType<Light>();

            // terrain
            var terrain = WildsTerrain.Create(null);
            WildsTerrain.Foliage(terrain, foliagePrefabs, new[] { 0.30f, 0.22f, 0.10f, 0.08f });
            WildsTerrain.Water(terrain, waterMat);
            var rootWorld = new GameObject("World").transform;

            // lighting: one hard-shadow directional light, flat ambient, linear fog hides the far clip
            sun.transform.rotation = Quaternion.Euler(48, -30, 0);
            sun.color = new Color(1f, 0.95f, 0.82f); sun.intensity = 1.15f; sun.shadows = LightShadows.Hard;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.50f, 0.58f, 0.62f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.66f, 0.76f, 0.80f);
            RenderSettings.fogStartDistance = 35; RenderSettings.fogEndDistance = 95;

            Scatter(terrain, rootWorld, pine);

            // player
            var player = new GameObject("Player");
            float sy = terrain.SampleHeight(new Vector3(100, 0, 100)) + terrain.transform.position.y;  // flat dry meadow
            player.transform.position = new Vector3(100, sy + 0.2f, 100);
            var cc = player.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.35f;
            Prim(PrimitiveType.Capsule, player.transform, new Vector3(0, 0.9f, 0), new Vector3(0.7f, 0.9f, 0.7f), mCloth, true);
            Prim(PrimitiveType.Sphere, player.transform, new Vector3(0, 1.62f, 0), new Vector3(0.38f, 0.38f, 0.38f), mSkin, true);
            Prim(PrimitiveType.Cube, player.transform, new Vector3(0, 1.0f, 0.38f), new Vector3(0.22f, 0.22f, 0.22f), mSkin, true);

            // game systems
            var game = new GameObject("Game");
            var input = game.AddComponent<Wilds.InputBridge>();
            var inv = game.AddComponent<Wilds.Inventory>();
            var rig = cam.gameObject.AddComponent<Wilds.CameraRig>(); rig.target = player.transform; rig.input = input;
            var pc = player.AddComponent<Wilds.PlayerController>(); pc.input = input; pc.rig = rig;
            var act = player.AddComponent<Wilds.PlayerActions>(); act.input = input; act.inventory = inv;
            var bs = game.AddComponent<Wilds.BuildSystem>();
            bs.player = player.transform; bs.rig = rig; bs.inventory = inv; bs.ghostOk = ghostOk; bs.ghostBad = ghostBad;
            bs.defs = new[]
            {
                new Wilds.BuildDef { label = "Fogata", prefab = campfire, logs = 5, stones = 0, halfExtents = new Vector3(0.6f, 0.3f, 0.6f) },
                new Wilds.BuildDef { label = "Cimiento", prefab = foundation, logs = 4, stones = 0, halfExtents = new Vector3(1.5f, 0.15f, 1.5f), grid = 3f },
            };
            var loop = game.AddComponent<Wilds.GameLoop>(); loop.build = bs;
            var uiGo = new GameObject("UI");
            var ui = uiGo.AddComponent<Wilds.TouchUI>();
            ui.input = input; ui.actions = act; ui.inventory = inv; ui.build = bs; ui.loop = loop;

            // camera: cheap and clean, no post-processing
            cam.farClipPlane = 110; cam.clearFlags = CameraClearFlags.Skybox;
            var cd = cam.GetComponent<UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = false; cd.antialiasing = AntialiasingMode.None; cd.renderShadows = true;
            cam.transform.position = player.transform.position + new Vector3(0, 3, -5);
            rig.Yaw = 0;

            const string path = "Assets/Scenes/Main.unity";
            EditorSceneManager.SaveScene(scene, path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };

            ConfigureMobile();
            AssetDatabase.SaveAssets();
            Debug.Log("Wilds: first playable built at " + path);
        }

        // ---------- helpers ----------

        static Material Mat(string name, Color c, bool emissive = false)
        {
            string p = Mats + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, p); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0f); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SpecularHighlights", 0f); m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (emissive) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 2f); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Ghost(string name, Color c)
        {
            var m = Mat(name, c);
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent; m.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool stripCollider)
        {
            var g = GameObject.CreatePrimitive(t);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            if (stripCollider) Object.DestroyImmediate(g.GetComponent<Collider>());
            return g.transform;
        }

        static GameObject SavePrefab(string name, System.Func<GameObject> make)
        {
            var go = make();
            var p = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "/" + name + ".prefab");
            Object.DestroyImmediate(go);
            return p;
        }

        static void SetupImports()
        {
            AssetDatabase.Refresh();
            foreach (var p in Directory.GetFiles(Art + "/Imported", "*.*", SearchOption.AllDirectories))
            {
                string path = p.Replace('\\', '/');
                bool jpg = path.EndsWith(".jpg"), png = path.EndsWith(".png");
                if (path.EndsWith(".obj"))
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.importNormals = ModelImporterNormals.Calculate;
                    mi.SaveAndReimport();
                }
                if (!jpg && !png) continue;
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool normal = path.Contains("_nor.");
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.maxTextureSize = 512; ti.mipmapEnabled = true;
                if (path.Contains("/Foliage/")) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f; ti.wrapMode = TextureWrapMode.Clamp; }
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6 });
                ti.SaveAndReimport();
            }
        }

        static GameObject MakePine(GameObject logDrop)
        {
            const string gen = "Assets/Art/Generated";
            Directory.CreateDirectory(gen);
            var needle = PineGenerator.NeedleTexture(gen + "/Needles.png");
            var bark = Mat("PineBark", Color.white);
            bark.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Imported/Trees/pine_bark_diff.jpg"));
            bark.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Imported/Trees/pine_bark_nor.jpg"));
            bark.EnableKeyword("_NORMALMAP");
            var leaf = Mat("PineNeedles", Color.white);
            leaf.SetTexture("_BaseMap", needle);
            string[] meshNames = { "PineTrunk0", "PineCrown0", "PineTrunk1", "PineCrown1" };
            var meshes = new[]
            {
                PineGenerator.Trunk(10, 3, 5.2f, 0.30f, 0.09f, meshNames[0]), PineGenerator.Crown(false, meshNames[1]),
                PineGenerator.Trunk(5, 1, 5.2f, 0.30f, 0.09f, meshNames[2]), PineGenerator.Crown(true, meshNames[3])
            };
            for (int i = 0; i < meshes.Length; i++) { AssetDatabase.DeleteAsset(gen + "/" + meshNames[i] + ".asset"); AssetDatabase.CreateAsset(meshes[i], gen + "/" + meshNames[i] + ".asset"); }

            return SavePrefab("Pine", () =>
            {
                var g = new GameObject("Pine");
                var lods = new Renderer[2][];
                for (int l = 0; l < 2; l++)
                {
                    var holder = new GameObject("LOD" + l); holder.transform.SetParent(g.transform, false);
                    var tr = new GameObject("Trunk"); tr.transform.SetParent(holder.transform, false);
                    tr.AddComponent<MeshFilter>().sharedMesh = meshes[l * 2]; var r1 = tr.AddComponent<MeshRenderer>(); r1.sharedMaterial = bark;
                    var cr = new GameObject("Crown"); cr.transform.SetParent(holder.transform, false);
                    cr.AddComponent<MeshFilter>().sharedMesh = meshes[l * 2 + 1]; var r2 = cr.AddComponent<MeshRenderer>(); r2.sharedMaterial = leaf;
                    r1.shadowCastingMode = r2.shadowCastingMode = l == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    lods[l] = new Renderer[] { r1, r2 };
                }
                var lg = g.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(0.22f, lods[0]), new LOD(0.04f, lods[1]) });
                lg.RecalculateBounds();
                var cc = g.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 1.5f, 0); cc.radius = 0.35f; cc.height = 3f;
                var rn = g.AddComponent<Wilds.ResourceNode>(); rn.drop = Wilds.ItemType.Log; rn.hitsToBreak = 4; rn.dropCount = 3; rn.dropPrefab = logDrop;
                return g;
            });
        }

        static GameObject MakeFoliage(string name)
        {
            var mat = Mat("Foliage_" + name, Color.white);
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/Imported/Foliage/" + name + ".png"));
            mat.SetFloat("_AlphaClip", 1); mat.SetFloat("_Cutoff", 0.5f); mat.SetFloat("_Cull", 0);
            mat.EnableKeyword("_ALPHATEST_ON"); mat.renderQueue = (int)RenderQueue.AlphaTest;
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(mat);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "/Imported/Foliage/" + name + ".obj");
            return SavePrefab("Foliage_" + name, () =>
            {
                var g = new GameObject("Foliage_" + name);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
                return g;
            });
        }

        static void Scatter(Terrain terrain, Transform parent, GameObject pine)
        {
            var rnd = new System.Random(1234);
            var placed = new System.Collections.Generic.List<Vector2>();
            var g = new GameObject("Trees").transform; g.SetParent(parent, false);
            var td = terrain.terrainData;
            int count = 130, guard = 0;
            for (int i = 0; i < count && guard < count * 60; guard++)
            {
                float x = (float)rnd.NextDouble() * (WildsTerrain.Size - 10) + 5, z = (float)rnd.NextDouble() * (WildsTerrain.Size - 10) + 5;
                var p2 = new Vector2(x, z);
                float ds = Vector2.Distance(p2, WildsTerrain.Spawn);
                if (ds < 11f && !(i < 8 && ds > 7f)) continue;                       // keep the meadow clear, but a few trees close by
                if (WildsTerrain.LakeD(x, z) < 1.7f) continue;                        // no trees in the water or on the beach
                if (WildsTerrain.TrailDistance(x, z) < 2.5f) continue;
                float y = terrain.SampleHeight(new Vector3(x, 0, z));
                if (y < 3.9f || td.GetInterpolatedNormal(x / WildsTerrain.Size, z / WildsTerrain.Size).y < 0.86f) continue;
                bool ok = true;
                foreach (var q in placed) if ((q - p2).sqrMagnitude < 16f) { ok = false; break; }
                if (!ok) continue;
                placed.Add(p2);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pine, g);
                float s = 0.9f + (float)rnd.NextDouble() * 0.6f;
                go.transform.SetPositionAndRotation(new Vector3(x, y - 0.05f, z), Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0));
                go.transform.localScale = Vector3.one * s;
                i++;
            }
        }

        static void ConfigureMobile()
        {
            // URP assets used by the Mobile quality level: light shadows, no MSAA, no HDR, slightly reduced render scale.
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("Mobile")) continue;
                var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path));
                Set(so, "m_ShadowDistance", 25f); Set(so, "m_ShadowCascadeCount", 1); Set(so, "m_MainLightShadowmapResolution", 1024);
                Set(so, "m_SoftShadowsSupported", false); Set(so, "m_MSAA", 1); Set(so, "m_SupportsHDR", false); Set(so, "m_RenderScale", 0.85f);
                Set(so, "m_AdditionalLightsRenderingMode", 1); Set(so, "m_AdditionalLightsPerObjectLimit", 2); Set(so, "m_AdditionalLightShadowsSupported", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(so.targetObject);
            }

            var android = NamedBuildTarget.Android;
            PlayerSettings.productName = "The Wilds";
            PlayerSettings.SetApplicationIdentifier(android, "com.thewilds.survival");
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.Vulkan });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false; PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true; PlayerSettings.allowedAutorotateToLandscapeRight = true;
        }

        static void Set(SerializedObject so, string prop, object v)
        {
            var p = so.FindProperty(prop);
            if (p == null) { Debug.LogWarning("Wilds: URP property not found: " + prop); return; }
            switch (p.propertyType)
            {
                case SerializedPropertyType.Float: p.floatValue = (float)v; break;
                case SerializedPropertyType.Boolean: p.boolValue = (bool)v; break;
                default: p.intValue = (int)v; break;
            }
        }
    }
}
