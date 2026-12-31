using System;

namespace Wilds.Gameplay
{
    // One instance per tree that has received a valid blow. The falling tree retains
    // this instance even if its hit proxy has already been rented to another tree.
    public sealed class TreeHarvest
    {
        public int HitsLeft { get; private set; }
        readonly int logs;
        bool landed;

        public TreeHarvest(float radius)
        {
            HitsLeft = radius < 0.23f ? 4 : radius < 0.34f ? 5 : radius < 0.46f ? 6 : 7;
            logs = HitsLeft == 4 ? 3 : HitsLeft == 7 ? 5 : 4;
        }

        public bool Strike(InventoryState pack)
        {
            if (!pack.CanChop || HitsLeft == 0) return false;
            HitsLeft--;
            return true;
        }

        public int Land(InventoryState pack, out int looseLeaves, out int looseSap)
        {
            looseLeaves = looseSap = 0;
            if (HitsLeft != 0 || landed) return 0;
            landed = true;
            int leaves = Math.Min(2, pack.Limits[ItemId.Leaf] - pack[ItemId.Leaf]);
            if (leaves > 0) pack.TryAdd(ItemId.Leaf, leaves);
            looseLeaves = 2 - leaves;
            looseSap = pack.TryAdd(ItemId.Sap) ? 0 : 1;
            return logs;
        }
    }
}
