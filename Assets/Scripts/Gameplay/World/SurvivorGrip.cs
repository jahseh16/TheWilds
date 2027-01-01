using UnityEngine;

namespace Wilds
{
    // Calibrate from this avatar's knuckles, independent of the FBX bone axes and scale.
    internal sealed class SurvivorGrip
    {
        readonly Transform arm, elbow, wrist;
        readonly Transform[] fingers = new Transform[15];
        readonly float side;

        internal SurvivorGrip(Animator body, bool left)
        {
            side = left ? -1 : 1;
            arm = body.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            elbow = body.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            wrist = body.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            int start = (int)(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
            for (int i = 0; i < fingers.Length; i++)
                fingers[i] = body.GetBoneTransform((HumanBodyBones)(start + i));
        }

        static void Aim(Transform bone, Transform end, Vector3 direction)
        {
            bone.rotation = Quaternion.FromToRotation(end.position - bone.position, direction) * bone.rotation;
        }

        void Reach(Vector3 target, Vector3 pole)
        {
            var delta = target - arm.position;
            float a = Vector3.Distance(arm.position, elbow.position), b = Vector3.Distance(elbow.position, wrist.position);
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
            float along = (a*a + d*d - b*b) / (2*d);
            var bend = Vector3.ProjectOnPlane(pole, delta).normalized;
            var joint = delta.normalized * along + bend * Mathf.Sqrt(Mathf.Max(0, a*a - along*along));
            Aim(arm, elbow, joint);
            Aim(elbow, wrist, arm.position + delta.normalized * d - elbow.position);
        }

        internal void Hold(Transform root, Transform item, bool lighter, bool spear, float strike, bool axeSwing)
        {
            var forward = root.forward;
            var up = Vector3.up;
            var outside = root.right * side;
            var axis = spear ? Vector3.Lerp(up, forward, .57f + strike * .43f).normalized : (up + forward * .12f).normalized;
            var palm = Vector3.Cross(root.right, axis).normalized;
            if (!axeSwing)
            {
                var offset = lighter ? new Vector3(.035f, -.055f, .39f) :
                    spear ? new Vector3(.10f, -.21f + strike * .16f, .26f + strike * .35f) :
                    new Vector3(.11f, -.175f, .36f);
                Reach(arm.position + outside * offset.x + up * offset.y + forward * offset.z, outside * .55f - up);
            }
            if (fingers[3] == null || fingers[6] == null || fingers[12] == null)
            {
                item.SetPositionAndRotation(wrist.position + palm * .08f, Quaternion.LookRotation(palm, axis));
                return;
            }
            var natural = Quaternion.LookRotation(fingers[6].position - wrist.position, fingers[3].position - fingers[12].position);
            if (axeSwing)
            {
                palm = natural * Vector3.forward;
                axis = natural * Vector3.up;
                outside = Vector3.Cross(axis, palm) * side;
            }
            else wrist.rotation = Quaternion.LookRotation(palm, axis) * Quaternion.Inverse(natural) * wrist.rotation;

            var middle = fingers[6].position;
            float width = Vector3.Distance(fingers[3].position, fingers[12].position);
            float radius = lighter ? .011f : .016f;
            var grip = middle - outside * (radius + .011f) - palm * .014f;
            if (lighter) grip += axis * (width * .47f);
            item.SetPositionAndRotation(grip, Quaternion.LookRotation(palm, axis) *
                (lighter ? Quaternion.Euler(0, -90, 0) : Quaternion.identity));
            // Wrap the four fingers around the shaft, opposing the thumb.
            for (int i = 3; i < 15; i += 3)
            {
                var tip = fingers[i+2];
                if (tip == null || fingers[i] == null || fingers[i+1] == null) continue;
                Aim(fingers[i], fingers[i+1], -outside + palm * .61f);
                Aim(fingers[i+1], tip, -palm - outside * .68f);
                if (tip.childCount > 0) Aim(tip, tip.GetChild(0), outside * .54f - palm);
            }
            if (fingers[0] != null && fingers[1] != null && fingers[2] != null)
            {
                Aim(fingers[0], fingers[1], palm - outside + axis * .7f);
                Aim(fingers[1], fingers[2], palm - outside * .45f + axis * .2f);
            }
        }
    }
}
