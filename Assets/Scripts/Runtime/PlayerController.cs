using UnityEngine;

namespace Wilds
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public InputBridge input;
        public CameraRig rig;
        public float walkSpeed = 2.6f;
        public float runSpeed = 5.6f;
        public float jumpSpeed = 6.5f;
        public float crouchSpeed = 1.5f;
        const float CrouchHeight = 1.15f;            // m: the capsule while sneaking
        CharacterController cc;
        float vy, standHeight, skin;

        public float Speed { get; private set; }
        public bool Grounded { get; private set; } = true;
        public float AirTime { get; private set; }
        /// <summary>Sneaking: slower, lower, and seen from half as far (CannibalDirector).</summary>
        public bool Crouching { get; private set; }

        void Awake() { cc = GetComponent<CharacterController>(); standHeight = cc.height; skin = cc.center.y - standHeight * 0.5f; }

        void OnDisable() { if (input != null) input.StandUp(); if (cc != null) SetLow(false); }

        void Update()
        {
            var yaw = Quaternion.Euler(0, rig.Yaw, 0);
            Vector3 dir = yaw * Vector3.forward * input.Move.y + yaw * Vector3.right * input.Move.x;
            float mag = Mathf.Min(1f, dir.magnitude);
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            // a light push walks, a full push (or Shift) runs
            float target = input.Shoulders?.IsLoaded != true && (mag > 0.8f || input.Run) ? runSpeed : walkSpeed;
            Sneak();
            if (Crouching) target = crouchSpeed;
            Vector3 vel = dir * target;
            if (cc.isGrounded && vy < 0f) vy = -2f;
            bool wantJump = input.ConsumeJump();   // always consumed so a press in mid-air is not queued
            if (wantJump && Crouching) input.StandUp();     // the first press only stands up
            else if (cc.isGrounded && wantJump) vy = jumpSpeed;
            vy -= 20f * Time.deltaTime;
            var before = transform.position;
            cc.Move((vel + Vector3.up * vy) * Time.deltaTime);
            var moved = transform.position - before; moved.y = 0f;
            Speed = Time.deltaTime > 0f ? moved.magnitude / Time.deltaTime : 0f;
            Grounded = cc.isGrounded;
            AirTime = Grounded ? 0f : AirTime + Time.deltaTime;
            // first person: the body always faces where the camera looks (strafing; hits land in front of the view)
            if (rig.FirstPerson) transform.rotation = Quaternion.Euler(0f, rig.Yaw, 0f);
            else if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
        }

        void Sneak()
        {
            // no sneaking with logs on the shoulder, nor where the water reaches the chest
            if (input.Crouch && (input.Shoulders?.IsLoaded == true || AirTime > 0.5f
                || (FootGrounding.WaterLevel != null && FootGrounding.WaterLevel(transform.position) - transform.position.y > 0.8f))) input.StandUp();
            if (input.Crouch == Crouching) return;
            // under something low it stays down until there is room
            if (Crouching && Physics.SphereCast(transform.position + Vector3.up * (CrouchHeight - cc.radius), cc.radius * 0.9f, Vector3.up, out _,
                standHeight - CrouchHeight + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            SetLow(input.Crouch);
        }

        void SetLow(bool low)
        {
            if (Crouching == low) return;
            Crouching = low;
            cc.height = low ? CrouchHeight : standHeight;
            cc.center = new Vector3(cc.center.x, skin + cc.height * 0.5f, cc.center.z);
        }
    }
}
