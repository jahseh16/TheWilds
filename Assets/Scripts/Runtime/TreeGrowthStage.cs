using UnityEngine;

namespace Wilds
{
    public enum GrowthStage { Sapling, Young, Adult }

    /// <summary>
    /// Light tag on Island 2's tree prefabs: which growth stage this tree is and what it grows into. It does nothing by itself
    /// (no Update): a future system reads it to replace a sapling by its adult prefab after <see cref="secondsToNextStage"/>.
    /// Terrain-painted trees are plain instances; this component matters on the prefab asset and on trees spawned as objects.
    /// </summary>
    [DisallowMultipleComponent]
    public class TreeGrowthStage : MonoBehaviour
    {
        public GrowthStage stage = GrowthStage.Adult;
        [Tooltip("The prefab this tree turns into when it has grown (empty = fully grown).")]
        public GameObject nextStagePrefab;
        [Tooltip("Game seconds until it becomes nextStagePrefab.")]
        public float secondsToNextStage = 600f;
    }
}
