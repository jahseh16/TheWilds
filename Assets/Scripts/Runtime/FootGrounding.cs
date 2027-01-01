using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Keeps the soles of a Humanoid on the real ground, for this device's survivor and for the copies of the other players:
    ///  - every frame it takes the lowest point of each shoe and the ground right under it (one ray per foot), and moves the
    ///    model up or down so the supporting sole touches: clips that dig in or hover no longer show;
    ///  - on a slope, a step or a log the other leg is bent or stretched to its own ground (two-bone IK) and the shoe takes
    ///    the tilt of the surface.
    /// On flat ground nothing but the height changes. In the air and in the water the clip is left as it is. Only the model
    /// (a child of the character) moves: the capsule, the network position and the camera do not notice.
    /// </summary>
    [DefaultExecutionOrder(100)]                     // after movement and animation, before the trees and the plants draw (1000)
    public class FootGrounding : MonoBehaviour
    {
        [System.Serializable] public struct Sole { public Transform bone; public Vector3 point; }

        [SerializeField] Animator animator;
        [SerializeField] Renderer body;
        [Tooltip("Lowest points of each shoe, in the space of its foot and toe bones (Wilds/Personajes/Apoyar suelas).")]
        [SerializeField] Sole[] leftSole, rightSole;
        [Tooltip("Height of the model where its soles stand at the height of the character (m).")]
        [SerializeField] float modelHeight;
        [SerializeField] float maxShift = 0.35f;     // m: farther than this the foot is over an edge, not on uneven ground
        [Tooltip("Share of the clip's own flight that is kept at full run: a run has both feet in the air for a moment.")]
        [SerializeField, Range(0f, 1f)] float runFlight = 0.8f;

        static readonly int SpeedId = Animator.StringToHash("Speed"), AirborneId = Animator.StringToHash("Airborne"), SwimId = Animator.StringToHash("Swim");
        const float WalkSpeed = 2.6f, RunSpeed = 5.6f, ShadowReach = 2.5f;

        struct Foot
        {
            public Transform thigh, shin, foot;
            public Vector3 low, ground, normal, floor, floorNormal;      // lowest point of the shoe; the ground under it
        }

        Transform model;
        Foot left, right;
        float shift, clipShift, lastPlane, weight = 1f;
        bool ready;

        /// <summary>For the contact shadow: where each shoe meets the ground, and how high over it the shoe is now.</summary>
        public void GetContact(bool isLeft, out Vector3 ground, out Vector3 normal, out float height)
        {
            var f = isLeft ? left : right;
            ground = f.floor; normal = f.floorNormal; height = Gap(f.floor, f.floorNormal, isLeft ? leftSole : rightSole);
        }

        public bool Ready => ready;
        public Renderer Body => body;

        void Start()
        {
            if (animator == null || !animator.isHuman || leftSole == null || leftSole.Length == 0 || rightSole == null || rightSole.Length == 0) { enabled = false; return; }
            model = animator.transform;
            left = new Foot { thigh = Bone(HumanBodyBones.LeftUpperLeg), shin = Bone(HumanBodyBones.LeftLowerLeg), foot = Bone(HumanBodyBones.LeftFoot) };
            right = new Foot { thigh = Bone(HumanBodyBones.RightUpperLeg), shin = Bone(HumanBodyBones.RightLowerLeg), foot = Bone(HumanBodyBones.RightFoot) };
        }

        Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);

        void OnDisable() { ready = false; }

        void LateUpdate()
        {
            // out of sight the Animator does not write the bones either
            if (body != null && !body.isVisible) { ready = false; return; }
            float dt = Time.deltaTime;
            bool off = animator.GetBool(AirborneId) || animator.GetBool(SwimId);
            SetHeight(0f);
            float plane = transform.position.y;
            Probe(ref left, leftSole, plane);
            Probe(ref right, rightSole, plane);

            // the Animator hears of a jump a moment late: until then the ground must not hold the shoes back
            bool leaping = ready && plane - lastPlane > 3.5f * dt && plane - Mathf.Max(left.floor.y, right.floor.y) > 0.1f;
            lastPlane = plane;
            weight = !ready ? (off ? 0f : 1f) : leaping ? 0f : Mathf.MoveTowards(weight, off ? 0f : 1f, dt * 8f);

            // how high the clip holds each sole over the character's own height; the lower one carries the weight
            float liftL = left.low.y - plane, liftR = right.low.y - plane, low = Mathf.Min(liftL, liftR);
            float flight = Mathf.Max(0f, low) * runFlight * Mathf.InverseLerp(WalkSpeed, RunSpeed, animator.GetFloat(SpeedId));
            float keepL = liftL - low + flight, keepR = liftR - low + flight;

            // first the tilt of the surface, then the height: measured on the turned shoe, against the surface itself
            Tilt(left, keepL); Tilt(right, keepR);
            float upL = keepL - Gap(left.ground, left.normal, leftSole), upR = keepR - Gap(right.ground, right.normal, rightSole);

            // the hips go where the lower of the two feet needs them; the other leg bends
            float want = Mathf.Clamp(Mathf.Min(upL, upR), -maxShift, maxShift) * weight;
            // the clip's own error and the bumps of the ground reach the hips eased, so the body does not hop with every
            // stride; the legs take up the rest at once
            float clip = (flight - low) * weight, ground = want - clip;
            clipShift = ready ? Mathf.Lerp(clipShift, clip, 1f - Mathf.Exp(-6f * dt)) : clip;
            shift = ready ? Mathf.Lerp(shift, ground, 1f - Mathf.Exp(-14f * dt)) : ground;
            float hips = clipShift + shift;
            SetHeight(hips);
            // a leg already stretched cannot reach lower: the hips come down for what is missing
            float missing = upL <= upR ? Missing(left, upL * weight - hips) : Missing(right, upR * weight - hips);
            if (missing > 0f) { hips -= missing; SetHeight(hips); }
            ready = true;

            if (weight <= 0f) return;
            Plant(left, upL * weight - hips);
            Plant(right, upR * weight - hips);
        }

        void SetHeight(float offset)
        {
            var p = model.localPosition; p.y = modelHeight + offset; model.localPosition = p;
        }

        static Vector3 Lowest(Sole[] sole)
        {
            var low = new Vector3(0f, float.PositiveInfinity, 0f);
            for (int i = 0; i < sole.Length; i++)
            {
                var w = sole[i].bone.TransformPoint(sole[i].point);
                if (w.y < low.y) low = w;
            }
            return low;
        }

        void Probe(ref Foot f, Sole[] sole, float plane)
        {
            f.low = Lowest(sole);
            f.ground = f.floor = new Vector3(f.low.x, plane, f.low.z); f.normal = f.floorNormal = Vector3.up;
            // from knee height: under branches, over anything one can step on
            if (Physics.Raycast(new Vector3(f.low.x, plane + 0.5f, f.low.z), Vector3.down, out var hit, 0.5f + ShadowReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.normal.y > 0.6f && !(hit.collider is CharacterController))
            {
                f.floor = hit.point; f.floorNormal = hit.normal;
                if (hit.point.y > plane - maxShift) { f.ground = hit.point; f.normal = hit.normal; }
            }
        }

        /// <summary>The shoe takes the slope of the ground as it comes near it.</summary>
        void Tilt(in Foot f, float lift)
        {
            float flat = weight * (1f - Mathf.Clamp01(lift / 0.12f));
            if (flat <= 0f || f.normal.y > 0.9995f) return;
            f.foot.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, f.normal), flat) * f.foot.rotation;
        }

        /// <summary>Height of the sole over the surface under it: the closest of its points.</summary>
        static float Gap(Vector3 ground, Vector3 normal, Sole[] sole)
        {
            float gap = float.PositiveInfinity;
            for (int i = 0; i < sole.Length; i++)
            {
                var w = sole[i].bone.TransformPoint(sole[i].point) - ground;
                gap = Mathf.Min(gap, w.y + (w.x * normal.x + w.z * normal.z) / normal.y);
            }
            return gap;
        }

        static float Missing(in Foot f, float up)
        {
            Vector3 a = f.thigh.position, t = f.foot.position + Vector3.up * up;
            float leg = (Vector3.Distance(a, f.shin.position) + Vector3.Distance(f.shin.position, f.foot.position)) * 0.998f;
            float flat = new Vector2(t.x - a.x, t.z - a.z).sqrMagnitude;
            return flat >= leg * leg ? 0f : a.y - t.y - Mathf.Sqrt(leg * leg - flat);
        }

        /// <summary>Moves one foot straight up or down by bending its knee.</summary>
        static void Plant(in Foot f, float up)
        {
            if (Mathf.Abs(up) < 0.003f) return;
            Vector3 a = f.thigh.position, b = f.shin.position, c = f.foot.position, t = c + Vector3.up * up;
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), at = Mathf.Clamp(Vector3.Distance(a, t), Mathf.Abs(ab - bc) + 0.01f, (ab + bc) * 0.999f);
            var keep = f.foot.rotation;
            Vector3 axis = Vector3.Cross(b - a, c - b);              // the knee keeps bending the way it already does
            if (axis.sqrMagnitude < 1e-6f) return;                   // a dead straight leg: nothing to bend from
            axis.Normalize();
            float hip = Vector3.Angle(b - a, c - a) - Corner(ab, at, bc), knee = Vector3.Angle(a - b, c - b) - Corner(ab, bc, at);
            f.thigh.rotation = Quaternion.AngleAxis(hip, axis) * f.thigh.rotation;
            f.shin.rotation = Quaternion.AngleAxis(knee, axis) * f.shin.rotation;
            f.thigh.rotation = Quaternion.FromToRotation(f.foot.position - a, t - a) * f.thigh.rotation;
            f.foot.rotation = keep;
        }

        /// <summary>Angle (degrees) between sides a and b of a triangle whose third side is c.</summary>
        static float Corner(float a, float b, float c) => Mathf.Acos(Mathf.Clamp((a * a + b * b - c * c) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;

#if UNITY_EDITOR
        public void Configure(Animator a, Renderer r, Sole[] l, Sole[] rgt, float height) { animator = a; body = r; leftSole = l; rightSole = rgt; modelHeight = height; }
#endif
    }
}
