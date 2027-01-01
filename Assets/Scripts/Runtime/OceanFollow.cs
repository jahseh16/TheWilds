using UnityEngine;

namespace Wilds
{
    /// <summary>Keeps the dense part of the ocean grid under the camera. Waves use world space.</summary>
    public class OceanFollow : MonoBehaviour
    {
        public Transform target;
        public float seaLevel = 0f;

        void LateUpdate()
        {
            if (target == null) { var c = Camera.main; if (c == null) return; target = c.transform; }
            var p = target.position;
            transform.position = new Vector3(p.x, seaLevel, p.z);
        }
    }
}
