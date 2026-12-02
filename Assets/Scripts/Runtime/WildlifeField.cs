using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Wilds
{
    /// <summary>
    /// Forest animals around the survivor from a small fixed pool (at most maxActive alive at once). They appear out of
    /// view between spawnMin and spawnMax metres, on dry ground that is not too steep and not inside a trunk, and are put
    /// back in the pool past despawnDistance. Behaviour is a light state machine run by this one component for every animal
    /// (no per-animal MonoBehaviour, no allocation per frame): idle, graze and wander; flee at a run when the survivor comes
    /// within fleeDistance; predators (the wolf, only out at night) chase instead and snap when close. Movement is kinematic
    /// on the terrain height; trunks are avoided with the tree field's chunk index (trees only have colliders close to the
    /// player, so a NavMesh would not see them), water and cliffs by sampling the terrain ahead.
    /// Each species' Animator controller (built by Phase4Fauna) has the states Idle, Eat, Walk, Run, Attack.
    /// </summary>
    public class WildlifeField : MonoBehaviour
    {
        [Serializable]
        public class Species
        {
            public string name;
            public GameObject prefab;                       // root (moved here) -> model (scaled, Animator, one SkinnedMeshRenderer)
            public float walkSpeed = 1.3f, runSpeed = 7f;   // m/s
            public float walkClipSpeed = 1.3f, runClipSpeed = 7f;   // m/s the clips look right at, animator speed 1
            public bool day = true, night;
            public bool predator;                           // chases the survivor (only while it is night)
            public int maxAlive = 1;
            public float weight = 1f;
            public float turnRate = 150f;                   // deg/s
            public float bodyLength = 1.5f;                 // m, for the look-ahead
        }

        public Species[] species;
        public Transform player;
        public Camera viewCamera;
        public TreeField trees;
        public TimeOfDay timeOfDay;
        public int maxActive = 5;
        public float spawnMin = 35f, spawnMax = 70f, despawnDistance = 90f;
        public float fleeDistance = 12f, chaseDistance = 28f, giveUpDistance = 45f, attackDistance = 1.8f;
        public float minGroundHeight = 1.2f;                // m above sea level: nothing on the wet sand or in the water
        public float maxSlope = 32f;                        // deg
        public float spawnInterval = 0.6f;                  // s between spawn/recycle passes

        public int ActiveCount { get; private set; }
        public int VisibleCount { get; private set; }

        enum Mode { Idle, Eat, Walk, Flee, Chase, Attack }
        static readonly int IdleId = Animator.StringToHash("Idle"), EatId = Animator.StringToHash("Eat"),
            WalkId = Animator.StringToHash("Walk"), RunId = Animator.StringToHash("Run"), AttackId = Animator.StringToHash("Attack");

        class Animal
        {
            public GameObject go; public Transform t; public Animator anim; public Renderer rend; public int sp;
            public bool alive; public Mode mode; public float timer, heading, wanted, speed, nextSteer; public int shown;
        }

        Animal[] pool;
        int[] alivePerSpecies;
        Terrain terrain; float terrainY; TerrainData td;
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
                for (int c = 0; c < species[s].maxAlive; c++)
                {
                    var go = Instantiate(species[s].prefab, transform);
                    go.name = species[s].name + "_" + c;
                    go.SetActive(false);
                    pool[k++] = new Animal { go = go, t = go.transform, anim = go.GetComponentInChildren<Animator>(), rend = go.GetComponentInChildren<Renderer>(), sp = s };
                }
        }

        void Start()
        {
            terrain = Terrain.activeTerrain;
            if (terrain != null) { td = terrain.terrainData; terrainY = terrain.transform.position.y; }
            if (viewCamera == null) viewCamera = Camera.main;
        }

        bool Night => timeOfDay != null && timeOfDay.SunElevationDeg < -4f;
        bool Allowed(Species s, bool night) => night ? s.night : s.day;

        void Update()
        {
            if (player == null || terrain == null) return;
            float dt = Time.deltaTime;
            bool night = Night;
            if (Time.time >= nextPass && !hold)
            {
                nextPass = Time.time + spawnInterval;
                Recycle(night);
                if (ActiveCount < maxActive) TrySpawn(night);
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

        void TrySpawn(bool night)
        {
            int s = PickSpecies(night);
            if (s < 0) return;
            Vector3 pp = player.position;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float ang = Random.value * 360f;
                var dir = new Vector3(Mathf.Sin(ang * Mathf.Deg2Rad), 0f, Mathf.Cos(ang * Mathf.Deg2Rad));
                if (InView(dir)) continue;                   // appear where the survivor is not looking
                var p = pp + dir * Random.Range(spawnMin, spawnMax);
                if (!Ground(ref p) || (trees != null && trees.NearestTrunk(p, 1.5f, out _))) continue;
                Activate(s, p, Random.value * 360f);
                return;
            }
        }

        int PickSpecies(bool night)
        {
            float total = 0f;
            for (int s = 0; s < species.Length; s++)
                if (Allowed(species[s], night) && alivePerSpecies[s] < species[s].maxAlive) total += species[s].weight;
            if (total <= 0f) return -1;
            float r = Random.value * total;
            for (int s = 0; s < species.Length; s++)
            {
                if (!Allowed(species[s], night) || alivePerSpecies[s] >= species[s].maxAlive) continue;
                r -= species[s].weight;
                if (r <= 0f) return s;
            }
            return -1;
        }

        Animal Free(int s)
        {
            for (int i = 0; i < pool.Length; i++) if (pool[i].sp == s && !pool[i].alive) return pool[i];
            return null;
        }

        void Activate(int s, Vector3 p, float heading)
        {
            var a = Free(s);
            if (a == null) return;
            a.alive = true; alivePerSpecies[s]++; ActiveCount++;
            a.heading = a.wanted = heading; a.speed = 0f; a.shown = 0; a.nextSteer = 0f;
            a.t.SetPositionAndRotation(p, Quaternion.Euler(0f, heading, 0f));
            a.go.SetActive(true);
            SetMode(a, Random.value < 0.5f ? Mode.Eat : Mode.Idle);
        }

        void Release(Animal a)
        {
            if (!a.alive) return;
            a.alive = false; alivePerSpecies[a.sp]--; ActiveCount--;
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

        /// <summary>PerfProbe: one animal of each species in front of the camera, 14-26 m away, kept there (they still play
        /// their idle, grazing and walking clips in place), so the cost of drawing and animating them can be measured.</summary>
        public void ShowcaseInView(Transform cam)
        {
            ReleaseAll();
            hold = true;
            var f = Flat(cam.forward).normalized;
            int shown = 0;
            for (int s = 0; s < species.Length && shown < maxActive; s++)
            {
                float side = (shown - (Mathf.Min(maxActive, species.Length) - 1) * 0.5f) * 11f;   // spread across the view
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    var dir = Quaternion.Euler(0f, side + Random.Range(-3f, 3f), 0f) * f;
                    var p = cam.position + dir * Random.Range(14f, 26f);
                    if (!Ground(ref p)) continue;
                    Activate(s, p, Random.value * 360f);
                    shown++;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ behaviour

        void SetMode(Animal a, Mode m)
        {
            a.mode = m;
            switch (m)
            {
                case Mode.Idle: a.timer = Random.Range(2f, 5f); break;
                case Mode.Eat: a.timer = Random.Range(3f, 7f); break;
                case Mode.Walk: a.timer = Random.Range(4f, 9f); a.wanted = a.heading + Random.Range(-90f, 90f); break;
                case Mode.Flee: a.timer = Random.Range(4f, 6f); break;
                case Mode.Attack: a.timer = 1.2f; break;
            }
        }

        void Think(Animal a, Vector3 pp, bool night, float dt)
        {
            var s = species[a.sp];
            var to = Flat(pp - a.t.position);
            float d = to.magnitude;
            float towards = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            bool hunting = s.predator && night && !hold;

            if (hunting)
            {
                if (a.mode == Mode.Attack) { a.timer -= dt; a.wanted = towards; if (a.timer <= 0f) SetMode(a, d < attackDistance ? Mode.Attack : Mode.Chase); }
                else if (d < attackDistance) SetMode(a, Mode.Attack);
                else if (d < chaseDistance || (a.mode == Mode.Chase && d < giveUpDistance)) { a.mode = Mode.Chase; a.wanted = towards; }
                else if (a.mode == Mode.Chase) SetMode(a, Mode.Walk);
            }
            else if (!hold && d < fleeDistance && a.mode != Mode.Flee) SetMode(a, Mode.Flee);

            switch (a.mode)
            {
                case Mode.Flee:
                    a.wanted = towards + 180f;
                    a.timer -= dt;
                    if (a.timer <= 0f && d > fleeDistance * 2f) SetMode(a, Mode.Walk);
                    break;
                case Mode.Idle:
                case Mode.Eat:
                case Mode.Walk:
                    a.timer -= dt;
                    if (a.timer <= 0f)
                    {
                        float r = Random.value;
                        SetMode(a, r < 0.5f ? Mode.Walk : r < 0.75f ? Mode.Eat : Mode.Idle);
                    }
                    break;
            }

            float target = hold ? 0f : a.mode == Mode.Walk ? s.walkSpeed : (a.mode == Mode.Flee || a.mode == Mode.Chase) ? s.runSpeed : 0f;
            a.speed = Mathf.MoveTowards(a.speed, target, (target > a.speed ? 6f : 10f) * dt);

            // steering: trunks ahead (tree index), water and cliffs ahead (terrain); a few times a second is enough
            if (!hold && a.speed > 0.05f && Time.time >= a.nextSteer)
            {
                a.nextSteer = Time.time + 0.15f;
                float look = Mathf.Max(s.bodyLength, a.speed * 0.6f);
                var fwd = Dir(a.heading);
                var ahead = a.t.position + fwd * look;
                if (trees != null && trees.NearestTrunk(ahead, 1.2f, out var trunk))
                {
                    var side = Vector3.Cross(fwd, trunk - a.t.position).y;      // trunk on the right (>0) -> turn left
                    a.wanted = a.heading + (side > 0f ? -55f : 55f);
                }
                var probe = ahead;
                if (!Ground(ref probe)) a.wanted = a.heading + (a.mode == Mode.Chase ? 70f : 150f);
            }
            float turn = s.turnRate * (a.speed > s.walkSpeed * 1.5f ? 1.3f : 1f) * dt;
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

        void Move(Animal a, float dt)
        {
            var p = a.t.position + Dir(a.heading) * (a.speed * dt);
            p.y = terrain.SampleHeight(p) + terrainY;
            var n = td.GetInterpolatedNormal((p.x - terrain.transform.position.x) / td.size.x, (p.z - terrain.transform.position.z) / td.size.z);
            var up = Vector3.Slerp(Vector3.up, n, 0.6f);                         // lean with the slope, not fully
            var rot = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, a.heading, 0f);
            a.t.SetPositionAndRotation(p, Quaternion.Slerp(a.t.rotation, rot, 1f - Mathf.Exp(-10f * dt)));
        }

        // ------------------------------------------------------------------ helpers

        bool InView(Vector3 dir)
        {
            if (viewCamera == null) return false;
            float halfH = Mathf.Atan(Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * viewCamera.aspect) * Mathf.Rad2Deg;
            var f = Flat(viewCamera.transform.forward).normalized;
            return Vector3.Angle(f, dir) < halfH + 20f;
        }

        bool Ground(ref Vector3 p)
        {
            float h = terrain.SampleHeight(p) + terrainY;
            if (h < minGroundHeight) return false;
            var tp = terrain.transform.position;
            var n = td.GetInterpolatedNormal((p.x - tp.x) / td.size.x, (p.z - tp.z) / td.size.z);
            if (Vector3.Angle(n, Vector3.up) > maxSlope) return false;
            p.y = h;
            return true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        static Vector3 Dir(float deg) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0f, Mathf.Cos(deg * Mathf.Deg2Rad));
    }
}
