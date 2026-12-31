using System;

namespace Wilds.Gameplay
{
    // Resources left at one location. A full stick stack must not prevent taking leaves.
    public struct HarvestStock
    {
        public ItemId Item { get; }
        public int Count { get; private set; }
        public int Leaves { get; private set; }
        public bool Empty => Count == 0 && Leaves == 0;

        public HarvestStock(ItemAmount stack)
        {
            Item = stack.Item;
            Count = stack.Count;
            Leaves = 0;
        }

        public static HarvestStock Bush() =>
            new HarvestStock(new ItemAmount(ItemId.Stick)) { Leaves = 3 };

        public bool CanCollect(InventoryState pack) =>
            (Leaves > 0 && pack[ItemId.Leaf] < pack.Limits[ItemId.Leaf]) ||
            (Count > 0 && (Item == ItemId.Log ? pack.Shoulders.Logs < CarryState.Capacity :
                pack[Item] < pack.Limits[Item]));

        public bool Collect(InventoryState pack)
        {
            int taken = 0;
            if (Item == ItemId.Log)
            {
                if (Count > 0 && pack.Shoulders.TryLift()) taken = 1;
            }
            else if (Count > 0 && pack.TryAdd(Item)) taken = 1;
            Count -= taken;
            int foliage = Math.Min(Leaves, pack.Limits[ItemId.Leaf] - pack[ItemId.Leaf]);
            if (foliage > 0)
            {
                pack.TryAdd(ItemId.Leaf, foliage);
                Leaves -= foliage;
            }
            return taken + foliage > 0;
        }
    }
}
