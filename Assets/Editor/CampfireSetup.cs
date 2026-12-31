using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Wilds.Gameplay;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// The two realistic campfires, built from CC0 scans (see Assets/Art/Imported/CREDITS.md):
    ///   Campfire.prefab       sticks with bark, ash and leaves (keeps its GUID and root, so Main already uses it)
    ///   CampfireStone.prefab  the same sticks inside a ring of real stones
    /// Both carry a CampfireVisual whose FirePoint holds only the fire: coals, flames, sparks and one light without shadows.
    /// The solid pieces are direct children in building order. Can be run again at any time.
    /// </summary>
    public static class CampfireSetup
    {
        const string Src = "Assets/Art/Imported/CC0/Campfire/", Mats = "Assets/Art/Materials/";
        const string Basic = "Assets/Prefabs/Campfire.prefab", Stone = "Assets/Prefabs/CampfireStone.prefab";
        const float FireHeight = 0.55f;       // above the collider: BuildSystem checks the line of sight to this point

        [MenuItem("Wilds/Fogatas realistas (prefabs)")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            Texture("campfire_wood_diff.jpg", 1024, false); Texture("campfire_wood_nor.jpg", 1024, true);
            Texture("campfire_stone_diff.jpg", 1024, false); Texture("campfire_stone_nor.jpg", 1024, true);
            Texture("campfire_litter_diff.png", 1024, false); Texture("campfire_coals.png", 256, false);
            Texture("campfire_flame_15x4.png", 2048, false, true); Texture("campfire_spark.png", 64, false, true);
            Model();

            var pieces = new Dictionary<string, Transform>();
            foreach (Transform t in AssetDatabase.LoadAssetAtPath<GameObject>(Src + "campfire_cc0.fbx").transform) pieces[t.name] = t;
            var wood = Solid("Campfire_Wood", "campfire_wood", CullMode.Back);
            var stone = Solid("Campfire_Stone", "campfire_stone", CullMode.Back);
            var litter = Solid("Campfire_Litter", "campfire_litter", CullMode.Off);
            var fx = new Fx
            {
                coals = Unlit("Campfire_Coals", "Universal Render Pipeline/Unlit", "campfire_coals.png", null),
                flame = Unlit("Campfire_Flame", "Universal Render Pipeline/Particles/Unlit", "campfire_flame_15x4.png", BlendMode.OneMinusSrcAlpha),
                spark = Unlit("Campfire_Spark", "Universal Render Pipeline/Particles/Unlit", "campfire_spark.png", BlendMode.One),
                coalMesh = pieces["Brasas"].GetComponent<MeshFilter>().sharedMesh
            };

            var sticks = new[] { ("Palos_1", wood), ("Palos_2", wood), ("Palos_3", wood) };
            Prefab(Basic, new Vector3(1f, 0.5f, 1f), pieces, fx, sticks, new[] { ("Hojas_1", litter), ("Hojas_2", litter), ("Ceniza", litter) });
            Prefab(Stone, new Vector3(1.3f, 0.5f, 1.3f), pieces, fx,
                new[] { ("Piedras_1", stone), ("Piedras_2", stone), ("Piedras_3", stone), ("Piedras_4", stone) }, sticks,
                new[] { ("Hojas_1", litter), ("Ceniza", litter) });
            AssetDatabase.SaveAssets();
            Debug.Log("Wilds: fogatas listas - " + Basic + ", " + Stone);
        }

        struct Fx { public Material coals, flame, spark; public Mesh coalMesh; }

        static void Prefab(string path, Vector3 box, Dictionary<string, Transform> pieces, Fx fx, params (string name, Material mat)[][] groups)
        {
            // An existing prefab keeps its root object: the scene points at that id.
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            var root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            try
            {
                for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                foreach (var group in groups)
                    foreach (var (name, mat) in group)
                        Piece(name, pieces[name].GetComponent<MeshFilter>().sharedMesh, mat, root.transform, pieces[name].localPosition, mat.name != "Campfire_Litter");

                var bc = root.GetComponent<BoxCollider>(); if (bc == null) bc = root.AddComponent<BoxCollider>();
                bc.size = box; bc.center = new Vector3(0, box.y * 0.5f, 0);

                var fire = new GameObject("FirePoint").transform;
                fire.SetParent(root.transform, false); fire.localPosition = new Vector3(0, FireHeight, 0);
                Fire(fire, fx);

                var visual = root.GetComponent<CampfireVisual>(); if (visual == null) visual = root.AddComponent<CampfireVisual>();
                var so = new SerializedObject(visual);
                so.FindProperty("firePoint").objectReferenceValue = fire; so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root); }
        }

        static void Piece(string name, Mesh mesh, Material mat, Transform parent, Vector3 at, bool shadow)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // ------------------------------------------------------------------ fire
        static void Fire(Transform fire, Fx fx)
        {
            var ground = new Vector3(0, -FireHeight, 0);
            Piece("Brasas", fx.coalMesh, fx.coals, fire, ground, false);

            var lgo = new GameObject("Luz"); lgo.transform.SetParent(fire, false); lgo.transform.localPosition = new Vector3(0, 0.15f, 0);
            var lamp = lgo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = new Color32(0xFF, 0x8A, 0x2B, 0xFF); lamp.intensity = 5.5f; lamp.range = 13f;
            lamp.shadows = LightShadows.None; lamp.renderMode = LightRenderMode.ForcePixel;
            lgo.AddComponent<FireFlicker>().flickerAmount = 0.2f;

            // Flames: a few upright cards, each playing the 60-frame simulation once from a random frame.
            var ps = Particles("Llamas", fire, ground + new Vector3(0, 0.05f, 0), fx.flame, 8, out var pr);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.1f); main.startSpeed = 0f; main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.42f, 0.58f); main.startSizeY = new ParticleSystem.MinMaxCurve(0.80f, 1.15f); main.startSizeZ = 1f;
            var em = ps.emission; em.rateOverTime = 3.4f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.13f; sh.rotation = new Vector3(90, 0, 0);
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true; sheet.numTilesX = 15; sheet.numTilesY = 4; sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f); sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0, 1, 1));
            Fade(ps, new Color(1f, 0.97f, 0.9f), new Color(1f, 0.62f, 0.4f), 0.22f, 0.65f, 0.95f);
            pr.renderMode = ParticleSystemRenderMode.VerticalBillboard; pr.pivot = new Vector3(0, 0.36f, 0); pr.flip = new Vector3(0.5f, 0, 0);

            // Sparks: tiny additive dots that rise, drift and cool down.
            ps = Particles("Chispas", fire, ground + new Vector3(0, 0.15f, 0), fx.spark, 14, out pr);
            main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 2.0f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.032f); main.simulationSpace = ParticleSystemSimulationSpace.World;
            em = ps.emission; em.rateOverTime = 6f;
            sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 14f; sh.radius = 0.12f; sh.rotation = new Vector3(-90, 0, 0);
            var noise = ps.noise; noise.enabled = true; noise.quality = ParticleSystemNoiseQuality.Low; noise.strength = 0.35f; noise.frequency = 0.9f;
            Fade(ps, new Color(1f, 0.72f, 0.3f), new Color(1f, 0.2f, 0.04f), 0.05f, 0.6f, 1f);
        }

        static ParticleSystem Particles(string name, Transform parent, Vector3 at, Material mat, int max, out ParticleSystemRenderer pr)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = at;
            var ps = go.AddComponent<ParticleSystem>(); pr = go.GetComponent<ParticleSystemRenderer>();
            var main = ps.main; main.loop = true; main.prewarm = true; main.maxParticles = max; main.duration = 4f; main.playOnAwake = true;
            main.cullingMode = ParticleSystemCullingMode.PauseAndCatchup;
            pr.sharedMaterial = mat; pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
            pr.lightProbeUsage = LightProbeUsage.Off; pr.reflectionProbeUsage = ReflectionProbeUsage.Off; pr.maxParticleSize = 3f;
            return ps;
        }

        static void Fade(ParticleSystem ps, Color from, Color to, float full, float hold, float alpha)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(from, 0), new GradientColorKey(from, hold), new GradientColorKey(to, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(alpha, full), new GradientAlphaKey(alpha, hold), new GradientAlphaKey(0, 1) });
            var c = ps.colorOverLifetime; c.enabled = true; c.color = g;
        }

        // ------------------------------------------------------------------ assets
        static void Model()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(Src + "campfire_cc0.fbx");
            mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = mi.importCameras = mi.importLights = mi.importBlendShapes = false;
            mi.importTangents = ModelImporterTangents.CalculateMikk; mi.isReadable = false; mi.meshCompression = ModelImporterMeshCompression.Low;
            mi.SaveAndReimport();
        }

        static void Texture(string file, int size, bool normal, bool alpha = false)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(Src + file);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal; ti.maxTextureSize = size; ti.mipmapEnabled = true; ti.isReadable = false;
            ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.wrapMode = alpha ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = size, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
        }

        static Material Asset(string name, string shader)
        {
            var sh = Shader.Find(shader); if (sh == null) throw new Exception("Falta el shader " + shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + name + ".mat");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, Mats + name + ".mat"); }
            m.shader = sh; EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Wood, stone and litter use the game's own opaque shader: same light, fog and grade as the stumps on the ground.</summary>
        static Material Solid(string name, string tex, CullMode cull)
        {
            var m = Asset(name, "Wilds/Vegetation");
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Src + tex + "_diff" + (tex == "campfire_litter" ? ".png" : ".jpg")));
            var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(Src + tex + "_nor.jpg");
            m.SetTexture("_BumpMap", nor); m.SetFloat("_UseNormalMap", nor != null ? 1 : 0); CoreUtils.SetKeyword(m, "_NORMALMAP", nor != null);
            m.SetFloat("_NoReceive", 1); m.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            m.SetFloat("_Cutoff", 0); m.SetFloat("_Wind", 0); m.SetFloat("_AOStrength", 1); m.SetFloat("_Cull", (float)cull);
            m.SetFloat("_FadeStart", 0); m.SetFloat("_FadeEnd", 0); m.SetFloat("_TransStrength", 0);
            m.renderQueue = (int)RenderQueue.Geometry;
            return m;
        }

        /// <summary>dst = null: opaque. Otherwise SrcAlpha / dst blending, no depth write; soft particles stay off (no depth texture).</summary>
        static Material Unlit(string name, string shader, string tex, BlendMode? dst)
        {
            var m = Asset(name, shader);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Src + tex)); m.SetColor("_BaseColor", Color.white);
            if (dst == null) return m;
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", dst == BlendMode.One ? 2 : 0); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)dst.Value);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)dst.Value);
            m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }
    }
}
