using System;

namespace Wilds.Gameplay
{
    // Logs are never stored in the backpack. The caller validates space before dropping.
    public sealed class CarryState
    {
        public const int Capacity = 2;
        public int Logs { get; private set; }
        public bool IsLoaded => Logs > 0;

        public bool TryLift()
        {
            if (Logs == Capacity) return false;
            Logs++;
            return true;
        }

        public bool TryRelease()
        {
            if (Logs == 0) return false;
            Logs--;
            return true;
        }
    }

    public sealed partial class InventoryState
    {
        readonly int[] counts = new int[ItemSet.Size];
        public bool CanChop => !Shoulders.IsLoaded &&
            (Equipped == ItemId.StoneAxe || Equipped == ItemId.ReinforcedAxe);
        public float ChopStaminaMultiplier => Equipped == ItemId.ReinforcedAxe ? 0.85f : 1f;
        public ItemSet Limits { get; }
        public CarryState Shoulders { get; } = new CarryState();
        public int this[ItemId item] => counts[(int)item];

        public InventoryState(ItemSet limits)
        {
            Limits = limits ?? throw new ArgumentNullException(nameof(limits));
            if (limits[ItemId.Lighter] > 0) counts[(int)ItemId.Lighter] = 1;
            if (limits[ItemId.Log] != 0) throw new ArgumentException("Logs belong on shoulders.");
        }

        public bool TryAdd(ItemId item, int amount = 1)
        {
            if (!ItemSet.IsKnown(item) || amount <= 0 || amount > Limits[item] - this[item]) return false;
            counts[(int)item] += amount;
            Received(item);
            return true;
        }

        public bool TryRemove(ItemId item, int amount = 1)
        {
            if (item == ItemId.Lighter || !ItemSet.IsKnown(item) || amount <= 0 || this[item] < amount) return false;
            counts[(int)item] -= amount;
            if (Equipped == item && this[item] == 0) Equip(null);
            return true;
        }

        // The mat is a selection, not a second inventory. Check every post-trade balance
        // before writing anything, including when the result is also an ingredient.
        public bool CanCraft(Recipe recipe)
        {
            if (recipe == null || recipe.Inputs[ItemId.Lighter] > 0) return false;
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] < recipe.Inputs[(ItemId)i]) return false;

            var output = recipe.Output;
            int room = Limits[output.Item] - (this[output.Item] - recipe.Inputs[output.Item]);
            return room >= output.Count;
        }

        public bool TryCraft(Recipe recipe, ItemAmount[] selection)
        {
            if (!CanCraft(recipe) || !RecipeMatcher.Matches(recipe, selection)) return false;
            var output = recipe.Output;

            for (int i = 0; i < counts.Length; i++)
                counts[i] -= recipe.Inputs[(ItemId)i];
            counts[(int)output.Item] += output.Count;
            if (Equipped.HasValue && this[Equipped.Value] == 0) Equip(null);
            Received(output.Item);
            return true;
        }
    }
}
