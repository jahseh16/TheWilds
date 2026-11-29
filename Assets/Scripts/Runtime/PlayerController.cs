using UnityEngine;

namespace Wilds
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public InputBridge input;
        public CameraRig rig;
        public float speed = 4.5f;
        CharacterController cc;
        float vy;

        void Awake() { cc = GetComponent<CharacterController>(); }

        void Update()
        {
            var yaw = Quaternion.Euler(0, rig.Yaw, 0);
            Vector3 dir = yaw * Vector3.forward * input.Move.y + yaw * Vector3.right * input.Move.x;
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            if (cc.isGrounded && vy < 0f) vy = -2f;
            vy -= 20f * Time.deltaTime;
            cc.Move((dir * speed + Vector3.up * vy) * Time.deltaTime);
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
        }
    }
}
