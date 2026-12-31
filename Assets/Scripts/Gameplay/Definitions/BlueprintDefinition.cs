using System;
using UnityEngine;

namespace Wilds.Gameplay
{
    [CreateAssetMenu(menuName = "Wilds/Gameplay/Blueprint")]
    public sealed class BlueprintDefinition : ScriptableObject
    {
        [SerializeField] string id = "";
        [SerializeField] ItemReference[] cost = Array.Empty<ItemReference>();
        [SerializeField, Range(0f, 90f)] float maxSlopeDegrees = 18f;
        [SerializeField, Min(0f)] float maxHeightDifference = 0.35f;
        [SerializeField] GameObject preview = null;
        [SerializeField] GameObject finished = null;

        public GameObject Preview => preview;
        public GameObject Finished => finished;
        public Blueprint ToBlueprint() =>
            new Blueprint(id, maxSlopeDegrees, maxHeightDifference, ItemReference.ConvertAll(cost));
    }
}
