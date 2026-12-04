using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// A river or waterfall drawn by hand: the points (world space) clicked on the terrain in the "Ríos por Puntos" window
    /// (Wilds -> Ríos por Puntos). The window joins them with a centripetal Catmull-Rom curve and builds the water meshes as
    /// children (Water_Rio, and Water_Cascada where the curve drops down a cliff). This component is only data: nothing runs
    /// in Play.
    /// </summary>
    [SelectionBase]
    public class RiverSpline : MonoBehaviour
    {
        public List<Vector3> points = new List<Vector3>();
        [Range(2f, 12f)] public float width = 6f;
        [Tooltip("Water depth over the channel bed (m).")]
        [Range(0.15f, 0.6f)] public float depth = 0.3f;
        [Tooltip("A stretch that drops this many metres per metre (or more) becomes a waterfall curtain (white water).")]
        [Range(0.8f, 4f)] public float fallSlope = 1.5f;
        public Terrain terrain;
        [HideInInspector] public Mesh riverMesh, fallMesh;
        [TextArea(2, 6)] public string lastReport;

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (points == null || points.Count < 2) return;
            Gizmos.color = new Color(0.15f, 0.6f, 1f, 0.8f);
            for (int i = 1; i < points.Count; i++) Gizmos.DrawLine(points[i - 1] + Vector3.up * 0.5f, points[i] + Vector3.up * 0.5f);
        }
#endif
    }
}
