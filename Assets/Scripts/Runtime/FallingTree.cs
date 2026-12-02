using System;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// A felled tree going down: the full tree mesh as ONE rigid body (no bending, no stretching) hinged at its foot, pushed
    /// away from the player so gravity brings it down in ~1.5 s. It collides only with the terrain (never with the stump, the
    /// player or the trees around it, which would jam it). When it touches the ground - or at the latest after 3.5 s - it
    /// reports where it lies and removes itself; the TreeField then throws chips and lays the cut logs along that line.
    /// </summary>
    public class FallingTree : MonoBehaviour
    {
        Rigidbody rb;
        float age;
        bool done;
        Vector3 foot, kick;
        Action<Vector3, Vector3> landed;

        public static FallingTree Spawn(Mesh mesh, Material[] materials, Vector3 foot, Quaternion rotation, float scale,
                                        float trunkRadius, Vector3 away, Action<Vector3, Vector3> landed)
        {
            var go = new GameObject("FallingTree");
            go.transform.SetPositionAndRotation(foot, rotation);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = materials;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            float h = Mathf.Max(2f, mesh.bounds.max.y);
            var col = go.AddComponent<CapsuleCollider>();
            col.direction = 1; col.radius = Mathf.Max(0.1f, trunkRadius);
            col.center = new Vector3(0f, (h + 1f) * 0.5f, 0f); col.height = Mathf.Max(col.radius * 2f, h - 1f);   // starts 1 m up: free of the ground at the foot

            // collide with the terrain only
            Physics.SyncTransforms();
            float reach = h * scale + 2f;
            foreach (var c in Physics.OverlapSphere(foot + Vector3.up * reach * 0.5f, reach, ~0, QueryTriggerInteraction.Ignore))
                if (!(c is TerrainCollider) && c != col) Physics.IgnoreCollision(col, c);

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 600f; rb.linearDamping = 0f; rb.angularDamping = 0.05f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            away.y = 0f; away = away.sqrMagnitude < 1e-4f ? Vector3.forward : away.normalized;
            var axis = Vector3.Cross(Vector3.up, away);                 // turning about it moves the crown towards 'away'
            var hinge = go.AddComponent<HingeJoint>();
            hinge.autoConfigureConnectedAnchor = false;
            hinge.anchor = Vector3.zero;                                // the foot (ground level at the stump)
            hinge.connectedAnchor = foot;                               // fixed in the world
            hinge.axis = go.transform.InverseTransformDirection(axis);

            var ft = go.AddComponent<FallingTree>();
            ft.rb = rb; ft.foot = foot; ft.landed = landed; ft.kick = axis * 0.6f;    // the push of the last blow; gravity does the rest
            return ft;
        }

        void FixedUpdate()
        {
            if (done) return;
            if (age == 0f)
            {
                // a turn about the FOOT: the centre of mass moves with it (a bare angular velocity turns the body about its
                // centre of mass, and the hinge then cancels ~3/4 of it)
                rb.angularVelocity = kick;
                rb.linearVelocity = Vector3.Cross(kick, rb.worldCenterOfMass - foot);
            }
            age += Time.fixedDeltaTime;
            float tilt = Vector3.Angle(transform.up, Vector3.up);
            if (tilt > 86f || age > 3.5f || (age > 0.6f && tilt > 30f && rb.angularVelocity.sqrMagnitude < 0.01f)) Land();
        }

        void OnCollisionEnter(Collision c)
        {
            if (!done && age > 0.3f && c.collider is TerrainCollider) Land();
        }

        void Land()
        {
            done = true;
            var dir = transform.up; dir.y = 0f;
            landed?.Invoke(foot, dir.sqrMagnitude < 1e-4f ? Vector3.forward : dir.normalized);
            Destroy(gameObject);
        }
    }
}
