using UnityEngine;

namespace Wilds.Gameplay
{
    // Put this component on the prefab root, alongside the solid collider.
    // The fire point is a child containing only the flame, light and their effects.
    [DisallowMultipleComponent]
    public sealed class CampfireVisual : MonoBehaviour
    {
        [Tooltip("Hijo con la llama y la luz. La madera y las piedras quedan fuera.")]
        [SerializeField] Transform firePoint = null;

        public Transform FirePoint => firePoint;
        public bool HasPoint => firePoint != null && firePoint != transform && firePoint.IsChildOf(transform);

        internal void Initialize()
        {
            firePoint.gameObject.SetActive(false);
            var lamp = firePoint.GetComponentInChildren<Light>(true);
            if (lamp != null && !lamp.TryGetComponent<FireFlicker>(out _))
                lamp.gameObject.AddComponent<FireFlicker>();
        }

        internal void SetLit(bool lit) => firePoint.gameObject.SetActive(lit);
    }
}
