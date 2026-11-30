using System;
using UnityEngine;

namespace Wilds
{
    /// <summary>Hit (chop/mine nearest node in front) and Pickup (collect nearby drops).</summary>
    public class PlayerActions : MonoBehaviour
    {
        public InputBridge input;
        public Inventory inventory;
        public float hitCooldown = 0.45f;
        public event Action<string> Message;
        public event Action Swung;
        float nextHit;

        void Update()
        {
            if (input.ConsumeHit() && Time.time >= nextHit) { nextHit = Time.time + hitCooldown; DoHit(); }
            if (input.ConsumePickup()) DoPickup();
        }

        void DoHit()
        {
            Swung?.Invoke();
            Vector3 c = transform.position + transform.forward * 1.1f + Vector3.up;
            var cols = Physics.OverlapSphere(c, 1.6f, ~0, QueryTriggerInteraction.Ignore);
            ResourceNode best = null; float bd = float.MaxValue;
            foreach (var col in cols)
            {
                var n = col.GetComponentInParent<ResourceNode>();
                if (n == null) continue;
                float d = (n.transform.position - transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = n; }
            }
            if (best != null) best.Hit(); else Message?.Invoke("Nada que golpear aquí");
        }

        void DoPickup()
        {
            var cols = Physics.OverlapSphere(transform.position, 2.6f, ~0, QueryTriggerInteraction.Collide);
            int got = 0;
            foreach (var col in cols)
            {
                var it = col.GetComponentInParent<ItemPickup>();
                if (it == null) continue;
                inventory.Add(it.type, it.amount);
                Destroy(it.gameObject);
                got++;
            }
            if (got == 0) Message?.Invoke("Nada que recoger cerca");
        }
    }
}
