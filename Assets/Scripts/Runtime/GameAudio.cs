using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Wilds
{
    /// <summary>Sea and river beds, survivor voices, distant cannibal calls, tree falls and cannibal cues.</summary>
    public class GameAudio : MonoBehaviour
    {
        public static float Ambience = 1f, Effects = 1f;

        public AudioClip sea, river;
        public AudioClip[] screams = Array.Empty<AudioClip>();
        public AudioClip farCry;
        public AudioClip[] fallYoung = Array.Empty<AudioClip>(), fallThick = Array.Empty<AudioClip>();
        public Vector3 trunk = new Vector3(0.10f, 0.34f, 0.69f);
        public VoiceSet man = new VoiceSet(), womanVoice = new VoiceSet();
        public AudioClip drink;
        [Tooltip("Seconds of sustained running before panting.")] public float runUntilTired = 15f;
        public AudioClip cannibalHurtMan, cannibalHurtWoman, cannibalDeathMan, cannibalDeathWoman, cannibalSteps;

        public TimeOfDay timeOfDay;
        public TreeField trees;
        public WildlifeSites sites;
        public WildsWater water;
        public Vector3[] riverPoints = Array.Empty<Vector3>();

        sealed class Bed { public AudioSource src; public float level, target; }
        Bed seaBed, riverBed;
        AudioSource[] shots;
        AudioSource far;
        AudioLowPassFilter under;
        Terrain[] surfaceOf = Array.Empty<Terrain>();
        Transform ear;
        PlayerController body;
        PlayerActions actions;
        float nextProbe, nextFar, runTime, nextTired, nextScare, nextFallTop;
        bool wasNight, firstScream, falling;
        Vector3 lastBody, drankAt;
        int nextShot;
        readonly Dictionary<AudioClip[], AudioClip> lastPick = new Dictionary<AudioClip[], AudioClip>();

        public int AudibleBeds { get; private set; }
        public string LastShot { get; private set; } = "";
        public int ShotCount { get; private set; }
        public event Action<AudioClip, Vector3, float, float> Played;
        public bool CanDrink { get; private set; }
        public static event Action Drank;

        void Awake()
        {
            seaBed = MakeBed("Sea", sea, 12f, 110f);
            riverBed = MakeBed("River", river, 5f, 45f);
            shots = new AudioSource[12];
            for (int i = 0; i < shots.Length; i++) shots[i] = Source("Shot_" + i, 1f);
            far = Source("Distant", 1f);
            far.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 1500f;
            nextFar = Time.time + 60f;
        }

        AudioSource Source(string label, float spatial)
        {
            var go = new GameObject(label); go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = spatial; src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            return src;
        }

        Bed MakeBed(string label, AudioClip clip, float near, float reach)
        {
            var src = Source(label, 1f);
            src.clip = clip; src.loop = true; src.volume = 0f; src.priority = 32;
            src.minDistance = near; src.maxDistance = reach; src.spread = 110f;
            return new Bed { src = src };
        }

        void OnEnable()
        {
            NetworkPlayer.LocalSpawned += OnLocalSpawned;
            NetworkPlayer.VoiceHeard += OnVoiceHeard;
            PlayerHealth.LocalHurt += Hurt;
            FootGrounding.WaterLevel = WaterAt;
            if (trees != null) trees.Sounded += OnTree;
        }

        void OnDisable()
        {
            NetworkPlayer.LocalSpawned -= OnLocalSpawned;
            NetworkPlayer.VoiceHeard -= OnVoiceHeard;
            PlayerHealth.LocalHurt -= Hurt;
            if (FootGrounding.WaterLevel == WaterAt) FootGrounding.WaterLevel = null;
            if (trees != null) trees.Sounded -= OnTree;
            Bind(null);
        }

        void Start()
        {
            surfaceOf = Terrain.activeTerrains;
            if (NetworkPlayer.Local != null) OnLocalSpawned(NetworkPlayer.Local);
            else Bind(FindAnyObjectByType<PlayerController>());
        }

        void OnLocalSpawned(NetworkPlayer player) => Bind(player != null ? player.GetComponent<PlayerController>() : null);

        void Bind(PlayerController player)
        {
            if (actions != null) actions.Swung -= OnSwung;
            body = player;
            actions = player != null ? player.GetComponent<PlayerActions>() : null;
            if (actions != null) actions.Swung += OnSwung;
            lastBody = player != null ? player.transform.position : Vector3.zero;
            runTime = 0f; falling = false;
        }

        void Update()
        {
            if (ear == null)
            {
                var camera = Camera.main; if (camera == null) return;
                ear = camera.transform;
                if (!ear.TryGetComponent(out under))
                {
                    under = camera.gameObject.AddComponent<AudioLowPassFilter>();
                    under.cutoffFrequency = 700f;
                }
            }
            Vector3 at = body != null ? body.transform.position : ear.position;
            if (Time.time >= nextProbe) { nextProbe = Time.time + 0.4f; Probe(at); }
            PlayBed(seaBed); PlayBed(riverBed);
            AudibleBeds = (seaBed.src.isPlaying ? 1 : 0) + (riverBed.src.isPlaying ? 1 : 0);
            Distant(at);
            SurvivorMovement();
            bool submerged = water != null && water.Submerged;
            if (under.enabled != submerged) under.enabled = submerged;
        }

        void Probe(Vector3 at)
        {
            float best = float.MaxValue; Vector3 shore = at;
            for (int a = 0; a < 12; a++)
                for (float r = 0f; r <= 110f && r < best; r += r < 24f ? 6f : 12f)
                {
                    var p = at + new Vector3(Mathf.Sin(a * 0.5236f), 0f, Mathf.Cos(a * 0.5236f)) * r;
                    if (Height(p) >= 0f) continue;
                    best = r; shore = p; break;
                }
            Aim(seaBed, best <= 110f, new Vector3(shore.x, 0f, shore.z), 0.85f);
            int near = -1; float distance = 60f * 60f;
            for (int i = 0; i < riverPoints.Length; i++)
            {
                float d = (riverPoints[i] - at).sqrMagnitude;
                if (d < distance) { distance = d; near = i; }
            }
            Aim(riverBed, near >= 0, near >= 0 ? riverPoints[near] : at, 0.60f);
            CanDrink = FreshWaterAtHand();
        }

        static void Aim(Bed bed, bool on, Vector3 where, float volume)
        {
            bed.target = on ? volume : 0f;
            if (on) bed.src.transform.position = bed.level < .02f ? where : Vector3.Lerp(bed.src.transform.position, where, .45f);
        }

        void PlayBed(Bed bed)
        {
            if (bed.src.clip == null) { bed.target = bed.level = 0f; return; }
            bed.level = Mathf.MoveTowards(bed.level, bed.target, Time.deltaTime * .35f);
            float volume = bed.level * Ambience;
            if (volume > .004f)
            {
                bed.src.volume = volume;
                if (!bed.src.isPlaying) bed.src.Play();
            }
            else if (bed.src.isPlaying) bed.src.Pause();
        }

        void Distant(Vector3 at)
        {
            float sun = timeOfDay != null ? timeOfDay.SunElevationDeg : 40f;
            bool night = sun < -4f;
            if (night && !wasNight)
            {
                nextFar = Mathf.Min(nextFar, Time.time + Random.Range(20f, 40f));
                firstScream = true;
            }
            wasNight = night;
            if (!night || Time.time < nextFar) return;
            nextFar = Time.time + Random.Range(70f, 170f);
            float angle = Random.value * Mathf.PI * 2f, distance = Random.Range(90f, 150f);
            var from = at + new Vector3(Mathf.Sin(angle) * distance, 6f, Mathf.Cos(angle) * distance);
            if (!firstScream && Random.value < .2f) Far(farCry, from, 1f);
            else if (Far(Pick(screams), from, .8f) > 0f) firstScream = false;
        }

        float Far(AudioClip clip, Vector3 at, float volume)
        {
            if (clip == null || far.isPlaying || Ambience <= 0f) return 0f;
            far.transform.position = at; far.clip = clip;
            far.pitch = Random.Range(.9f, 1.05f);
            far.minDistance = 60f; far.maxDistance = 320f;
            far.volume = volume * Ambience; far.Play();
            LastShot = clip.name; ShotCount++; Played?.Invoke(clip, at, far.pitch, far.volume);
            return clip.length / far.pitch;
        }

        void SurvivorMovement()
        {
            if (body == null || !body.enabled) { runTime = 0f; return; }
            Vector3 at = body.transform.position;
            float dt = Time.deltaTime;
            float distance = Vector3.Distance(at, lastBody);
            lastBody = at;
            if (dt <= 0f || distance > 3f) { runTime = 0f; falling = false; return; }
            float speed = new Vector2(body.Speed, 0f).magnitude;
            runTime = body.Grounded && speed > 4.5f ? runTime + dt : Mathf.Max(0f, runTime - dt * 2f);
            if (runTime >= Mathf.Max(8f, runUntilTired) && Time.time >= nextTired)
            {
                nextTired = Time.time + 90f;
                runTime = 0f;
                Say(VoiceCue.Tired);
            }
            bool wet = WaterAt(at) - at.y > .04f;
            if (!body.Grounded)
            {
                nextFallTop = Mathf.Max(nextFallTop, at.y);
                if (!falling && !wet && nextFallTop - at.y > 3.5f) { falling = true; Say(VoiceCue.Fall); }
            }
            else
            {
                if (falling) Say(VoiceCue.Hush);
                falling = false; nextFallTop = at.y;
            }
            if (wet && falling) { Say(VoiceCue.Hush); falling = false; }
            if (Doing(VoiceCue.Drink) && (at - drankAt).sqrMagnitude > 4f) Say(VoiceCue.Hush);
        }

        public void Scare()
        {
            if (Time.time < nextScare) return;
            nextScare = Time.time + 45f;
            Say(VoiceCue.Fear);
        }

        public void Say(VoiceCue cue)
        {
            if (body == null || !Speak(body.transform, cue)) return;
            if (NetworkPlayer.Local != null) NetworkPlayer.Local.ShareVoice(cue);
        }

        public void Hurt() => Say(VoiceCue.Hurt);
        void OnVoiceHeard(NetworkPlayer who, VoiceCue cue) { if (who != null) Speak(who.transform, cue); }

        bool Speak(Transform who, VoiceCue cue)
        {
            if (!who.TryGetComponent(out SurvivorVoice voice)) voice = who.gameObject.AddComponent<SurvivorVoice>();
            var set = voice.woman ? womanVoice : man;
            AudioClip clip = null; float volume = 0f;
            switch (cue)
            {
                case VoiceCue.Chop: clip = set?.chop; volume = .55f; break;
                case VoiceCue.Tired: clip = set?.tired; volume = .55f; break;
                case VoiceCue.Fear: clip = set?.fear; volume = .6f; break;
                case VoiceCue.Drink: clip = drink; volume = 1f; break;
                case VoiceCue.Fall: clip = set?.fall; volume = .8f; break;
                case VoiceCue.Hurt: clip = set?.hurt; volume = .85f; break;
            }
            if (!voice.Say(cue, clip, volume, Effects, cue == VoiceCue.Drink && body != null && who == body.transform)) return false;
            if (clip != null) { LastShot = clip.name; ShotCount++; Played?.Invoke(clip, who.position, 1f, volume * Effects); }
            return true;
        }

        bool Doing(VoiceCue cue) => body != null && body.TryGetComponent(out SurvivorVoice v) && v.Doing(cue);

        bool FreshWaterAtHand()
        {
            if (body == null || !body.enabled || !body.Grounded || sites == null || Doing(VoiceCue.Drink)) return false;
            var p = body.transform.position;
            for (float r = 0f; r < 2f; r += .9f)
            {
                var q = p + body.transform.forward * r;
                if (sites.Wet(q) && Mathf.Abs(WaterAt(q) - p.y) < 1.2f) return true;
            }
            return false;
        }

        public void Drink()
        {
            if (!CanDrink || body == null) return;
            CanDrink = false; drankAt = body.transform.position;
            Say(VoiceCue.Drink); Drank?.Invoke();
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

        void OnTree(TreeSound state, Vector3 at, float radius)
        {
            if (state != TreeSound.Landed) return;
            bool thick = radius >= trunk.y;
            Shot(Pick(thick ? fallThick : fallYoung), at, thick ? 1f : .7f,
                thick ? 12f : 7f, thick ? 160f : 80f, .92f, 1.04f);
        }

        void OnSwung()
        {
            if (actions != null && actions.LastSwingHadTarget && Random.value < .65f) Say(VoiceCue.Chop);
        }

        float nextScream;
        public void Cannibal(CannibalCue cue, Vector3 at, bool isWoman)
        {
            var mouth = at + Vector3.up * 1.5f;
            var hurt = isWoman ? cannibalHurtWoman : cannibalHurtMan;
            switch (cue)
            {
                case CannibalCue.Hurt: Shot(hurt, mouth, .85f, 5f, 50f, .94f, 1.08f); break;
                case CannibalCue.Death: Shot(isWoman ? cannibalDeathWoman : cannibalDeathMan, mouth, .95f, 6f, 70f, .95f, 1.04f); break;
                case CannibalCue.Effort: Shot(hurt, mouth, .45f, 3f, 25f, .74f, .84f); break;
                case CannibalCue.Steps: Shot(cannibalSteps, at, .55f, 2.5f, 26f, .92f, 1.12f); break;
                case CannibalCue.Scream:
                    if (Time.time < nextScream) break;
                    nextScream = Time.time + 6f;
                    Shot(Pick(screams), mouth, .85f, 12f, 160f, .96f, 1.1f);
                    break;
                // The previous blow recording was a log thud, which was removed.
                case CannibalCue.Blow: break;
            }
        }

        AudioClip Pick(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            int i = Random.Range(0, clips.Length);
            if (lastPick.TryGetValue(clips, out var last) && clips[i] == last) i = (i + 1) % clips.Length;
            return lastPick[clips] = clips[i];
        }

        float Shot(AudioClip clip, Vector3 at, float volume, float near, float reach, float pitchLow, float pitchHigh)
        {
            if (clip == null || Effects <= 0f || ear == null || (at - ear.position).sqrMagnitude > reach * reach) return 0f;
            AudioSource src = null;
            for (int i = 0; i < shots.Length && src == null; i++)
            {
                var candidate = shots[(nextShot + i) % shots.Length];
                if (!candidate.isPlaying) { src = candidate; nextShot = (nextShot + i + 1) % shots.Length; }
            }
            if (src == null) { src = shots[nextShot]; nextShot = (nextShot + 1) % shots.Length; }
            src.transform.position = at; src.clip = clip; src.volume = volume * Effects;
            src.pitch = Random.Range(pitchLow, pitchHigh);
            src.minDistance = near; src.maxDistance = reach; src.time = 0f;
            src.Play();
            LastShot = clip.name; ShotCount++; Played?.Invoke(clip, at, src.pitch, src.volume);
            return clip.length / src.pitch;
        }
    }
}
