using System;
using UnityEngine;
using Wilds.Gameplay;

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
        /// <summary>A weapon can take over GOLPEAR instead of chopping; returns true when it handled the press. CannibalDirector gets first refusal.</summary>
        public Func<bool, bool> FireOverride;
        readonly Collider[] nearby = new Collider[64];
        BuildSystem build;
        float nextHit, nextHint;
        public string PickupHint { get; private set; }

        void Start()
        {
            build = inventory.GetComponent<BuildSystem>();
            input.Shoulders = inventory.State.Shoulders;
        }

        /// <summary>Shows a short message on the HUD.</summary>
        public void Say(string m) => Message?.Invoke(m);

        void Update()
        {
            bool pressed = input.ConsumeHit();
            bool pickup = input.ConsumePickup();
            if (input.Crafting || (build != null && build.Previewing)) return;
            if (inventory.State.Shoulders.IsLoaded)
            {
                if (pressed) Say("Suelta los troncos para golpear");
            }
            else if (FireOverride != null && FireOverride(pressed)) { }
            else if (pressed && Time.time >= nextHit) { nextHit = Time.time + hitCooldown; DoHit(); }
            if (pickup || Time.time >= nextHint)
            {
                nextHint = Time.time + 0.125f;
                CheckPickup(pickup);
            }
        }

        void DoHit()
        {
            if (inventory.State.Equipped == ItemId.Spear || inventory.State.Equipped == ItemId.Torch)
            {
                LastSwingHadTarget = false;
                Swung?.Invoke();
                return;
            }
            Vector3 c = transform.position + transform.forward * 1.1f + Vector3.up;
            int count = Physics.OverlapSphereNonAlloc(c, 1.6f, nearby, ~0, QueryTriggerInteraction.Ignore);
            ResourceNode best = null; float bd = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var n = nearby[i].GetComponentInParent<ResourceNode>();
                if (n == null) continue;
                var delta = n.transform.position - transform.position;
                float d = delta.sqrMagnitude;
                if (n.field != null)
                {
                    if (Vector3.Dot(delta, transform.forward) <= 0 || d > 2.6f * 2.6f) continue;
                    if (Physics.Linecast(transform.position + Vector3.up * 1.3f, n.transform.position + Vector3.up,
                        out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                        hit.collider.GetComponentInParent<ResourceNode>() != n) continue;
                }
                if (d < bd) { bd = d; best = n; }
            }
            if (best != null && best.drop == ItemType.Log && !inventory.State.CanChop)
            {
                Say("Equipa un hacha de piedra");
                return;
            }
            LastSwingHadTarget = best != null;
            Swung?.Invoke();
            if (best != null) best.Hit(transform.position); else Message?.Invoke("Nada que golpear aquí");
        }

        // Compare pooled ground resources with the existing physical drops. When one
        // stack is full the player can still pick up another item within reach.
        void CheckPickup(bool take)
        {
            var pack = inventory.State;
            var position = transform.position;
            var forward = build != null && build.rig != null
                ? Quaternion.Euler(0, build.rig.Yaw, 0) * Vector3.forward : transform.forward;
            float score = float.PositiveInfinity;
            ItemPickup drop = null;
            HarvestStock stock = default;
            int count = Physics.OverlapSphereNonAlloc(position, 2.6f, nearby, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var item = nearby[i].GetComponentInParent<ItemPickup>();
                if (item == null || item.amount <= 0 || item == drop) continue;
                var delta = item.transform.position - position;
                if (delta.sqrMagnitude > 2.6f * 2.6f) continue;
                var candidate = new HarvestStock(new ItemAmount((ItemId)item.type, item.amount));
                float rank = delta.sqrMagnitude - Vector3.Dot(forward, delta.normalized);
                if (!candidate.CanCollect(pack)) rank += 10f;
                if (rank >= score || !GroundProbe.Visible(position, item.transform.position)) continue;
                score = rank;
                drop = item;
                stock = candidate;
            }

            var field = build != null ? build.ResourcesNearby : null;
            var node = field?.Nearest(position, forward, pack, ref score);
            if (node != null) stock = node.Stock;
            if (stock.Empty)
            {
                PickupHint = null;
                if (take) Say("Nada que recoger cerca");
                return;
            }
            PickupHint = node != null ? node.Label : drop.type == ItemType.Log ? "Tronco" : "Piedra";
            if (!take) return;

            int sticks = pack[ItemId.Stick], leaves = pack[ItemId.Leaf];
            if (!(node != null ? field.Collect(node, pack) : stock.Collect(pack)))
            {
                Say(stock.Item == ItemId.Log ? "Ya cargas dos troncos" : "Sin espacio para este recurso");
                return;
            }
            if (node == null && --drop.amount == 0)
            {
                drop.gameObject.SetActive(false);
                Destroy(drop.gameObject);
            }
            int foliage = pack[ItemId.Leaf] - leaves;
            bool pickedStick = pack[ItemId.Stick] > sticks;
            LastPicked = foliage > 0 && !pickedStick ? ItemType.Leaf : (ItemType)stock.Item;
            inventory.NotifyChanged();
            PickedUp?.Invoke();
            if (foliage > 0) Say((pickedStick ? "+1 palo · " : "") + $"+{foliage} hoja" + (foliage == 1 ? "" : "s"));
            else if (LastPicked == ItemType.Sap) Say("+1 savia");
            else Say(pickedStick ? "+1 palo" : LastPicked == ItemType.Log ? "+1 tronco" : "+1 piedra");
            PickupHint = null;
            nextHint = 0;
        }
    }
}
