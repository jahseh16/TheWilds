using System.Collections.Generic;
using UnityEngine;

namespace Wilds.Gameplay
{
    // The rivers have no colliders. Index their actual surfaces once, including
    // the sloping sections that cannot be represented by a single lake level.
    internal sealed class GroundProbe
    {
        readonly Terrain[] tiles = Terrain.activeTerrains;
        readonly float seaLevel;
        readonly Dictionary<Vector2Int, List<Surface>> water = new Dictionary<Vector2Int, List<Surface>>();

        struct Surface
        {
            public Vector3 a, b, c;
            public bool Covers(Vector3 point)
            {
                float det = b.x * c.z - c.x * b.z;
                if (Mathf.Abs(det) < 0.000001f) return false;
                var d = point - a;
                float u = (d.x * c.z - c.x * d.z) / det;
                float v = (b.x * d.z - d.x * b.z) / det;
                return u >= 0 && v >= 0 && u + v <= 1 && d.y <= b.y * u + c.y * v + 0.03f;
            }
        }

        public static Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / 16), Mathf.FloorToInt(p.z / 16));

        public GroundProbe()
        {
            var sea = Object.FindFirstObjectByType<WildsWater>();
            seaLevel = sea != null ? sea.seaLevel : 0f;
            foreach (var river in Object.FindObjectsByType<RiverSpline>(FindObjectsSortMode.None))
            {
                var mesh = river.riverMesh;
                if (mesh == null || !mesh.isReadable) continue;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = river.transform.TransformPoint(vertices[i]);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    var low = Cell(Vector3.Min(a, Vector3.Min(b, c)));
                    var high = Cell(Vector3.Max(a, Vector3.Max(b, c)));
                    for (int x = low.x; x <= high.x; x++)
                    for (int z = low.y; z <= high.y; z++)
                    {
                        var key = new Vector2Int(x, z);
                        if (!water.TryGetValue(key, out var list)) water[key] = list = new List<Surface>();
                        list.Add(new Surface { a = a, b = b - a, c = c - a });
                    }
                }
            }
        }

        public bool Sample(ref Vector3 p, out Vector3 normal, out bool wet)
        {
            normal = Vector3.up;
            wet = false;
            foreach (var tile in tiles)
            {
                var origin = tile.transform.position;
                var data = tile.terrainData;
                float u = (p.x - origin.x) / data.size.x, v = (p.z - origin.z) / data.size.z;
                if (u < 0 || u > 1 || v < 0 || v > 1) continue;
                p.y = tile.SampleHeight(p) + origin.y;
                normal = data.GetInterpolatedNormal(u, v);
                wet = p.y <= seaLevel + 0.03f;
                if (!wet && water.TryGetValue(Cell(p), out var list))
                    foreach (var t in list)
                        if (t.Covers(p)) { wet = true; break; }
                return true;
            }
            return false;
        }

        public static bool Visible(Vector3 from, Vector3 target)
            => !Physics.Linecast(from + Vector3.up * 1.35f, target + Vector3.up * 0.12f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }
}
