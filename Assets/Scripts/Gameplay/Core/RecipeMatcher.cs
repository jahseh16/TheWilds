using System;

namespace Wilds.Gameplay
{
    public sealed class Recipe
    {
        public string Id { get; }
        public ItemSet Inputs { get; }
        public ItemAmount Output { get; }

        public Recipe(string id, ItemAmount output, params ItemAmount[] ingredients)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException(nameof(id));
            if (output.Count <= 0 || output.Item == ItemId.Log) throw new ArgumentException(nameof(output));
            Id = id;
            Inputs = new ItemSet(ingredients);
            if (Inputs[ItemId.Log] != 0) throw new ArgumentException("Logs cannot go on the mat.");
            Output = output;
        }
    }

    public static class RecipeMatcher
    {
        // A player can put two single sticks on the mat or one stack of two.
        // Small catalog, no sorting, allocations or writes to the selection.
        public static bool Matches(Recipe recipe, ItemAmount[] selection)
        {
            if (recipe == null || selection == null || selection.Length == 0) return false;
            for (int i = 0; i < ItemSet.Size; i++)
            {
                int remaining = recipe.Inputs[(ItemId)i];
                foreach (var entry in selection)
                {
                    if (entry.Count <= 0) return false;
                    if ((int)entry.Item != i) continue;
                    if (entry.Count > remaining) return false;
                    remaining -= entry.Count;
                }
                if (remaining != 0) return false;
            }
            return true;
        }
    }
}
