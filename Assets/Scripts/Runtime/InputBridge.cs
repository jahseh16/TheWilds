using UnityEngine;
using UnityEngine.InputSystem;

namespace Wilds
{
    /// <summary>Single place gameplay reads input from. Touch UI writes UiMove/UiLook; keyboard/mouse is an editor fallback.</summary>
    [DefaultExecutionOrder(-100)]
    public class InputBridge : MonoBehaviour
    {
        public Vector2 Move { get; private set; }
        public Vector2 LookDelta { get; private set; }
        public Vector2 UiMove;
        public Vector2 UiLook;
        bool hit, pickup, jump, toggleView;
        internal Gameplay.CarryState Shoulders { get; set; }
        internal bool Crafting { get; private set; }

        internal void SetCrafting(bool open)
        {
            Crafting = open;
            Move = LookDelta = UiMove = UiLook = Vector2.zero;
            Run = hit = pickup = jump = toggleView = UiHitHeld = Crouch = false;
        }

        public bool Run { get; private set; }
        /// <summary>The GOLPEAR / DISPARAR button is held down (touch), for automatic weapons.</summary>
        public bool UiHitHeld;
        /// <summary>The hit / fire key or button is held down right now.</summary>
        public bool HitHeld => !Crafting && Shoulders?.IsLoaded != true &&
            (UiHitHeld || (Keyboard.current != null && Keyboard.current.fKey.isPressed));

        /// <summary>Sneaking: on until asked again. There is no button for it yet (C on a keyboard).</summary>
        public bool Crouch { get; private set; }
        public void RequestCrouch() { Crouch = !Crouch; }
        public void StandUp() { Crouch = false; }

        public void RequestHit() { hit = true; }
        public void RequestPickup() { pickup = true; }
        public bool ConsumeHit() { bool v = hit; hit = false; return v; }
        public bool ConsumePickup() { bool v = pickup; pickup = false; return v; }
        public void RequestJump() { jump = true; }
        public bool ConsumeJump() { bool v = jump; jump = false; return v; }
        public void RequestToggleView() { toggleView = true; }
        public bool ConsumeToggleView() { bool v = toggleView; toggleView = false; return v; }

        void Update()
        {
            if (Crafting) return;
            Vector2 move = UiMove;
            Vector2 look = UiLook;
            UiLook = Vector2.zero;

            var kb = Keyboard.current;
            if (kb != null)
            {
                Vector2 k = Vector2.zero;
                if (kb.wKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed) k.x -= 1;
                if (k != Vector2.zero) move = k.normalized;
                if (kb.fKey.wasPressedThisFrame) hit = true;
                if (kb.eKey.wasPressedThisFrame) pickup = true;
                if (kb.spaceKey.wasPressedThisFrame) jump = true;
                if (kb.vKey.wasPressedThisFrame) toggleView = true;
                if (kb.cKey.wasPressedThisFrame) RequestCrouch();
                Run = kb.leftShiftKey.isPressed;
            }
            else Run = false;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed) look += mouse.delta.ReadValue() * 0.1f;

            Move = move;
            LookDelta = look;
        }
    }
}
