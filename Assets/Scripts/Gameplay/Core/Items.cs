using System;

namespace Wilds.Gameplay
{
    // Stable IDs for saves. Log and Stone keep the original Wilds.ItemType values.
    public enum ItemId
    {
        Log = 0, Stone = 1, Stick = 2, Leaf = 3, Sap = 4, Cord = 5,
        Spear = 6, StoneAxe = 7, ReinforcedAxe = 8, Lighter = 9, Torch = 10
    }

    public readonly struct ItemAmount
    {
        public readonly ItemId Item;
        public readonly int Count;

        public ItemAmount(ItemId item, int count = 1)
        {
            if (!ItemSet.IsKnown(item)) throw new ArgumentOutOfRangeException(nameof(item));
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            Item = item;
            Count = count;
        }
    }

    // Immutable quantities shared by blueprints, recipes and capacity tables.
    public sealed class ItemSet
    {
        internal const int Size = (int)ItemId.Torch + 1;
        internal static bool IsKnown(ItemId item) => (uint)item < Size;

        readonly int[] counts = new int[Size];
        public int Total { get; }
        public int this[ItemId item] => counts[(int)item];

        public ItemSet(params ItemAmount[] entries)
        {
            if (entries == null || entries.Length == 0) throw new ArgumentException("Empty item set.");
            foreach (var entry in entries)
            {
                if (entry.Count <= 0) throw new ArgumentException("Invalid quantity.");
                int i = (int)entry.Item;
                if (counts[i] != 0) throw new ArgumentException("Duplicate item: " + entry.Item);
                counts[i] = entry.Count;
                Total = checked(Total + entry.Count);
            }
        }
    }
}
