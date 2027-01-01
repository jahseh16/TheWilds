using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;
using G = Wilds.CannibalGround;

namespace Wilds
{
    /// <summary>
    /// The cannibals of the island. One component runs them all, as WildlifeField does with the animals:
    ///  - who decides: playing alone, this device (there is no network then); in a room, the host. The others only receive where
    ///    each one is and what it does (CannibalDirector.Net.cs), and the time of day with it;
    ///  - when they come and with whom (this file): patrols of 2 to 4 day and night, and the shaman, who watches alone from
    ///    beside a trunk and comes back later with his people. At most maxActive at once, never in sight and never near the start;
    ///  - what they do once here: CannibalDirector.Packs.cs. How they get there: CannibalGround;
    ///  - the survivor's blows at them: GOLPEAR goes to a cannibal within reach before any tree (PlayerActions.FireOverride).
    /// Nothing is allocated per frame. With a PerfProbe run nobody comes by itself: only Showcase.
    /// </summary>
    public partial class CannibalDirector : MonoBehaviour
    {
        [SerializeField] CannibalType[] types = new CannibalType[0];
        [SerializeField] WildlifeSites sites; [SerializeField] TreeField trees; [SerializeField] TimeOfDay timeOfDay;
        [SerializeField] GameAudio sound; [SerializeField] BuildSystem build; [SerializeField] Inventory inventory;
        [SerializeField] NetworkManager network;
        [Header("How many, and when")]
        [SerializeField, Range(1, 7)] int maxActive = 5;
        [SerializeField, Range(1, 3)] int maxAttackers = 2;
        [Tooltip("Seconds of a game before the first ones come.")] [SerializeField] float grace = 75f;
        [Tooltip("Nobody appears this close to where the survivors start (m).")] [SerializeField] float keepFromStart = 60f;
        [SerializeField] Vector2 patrolDay = new Vector2(180f, 320f), patrolNight = new Vector2(100f, 200f);
        [SerializeField] Vector2 stalkDay = new Vector2(300f, 600f), stalkNight = new Vector2(40f, 110f), comeback = new Vector2(60f, 120f);

        public enum Role { Off, Solo, Host, Client }
        public Role Now { get; private set; }

        /// <summary>A survivor as the cannibals know it.</summary>
        class Prey
        {
            public Transform body; public ulong id; public bool local; public ISurvivorLife life; public PlayerController controller;
            public Vector3 pos, last; public float pace, yaw, noisyUntil, safeUntil; public bool crouched, alive = true;
        }

        readonly List<Prey> preys = new List<Prey>(4);
        readonly List<Cannibal> bodies = new List<Cannibal>();
        Mind[] minds; byte[] lives;
        CannibalGround ground;
        PlayerController scenePlayer; PlayerActions actions; AvatarAnimator avatar; Camera eye;
        float now;                                          // the AI's own clock: stands still while a solo game is paused
        float nextPreys, nextDecision, nextPlan, nextPatrol, nextStalk, comebackAt, nextNight, nextSight, lastScare = -999f, nextBlow, localNoise;
        bool night, nightKnown;

        // ------------------------------------------------------------------ life

        void Awake()
        {
            for (int t = 0; t < types.Length; t++)
                for (int i = 0; i < types[t].pool && types[t].prefab != null; i++)
                {
                    var go = Instantiate(types[t].prefab, transform); go.name = types[t].kind + "_" + i;
                    if (!go.TryGetComponent(out Cannibal c)) c = go.AddComponent<Cannibal>();
                    c.Init(types[t], bodies.Count, sound);
                    bodies.Add(c);
                }
            minds = new Mind[bodies.Count]; lives = new byte[bodies.Count];
            for (int i = 0; i < minds.Length; i++) minds[i] = new Mind { view = bodies[i], type = bodies[i].Type };
        }

        void Start()
        {
            ground = new CannibalGround(sites, trees);
            var menu = NetworkMenu.Instance;
            if (menu != null) PatrolMarkers.Plant(transform, sites, ground, menu.StartPoint);
        }

        void OnEnable()
        {
            if (trees != null) trees.Sounded += OnTree;
            if (build != null) build.Placed += OnPlaced;
        }

        void OnDisable()
        {
            if (trees != null) trees.Sounded -= OnTree;
            if (build != null) build.Placed -= OnPlaced;
            TakePress(null); Listen(null); Clear();
        }

        void OnTree(TreeSound s, Vector3 at, float radius) => localNoise = Time.time + 2.5f;
        void OnPlaced(BuildDef d) => localNoise = Time.time + 2.5f;

        Role FindRole()
        {
            var menu = NetworkMenu.Instance;
            if (menu == null || !menu.Playing) return Role.Off;
            if (network != null && network.IsListening) return network.IsServer ? Role.Host : Role.Client;
            return menu.Online ? Role.Off : Role.Solo;
        }

        void Update()
        {
            Listen(network != null && network.isActiveAndEnabled && network.IsListening ? network.CustomMessagingManager : null);
            if (showing) return;
            var role = FindRole();
            if (role != Now)
            {
                Now = role; Clear();
                nextPatrol = now + grace + Random.Range(0f, 40f); nextStalk = now + grace + Random.Range(20f, 60f); comebackAt = -1f;
            }
            if (Now == Role.Off) return;
            if (Time.time >= nextNight) { nextNight = Time.time + 0.5f; ReadNight(); }
            if (Time.time >= nextPreys) { nextPreys = Time.time + 0.5f; FindPreys(); }
            for (int i = 0; i < preys.Count; i++) Follow(preys[i]);

            if (Now == Role.Client) { ClientTick(); }
            else
            {
                bool paused = Now == Role.Solo && NetworkMenu.Instance.Paused;       // alone, the pause really stops them
                if (!paused)
                {
                    now += Time.deltaTime;
                    if (now >= nextDecision)
                    {
                        nextDecision = now + 0.2f;
                        for (int i = packs.Count - 1; i >= 0; i--) Decide(packs[i], 0.2f);
                        Bury();
                    }
                    if (now >= nextPlan) { nextPlan = now + 1f; Plan(); }
                    for (int i = 0; i < minds.Length; i++) if (minds[i].pack != null && !minds[i].dead) Drive(minds[i], Time.deltaTime);
                }
                if (Now == Role.Host) HostTick();
            }
            if (Time.time >= nextSight) { nextSight = Time.time + 0.2f; Fright(); }
        }

        void ReadNight()
        {
            bool n = timeOfDay != null && timeOfDay.SunElevationDeg < -4f;
            if (nightKnown && n == night) return;
            if (nightKnown && n && Now != Role.Client) nextStalk = Mathf.Min(nextStalk, now + Random.Range(stalkNight.x, stalkNight.y));       // his hour
            night = n; nightKnown = true;
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Active) bodies[i].SetNight(night);
        }

        void Clear()
        {
            packs.Clear(); preys.Clear();
            for (int i = 0; i < bodies.Count; i++) { if (bodies[i] != null) bodies[i].Vanish(); if (minds != null) { minds[i].pack = null; minds[i].dead = false; } }
        }

        public int ActiveCount { get { int n = 0; for (int i = 0; i < bodies.Count; i++) if (bodies[i].Active && !bodies[i].Dead) n++; return n; } }
        public IReadOnlyList<Cannibal> Bodies => bodies;

        // ------------------------------------------------------------------ survivors

        void FindPreys()
        {
            if (eye == null) eye = Camera.main;
            for (int i = preys.Count - 1; i >= 0; i--) if (preys[i].body == null || !preys[i].body.gameObject.activeInHierarchy) preys.RemoveAt(i);
            if (Now == Role.Solo)
            {
                if (scenePlayer == null) scenePlayer = FindAnyObjectByType<PlayerController>();
                if (scenePlayer != null) Know(scenePlayer.transform, 0, true);
            }
            else
                for (int i = 0; i < NetworkPlayer.All.Count; i++)
                {
                    var p = NetworkPlayer.All[i];
                    if (p != null && p.IsSpawned && p.NetworkManager == network) Know(p.transform, p.OwnerClientId, p.IsOwner);
                }
        }

        void Know(Transform body, ulong id, bool local)
        {
            for (int i = 0; i < preys.Count; i++) if (preys[i].body == body) { if (preys[i].life == null) preys[i].life = body.GetComponent<ISurvivorLife>(); return; }
            preys.Add(new Prey { body = body, id = id, local = local, life = body.GetComponent<ISurvivorLife>(), controller = body.GetComponent<PlayerController>(), pos = body.position, last = body.position, yaw = body.eulerAngles.y, safeUntil = now + 5f });
            if (!local) return;
            avatar = body.GetComponent<AvatarAnimator>();
            TakePress(body.GetComponent<PlayerActions>());
        }

        void Follow(Prey p)
        {
            if (p.body == null) return;
            p.pos = p.body.position;
            float dt = Time.deltaTime, moved = G.Flat(p.pos - p.last).magnitude; p.last = p.pos;
            if (dt > 0f && moved < 3f) p.pace = Mathf.Lerp(p.pace, moved / dt, 1f - Mathf.Exp(-5f * dt));
            bool alive = p.life == null || p.life.Alive;
            if (alive && !p.alive) p.safeUntil = now + 6f;       // just back from the dead
            p.alive = alive;
            if (p.local)
            {
                if (eye != null) p.yaw = eye.transform.eulerAngles.y;
                p.crouched = p.controller != null && p.controller.Crouching;
                if (Time.time < localNoise) p.noisyUntil = now + 2f;
            }
            else if (watchers.TryGetValue(p.id, out var w)) { p.yaw = w.yaw; p.crouched = w.crouched; if (w.noisy && Time.time - w.at < 1.5f) p.noisyUntil = now + 2f; }
            else p.yaw = p.body.eulerAngles.y;
        }

        float HalfView(Prey p) => p.local && eye != null ? Mathf.Atan(Mathf.Tan(eye.fieldOfView * 0.5f * Mathf.Deg2Rad) * eye.aspect) * Mathf.Rad2Deg : 50f;

        /// <summary>Somebody could see this place on the screen: inside the view, and no hill in between.</summary>
        bool InView(Vector3 at, float margin = 10f)
        {
            for (int i = 0; i < preys.Count; i++)
            {
                var to = G.Flat(at - preys[i].pos);
                if (to.sqrMagnitude > 110f * 110f) continue;
                if (to.sqrMagnitude < 12f * 12f) return true;
                if (Mathf.Abs(Mathf.DeltaAngle(G.Yaw(to), preys[i].yaw)) < HalfView(preys[i]) + margin && ground.Sees(preys[i].pos + Vector3.up * 1.7f, at + Vector3.up * 1.7f)) return true;
            }
            return false;
        }

        /// <summary>This survivor has it near the centre of the view.</summary>
        bool LookedAt(Prey p, Vector3 at, float reach = 70f)
        {
            var to = G.Flat(at - p.pos);
            return to.sqrMagnitude < reach * reach && Mathf.Abs(Mathf.DeltaAngle(G.Yaw(to), p.yaw)) < 15f && ground.Sees(p.pos + Vector3.up * 1.6f, at + Vector3.up * 1.6f) && ground.Unhidden(p.pos, at);
        }

        float Nearest(Vector3 at) { float best = float.MaxValue; for (int i = 0; i < preys.Count; i++) best = Mathf.Min(best, G.Flat(preys[i].pos - at).magnitude); return best; }

        Prey Anyone()
        {
            int n = 0; Prey pick = null;
            for (int i = 0; i < preys.Count; i++) if (preys[i].alive && now >= preys[i].safeUntil && Random.Range(0, ++n) == 0) pick = preys[i];
            return pick;
        }

        // ------------------------------------------------------------------ who comes, and when

        int Alive { get { int n = 0; for (int i = 0; i < minds.Length; i++) if (minds[i].pack != null && !minds[i].dead) n++; return n; } }
        bool Here(bool stalkers) { for (int i = 0; i < packs.Count; i++) if (packs[i].stalker == stalkers) return true; return false; }

        void Plan()
        {
            if (preys.Count == 0) return;
            if (comebackAt > 0f && !night) comebackAt = -1f;                               // dawn: he does not return
            if (comebackAt > 0f && now >= comebackAt && !Here(false)) { if (Call(true, true)) comebackAt = -1f; else comebackAt = now + 8f; return; }
            if (now >= nextPatrol && !Here(false) && !Coming) { if (Call(false)) nextPatrol = float.MaxValue; else nextPatrol = now + 10f; return; }
            if (now >= nextStalk && !Here(true) && comebackAt < 0f)
            {
                // he comes to whoever works: an axe or a building heard a moment ago. At night he also comes just to look
                bool busy = false; for (int i = 0; i < preys.Count; i++) busy |= now < preys[i].noisyUntil + 20f;
                if (!busy && (!night || Random.value > 0.08f)) return;
                if (Call(true)) nextStalk = float.MaxValue; else nextStalk = now + 6f;
            }
        }

        bool Coming => comebackAt > 0f && comebackAt - now < 30f;                             // he is about to return: no patrol in between

        /// <summary>Brings a patrol, the shaman alone, or the shaman with his people. False when there is no good place now.</summary>
        public bool Call(bool stalker, bool withPack = false)
        {
            var p = Anyone();
            int room = maxActive - Alive;
            if (p == null || room < (stalker && !withPack ? 1 : stalker ? 3 : 2)) return false;
            var k = new Pack { prey = p, stalker = stalker, since = now, contact = now };
            if (stalker && !withPack)
            {
                if (Free(CannibalKind.Shaman) == null || !Lookout(p, out var post)) return false;
                k.mode = Mode.Watch; k.patience = Random.Range(55f, 95f);
                k.head = Enter(k, CannibalKind.Shaman, post, G.Yaw(p.pos - post));
                packs.Add(k); return true;
            }
            if (stalker && Free(CannibalKind.Shaman) == null) return false;
            if (!Entrance(p, 48f, 75f, out var at)) return false;
            float facing = G.Yaw(p.pos - at);
            int more;
            if (stalker) { k.head = Enter(k, CannibalKind.Shaman, at, facing); more = Random.Range(2, 5); }
            else if (Random.value < 0.5f && Free(CannibalKind.Leader) != null) { k.head = Enter(k, CannibalKind.Leader, at, facing); more = Random.Range(1, 4); }
            else more = Random.Range(2, 5);
            more = Mathf.Min(more, room - k.men.Count);
            for (int i = 0; i < more; i++)
            {
                // the man and the woman go together
                var kind = (i & 1) == 0 ? CannibalKind.Normal : CannibalKind.Woman;
                if (Free(kind) == null) kind = kind == CannibalKind.Normal ? CannibalKind.Woman : CannibalKind.Normal;
                if (Free(kind) == null) break;
                for (int a = 0; a < 8; a++)
                {
                    var q = at + G.Dir(Random.value * 360f) * Random.Range(1.6f, 3f + a * 0.4f);
                    if (!ground.Snap(ref q) || ground.Trunk(q, 0.9f, out _) || InView(q)) continue;
                    Enter(k, kind, q, facing); break;
                }
            }
            if (k.men.Count == 0) return false;
            k.size = k.men.Count; k.wanted = facing;
            packs.Add(k);
            if (stalker) Turn(k, Mode.Menace);               // now that everybody is here: each one gets its place
            return true;
        }

        /// <summary>Somewhere to come from: on walkable ground, out of everybody's sight, away from the start, and with a way to the survivor.</summary>
        bool Entrance(Prey p, float min, float max, out Vector3 at)
        {
            at = default; float best = 0.66f; var menu = NetworkMenu.Instance;
            for (int i = 0; i < 28; i++)
            {
                var q = p.pos + G.Dir(Random.value * 360f) * Random.Range(min, max);
                if (!ground.Snap(ref q) || Nearest(q) < min - 2f || ground.Trunk(q, 1.3f, out _)) continue;
                if (menu != null && G.Flat(q - menu.StartPoint).sqrMagnitude < keepFromStart * keepFromStart) continue;
                float way = ground.Way(q, p.pos);
                if (way <= best || InView(q)) continue;
                best = way; at = q;
                if (way >= 0.99f) break;
            }
            return best > 0.66f;
        }

        /// <summary>Beside a trunk 35 to 45 m away, out of sight at this moment, on the side that looks at the survivor.</summary>
        bool Lookout(Prey p, out Vector3 at)
        {
            at = default;
            for (int i = 0; i < 40; i++)
            {
                var q = p.pos + G.Dir(Random.value * 360f) * Random.Range(35f, 45f);
                if (!ground.Trunk(q, 7f, out var trunk)) continue;
                var to = G.Flat(p.pos - trunk).normalized; var side = new Vector3(to.z, 0f, -to.x) * (Random.value < 0.5f ? 1f : -1f);
                q = trunk + side * 1.5f + to * 2.1f;                    // in front of the low branches, which would hide him
                if (!ground.Snap(ref q) || Nearest(q) < 33f || InView(q) || !ground.Sees(q + Vector3.up * 1.6f, p.pos + Vector3.up * 1.6f)) continue;
                if (i < 28 && !ground.Unhidden(p.pos, q)) continue;          // better where he can be discovered
                at = q; return true;
            }
            return false;
        }

        /// <summary>A body of this kind that nobody uses; if there is none, one of its dead that nobody is looking at.</summary>
        Mind Free(CannibalKind kind)
        {
            Mind corpse = null;
            for (int i = 0; i < minds.Length; i++)
            {
                if (minds[i].type.kind != kind) continue;
                if (minds[i].pack == null && !minds[i].dead) return minds[i];
                if (minds[i].dead && !InView(minds[i].pos)) corpse = minds[i];
            }
            return corpse;
        }

        Mind Enter(Pack k, CannibalKind kind, Vector3 at, float yaw)
        {
            var m = Free(kind); int slot = m.view.Slot;
            if (m.dead) Remove(m);
            m.Reset(k, at, yaw, now);
            k.men.Add(m);
            m.view.Appear(at, yaw, ++lives[slot], night, false);
            return m;
        }

        void Remove(Mind m)
        {
            if (m.pack != null) m.pack.men.Remove(m);
            m.pack = null; m.dead = false; m.view.Vanish();
        }

        void Bury()
        {
            for (int i = 0; i < minds.Length; i++)
            {
                var m = minds[i];
                if (m.dead && (now - m.diedAt > 90f || (now - m.diedAt > 20f && !InView(m.pos)))) Remove(m);
            }
        }

        void EndPack(Pack k)
        {
            packs.Remove(k);
            if (k.stalker && k.mode == Mode.Hide && night && k.head != null && !k.head.dead) { comebackAt = now + Random.Range(comeback.x, comeback.y); nextStalk = comebackAt + 120f; return; }
            if (k.stalker) { var r = night ? stalkNight : stalkDay; nextStalk = now + Random.Range(r.x, r.y) * (k.head != null && k.head.dead ? 3f : 1.5f); }
            else { var r = night ? patrolNight : patrolDay; nextPatrol = now + Random.Range(r.x, r.y); }
        }

        // ------------------------------------------------------------------ this device's survivor

        void TakePress(PlayerActions a)
        {
            if (actions != null && actions.FireOverride == (System.Func<bool, bool>)Press) actions.FireOverride = null;
            actions = a;
            if (actions != null) actions.FireOverride = Press;
        }

        const float Reach = 2.5f;

        /// <summary>GOLPEAR with a cannibal in front: the blow is for it. True = the press is used up.</summary>
        bool Press(bool pressed)
        {
            if (!pressed || Now == Role.Off) return false;
            Prey me = null; for (int i = 0; i < preys.Count; i++) if (preys[i].local) me = preys[i];
            if (me == null) return false;
            if (!me.alive) return true;
            bool spear = inventory != null && inventory.State.Equipped == Gameplay.ItemId.Spear;
            float reach = spear ? 3.25f : Reach;
            var c = InFront(me.body, reach);
            if (c == null) return false;
            if (Time.time < nextBlow) return true;
            nextBlow = Time.time + 0.55f;
            bool axe = inventory != null && inventory.State.CanChop;
            int damage = inventory != null ? inventory.State.Damage : 8;
            if (avatar != null) avatar.Strike(axe);
            StartCoroutine(Land(me, damage, reach));
            return true;
        }

        System.Collections.IEnumerator Land(Prey me, int damage, float reach)
        {
            yield return new WaitForSeconds(0.22f);          // the arm gets there
            if (me.body == null || !me.alive) yield break;
            var c = InFront(me.body, reach + 0.5f);
            if (c == null) yield break;
            if (Now == Role.Client) SendBlow(c, damage); else Wound(c.Slot, c.Life, damage, me);
        }

        Cannibal InFront(Transform who, float reach)
        {
            Cannibal best = null; float bd = reach;
            for (int i = 0; i < bodies.Count; i++)
            {
                var c = bodies[i];
                if (!c.Active || c.Dead) continue;
                var to = c.transform.position - who.position;
                if (Mathf.Abs(to.y) > 1.8f) continue;
                float d = G.Flat(to).magnitude;
                if (d < bd && (d < 0.9f || Vector3.Angle(G.Flat(to), who.forward) < 65f)) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>The sting of seeing them standing there, staring. Each device plays its own.</summary>
        void Fright()
        {
            if (sound == null || Time.time - lastScare < 100f) return;
            for (int i = 0; i < preys.Count; i++)
            {
                if (!preys[i].local || !preys[i].alive) continue;
                for (int b = 0; b < bodies.Count; b++)
                    if (bodies[b].Active && !bodies[b].Dead && bodies[b].Menacing && bodies[b].OnScreen && LookedAt(preys[i], bodies[b].transform.position, 30f)) { lastScare = Time.time; sound.Scare(); return; }
            }
        }

        // ------------------------------------------------------------------ measuring

        bool showing; int shownCount;

        /// <summary>PerfProbe: n cannibals (the heaviest mix first: leader with torch, shaman with candle) in front of the camera, playing
        /// their clips in place, to measure what drawing and animating them costs. 0 puts them away.</summary>
        public void Showcase(Transform cam, int n)
        {
            Clear(); showing = n > 0;
            if (!showing) return;
            bool dark = timeOfDay != null && timeOfDay.SunElevationDeg < -4f; int done = 0;
            var order = new[] { CannibalKind.Leader, CannibalKind.Shaman, CannibalKind.Normal, CannibalKind.Woman, CannibalKind.Normal, CannibalKind.Woman, CannibalKind.Normal };
            for (int o = 0; o < order.Length && done < n; o++)
                for (int i = 0; i < bodies.Count; i++)
                {
                    if (bodies[i].Active || bodies[i].Type.kind != order[o]) continue;
                    var p = cam.position + Quaternion.Euler(0f, (done - (n - 1) * 0.5f) * 9f, 0f) * G.Flat(cam.forward).normalized * (8f + (done & 1) * 3f);
                    ground.Snap(ref p);
                    bodies[i].Appear(p, G.Yaw(cam.position - p), ++lives[i], dark, false); done++; break;
                }
        }

#if UNITY_EDITOR
        public void Configure(CannibalType[] t, WildlifeSites s, TreeField f, TimeOfDay d, GameAudio a, BuildSystem b, Inventory i, NetworkManager n)
        { types = t; sites = s; trees = f; timeOfDay = d; sound = a; build = b; inventory = i; network = n; }
#endif
    }
}
