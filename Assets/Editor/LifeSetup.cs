using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Fauna, sonido y peces: animals of both islands (half turn of the prefabs, territories, fresh water map), the
    /// import settings of every sound and the "Audio" object, and the fish and sea animals ("Fish" object). Repeatable.
    /// Touches no terrain, tree, rock or water mesh. Sources and licences: Assets/Art/Imported/CREDITS.md.
    /// </summary>
    public static class LifeSetup
    {
        const string SitesPath = "Assets/Art/Generated/WildlifeSites.asset", AudioDir = "Assets/Audio/Island2";
        const string SeaSrc = "Assets/Art/Imported/SeaLife", SeaGen = "Assets/Art/Generated/SeaLife";
        static readonly string[] AnimalNames = { "Deer", "Stag", "Fox", "Wolf", "Rabbit" };

        static Terrain[] terrains;

        [MenuItem("Wilds/Fauna, sonido y peces")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (Application.isPlaying) return "Sal de Play primero.";
            terrains = Terrain.activeTerrains;
            var log = new StringBuilder();
            TurnPrefabs(log);
            var sites = Sites(log);
            Wildlife(sites);
            AudioImport(log);
            Audio(sites, log);
            Fish(log);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return log.ToString();
        }

        /// <summary>Only the sounds: after changing a file of Assets/Audio/Island2.</summary>
        [MenuItem("Wilds/Solo sonido")]
        public static void AudioMenu() => Debug.Log(ApplyAudio());

        public static string ApplyAudio()
        {
            if (Application.isPlaying) return "Sal de Play primero.";
            terrains = Terrain.activeTerrains; var log = new StringBuilder();
            AudioImport(log);
            Audio(AssetDatabase.LoadAssetAtPath<WildlifeSites>(SitesPath), log);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return log.ToString();
        }

        // ================================================================== ground

        static Terrain At(float x, float z)
        {
            foreach (var t in terrains)
            {
                var o = t.transform.position; var s = t.terrainData.size;
                if (x >= o.x && x <= o.x + s.x && z >= o.z && z <= o.z + s.z) return t;
            }
            return null;
        }

        static float Height(float x, float z)
        {
            var t = At(x, z);
            return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : -10f;
        }

        static float Slope(float x, float z)
        {
            var t = At(x, z); if (t == null) return 90f;
            var o = t.transform.position; var s = t.terrainData.size;
            return Vector3.Angle(t.terrainData.GetInterpolatedNormal((x - o.x) / s.x, (z - o.z) / s.z), Vector3.up);
        }

        // ================================================================== animals

        /// <summary>The models look towards -Z and the game moves them towards +Z: a "Visual" node turned 180 degrees goes
        /// between the root and the model (not on the model: its Animator could write over it).</summary>
        static void TurnPrefabs(StringBuilder log)
        {
            foreach (var n in AnimalNames)
            {
                string path = "Assets/Prefabs/Animal_" + n + ".prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var visual = root.transform.Find(Phase4Fauna.VisualNode);
                    if (visual == null)
                    {
                        var model = root.transform.Find("Model");
                        visual = new GameObject(Phase4Fauna.VisualNode).transform;
                        visual.SetParent(root.transform, false);
                        visual.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        model.SetParent(visual, false);
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                    log.AppendLine($"{n}: cabeza z {BoneZ(root.transform, "head"):F2}, cola z {BoneZ(root.transform, "tail"):F2}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        static float BoneZ(Transform root, string part)
        {
            var b = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.ToLowerInvariant().Contains(part));
            return b != null ? root.InverseTransformPoint(b.position).z : float.NaN;
        }

        static WildlifeSites Sites(StringBuilder log)
        {
            var a = AssetDatabase.LoadAssetAtPath<WildlifeSites>(SitesPath);
            if (a == null) { a = ScriptableObject.CreateInstance<WildlifeSites>(); AssetDatabase.CreateAsset(a, SitesPath); }
            WaterMap(a, log);

            var trees = Object.FindFirstObjectByType<TreeField>().data.positions;
            var grid = new Dictionary<(int, int), List<Vector2>>();                               // trees in 10 m cells
            foreach (var p in trees)
            {
                var key = (Mathf.FloorToInt(p.x / 10f), Mathf.FloorToInt(p.z / 10f));
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<Vector2>();
                l.Add(new Vector2(p.x, p.z));
            }
            int TreesNear(float x, float z, float r)
            {
                int n = 0, cx = Mathf.FloorToInt(x / 10f), cz = Mathf.FloorToInt(z / 10f);
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                    if (grid.TryGetValue((cx + i, cz + j), out var l)) foreach (var t in l) if ((t - new Vector2(x, z)).sqrMagnitude < r * r) n++;
                return n;
            }
            // dry, gentle ground all round, not only at the point itself
            bool Good(float x, float z, float room, float slope, float top)
            {
                float h = Height(x, z);
                if (h < 1.8f || h > top) return false;
                for (int k = 0; k < 9; k++)
                {
                    float r = k == 0 ? 0f : room, an = k * 0.7854f, px = x + Mathf.Sin(an) * r, pz = z + Mathf.Cos(an) * r;
                    if (Height(px, pz) < 1.4f || Slope(px, pz) > slope || a.Wet(new Vector3(px, 0f, pz))) return false;
                }
                return true;
            }

            var pos = new List<Vector3>(); var kinds = new List<SiteKind>(); var rnd = new System.Random(2912);
            void Scatter(SiteKind kind, Terrain t, int want, float gap, float room, float slope, float top, int maxTrees)
            {
                var o = t.transform.position; var s = t.terrainData.size; int got = 0;
                for (float g = gap; got < want && g > gap * 0.45f; g *= 0.85f)                      // tighter only when the island has no more room
                    for (int tryN = 0; tryN < 4000 && got < want; tryN++)
                    {
                        float x = o.x + (float)rnd.NextDouble() * s.x, z = o.z + (float)rnd.NextDouble() * s.z;
                        if (!Good(x, z, room, slope, top) || TreesNear(x, z, room) > maxTrees) continue;
                        bool close = false;
                        for (int i = 0; i < pos.Count && !close; i++)
                        {
                            float d = new Vector2(pos[i].x - x, pos[i].z - z).magnitude;
                            close = d < (kinds[i] == kind ? g : kind == SiteKind.Rabbit || kinds[i] == SiteKind.Rabbit ? 14f : 50f);
                        }
                        if (close) continue;
                        pos.Add(new Vector3(x, Height(x, z), z)); kinds.Add(kind); got++;
                    }
                log.AppendLine($"{t.name}: {got}/{want} sitios de {kind}");
            }
            foreach (var t in terrains.OrderBy(t => t.name))
            {
                Scatter(SiteKind.DeerHerd, t, 5, 170f, 7f, 20f, 70f, 5);
                Scatter(SiteKind.Hunters, t, 4, 170f, 5f, 24f, 90f, 6);
                Scatter(SiteKind.Rabbit, t, 30, 62f, 2.5f, 26f, 90f, 3);
            }
            // wolves live in the even places, foxes in the odd ones: alternate them inside each island
            a.positions = pos.ToArray(); a.kinds = kinds.ToArray();
            Balance(a);
            EditorUtility.SetDirty(a);
            return a;
        }

        /// <summary>WildlifeField gives a hunters' place to the wolves at night when its index is even: makes that half of them.</summary>
        static void Balance(WildlifeSites a)
        {
            var h = Enumerable.Range(0, a.kinds.Length).Where(i => a.kinds[i] == SiteKind.Hunters).ToArray();
            for (int n = 0; n < h.Length; n++)
                if ((h[n] & 1) != (n & 1))
                {
                    int free = Enumerable.Range(0, a.kinds.Length).First(i => a.kinds[i] == SiteKind.Rabbit && (i & 1) == (n & 1));
                    (a.positions[h[n]], a.positions[free]) = (a.positions[free], a.positions[h[n]]);
                    (a.kinds[h[n]], a.kinds[free]) = (a.kinds[free], a.kinds[h[n]]);
                }
        }

        /// <summary>One bit per square metre: the surface of a river, stream, pool or lake lies over the ground here.</summary>
        static void WaterMap(WildlifeSites a, StringBuilder log)
        {
            float x0 = terrains.Min(t => t.transform.position.x), z0 = terrains.Min(t => t.transform.position.z);
            float x1 = terrains.Max(t => t.transform.position.x + t.terrainData.size.x), z1 = terrains.Max(t => t.transform.position.z + t.terrainData.size.z);
            a.origin = new Vector2(x0, z0); a.cell = 1f; a.width = Mathf.CeilToInt(x1 - x0); a.height = Mathf.CeilToInt(z1 - z0);
            a.bits = new byte[(a.width * a.height + 7) / 8];
            int cells = 0, meshes = 0;
            foreach (var river in Object.FindObjectsByType<RiverSpline>(FindObjectsSortMode.None))
                foreach (var mf in river.GetComponentsInChildren<MeshFilter>())
                {
                    var m = mf.sharedMesh; if (m == null) continue;
                    meshes++;
                    var v = m.vertices.Select(p => mf.transform.TransformPoint(p)).ToArray(); var tri = m.triangles;
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        Vector3 p = v[tri[i]], q = v[tri[i + 1]], r = v[tri[i + 2]];
                        float den = (q.z - r.z) * (p.x - r.x) + (r.x - q.x) * (p.z - r.z);
                        if (Mathf.Abs(den) < 1e-6f) continue;
                        int ax = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p.x, Mathf.Min(q.x, r.x)) - x0)), bx = Mathf.Min(a.width - 1, Mathf.FloorToInt(Mathf.Max(p.x, Mathf.Max(q.x, r.x)) - x0));
                        int az = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p.z, Mathf.Min(q.z, r.z)) - z0)), bz = Mathf.Min(a.height - 1, Mathf.FloorToInt(Mathf.Max(p.z, Mathf.Max(q.z, r.z)) - z0));
                        for (int cz = az; cz <= bz; cz++)
                            for (int cx = ax; cx <= bx; cx++)
                            {
                                float x = x0 + cx + 0.5f, z = z0 + cz + 0.5f;
                                float u = ((q.z - r.z) * (x - r.x) + (r.x - q.x) * (z - r.z)) / den, w = ((r.z - p.z) * (x - r.x) + (p.x - r.x) * (z - r.z)) / den;
                                if (u < 0f || w < 0f || u + w > 1f) continue;
                                if (u * p.y + w * q.y + (1f - u - w) * r.y < Height(x, z) + 0.03f) continue;          // buried under the bank
                                int bit = cz * a.width + cx;
                                if ((a.bits[bit >> 3] & (1 << (bit & 7))) == 0) { a.bits[bit >> 3] |= (byte)(1 << (bit & 7)); cells++; }
                            }
                    }
                }
            log.AppendLine($"Mapa de agua dulce: {cells} m2 de {meshes} mallas, {a.bits.Length / 1024} KB");
        }

        static void Wildlife(WildlifeSites sites)
        {
            var wf = Object.FindFirstObjectByType<WildlifeField>();
            wf.species = Phase4Fauna.SpeciesTable(); wf.sites = sites;
            wf.maxActive = 10; wf.activateDistance = 90f; wf.despawnDistance = 105f;
            EditorUtility.SetDirty(wf);
        }

        // ================================================================== sound

        static void AudioImport(StringBuilder log)
        {
            AssetDatabase.Refresh();
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid), name = Path.GetFileNameWithoutExtension(path);
                var im = (AudioImporter)AssetImporter.GetAtPath(path);
                bool loop = name.EndsWith("_loop"), hit = path.Contains("/PASOS/") && !loop || path.Contains("/VEGETACION/") || name.StartsWith("hacha_") || name.StartsWith("tronco_") || name.StartsWith("recoger_");
                var s = new AudioImporterSampleSettings
                {
                    // steps, axe, brush and pick-up: noisy, short and frequent -> ADPCM, no decoding while playing. The rest is Vorbis kept compressed;
                    // only the longest bed is streamed (each stream has a fixed ~200 KB buffer)
                    loadType = hit ? AudioClipLoadType.DecompressOnLoad : name == "viento_pinos_loop" ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory,
                    compressionFormat = hit ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.Vorbis,
                    quality = loop ? 0.5f : 0.7f,
                    sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                    preloadAudioData = hit,
                };
                im.forceToMono = true; im.loadInBackground = !hit; im.ambisonic = false;
                var so = new SerializedObject(im); var norm = so.FindProperty("m_Normalize");              // the levels are set in the files (Tools/audio_prepare.sh)
                if (norm != null) { norm.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
                im.defaultSampleSettings = s; im.SetOverrideSampleSettings("Android", s);
                im.SaveAndReimport(); n++;
            }
            log.AppendLine($"Audio: {n} clips con ajustes de Android");
        }

        static AudioClip Clip(string file)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + file + ".ogg");
            if (c == null) throw new Exception("Falta el sonido " + file);
            return c;
        }
        static AudioClip[] Clips(string pattern, int n) => Enumerable.Range(1, n).Select(i => Clip(pattern + "_" + i.ToString("00"))).ToArray();

        static AudioClip New(string file)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/" + file + ".ogg");
            if (c == null) throw new Exception("Falta el sonido " + file);
            return c;
        }

        /// <summary>The recordings of 2027-01-01: steps, water, blows, voices, night. The steps are cut by Tools/audio_cortes.py.</summary>
        static void Voices(GameAudio ga)
        {
            AudioClip[] Cuts(string name, int n) => Enumerable.Range(1, n).Select(i => New("Cortes/" + name + "_" + i.ToString("00"))).ToArray();
            ga.dirt = ga.rock = Cuts("paso", 5); ga.run = Cuts("correr", 4); ga.puddle = Cuts("charco", 2);      // rock: provisional, played higher
            ga.splash = New("General/chapuzon_02"); ga.stoneHit = New("General/golpe_seco_01"); ga.drink = New("Jugador/Comun/beber_agua_01");
            VoiceSet Set(string who, string tired) => new VoiceSet
            {
                chop = New("Cortes/" + who.ToLowerInvariant() + "_esfuerzo_01"), tired = New($"Jugador/{who}/{tired}_01"), fear = New($"Jugador/{who}/{who.ToLowerInvariant()}_miedo_01"),
                fall = New($"Jugador/{who}/{who.ToLowerInvariant()}_caida_01"), hurt = New($"Jugador/{who}/{who.ToLowerInvariant()}_dano_01"),
            };
            ga.man = Set("Hombre", "hombre_cansado"); ga.womanVoice = Set("Mujer", "mujer_cansada");
            ga.screams = new[] { New("Canibales/canibal_grito_lejano_01"), New("Canibales/canibal_grito_lejano_02") };
            ga.farCry = New("Jugador/Mujer/mujer_llanto_cueva_01"); ga.suspense = New("Tension/suspenso_miedo_01"); ga.scare = New("Tension/suspenso_susto_01");
            ga.cannibalHurtMan = New("Canibales/canibal_h_dano_01"); ga.cannibalHurtWoman = New("Canibales/canibal_m_dano_01");
            ga.cannibalDeathMan = New("Canibales/canibal_h_muerte_01"); ga.cannibalDeathWoman = New("Canibales/canibal_m_muerte_01");
            ga.cannibalSteps = New("Canibales/canibal_pasos_01");
        }

        /// <summary>Connects only those recordings to the "Audio" object and leaves everything else as it is.</summary>
        [MenuItem("Wilds/Solo voces y pasos")]
        public static string ApplyVoices()
        {
            if (Application.isPlaying) return "Sal de Play primero.";
            AssetDatabase.Refresh();
            int n = CannibalSetup.Audio();
            var ga = Object.FindFirstObjectByType<GameAudio>();
            Voices(ga);
            ga.axeYoung = Clips("TALA_Y_MADERA/hacha_joven", 5).Append(New("General/machete_madera_01")).ToArray();
            EditorUtility.SetDirty(ga); EditorSceneManager.MarkSceneDirty(ga.gameObject.scene);
            return n + " clips importados y conectados";
        }

        static void Audio(WildlifeSites sites, StringBuilder log)
        {
            var ga = Object.FindFirstObjectByType<GameAudio>();
            if (ga == null) ga = new GameObject("Audio").AddComponent<GameAudio>();
            ga.wind = Clip("AMBIENTE/viento_pinos_loop"); ga.gusts = Clips("AMBIENTE/rafaga_ramas", 4); ga.branches = Clips("AMBIENTE/rama_cruje", 2);
            ga.sea = Clip("AMBIENTE/olas_mar_loop"); ga.river = Clip("AMBIENTE/rio_loop"); ga.falls = Clip("AMBIENTE/cascada_loop");
            ga.fire = Clip("AMBIENTE/fogata_loop"); ga.wading = Clip("PASOS/agua_pasos_loop");
            ga.birds = Clips("AMBIENTE/pajaro", 13); ga.crickets = Clips("AMBIENTE/grillo", 9); ga.owl = Clip("AMBIENTE/buho");
            ga.distant = new[] { "LEJANOS/lejano_criatura", "LEJANOS/lejano_lamento", "LEJANOS/lejano_rama", "LEJANOS/lejano_colimbo", "ANIMALES/zorro_grito" }.Select(Clip).ToArray();
            ga.grass = Clips("PASOS/pasto", 4); Voices(ga);
            ga.brushGrass = Clips("VEGETACION/roce_pasto", 5); ga.brushShrub = Clips("VEGETACION/roce_arbusto", 4);
            ga.axeYoung = Clips("TALA_Y_MADERA/hacha_joven", 5).Append(New("General/machete_madera_01")).ToArray(); ga.crackYoung = Clips("TALA_Y_MADERA/crujido_joven", 2); ga.fallYoung = Clips("TALA_Y_MADERA/caida_joven", 2);
            ga.axeThick = Clips("TALA_Y_MADERA/hacha_grueso", 5); ga.crackThick = Clips("TALA_Y_MADERA/crujido_grueso", 2); ga.fallThick = Clips("TALA_Y_MADERA/caida_gruesa", 2);
            ga.logThud = Clip("TALA_Y_MADERA/tronco_golpe_suelo");
            ga.pickWood = Clips("JUGADOR/recoger_madera", 3); ga.pickLeaves = Clips("JUGADOR/recoger_hojas", 2);
            ga.foxScream = Clip("ANIMALES/zorro_grito"); ga.rabbitRustle = Clip("ANIMALES/conejo_hierba");
            ga.timeOfDay = Object.FindFirstObjectByType<TimeOfDay>(); ga.trees = Object.FindFirstObjectByType<TreeField>();
            ga.wildlife = Object.FindFirstObjectByType<WildlifeField>(); ga.build = Object.FindFirstObjectByType<BuildSystem>();
            ga.water = Object.FindFirstObjectByType<WildsWater>(); ga.sites = sites;

            var path = RiverSplineBuilder.ReadValleyPath(); var pts = new List<Vector3>();
            for (int i = 0; i < path.x.Length; i += 12) pts.Add(new Vector3(path.x[i], path.water[i], path.z[i]));
            for (int i = 0; i < path.sx.Length; i += 12) pts.Add(new Vector3(path.sx[i], path.swater[i], path.sz[i]));
            ga.riverPoints = pts.ToArray();
            int fall = Enumerable.Range(0, path.x.Length - 12).OrderByDescending(i => path.water[i] - path.water[i + 12]).First() + 6;
            ga.fallsPoint = new Vector3(path.x[fall], path.water[fall + 6] + 1f, path.z[fall]);
            EditorUtility.SetDirty(ga);
            log.AppendLine($"Audio en escena: {pts.Count} puntos de río, cascada en {ga.fallsPoint}");
        }

        // ================================================================== fish

        static void Fish(StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(SeaGen)) AssetDatabase.CreateFolder("Assets/Art/Generated", "SeaLife");
            var ti = (TextureImporter)AssetImporter.GetAtPath(SeaSrc + "/Trout.png");
            ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.maxTextureSize = 512; ti.isReadable = false;
            ti.npotScale = TextureImporterNPOTScale.ToNearest;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6 });
            ti.SaveAndReimport();
            var skin = AssetDatabase.LoadAssetAtPath<Texture2D>(SeaSrc + "/Trout.png");

            var river = new Color(0.20f, 0.19f, 0.12f); var sea = new Color(0.03f, 0.24f, 0.32f);
            var trout = Make("Trout", FishField.Habit.River, skin, new Color(0.50f, 0.52f, 0.42f), river, 2.3f, 0.10f, 0.85f, false, 0f, log);
            trout.viewDistance = 40f; trout.speed = 0.45f; trout.beat = 7f; trout.depth = 0.22f;
            var turtle = Make("Turtle", FishField.Habit.Cruise, null, Color.white, sea, 0.45f, 0.02f, 0.3f, true, 0.45f, log);
            turtle.viewDistance = 38f; turtle.speed = 0.6f; turtle.beat = 1.7f; turtle.depth = 0.55f;
            var manta = Make("Manta", FishField.Habit.Cruise, null, Color.white, sea, 0.42f, 0.02f, 0.4f, true, 0.38f, log);
            manta.viewDistance = 50f; manta.speed = 1.3f; manta.beat = 1.6f; manta.depth = 0.95f;
            var shark = Make("Shark", FishField.Habit.Fin, null, Color.white, sea, 0.45f, 0.07f, 0.8f, false, 0f, log);
            shark.viewDistance = 120f; shark.speed = 1.7f; shark.beat = 2.6f; shark.depth = 0.4f;
            var dolphin = Make("Dolphin", FishField.Habit.Leap, null, Color.white, sea, 0.45f, 0.06f, 0.6f, true, 0f, log);
            dolphin.viewDistance = 190f; dolphin.speed = 4.6f; dolphin.beat = 5f; dolphin.depth = 0.95f; dolphin.leap = 1.3f;
            var whale = Make("Whale", FishField.Habit.Cruise, null, Color.white, sea, 0.45f, 0.05f, 0.5f, true, 0f, log);
            whale.viewDistance = 330f; whale.speed = 1.9f; whale.beat = 0.9f; whale.depth = 1.15f;

            var ff = Object.FindFirstObjectByType<FishField>();
            if (ff == null) ff = new GameObject("Fish").AddComponent<FishField>();
            ff.species = new[] { trout, turtle, manta, shark, dolphin, whale };
            ff.viewCamera = Camera.main;
            var places = new List<FishField.Place>();
            Pools(places, log);
            var shore = new ShoreMap();
            Round(places, shore, 1, 1, 5, 5f, 1.0f, 8f, 24f, log);
            Round(places, shore, 2, 1, 4, 9f, 1.8f, 16f, 42f, log);
            Round(places, shore, 3, 1, 4, 16f, 3f, 36f, 75f, log);
            Round(places, shore, 4, 3, 4, 32f, 3.5f, 65f, 120f, log);
            Round(places, shore, 5, 1, 2, 60f, 7f, 150f, 230f, log);
            ff.places = places.ToArray();
            EditorUtility.SetDirty(ff);
        }

        static FishField.Species Make(string n, FishField.Habit habit, Texture2D skin, Color tint, Color water, float murk, float sway, float waves, bool vertical, float flap, StringBuilder log)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(SeaSrc + "/" + n + ".fbx");
            mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = mi.importLights = mi.importBlendShapes = false; mi.importTangents = ModelImporterTangents.None; mi.isReadable = true;
            mi.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(SeaSrc + "/" + n + ".fbx").GetComponentInChildren<MeshFilter>();
            // the mesh in metres with the snout at +Z, whatever transform the file carries
            var mesh = Object.Instantiate(src.sharedMesh); mesh.name = n;
            var m = src.transform.localToWorldMatrix; mesh.vertices = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            mesh.normals = mesh.normals.Select(v => m.MultiplyVector(v).normalized).ToArray();
            mesh.RecalculateBounds(); mesh.Optimize();
            var b = mesh.bounds; b.Expand(b.size.z * 0.25f); var size = mesh.bounds.size; mesh.bounds = b;
            mesh.UploadMeshData(true);
            string mp = SeaGen + "/" + n + ".mesh.asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
            if (old != null) { EditorUtility.CopySerialized(mesh, old); Object.DestroyImmediate(mesh); mesh = old; } else AssetDatabase.CreateAsset(mesh, mp);

            string matp = SeaGen + "/" + n + ".mat"; var mat = AssetDatabase.LoadAssetAtPath<Material>(matp);
            if (mat == null) { mat = new Material(Shader.Find("Wilds/SeaLife")) { name = n }; AssetDatabase.CreateAsset(mat, matp); }
            mat.enableInstancing = true; mat.SetTexture("_BaseMap", skin); mat.SetColor("_BaseColor", tint); mat.SetColor("_WaterColor", water);
            mat.SetFloat("_Murk", murk); mat.SetFloat("_Sway", sway); mat.SetFloat("_Waves", waves); mat.SetFloat("_Vertical", vertical ? 1f : 0f); mat.SetFloat("_Flap", flap);
            mat.SetFloat("_HalfLength", size.z * 0.5f); mat.SetFloat("_HalfSpan", size.x * 0.5f);
            EditorUtility.SetDirty(mat);
            log.AppendLine($"{n}: {mesh.GetIndexCount(0) / 3} triángulos, {size.x:F2} x {size.y:F2} x {size.z:F2} m");
            return new FishField.Species { name = n, mesh = mesh, material = mat, habit = habit };
        }

        /// <summary>The three deepest pools of the river, far from each other: one school each.</summary>
        static void Pools(List<FishField.Place> places, StringBuilder log)
        {
            var p = RiverSplineBuilder.ReadValleyPath(); var taken = new List<int>(); var rnd = new System.Random(77);
            int first = Enumerable.Range(0, p.x.Length).First(i => p.water[i] < 14.6f);                          // below the white water of the fall
            var order = Enumerable.Range(first, p.x.Length - 80 - first).OrderByDescending(i => (p.water[i] - p.bed[i]) * Mathf.Min(p.left[i], p.right[i]));
            foreach (int i in order)
            {
                if (taken.Count == 3) break;
                if (taken.Any(j => Mathf.Abs(j - i) < 230)) continue;
                taken.Add(i);
                var flow = new Vector2(p.x[i + 8] - p.x[i - 8], p.z[i + 8] - p.z[i - 8]); float len = flow.magnitude;
                var pl = new FishField.Place
                {
                    species = 0, count = 4 + rnd.Next(3), centre = new Vector3(p.x[i], p.water[i], p.z[i]), radius = 5f,
                    halfWidth = Mathf.Min(p.left[i], p.right[i]) * 0.5f, flow = flow / len, fall = (p.water[i - 8] - p.water[i + 8]) / len, bed = p.bed[i],
                };
                places.Add(pl);
                log.AppendLine($"Truchas: {pl.count} en {pl.centre}, {p.water[i] - p.bed[i]:F2} m de fondo");
            }
        }

        /// <summary>Distance to dry land, in 10 m cells (two-pass chamfer).</summary>
        class ShoreMap
        {
            public const float Cell = 10f; public readonly int w = 230, h = 170; public readonly float x0 = -1150f, z0 = -500f; public readonly float[] d;
            public ShoreMap()
            {
                d = new float[w * h];
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) d[z * w + x] = Height(X(x), Z(z)) > -0.2f ? 0f : 1e6f;
                void Relax(int x, int z, int dx, int dz) { int a = x + dx, b = z + dz; if (a >= 0 && b >= 0 && a < w && b < h) d[z * w + x] = Mathf.Min(d[z * w + x], d[b * w + a] + Cell * (dx != 0 && dz != 0 ? 1.414f : 1f)); }
                for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) { Relax(x, z, -1, 0); Relax(x, z, 0, -1); Relax(x, z, -1, -1); Relax(x, z, 1, -1); }
                for (int z = h - 1; z >= 0; z--) for (int x = w - 1; x >= 0; x--) { Relax(x, z, 1, 0); Relax(x, z, 0, 1); Relax(x, z, 1, 1); Relax(x, z, -1, 1); }
            }
            public float X(int i) => x0 + i * Cell;
            public float Z(int i) => z0 + i * Cell;
        }

        /// <summary>Rounds of a sea animal: deep enough all the way, at the right distance from the shore, spread round both islands.</summary>
        static void Round(List<FishField.Place> places, ShoreMap map, int sp, int count, int want, float radius, float minDepth, float from, float to, StringBuilder log)
        {
            var all = new List<Vector2>();
            for (int z = 0; z < map.h; z++)
                for (int x = 0; x < map.w; x++)
                {
                    float d = map.d[z * map.w + x]; if (d < from || d > to) continue;
                    var c = new Vector2(map.X(x), map.Z(z));
                    bool ok = !places.Any(p => p.species != 0 && p.species != sp && (new Vector2(p.centre.x, p.centre.z) - c).magnitude < 20f + 2f * (radius + p.radius));       // only the nearest one is drawn
                    for (int k = 0; k < 24 && ok; k++) ok = Height(c.x + Mathf.Sin(k * 0.7854f) * radius * (1 + k / 8) / 3f, c.y + Mathf.Cos(k * 0.7854f) * radius * (1 + k / 8) / 3f) < -minDepth;
                    if (ok) all.Add(c);
                }
            var chosen = new List<Vector2>();
            while (chosen.Count < want && all.Count > 0)
            {
                // the first one near the mouth of the river, the others as far as possible from those already there
                var best = chosen.Count == 0 ? all.OrderBy(c => (c - new Vector2(0f, 280f)).sqrMagnitude).First() : all.OrderByDescending(c => chosen.Min(q => (c - q).sqrMagnitude)).First();
                if (chosen.Count > 0 && chosen.Min(q => (best - q).magnitude) < radius * 3f) break;
                chosen.Add(best);
                float bed = -10f; for (int k = 0; k < 8; k++) bed = Mathf.Max(bed, Height(best.x + Mathf.Sin(k * 0.7854f) * radius, best.y + Mathf.Cos(k * 0.7854f) * radius));
                places.Add(new FishField.Place { species = sp, count = count, centre = new Vector3(best.x, 0f, best.y), radius = radius, bed = bed });
            }
            log.AppendLine($"Mar, especie {sp}: {chosen.Count}/{want} sitios de {all.Count} posibles: " + string.Join(" ", chosen));
        }
    }
}
