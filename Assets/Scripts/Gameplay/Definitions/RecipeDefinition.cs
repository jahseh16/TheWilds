using System;
using UnityEngine;

namespace Wilds.Gameplay
{
    [CreateAssetMenu(menuName = "Wilds/Gameplay/Recipe")]
    public sealed class RecipeDefinition : ScriptableObject
    {
        [SerializeField] string id = "";
        [SerializeField] ItemReference[] ingredients = Array.Empty<ItemReference>();
        [SerializeField] ItemReference output = default;

        public Recipe ToRecipe() => new Recipe(id, output.ToAmount(), ItemReference.ConvertAll(ingredients));
    }
}
