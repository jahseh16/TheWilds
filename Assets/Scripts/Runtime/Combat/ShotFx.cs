using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// One shooter's shot effects, made once and reused: a muzzle flash and an impact spark (camera-facing quads with an
    /// additive particle material), a thin tracer (LineRenderer) and a short procedural gunshot. Each lasts ~50 ms;
    /// nothing is instantiated per shot. No shadows, no lights. Without a material only the sound plays.
    /// </summary>
    public class ShotFx
    {
        const float Life = 0.05f;
        static AudioClip shotClip;

        readonly Transform flash, spark;
        readonly LineRenderer tracer;
        readonly AudioSource audio;
        float timer;
        Transform cam;

        public ShotFx(Transform owner, Material mat, bool local)
        {
            audio = owner.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = local ? 0f : 1f;          // the shooter hears it flat; the others from where it is
            audio.minDistance = 4f; audio.maxDistance = 120f; audio.rolloffMode = AudioRolloffMode.Linear;
            audio.volume = local ? 0.55f : 0.8f;
            audio.clip = Clip();
            if (mat == null) return;

            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            flash = MakeQuad("MuzzleFlash", quad, mat, new Color(1f, 0.75f, 0.35f), 0.32f);
            spark = MakeQuad("ImpactSpark", quad, mat, new Color(1f, 0.85f, 0.6f), 0.22f);
            var tgo = new GameObject("Tracer");
            tracer = tgo.AddComponent<LineRenderer>();
            tracer.sharedMaterial = mat; tracer.positionCount = 2; tracer.useWorldSpace = true;
            tracer.startWidth = 0.025f; tracer.endWidth = 0.01f;
            tracer.startColor = new Color(1f, 0.8f, 0.45f, 0.9f); tracer.endColor = new Color(1f, 0.8f, 0.45f, 0.2f);
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tracer.receiveShadows = false;
            tgo.SetActive(false);
        }

        static Transform MakeQuad(string name, Mesh mesh, Material mat, Color c, float size)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var mpb = new MaterialPropertyBlock(); mpb.SetColor("_BaseColor", c); r.SetPropertyBlock(mpb);
            go.transform.localScale = Vector3.one * size;
            go.SetActive(false);
            return go.transform;
        }

        /// <summary>A short noise burst with a fast decay (no audio asset needed), made once for every shooter.</summary>
        static AudioClip Clip()
        {
            if (shotClip != null) return shotClip;
            const int rate = 22050; int n = (int)(rate * 0.16f);
            var data = new float[n];
            var rng = new System.Random(7);
            float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = Mathf.Lerp(low, noise, 0.35f);                       // a little body under the crack
                data[i] = (noise * 0.45f + low * 0.9f) * Mathf.Exp(-t * 32f);
            }
            shotClip = AudioClip.Create("Shot", n, 1, rate, false);
            shotClip.SetData(data, 0);
            return shotClip;
        }

        public void Play(Vector3 muzzle, Vector3 end, bool hitSomething)
        {
            audio.pitch = Random.Range(0.92f, 1.08f);
            audio.PlayOneShot(audio.clip);
            if (flash == null) return;
            if (cam == null && Camera.main != null) cam = Camera.main.transform;
            Place(flash, muzzle); Place(spark, end);
            flash.gameObject.SetActive(true);
            spark.gameObject.SetActive(hitSomething);
            tracer.SetPosition(0, muzzle); tracer.SetPosition(1, end);
            tracer.gameObject.SetActive(true);
            timer = Life;
        }

        void Place(Transform q, Vector3 p)
        {
            q.position = p;
            if (cam != null) q.rotation = Quaternion.LookRotation(p - cam.position) * Quaternion.Euler(0f, 0f, Random.Range(0f, 90f));
        }

        public void Tick(float dt)
        {
            if (timer <= 0f || flash == null) return;
            timer -= dt;
            if (timer > 0f) return;
            flash.gameObject.SetActive(false); spark.gameObject.SetActive(false); tracer.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (flash != null) Object.Destroy(flash.gameObject);
            if (spark != null) Object.Destroy(spark.gameObject);
            if (tracer != null) Object.Destroy(tracer.gameObject);
        }
    }
}
