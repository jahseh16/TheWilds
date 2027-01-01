using System;

namespace Wilds.Gameplay
{
    // Quantities are a selection over the backpack. Closing the mat never moves items.
    public sealed class CraftingMat
    {
        static readonly Recipe[] recipes =
            { StarterRules.PlantCord, StarterRules.Axe, StarterRules.SimpleSpear, StarterRules.Reinforce, StarterRules.HandTorch };
        readonly InventoryState pack;
        readonly int[] selected = new int[ItemSet.Size];

        public CraftingMat(InventoryState pack) => this.pack = pack ?? throw new ArgumentNullException(nameof(pack));
        public int this[ItemId item] => selected[(int)item];
        public int Total { get; private set; }
        public int RecipeCount => recipes.Length;
        public Recipe RecipeAt(int index) => recipes[index];

        public Recipe Suggested
        {
            get
            {
                foreach (var recipe in recipes)
                    if (pack.CanCraft(recipe)) return recipe;
                return null;
            }
        }

        // A recipe shortcut only selects what is owned. Never consume on selection.
        public void Select(Recipe recipe)
        {
            Clear();
            if (recipe == null) return;
            for (int i = 0; i < selected.Length; i++)
            {
                var item = (ItemId)i;
                selected[i] = Math.Min(pack[item], recipe.Inputs[item]);
                Total += selected[i];
            }
        }

        public bool Add(ItemId item)
        {
            if (!ItemSet.IsKnown(item) || item == ItemId.Log || this[item] >= pack[item]) return false;
            selected[(int)item]++;
            Total++;
            return true;
        }

        public bool Remove(ItemId item)
        {
            if (!ItemSet.IsKnown(item) || this[item] == 0) return false;
            selected[(int)item]--;
            Total--;
            return true;
        }

        public void Clear()
        {
            Array.Clear(selected, 0, selected.Length);
            Total = 0;
        }

        public bool Compatible(Recipe recipe)
        {
            for (int i = 0; i < selected.Length; i++)
                if (selected[i] > recipe.Inputs[(ItemId)i]) return false;
            return true;
        }

        public Recipe Match
        {
            get
            {
                foreach (var recipe in recipes)
                    if (Total == recipe.Inputs.Total && Compatible(recipe)) return recipe;
                return null;
            }
        }

        public bool CanCraft => pack.CanCraft(Match);

        public bool TryCraft()
        {
            var recipe = Match;
            if (recipe == null) return false;
            int stacks = 0;
            foreach (int quantity in selected) if (quantity > 0) stacks++;
            var selection = new ItemAmount[stacks];
            int slot = 0;
            for (int i = 0; i < selected.Length; i++)
                if (selected[i] > 0) selection[slot++] = new ItemAmount((ItemId)i, selected[i]);
            if (!pack.TryCraft(recipe, selection)) return false;
            Clear();
            return true;
        }
    }
}
