using UnityEngine;

namespace Wilds
{
    /// <summary>Simple third-person orbit camera driven by InputBridge.LookDelta.</summary>
    public class CameraRig : MonoBehaviour
    {
        public Transform target;
        public InputBridge input;
        public float distance = 5.5f;
        public float height = 1.6f;
        public float Yaw;
        public float Pitch = 22f;

        void LateUpdate()
        {
            if (target == null) return;
            Yaw += input.LookDelta.x;
            Pitch = Mathf.Clamp(Pitch - input.LookDelta.y, -8f, 60f);
            var rot = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 pivot = target.position + Vector3.up * height;
            Vector3 back = rot * Vector3.back;
            float d = distance;
            if (Physics.SphereCast(pivot, 0.25f, back, out var hit, distance, ~0, QueryTriggerInteraction.Ignore))
                d = Mathf.Max(0.8f, hit.distance);
            transform.SetPositionAndRotation(pivot + back * d, rot);
        }
    }
}
