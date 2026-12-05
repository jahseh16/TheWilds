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
        }
    }
}
