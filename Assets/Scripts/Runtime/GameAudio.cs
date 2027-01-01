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
    ///    At night the first distant thing is always a scream; the survivor gets scared or the tension rises after each one;
    ///  - footsteps by the ground under the feet (terrain layers, water), of the survivor and of the other players, and the
    ///    brush of tall grass, ferns and young trees, only while the survivor pushes through them;
    ///  - axe, cracking and falling tree (a young one or a thick one), picking up, building, splash and animal calls;
    ///  - voices (SurvivorVoice): effort, out of breath, fear, falling, hurt, drinking. Decided here, on this device, with or
    ///    without a network session; in a room NetworkPlayer.ShareVoice repeats them on the other devices.
    /// One small pool of 3D sources, no allocation per frame. Two gains (Ambience, Effects) for a future settings menu.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public static float Ambience = 1f, Effects = 1f;            // 0..1, every source multiplies through one of them

        [Header("Beds (loops)")]
        public AudioClip wind; public AudioClip sea, river, falls, fire, wading;
        [Header("Ambience, one at a time")]
        public AudioClip[] birds; public AudioClip[] crickets; public AudioClip owl; public AudioClip[] distant;
        [Tooltip("Only at night: cannibals far away, and now and then a woman crying.")] public AudioClip[] screams; public AudioClip farCry;
        [Tooltip("Heard in the head, not in a place. scare waits for the cannibals (Scare).")] public AudioClip suspense; public AudioClip scare;
        [Tooltip("Gusts in the branches, and a branch that creaks after some of them.")] public AudioClip[] gusts; public AudioClip[] branches;
        [Tooltip("Silence between two bursts of birds or crickets (s), counted from the end of the last one.")] public Vector2 silence = new Vector2(5f, 25f);
        [Header("Steps")]
        public AudioClip[] grass; public AudioClip[] dirt, rock, run, puddle;
        [Tooltip("The rock steps are the forest ones played higher until there is a real recording: then 1.")] public float rockPitch = 1.27f;
        [Tooltip("Brush against tall grass; against ferns, bushes and young trees.")] public AudioClip[] brushGrass; public AudioClip[] brushShrub;
        [Tooltip("Metres of grass blades (summed height within 0.7 m) from which it brushes the legs.")] public float tallGrass = 1.2f;
        [Header("Survivor")]
        public AudioClip[] axeYoung; public AudioClip[] axeThick, crackYoung, crackThick, fallYoung, fallThick;
        [Tooltip("Trunk radius (m) of the thinnest tree, where the thick sounds begin, and of the thickest tree.")] public Vector3 trunk = new Vector3(0.10f, 0.34f, 0.69f);
        public AudioClip[] pickWood; public AudioClip[] pickLeaves; public AudioClip logThud, splash, stoneHit;
        [Header("Voices")]
        public VoiceSet man = new VoiceSet(); public VoiceSet womanVoice = new VoiceSet(); public AudioClip drink;
        [Tooltip("Seconds of running until it pants.")] public float runUntilTired = 12f;
        [Header("Cannibals: connected, played by their AI")]
        public AudioClip cannibalHurtMan; public AudioClip cannibalHurtWoman, cannibalDeathMan, cannibalDeathWoman, cannibalSteps;
        [Header("Animals")]
        public AudioClip foxScream; public AudioClip rabbitRustle;          // deer and wolves are silent

        [Header("Scene")]
        public TimeOfDay timeOfDay; public TreeField trees; public WildlifeField wildlife; public WildlifeSites sites;
        public BuildSystem build; public WildsWater water;
        public Vector3[] riverPoints = new Vector3[0];             // the water surface every few metres, river and stream
        public Vector3 fallsPoint;

        class Bed { public AudioSource src; public float level, target; }
        class Caller { public AudioClip[] clips; public float next; public int left; public float bearing; public Vector3 spot, answer; }
        struct Walker { public Transform body; public Vector3 last, probed; public float way, level, pace, nextSplash; public bool wet; }

        Bed windBed, seaBed, riverBed, fallsBed, fireBed, wadeBed;
        Bed[] beds;
        AudioSource[] shots; int nextShot;
        AudioSource far, tension;
        AudioLowPassFilter under;
        readonly Walker[] walkers = new Walker[5];                  // 0 = this device's survivor, then the other players
        Transform ear;
        PlayerController body; PlayerActions actions;
        Caller birdCall, cricketCall;
        CoverField[] covers; byte[][] feel;                                            // per cover field, per kind: 1 grass, 2 fern or bush
        float nextProbe, nextOwl, nextFar, nextGust, nextBranch = float.MaxValue, airTime, brushWay;
        float top, winded, nextTired, react = float.MaxValue;      // highest point of this fall; seconds of running; when it reacts to a scream
        int lastTreeHit = -1;
        bool wasNight, screamFirst, tense, falling;
        Vector3 drankAt;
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
            tension = Source("Tension", 0f);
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
            FootGrounding.WaterLevel = WaterAt;                       // who swims, and how high
            PlayerHealth.LocalHurt += Hurt;
            NetworkPlayer.VoiceHeard += OnVoiceHeard;
            if (trees != null) trees.Sounded += OnTree;
            if (wildlife != null) wildlife.Called += OnAnimal;
            if (build != null) build.Placed += OnPlaced;
        }

        void OnDisable()
        {
            NetworkPlayer.LocalSpawned -= OnLocalSpawned;
            FootGrounding.WaterLevel = null;
            PlayerHealth.LocalHurt -= Hurt;
            NetworkPlayer.VoiceHeard -= OnVoiceHeard;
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
            if (n.Contains("rock") || n.Contains("stone") || n.Contains("scree") || n.Contains("pebble") || n.Contains("gravel")) return 2;
            if (n.Contains("dirt") || n.Contains("litter") || n.Contains("leaves") || n.Contains("sand") || n.Contains("mud") || n.Contains("trail") || n.Contains("forest")) return 1;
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
            var f = FireFlicker.Nearest(at, true);
            Aim(fireBed, f != null && (f.transform.position - at).sqrMagnitude < 20f * 20f, f != null ? f.transform.position : at, 0.75f);
            CanDrink = FreshWaterAtHand();
        }

        static void Aim(Bed b, bool on, Vector3 where, float level)
        {
            b.target = on ? level : 0f;
            if (!on) return;
            // slides along the shore or the bank instead of jumping from one side to the other
            b.src.transform.position = b.level < 0.02f ? where : Vector3.Lerp(b.src.transform.position, where, 0.45f);
        }

        const float DrinkDuck = 0.2f;
        float duck = 1f;

        void Beds(float dt)
        {
            int n = 0;
            // drinking is done beside running water: the beds step back while it lasts
            duck = Mathf.MoveTowards(duck, Doing(VoiceCue.Drink) ? DrinkDuck : 1f, dt * (1f - DrinkDuck) / (Doing(VoiceCue.Drink) ? 0.2f : 0.9f));
            for (int i = 0; i < beds.Length; i++)
            {
                var b = beds[i];
                b.level = Mathf.MoveTowards(b.level, b.target, dt * (b == wadeBed ? 3f : 0.35f));
                float v = b.level * Ambience * duck;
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
            bool night = sun < -4f;
            if (night && !wasNight) { nextFar = Mathf.Min(nextFar, Time.time + Random.Range(20f, 40f)); screamFirst = true; }
            wasNight = night;
            if (Time.time >= nextFar)
            {
                // the forest is not empty: rare by day, more often at night, never close
                nextFar = Time.time + (night ? Random.Range(70f, 170f) : Random.Range(200f, 420f));
                var from = Around(at, 90f, 150f, 6f);
                if (!night || (!screamFirst && Random.value < 0.5f)) Far(Pick(distant), from, 0.7f);
                else if (!screamFirst && Random.value < 0.2f) Far(farCry, from, 1f);
                else
                {
                    float lasts = Far(Pick(screams), from, 0.8f);
                    if (lasts > 0f) { screamFirst = false; react = Time.time + Mathf.Min(lasts, 4.5f); }
                }
            }
            if (Time.time >= react)
            {
                // after a scream, by turns: the survivor is afraid, or the tension rises. Never both at once
                react = float.MaxValue; tense = !tense;
                if (tense && body != null && body.enabled) Say(VoiceCue.Fear); else Tension(suspense, 0.4f);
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

        float Far(AudioClip clip, Vector3 at, float volume)
        {
            if (clip == null || far.isPlaying) return 0f;
            far.transform.position = at; far.clip = clip; far.pitch = Random.Range(0.92f, 1.02f);
            far.minDistance = 60f; far.maxDistance = 320f; far.volume = volume * Ambience; far.Play();
            LastShot = clip.name; ShotCount++; Played?.Invoke(clip, at, far.pitch, far.volume);
            return clip.length / far.pitch;
        }

        void Tension(AudioClip clip, float volume)
        {
            if (clip == null || Ambience <= 0f || tension.isPlaying) return;
            tension.clip = clip; tension.volume = volume * Ambience; tension.Play();
            LastShot = clip.name; ShotCount++; Played?.Invoke(clip, tension.transform.position, 1f, tension.volume);
        }

        /// <summary>The sting after seeing something terrible, for the cannibals' AI.</summary>
        public void Scare() { tension.Stop(); Tension(scare, 0.6f); }

        // ------------------------------------------------------------------ voices

        /// <summary>This device's survivor says something; in a room the other players hear it too.</summary>
        public void Say(VoiceCue cue)
        {
            if (body == null || !Speak(body.transform, cue)) return;
            if (NetworkPlayer.Local != null) NetworkPlayer.Local.ShareVoice(cue);
        }

        /// <summary>This device's survivor was hit. PlayerHealth calls it in a room; a life without network can call it the same way.</summary>
        public void Hurt() => Say(VoiceCue.Hurt);

        void OnVoiceHeard(NetworkPlayer who, VoiceCue cue) { if (who != null) Speak(who.transform, cue); }

        bool Speak(Transform who, VoiceCue cue)
        {
            if (!who.TryGetComponent(out SurvivorVoice v)) v = who.gameObject.AddComponent<SurvivorVoice>();
            var set = v.woman ? womanVoice : man; AudioClip clip = null; float volume = 0f;
            switch (cue)
            {
                case VoiceCue.Chop: clip = set.chop; volume = 0.55f; break;
                case VoiceCue.Tired: clip = set.tired; volume = 0.55f; break;
                case VoiceCue.Fear: clip = set.fear; volume = 0.6f; break;
                case VoiceCue.Drink: clip = drink; volume = 1f; break;
                case VoiceCue.Fall: clip = set.fall; volume = 0.8f; break;
                case VoiceCue.Hurt: clip = set.hurt; volume = 0.85f; break;
            }
            if (!v.Say(cue, clip, volume, Effects, cue == VoiceCue.Drink && body != null && who == body.transform)) return false;
            if (clip != null) { LastShot = clip.name; ShotCount++; Played?.Invoke(clip, who.position, 1f, volume * Effects); }
            return true;
        }

        void EndFall() { falling = false; if (Doing(VoiceCue.Fall)) Say(VoiceCue.Hush); }

        bool Doing(VoiceCue cue) => body != null && body.TryGetComponent(out SurvivorVoice v) && v.Doing(cue);

        /// <summary>Fresh water within reach of the hands (not the sea), standing still enough to drink. Looked up 2.5 times a second.</summary>
        public bool CanDrink { get; private set; }

        bool FreshWaterAtHand()
        {
            if (body == null || !body.enabled || !body.Grounded || sites == null || Doing(VoiceCue.Drink)) return false;
            var p = body.transform.position;
            for (float r = 0f; r < 2f; r += 0.9f)
            {
                var q = p + body.transform.forward * r;
                if (sites.Wet(q) && Mathf.Abs(WaterAt(q) - p.y) < 1.2f) return true;
            }
            return false;
        }

        /// <summary>The BEBER button: only the sound, there is no thirst yet.</summary>
        public void Drink()
        {
            if (!CanDrink) return;
            CanDrink = false; drankAt = body.transform.position;
            Say(VoiceCue.Drink); Drank?.Invoke();
        }

        /// <summary>This device's survivor bends to drink (AvatarAnimator shows it).</summary>
        public static event Action Drank;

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
            if (w.body != who) { w.body = who; w.way = w.pace = 0f; w.wet = true; if (who != null) { w.last = who.position; w.probed = Vector3.positiveInfinity; } if (i == 0) { airTime = winded = 0f; falling = false; } }
            if (who == null) return;
            var p = who.position; var step = p - w.last; w.last = p; float drop = -step.y; step.y = 0f;
            float moved = step.magnitude, dt = Time.deltaTime;
            if (moved > 3f || dt <= 0f) { w.way = 0f; return; }                    // teleport
            float speed = w.pace = Mathf.Lerp(w.pace, moved / dt, 1f - Mathf.Exp(-12f * dt));      // smoothed: one uneven frame is not a change of gait
            bool grounded = i == 0 ? body.Grounded : p.y - Height(p) < 0.4f;
            float depth = Level(ref w, p) - p.y;
            bool wet = depth > 0.04f, fell = i == 0 ? airTime > 0.25f : drop > 3f * dt;
            // the instant the feet cross the real surface of the water, running or falling into it
            if (wet && !w.wet && (fell || speed > 4f) && Time.time >= w.nextSplash)
            {
                w.nextSplash = Time.time + 1.2f;
                Shot(splash, p, fell ? 0.85f : 0.5f, 4f, 35f, 0.95f, 1.06f, Effects);
            }
            w.wet = wet;
            if (i == 0)
            {
                Brush(p, moved, speed);
                wading = wet && grounded && speed > 0.6f && depth >= Shallow;      // deeper than the shins: the loop, no single steps
                if (Doing(VoiceCue.Drink) && (p - drankAt).sqrMagnitude > 2f * 2f) Say(VoiceCue.Hush);
                winded = speed > 4.5f ? winded + dt : Mathf.Max(0f, winded - dt * 0.5f);
                if (winded >= runUntilTired && Time.time >= nextTired) { nextTired = Time.time + 30f; Say(VoiceCue.Tired); }
                if (!grounded)
                {
                    if (airTime <= 0f) top = p.y;
                    top = Mathf.Max(top, p.y); airTime += dt;
                    if (falling && wet) EndFall();                                 // into the water
                    if (!falling && !wet && top - p.y > 3.5f) { falling = true; Say(VoiceCue.Fall); }      // higher than any jump
                    return;
                }
                if (falling) EndFall();
                if (airTime > 0.3f && !wet) { Foot(p, 1f, i, false); Foot(p, 0.8f, i, false); w.way = 0f; }   // landing: both feet
                airTime = 0f;
            }
            else if (!grounded) return;
            if (speed < 0.5f) { w.way = 0.5f; return; }                            // the first step comes soon after starting
            w.way += moved / Mathf.Lerp(0.78f, 1.45f, Mathf.InverseLerp(2f, 5.6f, speed));   // stride: walking to running
            if (w.way < 1f) return;
            w.way -= 1f;
            float effort = Mathf.InverseLerp(2f, 5.6f, speed);
            if (!wet) Foot(p, Mathf.Lerp(0.42f, 0.75f, effort), i, speed > 4.2f);
            else if (i != 0 || depth < Shallow) Shot(Pick(puddle), p, Mathf.Lerp(0.3f, 0.55f, effort), i == 0 ? 6f : 2f, i == 0 ? 40f : 24f, 0.92f, 1.1f, Effects);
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

        void Foot(Vector3 p, float volume, int who, bool running)
        {
            int s = SurfaceAt(p); bool stone = s == 2; float k = stone ? rockPitch : 1f;
            Shot(Pick(stone ? rock : running ? run : s == 1 ? dirt : grass), p, volume * (stone ? 0.55f : 0.8f), who == 0 ? 6f : 2f, who == 0 ? 40f : 24f, 0.93f * k, 1.07f * k, Effects);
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

        const float Shallow = 0.45f;                                                 // m of water that still splash at each step

        /// <summary>The water surface over this walker, looked up again every half metre of way.</summary>
        float Level(ref Walker w, Vector3 p)
        {
            float x = p.x - w.probed.x, z = p.z - w.probed.z;
            if (x * x + z * z < 0.25f) return w.level;
            w.probed = p; return w.level = WaterAt(p);
        }

        /// <summary>Height of the water surface at this place: sea, lake, river or stream; -infinity on dry land.</summary>
        public float WaterAt(Vector3 p)
        {
            float bed = Height(p);
            bool fresh = sites != null && sites.Wet(p);
            if (!fresh && bed >= -0.05f) return float.NegativeInfinity;
            if (water != null) { float l = water.LevelAt(new Vector3(p.x, bed, p.z)); if (l > bed) return l; }
            if (!fresh) return 0f;
            int near = -1; float best = 20f * 20f;
            for (int i = 0; i < riverPoints.Length; i++) { float d = Flat(riverPoints[i], p); if (d < best) { best = d; near = i; } }
            if (near < 0) return bed + 0.3f;                                          // a brook without points: ankle deep
            // between the nearest point and the neighbour on this side of it (the stream starts where the river's list ends: too far to be one)
            float y = riverPoints[near].y, side = float.MaxValue;
            for (int k = near - 1; k <= near + 1; k += 2)
            {
                if (k < 0 || k >= riverPoints.Length || Flat(riverPoints[k], riverPoints[near]) > 12f * 12f) continue;
                Vector3 a = riverPoints[near], b = riverPoints[k] - a, c = p - a;
                float t = Mathf.Clamp01((b.x * c.x + b.z * c.z) / (b.x * b.x + b.z * b.z)), d = Flat(a + b * t, p);
                if (d < side) { side = d; y = a.y + b.y * t; }
            }
            return y;
        }

        static float Flat(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z; }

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
        void OnSwung()
        {
            if (!actions.LastSwingHadTarget)
            {
                // nothing to harvest there, but the blow still lands on a boulder, a wall, a log: a dry knock
                var chest = body.transform.position + Vector3.up * 1.1f;
                if (Physics.SphereCast(chest, 0.3f, body.transform.forward, out var hit, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !(hit.collider is TerrainCollider))
                    Shot(stoneHit, hit.point, 0.9f, 4f, 50f, 0.92f, 1.06f, Effects);
                return;
            }
            StartCoroutine(StoneHit(Time.frameCount));
            if (Random.value < 0.65f) Say(VoiceCue.Chop);                                                  // not at every blow
        }

        System.Collections.IEnumerator StoneHit(int frame)
        {
            yield return null;
            if (lastTreeHit != frame && body != null) Shot(stoneHit, body.transform.position + body.transform.forward + Vector3.up, 1f, 4f, 50f, 0.92f, 1.06f, Effects);
        }

        void OnPickedUp()
        {
            if (body == null) return;
            var at = body.transform.position + Vector3.up * 0.4f;
            Shot(Pick(pickLeaves), at, 0.45f, 5f, 20f, 0.92f, 1.1f, Effects);                                // it comes out of the leaves ...
            if (actions.LastPicked == ItemType.Stone) Shot(stoneHit, at, 0.4f, 5f, 20f, 1.15f, 1.3f, Effects);
            else Shot(Pick(pickWood), at, 0.75f, 5f, 20f, 0.92f, 1.06f, Effects);                            // ... wood on wood, or stone
        }
        void OnPlaced(BuildDef d) { if (body != null) Shot(logThud, body.transform.position + body.transform.forward * 3f, 0.7f, 5f, 40f, 1f, 1.15f, Effects); }

        void OnAnimal(string species, Vector3 at, AnimalCall why)
        {
            at.y += 0.8f;
            bool night = timeOfDay != null && timeOfDay.SunElevationDeg < -4f;
            switch (species)
            {
                case "Fox":
                    if (night && why == AnimalCall.Idle && Random.value < 0.5f) Shot(foxScream, at, 0.7f, 10f, 120f, 0.95f, 1.05f, Effects);
                    break;
                case "Rabbit":
                    if (why == AnimalCall.Alarm) Shot(rabbitRustle, at, 0.8f, 3f, 22f, 0.95f, 1.15f, Effects);
                    break;
            }
        }

        // ------------------------------------------------------------------ cannibals

        float nextScream;

        /// <summary>What a cannibal does, heard where it is. There is no recording of a close attack shout: the far scream serves.</summary>
        public void Cannibal(CannibalCue cue, Vector3 at, bool isWoman)
        {
            var mouth = at + Vector3.up * 1.5f; var hurt = isWoman ? cannibalHurtWoman : cannibalHurtMan;
            switch (cue)
            {
                case CannibalCue.Hurt: Shot(hurt, mouth, 0.85f, 5f, 50f, 0.94f, 1.08f, Effects); break;
                case CannibalCue.Death: Shot(isWoman ? cannibalDeathWoman : cannibalDeathMan, mouth, 0.95f, 6f, 70f, 0.95f, 1.04f, Effects); break;
                case CannibalCue.Effort: Shot(hurt, mouth, 0.45f, 3f, 25f, 0.74f, 0.84f, Effects); break;
                case CannibalCue.Steps: Shot(cannibalSteps, at, 0.55f, 2.5f, 26f, 0.92f, 1.12f, Effects); break;
                case CannibalCue.Blow: Shot(logThud, at + Vector3.up, 0.7f, 4f, 30f, 1.3f, 1.5f, Effects); break;
                case CannibalCue.Scream:
                    if (Time.time < nextScream) break;
                    nextScream = Time.time + 6f;
                    Shot(Pick(screams), mouth, 0.85f, 12f, 160f, 0.96f, 1.1f, Effects);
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
