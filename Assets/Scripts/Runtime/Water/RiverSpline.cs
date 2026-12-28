using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    public enum RiverKind { Centro, DosOrillas, Lago }

    /// <summary>
    /// A river, waterfall or lake drawn by hand in the "Ríos por Puntos" window (Wilds -> Ríos por Puntos):
    ///  - Centro: one point per click along the channel bed; the water sits `depth` over the bed, plus offsetY and a per-point lift;
    ///  - DosOrillas: sections of two free points (left and right bank, world X/Y/Z): the water reaches exactly those points;
    ///  - Lago: contour points (or one point + radius) and a flat level.
    /// The window builds the meshes as children (Water_Rio / Water_Cascada / Water_Lago). Data only: nothing runs in Play.
    /// </summary>
    [SelectionBase]
    public class RiverSpline : MonoBehaviour
    {
        public RiverKind kind = RiverKind.Centro;
        [Tooltip("Centro: channel points. Lago: contour points (one point = a round lake of lakeRadius).")]
        public List<Vector3> points = new List<Vector3>();
        [Tooltip("Centro: extra water height at each point (m).")]
        public List<float> lift = new List<float>();
        [Tooltip("DosOrillas: left / right bank of each section (world space, the water reaches these heights).")]
        public List<Vector3> left = new List<Vector3>(), right = new List<Vector3>();
        [Range(2f, 12f)] public float width = 6f;
        [Tooltip("Centro: water depth over the channel bed (m).")]
        [Range(0.15f, 0.6f)] public float depth = 0.3f;
        [Tooltip("Raises (or lowers) the whole water surface (m).")]
        [Range(-2f, 5f)] public float offsetY;
        [Tooltip("A stretch that drops this many metres per metre (or more) becomes a waterfall curtain (white water).")]
        [Range(0.8f, 4f)] public float fallSlope = 1.5f;
        [Tooltip("Dos Orillas: distance between the mesh's cross-sections (m). Bigger = fewer triangles.")]
        [Range(0.5f, 3f)] public float rowStep = 0.75f;
        public float lakeLevel;
        [Range(2f, 80f)] public float lakeRadius = 12f;
        public Terrain terrain;
        [HideInInspector] public Mesh riverMesh, fallMesh;
        [TextArea(2, 6)] public string lastReport;

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.15f, 0.6f, 1f, 0.8f);
            if (kind == RiverKind.DosOrillas)
            {
                for (int i = 0; i < left.Count && i < right.Count; i++)
                {
                    Gizmos.DrawLine(left[i], right[i]);
                    if (i > 0) { Gizmos.DrawLine(left[i - 1], left[i]); Gizmos.DrawLine(right[i - 1], right[i]); }
                }
                return;
            }
            if (points == null || points.Count < 2) return;
            for (int i = 1; i < points.Count; i++) Gizmos.DrawLine(points[i - 1] + Vector3.up * 0.5f, points[i] + Vector3.up * 0.5f);
            if (kind == RiverKind.Lago && points.Count > 2) Gizmos.DrawLine(points[points.Count - 1] + Vector3.up * 0.5f, points[0] + Vector3.up * 0.5f);
        }
#endif
    }
}
