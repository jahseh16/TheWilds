using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Bark chips flying off a trunk when it is hit: a small pool of tiny bark-textured boxes on simple ballistic paths that
    /// shrink away after ~0.7 s. No physics, no particle system, no allocation after the first burst.
    /// </summary>
    public class WoodChips : MonoBehaviour
    {
        public Material material;
        public int poolSize = 32, perBurst = 7;
        public float life = 0.75f;

        struct Chip { public Transform t; public Vector3 v, spin, size; public float age; public bool live; }
        Chip[] chips;
        int next;

        void Init()
        {
            chips = new Chip[poolSize];
            var mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("Chip");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                go.SetActive(false);
                chips[i].t = go.transform;
            }
        }

        public void Burst(Vector3 at, Vector3 outward)
        {
            if (material == null) return;
            if (chips == null) Init();
            for (int n = 0; n < perBurst; n++)
            {
                ref var c = ref chips[next]; next = (next + 1) % chips.Length;
                var side = Vector3.Cross(Vector3.up, outward);
                c.v = outward * Random.Range(1.6f, 3.2f) + side * Random.Range(-1.4f, 1.4f) + Vector3.up * Random.Range(1.2f, 2.8f);
                c.spin = new Vector3(Random.Range(-720f, 720f), Random.Range(-720f, 720f), Random.Range(-720f, 720f));
                c.size = new Vector3(Random.Range(0.04f, 0.09f), Random.Range(0.012f, 0.022f), Random.Range(0.03f, 0.06f));
                c.age = 0f; c.live = true;
                c.t.SetPositionAndRotation(at + Random.insideUnitSphere * 0.08f, Random.rotation);
                c.t.localScale = c.size;
                c.t.gameObject.SetActive(true);
            }
        }

        void Update()
        {
            if (chips == null) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < chips.Length; i++)
            {
                ref var c = ref chips[i];
                if (!c.live) continue;
                c.age += dt;
                if (c.age >= life) { c.live = false; c.t.gameObject.SetActive(false); continue; }
                c.v += Physics.gravity * dt;
                c.t.position += c.v * dt;
                c.t.Rotate(c.spin * dt, Space.Self);
                float k = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(life * 0.65f, life, c.age));
                c.t.localScale = c.size * k;
            }
        }
    }
}
