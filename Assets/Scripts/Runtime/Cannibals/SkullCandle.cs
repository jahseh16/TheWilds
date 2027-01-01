using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The candle on the skull of the shaman's staff: a small flame (a handful of particles), a soft light without shadows and the
    /// wax that carries them. Lit at night and out by day: CannibalDirector decides it from the clock every device shares.
    /// The wax leans with the staff; the flame always points up. Far away only the flame is drawn, the light is put out.
    /// </summary>
    [DefaultExecutionOrder(105)]                     // after the Animator and FootGrounding have placed the chest
    public class SkullCandle : MonoBehaviour
    {
        [SerializeField] GameObject fire;            // flame and light
        [SerializeField] Light lamp;
        const float LightReach = 50f;                // m from the camera: he watches from 35 to 45

        Transform eye;
        public bool Lit { get => fire != null && fire.activeSelf; set { if (fire != null && fire.activeSelf != value) fire.SetActive(value); } }

        void LateUpdate()
        {
            if (!Lit) return;
            fire.transform.rotation = Quaternion.identity;
            if (eye == null) { var cam = Camera.main; if (cam == null) return; eye = cam.transform; }
            bool near = (eye.position - transform.position).sqrMagnitude < LightReach * LightReach;
            if (lamp != null && lamp.gameObject.activeSelf != near) lamp.gameObject.SetActive(near);
        }

#if UNITY_EDITOR
        public void Configure(GameObject f, Light l) { fire = f; lamp = l; }
#endif
    }
}
