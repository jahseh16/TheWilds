using System;
using UnityEngine;
using UnityEngine.Serialization;
using Wilds.Gameplay;

namespace Wilds
{
    // Keep existing pickup prefab IDs stable.
    public enum ItemType { Log = 0, Stone = 1, Stick = 2, Leaf = 3, Sap = 4 }

    public class Inventory : MonoBehaviour
    {
        [FormerlySerializedAs("Logs"), SerializeField] int initialLogs = 0;
        [FormerlySerializedAs("Stones"), SerializeField] int initialStones = 0;
        public InventoryState State { get; } = new InventoryState(StarterRules.Limits);
        public int Logs => State.Shoulders.Logs;
        public int Stones => State[ItemId.Stone];
        public event Action Changed;

        void Awake()
        {
            for (int i = 0; i < initialLogs && State.Shoulders.TryLift(); i++) { }
            if (initialStones > 0) State.TryAdd(ItemId.Stone, Mathf.Min(initialStones, State.Limits[ItemId.Stone]));
        }

        internal void NotifyChanged() => Changed?.Invoke();
    }
}
