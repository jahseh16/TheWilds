using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wilds.EditorTools
{
    /// <summary>Builds the Phase A island scene, every generated mesh, texture, material and prefab. Menu: Wilds/Build Island.</summary>
    public static class WildsBuilder
    {
        const string Art = "Assets/Art";
        const string Mats = "Assets/Art/Materials";
        const string Prefabs = "Assets/Prefabs";
        const string Gen = "Assets/Art/Generated";
        const string Imp = "Assets/Art/Imported";

        static readonly Color LogC = new Color(0.55f, 0.37f, 0.22f);
        static readonly Color Sand = new Color(0.76f, 0.66f, 0.47f);
        static readonly Color Coal = new Color(0.20f, 0.19f, 0.18f);
        static readonly Color Horizon = new Color(0.70f, 0.79f, 0.84f);
        static readonly Color Zenith = new Color(0.30f, 0.52f, 0.80f);

        static readonly string[] Cards = { "grass_01", "grass_02", "grass_03", "dandelion_01", "fern_01", "fern_02", "fern_03", "nettle_01", "brush_01", "shrub_01", "weed_01" };

        [MenuItem("Wilds/Build Island")]
        public static void Build()
        {
            AssetDatabase.DeleteAsset(Gen);                        // everything in Generated is rebuilt from code
            foreach (var old in new[] { Prefabs + "/Pine.prefab", Mats + "/LakeWater.mat", Mats + "/Trunk.mat", Mats + "/Skin.mat", Mats + "/Cloth.mat" })
                AssetDatabase.DeleteAsset(old);
            foreach (var guid in AssetDatabase.FindAssets("Foliage_", new[] { Prefabs, Mats })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            Directory.CreateDirectory(Gen); Directory.CreateDirectory(Mats); Directory.CreateDirectory(Prefabs);
            SetupImports();

            // ---------- textures & materials ----------
            var floraTex = FloraGenerator.FloraAtlas(Gen + "/FloraAtlas.png");
            var flora = VegMat("Flora", floraTex, 0.5f, CullMode.Off, 0.08f);
            flora.SetFloat("_TransStrength", 0.6f);
            var mLog = LitMat("Log", LogC); var mSand = LitMat("Foundation", Sand); var mCoal = LitMat("Coal", Coal);
            var mFire = LitMat("Fire", new Color(1f, 0.55f, 0.15f), true);
            var ghostOk = Ghost("GhostOK", new Color(0.2f, 1f, 0.3f, 0.5f));
            var ghostBad = Ghost("GhostBad", new Color(1f, 0.2f, 0.2f, 0.5f));
            var seaMat = ShaderMat("Sea", "Wilds/Water");
            var lakeMat = ShaderMat("LakeWater", "Wilds/Water");
            var skyMat = ShaderMat("Sky", "Wilds/GradientSky");
            var avatarMat = ShaderMat("Survivor", "Wilds/VertexColorLit");

            // ---------- prefabs ----------
            var logDrop = SavePrefab("LogDrop", () =>
            {
                var g = new GameObject("LogDrop");
                var m = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.15f, 0), new Vector3(0.3f, 0.45f, 0.3f), mLog);
                m.localRotation = Quaternion.Euler(0, 0, 90);
                var sc = g.AddComponent<SphereCollider>(); sc.isTrigger = true; sc.radius = 0.5f; sc.center = new Vector3(0, 0.3f, 0);
                g.AddComponent<Wilds.ItemPickup>().type = Wilds.ItemType.Log;
                return g;
            });
            var campfire = SavePrefab("Campfire", () =>
            {
                var g = new GameObject("Campfire");
                for (int i = 0; i < 6; i++)            // ring of short logs (no stones anywhere in the game)
                {
                    float a = i * Mathf.PI * 2f / 6f;
                    var lg = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(Mathf.Cos(a) * 0.5f, 0.12f, Mathf.Sin(a) * 0.5f), new Vector3(0.16f, 0.22f, 0.16f), mLog);
                    lg.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 90);
                }
                var l1 = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.2f, 0), new Vector3(0.14f, 0.4f, 0.14f), mCoal); l1.localRotation = Quaternion.Euler(0, 0, 70);
                var l2 = Prim(PrimitiveType.Cylinder, g.transform, new Vector3(0, 0.2f, 0), new Vector3(0.14f, 0.4f, 0.14f), mCoal); l2.localRotation = Quaternion.Euler(70, 0, 0);
                Prim(PrimitiveType.Sphere, g.transform, new Vector3(0, 0.45f, 0), new Vector3(0.35f, 0.6f, 0.35f), mFire);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.25f, 0); bc.size = new Vector3(1.1f, 0.5f, 1.1f);
                var lgo = new GameObject("FireLight"); lgo.transform.SetParent(g.transform, false); lgo.transform.localPosition = new Vector3(0, 0.8f, 0);
                var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.color = new Color(1f, 0.55f, 0.22f); li.intensity = 3.2f; li.range = 14f; li.shadows = LightShadows.None;
                lgo.AddComponent<Wilds.FireFlicker>();
                return g;
            });
            var foundation = SavePrefab("Foundation", () =>
            {
                var g = new GameObject("Foundation");
                var b = Prim(PrimitiveType.Cube, g.transform, new Vector3(0, 0.1f, 0), new Vector3(3f, 0.4f, 3f), mSand);
                var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.1f, 0); bc.size = new Vector3(3f, 0.4f, 3f);
                return g;
            });

            // ground cover: the 11 imported plant cards and the 5 procedural plants
            var cover = new List<IslandTerrain.CoverKind>();
            // name: (open meadow?, chance per 1.4 m cell, max tufts per cell, draw radius m)
            var coverRules = new Dictionary<string, (bool meadow, float chance, int max, float radius)>
            {
                { "grass_01", (true, 0.95f, 3, 50f) }, { "grass_02", (true, 0.85f, 3, 50f) }, { "grass_03", (true, 0.65f, 2, 50f) }, { "dandelion_01", (true, 0.18f, 1, 55f) },
                { "fern_01", (false, 0.35f, 1, 70f) }, { "fern_02", (false, 0.32f, 2, 70f) }, { "fern_03", (false, 0.26f, 1, 70f) }, { "nettle_01", (false, 0.14f, 1, 70f) },
                { "brush_01", (false, 0.12f, 1, 70f) }, { "shrub_01", (false, 0.12f, 1, 70f) }, { "weed_01", (false, 0.14f, 1, 55f) },
                { "Hosta", (false, 0.12f, 1, 65f) }, { "Longleaf", (false, 0.12f, 1, 65f) }, { "Fireweed", (true, 0.08f, 1, 55f) }, { "Lavender", (true, 0.09f, 1, 55f) }, { "WhiteFlower", (true, 0.14f, 1, 55f) },
            };
            // the imported cards come at very different sizes: bring each to a natural height
            var cardScale = new Dictionary<string, float> { { "grass_01", 3.6f }, { "grass_02", 2.2f }, { "grass_03", 1.9f }, { "dandelion_01", 2.0f }, { "weed_01", 2.0f }, { "shrub_01", 0.6f } };
            foreach (var name in Cards)
            {
                var r = coverRules[name];
                bool grass = name.StartsWith("grass");
                var mat = VegMat("Cover_" + name, Tex("Foliage/" + name + ".png"), grass ? 0.35f : 0.5f, CullMode.Off, grass ? 0.09f : 0.06f);
                mat.SetColor("_BaseColor", grass ? new Color(0.62f, 1f, 0.50f) : new Color(0.85f, 1f, 0.80f));
                mat.SetFloat("_TransStrength", grass ? 0.9f : 0.7f); mat.SetFloat("_FlipBackNormals", 0f);
                mat.SetFloat("_FadeStart", r.radius * 0.8f); mat.SetFloat("_FadeEnd", r.radius);
                cover.Add(new IslandTerrain.CoverKind { mesh = SaveMesh(CardWithColors(name)), material = mat, meadow = r.meadow, chance = r.chance, maxCount = r.max, radius = r.radius, minHabitat = grass ? 0.5f : 0.12f,
                                                        scaleMul = cardScale.TryGetValue(name, out var sc) ? sc : 1f });
            }
            flora.SetFloat("_FadeStart", 52f); flora.SetFloat("_FadeEnd", 65f);
            for (int p = 0; p < FloraGenerator.PlantNames.Length; p++)
            {
                var name = FloraGenerator.PlantNames[p];
                var r = coverRules[name];
                cover.Add(new IslandTerrain.CoverKind { mesh = SaveMesh(FloraGenerator.Plant(p, "Plant_" + name)), material = flora, meadow = r.meadow, chance = r.chance, maxCount = r.max, radius = 65f, minHabitat = 0.12f });
            }

            var survivor = AvatarImporter.Import(Imp + "/Avatar/survivor.bytes", Gen + "/Avatar", avatarMat);

            AssetDatabase.SaveAssets();    // baking the terrain/water maps re-imports assets: persist every material first

            // ---------- scene ----------
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main; var sun = Object.FindFirstObjectByType<Light>();

            var terrain = IslandTerrain.Create();
            // the water maps are baked first: importing them reloads the terrain asset from disk
            var sea = IslandTerrain.Sea(terrain, seaMat);
            IslandTerrain.LakeWater(terrain, lakeMat);
            var coverData = ScriptableObject.CreateInstance<Wilds.CoverFieldData>();
            IslandTerrain.PlaceCover(terrain, cover.ToArray(), coverData);
            AssetDatabase.CreateAsset(coverData, Gen + "/CoverField.asset");
            EditorUtility.SetDirty(terrain.terrainData);
            AssetDatabase.SaveAssetIfDirty(terrain.terrainData);
            foreach (var m in new[] { seaMat, lakeMat }) { m.SetColor("_SkyColor", new Color(0.45f, 0.65f, 0.85f)); EditorUtility.SetDirty(m); }

            // light, sky and fog: the sky's horizon IS the fog colour, so the sea and the far island fade into it
            sun.transform.rotation = Quaternion.Euler(42, -35, 0);
            sun.color = new Color(1f, 0.95f, 0.84f); sun.intensity = 1.2f; sun.shadows = LightShadows.Hard;
            skyMat.SetColor("_Zenith", Zenith); skyMat.SetColor("_Horizon", Horizon); skyMat.SetColor("_Ground", Horizon * 0.82f);
            skyMat.SetVector("_SunDir", -sun.transform.forward); EditorUtility.SetDirty(skyMat);
            RenderSettings.skybox = skyMat; RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.66f, 0.78f); RenderSettings.ambientEquatorColor = new Color(0.50f, 0.56f, 0.55f); RenderSettings.ambientGroundColor = new Color(0.30f, 0.29f, 0.24f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = Horizon; RenderSettings.fogDensity = 0.0021f;

            // trees: an empty field here, filled by Phase 3B (branching trees with CC0 bark and leaves)
            var data = ScriptableObject.CreateInstance<Wilds.TreeFieldData>();
            data.positions = new Vector3[0]; data.yaw = new float[0]; data.scale = new float[0]; data.kind = new byte[0];
            AssetDatabase.CreateAsset(data, Gen + "/TreeField.asset");

            // player with the survivor avatar
            var spawn = IslandTerrain.Spawn;
            var player = new GameObject("Player");
            player.transform.position = new Vector3(spawn.x, IslandTerrain.WorldHeight(terrain, spawn.x, spawn.y) + 0.1f, spawn.y);
            player.transform.rotation = Quaternion.Euler(0, 20, 0);
            var cc = player.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.35f; cc.slopeLimit = 45f;
            var avatar = (GameObject)PrefabUtility.InstantiatePrefab(survivor, player.transform);
            avatar.transform.localPosition = Vector3.zero;

            var game = new GameObject("Game");
            var input = game.AddComponent<Wilds.InputBridge>();
            var inv = game.AddComponent<Wilds.Inventory>();
            var rig = cam.gameObject.AddComponent<Wilds.CameraRig>(); rig.target = player.transform; rig.input = input; rig.distance = 4.8f; rig.height = 1.7f; rig.Yaw = 20f; rig.Pitch = 16f;
            var pc = player.AddComponent<Wilds.PlayerController>(); pc.input = input; pc.rig = rig;
            var act = player.AddComponent<Wilds.PlayerActions>(); act.input = input; act.inventory = inv;
            var animr = player.AddComponent<Wilds.AvatarAnimator>(); animr.anim = avatar.GetComponentInChildren<Animation>(); animr.controller = pc; animr.actions = act;
            var bs = game.AddComponent<Wilds.BuildSystem>();
            bs.player = player.transform; bs.rig = rig; bs.inventory = inv; bs.ghostOk = ghostOk; bs.ghostBad = ghostBad;
            bs.defs = new[]
            {
                new Wilds.BuildDef { label = "Fogata", prefab = campfire, logs = 5, stones = 0, halfExtents = new Vector3(0.6f, 0.3f, 0.6f) },
                new Wilds.BuildDef { label = "Cimiento", prefab = foundation, logs = 4, stones = 0, halfExtents = new Vector3(1.5f, 0.15f, 1.5f), grid = 3f },
            };
            var loop = game.AddComponent<Wilds.GameLoop>(); loop.build = bs;
            var ui = new GameObject("UI").AddComponent<Wilds.TouchUI>();
            ui.input = input; ui.actions = act; ui.inventory = inv; ui.build = bs; ui.loop = loop;

            var coverField = new GameObject("GroundCover").AddComponent<Wilds.CoverField>();
            coverField.data = coverData; coverField.viewCamera = cam;
            var coverKinds = new List<Wilds.CoverField.Kind>();
            foreach (var k in cover) coverKinds.Add(new Wilds.CoverField.Kind { name = k.mesh.name, mesh = k.mesh, material = k.material, radius = k.radius });
            coverField.kinds = coverKinds.ToArray();

            var fieldGo = new GameObject("Forest");
            var field = fieldGo.AddComponent<Wilds.TreeField>();
            field.data = data; field.kinds = new Wilds.TreeField.Kind[0]; field.player = player.transform; field.viewCamera = cam;

            sea.GetComponent<Wilds.OceanFollow>().target = cam.transform;
            cam.nearClipPlane = 0.2f; cam.farClipPlane = 650f; cam.clearFlags = CameraClearFlags.Skybox;
            var cd = cam.GetComponent<UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = false; cd.antialiasing = AntialiasingMode.None; cd.renderShadows = true;
            cam.transform.position = player.transform.position + new Vector3(0, 3, -5);

            const string path = "Assets/Scenes/Main.unity";
            EditorSceneManager.SaveScene(scene, path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
            DynamicGI.UpdateEnvironment();
            ConfigureMobile();
            Phase2Setup.Apply();      // atmosphere, day/night clock, quality presets (terrain is not touched by it)
            Phase3A.Apply();          // realistic forest floor: CC0 PBR layers, height blend, clustered cover, logs and stumps
            Phase3B.Apply();          // branching trees in groves; re-scatters the cover and logs around them (terrain read only)
            // every material drawn with GPU instancing must keep the flag on disk
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Mats }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m.shader != null && (m.shader.name == "Wilds/Vegetation" || m.shader.name == "Universal Render Pipeline/Lit")) { m.enableInstancing = true; EditorUtility.SetDirty(m); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Wilds: island built (" + data.positions.Length + " trees, " + coverData.positions.Length + " ground-cover tufts) at " + path);
        }

        // ---------- helpers ----------

        static void SetupImports()
        {
            AssetDatabase.Refresh();
            foreach (var p in Directory.GetFiles(Imp, "*.*", SearchOption.AllDirectories))
            {
                string path = p.Replace('\\', '/');
                if (path.EndsWith(".obj"))
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                    mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importNormals = ModelImporterNormals.Calculate; mi.isReadable = true;
                    mi.SaveAndReimport();
                    continue;
                }
                if (!path.EndsWith(".jpg") && !path.EndsWith(".png")) continue;
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.textureType = path.Contains("_nor.") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.maxTextureSize = 512; ti.mipmapEnabled = true;
                if (path.Contains("/Foliage/")) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.5f; ti.wrapMode = TextureWrapMode.Clamp; }
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6 });
                ti.SaveAndReimport();
            }
        }

        static Texture2D Tex(string rel) { return AssetDatabase.LoadAssetAtPath<Texture2D>(Imp + "/" + rel); }

        static Material VegMat(string name, Texture tex, float cutoff, CullMode cull, float wind)
        {
            var m = ShaderMat(name, "Wilds/Vegetation");
            m.SetTexture("_BaseMap", tex); m.SetFloat("_Cutoff", cutoff); m.SetFloat("_Cull", (float)cull); m.SetFloat("_Wind", wind);
            m.renderQueue = cutoff > 0 ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material ShaderMat(string name, string shader)
        {
            string p = Mats + "/" + name + ".mat";
            var s = Shader.Find(shader);
            if (s == null) throw new System.Exception("Shader not found: " + shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, p); } else m.shader = s;
            return m;
        }

        static Material LitMat(string name, Color c, bool emissive = false)
        {
            var m = ShaderMat(name, "Universal Render Pipeline/Lit");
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
            var m = LitMat(name, c);
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent; m.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Transform Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(t);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            return g.transform;
        }

        static GameObject SavePrefab(string name, System.Func<GameObject> make, string folder = Prefabs)
        {
            var go = make();
            var p = PrefabUtility.SaveAsPrefabAsset(go, folder + "/" + name + ".prefab");
            Object.DestroyImmediate(go);
            return p;
        }

        static Mesh SaveMesh(Mesh m)
        {
            string p = Gen + "/" + m.name + ".asset";
            AssetDatabase.CreateAsset(m, p);
            return AssetDatabase.LoadAssetAtPath<Mesh>(p);
        }

        /// <summary>Copy of an imported plant card with AO (dark at the root) and wind weight (tips sway) in the vertex colour.</summary>
        internal static Mesh CardWithColors(string name)
        {
            var src = AssetDatabase.LoadAssetAtPath<Mesh>(Imp + "/Foliage/" + name + ".obj");
            var m = new Mesh { name = "Card_" + name };
            var v = src.vertices; float top = Mathf.Max(0.05f, src.bounds.max.y);
            var cols = new Color[v.Length]; var nrm = new Vector3[v.Length];
            // Normals: every card of a tuft would be lit as a flat plane (one half bright, the next dark: "boxes"). Instead each
            // vertex points up and away from the tuft's centre, so a tuft shades as one soft clump (grass most upward).
            float up = name.StartsWith("grass") || name == "dandelion_01" || name == "weed_01" ? 0.80f : 0.55f;
            for (int i = 0; i < v.Length; i++)
            {
                float f = Mathf.Clamp01(v[i].y / top);
                cols[i] = new Color(0.55f + 0.45f * f, 0.55f + 0.45f * f, 0.55f + 0.45f * f, f * f);
                var radial = new Vector3(v[i].x, 0.15f, v[i].z).normalized;
                nrm[i] = Vector3.Lerp(radial, Vector3.up, up).normalized;
            }
            m.vertices = v; m.uv = src.uv; m.normals = nrm; m.colors = cols; m.triangles = src.triangles;
            m.RecalculateBounds();
            return m;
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
