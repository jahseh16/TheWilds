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
    [SelectionBase]
    public class WaterSource : MonoBehaviour
    {
        [Tooltip("The bucket's Scene-view body (EditorOnly; hidden in Play, stripped from builds).")]
        public GameObject visual;

        [Tooltip("Terrain the water runs over (heights are read, never written).")]
        public Terrain terrain;

        [Header("Water")]
        [Tooltip("Widest a river may spread (m). The water fills the channel up to its walls, never wider than this.")]
        [Min(1f)] public float riverWidth = 10f;
        [Tooltip("Water surface over the bottom of the channel (m).")]
        [Range(0.15f, 0.35f)] public float riverDepth = 0.25f;
        [Tooltip("Lake level above the lowest point where it spills (m). 0 = the lake just reaches its outlet sill.")]
        public float lakeLevel = 1.6f;
        [Tooltip("Basins shallower than this (m) are not lakes: the river runs through them.")]
        [Min(0.05f)] public float minLakeDepth = 0.4f;
        [Tooltip("Basins smaller than this (m2) are not lakes.")]
        [Min(10f)] public float minLakeArea = 300f;
        [Tooltip("Sea level (m).")]
        public float seaLevel = 0f;
        [Tooltip("Only a drop at least this steep (m of fall per m along the stream, 2 = ~63 degrees: a rock face) is a waterfall " +
                 "and gets the white water, in its own 'Waterfall' object. Ordinary mountain slopes stay clear blue.")]
        [Min(0.5f)] public float fallSlope = 2f;

        [Header("Mesh")]
        [Tooltip("Heightmap samples per water-grid cell (1 = finest, 2 = ~2 m on Island 2).")]
        [Range(1, 4)] public int meshStep = 2;
        [Tooltip("Water material (Wilds/WaterLite with 'Vertex water' on).")]
        public Material material;
        [Tooltip("Parent of the generated water objects.")]
        public Transform output;

        [Header("Result (read only)")]
        [TextArea(4, 20)] public string lastReport;

        void Awake()
        {
            if (Application.isPlaying && visual != null) visual.SetActive(false);   // only a Scene-view helper
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Vector3 p = transform.position;
            Gizmos.color = new Color(0.15f, 0.6f, 1f, 0.9f);
            Gizmos.DrawWireSphere(p, 2.5f);
            Gizmos.DrawWireSphere(p, 2.55f);
            // arrow: the way the water will start to run (downhill on the terrain)
            var t = terrain != null ? terrain : Terrain.activeTerrain;
            if (t != null)
            {
                var td = t.terrainData; Vector3 lp = p - t.transform.position;
                var nrm = td.GetInterpolatedNormal(lp.x / td.size.x, lp.z / td.size.z);
                var down = new Vector3(nrm.x, 0f, nrm.z);
                if (down.sqrMagnitude > 1e-4f)
                {
                    down.Normalize();
                    UnityEditor.Handles.color = new Color(0.15f, 0.6f, 1f, 1f);
                    UnityEditor.Handles.ArrowHandleCap(0, p + Vector3.up * 0.5f, Quaternion.LookRotation(down), 6f, EventType.Repaint);
                }
            }
            UnityEditor.Handles.Label(p + Vector3.up * 3.5f, "Balde de agua");
        }
#endif
    }
}
