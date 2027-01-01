using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The body of a cannibal on this device: clips, torch or candle, steps and voice. It decides nothing. Alone and on the host
    /// CannibalDirector moves it; on the other devices it slides between the positions that arrive ten times a second. The speed
    /// shown is measured from how the body really moves, so it needs no message and the feet always agree with the ground.
    /// </summary>
    [DisallowMultipleComponent]
    public class Cannibal : MonoBehaviour
    {
        static readonly int SpeedId = Animator.StringToHash("Speed"), StalkId = Animator.StringToHash("Stalk"), LocomotionId = Animator.StringToHash("Locomotion");
        static readonly int[] Acts =
        {
            0, Animator.StringToHash("Attack"), Animator.StringToHash("Punch"), Animator.StringToHash("Heavy"), Animator.StringToHash("Shout"), Animator.StringToHash("Hit"),
            Animator.StringToHash("Stagger"), 0, Animator.StringToHash("Die"), Animator.StringToHash("DieBack"), Animator.StringToHash("DieSlow"),
        };
        const float StepsEvery = 1.9f;               // s: the recording is a stretch of walking, not one step

        public CannibalType Type { get; private set; }
        public int Slot { get; private set; }
        public bool Active => gameObject.activeSelf;
        public bool Dead { get; private set; }
        public bool Menacing { get; set; }           // standing still, staring at somebody
        public bool Stalking { get; set; }           // crouched
        public byte Life { get; private set; }       // which of the cannibals that used this body, one after another
        public bool OnScreen => body != null && body.isVisible;

        Animator animator; CannibalTorch torch; SkullCandle candle; Renderer body; GameAudio sound;
        Vector3 last, from, to; float shown, yawFrom, yawTo, slide, slideTime, nextSteps;
        bool remote;

        public void Init(CannibalType type, int slot, GameAudio audio)
        {
            Type = type; Slot = slot; sound = audio;
            animator = GetComponentInChildren<Animator>(true); torch = GetComponent<CannibalTorch>();
            candle = GetComponentInChildren<SkullCandle>(true); body = GetComponentInChildren<SkinnedMeshRenderer>(true);
            gameObject.SetActive(false);
        }

        public void Appear(Vector3 p, float yaw, byte life, bool night, bool isRemote)
        {
            Life = life; Dead = Menacing = Stalking = false; remote = isRemote;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
            last = from = to = p; yawFrom = yawTo = yaw; slide = slideTime = 1f; shown = 0f; nextSteps = Time.time + 0.5f;
            gameObject.SetActive(true);              // the Animator starts again from its first state
            SetNight(night);
        }

        public void Vanish() { gameObject.SetActive(false); }

        public void SetNight(bool night)
        {
            bool lit = night && !Dead;
            if (torch != null) { if (lit) torch.Raise(); else torch.Lower(); }
            if (candle != null) candle.Lit = lit;
        }

        /// <summary>Another device: where it was told to be, a tenth of a second from now.</summary>
        public void MoveTo(Vector3 p, float yaw, float seconds)
        {
            if ((p - transform.position).sqrMagnitude > 36f) { transform.position = last = p; }        // a lost stretch: no long slide
            from = transform.position; to = p; yawFrom = transform.eulerAngles.y; yawTo = yaw; slide = 0f; slideTime = Mathf.Clamp(seconds, 0.08f, 0.3f);
        }

        public void Play(CannibalAct act)
        {
            var at = transform.position; bool woman = Type.woman;
            bool dying = act >= CannibalAct.Die;
            if (dying) { Dead = true; SetNight(false); }
            if (Acts[(int)act] != 0) animator.SetTrigger(Acts[(int)act]);
            if (sound == null) return;
            switch (act)
            {
                case CannibalAct.Shout: sound.Cannibal(CannibalCue.Scream, at, woman); break;
                case CannibalAct.Scratch: case CannibalAct.Punch: case CannibalAct.Heavy: sound.Cannibal(CannibalCue.Effort, at, woman); break;
                case CannibalAct.Hurt: case CannibalAct.Stagger: case CannibalAct.Flinch: sound.Cannibal(CannibalCue.Blow, at, woman); sound.Cannibal(CannibalCue.Hurt, at, woman); break;
                case CannibalAct.Die: case CannibalAct.DieBack: case CannibalAct.DieSlow: sound.Cannibal(CannibalCue.Blow, at, woman); sound.Cannibal(CannibalCue.Death, at, woman); break;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (remote && slide < 1f)
            {
                slide = Mathf.Min(1f, slide + dt / slideTime);
                transform.SetPositionAndRotation(Vector3.Lerp(from, to, slide), Quaternion.Euler(0f, Mathf.LerpAngle(yawFrom, yawTo, slide), 0f));
            }
            var p = transform.position; var step = p - last; last = p; step.y = 0f;
            shown = Mathf.Lerp(shown, Mathf.Min(step.magnitude / dt, 9f), 1f - Mathf.Exp(-9f * dt));
            if (shown < 0.02f) shown = 0f;
            animator.SetFloat(SpeedId, Dead ? 0f : shown);
            animator.SetBool(StalkId, Stalking && !Dead);
            // a roar lasts five seconds: if the body already runs, the legs run too
            if (!Dead && shown > 2f && !animator.IsInTransition(0))
            {
                int state = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                for (int i = 1; i <= (int)CannibalAct.Stagger; i++) if (Acts[i] == state) { animator.CrossFadeInFixedTime(LocomotionId, 0.25f, 0); break; }
            }
            if (shown > 0.8f && !Dead && Time.time >= nextSteps)
            {
                nextSteps = Time.time + StepsEvery / Mathf.Lerp(0.9f, 1.25f, Mathf.InverseLerp(1f, 5f, shown));
                if (sound != null) sound.Cannibal(CannibalCue.Steps, p, Type.woman);
            }
        }
    }
}
