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
            var needleTex = PineGenerator.NeedleTexture(Gen + "/PineNeedles.png");
            var sapTex = FloraGenerator.SaplingAtlas(Gen + "/SaplingAtlas.png");
            var floraTex = FloraGenerator.FloraAtlas(Gen + "/FloraAtlas.png");
            // one material per LOD: the dither cross-fade bands differ (LOD0 fades out, LOD1 fades in then out, LOD2 fades in)
            var barkTex = Tex("Trees/pine_bark_diff.jpg");
            var bark = new Material[3]; var needles = new Material[3];
            for (int l = 0; l < 3; l++)
            {
                bark[l] = VegMat("PineBark_L" + l, barkTex, 0f, CullMode.Back, 0.10f);
                bark[l].SetColor("_BaseColor", new Color(1f, 0.86f, 0.78f));          // warmer, reddish bark (ref)
                bark[l].SetFloat("_FlipBackNormals", 1f);
                needles[l] = VegMat("PineNeedles_L" + l, needleTex, 0.5f, CullMode.Off, 0.12f);
                needles[l].SetFloat("_FlipBackNormals", 0f);                           // baked volume normals: never flipped
                needles[l].SetFloat("_TransStrength", 2.2f); needles[l].SetFloat("_TransPower", 2.4f);
                needles[l].SetColor("_TransColor", new Color(0.72f, 0.92f, 0.30f));
                var inBand = l > 0 ? new Vector4(LodBand(l, true).x, LodBand(l, true).y, 0, 0) : Vector4.zero;
                var outBand = l < 2 ? new Vector4(LodBand(l, false).x, LodBand(l, false).y, 0, 0) : Vector4.zero;
                foreach (var m in new[] { bark[l], needles[l] }) { m.SetVector("_LodIn", inBand); m.SetVector("_LodOut", outBand); EditorUtility.SetDirty(m); }
            }
            var sapLeaves = VegMat("SaplingLeaves", sapTex, 0.5f, CullMode.Off, 0.10f);
            sapLeaves.SetFloat("_TransStrength", 0.9f); sapLeaves.SetColor("_TransColor", new Color(0.75f, 0.92f, 0.30f));
            var sapBark = VegMat("SaplingBark", barkTex, 0f, CullMode.Back, 0.10f);
            foreach (var m in new[] { sapLeaves, sapBark }) { m.SetVector("_LodOut", new Vector4(60f - Wilds.LodBands.SaplingFade, 60f, 0, 0)); EditorUtility.SetDirty(m); }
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

            // pines: three variants x three real-3D LODs; saplings: four variants
            var kinds = new List<Wilds.TreeField.Kind>();
            for (int v = 0; v < PineGenerator.Specs.Length; v++)
            {
                var lod0 = SaveMesh(PineGenerator.Build(v, 0, "Pine" + v + "_LOD0"));
                var lod1 = SaveMesh(PineGenerator.Build(v, 1, "Pine" + v + "_LOD1"));
                var lod2 = SaveMesh(PineGenerator.Build(v, 2, "Pine" + v + "_LOD2"));
                var spec = PineGenerator.Specs[v];
                int vv = v;
                var near = SavePrefab("PineNear" + v, () =>
                {
                    var g = new GameObject("Pine" + vv);
                    var model = new GameObject("Model"); model.transform.SetParent(g.transform, false);
                    model.AddComponent<MeshFilter>().sharedMesh = lod0;
                    var mr = model.AddComponent<MeshRenderer>(); mr.sharedMaterials = new[] { bark[0], needles[0] }; mr.shadowCastingMode = ShadowCastingMode.On;
                    var cc = g.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 3f, 0); cc.radius = spec.baseRadius * 1.1f; cc.height = 6f;
                    var rn = g.AddComponent<Wilds.ResourceNode>(); rn.drop = Wilds.ItemType.Log; rn.hitsToBreak = 6; rn.dropCount = 4; rn.dropPrefab = logDrop;
                    return g;
                });
                kinds.Add(new Wilds.TreeField.Kind { name = "Pine" + v, lod1 = lod1, lod1Materials = new[] { bark[1], needles[1] }, lod2 = lod2, lod2Materials = new[] { bark[2], needles[2] }, nearPrefab = near });
            }
            for (int v = 0; v < 4; v++)
            {
                var m = SaveMesh(FloraGenerator.Sapling(v, "Sapling_" + FloraGenerator.SaplingNames[v]));
                kinds.Add(new Wilds.TreeField.Kind { name = FloraGenerator.SaplingNames[v], lod1 = m, lod1Materials = new[] { sapBark, sapLeaves }, maxDistance = 60f });
            }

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

            // trees
            var data = ScriptableObject.CreateInstance<Wilds.TreeFieldData>();
            PlaceTrees(terrain, data);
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
            field.data = data; field.kinds = kinds.ToArray(); field.player = player.transform; field.viewCamera = cam;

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
            // every material drawn with GPU instancing must keep the flag on disk
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Mats }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m.shader != null && (m.shader.name == "Wilds/Vegetation" || m.shader.name == "Universal Render Pipeline/Lit")) { m.enableInstancing = true; EditorUtility.SetDirty(m); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Wilds: island built (" + data.positions.Length + " trees, " + coverData.positions.Length + " ground-cover tufts) at " + path);
        }

        // ---------- trees ----------

        static void PlaceTrees(Terrain t, Wilds.TreeFieldData data)
        {
            var rnd = new System.Random(2024);
            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>();
            var taken = new HashSet<long>();
            long Key(float x, float z) { return ((long)Mathf.FloorToInt(x / 3f) << 32) ^ (uint)Mathf.FloorToInt(z / 3f); }
            bool Free(float x, float z, int ring = 1)
            {
                for (int ox = -ring; ox <= ring; ox++) for (int oz = -ring; oz <= ring; oz++) if (taken.Contains(Key(x + ox * 3f, z + oz * 3f))) return false;
                return true;
            }
            bool Ok(float x, float z, float minH, float maxH, float minNy)
            {
                float h = IslandTerrain.WorldHeight(t, x, z);
                if (h < minH || h > maxH || IslandTerrain.NormalY(t, x, z) < minNy) return false;
                if (IslandTerrain.LakeD(x, z) < 1.8f) return false;
                if (IslandTerrain.TrailDistance(x, z, out _, out _, out _) < 3.5f) return false;
                return Vector2.Distance(new Vector2(x, z), IslandTerrain.Spawn) >= 26f;
            }
            void Add(float x, float z, byte k, float s)
            {
                pos.Add(new Vector3(x, IslandTerrain.WorldHeight(t, x, z) - 0.05f, z)); yaw.Add((float)rnd.NextDouble() * 360f); scale.Add(s); kind.Add(k);
                taken.Add(Key(x, z));
            }
            float R() => (float)rnd.NextDouble();

            // a few pines close to the meadow, so the first logs are near
            for (int i = 0, guard = 0; i < 12 && guard < 400; guard++)
            {
                float a = R() * 6.283f, d = 27f + R() * 12f;
                float x = IslandTerrain.Spawn.x + Mathf.Cos(a) * d, z = IslandTerrain.Spawn.y + Mathf.Sin(a) * d;
                if (!Ok(x, z, 5f, 165f, 0.82f) || !Free(x, z)) continue;
                Add(x, z, (byte)(R() < 0.5f ? 0 : 1), 0.92f + 0.08f * R()); i++;
            }
            // pine stands: jittered 7 m grid weighted by the forest mask
            for (float gx = 3; gx < IslandTerrain.Size; gx += 6f)
                for (float gz = 3; gz < IslandTerrain.Size; gz += 6f)
                {
                    float x = gx + R() * 5f, z = gz + R() * 5f;
                    if (R() > Smooth(0.12f, 0.40f, IslandTerrain.ForestMask(x, z))) continue;
                    if (!Ok(x, z, 5f, 165f, 0.82f) || !Free(x, z)) continue;
                    float r = R();
                    Add(x, z, (byte)(r < 0.33f ? 0 : r < 0.72f ? 1 : 2), 0.92f + 0.08f * R());
                }
            // saplings under and between the pines
            for (float gx = 2; gx < IslandTerrain.Size; gx += 9f)
                for (float gz = 2; gz < IslandTerrain.Size; gz += 9f)
                {
                    float x = gx + R() * 8f, z = gz + R() * 8f;
                    float f = IslandTerrain.ForestMask(x, z);
                    if (R() > 0.20f + 0.40f * Smooth(0.2f, 0.5f, f)) continue;
                    if (!Ok(x, z, 4.5f, 150f, 0.85f) || !Free(x, z, 0)) continue;
                    Add(x, z, (byte)(3 + rnd.Next(4)), 0.88f + 0.24f * R());
                }
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray();
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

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

        /// <summary>The (start, end) distance of the band where LOD l fades in (in = true) or out (in = false).</summary>
        static Vector2 LodBand(int l, bool fadeIn)
        {
            if (fadeIn) return l == 1 ? new Vector2(Wilds.LodBands.NearStart, Wilds.LodBands.NearEnd) : new Vector2(Wilds.LodBands.FarStart, Wilds.LodBands.FarEnd);
            return l == 0 ? new Vector2(Wilds.LodBands.NearStart, Wilds.LodBands.NearEnd) : new Vector2(Wilds.LodBands.FarStart, Wilds.LodBands.FarEnd);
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
