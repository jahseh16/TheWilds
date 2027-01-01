using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Wilds
{
    /// <summary>
    /// Device-side cost breakdown, off unless the app is launched with the intent extra "wilds_probe":
    ///   adb shell am start -n com.thewilds.survival/com.unity3d.player.UnityPlayerGameActivity -e wilds_probe "base;hard;hard+msaa1"
    /// Each ';' separated step applies its '+' separated switches, waits for the frame time to settle, averages it over a few
    /// seconds and writes a "WildsProbe" line to logcat (average, 95th percentile, what was drawn), then restores
    /// everything. The value "1" runs the default list. Position switches: "dense" moves the survivor into the densest part
    /// of the forest facing the most trees (stays for the next steps), "walk" walks forward while slowly turning, "turn"
    /// turns in place. "dyn" lets DynamicResolution run during the step (it is held at 100 % otherwise); "long" measures
    /// longer. Comparisons: "nomask" (terrain without mask reads), "flat0+basemap150" (the terrain before C+A, which is the
    /// default now), "imp0" (Island's far trees without impostors),
    /// "impold" (their first set, without light or volume), "covdistN" (far grass to N metres, 0 = off), "atmos0" and "mist0"
    /// (the daylight and the mist as they were before), "zoom4" (a 4x scope), "scope" (the scope opening and closing:
    /// see "max" for a hitch), "lodbiasN" (logs and stumps: 0.5 is the default, 1.4 as before), "cannibalsN" (N of them before the camera, 5 by default; after "night", with their flames), "rimquad" (HUD rims as
    /// full quads, as before), "leaves0" (trees, saplings and bushes without foliage), "covfar0" (Island's
    /// grass without its far mesh), "terrain0" (both islands), "debris0" (logs and stumps). Far ground (both islands):
    /// "basemapN" (full detail to N metres, the fade band follows), "bmres1024" (double the basemap resolution), "anisoN"
    /// (anisotropic level of the ground textures; 1 is the default), "macro" or "macroN" (grey grain every 14 or N metres
    /// on the far ground) and "macrokN" (its strength, percent, 50 by default). "ref" marks a step: the ones after it also
    /// log their difference in ms against it. "fires" lights both campfires in front of the survivor. Places (stay for the next steps): "at=x_z_yaw_pitch", "home" (the spawn
    /// point). Nothing changes for players.
    /// </summary>
    public class PerfProbe : MonoBehaviour
    {
        const string DefaultSteps = "base;rs0.75;msaa1;shadowsoff;hard;casc1;cover0;tree0;near0;nearsh0;terrain0;shafts0;ui0;empty;base";

        public static void StartIfRequested(GameObject host)
        {
            if (Application.platform != RuntimePlatform.Android) return;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = activity.Call<AndroidJavaObject>("getIntent");
                if (intent == null || !intent.Call<bool>("hasExtra", "wilds_probe")) return;
                string s = intent.Call<string>("getStringExtra", "wilds_probe");
                host.AddComponent<PerfProbe>().spec = string.IsNullOrEmpty(s) || s == "1" ? DefaultSteps : s;
            }
            catch (Exception e) { Debug.LogWarning("WildsProbe: intent not readable: " + e.Message); }
        }

        string spec;
        UniversalRenderPipelineAsset asset;
        Light sun; CoverField cover; TreeField trees; LightShafts shafts; Canvas[] canvases; Camera cam;
        WildlifeField wildlife; AvatarAnimator avatar;
        string[] steps; int step = -1; float t, acc; int frames;
        float settle = 2f, window = 5f;
        float refMs;                    // frame time of the last "ref" step
        readonly float[] samples = new float[4096];
        PlayerController player; CharacterController cc; CameraRig rig; InputBridge input; DynamicResolution dyn;
        bool walking, turning;
        Vector3 home; float homeYaw, homePitch;
        readonly List<Action> undo = new List<Action>();

        System.Collections.IEnumerator Start()
        {
            yield return new WaitForSeconds(8f);           // scene, pools and shaders warmed up
            asset = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
            sun = RenderSettings.sun;
            cover = CoverField.Island();
            trees = FindFirstObjectByType<TreeField>();
            shafts = FindFirstObjectByType<LightShafts>();
            canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            cam = Camera.main;
            player = FindFirstObjectByType<PlayerController>();
            cc = player != null ? player.GetComponent<CharacterController>() : null;
            rig = FindFirstObjectByType<CameraRig>();
            input = FindFirstObjectByType<InputBridge>();
            dyn = FindFirstObjectByType<DynamicResolution>();
            wildlife = FindFirstObjectByType<WildlifeField>();
            avatar = FindFirstObjectByType<AvatarAnimator>();
            if (dyn != null) dyn.enabled = false;           // fixed 100 % unless a step says "dyn"
            if (player != null) home = player.transform.position;
            if (rig != null) { homeYaw = rig.Yaw; homePitch = rig.Pitch; }
            steps = spec.Split(';');
            Debug.Log($"WildsProbe: start {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} steps={steps.Length}");
            Next();
        }

        void Apply(string tok)
        {
            float F(string p) => float.Parse(tok.Substring(p.Length), System.Globalization.CultureInfo.InvariantCulture);
            if (tok == "base" || tok == "ref" || tok.Length == 0) return;
            if (tok.StartsWith("aniso")) { Aniso((int)F("aniso")); return; }
            if (tok.StartsWith("macrok")) { Macro(macroTile, F("macrok") / 100f); return; }
            if (tok.StartsWith("macro")) { Macro(tok.Length > 5 ? F("macro") : 14f, macroStrength); return; }
            if (tok == "dense") { MoveToDenseForest(); return; }
            if (tok == "home") { Place(home, homeYaw, homePitch); return; }
            if (tok.StartsWith("at="))
            {
                var v = tok.Substring(3).Split('_');
                float N(int i) => float.Parse(v[i], System.Globalization.CultureInfo.InvariantCulture);
                var p = new Vector3(N(0), 0f, N(1)); p.y = Ground(p) + 0.1f;
                Place(p, N(2), N(3)); return;
            }
            if (tok == "nomask") { Shader.EnableKeyword("WILDS_SPLAT_NOMASK"); undo.Add(() => Shader.DisableKeyword("WILDS_SPLAT_NOMASK")); return; }
            if (tok == "flat" || tok == "flat0")
            {
                // "flat" is the default since C+A; "flat0+basemap150" is the terrain as it was before
                bool was = Shader.IsKeywordEnabled(HighQuality.FlatGroundKeyword);
                SetFlat(tok == "flat"); undo.Add(() => SetFlat(was)); return;
            }
            if (tok.StartsWith("lodbias")) { float o = QualitySettings.lodBias; QualitySettings.lodBias = F("lodbias"); undo.Add(() => QualitySettings.lodBias = o); return; }
            if (tok == "rimquad") { HudStyle.QuadRims(true); undo.Add(() => HudStyle.QuadRims(false)); return; }
            if (tok == "imp" || tok == "imp0")
            {
                // "imp" is the default; "imp0" draws the far trees with their crown meshes again
                bool was = trees.farImpostors;
                trees.SetFarImpostors(tok == "imp"); undo.Add(() => trees.SetFarImpostors(was)); return;
            }
            if (tok == "impold") { trees.SetFarImpostors(true, true); undo.Add(() => trees.SetFarImpostors(true)); return; }
            if (tok == "atmos0") { TimeOfDay.AtmosphereOff = true; undo.Add(() => TimeOfDay.AtmosphereOff = false); return; }
            if (tok == "mist0") { TimeOfDay.MistOff = true; undo.Add(() => TimeOfDay.MistOff = false); return; }
            if (tok.StartsWith("covdist"))
            {
                foreach (var f in FindObjectsByType<CoverField>(FindObjectsSortMode.None)) { var ff = f; float o = ff.distantRadius; ff.distantRadius = F("covdist"); undo.Add(() => ff.distantRadius = o); }
                return;
            }
            if (tok == "zoom4") { Zoom(true); undo.Add(() => Zoom(false)); return; }
            if (tok == "scope") { scoping = true; undo.Add(() => { scoping = false; Zoom(false); }); return; }
            if (tok == "leaves0") { RemoveLeaves(); return; }
            if (tok == "covfar0")
            {
                foreach (var f in FindObjectsByType<CoverField>(FindObjectsSortMode.None))
                    foreach (var k in f.kinds)
                    {
                        if (!k.name.StartsWith("Grass") || k.farMesh == null) continue;
                        var kk = k; var ff = f; var m = k.farMesh;
                        kk.farMesh = null; ff.RefreshBands(); undo.Add(() => { kk.farMesh = m; ff.RefreshBands(); });
                    }
                return;
            }
            if (tok == "debris0")
            {
                var root = GameObject.Find("ForestDebris");
                if (root != null) foreach (var r in root.GetComponentsInChildren<Renderer>()) { var rr = r; rr.forceRenderingOff = true; undo.Add(() => rr.forceRenderingOff = false); }
                return;
            }
            if (tok == "walk") { walking = true; undo.Add(() => { walking = false; input.UiMove = Vector2.zero; }); return; }
            if (tok == "turn") { turning = true; undo.Add(() => turning = false); return; }
            if (tok == "long") { settle = 8f; window = 8f; undo.Add(() => { settle = 2f; window = 5f; }); return; }
            if (tok == "lod0off") { trees.drawNear = false; undo.Add(() => trees.drawNear = true); return; }
            if (tok == "lod1off") { trees.drawMedium = false; undo.Add(() => trees.drawMedium = true); return; }
            if (tok == "lod2off") { trees.drawFar = false; undo.Add(() => trees.drawFar = true); return; }
            if (tok == "prime0")
            {
                var r = asset.scriptableRenderer as UniversalRenderer;
                var o = r.depthPrimingMode; r.depthPrimingMode = DepthPrimingMode.Disabled; undo.Add(() => r.depthPrimingMode = o); return;
            }
            if (tok == "clouds0") { SkyClouds.Off = true; undo.Add(() => SkyClouds.Off = false); return; }
            if (tok == "sky0") { var o = cam.clearFlags; cam.clearFlags = CameraClearFlags.SolidColor; undo.Add(() => cam.clearFlags = o); return; }
            if (tok == "water0")
            {
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (r.sharedMaterial != null && r.sharedMaterial.shader.name.Contains("Water")) { var rr = r; rr.forceRenderingOff = true; undo.Add(() => rr.forceRenderingOff = false); }
                return;
            }
            if (tok.StartsWith("covr")) { float o = cover.radiusScale; cover.radiusScale = F("covr"); undo.Add(() => cover.radiusScale = o); return; }
            if (tok == "bmres1024")
            {
                foreach (var terrain in Terrain.activeTerrains)
                {
                    var data = terrain.terrainData;
                    int previous = data.baseMapResolution;
                    if (previous == 1024) continue;
                    undo.Add(() => { data.baseMapResolution = previous; data.SetBaseMapDirty(); });
                    data.baseMapResolution = 1024;
                    data.SetBaseMapDirty();
                }
                return;
            }
            if (tok.StartsWith("basemap"))
            {
                float distance = F("basemap");
                foreach (var terrain in Terrain.activeTerrains)
                {
                    float previous = terrain.basemapDistance;
                    HighQuality.SetBasemapDistance(terrain, distance);
                    undo.Add(() => HighQuality.SetBasemapDistance(terrain, previous));
                }
                return;
            }
            if (tok.StartsWith("pixerr")) { foreach (var t in Terrain.activeTerrains) { var tt = t; float o = t.heightmapPixelError; tt.heightmapPixelError = F("pixerr"); undo.Add(() => tt.heightmapPixelError = o); } return; }
            if (tok == "clip1") { HighQuality.DepthPrimedShading = false; undo.Add(() => HighQuality.DepthPrimedShading = true); return; }
            if (tok == "trans0" || tok == "nmap0")
            {
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (m == null || m.shader == null || m.shader.name != "Wilds/Vegetation") continue;
                    var mm = m;
                    if (tok == "trans0") { float o = mm.GetFloat("_TransStrength"); mm.SetFloat("_TransStrength", 0f); undo.Add(() => mm.SetFloat("_TransStrength", o)); }
                    else if (mm.IsKeywordEnabled("_NORMALMAP")) { mm.DisableKeyword("_NORMALMAP"); undo.Add(() => mm.EnableKeyword("_NORMALMAP")); }
                }
                return;
            }
            if (tok == "covgrass0" || tok == "covleaf0" || tok == "covfern0" || tok == "covbush0")
            {
                // one group of ground cover off: grass / leaf litter / ferns / nettle, shrub, brush and weed
                foreach (var k in cover.kinds)
                {
                    string n = k.name;
                    bool hit = tok == "covgrass0" ? n.StartsWith("Grass") : tok == "covleaf0" ? n.StartsWith("Leaves") : tok == "covfern0" ? n.StartsWith("fern")
                             : (n.StartsWith("nettle") || n.StartsWith("shrub") || n.StartsWith("brush") || n.StartsWith("weed"));
                    if (!hit) continue;
                    var kk = k; float o = kk.radius; kk.radius = 0f; undo.Add(() => kk.radius = o);
                }
                return;
            }
            if (tok == "near1")
            {
                // near trees drawn with their LOD1 mesh (the one their shadow already uses): the cost of LOD0's triangles
                foreach (Transform p in trees.transform)
                {
                    var model = p.Find("Model"); var shadow = p.Find("Shadow");
                    if (model == null || shadow == null) continue;
                    var mf = model.GetComponent<MeshFilter>(); var sf = shadow.GetComponent<MeshFilter>();
                    if (mf == null || sf == null) continue;
                    var o = mf.sharedMesh; mf.sharedMesh = sf.sharedMesh; undo.Add(() => { if (mf != null) mf.sharedMesh = o; });
                }
                return;
            }
            if (tok == "mid2")
            {
                // trees of the LOD1 band drawn with their LOD2 crown mesh: the cost of LOD1's triangles and cards
                foreach (var k in trees.kinds)
                {
                    if (k.lod1 == null || k.lod2 == null) continue;
                    var kk = k; var m = k.lod1; var mats = k.lod1Materials;
                    kk.lod1 = kk.lod2; kk.lod1Materials = kk.lod2Materials;
                    undo.Add(() => { kk.lod1 = m; kk.lod1Materials = mats; });
                }
                return;
            }
            if (tok == "grade0") { TimeOfDay.GradeOff = true; undo.Add(() => TimeOfDay.GradeOff = false); return; }
            if (tok == "fog0") { RenderSettings.fog = false; undo.Add(() => RenderSettings.fog = true); return; }
            if (tok == "night" || tok == "noon")
            {
                var tod = FindFirstObjectByType<TimeOfDay>(); float o = tod.time; bool run = tod.running;
                tod.running = false; tod.time = tok == "night" ? TimeOfDay.MomentTimes[4] : 0.5f; tod.Apply();
                undo.Add(() => { tod.time = o; tod.running = run; tod.Apply(); }); return;
            }
            if (tok == "fires") { LightFires(); return; }
            if (tok == "dyn") { dyn.enabled = true; undo.Add(() => dyn.enabled = false); return; }
            if (tok.StartsWith("rs")) { float o = asset.renderScale; asset.renderScale = F("rs"); undo.Add(() => asset.renderScale = o); }
            else if (tok.StartsWith("msaa")) { int o = asset.msaaSampleCount; asset.msaaSampleCount = (int)F("msaa"); undo.Add(() => asset.msaaSampleCount = o); }
            else if (tok.StartsWith("casc")) { int o = asset.shadowCascadeCount; asset.shadowCascadeCount = (int)F("casc"); undo.Add(() => asset.shadowCascadeCount = o); }
            else if (tok.StartsWith("res")) { int o = asset.mainLightShadowmapResolution; asset.mainLightShadowmapResolution = (int)F("res"); undo.Add(() => asset.mainLightShadowmapResolution = o); }
            else if (tok.StartsWith("sdist")) { float o = asset.shadowDistance; asset.shadowDistance = F("sdist"); undo.Add(() => asset.shadowDistance = o); }
            else if (tok.StartsWith("lod1r")) { float o = trees.lod1Radius; trees.lod1Radius = F("lod1r"); undo.Add(() => trees.lod1Radius = o); }
            else if (tok.StartsWith("farr")) { float o = trees.farRadius; trees.farRadius = F("farr"); undo.Add(() => trees.farRadius = o); }
            else if (tok.StartsWith("far")) { float o = cam.farClipPlane; cam.farClipPlane = F("far"); undo.Add(() => cam.farClipPlane = o); }
            else if (tok == "hard")
            {
                // TimeOfDay re-applies the sun's shadow type every frame: switch its source too
                var o = sun.shadows; var ot = TimeOfDay.SunShadows;
                TimeOfDay.SunShadows = LightShadows.Hard; sun.shadows = LightShadows.Hard;
                undo.Add(() => { TimeOfDay.SunShadows = ot; sun.shadows = o; });
            }
            else if (tok == "soft")
            {
                // the old soft (Low, 4-tap) shadows, to measure what hard shadows save; the asset's setter is internal to URP
                var f = typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowsSupported", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                bool oa = asset.supportsSoftShadows; var o = sun.shadows; var ot = TimeOfDay.SunShadows;
                f?.SetValue(asset, true); TimeOfDay.SunShadows = LightShadows.Soft; sun.shadows = LightShadows.Soft;
                undo.Add(() => { f?.SetValue(asset, oa); TimeOfDay.SunShadows = ot; sun.shadows = o; });
            }
            else if (tok == "animals") { wildlife.ShowcaseInView(cam.transform); undo.Add(() => wildlife.ReleaseAll()); }
            else if (tok == "noanimals") { wildlife.ReleaseAll(); wildlife.enabled = false; undo.Add(() => wildlife.enabled = true); }
            else if (tok.StartsWith("cannibals"))
            {
                // "cannibals" = 5 in front of the camera, "cannibals4" = 4; with "night", the torch and the candle are lit
                var field = FindFirstObjectByType<CannibalDirector>(); int n = tok.Length > 9 ? (int)F("cannibals") : 5;
                if (field != null) { field.Showcase(cam.transform, n); undo.Add(() => field.Showcase(cam.transform, 0)); }
            }
            else if (tok == "noavatar") { SetAvatar(false); undo.Add(() => SetAvatar(true)); }
            else if (tok == "shadowsoff") { var o = sun.shadows; sun.shadows = LightShadows.None; undo.Add(() => sun.shadows = o); }
            else if (tok == "medsh0") { bool o = trees.mediumShadows; trees.mediumShadows = false; undo.Add(() => trees.mediumShadows = o); }
            else if (tok == "cover0") { foreach (var f in FindObjectsByType<CoverField>(FindObjectsSortMode.None)) { var ff = f; ff.enabled = false; undo.Add(() => ff.enabled = true); } }
            else if (tok == "tree0") { trees.enabled = false; undo.Add(() => trees.enabled = true); }
            else if (tok == "near0") { NearRenderers("Model", true); undo.Add(() => NearRenderers("Model", false)); }
            else if (tok == "nearsh0") { NearRenderers("Shadow", true); undo.Add(() => NearRenderers("Shadow", false)); }
            else if (tok == "terrain0") { foreach (var t in Terrain.activeTerrains) { var tt = t; tt.drawHeightmap = false; undo.Add(() => tt.drawHeightmap = true); } }
            else if (tok == "shafts0") { shafts.gameObject.SetActive(false); undo.Add(() => shafts.gameObject.SetActive(true)); }
            else if (tok == "ui0") { SetCanvases(false); undo.Add(() => SetCanvases(true)); }
            else if (tok == "empty") { int o = cam.cullingMask; cam.cullingMask = 0; undo.Add(() => cam.cullingMask = o); }
            else Debug.Log("WildsProbe: unknown switch " + tok);
        }

        /// <summary>World height of the terrain under p (the scene has two).</summary>
        static float Ground(Vector3 p)
        {
            foreach (var t in Terrain.activeTerrains)
            {
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x < o.x + s.x && p.z >= o.z && p.z < o.z + s.z) return t.SampleHeight(p) + o.y;
            }
            return p.y;
        }

        void Place(Vector3 p, float yaw, float pitch)
        {
            if (cc != null) cc.enabled = false;
            player.transform.position = p;
            if (cc != null) cc.enabled = true;
            if (rig != null) { rig.Yaw = yaw; rig.Pitch = pitch; }
        }

        const float BarkU0 = 772f / 1024f, BarkU1 = 892f / 1024f, BarkV0 = 1f - 508f / 1024f, BarkV1 = 1f - 260f / 1024f;   // Tools/abetos/make.py

        /// <summary>
        /// Draws every tree, sapling and bush without its foliage (colour, depth prepass and shadow): each mesh is swapped for a
        /// copy whose alpha-clipped submeshes are empty. The spruces share one material for trunk and needles: their trunk, the
        /// triangles inside the bark rect of the atlas, is kept.
        /// </summary>
        void RemoveLeaves()
        {
            int swapped = 0, skipped = 0;
            foreach (var k in trees.kinds)
            {
                var kk = k; Mesh m0 = k.lod0, m1 = k.lod1, m2 = k.lod2;
                kk.lod0 = Leafless(m0, k.lod0Materials, ref swapped, ref skipped);
                kk.lod1 = Leafless(m1, k.lod1Materials, ref swapped, ref skipped);
                kk.lod2 = Leafless(m2, k.lod2Materials, ref swapped, ref skipped);
                undo.Add(() =>
                {
                    if (kk.lod0 != m0) Destroy(kk.lod0); if (kk.lod1 != m1) Destroy(kk.lod1); if (kk.lod2 != m2) Destroy(kk.lod2);
                    kk.lod0 = m0; kk.lod1 = m1; kk.lod2 = m2;
                });
            }
            Debug.Log($"WildsProbe: leaves off, {swapped} meshes swapped, {skipped} not readable");
        }

        static Mesh Leafless(Mesh mesh, Material[] mats, ref int swapped, ref int skipped)
        {
            if (mesh == null || mats == null) return mesh;
            if (!mesh.isReadable) { skipped++; return mesh; }
            var copy = Instantiate(mesh);
            var uv = mesh.uv;
            var keep = new List<int>();
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                if (mats[s] == null || mats[s].GetFloat("_Cutoff") <= 0.001f) continue;       // bark stays
                keep.Clear();
                if (mats[s].name.StartsWith("Abeto"))
                {
                    var t = mesh.GetTriangles(s);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                        if (Bark(uv[t[i]]) && Bark(uv[t[i + 1]]) && Bark(uv[t[i + 2]])) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                }
                if (keep.Count == 0) { keep.Add(0); keep.Add(0); keep.Add(0); }              // a point: nothing is rasterized
                copy.SetTriangles(keep, s, false);
            }
            swapped++;
            return copy;
        }

        static bool Bark(Vector2 uv) => uv.x >= BarkU0 - 0.001f && uv.x <= BarkU1 + 0.001f && uv.y >= BarkV0 - 0.001f && uv.y <= BarkV1 + 0.001f;

        void SetAvatar(bool on)
        {
            if (avatar == null || avatar.animator == null) return;
            avatar.animator.enabled = on;
            foreach (var r in avatar.animator.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on;
        }

        void NearRenderers(string child, bool off)
        {
            foreach (Transform p in trees.transform)
            {
                var c = p.Find(child);
                if (c == null) continue;
                foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = off;
            }
        }

        /// <summary>Puts the survivor where the most trees stand within 40 m (not inside a trunk), facing the densest direction.</summary>
        void MoveToDenseForest()
        {
            var d = trees.data; int n = d.positions.Length;
            Vector3 best = player.transform.position; int bestCount = -1;
            for (int a = 0; a < n; a += 7)
            {
                Vector3 c = d.positions[a] + new Vector3(3f, 0f, 3f);
                int count = 0; bool clear = true;
                for (int i = 0; i < n; i++)
                {
                    float dx = d.positions[i].x - c.x, dz = d.positions[i].z - c.z, d2 = dx * dx + dz * dz;
                    if (d2 < 6.25f) { clear = false; break; }
                    if (d2 < 1600f) count++;
                }
                if (clear && count > bestCount) { bestCount = count; best = c; }
            }
            float bestYaw = 0f; int bestDir = -1;
            for (int y = 0; y < 360; y += 30)
            {
                Vector3 f = Quaternion.Euler(0, y, 0) * Vector3.forward; int count = 0;
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = d.positions[i] - best; v.y = 0; float m = v.magnitude;
                    if (m > 2f && m < 60f && Vector3.Dot(v / m, f) > 0.8f) count++;
                }
                if (count > bestDir) { bestDir = count; bestYaw = y; }
            }
            best.y = Ground(best) + 0.1f;
            Place(best, bestYaw, 8f);
            Debug.Log($"WildsProbe: dense forest at {best} ({bestCount} trees within 40 m), facing {bestYaw} ({bestDir} trees ahead)");
        }

        /// <summary>Both campfires of the build menu, lit, 3.5 m ahead of the survivor. Put it after the place switch.</summary>
        void LightFires()
        {
            var build = FindFirstObjectByType<BuildSystem>();
            var forward = Quaternion.Euler(0f, rig.Yaw, 0f) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            float side = -1.2f;
            foreach (var def in build.Menu)
            {
                if (!def.IsFire) continue;
                var p = player.transform.position + forward * 3.5f + right * side;
                p.y = Ground(p);
                var fire = Instantiate(def.prefab, p, Quaternion.identity);
                undo.Add(() => Destroy(fire));
                side += 2.4f;
            }
        }

        void SetCanvases(bool on) { foreach (var c in canvases) if (c != null) c.enabled = on; }

        static void SetFlat(bool on)
        {
            if (on) Shader.EnableKeyword(HighQuality.FlatGroundKeyword); else Shader.DisableKeyword(HighQuality.FlatGroundKeyword);
        }

        /// <summary>The anisotropic level of every ground texture (the Mobile quality level uses each texture's own).</summary>
        void Aniso(int level)
        {
            foreach (var tex in GroundTextures())
            {
                var tx = tex; int o = tx.anisoLevel;
                tx.anisoLevel = level; undo.Add(() => tx.anisoLevel = o);
            }
        }

        static HashSet<Texture> GroundTextures()
        {
            var set = new HashSet<Texture>();
            foreach (var t in Terrain.activeTerrains)
                foreach (var l in t.terrainData.terrainLayers)
                    foreach (var tex in new[] { l.diffuseTexture, l.maskMapTexture, l.normalMapTexture })
                        if (tex != null) set.Add(tex);
            return set;
        }

        const string MacroKeyword = "WILDS_TERRAIN_MACRO";
        float macroTile = 14f, macroStrength = 0.5f;

        void Macro(float tile, float strength)
        {
            float oldTile = macroTile, oldStrength = macroStrength; bool was = Shader.IsKeywordEnabled(MacroKeyword);
            macroTile = Mathf.Max(1f, tile); macroStrength = strength;
            Shader.SetGlobalVector("_WildsTerrainMacro", new Vector4(1f / macroTile, macroStrength, 0f, 0f));
            Shader.EnableKeyword(MacroKeyword);
            undo.Add(() =>
            {
                macroTile = oldTile; macroStrength = oldStrength;
                Shader.SetGlobalVector("_WildsTerrainMacro", new Vector4(1f / macroTile, macroStrength, 0f, 0f));
                if (!was) Shader.DisableKeyword(MacroKeyword);
            });
        }

        /// <summary>What the far ground was drawn with, so every log line says so itself.</summary>
        string GroundState()
        {
            var t = Terrain.activeTerrain;
            if (t == null) return "";
            var first = t.terrainData.terrainLayers[0].diffuseTexture;
            string macro = Shader.IsKeywordEnabled(MacroKeyword) ? $"{macroTile:F0}m {macroStrength * 100f:F0}%" : "off";
            return $"ground bm {t.basemapDistance:F0} res {t.terrainData.baseMapResolution} aniso {first.anisoLevel} macro {macro}";
        }

        /// <summary>A 4x sniper scope: narrow view, the tree bands four times farther and the terrain's detail to 100 m.</summary>
        void Zoom(bool on)
        {
            if (on == zoomed) return;
            zoomed = on;
            if (on)
            {
                zoomFov = cam.fieldOfView;
                cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(zoomFov * 0.5f * Mathf.Deg2Rad) / ScopePower) * Mathf.Rad2Deg;
                zoomTerrains = Terrain.activeTerrains;
                zoomBasemaps = new float[zoomTerrains.Length];
                for (int i = 0; i < zoomTerrains.Length; i++)
                {
                    zoomBasemaps[i] = zoomTerrains[i].basemapDistance;
                    HighQuality.SetBasemapDistance(zoomTerrains[i], ScopeBasemap);
                }
            }
            else
            {
                cam.fieldOfView = zoomFov;
                for (int i = 0; i < zoomTerrains.Length; i++) HighQuality.SetBasemapDistance(zoomTerrains[i], zoomBasemaps[i]);
            }
            trees.SetZoom(on ? ScopePower : 1f);
        }

        const float ScopePower = 4f, ScopeBasemap = 100f;
        bool zoomed, scoping;
        float zoomFov;
        Terrain[] zoomTerrains;
        float[] zoomBasemaps;

        void Next()
        {
            for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
            undo.Clear();
            step++;
            if (step >= steps.Length) { Debug.Log("WildsProbe: done"); enabled = false; return; }
            foreach (var tok in steps[step].Split('+'))
                try { Apply(tok.Trim()); } catch (Exception e) { Debug.Log($"WildsProbe: {tok} failed {e.Message}"); }
            t = 0f; acc = 0f; frames = 0;
        }

        void Update()
        {
            if (steps == null || step < 0 || step >= steps.Length) return;
            float dt = Time.unscaledDeltaTime;
            if (walking && input != null) { input.UiMove = new Vector2(0f, 0.7f); input.UiLook += new Vector2(10f * dt, 0f); }
            if (turning && input != null) input.UiLook += new Vector2(45f * dt, 0f);
            t += dt;
            if (scoping) Zoom(Mathf.Repeat(t, 3f) >= 1.5f);       // opens and closes like a player: "max" shows a hitch
            if (t < settle) return;
            acc += dt; if (frames < samples.Length) samples[frames] = dt; frames++;
            if (t >= settle + window)
            {
                float ms = acc / Mathf.Max(1, frames) * 1000f;
                int m = Mathf.Min(frames, samples.Length);
                Array.Sort(samples, 0, m);
                float p95 = samples[Mathf.Clamp((int)(m * 0.95f), 0, m - 1)] * 1000f;
                string versus = "";
                if (Array.IndexOf(steps[step].Split('+'), "ref") >= 0) refMs = ms;
                else if (refMs > 0f) versus = $" | vs ref {ms - refMs:+0.0;-0.0;0.0} ms";
                Debug.Log($"WildsProbe: {steps[step]} {ms:F1} ms ({1000f / ms:F1} fps) p95 {p95:F1} ms max {(m > 0 ? samples[m - 1] * 1000f : 0f):F0} ms, {frames} frames | scale {asset.renderScale:F2} | pos {(player != null ? player.transform.position : Vector3.zero):F0} | " +
                          $"trees near {trees.VisibleNear} mid {trees.VisibleMedium} far {trees.VisibleFar} shadow {trees.MediumShadowCasters} near {trees.ProxyCount}/{trees.NearShadowsOn} | cover {cover.Visible} | shafts {(shafts != null ? shafts.Lit : 0)} | animals {(wildlife != null ? wildlife.ActiveCount : 0)}/{(wildlife != null ? wildlife.VisibleCount : 0)} | {GroundState()}{versus}");
                Next();
            }
        }
    }
}
