using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The pack leader's torch: raises the "Torch" layer of the Animator (one arm, by Avatar Mask) over whatever the body
    /// is doing. Lower() puts the arm back under the base animation and puts the flame out (day, death, water); Raise() lights it again.
    /// The mask leaves the chest to the body's clip, and a hunched chest tips the arm: the torch itself stays nearly upright.
    /// </summary>
    [DefaultExecutionOrder(105)]                     // after the Animator and FootGrounding have placed the hand
    public class CannibalTorch : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] GameObject torch;
        [SerializeField] Quaternion grip = Quaternion.identity;                  // the torch in the hand's own space
        [SerializeField] float lean = 12f;                                       // deg forward
        [SerializeField, Range(0f, 1f)] float upright = 0.85f;                   // 0 = follows the wrist, 1 = always the same

        const float LightAhead = 0.4f;                   // m: a light inside the wrap burns it out and leaves the face dark

        Light lamp;
        Transform lightAnchor;
        bool raised = true;
        int layer = -1;

        void OnEnable() { raised = true; if (torch != null) torch.SetActive(true); }

        public void Raise()
        {
            raised = true;
            if (torch != null) torch.SetActive(true);
        }

        public void Lower()
        {
            raised = false;
            if (torch != null) torch.SetActive(false);
        }

        void Update()
        {
            if (animator == null || !animator.isInitialized) return;
            if (layer < 0) layer = animator.GetLayerIndex("Torch");
            if (layer < 0) return;
            float to = raised ? 1f : 0f, w = animator.GetLayerWeight(layer);
            if (w != to) animator.SetLayerWeight(layer, Mathf.MoveTowards(w, to, Time.deltaTime * 4f));
        }

        void LateUpdate() { if (raised) Settle(); }

        /// <summary>Turns the torch from the wrist's direction towards upright.</summary>
        public void Settle()
        {
            if (torch == null) return;
            var t = torch.transform;
            t.localRotation = grip;
            t.rotation = Quaternion.Slerp(t.rotation, transform.rotation * Quaternion.Euler(lean, 0f, 0f), upright);
            if (lamp == null) lamp = torch.GetComponentInChildren<Light>();
            if (lightAnchor == null) lightAnchor = t.Find("LightAnchor");
            if (lamp != null) lamp.transform.position =
                (lightAnchor != null ? lightAnchor.position : t.TransformPoint(0f, 0.62f, 0f)) + transform.forward * LightAhead;
        }

#if UNITY_EDITOR
        public void Configure(Animator a, GameObject t) { animator = a; torch = t; grip = t.transform.localRotation; }
#endif
    }
}
