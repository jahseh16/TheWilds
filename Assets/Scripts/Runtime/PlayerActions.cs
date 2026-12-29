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
        public ItemType LastPicked { get; private set; }       // valid inside PickedUp
        public event Action PickedUp;                  // an item was collected (the survivor's pick-up gesture)
        public bool LastSwingHadTarget { get; private set; }   // valid inside Swung: a tree or rock is being hit
        /// <summary>A weapon can take over GOLPEAR instead of chopping; returns true when it handled the press. None yet.</summary>
        public Func<bool, bool> FireOverride;
        float nextHit;

        /// <summary>Shows a short message on the HUD.</summary>
        public void Say(string m) => Message?.Invoke(m);

        void Update()
        {
            bool pressed = input.ConsumeHit();
            if (FireOverride != null && FireOverride(pressed)) { }
            else if (pressed && Time.time >= nextHit) { nextHit = Time.time + hitCooldown; DoHit(); }
            if (input.ConsumePickup()) DoPickup();
        }

        void DoHit()
        {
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
            LastSwingHadTarget = best != null;
            Swung?.Invoke();
            if (best != null) best.Hit(transform.position); else Message?.Invoke("Nada que golpear aquí");
        }

        void DoPickup()
        {
            // one item per press: the nearest one in reach (towards where the survivor looks)
            var cols = Physics.OverlapSphere(transform.position, 2.6f, ~0, QueryTriggerInteraction.Collide);
            ItemPickup best = null; float bd = float.MaxValue;
            foreach (var col in cols)
            {
                var it = col.GetComponentInParent<ItemPickup>();
                if (it == null || it == best) continue;
                var to = it.transform.position - transform.position; to.y = 0f;
                float d = to.sqrMagnitude - 0.5f * Mathf.Max(0f, Vector3.Dot(to.normalized, transform.forward));   // slight preference for the one in front
                if (d < bd) { bd = d; best = it; }
            }
            if (best == null) { Message?.Invoke("Nada que recoger cerca"); return; }
            inventory.Add(best.type, best.amount);
            Destroy(best.gameObject);
            LastPicked = best.type;
            PickedUp?.Invoke();
        }
    }
}
