using UnityEngine;

namespace Wilds
{
    /// <summary>Plays the survivor's baked clips (idle, walk, run, chop, jump) from the controller's state.</summary>
    public class AvatarAnimator : MonoBehaviour
    {
        public Animation anim;
        public PlayerController controller;
        public PlayerActions actions;
        public float walkClipSpeed = 1.6f;   // m/s the walk clip was authored at
        public float runClipSpeed = 4.5f;
        string current;
        float chopUntil;

        void OnEnable() { if (actions != null) actions.Swung += OnSwing; }
        void OnDisable() { if (actions != null) actions.Swung -= OnSwing; }

        void OnSwing()
        {
            var st = anim["chop"];
            if (st == null) return;
            st.time = 0f;
            anim.CrossFade("chop", 0.08f);
            current = "chop";
            chopUntil = Time.time + st.length / Mathf.Max(0.01f, st.speed) * 0.9f;
        }

        void Update()
        {
            if (anim == null || controller == null) return;
            string next;
            float speed = controller.Speed;
            if (!controller.Grounded && controller.AirTime > 0.18f) next = "jump";
            else if (Time.time < chopUntil) next = "chop";
            else if (speed > 3.6f) next = "run";
            else if (speed > 0.25f) next = "walk";
            else next = "idle";

            if (next == "walk") anim["walk"].speed = Mathf.Clamp(speed / walkClipSpeed, 0.6f, 1.6f);
            if (next == "run") anim["run"].speed = Mathf.Clamp(speed / runClipSpeed, 0.7f, 1.4f);
            if (next != current && anim[next] != null)
            {
                anim.CrossFade(next, next == "jump" ? 0.1f : 0.2f);
                current = next;
            }
        }
    }
}
