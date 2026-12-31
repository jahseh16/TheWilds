using System;
using UnityEngine;

namespace Wilds.Gameplay
{
    [CreateAssetMenu(menuName = "Wilds/Gameplay/Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [SerializeField] ItemId id = ItemId.Stick;
        [SerializeField] string displayName = "";
        [SerializeField] Sprite icon = null;
        [SerializeField, Min(1)] int capacity = 1;

        public ItemId Id => id;
        public string DisplayName => displayName;
        public Sprite Icon => icon;
        public int Capacity => id == ItemId.Log ? CarryState.Capacity : capacity;

        // Convert once at startup. Only backpack items participate in this table.
        public static ItemSet BackpackLimits(params ItemDefinition[] backpackItems)
        {
            var entries = new ItemAmount[backpackItems.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var item = backpackItems[i];
                if (item == null || item.Id == ItemId.Log) throw new ArgumentException("Invalid backpack item.");
                entries[i] = new ItemAmount(item.Id, item.Capacity);
            }
            return new ItemSet(entries);
        }
    }

    [Serializable]
    public struct ItemReference
    {
        [SerializeField] ItemDefinition item;
        [SerializeField, Min(1)] int count;

        public ItemAmount ToAmount()
        {
            if (item == null) throw new InvalidOperationException("Missing item definition.");
            return new ItemAmount(item.Id, count);
        }

        internal static ItemAmount[] ConvertAll(ItemReference[] entries)
        {
            var amounts = new ItemAmount[entries.Length];
            for (int i = 0; i < amounts.Length; i++) amounts[i] = entries[i].ToAmount();
            return amounts;
        }
    }
}
