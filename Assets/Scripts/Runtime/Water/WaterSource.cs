using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// "Water bucket": put this where a stream is born (e.g. the spring cave mouth) and press "Derramar / Generar Agua" in the
    /// Inspector (Assets/Editor/WaterBucketGenerator.cs). The generator reads the terrain heights, lets the water run down by
    /// gravity, fills the closed basins it meets (lake, pool) up to their spill level, follows every outlet to the sea and builds
    /// one seamless water surface (rivers, waterfalls, lakes). Depth below the surface is stored per vertex, so the water shader
    /// needs no Camera Depth Texture. This component only holds the settings; it does nothing at runtime.
    /// </summary>
    public class WaterSource : MonoBehaviour
    {
        [Tooltip("Terrain the water runs over (heights are read, never written).")]
        public Terrain terrain;

        [Header("Course (optional)")]
        [Tooltip("Points of the bed the water must keep (e.g. a carved channel that runs across a slope, whose downhill bank is lower than the water). " +
                 "The water takes the lowest ground within guideWidth of this line, then falls freely by gravity after its last point. Empty = pure gravity.")]
        public Vector3[] guide;
        [Min(2f)] public float guideWidth = 10f;

        [System.Serializable]
        public class Course
        {
            public string name = "River";
            [Tooltip("Bed of a river that leaves a lake: first point at the lake shore, last point near the sea.")]
            public Vector3[] points;
        }
        [Tooltip("Optional courses for the rivers that leave the lakes. Empty = the lakes spill wherever the ground lets them.")]
        public Course[] rivers;

        [Header("Water")]
        [Tooltip("Widest a river may spread (m). The water fills the channel up to its banks, never wider than this.")]
        [Min(1f)] public float riverWidth = 10f;
        [Tooltip("Water depth over the channel bed (m).")]
        [Min(0.2f)] public float riverDepth = 1.6f;
        [Tooltip("Lake level above the lowest point where it spills (m). 0 = the lake just reaches its outlet sill.")]
        public float lakeLevel = 1.6f;
        [Tooltip("Basins shallower than this (m) are not lakes: the river runs through them.")]
        [Min(0.05f)] public float minLakeDepth = 0.4f;
        [Tooltip("Basins smaller than this (m2) are not lakes.")]
        [Min(10f)] public float minLakeArea = 300f;
        [Tooltip("Sea level (m).")]
        public float seaLevel = 0f;
        [Tooltip("A drop steeper than this (m of fall per m) is a waterfall: white water.")]
        [Min(0.3f)] public float fallSlope = 1.2f;

        [Header("Mesh")]
        [Tooltip("Heightmap samples per water-grid cell (1 = finest, 2 = ~2 m on Island 2).")]
        [Range(1, 4)] public int meshStep = 2;
        [Tooltip("Water material (Wilds/WaterLite with 'Vertex water' on).")]
        public Material material;
        [Tooltip("Parent of the generated water objects.")]
        public Transform output;

        [Header("Result (read only)")]
        [TextArea(4, 20)] public string lastReport;
    }
}
