namespace Wilds.Gameplay
{
    public enum BuildStatus { Marked, Partial, Completed, Cancelled }

    public sealed class BuildSiteState
    {
        readonly int[] delivered = new int[ItemSet.Size];
        internal readonly long[] Cells;
        public long Id { get; }
        public Blueprint Plan { get; }
        public BuildStatus Status { get; private set; }
        public long Revision { get; private set; }
        public bool IsLit { get; private set; }
        public double FuelSeconds { get; private set; }
        public int FuelCapacity => StarterRules.InitialFuel(Plan) + 4 * StarterRules.SecondsPerLeaf;
        public int UnitsRemaining { get; private set; }

        internal BuildSiteState(long id, Blueprint plan, long[] cells)
        {
            Id = id;
            Plan = plan;
            Cells = (long[])cells.Clone();
            UnitsRemaining = plan.Cost.Total;
        }

        public int Delivered(ItemId item) => delivered[(int)item];
        public int Needed(ItemId item) => Plan.Cost[item] - Delivered(item);

        bool CanUseFire(long revision, float distance, bool visible) =>
            Status == BuildStatus.Completed && StarterRules.InitialFuel(Plan) > 0 &&
            Revision == revision && visible && distance >= 0 && distance <= 2.6f;

        public bool TryIgnite(long revision, float distance, bool visible)
        {
            if (!CanUseFire(revision, distance, visible) || IsLit || FuelSeconds <= 0) return false;
            IsLit = true;
            Revision++;
            return true;
        }

        // An exhausted fire needs fresh fuel before it can be lit again.
        public bool TryFeed(long revision, float distance, bool visible, InventoryState pack)
        {
            if (!CanUseFire(revision, distance, visible) || FuelSeconds >= FuelCapacity ||
                !pack.TryRemove(ItemId.Leaf)) return false;
            FuelSeconds = System.Math.Min(FuelCapacity, FuelSeconds + StarterRules.SecondsPerLeaf);
            Revision++;
            return true;
        }

        // Return true only on the transition to extinguished.
        public bool Burn(float elapsed)
        {
            if (!IsLit || !(elapsed > 0)) return false;
            FuelSeconds = System.Math.Max(0, FuelSeconds - elapsed);
            if (FuelSeconds > 0) return false;
            IsLit = false;
            Revision++;
            return true;
        }

        // Any available ingredient can start an unfinished site.
        public ItemId NextMaterial(InventoryState pack)
        {
            ItemId missing = ItemId.Stick;
            for (int i = 0; i < ItemSet.Size; i++)
            {
                var item = (ItemId)i;
                if (Needed(item) == 0) continue;
                if (item == ItemId.Log ? pack.Shoulders.IsLoaded : pack[item] > 0) return item;
                missing = item;
            }
            return missing;
        }

        internal void RecordUnit(ItemId item)
        {
            delivered[(int)item]++;
            UnitsRemaining--;
            Revision++;
            Status = UnitsRemaining == 0 ? BuildStatus.Completed : BuildStatus.Partial;
            if (Status == BuildStatus.Completed) FuelSeconds = StarterRules.InitialFuel(Plan);
        }

        internal void MarkCancelled()
        {
            Status = BuildStatus.Cancelled;
            Revision++;
        }
    }
}
