using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Drives the survivor's Animator (Assets/Art/Generated/Characters/Survivor.controller, built by Phase4Fauna) from the
    /// controller's state: a 1D locomotion blend tree on the real ground speed (thresholds = the speeds the clips were
    /// authored at, so the feet do not slide), jump start/loop/land, and an upper-body layer for chop, punch and pick up.
    /// The clips have no root motion: PlayerController moves the body, the Animator only poses it.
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

        /// <summary>A firearm is in the hand (aim pose). Set by the weapon; the game has none yet.</summary>
        public bool Armed { get; set; }

        PlayerHealth health;
        Camera cam;

        // combat (the upper-body "Actions" layer of Survivor.controller; triggers and parameters sync through NetworkAnimator)
        public void Shoot() { if (animator != null) Trigger(ShootId); }
        public void Reload() { if (animator != null) Trigger(ReloadId); }
        /// <summary>A hit reaction: mostly the chest, now and then the head.</summary>
        public void Hit() { if (animator != null) Trigger(Random.value < 0.25f ? HitHeadId : HitId); }
        public void Die() { if (animator != null) Trigger(DieId); }
        public void Revive() { if (animator != null) Trigger(ReviveId); }

        void OnEnable()
        {
            if (actions == null) return;
            actions.Swung += OnSwing;
            actions.PickedUp += OnPickup;
        }

        void OnDisable()
        {
            if (actions == null) return;
            actions.Swung -= OnSwing;
            actions.PickedUp -= OnPickup;
        }

        void OnSwing()
        {
            if (animator == null) return;
            // an axe swing at a tree or rock, a jab at the air
            Trigger(actions.LastSwingHadTarget ? ChopId : PunchId);
        }

        void OnPickup()
        {
            if (animator != null) Trigger(PickupId);
        }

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
    }
}
