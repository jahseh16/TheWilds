using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Joins every terrain tile to the ones touching its four sides (Terrain.SetNeighbors), so their level of detail
    /// matches along the seams. The neighbours are found by position, so a new tile needs no wiring.
    /// https://docs.unity3d.com/ScriptReference/Terrain.SetNeighbors.html
    /// Unity only joins tiles of the same heightmap resolution (it logs "Stop neighboring" otherwise), so a 513 tile is
    /// not linked to a 1025 one: their shared line must match sample for sample instead.
    /// </summary>
    public class TerrainNeighbors : MonoBehaviour
    {
        void Start() => Connect();

        public static void Connect()
        {
            foreach (var t in Terrain.activeTerrains)
            {
                var size = t.terrainData.size;
                t.SetNeighbors(At(t, -size.x, 0f), At(t, 0f, size.z), At(t, size.x, 0f), At(t, 0f, -size.z));   // left, top, right, bottom
            }
        }

        static Terrain At(Terrain from, float dx, float dz)
        {
            var p = from.transform.position;
            foreach (var t in Terrain.activeTerrains)
            {
                var q = t.transform.position;
                if (t != from && t.terrainData.heightmapResolution == from.terrainData.heightmapResolution
                    && Mathf.Abs(q.x - p.x - dx) < 1f && Mathf.Abs(q.z - p.z - dz) < 1f) return t;
            }
            return null;
        }
    }
}
