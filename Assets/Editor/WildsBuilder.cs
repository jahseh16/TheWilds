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
        static readonly Color Rock = new Color(0.52f, 0.54f, 0.55f);
        static readonly Color LogC = new Color(0.55f, 0.37f, 0.22f);
        static readonly Color Sand = new Color(0.76f, 0.66f, 0.47f);
        static readonly Color Coal = new Color(0.20f, 0.19f, 0.18f);
        static readonly Color Skin = new Color(0.85f, 0.65f, 0.45f);
        static readonly Color Cloth = new Color(0.25f, 0.38f, 0.60f);

        [MenuItem("Wilds/Build First Playable")]
        public static void Build()
        {
            Directory.CreateDirectory(Mats); Directory.CreateDirectory(Prefabs); Directory.CreateDirectory("Assets/Scenes");

            var mGrass = Mat("Grass", Grass); var mTrunk = Mat("Trunk", Trunk); var mLeaf = Mat("Leaf", Leaf);
            var mRock = Mat("Rock", Rock); var mLog = Mat("Log", LogC); var mSand = Mat("Foundation", Sand);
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
            var stoneDrop = SavePrefab("StoneDrop", () =>
            {
                var g = new GameObject("StoneDrop");
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 0.15f, 0), new Vector3(0.38f, 0.28f, 0.34f), mRock, true);
                var sc = g.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.radius = 0.5f; sc.center = new Vector3(0, 0.3f, 0);
                var it = g.AddComponent<Wilds.ItemPickup>(); it.type = Wilds.ItemType.Stone;
                return g;
            });
            var tree = SavePrefab("Tree", () =>
            {
                var g = new GameObject("Tree");
                Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 1.6f, 0), new Vector3(0.55f, 1.6f, 0.55f), mTrunk, true);
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 4.0f, 0), new Vector3(2.8f, 2.6f, 2.8f), mLeaf, true);
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 5.2f, 0), new Vector3(1.8f, 1.8f, 1.8f), mLeaf, true);
                var cc = g.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 1.6f, 0); cc.radius = 0.5f; cc.height = 3.2f;
                var rn = g.AddComponent<Wilds.ResourceNode>(); rn.drop = Wilds.ItemType.Log; rn.hitsToBreak = 4; rn.dropCount = 3; rn.dropPrefab = logDrop;
                return g;
            });
            var rock = SavePrefab("RockNode", () =>
            {
                var g = new GameObject("RockNode");
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 0.45f, 0), new Vector3(1.5f, 1.0f, 1.3f), mRock, true);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.45f, 0); bc.size = new Vector3(1.4f, 0.9f, 1.2f);
                var rn = g.AddComponent<Wilds.ResourceNode>(); rn.drop = Wilds.ItemType.Stone; rn.hitsToBreak = 3; rn.dropCount = 2; rn.dropPrefab = stoneDrop;
                return g;
            });
            var campfire = SavePrefab("Campfire", () =>
            {
                var g = new GameObject("Campfire");
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI * 2f / 6f;
                    Prim(PrimitiveType.Sphere, g.transform, new Vector3(Mathf.Cos(a) * 0.5f, 0.12f, Mathf.Sin(a) * 0.5f), new Vector3(0.3f, 0.24f, 0.3f), mRock, true);
                }
                var l1 = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.2f, 0), new Vector3(0.14f, 0.4f, 0.14f), mCoal, true); l1.localRotation = Quaternion.Euler(0, 0, 70);
                var l2 = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.2f, 0), new Vector3(0.14f, 0.4f, 0.14f), mCoal, true); l2.localRotation = Quaternion.Euler(70, 0, 0);
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 0.45f, 0), new Vector3(0.35f, 0.6f, 0.35f), mFire, true);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.25f, 0); bc.size = new Vector3(1.1f, 0.5f, 1.1f);
                var lg = new GameObject("FireLight"); lg.transform.SetParent(g.transform, false); lg.transform.localPosition = new Vector3(0, 0.8f, 0);
                var li = lg.AddComponent<Light>(); li.type = LightType.Point; li.color = new Color(1f, 0.6f, 0.25f); li.intensity = 2.5f; li.range = 9f; li.shadows = LightShadows.None;
                return g;
            });
            var foundation = SavePrefab("Foundation", () =>
            {
                var g = new GameObject("Foundation");
                var b = Prim(PrimitiveType.Cube, g.transform, new Vector3(0, 0.1f, 0), new Vector3(3f, 0.4f, 3f), mSand, false);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.1f, 0); bc.size = new Vector3(3f, 0.4f, 3f);
                return g;
            });

            // ---------- scene ----------
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main; var sun = Object.FindFirstObjectByType<Light>();

            // terrain
            var terrain = MakeTerrain(mGrass);
            var rootWorld = new GameObject("World").transform;

            // lighting: one hard-shadow directional light, flat ambient, linear fog hides the far clip
            sun.transform.rotation = Quaternion.Euler(48, -30, 0);
            sun.color = new Color(1f, 0.95f, 0.82f); sun.intensity = 1.15f; sun.shadows = LightShadows.Hard;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.50f, 0.58f, 0.62f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = new Color(0.66f, 0.76f, 0.80f);
            RenderSettings.fogStartDistance = 35; RenderSettings.fogEndDistance = 95;

            Scatter(terrain, rootWorld, tree, rock);

            // player
            var player = new GameObject("Player");
            float sy = terrain.SampleHeight(new Vector3(100, 0, 100)) + terrain.transform.position.y;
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
                new Wilds.BuildDef { label = "Fogata", prefab = campfire, logs = 3, stones = 2, halfExtents = new Vector3(0.6f, 0.3f, 0.6f) },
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

        static Terrain MakeTerrain(Material grassMat)
        {
            const int res = 129;
            var data = new TerrainData { heightmapResolution = res, size = new Vector3(200, 14, 200) };
            var h = new float[res, res];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.045f + 7.3f, y * 0.045f + 3.1f) * 0.65f + Mathf.PerlinNoise(x * 0.12f, y * 0.12f) * 0.15f;
                    float dx = (x - res / 2f) / (res / 2f), dy = (y - res / 2f) / (res / 2f);
                    float flat = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.Sqrt(dx * dx + dy * dy) - 0.12f) / 0.25f)); // flat clearing at the centre
                    h[y, x] = Mathf.Lerp(0.35f * 0.8f, n, flat) * 0.8f;
                }
            data.SetHeights(0, 0, h);

            var tex = new Texture2D(64, 64, TextureFormat.RGB24, true);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float v = 0.9f + 0.1f * Mathf.PerlinNoise(x * 0.25f, y * 0.25f);
                    tex.SetPixel(x, y, new Color(Grass.r * v, Grass.g * v, Grass.b * v));
                }
            tex.Apply();
            File.WriteAllBytes(Art + "/GrassTex.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Art + "/GrassTex.png");
            var layer = new TerrainLayer { diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/GrassTex.png"), tileSize = new Vector2(10, 10) };
            AssetDatabase.CreateAsset(layer, Art + "/GrassLayer.terrainlayer");
            data.terrainLayers = new[] { layer };
            AssetDatabase.CreateAsset(data, Art + "/TerrainData.asset");

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            var t = go.GetComponent<Terrain>();
            t.heightmapPixelError = 14; t.basemapDistance = 80; t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.drawTreesAndFoliage = false;
            return t;
        }

        static void Scatter(Terrain terrain, Transform parent, GameObject tree, GameObject rock)
        {
            var rnd = new System.Random(1234);
            var placed = new System.Collections.Generic.List<Vector2>();
            var size = terrain.terrainData.size;
            Place(tree, "Trees", 110, 3.2f, 11f);
            Place(rock, "Rocks", 55, 2.4f, 9f);

            void Place(GameObject prefab, string group, int count, float spacing, float minCentre)
            {
                var g = new GameObject(group).transform; g.SetParent(parent, false);
                int guard = 0;
                for (int i = 0; i < count && guard < count * 40; guard++)
                {
                    float x = (float)rnd.NextDouble() * (size.x - 10) + 5, z = (float)rnd.NextDouble() * (size.z - 10) + 5;
                    var p2 = new Vector2(x, z);
                    float d = Vector2.Distance(p2, new Vector2(100, 100));
                    // keep the clearing free, but guarantee a few resources close enough to find quickly
                    if (d < minCentre && !(i < 6 && d > 7f)) continue;
                    bool ok = true;
                    foreach (var q in placed) if ((q - p2).sqrMagnitude < spacing * spacing) { ok = false; break; }
                    if (!ok) continue;
                    placed.Add(p2);
                    float y = terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y - 0.05f;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, g);
                    float s = 0.85f + (float)rnd.NextDouble() * 0.5f;
                    go.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0));
                    go.transform.localScale = Vector3.one * s;
                    i++;
                }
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
