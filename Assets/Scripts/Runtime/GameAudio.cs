using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Wilds
{
    /// <summary>
    /// Every sound of the game (object "Audio", filled by Wilds -> Fauna, sonido y peces):
    ///  - beds that follow the place: the sea, the river, the waterfall and the nearest campfire each have one 3D source,
    ///    moved to their nearest point, and a low wind that comes and goes. A silent bed is paused: it costs no decoding;
    ///  - birds by day and crickets at night are no loop: a short burst from one or two fixed points of the forest, then
    ///    5 to 25 s of real silence, then another place. Now and then a gust in the branches, the owl, something far away;
    ///  - footsteps by the ground under the feet (terrain layers, water), of the survivor and of the other players, and the
    ///    brush of tall grass, ferns and young trees, only while the survivor pushes through them;
    ///  - axe, cracking and falling tree (a young one or a thick one), picking up, building, hurt, splash and animal calls.
    /// One small pool of 3D sources, no allocation per frame. Two gains (Ambience, Effects) for a future settings menu.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public static float Ambience = 1f, Effects = 1f;            // 0..1, every source multiplies through one of them

        [Header("Beds (loops)")]
        public AudioClip wind; public AudioClip sea, river, falls, fire, wading;
        [Header("Ambience, one at a time")]
        public AudioClip[] birds; public AudioClip[] crickets; public AudioClip owl; public AudioClip[] distant;
        [Tooltip("Gusts in the branches, and a branch that creaks after some of them.")] public AudioClip[] gusts; public AudioClip[] branches;
        [Tooltip("Silence between two bursts of birds or crickets (s), counted from the end of the last one.")] public Vector2 silence = new Vector2(5f, 25f);
        [Header("Steps")]
        public AudioClip[] grass; public AudioClip[] dirt, rock;
        [Tooltip("Brush against tall grass; against ferns, bushes and young trees.")] public AudioClip[] brushGrass; public AudioClip[] brushShrub;
        [Tooltip("Metres of grass blades (summed height within 0.7 m) from which it brushes the legs.")] public float tallGrass = 1.2f;
        [Header("Survivor")]
        public AudioClip[] axeYoung; public AudioClip[] axeThick, crackYoung, crackThick, fallYoung, fallThick;
        [Tooltip("Trunk radius (m) of the thinnest tree, where the thick sounds begin, and of the thickest tree.")] public Vector3 trunk = new Vector3(0.10f, 0.34f, 0.69f);
        public AudioClip[] pickWood; public AudioClip[] pickLeaves; public AudioClip logThud, splash; public AudioClip[] hurt;
        [Header("Animals")]
        public AudioClip deerBark; public AudioClip deerRut, wolfHowl, wolfGrowl, foxScream, rabbitRustle;

        [Header("Scene")]
        public TimeOfDay timeOfDay; public TreeField trees; public WildlifeField wildlife; public WildlifeSites sites;
        public BuildSystem build; public WildsWater water;
        public Vector3[] riverPoints = new Vector3[0];             // the water surface every few metres, river and stream
        public Vector3 fallsPoint;

        class Bed { public AudioSource src; public float level, target; }
        class Caller { public AudioClip[] clips; public float next; public int left; public float bearing; public Vector3 spot, answer; }
        struct Walker { public Transform body; public Vector3 last; public float way; public bool air; }

        Bed windBed, seaBed, riverBed, fallsBed, fireBed, wadeBed;
        Bed[] beds;
        AudioSource[] shots; int nextShot;
        AudioSource far;
        AudioLowPassFilter under;
        readonly Walker[] walkers = new Walker[5];                  // 0 = this device's survivor, then the other players
        Transform ear;
        PlayerController body; PlayerActions actions;
        Caller birdCall, cricketCall;
        CoverField[] covers; byte[][] feel;                                            // per cover field, per kind: 1 grass, 2 fern or bush
        float nextProbe, nextOwl, nextFar, nextGust, nextBranch = float.MaxValue, airTime, brushWay;
        int lastTreeHit = -1;
        bool wasWet;
        int[][] surfaces; Terrain[] surfaceOf = new Terrain[0];                      // per terrain, per layer: 0 grass, 1 dirt, 2 rock

        /// <summary>For tests: how many beds are audible now, and the last effect that was played.</summary>
        public int AudibleBeds { get; private set; }
        public string LastShot { get; private set; } = "";
        public int ShotCount { get; private set; }
        public event Action<AudioClip, Vector3, float, float> Played;                  // clip, where, pitch, volume

        void Awake()
        {
            windBed = MakeBed("Wind", wind, 0f, 1f);
            seaBed = MakeBed("Sea", sea, 12f, 110f); riverBed = MakeBed("River", river, 5f, 45f); fallsBed = MakeBed("Falls", falls, 9f, 130f);
            fireBed = MakeBed("Fire", fire, 1.5f, 16f); wadeBed = MakeBed("Wading", wading, 0f, 1f);
            beds = new[] { windBed, seaBed, riverBed, fallsBed, fireBed, wadeBed };
            shots = new AudioSource[12];
            for (int i = 0; i < shots.Length; i++) shots[i] = Source("Shot_" + i, 1f);
            far = Source("Distant", 1f);
            far.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 1500f;      // the forest swallows the high notes
            birdCall = new Caller { clips = birds, next = Time.time + 4f }; cricketCall = new Caller { clips = crickets, next = Time.time + 6f };
            nextOwl = Time.time + 15f; nextFar = Time.time + 60f; nextGust = Time.time + 10f;
        }

        AudioSource Source(string n, float spatial)
        {
            var go = new GameObject(n); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false; s.spatialBlend = spatial; s.dopplerLevel = 0f; s.rolloffMode = AudioRolloffMode.Linear;
            return s;
        }

        Bed MakeBed(string n, AudioClip clip, float near, float reach)
        {
            var s = Source(n, near > 0f ? 1f : 0f);
            s.clip = clip; s.loop = true; s.volume = 0f; s.priority = 32;
            if (near > 0f) { s.minDistance = near; s.maxDistance = reach; s.spread = near > 2f ? 110f : 30f; }
            return new Bed { src = s };
        }

        void OnEnable()
        {
            NetworkPlayer.LocalSpawned += OnLocalSpawned;
            PlayerHealth.LocalHurt += OnHurt;
            if (trees != null) trees.Sounded += OnTree;
            if (wildlife != null) wildlife.Called += OnAnimal;
            if (build != null) build.Placed += OnPlaced;
        }

        void OnDisable()
        {
            NetworkPlayer.LocalSpawned -= OnLocalSpawned;
            PlayerHealth.LocalHurt -= OnHurt;
            if (trees != null) trees.Sounded -= OnTree;
            if (wildlife != null) wildlife.Called -= OnAnimal;
            if (build != null) build.Placed -= OnPlaced;
            Bind(null);
        }

        void Start()
        {
            var all = Terrain.activeTerrains; surfaceOf = all; surfaces = new int[all.Length][];
            for (int t = 0; t < all.Length; t++)
            {
                var layers = all[t].terrainData.terrainLayers; surfaces[t] = new int[layers.Length];
                for (int l = 0; l < layers.Length; l++) surfaces[t][l] = layers[l] != null ? Surface(layers[l].name) : 0;
            }
            covers = FindObjectsByType<CoverField>(FindObjectsSortMode.None); feel = new byte[covers.Length][];
            for (int c = 0; c < covers.Length; c++)
            {
                feel[c] = new byte[covers[c].kinds.Length];
                for (int k = 0; k < feel[c].Length; k++) feel[c][k] = Feel(covers[c].kinds[k].name);
            }
            if (NetworkPlayer.Local != null) OnLocalSpawned(NetworkPlayer.Local);
            else Bind(FindAnyObjectByType<PlayerController>());               // the scene's own survivor (game without a network session)
        }

        static int Surface(string layer)
        {
            string n = layer.ToLowerInvariant();
            if (n.Contains("rock") || n.Contains("pebble") || n.Contains("gravel")) return 2;
            if (n.Contains("dirt") || n.Contains("leaves") || n.Contains("sand") || n.Contains("mud") || n.Contains("trail") || n.Contains("forest")) return 1;
            return 0;
        }

        static byte Feel(string kind)
        {
            string n = kind.ToLowerInvariant();
            if (n.StartsWith("grass") || n.StartsWith("pasto") || n.StartsWith("junco")) return 1;
            return n.Contains("fern") || n.Contains("helecho") || n.Contains("nettle") || n.Contains("shrub") || n.Contains("brush") || n.Contains("weed") ? (byte)2 : (byte)0;
        }

        void OnLocalSpawned(NetworkPlayer p) => Bind(p != null ? p.GetComponent<PlayerController>() : null);

        void Bind(PlayerController p)
        {
            if (actions != null) { actions.Swung -= OnSwung; actions.PickedUp -= OnPickedUp; }
            body = p;
            actions = p != null ? p.GetComponent<PlayerActions>() : null;
            if (actions != null) { actions.Swung += OnSwung; actions.PickedUp += OnPickedUp; }
        }

        void Update()
        {
            if (ear == null)
            {
                var cam = Camera.main; if (cam == null) return;
                ear = cam.transform;
                if (!ear.TryGetComponent(out under)) { under = ear.gameObject.AddComponent<AudioLowPassFilter>(); under.cutoffFrequency = 700f; }
            }
            Vector3 at = body != null ? body.transform.position : ear.position;
            if (Time.time >= nextProbe) { nextProbe = Time.time + 0.4f; Probe(at); }
            Beds(Time.deltaTime);
            Singles(at);
            Steps();
            bool sub = water != null && water.Submerged;
            if (under.enabled != sub) under.enabled = sub;
        }

        // ------------------------------------------------------------------ beds

        void Probe(Vector3 at)
        {
            // the wind breathes: about 25 s of it, a third of the time, and still air between in the valley, always some of it up on the mountain
            float high = Mathf.InverseLerp(20f, 70f, at.y);
            windBed.target = 0.28f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.85f, Mathf.PerlinNoise(Time.time * 0.05f, 0.5f))) + 0.28f * high;

            // the nearest open sea: the ground under sea level in 12 directions
            float best = float.MaxValue; Vector3 shore = at;
            for (int a = 0; a < 12; a++)
                for (float r = 0f; r <= 110f && r < best; r += r < 24f ? 6f : 12f)
                {
                    var p = at + new Vector3(Mathf.Sin(a * 0.5236f), 0f, Mathf.Cos(a * 0.5236f)) * r;
                    if (Height(p) >= 0f) continue;
                    best = r; shore = p; break;
                }
            Aim(seaBed, best < 111f, new Vector3(shore.x, 0f, shore.z), 0.85f);

            int near = -1; float bd = 60f * 60f;
            for (int i = 0; i < riverPoints.Length; i++) { float d = (riverPoints[i] - at).sqrMagnitude; if (d < bd) { bd = d; near = i; } }
            Aim(riverBed, near >= 0, near >= 0 ? riverPoints[near] : at, 0.60f);
            Aim(fallsBed, (fallsPoint - at).sqrMagnitude < 140f * 140f, fallsPoint, 0.95f);
            var f = FireFlicker.Nearest(at);
            Aim(fireBed, f != null && (f.transform.position - at).sqrMagnitude < 20f * 20f, f != null ? f.transform.position : at, 0.75f);
        }

        static void Aim(Bed b, bool on, Vector3 where, float level)
        {
            b.target = on ? level : 0f;
            if (!on) return;
            // slides along the shore or the bank instead of jumping from one side to the other
            b.src.transform.position = b.level < 0.02f ? where : Vector3.Lerp(b.src.transform.position, where, 0.45f);
        }

        void Beds(float dt)
        {
            int n = 0;
            for (int i = 0; i < beds.Length; i++)
            {
                var b = beds[i];
                b.level = Mathf.MoveTowards(b.level, b.target, dt * (b == wadeBed ? 3f : 0.35f));
                float v = b.level * Ambience;
                if (v > 0.004f)
                {
                    b.src.volume = v; n++;
                    if (!b.src.isPlaying && b.src.clip != null) b.src.Play();
                }
                else if (b.src.isPlaying) b.src.Pause();
            }
            AudibleBeds = n;
        }

        // ------------------------------------------------------------------ now and then

        void Singles(Vector3 at)
        {
            float sun = timeOfDay != null ? timeOfDay.SunElevationDeg : 40f;
            Call(birdCall, sun > -2f, at, true);
            Call(cricketCall, sun < 1f, at, false);
            if (Time.time >= nextGust)
            {
                nextGust = Time.time + Random.Range(22f, 55f);
                Shot(Pick(gusts), Crown(at, 8f, 22f), Random.Range(0.35f, 0.6f), 10f, 60f, 0.88f, 1.1f, Ambience);
                if (Random.value < 0.4f) nextBranch = Time.time + Random.Range(1.5f, 4f);
            }
            if (Time.time >= nextBranch)
            {
                nextBranch = float.MaxValue;
                Shot(Pick(branches), Crown(at, 5f, 16f), Random.Range(0.25f, 0.45f), 4f, 30f, 0.8f, 1.05f, Ambience);
            }
            if (Time.time >= nextOwl)
            {
                nextOwl = Time.time + Random.Range(30f, 80f);
                if (sun < -6f) Shot(owl, Around(at, 25f, 50f, 9f), 0.6f, 14f, 90f, 0.96f, 1.03f, Ambience);
            }
            if (Time.time >= nextFar)
            {
                // the forest is not empty: rare by day, more often at night, never close
                nextFar = Time.time + (sun < -4f ? Random.Range(70f, 170f) : Random.Range(200f, 420f));
                Far(Pick(distant), Around(at, 90f, 150f, 6f), 0.7f);
            }
        }

        /// <summary>A bird or a cricket: one to four phrases from a point of the forest that stays where it is (some of them answered
        /// from a second point), then silence, and the next burst comes from another side.</summary>
        void Call(Caller c, bool awake, Vector3 at, bool bird)
        {
            if (Time.time < c.next) return;
            if (!awake) { c.left = 0; c.next = Time.time + Random.Range(silence.x, silence.y); return; }
            if (c.left <= 0)
            {
                c.left = Random.Range(1, 5);
                c.bearing += Random.Range(70f, 290f);
                c.spot = Perch(at, c.bearing, bird); c.answer = Perch(at, c.bearing + Random.Range(40f, 130f), bird);
            }
            var where = Random.value < 0.3f ? c.answer : c.spot;
            float lasts = bird ? Shot(Pick(c.clips), where, Random.Range(0.38f, 0.62f), 9f, 60f, 0.93f, 1.07f, Ambience)
                               : Shot(Pick(c.clips), where, Random.Range(0.28f, 0.5f), 4f, 38f, 0.95f, 1.06f, Ambience);
            c.next = Time.time + lasts + (--c.left > 0 ? Random.Range(0.3f, 1.4f) : Random.Range(silence.x, silence.y));
        }

        /// <summary>Birds sing in the crown of a tree, crickets on dry ground.</summary>
        Vector3 Perch(Vector3 at, float bearing, bool bird)
        {
            var p = at;
            for (int k = 0; k < 5; k++)
            {
                float a = (bearing + k * 40f) * Mathf.Deg2Rad, r = bird ? Random.Range(13f, 36f) : Random.Range(7f, 22f);
                p = at + new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                if (bird) { if (trees != null && trees.NearestTrunk(p, 10f, out var trunk)) return trunk + Vector3.up * Random.Range(5f, 9f); continue; }
                float h = Height(p);
                if (h > 0.8f && (sites == null || !sites.Wet(p))) return new Vector3(p.x, h + 0.2f, p.z);
            }
            return p + Vector3.up * (bird ? 7f : 0.2f);
        }

        Vector3 Crown(Vector3 at, float min, float max) => Perched(Around(at, min, max, 0f));
        Vector3 Perched(Vector3 p) => trees != null && trees.NearestTrunk(p, 8f, out var trunk) ? trunk + Vector3.up * 6f : p + Vector3.up * 6f;

        static Vector3 Around(Vector3 at, float min, float max, float up)
        {
            float a = Random.value * Mathf.PI * 2f, r = Random.Range(min, max);
            return at + new Vector3(Mathf.Sin(a) * r, up, Mathf.Cos(a) * r);
        }

        void Far(AudioClip clip, Vector3 at, float volume)
        {
            if (clip == null || far.isPlaying) return;
            far.transform.position = at; far.clip = clip; far.pitch = Random.Range(0.92f, 1.02f);
            far.minDistance = 60f; far.maxDistance = 320f; far.volume = volume * Ambience; far.Play();
            LastShot = clip.name; ShotCount++;
        }

        // ------------------------------------------------------------------ steps

        void Steps()
        {
            bool wading = false;
            Walk(0, body != null && body.enabled ? body.transform : null, ref wading);
            int k = 1;
            var others = NetworkPlayer.All;
            for (int i = 0; i < others.Count && k < walkers.Length; i++)
                if (others[i] != null && others[i] != NetworkPlayer.Local) Walk(k++, others[i].transform, ref wading);
            for (; k < walkers.Length; k++) walkers[k].body = null;
            wadeBed.target = wading ? 0.55f : 0f;
        }

        void Walk(int i, Transform who, ref bool wading)
        {
            ref var w = ref walkers[i];
            if (w.body != who) { w.body = who; w.way = 0f; w.air = false; if (who != null) w.last = who.position; if (i == 0) { airTime = 0f; wasWet = false; } }
            if (who == null) return;
            var p = who.position; var step = p - w.last; w.last = p; step.y = 0f;
            float moved = step.magnitude, dt = Time.deltaTime;
            if (moved > 3f || dt <= 0f) { w.way = 0f; return; }                    // teleport
            float speed = moved / dt;
            bool grounded = i == 0 ? body.Grounded : p.y - Height(p) < 0.4f;
            bool wet = Wet(p);
            if (i == 0)
            {
                Brush(p, moved, speed);
                if (wet && !wasWet && (airTime > 0.25f || speed > 4f)) Shot(splash, p, airTime > 0.25f ? 0.8f : 0.4f, 3f, 30f, 0.95f, 1.08f, Effects);
                wasWet = wet;
                wading = wet && grounded && speed > 0.6f;
                if (!grounded) { airTime += dt; return; }
                if (airTime > 0.3f && !wet) { Foot(p, 1f, i); Foot(p, 0.8f, i); w.way = 0f; }   // landing: both feet
                airTime = 0f;
            }
            else if (!grounded) return;
            if (speed < 0.5f) { w.way = 0.5f; return; }                            // the first step comes soon after starting
            w.way += moved / Mathf.Lerp(0.78f, 1.45f, Mathf.InverseLerp(2f, 5.6f, speed));   // stride: walking to running
            if (w.way < 1f) return;
            w.way -= 1f;
            if (wet) { if (i != 0) Shot(splash, p, 0.12f, 2f, 18f, 1.2f, 1.4f, Effects); return; }   // the wading loop covers this survivor
            Foot(p, Mathf.Lerp(0.42f, 0.75f, Mathf.InverseLerp(2f, 5.6f, speed)), i);
        }

        /// <summary>Tall grass, ferns, bushes and young trees, only while the survivor moves through them: looked up every half metre,
        /// a sound every one or two metres.</summary>
        void Brush(Vector3 p, float moved, float speed)
        {
            if (speed < 0.6f || (brushWay -= moved) > 0f) return;
            brushWay = 0.5f;
            int what = GrowthAt(p);
            if (what == 0) return;
            brushWay = Random.Range(1.1f, 2.3f);
            float v = Mathf.Lerp(0.22f, 0.5f, Mathf.InverseLerp(1f, 5.6f, speed)) * Random.Range(0.75f, 1.1f);
            Shot(Pick(what == 2 ? brushShrub : brushGrass), p + Vector3.up * 0.5f, what == 2 ? v * 1.15f : v, 6f, 25f, 0.9f, 1.12f, Effects);
        }

        /// <summary>What grows at the survivor's legs: 0 nothing that brushes, 1 tall grass or reeds, 2 ferns, bushes or young trees.</summary>
        public int GrowthAt(Vector3 p)
        {
            if (trees != null && trees.NearestShrub(p, 0.9f, out var root) && Mathf.Abs(root.y - p.y) < 2f) return 2;
            float tall = 0f, leafy = 0f;
            for (int c = 0; covers != null && c < covers.Length; c++)
            {
                leafy += covers[c].Growth(p, 0.7f, feel[c], 2);
                tall += covers[c].Growth(p, 0.7f, feel[c], 1);
            }
            return leafy > 0.25f ? 2 : tall > tallGrass ? 1 : 0;
        }

        void Foot(Vector3 p, float volume, int who)
        {
            int s = SurfaceAt(p);
            Shot(Pick(s == 2 ? rock : s == 1 ? dirt : grass), p, volume * (s == 2 ? 0.55f : 0.8f), who == 0 ? 6f : 2f, who == 0 ? 40f : 24f, 0.9f, 1.1f, Effects);
        }

        int SurfaceAt(Vector3 p)
        {
            var t = TerrainAt(p);
            int k = t != null ? Array.IndexOf(surfaceOf, t) : -1;
            if (k < 0) return 0;
            var td = t.terrainData; var o = t.transform.position; int n = td.alphamapResolution;
            int x = Mathf.Clamp((int)((p.x - o.x) / td.size.x * n), 0, n - 1), z = Mathf.Clamp((int)((p.z - o.z) / td.size.z * n), 0, n - 1);
            var a = td.GetAlphamaps(x, z, 1, 1);                                   // one texel, twice a second
            int best = 0; for (int l = 1; l < a.GetLength(2); l++) if (a[0, 0, l] > a[0, 0, best]) best = l;
            return best < surfaces[k].Length ? surfaces[k][best] : 0;
        }

        /// <summary>Ground height; open sea round the islands. Goes through the terrains kept in Start: Terrain.name allocates.</summary>
        float Height(Vector3 p)
        {
            var t = TerrainAt(p);
            return t != null ? t.SampleHeight(p) + t.transform.position.y : -10f;
        }

        Terrain TerrainAt(Vector3 p)
        {
            for (int i = 0; i < surfaceOf.Length; i++)
            {
                var o = surfaceOf[i].transform.position; var s = surfaceOf[i].terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return surfaceOf[i];
            }
            return null;
        }

        bool Wet(Vector3 p)
        {
            float h = Height(p);
            return p.y < h + 1.2f && (h < -0.05f || (sites != null && sites.Wet(p)));
        }

        // ------------------------------------------------------------------ events

        void OnTree(TreeSound s, Vector3 at, float radius)
        {
            // two sets of recordings, and inside each one the thicker the trunk the lower it sounds
            bool thick = radius >= trunk.y;
            float low = thick ? Mathf.Lerp(1.06f, 0.86f, Mathf.InverseLerp(trunk.y, trunk.z, radius)) : Mathf.Lerp(1.12f, 0.94f, Mathf.InverseLerp(trunk.x, trunk.y, radius));
            switch (s)
            {
                case TreeSound.Hit: lastTreeHit = Time.frameCount; Shot(Pick(thick ? axeThick : axeYoung), at, Random.Range(0.85f, 1f) * (thick ? 1f : 0.75f), 4f, thick ? 90f : 60f, low * 0.95f, low * 1.05f, Effects); break;
                case TreeSound.Crack: Shot(Pick(thick ? crackThick : crackYoung), at, thick ? 1f : 0.75f, 7f, thick ? 120f : 70f, low * 0.96f, low * 1.04f, Effects); break;
                case TreeSound.Landed: Shot(Pick(thick ? fallThick : fallYoung), at, thick ? 1f : 0.7f, thick ? 12f : 7f, thick ? 160f : 80f, low * 0.96f, low * 1.04f, Effects); break;
            }
        }

        // PlayerActions announces the swing before the hit: a rock (no tree hit this frame) sounds from here, one frame later
        void OnSwung() { if (actions.LastSwingHadTarget) StartCoroutine(StoneHit(Time.frameCount)); }

        System.Collections.IEnumerator StoneHit(int frame)
        {
            yield return null;
            if (lastTreeHit != frame && body != null) Shot(Pick(rock), body.transform.position + body.transform.forward + Vector3.up, 1f, 4f, 50f, 0.7f, 0.8f, Effects);
        }

        void OnPickedUp()
        {
            if (body == null) return;
            var at = body.transform.position + Vector3.up * 0.4f;
            Shot(Pick(pickLeaves), at, 0.45f, 5f, 20f, 0.92f, 1.1f, Effects);                                // it comes out of the leaves ...
            if (actions.LastPicked == ItemType.Stone) Shot(Pick(rock), at, 0.5f, 5f, 20f, 1.1f, 1.25f, Effects);
            else Shot(Pick(pickWood), at, 0.75f, 5f, 20f, 0.92f, 1.06f, Effects);                            // ... wood on wood, or stone
        }
        void OnPlaced(BuildDef d) { if (body != null) Shot(logThud, body.transform.position + body.transform.forward * 3f, 0.7f, 5f, 40f, 1f, 1.15f, Effects); }
        void OnHurt() { if (body != null) Shot(Pick(hurt), body.transform.position + Vector3.up * 1.6f, 0.8f, 5f, 25f, 0.96f, 1.04f, Effects); }

        void OnAnimal(string species, Vector3 at, AnimalCall why)
        {
            at.y += 0.8f;
            bool night = timeOfDay != null && timeOfDay.SunElevationDeg < -4f;
            switch (species)
            {
                case "Deer":
                case "Stag":
                    if (why == AnimalCall.Alarm) Shot(deerBark, at, 0.9f, 8f, 90f, 0.95f, 1.1f, Effects);
                    else if (Random.value < 0.4f) Shot(deerRut, at, 0.8f, 10f, 120f, 0.95f, 1.05f, Effects);
                    break;
                case "Wolf":
                    Shot(why == AnimalCall.Idle ? wolfHowl : wolfGrowl, at, 0.9f, why == AnimalCall.Idle ? 16f : 6f, why == AnimalCall.Idle ? 200f : 45f, 0.94f, 1.05f, Effects);
                    break;
                case "Fox":
                    if (night && why == AnimalCall.Idle && Random.value < 0.5f) Shot(foxScream, at, 0.7f, 10f, 120f, 0.95f, 1.05f, Effects);
                    break;
                case "Rabbit":
                    if (why == AnimalCall.Alarm) Shot(rabbitRustle, at, 0.8f, 3f, 22f, 0.95f, 1.15f, Effects);
                    break;
            }
        }

        readonly Dictionary<AudioClip[], AudioClip> lastPick = new Dictionary<AudioClip[], AudioClip>();
        AudioClip Pick(AudioClip[] list)                                             // never the same one twice in a row
        {
            if (list == null || list.Length == 0) return null;
            int i = Random.Range(0, list.Length);
            if (lastPick.TryGetValue(list, out var last) && list[i] == last) i = (i + 1) % list.Length;
            return lastPick[list] = list[i];
        }

        /// <summary>Plays a clip once at a point of the world. Returns how long it lasts (0 = not played: too far away or silenced).</summary>
        float Shot(AudioClip clip, Vector3 at, float volume, float near, float reach, float pitchLo, float pitchHi, float gain)
        {
            if (clip == null || gain <= 0f || ear == null || (at - ear.position).sqrMagnitude > reach * reach) return 0f;
            // the next free source; when all are busy, the oldest one
            AudioSource s = null;
            for (int i = 0; i < shots.Length && s == null; i++) { var c = shots[(nextShot + i) % shots.Length]; if (!c.isPlaying) { s = c; nextShot = (nextShot + i + 1) % shots.Length; } }
            if (s == null) { s = shots[nextShot]; nextShot = (nextShot + 1) % shots.Length; }
            s.transform.position = at; s.clip = clip; s.volume = volume * gain; s.pitch = Random.Range(pitchLo, pitchHi);
            s.minDistance = near; s.maxDistance = reach; s.time = 0f;
            s.Play();
            LastShot = clip.name; ShotCount++; Played?.Invoke(clip, at, s.pitch, s.volume);
            return clip.length / s.pitch;
        }
    }
}
