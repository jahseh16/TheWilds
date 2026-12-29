using System;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Wilds
{
    /// <summary>
    /// Fish in the pools of the river and large animals out at sea, drawn with GPU instancing (one draw per species in view,
    /// Wilds/SeaLife does the swimming in the vertex shader): no GameObjects, no skeletons, no shadows, nothing allocated per
    /// frame. Trout hold their place against the current and dart off when somebody comes to the edge. The sea animals only
    /// exist where the player sees them far away or through the water, and only the nearest place of them is alive.
    /// Places are baked by Wilds -> Fauna, sonido y peces.
    /// </summary>
    [DefaultExecutionOrder(1000)]        // after the camera rig
    public class FishField : MonoBehaviour
    {
        public enum Habit { River, Cruise, Leap, Fin }

        [Serializable]
        public class Species
        {
            public string name; public Mesh mesh; public Material material; public Habit habit;
            public float viewDistance = 40f;                // m
            public float speed = 1f, beat = 6f;             // m/s, strokes in rad/s
            public float depth = 0.3f;                      // m from the surface to the middle of the body
            public float leap = 1f;                         // m, height of the jump (Leap)
        }

        [Serializable]
        public struct Place
        {
            public int species, count;
            public Vector3 centre;                          // y = water surface
            public float radius;                            // river: half length of the pool; sea: radius of the round
            public float halfWidth;                         // river
            public Vector2 flow;                            // river: downstream (x, z)
            public float fall;                              // river: metres the surface drops per metre downstream
            public float bed;                               // y of the bottom
        }

        public Species[] species = new Species[0];
        public Place[] places = new Place[0];
        public Camera viewCamera;

        const int Most = 8;
        struct Fish { public Vector2 at, goal; public float yaw, speed, phase, scale, depth, until; public bool scared; }

        Fish[][] fish;                                      // per place
        readonly Matrix4x4[] matrices = new Matrix4x4[Most];
        readonly Vector4[] swim = new Vector4[Most];
        MaterialPropertyBlock[] blocks;
        readonly Plane[] planes = new Plane[6];
        static readonly int SwimId = Shader.PropertyToID("_Swim");

        /// <summary>Animals drawn in the last frame.</summary>
        public int Visible { get; private set; }

        void Awake()
        {
            fish = new Fish[places.Length][]; blocks = new MaterialPropertyBlock[places.Length];
            for (int i = 0; i < places.Length; i++)
            {
                var p = places[i]; fish[i] = new Fish[Mathf.Min(p.count, Most)]; blocks[i] = new MaterialPropertyBlock();
                for (int k = 0; k < fish[i].Length; k++)
                {
                    ref var f = ref fish[i][k];
                    f.phase = Random.value * 6.28f; f.scale = Random.Range(0.82f, 1.15f);
                    f.depth = species[p.species].depth * Random.Range(0.75f, 1.35f);
                    f.at = f.goal = Spot(p); f.yaw = Upstream(p);
                    f.until = Time.time + Random.Range(1f, 6f);
                }
            }
        }

        static float Upstream(in Place p) => Mathf.Atan2(-p.flow.x, -p.flow.y) * Mathf.Rad2Deg;

        // river coordinates of a fish: x = across, y = downstream, in metres from the middle of the pool
        static Vector2 Spot(in Place p) => new Vector2(Random.Range(-0.75f, 0.75f) * p.halfWidth, Random.Range(-0.8f, 0.8f) * p.radius);

        void LateUpdate()
        {
            Visible = 0;
            if (viewCamera == null) { viewCamera = Camera.main; if (viewCamera == null) return; }
            var eye = viewCamera.transform.position; float dt = Time.deltaTime;
            GeometryUtility.CalculateFrustumPlanes(viewCamera, planes);
            int big = -1; float bd = float.MaxValue;                                             // the nearest place at sea
            for (int i = 0; i < places.Length; i++)
            {
                var s = species[places[i].species]; float d = Flat(places[i].centre - eye) - places[i].radius;
                if (d > s.viewDistance) continue;
                if (s.habit == Habit.River) Draw(i, eye, dt, s.viewDistance);
                else if (d / s.viewDistance < bd) { bd = d / s.viewDistance; big = i; }
            }
            if (big >= 0) Draw(big, eye, dt, species[places[big].species].viewDistance);
        }

        void Draw(int i, Vector3 eye, float dt, float reach)
        {
            var p = places[i]; var s = species[p.species]; var all = fish[i]; int n = 0;
            var box = new Bounds(p.centre, new Vector3(2f * p.radius + 6f, 8f, 2f * p.radius + 6f));
            bool seen = GeometryUtility.TestPlanesAABB(planes, box);
            for (int k = 0; k < all.Length; k++)
            {
                Vector3 pos; Quaternion rot; float strength;
                if (s.habit == Habit.River) Trout(ref all[k], p, s, eye, dt, out pos, out rot, out strength);
                else Sea(ref all[k], k, p, s, dt, out pos, out rot, out strength);
                float d = Vector3.Distance(pos, eye);
                if (!seen || d > reach + p.radius) continue;
                matrices[n] = Matrix4x4.TRS(pos, rot, Vector3.one * all[k].scale);
                swim[n] = new Vector4(all[k].phase, strength, Level(p, pos), 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reach * 0.8f, reach, d - (s.habit == Habit.River ? 0f : p.radius))));
                n++;
            }
            if (n == 0) return;
            Visible += n;
            blocks[i].SetVectorArray(SwimId, swim);
            var rp = new RenderParams(s.material) { worldBounds = box, matProps = blocks[i], shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off };
            Graphics.RenderMeshInstanced(rp, s.mesh, 0, matrices, n);
        }

        static float Level(in Place p, Vector3 at) => p.centre.y - p.fall * ((at.x - p.centre.x) * p.flow.x + (at.z - p.centre.z) * p.flow.y);

        void Trout(ref Fish f, in Place p, Species s, Vector3 eye, float dt, out Vector3 pos, out Quaternion rot, out float strength)
        {
            var across = new Vector2(p.flow.y, -p.flow.x);
            var e = new Vector2(eye.x - p.centre.x, eye.z - p.centre.z);
            var from = new Vector2(Vector2.Dot(e, across), Vector2.Dot(e, p.flow));                // the watcher, in river coordinates
            var off = f.at - from;
            if (!f.scared && off.sqrMagnitude < 3.2f * 3.2f)
            {
                f.scared = true; f.until = Time.time + Random.Range(2.5f, 5f);
                f.goal = f.at + (off.sqrMagnitude > 1e-3f ? off.normalized : Vector2.up) * Random.Range(4f, 7f);
            }
            else if (Time.time >= f.until)
            {
                f.scared = false; f.until = Time.time + Random.Range(3f, 9f);
                f.goal = Random.value < 0.25f ? Spot(p) : f.at + Random.insideUnitCircle * 0.8f;      // mostly it just keeps its place
            }
            f.goal = new Vector2(Mathf.Clamp(f.goal.x, -0.8f * p.halfWidth, 0.8f * p.halfWidth), Mathf.Clamp(f.goal.y, -p.radius, p.radius));
            var to = f.goal - f.at; float left = to.magnitude;
            float want = left < 0.05f ? 0f : f.scared ? s.speed * 6f : Mathf.Min(s.speed, left * 1.2f);
            f.speed = Mathf.MoveTowards(f.speed, want, (f.scared ? 9f : 1.2f) * dt);
            if (left > 1e-4f) f.at += to / left * Mathf.Min(left, f.speed * dt);
            // faces where it goes when it goes there fast; holding its place it faces the current
            float yaw = Upstream(p);
            if (f.speed > s.speed * 0.6f) { var w = across * to.x + p.flow * to.y; yaw = Mathf.Atan2(w.x, w.y) * Mathf.Rad2Deg; }
            f.yaw = Mathf.LerpAngle(f.yaw, yaw, 1f - Mathf.Exp(-(f.scared ? 9f : 2.2f) * dt));
            strength = Mathf.Lerp(0.55f, 1.25f, Mathf.InverseLerp(0f, s.speed * 4f, f.speed));
            f.phase = Mathf.Repeat(f.phase + s.beat * (0.7f + f.speed * 0.9f) * dt, 6.28318f * 64f);
            var xz = across * f.at.x + p.flow * f.at.y;
            pos = new Vector3(p.centre.x + xz.x, 0f, p.centre.z + xz.y);
            pos.y = Mathf.Max(Level(p, pos) - f.depth, p.bed + 0.12f);
            rot = Quaternion.Euler(0f, f.yaw, 0f);
        }

        void Sea(ref Fish f, int k, in Place p, Species s, float dt, out Vector3 pos, out Quaternion rot, out float strength)
        {
            // rounds of the place, each at its own distance; the angle is in f.at.x
            float r = p.radius * (1f - 0.07f * k), v = s.speed / r;
            f.at.x = Mathf.Repeat(f.at.x + v * dt, 6.28318f);
            float a = f.at.x - k * 0.32f * (3f / Mathf.Max(3f, p.radius * 0.1f));
            strength = 1f;
            f.phase = Mathf.Repeat(f.phase + s.beat * dt, 6.28318f * 64f);
            float y = -f.depth + 0.06f * Mathf.Sin(Time.time * 0.5f + k), climb = 0f;
            if (s.habit == Habit.Leap)
            {
                // a leap every few seconds, one animal after the other: a ballistic arc from below the surface and back
                const float period = 9f, air = 1.35f;
                float t = Mathf.Repeat(Time.time + k * 0.55f, period) - period * 0.5f + air * 0.5f;
                if (t > 0f && t < air)
                {
                    float u = t / air, top = s.leap + f.depth;
                    y = -f.depth + 4f * top * u * (1f - u);
                    climb = 4f * top * (1f - 2f * u) / air; strength = 0.4f;
                }
            }
            else if (s.habit == Habit.Fin) y += 0.32f * Mathf.Sin(Time.time * 0.21f);        // the back fin cuts the surface, then sinks again
            pos = new Vector3(p.centre.x + Mathf.Sin(a) * r, Mathf.Max(p.centre.y + y, p.bed + 0.3f), p.centre.z + Mathf.Cos(a) * r);
            float pitch = -Mathf.Atan2(climb, Mathf.Max(s.speed, 3f)) * Mathf.Rad2Deg;
            rot = Quaternion.Euler(pitch, a * Mathf.Rad2Deg + 90f, -6f);
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    }
}
