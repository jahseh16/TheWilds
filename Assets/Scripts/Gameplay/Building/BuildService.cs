using System;
using System.Collections.Generic;

namespace Wilds.Gameplay
{
    public enum BuildResult
    {
        InvalidSite, Closed, Stale, Unreachable, NotNeeded, MissingMaterial, Blocked,
        ConfirmationRequired, Contributed, Completed, Cancelled
    }

    // One instance per world. Commands run sequentially on the gameplay thread.
    public sealed class BuildService
    {
        readonly Dictionary<long, BuildSiteState> occupied = new Dictionary<long, BuildSiteState>();
        long nextId = 1;

        // Cell IDs come from a shared placement grid, not the much larger streaming chunks.
        public PlacementResult CheckPlacement(Blueprint plan, PlacementSample sample, long[] cells)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (cells == null || cells.Length == 0) return PlacementResult.Unsupported;
            var result = PlacementRules.Check(plan, sample);
            if (result != PlacementResult.Valid) return result;
            foreach (long cell in cells)
                if (occupied.ContainsKey(cell)) return PlacementResult.Reserved;
            return PlacementResult.Valid;
        }

        public PlacementResult TryMark(Blueprint plan, PlacementSample sample, long[] cells, out BuildSiteState site)
        {
            site = null;
            var result = CheckPlacement(plan, sample, cells);
            if (result != PlacementResult.Valid) return result;

            site = new BuildSiteState(nextId++, plan, cells);
            foreach (long cell in site.Cells) occupied[cell] = site;
            return PlacementResult.Valid;
        }

        BuildResult? Validate(BuildSiteState site, long revision, float distance, bool visible)
        {
            if (site == null) return BuildResult.InvalidSite;
            if (site.Status == BuildStatus.Cancelled || site.Status == BuildStatus.Completed)
                return BuildResult.Closed;
            if (!occupied.TryGetValue(site.Cells[0], out var owner) || owner != site)
                return BuildResult.InvalidSite;
            if (revision != site.Revision) return BuildResult.Stale;
            if (!visible || !(distance >= 0f && distance <= 2.6f)) return BuildResult.Unreachable;
            return null;
        }

        // finalSpaceClear includes the player being outside the future solid volume.
        // Only the command returning Completed may activate the finished structure.
        public BuildResult TryContribute(BuildSiteState site, long revision, InventoryState inventory,
            ItemId selected, float distance, bool visible, bool finalSpaceClear)
        {
            var check = Validate(site, revision, distance, visible);
            if (check.HasValue) return check.Value;
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            var item = inventory.Shoulders.IsLoaded && site.Needed(ItemId.Log) > 0 ? ItemId.Log : selected;
            if (!ItemSet.IsKnown(item) || site.Needed(item) == 0) return BuildResult.NotNeeded;
            if (site.UnitsRemaining == 1 && !finalSpaceClear) return BuildResult.Blocked;

            bool spent = item == ItemId.Log ? inventory.Shoulders.TryRelease() : inventory.TryRemove(item);
            if (!spent) return BuildResult.MissingMaterial;
            site.RecordUnit(item);
            return site.Status == BuildStatus.Completed ? BuildResult.Completed : BuildResult.Contributed;
        }

        // The world adapter records these drops at the site. Logs always go to the
        // ground, even if the player's shoulders are empty. Failed retries return none.
        public BuildResult TryCancel(BuildSiteState site, long revision, InventoryState inventory,
            float distance, bool visible, bool confirmed, out ItemAmount[] drops)
        {
            drops = Array.Empty<ItemAmount>();
            var check = Validate(site, revision, distance, visible);
            if (check.HasValue) return check.Value;
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            if (site.Status == BuildStatus.Partial && !confirmed) return BuildResult.ConfirmationRequired;

            int stacks = 0;
            for (int i = 0; i < ItemSet.Size; i++)
            {
                var item = (ItemId)i;
                if (site.Delivered(item) > inventory.Limits[item] - inventory[item]) stacks++;
            }
            if (stacks > 0) drops = new ItemAmount[stacks];
            int index = 0;
            for (int i = 0; i < ItemSet.Size; i++)
            {
                var item = (ItemId)i;
                int count = site.Delivered(item);
                int refund = Math.Min(count, inventory.Limits[item] - inventory[item]);
                if (refund > 0) inventory.TryAdd(item, refund);
                if (refund < count) drops[index++] = new ItemAmount(item, count - refund);
            }
            site.MarkCancelled();
            foreach (long cell in site.Cells) occupied.Remove(cell);
            return BuildResult.Cancelled;
        }
    }
}
