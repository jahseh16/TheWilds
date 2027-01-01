using System;
using System.Runtime.CompilerServices;
using Wilds.Gameplay;
using static Wilds.Gameplay.ItemId;
using static Wilds.Gameplay.StarterRules;

static class GameplayTests
{
    static readonly PlacementSample Ground = new PlacementSample(3, 0, 0, true, false, false, false);
    static ItemAmount Of(ItemId item, int count = 1) => new ItemAmount(item, count);
    static InventoryState Pack() => new InventoryState(Limits);

    static void Equal<T>(T expected, T actual, [CallerLineNumber] int line = 0)
    {
        if (!object.Equals(expected, actual))
            throw new Exception($"Line {line}: expected {expected}, got {actual}");
    }

    static BuildSiteState Mark(BuildService world, Blueprint plan, params long[] cells)
    {
        Equal(PlacementResult.Valid, world.TryMark(plan, Ground, cells, out var site));
        return site;
    }

    static BuildResult Add(BuildService world, BuildSiteState site, InventoryState pack, ItemId item)
        => world.TryContribute(site, site.Revision, pack, item, 2, true, true);

    static void RecipesInAnyOrder()
    {
        var parts = new[] { Of(Stone), Of(Cord), Of(Stick) };
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
        {
            if (i == j) continue;
            var pack = Pack();
            foreach (var part in parts) Equal(true, pack.TryAdd(part.Item));
            var choice = new[] { parts[i], parts[j], parts[3 - i - j] };
            Equal(true, pack.TryCraft(Axe, choice));
            Equal(1, pack[StoneAxe]);
            foreach (var part in parts) Equal(0, pack[part.Item]);
        }
        Equal(true, RecipeMatcher.Matches(SimpleSpear, new[] { Of(Stick), Of(Stick) }));
        Equal(true, RecipeMatcher.Matches(SimpleSpear, new[] { Of(Stick, 2) }));
        Equal(false, RecipeMatcher.Matches(SimpleSpear, new[] { Of(Stick), Of(Stone) }));
        Equal(false, RecipeMatcher.Matches(SimpleSpear, new[] { Of(Stick, 2), Of(Sap) }));
        Equal(false, RecipeMatcher.Matches(SimpleSpear, new[] { Of(Stick, 3) }));
    }

    static void CraftIsAtomic()
    {
        var pack = Pack();
        pack.TryAdd(Stick, 2);
        Equal(false, pack.TryCraft(Axe, new[] { Of(Stone), Of(Cord), Of(Stick) }));
        Equal(false, pack.TryCraft(SimpleSpear, new[] { Of(Stick) }));
        Equal(2, pack[Stick]);
        pack.TryAdd(Spear);
        Equal(false, pack.TryCraft(SimpleSpear, new[] { Of(Stick, 2) }));
        Equal(2, pack[Stick]);
        Equal(1, pack[Spear]);

        // The input must free its slot before checking output capacity.
        var sameSlot = new Recipe("return-tool", Of(Spear), Of(Spear));
        Equal(true, pack.TryCraft(sameSlot, new[] { Of(Spear) }));
        Equal(1, pack[Spear]);
        pack.TryAdd(StoneAxe);
        pack.TryAdd(Sap, 2);
        pack.TryAdd(Cord, 2);
        var upgrade = new[] { Of(Cord), Of(Sap), Of(StoneAxe) };
        Equal(true, pack.TryCraft(Reinforce, upgrade));
        Equal(false, pack.TryCraft(Reinforce, upgrade));
        Equal(1, pack[ReinforcedAxe]);
        Equal(0, pack[StoneAxe]);
        Equal(1, pack[Sap]);
    }

    static void CapacityAndShoulders()
    {
        var pack = Pack();
        foreach (var stack in new[] { Of(Stone, 5), Of(Stick, 10), Of(Leaf, 40), Of(Sap, 10) })
        {
            Equal(true, pack.TryAdd(stack.Item, stack.Count));
            Equal(false, pack.TryAdd(stack.Item));
            Equal(false, pack.TryRemove(stack.Item, stack.Count + 1));
            Equal(stack.Count, pack[stack.Item]);
        }
        Equal(false, pack.TryAdd(Log));
        Equal(false, pack.TryRemove(Stone, -1));
        Equal(false, pack.TryAdd(Stick, int.MaxValue));
        Equal(false, pack.TryAdd((ItemId)99));
        Equal(false, pack.Shoulders.TryRelease());
        Equal(true, pack.Shoulders.TryLift());
        Equal(true, pack.Shoulders.TryLift());
        Equal(false, pack.Shoulders.TryLift());
        Equal(2, pack.Shoulders.Logs);
        Equal(0, pack[Log]);
    }

    static void Placement()
    {
        Equal(PlacementResult.Unsupported, PlacementRules.Check(Campfire, default));
        Equal(PlacementResult.Valid, PlacementRules.Check(Campfire, new PlacementSample(4, 12, 0.15f, true, false, false, false)));
        Equal(PlacementResult.Slope, PlacementRules.Check(Campfire, new PlacementSample(3, 13, 0, true, false, false, false)));
        Equal(PlacementResult.Height, PlacementRules.Check(Shelter, new PlacementSample(2, 18, 0.36f, true, false, false, false)));
        Equal(PlacementResult.Water, PlacementRules.Check(Shelter, new PlacementSample(3, 1, 0, true, true, false, false)));
        Equal(PlacementResult.Obstacle, PlacementRules.Check(Shelter, new PlacementSample(3, 1, 0, true, false, true, false)));
        Equal(PlacementResult.Door, PlacementRules.Check(Shelter, new PlacementSample(3, 1, 0, true, false, false, true)));
        Equal(PlacementResult.OutOfRange, PlacementRules.Check(Shelter, new PlacementSample(5, 1, 0, true, false, false, false)));
        Equal(true, PlacementRules.ShouldSnap(0.34f, false, true, true));
        Equal(false, PlacementRules.ShouldSnap(0.40f, false, true, true));
        Equal(true, PlacementRules.ShouldSnap(0.40f, true, true, true));
        Equal(false, PlacementRules.ShouldSnap(0.51f, true, true, true));
    }

    static void IndependentSites()
    {
        var world = new BuildService();
        var pack = Pack();
        var cells = new long[] { 10, 11 };
        var a = Mark(world, Shelter, cells);
        cells[0] = 12;
        Equal(PlacementResult.Reserved, world.TryMark(Cabin, Ground, cells, out var rejected));
        Equal(null, rejected);
        var b = Mark(world, Shelter, 12);
        Equal(false, a.Id == b.Id);
        Equal(BuildResult.MissingMaterial, Add(world, a, pack, Leaf));
        pack.TryAdd(Leaf, 2);
        Equal(BuildResult.NotNeeded, Add(world, a, pack, Stone));
        Equal(BuildResult.Unreachable, world.TryContribute(a, 0, pack, Leaf, 3, true, true));
        Equal(BuildResult.Unreachable, world.TryContribute(a, 0, pack, Leaf, 2, false, true));
        Equal(BuildResult.InvalidSite, Add(new BuildService(), a, pack, Leaf));
        Equal(BuildResult.Contributed, Add(world, a, pack, Leaf));
        Equal(BuildResult.Stale, world.TryContribute(a, 0, pack, Leaf, 2, true, true));
        Equal(1, pack[Leaf]);
        Equal(1, a.Delivered(Leaf));
        Equal(11, a.Needed(Leaf));
        Equal(12, b.Needed(Leaf));
        Equal(BuildStatus.Partial, a.Status);
        Equal(BuildStatus.Marked, b.Status);
        Equal(BuildResult.Cancelled, world.TryCancel(b, 0, pack, 2, true, false, out var empty));
        Equal(0, empty.Length);
        Equal(PlacementResult.Reserved, world.CheckPlacement(Cabin, Ground, new long[] { 10 }));
    }

    static void PartialHarvest()
    {
        var pack = Pack();
        var stone = new HarvestStock(Of(Stone));
        pack.TryAdd(Stone, Limits[Stone]);
        Equal(false, stone.CanCollect(pack));
        Equal(false, stone.Collect(pack));
        Equal(1, stone.Count);
        pack.TryRemove(Stone);
        Equal(true, stone.Collect(pack));
        Equal(false, stone.Collect(pack));
        Equal(Limits[Stone], pack[Stone]);

        var bush = HarvestStock.Bush();
        pack.TryAdd(Stick, Limits[Stick]);
        pack.TryAdd(Leaf, Limits[Leaf] - 1);
        Equal(true, bush.CanCollect(pack));
        Equal(true, bush.Collect(pack));
        Equal(Limits[Leaf], pack[Leaf]);
        Equal(2, bush.Leaves);
        Equal(1, bush.Count);
        Equal(false, bush.Collect(pack));
        pack.TryRemove(Stick);
        Equal(true, bush.Collect(pack));
        Equal(0, bush.Count);
        Equal(false, bush.Empty);
        pack.TryRemove(Leaf, 2);
        Equal(true, bush.Collect(pack));
        Equal(true, bush.Empty);
        Equal(false, bush.Collect(pack));
        Equal(Limits[Stick], pack[Stick]);
        Equal(Limits[Leaf], pack[Leaf]);
    }

    static void GatherBuildAndLight()
    {
        var pack = Pack();
        var world = new BuildService();
        var site = Mark(world, Campfire, 99);
        Equal(9, site.UnitsRemaining);
        Equal(false, site.TryIgnite(0, 1, true));
        Equal(BuildResult.MissingMaterial, Add(world, site, pack, site.NextMaterial(pack)));
        var branch = new HarvestStock(Of(Stick));
        Equal(true, branch.Collect(pack));
        Equal(BuildResult.Contributed, Add(world, site, pack, site.NextMaterial(pack)));
        Equal(0, pack[Stick]);
        Equal(BuildResult.Unreachable, world.TryContribute(site, 1, pack, Leaf, 3, true, true));
        Equal(8, site.UnitsRemaining);
        for (int n = 0; n < 3; n++)
        {
            var shrub = HarvestStock.Bush();
            Equal(true, shrub.Collect(pack));
            Equal(true, shrub.Empty);
        }
        Equal(3, pack[Stick]);
        Equal(9, pack[Leaf]);
        for (int left = 8; left > 0; left--)
        {
            Equal(false, site.TryIgnite(site.Revision, 1, true));
            Equal(left == 1 ? BuildResult.Completed : BuildResult.Contributed,
                Add(world, site, pack, site.NextMaterial(pack)));
            Equal(left - 1, site.UnitsRemaining);
        }
        Equal(2, site.Delivered(Stick));
        Equal(7, site.Delivered(Leaf));
        Equal(2, pack[Stick]);
        Equal(2, pack[Leaf]);
        Equal(false, site.IsLit);
        Equal(false, site.TryIgnite(8, 1, true));
        Equal(false, site.TryIgnite(9, 2.61f, true));
        Equal(false, site.TryIgnite(9, 1, false));
        Equal(true, site.TryIgnite(9, 2.6f, true));
        Equal(true, site.IsLit);
        Equal(false, site.TryIgnite(site.Revision, 1, true));
        Equal(10L, site.Revision);
    }

    static void TwoTripFoundation()
    {
        var world = new BuildService();
        var pack = Pack();
        var site = Mark(world, Foundation, 10);
        var logs = new HarvestStock(Of(Log, 4));
        for (int trip = 0; trip < 2; trip++)
        {
            Equal(true, logs.Collect(pack));
            Equal(true, logs.Collect(pack));
            Equal(false, logs.Collect(pack));
            Equal(BuildResult.Contributed, Add(world, site, pack, site.NextMaterial(pack)));
            Equal(trip == 0 ? BuildResult.Contributed : BuildResult.Completed,
                Add(world, site, pack, site.NextMaterial(pack)));
        }
        Equal(true, logs.Empty);
        Equal(false, site.TryIgnite(site.Revision, 1, true));
    }

    static void FirstCampfire()
    {
        var pack = Pack();
        var world = new BuildService();
        var site = Mark(world, Campfire, 1);
        // Four shrubs and a loose stone.
        pack.TryAdd(Stick, 4);
        pack.TryAdd(Leaf, 12);
        pack.TryAdd(Stone);
        Equal(true, pack.TryCraft(PlantCord, new[] { Of(Leaf, 4) }));
        Equal(true, pack.TryCraft(Axe, new[] { Of(Cord), Of(Stone), Of(Stick) }));
        for (int i = 0; i < 2; i++) Equal(BuildResult.Contributed, Add(world, site, pack, Stick));
        Equal(BuildResult.NotNeeded, Add(world, site, pack, Stick));
        for (int i = 0; i < 6; i++) Equal(BuildResult.Contributed, Add(world, site, pack, Leaf));
        Equal(1, site.UnitsRemaining);
        long revision = site.Revision;
        Equal(BuildResult.Blocked, world.TryContribute(site, revision, pack, Leaf, 2, true, false));
        Equal(revision, site.Revision);
        Equal(2, pack[Leaf]);
        Equal(BuildResult.Completed, Add(world, site, pack, Leaf));
        Equal(BuildResult.Closed, world.TryContribute(site, revision, pack, Leaf, 2, true, true));
        Equal(BuildResult.Closed, Add(world, site, pack, Leaf));
        Equal(BuildResult.Closed, world.TryCancel(site, site.Revision, pack, 2, true, true, out var drops));
        Equal(0, drops.Length);
        Equal(PlacementResult.Reserved, world.CheckPlacement(Fence, Ground, new long[] { 1 }));
        Equal(BuildStatus.Completed, site.Status);
        Equal(0, site.UnitsRemaining);
        Equal(1, pack[Stick]);
        Equal(1, pack[Leaf]);
        Equal(1, pack[StoneAxe]);
    }

    static void SixTrips()
    {
        var world = new BuildService();
        var pack = Pack();
        var site = Mark(world, Cabin, 2);
        for (int trip = 1; trip <= 6; trip++)
        {
            Equal(true, pack.Shoulders.TryLift());
            Equal(true, pack.Shoulders.TryLift());
            Equal(BuildResult.Contributed, Add(world, site, pack, Stick));
            Equal(trip == 6 ? BuildResult.Completed : BuildResult.Contributed, Add(world, site, pack, Log));
            Equal(0, pack.Shoulders.Logs);
        }
        Equal(12, site.Delivered(Log));
    }

    static void CancelAndRefund()
    {
        var world = new BuildService();
        var pack = Pack();
        var plan = new Blueprint("mixed", 12, 0.15f, Of(Stone, 3), Of(Log), Of(Stick), Of(Leaf));
        var site = Mark(world, plan, 30, 31);
        pack.TryAdd(Stone, 2);
        pack.TryAdd(Stick);
        pack.Shoulders.TryLift();
        Equal(BuildResult.Contributed, Add(world, site, pack, Stone)); // log first
        Equal(2, pack[Stone]);
        Equal(BuildResult.Contributed, Add(world, site, pack, Stone));
        Equal(BuildResult.Contributed, Add(world, site, pack, Stone));
        Equal(BuildResult.Contributed, Add(world, site, pack, Stick));
        pack.TryAdd(Stone, 4);
        Equal(BuildResult.ConfirmationRequired, world.TryCancel(site, 4, pack, 2, true, false, out var drops));
        Equal(0, drops.Length);
        Equal(BuildResult.Stale, world.TryCancel(site, 3, pack, 2, true, true, out drops));
        Equal(4, pack[Stone]);
        Equal(BuildResult.Cancelled, world.TryCancel(site, 4, pack, 2, true, true, out drops));
        Equal(2, drops.Length);
        Equal(Of(Log), drops[0]);
        Equal(Of(Stone), drops[1]);
        Equal(5, pack[Stone]);
        Equal(1, pack[Stick]);
        Equal(0, pack.Shoulders.Logs);
        Equal(BuildStatus.Cancelled, site.Status);
        Equal(BuildResult.Closed, world.TryCancel(site, 5, pack, 2, true, true, out drops));
        Equal(0, drops.Length);
        Equal(1, pack[Stick]);
        Equal(BuildResult.Closed, Add(world, site, pack, Stone));
        Mark(world, Cabin, 30, 31);
    }

    static void RefundConservation()
    {
        // The fire pit takes eight stones but the backpack holds only five.
        for (int given = 0; given <= FirePit.Cost[Stone]; given++)
        for (int held = 0; held <= Limits[Stone]; held++)
        {
            var world = new BuildService();
            var pack = Pack();
            var site = Mark(world, FirePit, 1);
            for (int n = 0; n < given; n++)
            {
                Equal(true, pack.TryAdd(Stone));
                Equal(BuildResult.Contributed, Add(world, site, pack, Stone));
            }
            if (held > 0) Equal(true, pack.TryAdd(Stone, held));
            Equal(BuildResult.Cancelled, world.TryCancel(site, site.Revision, pack, 2, true, true, out var drops));
            Equal(Math.Min(given + held, Limits[Stone]), pack[Stone]);
            int total = pack[Stone];
            foreach (var drop in drops)
            {
                Equal(Stone, drop.Item);
                total += drop.Count;
            }
            Equal(given + held, total);
        }
    }

    static BuildSiteState FinishFire(BuildService world, Blueprint plan, long cell, InventoryState pack)
    {
        var site = Mark(world, plan, cell);
        Equal(0d, site.FuelSeconds);
        Equal(false, site.TryIgnite(0, 1, true));
        foreach (var item in new[] { Stick, Leaf, Stone })
        {
            int left = site.Needed(item);
            while (left > 0)
            {
                int batch = Math.Min(left, pack.Limits[item]);
                Equal(true, pack.TryAdd(item, batch));
                for (int i = 0; i < batch; i++)
                {
                    Equal(item, site.NextMaterial(pack));
                    Equal(site.UnitsRemaining == 1 ? BuildResult.Completed : BuildResult.Contributed,
                        Add(world, site, pack, item));
                }
                left -= batch;
            }
        }
        Equal(BuildStatus.Completed, site.Status);
        Equal(false, site.IsLit);
        return site;
    }

    static void IndependentFireTimers()
    {
        var world = new BuildService();
        var pack = Pack();
        var basic = FinishFire(world, Campfire, 1, pack);
        var pit = FinishFire(world, FirePit, 2, pack);
        Equal(4, pit.Delivered(Stick));
        Equal(7, pit.Delivered(Leaf));
        Equal(8, pit.Delivered(Stone));
        Equal(false, basic.Burn(500));
        Equal(120d, basic.FuelSeconds);
        Equal(300d, pit.FuelSeconds);
        Equal(true, basic.TryIgnite(basic.Revision, 1, true));
        Equal(true, pit.TryIgnite(pit.Revision, 1, true));
        Equal(false, basic.Burn(119.75f));
        Equal(true, basic.IsLit);
        Equal(true, basic.Burn(.25f));
        Equal(false, basic.IsLit);
        Equal(false, basic.Burn(1));
        Equal(0d, basic.FuelSeconds);
        Equal(false, basic.TryIgnite(basic.Revision, 1, true));
        Equal(false, pit.Burn(120));
        Equal(true, pit.IsLit);
        Equal(180d, pit.FuelSeconds);
        Equal(true, pit.Burn(181));
        Equal(0d, pit.FuelSeconds);
        Equal(false, pit.IsLit);
        Equal(BuildStatus.Completed, pit.Status);
    }

    static void FireFuelAndRelighting()
    {
        foreach (var plan in new[] { Campfire, FirePit })
        {
            var pack = Pack();
            var site = FinishFire(new BuildService(), plan, 1, pack);
            Equal(true, site.TryIgnite(site.Revision, 2, true));
            Equal(true, site.Burn(500));
            long rev = site.Revision;
            Equal(false, site.TryFeed(rev, 2, true, pack));
            pack.TryAdd(Leaf, 2);
            Equal(false, site.TryFeed(rev, 3, true, pack));
            Equal(false, site.TryFeed(rev, 2, false, pack));
            Equal(true, site.TryFeed(rev, 2, true, pack));
            Equal(false, site.TryFeed(rev, 2, true, pack));
            Equal(1, pack[Leaf]);
            Equal(15d, site.FuelSeconds);
            Equal(false, site.IsLit);
            Equal(true, site.TryIgnite(site.Revision, 2, true));
            Equal(false, site.Burn(0));
            Equal(false, site.Burn(float.NaN));
            Equal(15d, site.FuelSeconds);
            pack.TryAdd(Leaf, 30);
            while (site.FuelSeconds < site.FuelCapacity)
                Equal(true, site.TryFeed(site.Revision, 2, true, pack));
            Equal(plan == Campfire ? 180d : 360d, site.FuelSeconds);
            int before = pack[Leaf];
            Equal(false, site.TryFeed(site.Revision, 2, true, pack));
            Equal(before, pack[Leaf]);
            Equal(true, site.Burn(360));
        }
    }

    static void RecipeShortcuts()
    {
        var pack = Pack();
        var mat = new CraftingMat(pack);
        Equal(null, mat.Suggested);
        pack.TryAdd(Stick, 8);
        pack.TryAdd(Stone, 5);
        pack.TryAdd(Leaf, 11);
        pack.TryAdd(Spear);
        Equal(PlantCord, mat.Suggested);
        mat.Select(SimpleSpear);
        Equal(false, mat.TryCraft());
        Equal(8, pack[Stick]);
        mat.Select(Axe);
        Equal(2, mat.Total);
        Equal(false, mat.CanCraft);
        Equal(false, mat.TryCraft());
        mat.Select(PlantCord);
        Equal(4, mat.Total);
        Equal(11, pack[Leaf]);
        Equal(true, mat.TryCraft());
        Equal(7, pack[Leaf]);
        Equal(1, pack[Cord]);
        mat.Select(Axe);
        Equal(true, mat.TryCraft());
        Equal(false, mat.TryCraft());
        Equal(1, pack[StoneAxe]);
        Equal(0, pack[Cord]);
        Equal(7, pack[Stick]);
        Equal(4, pack[Stone]);
        mat.Select(null);
        Equal(0, mat.Total);
    }

    static void MatSelectionAndCapacity()
    {
        var pack = Pack();
        var mat = new CraftingMat(pack);
        Equal(false, mat.Add(Log));
        Equal(false, mat.Add(Leaf));
        pack.TryAdd(Stick, 3);
        pack.TryAdd(Stone);
        Equal(true, mat.Add(Stick));
        Equal(true, mat.Compatible(SimpleSpear));
        Equal(true, mat.Compatible(Axe));
        Equal(true, mat.Add(Stick));
        Equal(SimpleSpear, mat.Match);
        mat.Add(Stone);
        Equal(false, mat.CanCraft);
        Equal(false, mat.TryCraft());
        Equal(3, pack[Stick]);
        Equal(true, mat.Remove(Stone));
        Equal(true, mat.TryCraft());
        Equal(1, pack[Spear]);
        Equal(false, mat.TryCraft());
        pack.TryAdd(Stick);
        mat.Add(Stick); mat.Add(Stick);
        Equal(false, mat.CanCraft);
        Equal(false, mat.TryCraft());
        Equal(2, pack[Stick]);
        mat.Clear();
        Equal(0, mat.Total);
        Equal(2, pack[Stick]);
        pack.TryAdd(Leaf, 4);
        for (int n = 0; n < 4; n++) Equal(true, mat.Add(Leaf));
        Equal(false, mat.Add(Leaf));
        pack.TryRemove(Leaf);
        Equal(false, mat.CanCraft);
        Equal(false, mat.TryCraft());
        Equal(3, pack[Leaf]);
        Equal(0, pack[Cord]);
    }

    static void BootstrapAndTimber()
    {
        var pack = Pack();
        var mat = new CraftingMat(pack);
        var tree = new TreeHarvest(0.31f);
        Equal(false, tree.Strike(pack));
        Equal(5, tree.HitsLeft);
        for (int i = 0; i < 4; i++)
        {
            var shrub = HarvestStock.Bush();
            Equal(true, shrub.Collect(pack));
        }
        var stone = new HarvestStock(Of(Stone));
        Equal(true, stone.Collect(pack));
        for (int i = 0; i < 4; i++) mat.Add(Leaf);
        Equal(PlantCord, mat.Match);
        Equal(true, mat.TryCraft());
        mat.Add(Cord); mat.Add(Stone); mat.Add(Stick);
        Equal(Axe, mat.Match);
        Equal(true, mat.TryCraft());
        var world = new BuildService();
        var fire = Mark(world, Campfire, 5);
        for (int i = 0; i < 9; i++) Add(world, fire, pack, fire.NextMaterial(pack));
        Equal(BuildStatus.Completed, fire.Status);
        Equal(1, pack[Stick]);
        Equal(1, pack[Leaf]);
        Equal(0, tree.Land(pack, out _, out _));
        for (int i = 0; i < 5; i++) Equal(true, tree.Strike(pack));
        Equal(false, tree.Strike(pack));
        int logs = tree.Land(pack, out int leaves, out int sap);
        Equal(4, logs);
        Equal(0, leaves + sap);
        Equal(0, tree.Land(pack, out _, out _));
        Equal(3, pack[Leaf]);
        Equal(1, pack[Sap]);
        var ground = new HarvestStock(Of(Log, logs));
        Equal(true, ground.Collect(pack));
        Equal(true, ground.Collect(pack));
        Equal(false, ground.Collect(pack));
        Equal(2, ground.Count);
        var other = new TreeHarvest(0.5f);
        Equal(false, other.Strike(pack));
        var foundation = Mark(world, Foundation, 6);
        Equal(BuildResult.Contributed, Add(world, foundation, pack, Log));
        Equal(false, pack.CanChop);
        Equal(BuildResult.Contributed, Add(world, foundation, pack, Log));
        Equal(true, pack.CanChop);
        Equal(true, other.Strike(pack));
        Equal(6, other.HitsLeft);
        Equal(1, pack[StoneAxe]);
        pack.TryAdd(Leaf);
        for (int i = 0; i < 4; i++) mat.Add(Leaf);
        Equal(true, mat.TryCraft());
        mat.Add(StoneAxe); mat.Add(Sap); mat.Add(Cord);
        Equal(Reinforce, mat.Match);
        Equal(true, mat.TryCraft());
        Equal(0, pack[StoneAxe]);
        Equal(1, pack[ReinforcedAxe]);
        Equal(0, pack[Sap]);
        Equal(0.85f, pack.ChopStaminaMultiplier);
        Equal(true, other.Strike(pack));
    }

    static void HandEquipment()
    {
        var pack = Pack();
        Equal(1, pack[Lighter]);
        Equal(false, pack.TryRemove(Lighter));
        Equal(false, pack.Equip(Spear));
        pack.TryAdd(StoneAxe);
        Equal(25, pack.Damage);
        pack.TryAdd(Spear);
        Equal(false, pack.CanChop);
        Equal(20, pack.Damage);
        Equal(false, new TreeHarvest(.4f).Strike(pack));
        Equal(true, pack.Equip(StoneAxe));
        Equal(true, pack.CanChop);
        pack.TryAdd(ReinforcedAxe);
        Equal(35, pack.Damage);
        pack.Equip(null);
        Equal(8, pack.Damage);
        Equal(false, pack.CanChop);
    }

    static void TorchFuel()
    {
        var pack = Pack();
        var mat = new CraftingMat(pack);
        pack.TryAdd(Stick, 2); pack.TryAdd(Leaf, 6); pack.TryAdd(Cord, 2);
        mat.Add(Cord); mat.Add(Leaf); mat.Add(Stick); mat.Add(Leaf); mat.Add(Leaf);
        Equal(HandTorch, mat.Match);
        Equal(true, mat.TryCraft());
        Equal<ItemId?>(Torch, pack.Equipped);
        Equal(false, pack.TorchLit);
        Equal(0, pack.TorchStage);
        mat.Select(HandTorch);
        Equal(false, mat.TryCraft());
        Equal(1, pack[Stick]);
        Equal(3, pack[Leaf]);
        Equal(1, pack[Cord]);
        pack.ToggleLighter();
        Equal(true, pack.TorchLit);
        pack.ToggleLighter();
        Equal(false, pack.LighterOn);
        pack.Burn(60);
        Equal(1, pack.TorchStage);
        pack.Equip(null);
        pack.Burn(120);
        Equal(120f, pack.Fuel);
        pack.ToggleLighter();
        pack.Equip(Torch);
        pack.Burn(60);
        Equal(2, pack.TorchStage);
        pack.Shoulders.TryLift();
        pack.Burn(70);
        Equal(false, pack.ToggleLighter());
        Equal(false, pack.TorchLit);
        pack.Shoulders.TryRelease();
        pack.ToggleLighter();
        Equal(true, pack.Burn(61));
        Equal(false, pack.Burn(61));
        Equal(0, pack[Torch]);
        Equal<ItemId?>(null, pack.Equipped);
        Equal(true, mat.TryCraft());
        Equal(180f, pack.Fuel);
    }

    static void TreeSizesAndOverflow()
    {
        var pack = Pack();
        pack.TryAdd(StoneAxe);
        pack.TryAdd(Sap, Limits[Sap]);
        pack.TryAdd(Leaf, Limits[Leaf] - 1);
        float[] radii = { 0.15f, 0.25f, 0.4f, 0.6f };
        int[] logs = { 3, 4, 4, 5 };
        for (int i = 0; i < radii.Length; i++)
        {
            var tree = new TreeHarvest(radii[i]);
            Equal(i + 4, tree.HitsLeft);
            for (int n = 0; n < i + 4; n++) Equal(true, tree.Strike(pack));
            Equal(logs[i], tree.Land(pack, out int leaves, out int sap));
            Equal(i == 0 ? 1 : 2, leaves);
            Equal(1, sap);
            Equal(0, tree.Land(pack, out leaves, out sap));
            Equal(0, leaves + sap);
            Equal(Limits[Leaf], pack[Leaf]);
            Equal(Limits[Sap], pack[Sap]);
        }
    }

    public static void Main()
    {
        Action[] tests = { RecipesInAnyOrder, CraftIsAtomic, CapacityAndShoulders, Placement,
            IndependentSites, FirstCampfire, SixTrips, CancelAndRefund, RefundConservation,
            PartialHarvest, GatherBuildAndLight, TwoTripFoundation, IndependentFireTimers, FireFuelAndRelighting,
            MatSelectionAndCapacity, RecipeShortcuts, BootstrapAndTimber, HandEquipment, TorchFuel, TreeSizesAndOverflow };
        foreach (var test in tests)
        {
            test();
            Console.WriteLine("PASS " + test.Method.Name);
        }
        Console.WriteLine($"{tests.Length} groups passed");
    }
}
