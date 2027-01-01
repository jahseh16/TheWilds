using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Wilds.Gameplay
{
    // Only used by CharacterMovementTest.unity. Production keeps PlayerController.
    [RequireComponent(typeof(CharacterController))]
    public sealed class HumanoidMovementTest : MonoBehaviour
    {
        public GameObject[] models;
        public AnimationClip[] clips;
        public Dropdown characterMenu, clipMenu;
        public Text status;
        public Camera view;
        public float walkSpeed = 2.6f, runSpeed = 5.6f;
        CharacterController body;
        Animator animator;
        Vector2 touch;
        bool running, crouching, jumping, preview;
        float vertical;
        int index;
        static readonly int speed = Animator.StringToHash("Speed"), crouch = Animator.StringToHash("Crouch");
        public Animator ActiveAnimator => animator;
        public int CharacterIndex => index;
        public bool Previewing => preview;
        public bool Grounded => body != null && body.isGrounded;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            SelectCharacter(0);
        }
        public void SelectCharacter(int value)
        {
            if (models == null || models.Length == 0) return;
            index = Mathf.Clamp(value, 0, models.Length - 1);
            for (int i = 0; i < models.Length; i++) models[i].SetActive(i == index);
            animator = models[index].GetComponentInChildren<Animator>();
            animator.applyRootMotion = false;
            animator.Rebind();
            ReturnToMovement();
        }
        public void SelectClip(int value)
        {
            if (value == 0) { ReturnToMovement(); return; }
            PlayClip(value - 1);
        }
        public void PlayClip(int value)
        {
            if (value < 0 || value >= clips.Length) return;
            preview = true;
            animator.CrossFadeInFixedTime("Base Layer.Clip_" + clips[value].name, .12f, 0, 0);
            if (status != null) status.text = models[index].name + " · " + clips[value].name;
        }
        public void ReturnToMovement()
        {
            preview = false;
            touch = Vector2.zero;
            if (animator == null) return;
            foreach (var parameter in animator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(parameter.nameHash);
            animator.SetBool(crouch, crouching);
            animator.SetBool("Airborne", false);
            animator.CrossFadeInFixedTime("Base Layer.Locomotion", .12f);
            if (clipMenu != null) clipMenu.SetValueWithoutNotify(0);
            if (status != null) status.text = models[index].name + " · Movimiento";
        }
        public void HoldDirection(Vector2 value) => touch = value;
        public void ToggleRun() => running = !running;
        public void ToggleCrouch() { crouching = !crouching; if (preview) ReturnToMovement(); }
        public void Jump() { if (!preview) jumping = true; }
        public void ResetPosition()
        {
            body.enabled = false;
            transform.SetPositionAndRotation(new Vector3(0, .1f, 0), Quaternion.identity);
            body.enabled = true;
            vertical = 0;
            ReturnToMovement();
        }
        void Update()
        {
            var keyboard = Keyboard.current;
            Vector2 movement = touch;
            bool sprint = running;
            bool low = crouching;
            if (keyboard != null)
            {
                movement += new Vector2((keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0) -
                    (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0),
                    (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0) -
                    (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0));
                sprint |= keyboard.leftShiftKey.isPressed;
                low |= keyboard.leftCtrlKey.isPressed;
                if (keyboard.spaceKey.wasPressedThisFrame) Jump();
                if (keyboard.escapeKey.wasPressedThisFrame) ReturnToMovement();
                if (keyboard.tabKey.wasPressedThisFrame)
                {
                    int next = (index + 1) % models.Length;
                    if (characterMenu != null) characterMenu.value = next;
                    else SelectCharacter(next);
                }
            }
            if (preview) movement = Vector2.zero;
            movement = Vector2.ClampMagnitude(movement, 1);
            float rate = low ? 1.3f : sprint ? runSpeed : walkSpeed;
            if (body.isGrounded && vertical < 0) vertical = -2;
            if (jumping && body.isGrounded && !preview)
            {
                vertical = 5.5f;
                animator.SetTrigger("Jump");
            }
            jumping = false;
            vertical += Physics.gravity.y * Time.deltaTime;
            var direction = new Vector3(movement.x, 0, movement.y);
            body.Move((direction * rate + Vector3.up * vertical) * Time.deltaTime);
            if (direction.sqrMagnitude > .001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 540 * Time.deltaTime);
            animator.SetFloat(speed, preview ? 0 : direction.magnitude * rate, .1f, Time.deltaTime);
            animator.SetBool(crouch, low);
            animator.SetBool("Airborne", !body.isGrounded && vertical > 0);
            if (transform.position.y < -10) ResetPosition();
        }
        void LateUpdate()
        {
            if (view == null) return;
            view.transform.position = transform.position + new Vector3(0, 2.7f, -5.2f);
            view.transform.LookAt(transform.position + Vector3.up);
        }
        void OnDisable() { touch = Vector2.zero; jumping = false; }
    }
}
