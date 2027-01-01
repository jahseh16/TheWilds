using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Drives the survivor's Animator (PlayerHumanoid.controller, built by AnimationSetup) from what this device's survivor
    /// does: gait, jump, swimming, hauling logs, axe, fist, picking up, drinking, working on the mat, talking, blows and death.
    /// It only reads the game and never decides anything in it. Root motion is off. The same in Solo and in a room: there
    /// NetworkAnimator repeats the parameters on the other devices, where this component is off.
    /// </summary>
    public class AvatarAnimator : MonoBehaviour
    {
        public Animator animator;
        public PlayerController controller;
        public PlayerActions actions;
        public float airborneAfter = 0.12f;      // s off the ground before the jump/fall pose (small bumps stay on foot)
        [Tooltip("Multiplayer: triggers go through it so the other players see the swing / pick up (owner authority).")]
        public Unity.Netcode.Components.NetworkAnimator netAnimator;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int AirborneId = Animator.StringToHash("Airborne");
        static readonly int ChopId = Animator.StringToHash("Chop");
        static readonly int PunchId = Animator.StringToHash("Punch");
        static readonly int PickupId = Animator.StringToHash("Pickup");
        static readonly int AimId = Animator.StringToHash("Aim");
        static readonly int AimPitchId = Animator.StringToHash("AimPitch");
        static readonly int ShootId = Animator.StringToHash("Shoot");
        static readonly int ReloadId = Animator.StringToHash("Reload");
        static readonly int HitId = Animator.StringToHash("Hit");
        static readonly int HitHeadId = Animator.StringToHash("HitHead");
        static readonly int DieId = Animator.StringToHash("Die");
        static readonly int ReviveId = Animator.StringToHash("Revive");

        static readonly int SwimId = Animator.StringToHash("Swim"), CarryId = Animator.StringToHash("Carry"), WorkId = Animator.StringToHash("Work"),
            TalkId = Animator.StringToHash("Talk"), AttackId = Animator.StringToHash("Attack"), Attack2Id = Animator.StringToHash("Attack2"), DrinkId = Animator.StringToHash("Drink"), DieFastId = Animator.StringToHash("DieFast"), CrouchId = Animator.StringToHash("Crouch");

        // water this deep over the feet floats the survivor; a little less lets it stand again
        const float SwimFrom = 1.35f, SwimUntil = 1.15f, SwingSeconds = 0.6f, TalkAfter = 5f, TalkRange = 3.5f, KneelDepth = 0.35f;
        float nextLook, nextSwing, stillSince;
        bool swimming, backhand;

        /// <summary>A firearm is in the hand (aim pose). Set by the weapon; the game has none yet.</summary>
        public bool Armed { get; set; }

        PlayerHealth health;
        Camera cam;

        // combat (the Humanoid controller; triggers and parameters sync through NetworkAnimator)
        public void Shoot() { if (animator != null) Trigger(ShootId); }
        public void Reload() { if (animator != null) Trigger(ReloadId); }
        /// <summary>A hit reaction: mostly the chest, now and then the head.</summary>
        public void Hit() { if (animator != null) Trigger(Random.value < 0.25f ? HitHeadId : HitId); }
        /// <summary>A slow fall that ends shaking on the ground, or a quick one.</summary>
        public void Die() { if (animator != null) Trigger(Random.value < 0.5f ? DieFastId : DieId); }

        /// <summary>Another body for this survivor (man or woman). Before the game starts: CameraRig and the network look for the body only once.</summary>
        public void Wear(GameObject visual)
        {
            var old = animator.transform;
            while (old.parent != transform) old = old.parent;
            var body = Instantiate(visual, transform); body.name = visual.name;
            body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            animator = body.GetComponentInChildren<Animator>();
            old.gameObject.SetActive(false); old.SetParent(null); Destroy(old.gameObject);
        }
        public void Revive() { if (animator != null) Trigger(ReviveId); }

        void Start()
        {
            if (!TryGetComponent<NetworkPlayer>(out _)) SurvivorHands.Bind(this, null);
        }

        void OnEnable()
        {
            GameAudio.Drank += OnDrink;
            if (actions == null) return;
            actions.Swung += OnSwing;
            actions.PickedUp += OnPickup;
        }

        void OnDisable()
        {
            GameAudio.Drank -= OnDrink;
            if (actions == null) return;
            actions.Swung -= OnSwing;
            actions.PickedUp -= OnPickup;
        }

        void OnSwing()
        {
            // tapping faster than the arm moves must not leave swings waiting for later
            if (animator == null || Time.time < nextSwing) return;
            nextSwing = Time.time + SwingSeconds;
            // a chop at a tree or rock; at the air, the axe if there is one and the fist if not
            bool axe = actions.inventory != null && actions.inventory.State.CanChop;
            if (axe && !actions.LastSwingHadTarget) backhand = !backhand;          // one way, then back
            Trigger(actions.LastSwingHadTarget ? ChopId : !axe ? PunchId : backhand ? AttackId : Attack2Id);
        }

        /// <summary>A blow at a cannibal: PlayerActions does not swing for it (CannibalDirector takes the press).</summary>
        public void Strike(bool axe)
        {
            if (animator == null) return;
            nextSwing = Time.time + SwingSeconds;
            if (axe) backhand = !backhand;
            Trigger(!axe ? PunchId : backhand ? AttackId : Attack2Id);
        }

        void OnPickup()
        {
            if (animator != null) Trigger(PickupId);
        }

        void OnDrink()
        {
            // kneels at the water's edge; with the water over the knees it only bends, or the head would go under
            if (animator != null) Trigger(WaterDepth() > KneelDepth ? PickupId : DrinkId);
        }

        float WaterDepth() => FootGrounding.WaterLevel != null ? FootGrounding.WaterLevel(transform.position) - transform.position.y : float.NegativeInfinity;

        void Trigger(int id)
        {
            if (netAnimator != null && netAnimator.IsSpawned) netAnimator.SetTrigger(id);
            else animator.SetTrigger(id);
        }

        void Update()
        {
            if (animator == null || controller == null) return;
            animator.SetFloat(SpeedId, controller.Speed, 0.1f, Time.deltaTime);   // damped: no snapping between gaits
            animator.SetBool(AirborneId, !controller.Grounded && controller.AirTime > airborneAfter);
            animator.SetBool(CrouchId, controller.Crouching);

            if (Time.time >= nextLook) { nextLook = Time.time + 0.15f; LookAround(); }

            // a firearm out (and alive): the upper body holds the aim pose, pitched with where the camera looks
            if (health == null) health = GetComponent<PlayerHealth>();
            bool aim = Armed && (health == null || health.Alive);
            animator.SetBool(AimId, aim);
            if (aim)
            {
                if (cam == null) cam = Camera.main;
                if (cam != null)
                {
                    float deg = Mathf.Asin(Mathf.Clamp(cam.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
                    animator.SetFloat(AimPitchId, Mathf.Clamp(deg / 45f, -1f, 1f), 0.1f, Time.deltaTime);   // -1 down .. +1 up
                }
            }
        }

        /// <summary>The slow changes, a few times a second.</summary>
        void LookAround()
        {
            var p = transform.position;
            float depth = WaterDepth();
            swimming = depth > (swimming ? SwimUntil : SwimFrom);
            animator.SetBool(SwimId, swimming);
            var input = controller.input;
            animator.SetBool(CarryId, input != null && input.Shoulders?.IsLoaded == true);
            // the pause also holds the controls, but nobody works there
            var menu = NetworkMenu.Instance;
            animator.SetBool(WorkId, input != null && input.Crafting && (menu == null || !menu.Paused));
            if (controller.Speed > 0.2f) stillSince = Time.time;
            animator.SetBool(TalkId, Time.time - stillSince > TalkAfter && CompanyNear(p));
        }

        /// <summary>Another survivor standing close in front.</summary>
        bool CompanyNear(Vector3 p)
        {
            foreach (var other in NetworkPlayer.All)
            {
                if (other == null || other.transform == transform) continue;
                var d = other.transform.position - p; d.y = 0f;
                if (d.sqrMagnitude < TalkRange * TalkRange && Vector3.Dot(d.normalized, transform.forward) > 0.5f) return true;
            }
            return false;
        }
    }
}
