using UnityEngine;

namespace Wilds
{
    /// <summary>Keeps the (4-vertex) sea quad under the camera so it always reaches the horizon.</summary>
    public class OceanFollow : MonoBehaviour
    {
        public Transform target;
        public float seaLevel = 0f;
        public float snap = 16f;

        void LateUpdate()
        {
            if (target == null) { var c = Camera.main; if (c == null) return; target = c.transform; }
            var p = target.position;
            transform.position = new Vector3(Mathf.Round(p.x / snap) * snap, seaLevel, Mathf.Round(p.z / snap) * snap);
        }
    }
}
