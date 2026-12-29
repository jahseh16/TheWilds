using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Wilds
{
    public enum AnimalCall { Idle, Alarm, Chase }

    /// <summary>
    /// Animals of both islands, from a small fixed pool (at most maxActive alive at once). They live in fixed territories
    /// (WildlifeSites, baked in the editor): deer in herds of 4-5 with one stag, wolves in packs of 2-3 at night, foxes alone
    /// or in pairs, rabbits scattered. A territory wakes up when the survivor is closer than activateDistance, always at a
    /// distance or out of view, and its animals go back to the pool past despawnDistance.
    /// Behaviour is a light state machine run by this one component for every animal (no per-animal MonoBehaviour, no
    /// allocation per frame): idle, graze and wander round the group's centre; when one is startled the whole group flees the
    /// same way; predators (the wolf, only out at night) chase instead and snap when close. Movement is kinematic on the
    /// height of the terrain tile under the animal; trunks are avoided with the tree field's chunk index (trees only have
    /// colliders close to the player, so a NavMesh would not see them), rivers, pools, sea and cliffs by testing the ground ahead.
    /// Each species' Animator controller (built by Phase4Fauna) has the states Idle, Eat, Walk, Run, Attack.
    /// </summary>
    public class WildlifeField : MonoBehaviour
    {
        [Serializable]
        public class Species
        {
            public string name;
            public GameObject prefab;                       // root (moved here) -> Visual (half turn: the models look towards -Z) -> Model (scaled, Animator, one SkinnedMeshRenderer)
            public float walkSpeed = 1.3f, runSpeed = 7f;   // m/s
            public float walkClipSpeed = 1.3f, runClipSpeed = 7f;   // m/s the clips look right at, animator speed 1
            public bool day = true, night;
            public bool predator;                           // chases the survivor (only while it is night)
            public int maxAlive = 1;                        // pool size
            public float turnRate = 150f;                   // deg/s
            public float bodyLength = 1.5f;                 // m, for the look-ahead
            public float fleeDistance = 12f;                // m
        }

        public Species[] species;
        public WildlifeSites sites;
        public Transform player;
        public Camera viewCamera;
        public TreeField trees;
        public TimeOfDay timeOfDay;
        public int maxActive = 10;
        public float activateDistance = 90f, despawnDistance = 105f;
        public float hiddenSpawnMin = 30f;                  // m: closer than this a territory never wakes up
        public float viewSpawnMin = 70f;                    // m: in front of the camera only this far away (rabbits: half)
        public float restSeconds = 90f;                     // an abandoned territory stays empty this long
        public float chaseDistance = 28f, giveUpDistance = 45f, attackDistance = 1.8f;
        public float minGroundHeight = 1.2f;                // m above sea level: nothing on the wet sand or in the water
        public float maxSlope = 32f;                        // deg
        public float spawnInterval = 0.6f;                  // s between spawn/recycle passes

        public int ActiveCount { get; private set; }
        public int VisibleCount { get; private set; }
        /// <summary>An animal calls (GameAudio plays it): species name, where, why.</summary>
        public event Action<string, Vector3, AnimalCall> Called;

        enum Mode { Idle, Eat, Walk, Flee, Chase, Attack }
        static readonly int IdleId = Animator.StringToHash("Idle"), EatId = Animator.StringToHash("Eat"),
            WalkId = Animator.StringToHash("Walk"), RunId = Animator.StringToHash("Run"), AttackId = Animator.StringToHash("Attack");
        static readonly float[] Detours = { 35f, -35f, 70f, -70f, 110f, -110f, 150f, -150f, 180f };

        class Animal
        {
            public GameObject go; public Transform t; public Animator anim; public Renderer rend; public int sp;
            public bool alive; public Mode mode; public float timer, heading, wanted, speed, nextSteer; public int shown;
            public Group group; public float bias, detour, detourHeading;
        }

        /// <summary>The animals of one territory: they keep near one centre and share their alarm (one group object per site).</summary>
        class Group
        {
            public Vector3 home, centre; public float roam, nextMove, alarmUntil, awayHeading, nextCall, sleepUntil; public int alive;
        }

        struct Tile { public Terrain terrain; public TerrainData data; public Vector3 pos, size; }

        Animal[] pool;
        int[] alivePerSpecies;
        Group[] groups;
        Group showcase;
        Tile[] tiles = new Tile[0];
        int deer = -1, stag = -1, fox = -1, wolf = -1, rabbit = -1;
        float nextPass;
        bool hold;                                          // PerfProbe showcase: animals stay where they were put

        void Awake()
        {
            int n = 0;
            foreach (var s in species) n += Mathf.Max(0, s.maxAlive);
            pool = new Animal[n];
            alivePerSpecies = new int[species.Length];
            int k = 0;
            for (int s = 0; s < species.Length; s++)
            {
                switch (species[s].name) { case "Deer": deer = s; break; case "Stag": stag = s; break; case "Fox": fox = s; break; case "Wolf": wolf = s; break; case "Rabbit": rabbit = s; break; }
                for (int c = 0; c < species[s].maxAlive; c++)
                {
                    var go = Instantiate(species[s].prefab, transform);
                    go.name = species[s].name + "_" + c;
                    go.SetActive(false);
                    pool[k++] = new Animal { go = go, t = go.transform, anim = go.GetComponentInChildren<Animator>(), rend = go.GetComponentInChildren<Renderer>(), sp = s };
                }
            }
            showcase = new Group();
            groups = new Group[sites != null ? sites.positions.Length : 0];
            for (int i = 0; i < groups.Length; i++)
                groups[i] = new Group { home = sites.positions[i], centre = sites.positions[i], roam = sites.kinds[i] == SiteKind.Rabbit ? 9f : 7f };
        }

        void Start()
        {
            var all = Terrain.activeTerrains;
            tiles = new Tile[all.Length];
            for (int i = 0; i < all.Length; i++)
                tiles[i] = new Tile { terrain = all[i], data = all[i].terrainData, pos = all[i].transform.position, size = all[i].terrainData.size };
            if (viewCamera == null) viewCamera = Camera.main;
        }

        bool Night => timeOfDay != null && timeOfDay.SunElevationDeg < -4f;
        bool Allowed(Species s, bool night) => night ? s.night : s.day;

        void Update()
        {
            if (player == null || tiles.Length == 0) return;
            float dt = Time.deltaTime;
            bool night = Night;
            if (Time.time >= nextPass && !hold)
            {
                nextPass = Time.time + spawnInterval;
                Recycle(night);
                WakeOne(night);
            }
            int visible = 0;
            Vector3 pp = player.position;
            for (int i = 0; i < pool.Length; i++)
            {
                var a = pool[i];
                if (!a.alive) continue;
                Think(a, pp, night, dt);
                Move(a, dt);
                if (a.rend != null && a.rend.isVisible) visible++;
            }
            VisibleCount = visible;
        }

        // ------------------------------------------------------------------ pool

        void Recycle(bool night)
        {
            Vector3 pp = player.position;
            for (int i = 0; i < pool.Length; i++)
            {
                var a = pool[i];
                if (!a.alive) continue;
                float d = Flat(a.t.position - pp).magnitude;
                bool outOfHours = !Allowed(species[a.sp], night) && d > 30f && (a.rend == null || !a.rend.isVisible);
                if (d > despawnDistance || outOfHours) Release(a);
            }
        }

        /// <summary>Fills the nearest empty territory in range whose animals fit in what is left of the pool.</summary>
        void WakeOne(bool night)
        {
            Vector3 pp = player.position;
            int best = -1; float bd = activateDistance;
            for (int i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                if (g.alive > 0 || Time.time < g.sleepUntil) continue;
                var to = Flat(g.home - pp);
                float d = to.magnitude;
                if (d >= bd || d < hiddenSpawnMin) continue;
                if (d < (sites.kinds[i] == SiteKind.Rabbit ? viewSpawnMin * 0.5f : viewSpawnMin) && InView(to)) continue;
                if (!Fits(i, night)) continue;
                best = i; bd = d;
            }
            if (best >= 0) Wake(best, night);
        }

        // what lives in territory i at this hour: a species, how many at least and at most
        void Who(int i, bool night, out int sp, out int min, out int max)
        {
            sp = -1; min = max = 1;
            switch (sites.kinds[i])
            {
                case SiteKind.DeerHerd: sp = deer; min = 3; max = 4; break;                      // plus the stag
                case SiteKind.Hunters:
                    if (night && (i & 1) == 0) { sp = wolf; min = 2; max = 3; }
                    else { sp = fox; min = 1; max = 2; }
                    break;
                default: sp = rabbit; break;
            }
        }

        bool Fits(int i, bool night)
        {
            Who(i, night, out int sp, out int min, out _);
            if (sp < 0 || !Allowed(species[sp], night)) return false;
            int lead = sites.kinds[i] == SiteKind.DeerHerd && stag >= 0 ? 1 : 0;
            if (lead > 0 && alivePerSpecies[stag] >= species[stag].maxAlive) return false;
            return species[sp].maxAlive - alivePerSpecies[sp] >= min && maxActive - ActiveCount >= min + lead;
        }

        void Wake(int i, bool night)
        {
            var g = groups[i];
            Who(i, night, out int sp, out int min, out int max);
            g.centre = g.home; g.alarmUntil = 0f; g.nextMove = Time.time + Random.Range(15f, 30f); g.nextCall = Time.time + Random.Range(8f, 40f);
            float facing = Random.value * 360f;
            if (sites.kinds[i] == SiteKind.DeerHerd && stag >= 0) Place(stag, g, 0f, facing);
            int n = Mathf.Min(Random.Range(min, max + 1), maxActive - ActiveCount);
            for (int k = 0; k < n; k++) Place(sp, g, max > 1 ? 5.5f : 0f, facing + Random.Range(-60f, 60f));
            g.sleepUntil = Time.time + restSeconds;                                               // an unlucky one that found no room also waits
        }

        void Place(int s, Group g, float radius, float heading)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float r = radius <= 0f ? attempt * 0.6f : Random.Range(1.8f, radius + attempt * 0.4f);
                var p = g.home + Dir(Random.value * 360f) * r;
                if (!Ground(ref p) || (trees != null && trees.NearestTrunk(p, 1.2f, out _)) || Crowded(p, species[s].bodyLength)) continue;
                Activate(s, p, heading, g);
                return;
            }
        }

        bool Crowded(Vector3 p, float gap)
        {
            for (int i = 0; i < pool.Length; i++) if (pool[i].alive && Flat(pool[i].t.position - p).sqrMagnitude < gap * gap) return true;
            return false;
        }

        Animal Free(int s)
        {
            for (int i = 0; i < pool.Length; i++) if (pool[i].sp == s && !pool[i].alive) return pool[i];
            return null;
        }

        void Activate(int s, Vector3 p, float heading, Group g)
        {
            var a = Free(s);
            if (a == null) return;
            a.alive = true; alivePerSpecies[s]++; ActiveCount++;
            a.group = g; g.alive++;
            a.bias = Random.Range(-12f, 12f);
            a.heading = a.wanted = heading; a.speed = 0f; a.shown = 0; a.nextSteer = a.detour = 0f;
            a.t.SetPositionAndRotation(p, Quaternion.Euler(0f, heading, 0f));
            a.go.SetActive(true);
            SetMode(a, Random.value < 0.6f ? Mode.Eat : Mode.Idle);
        }

        void Release(Animal a)
        {
            if (!a.alive) return;
            a.alive = false; alivePerSpecies[a.sp]--; ActiveCount--;
            if (--a.group.alive == 0) a.group.sleepUntil = Time.time + restSeconds;
            a.go.SetActive(false);
        }

        /// <summary>Removes every animal (PerfProbe, and when the field is switched off).</summary>
        public void ReleaseAll()
        {
            hold = false;
            if (pool == null) return;
            for (int i = 0; i < pool.Length; i++) Release(pool[i]);
        }

        void OnDisable() => ReleaseAll();

        /// <summary>PerfProbe: the whole pool up to maxActive (the worst case: a herd, a pack and rabbits) in front of the
        /// camera, 14-30 m away, kept there (they still play their clips in place), to measure what drawing and animating them costs.</summary>
        public void ShowcaseInView(Transform cam)
        {
            ReleaseAll();
            hold = true;
            var f = Flat(cam.forward).normalized;
            showcase.alive = 0;
            for (int i = 0; i < pool.Length && ActiveCount < maxActive; i++)
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    var p = cam.position + Quaternion.Euler(0f, Random.Range(-24f, 24f), 0f) * f * Random.Range(14f, 30f);
                    if (!Ground(ref p) || Crowded(p, 1.2f)) continue;
                    Activate(pool[i].sp, p, Random.value * 360f, showcase);
                    break;
                }
        }

        // ------------------------------------------------------------------ behaviour

        void SetMode(Animal a, Mode m)
        {
            a.mode = m;
            switch (m)
            {
                case Mode.Idle: a.timer = Random.Range(2f, 5f); break;
                case Mode.Eat: a.timer = Random.Range(3f, 8f); break;
                case Mode.Walk:
                    a.timer = Random.Range(3f, 8f);
                    // strays come back to the group, the others wander
                    var back = Flat(a.group.centre - a.t.position);
                    a.wanted = !hold && back.sqrMagnitude > a.group.roam * a.group.roam ? Yaw(back) + Random.Range(-25f, 25f) : a.heading + Random.Range(-90f, 90f);
                    break;
                case Mode.Flee: a.timer = Random.Range(4f, 6f); break;
                case Mode.Attack: a.timer = 1.2f; break;
            }
        }

        /// <summary>One animal is startled: the whole group hears it and runs the same way, away from the survivor.</summary>
        void Alarm(Animal a, Vector3 pp)
        {
            var g = a.group;
            if (Time.time >= g.alarmUntil) Called?.Invoke(species[a.sp].name, a.t.position, AnimalCall.Alarm);
            g.alarmUntil = Time.time + 2f;
            g.awayHeading = Yaw(a.t.position - pp);
        }

        void Think(Animal a, Vector3 pp, bool night, float dt)
        {
            var s = species[a.sp]; var g = a.group;
            var to = Flat(pp - a.t.position);
            float d = to.magnitude;
            float towards = Yaw(to);
            bool hunting = s.predator && night && !hold;

            if (hunting)
            {
                if (a.mode == Mode.Attack) { a.timer -= dt; a.wanted = towards; if (a.timer <= 0f) SetMode(a, d < attackDistance ? Mode.Attack : Mode.Chase); }
                else if (d < attackDistance) SetMode(a, Mode.Attack);
                else if (d < chaseDistance || (d < giveUpDistance && (a.mode == Mode.Chase || Time.time < g.alarmUntil)))   // the pack hunts together
                {
                    if (d < chaseDistance)
                    {
                        if (Time.time >= g.alarmUntil) Called?.Invoke(s.name, a.t.position, AnimalCall.Chase);
                        g.alarmUntil = Time.time + 2f;
                    }
                    a.mode = Mode.Chase; a.wanted = towards + (d > 6f ? a.bias * 1.5f : 0f);
                }
                else if (a.mode == Mode.Chase) { g.centre = a.t.position; SetMode(a, Mode.Walk); }
            }
            else if (!hold)
            {
                if (d < s.fleeDistance) Alarm(a, pp);
                if (Time.time < g.alarmUntil && a.mode != Mode.Flee) SetMode(a, Mode.Flee);
            }

            switch (a.mode)
            {
                case Mode.Flee:
                    a.wanted = g.awayHeading + a.bias;
                    a.timer -= dt;
                    if (a.timer <= 0f && d > s.fleeDistance * 2f) { g.centre = a.t.position; g.nextMove = Time.time + 20f; SetMode(a, Mode.Walk); }
                    break;
                case Mode.Idle:
                case Mode.Eat:
                case Mode.Walk:
                    a.timer -= dt;
                    if (a.timer <= 0f)
                    {
                        float r = Random.value;
                        SetMode(a, r < 0.45f ? Mode.Walk : r < 0.8f ? Mode.Eat : Mode.Idle);
                    }
                    if (hold) break;
                    if (Time.time >= g.nextMove)                                   // the group drifts to another spot of its territory
                    {
                        g.nextMove = Time.time + Random.Range(20f, 45f);
                        var c = g.home + Dir(Random.value * 360f) * Random.Range(2f, 14f);
                        if (Ground(ref c)) g.centre = c;
                    }
                    if (Time.time >= g.nextCall)
                    {
                        g.nextCall = Time.time + Random.Range(35f, 90f);
                        Called?.Invoke(s.name, a.t.position, AnimalCall.Idle);
                    }
                    break;
            }

            float target = hold ? 0f : a.mode == Mode.Walk ? s.walkSpeed : (a.mode == Mode.Flee || a.mode == Mode.Chase) ? s.runSpeed : 0f;
            a.speed = Mathf.MoveTowards(a.speed, target, (target > a.speed ? 6f : 10f) * dt);

            // steering: the first free way ahead (trunks from the tree index; rivers, sea and cliffs from the ground), a few times a second
            if (target > 0f && Time.time >= a.nextSteer)
            {
                a.nextSteer = Time.time + 0.15f;
                float look = Mathf.Max(s.bodyLength, a.speed * 0.6f);
                if (!Open(a.t.position, a.heading, look))
                    for (int k = 0; k < Detours.Length; k++)
                    {
                        // when fleeing or chasing the detour is taken from where it wants to go, so it runs along the bank and not back
                        float way = (a.mode == Mode.Walk ? a.heading : a.wanted) + Detours[k];
                        if (!Open(a.t.position, way, look)) continue;
                        a.wanted = way; a.nextSteer = Time.time + 0.45f; a.timer = Mathf.Max(a.timer, 0.6f);
                        a.detour = Time.time + 0.45f; a.detourHeading = way;
                        break;
                    }
            }
            if (Time.time < a.detour) a.wanted = a.detourHeading;                  // held over what the state machine asks for
            float turn = s.turnRate * (a.speed > s.walkSpeed * 1.5f ? 1.6f : 1f) * dt;
            a.heading = Mathf.MoveTowardsAngle(a.heading, a.wanted, turn);

            int state = a.mode == Mode.Attack ? AttackId
                      : a.speed > s.walkSpeed * 1.6f ? RunId
                      : a.speed > 0.15f || (hold && a.mode == Mode.Walk) ? WalkId
                      : a.mode == Mode.Eat ? EatId : IdleId;
            if (a.anim != null)
            {
                if (state != a.shown) { a.anim.CrossFadeInFixedTime(state, 0.25f); a.shown = state; }
                a.anim.speed = state == WalkId && a.speed > 0.15f ? Mathf.Clamp(a.speed / s.walkClipSpeed, 0.6f, 1.6f)
                             : state == RunId ? Mathf.Clamp(a.speed / s.runClipSpeed, 0.6f, 1.5f) : 1f;
            }
        }

        /// <summary>Nothing in the way of an animal that goes from p this far in this direction.</summary>
        bool Open(Vector3 p, float heading, float look)
        {
            var fwd = Dir(heading);
            var half = p + fwd * (look * 0.5f); var ahead = p + fwd * look;
            if (!Ground(ref half) || !Ground(ref ahead)) return false;
            return trees == null || !trees.NearestTrunk(ahead, 0.9f, out _);
        }

        void Move(Animal a, float dt)
        {
            var p = a.t.position;
            if (a.speed > 0f)
            {
                var q = p + Dir(a.heading) * (a.speed * dt);
                if (Ground(ref q) || !Ground(ref p)) p = q; else a.speed = 0f;     // never into the water or off a cliff: it stops and turns
            }
            if (!TileAt(p, out var tile)) return;
            p.y = tile.terrain.SampleHeight(p) + tile.pos.y;
            var up = Vector3.Slerp(Vector3.up, Normal(tile, p), 0.6f);             // lean with the slope, not fully
            var rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, a.heading, 0f);
            a.t.SetPositionAndRotation(p, Quaternion.Slerp(a.t.rotation, rot, 1f - Mathf.Exp(-10f * dt)));
        }

        // ------------------------------------------------------------------ helpers

        bool InView(Vector3 dir)
        {
            if (viewCamera == null) return false;
            float halfH = Mathf.Atan(Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * viewCamera.aspect) * Mathf.Rad2Deg;
            var f = Flat(viewCamera.transform.forward).normalized;
            return Vector3.Angle(f, dir) < halfH + 10f;
        }

        /// <summary>The terrain tile under a point: the two islands are two terrains.</summary>
        bool TileAt(Vector3 p, out Tile tile)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                var t = tiles[i];
                if (p.x < t.pos.x || p.x > t.pos.x + t.size.x || p.z < t.pos.z || p.z > t.pos.z + t.size.z) continue;
                tile = t; return true;
            }
            tile = default; return false;
        }

        static Vector3 Normal(in Tile t, Vector3 p) => t.data.GetInterpolatedNormal((p.x - t.pos.x) / t.size.x, (p.z - t.pos.z) / t.size.z);

        /// <summary>Puts p on the ground; false where an animal does not go: sea, river, pool, steep rock, outside the islands.</summary>
        bool Ground(ref Vector3 p)
        {
            if (!TileAt(p, out var t)) return false;
            float h = t.terrain.SampleHeight(p) + t.pos.y;
            if (h < minGroundHeight || (sites != null && sites.Wet(p))) return false;
            if (Normal(t, p).y < Mathf.Cos(maxSlope * Mathf.Deg2Rad)) return false;
            p.y = h;
            return true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        static Vector3 Dir(float deg) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0f, Mathf.Cos(deg * Mathf.Deg2Rad));
    }
}
