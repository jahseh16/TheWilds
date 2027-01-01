using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Rests the props of the first tile ("Island") on the terrain: fallen trunks, stumps, trees, saplings, bushes and ground
    /// plants. Each one is tested with its own mesh: the lowest points all around its base (or along a trunk) against the
    /// terrain height right under each of them, so a prop on a slope that touches with one side only counts as floating.
    ///  - trunks are turned to the slope under both ends and lowered until they lie along their length;
    ///  - everything else only goes down. Nothing is ever lifted or moved sideways, so running it twice changes nothing.
    /// Trees and plants are instances in the baked TreeField / CoverField data.
    /// </summary>
    public static class GroundContact
    {
        const float Visible = 0.02f;      // m: a smaller gap cannot be seen through the grass
        const int Sectors = 12, Slices = 14;

        struct Result { public string group; public float before, after, moved; public Vector3 at; }

        [MenuItem("Wilds/Objetos flotando en Island/Revisar")]
        public static void Audit() => Debug.Log(Run(false));

        [MenuItem("Wilds/Objetos flotando en Island/Bajar al suelo")]
        public static void Apply() => Debug.Log(Run(true));

        public static string Run(bool apply)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "GroundContact: leave Play mode first";
            var t = WildsTerrain.Main;
            var all = new List<Result>();
            Debris(t, all, apply);
            Trees(t, all, apply);
            Cover(t, all, apply);
            if (apply)
            {
                EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
            }
            var sb = new StringBuilder(apply ? "GroundContact: lowered\n" : "GroundContact: audit\n");
            foreach (var g in all.GroupBy(r => r.group))
            {
                var worst = g.OrderByDescending(r => r.before).First();
                sb.AppendLine($"{g.Key,-22} n={g.Count(),6} floating={g.Count(r => r.before > Visible),6} >5cm={g.Count(r => r.before > 0.05f),6} >10cm={g.Count(r => r.before > 0.1f),5} max={worst.before:F2} at ({worst.at.x:F0},{worst.at.z:F0}) | moved={g.Count(r => r.moved > 0.001f),6} avg={(g.Any(r => r.moved > 0.001f) ? g.Where(r => r.moved > 0.001f).Average(r => r.moved) : 0f):F3} maxMoved={g.Max(r => r.moved):F2} | still floating={g.Count(r => r.after > Visible)} max={g.Max(r => r.after):F2}");
            }
            return sb.ToString();
        }

        static float Ground(Terrain t, Vector3 p) => t.SampleHeight(p) + t.transform.position.y;

        static Vector3 Normal(Terrain t, Vector3 p)
        {
            Vector3 o = t.transform.position, s = t.terrainData.size;
            return t.terrainData.GetInterpolatedNormal((p.x - o.x) / s.x, (p.z - o.z) / s.z);
        }

        static bool On(Terrain t, Vector3 p)
        {
            Vector3 o = t.transform.position, s = t.terrainData.size;
            return p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z;
        }

        static Vector3[] Vertices(Mesh m)
        {
            using var data = MeshUtility.AcquireReadOnlyMeshData(m);
            using var v = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp);
            data[0].GetVertices(v);
            return v.ToArray();
        }

        /// <summary>The lowest point of each sector around the base: the rim that has to touch the ground.</summary>
        static Vector3[] Rim(Vector3[] v, float band)
        {
            float low = v.Min(p => p.y);
            var foot = v.Where(p => p.y <= low + band).ToArray();
            var c = new Vector3(foot.Average(p => p.x), 0f, foot.Average(p => p.z));
            var rim = new Vector3?[Sectors];
            foreach (var p in foot)
            {
                int s = Mathf.Min(Sectors - 1, (int)((Mathf.Atan2(p.z - c.z, p.x - c.x) / (2f * Mathf.PI) + 0.5f) * Sectors));
                if (rim[s] == null || p.y < rim[s].Value.y) rim[s] = p;
            }
            return rim.Where(p => p != null).Select(p => p.Value).ToArray();
        }

        /// <summary>Where a plant meets the ground. Ferns and bushes are crossed cards whose lower corners are empty: their
        /// stems come out of the middle third.</summary>
        static Vector3[] Root(Vector3[] v)
        {
            var rim = Rim(v, 0.05f);
            bool cards = v.Length <= 24 && v.Max(p => p.y) > 0.1f;
            return cards ? rim.Select(p => new Vector3(p.x * 0.35f, p.y, p.z * 0.35f)).ToArray() : rim;
        }

        static float Worst(Terrain t, Vector3[] rim, Matrix4x4 m)
        {
            float g = float.NegativeInfinity;
            foreach (var p in rim) { var w = m.MultiplyPoint3x4(p); g = Mathf.Max(g, w.y - Ground(t, w)); }
            return g;
        }

        // ---------- trunks and stumps: objects of the scene ----------

        static void Debris(Terrain t, List<Result> all, bool apply)
        {
            var root = GameObject.Find("ForestDebris");
            if (root == null) return;
            var cache = new Dictionary<Mesh, Vector3[]>();
            foreach (Transform o in root.transform)
            {
                var mesh = o.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || !On(t, o.position)) continue;
                if (!cache.TryGetValue(mesh, out var v)) cache[mesh] = v = Vertices(mesh);
                bool log = o.name.StartsWith("dead_tree_trunk");
                Vector3 p = o.position; Quaternion q = o.rotation;
                float before, after, moved;
                if (log)
                {
                    before = LogGap(t, v, mesh.bounds, o.localToWorldMatrix);
                    if (before > Visible) FitLog(t, v, mesh.bounds, o.lossyScale.x, ref p, ref q);
                    var m = Matrix4x4.TRS(p, q, o.lossyScale);
                    after = LogGap(t, v, mesh.bounds, m); moved = Vector3.Distance(p, o.position) + Quaternion.Angle(q, o.rotation) * 0.001f;
                }
                else
                {
                    var rim = Rim(v, mesh.bounds.size.y * 0.3f);
                    before = Worst(t, rim, o.localToWorldMatrix);
                    if (before > Visible)
                    {
                        float half = mesh.bounds.size.y * o.lossyScale.y * 0.45f;
                        if (before > half)                       // too steep to sink: lean with the slope first, like a stump on a bank
                        {
                            Vector3 n = Normal(t, p), up = q * Vector3.up;
                            q = Quaternion.FromToRotation(up, Vector3.Slerp(up, n, 0.85f)) * q;
                        }
                        p.y -= Mathf.Clamp(Worst(t, rim, Matrix4x4.TRS(p, q, o.lossyScale)) + 0.015f, 0f, half);
                    }
                    after = Worst(t, rim, Matrix4x4.TRS(p, q, o.lossyScale)); moved = o.position.y - p.y + Quaternion.Angle(q, o.rotation) * 0.001f;
                }
                if (apply && moved > 0.001f) { Undo.RecordObject(o, "Ground contact"); o.SetPositionAndRotation(p, q); }
                all.Add(new Result { group = log ? "troncos" : "tocones", before = before, after = after, moved = moved, at = o.position });
            }
        }

        /// <summary>The underside of a trunk: its lowest vertex in each slice along its length.</summary>
        static List<Vector3> Underside(Vector3[] v, Bounds b, Matrix4x4 m)
        {
            bool x = b.size.x >= b.size.z;
            float from = x ? b.min.x : b.min.z, size = x ? b.size.x : b.size.z;
            var low = new Vector3?[Slices];
            foreach (var p in v)
            {
                int s = Mathf.Clamp((int)(((x ? p.x : p.z) - from) / size * Slices), 0, Slices - 1);
                var w = m.MultiplyPoint3x4(p);
                if (low[s] == null || w.y < low[s].Value.y) low[s] = w;
            }
            return low.Where(p => p != null).Select(p => p.Value).ToList();
        }

        static float Percentile(List<float> g, float k) { g.Sort(); return g[Mathf.Clamp(Mathf.RoundToInt((g.Count - 1) * k), 0, g.Count - 1)]; }

        // a real trunk is crooked and has raised ends: the gap is the one all but the two highest slices stay under
        static float LogGap(Terrain t, Vector3[] v, Bounds b, Matrix4x4 m) => Percentile(Underside(v, b, m).ConvertAll(p => p.y - Ground(t, p)), 0.85f);

        static void FitLog(Terrain t, Vector3[] v, Bounds b, float scale, ref Vector3 p, ref Quaternion q)
        {
            bool x = b.size.x >= b.size.z;
            Vector3 origin = p;
            for (int pass = 0; pass < 4; pass++)
            {
                // straight line through the gaps along the trunk: its slope is the turn that closes them on both ends. The median
                // of all the slopes between pairs (Theil-Sen), so one branch reaching down does not prop the whole trunk up
                var m = Matrix4x4.TRS(p, q, Vector3.one * scale);
                Vector3 axis = (q * (x ? Vector3.right : Vector3.forward)).normalized;
                var at = Underside(v, b, m).ConvertAll(w => new Vector2(Vector3.Dot(w - origin, axis), w.y - Ground(t, w)));
                var slopes = new List<float>();
                for (int i = 0; i < at.Count; i++)
                    for (int j = i + 1; j < at.Count; j++)
                        if (Mathf.Abs(at[j].x - at[i].x) > 0.3f * scale) slopes.Add((at[j].y - at[i].y) / (at[j].x - at[i].x));
                if (slopes.Count == 0) break;
                float slope = Percentile(slopes, 0.5f);
                Vector3 side = Vector3.Cross(Vector3.up, axis).normalized;
                q = Quaternion.AngleAxis(Mathf.Clamp(Mathf.Atan(slope) * Mathf.Rad2Deg, -15f, 15f), side) * q;
            }
            float gap = LogGap(t, v, b, Matrix4x4.TRS(p, q, Vector3.one * scale));
            p.y -= Mathf.Clamp(gap + 0.02f, -0.3f, 2f);
        }

        // ---------- trees, saplings and bushes: TreeField data ----------

        static void Trees(Terrain t, List<Result> all, bool apply)
        {
            var field = Object.FindFirstObjectByType<TreeField>();
            if (field == null || field.data == null) return;
            var d = field.data;
            var rims = new Vector3[field.kinds.Length][];
            for (int k = 0; k < rims.Length; k++)
            {
                var kind = field.kinds[k];
                var near = kind.nearPrefab != null ? kind.nearPrefab.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null) : null;
                var v = Vertices(near != null ? near.sharedMesh : kind.lod1);
                if (near != null)
                {
                    var m = kind.nearPrefab.transform.worldToLocalMatrix * near.transform.localToWorldMatrix;
                    for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                }
                rims[k] = Rim(v, 0.12f);
                if (near != null) rims[k] = rims[k].Concat(Rim(Vertices(kind.lod1), 0.12f)).ToArray();
            }
            if (apply) Undo.RecordObject(d, "Ground contact");
            for (int i = 0; i < d.positions.Length; i++)
            {
                Vector3 p = d.positions[i];
                if (!On(t, p)) continue;
                int k = d.kind[i];
                var q = Quaternion.Euler(0f, d.yaw[i], 0f); var s = Vector3.one * d.scale[i];
                float before = Worst(t, rims[k], Matrix4x4.TRS(p, q, s)), after = before, moved = 0f;
                if (before > Visible)
                {
                    moved = before + 0.015f;
                    p.y -= moved; after = before - moved;
                    if (apply) d.positions[i] = p;
                }
                all.Add(new Result { group = "árbol " + field.kinds[k].name, before = before, after = after, moved = moved, at = p });
            }
            if (apply) EditorUtility.SetDirty(d);
        }

        // ---------- ground plants and leaf litter: CoverField data ----------

        static void Cover(Terrain t, List<Result> all, bool apply)
        {
            foreach (var field in Object.FindObjectsByType<CoverField>(FindObjectsSortMode.None))
            {
                var d = field.data;
                if (d == null) continue;
                var rims = field.kinds.Select(k => Root(Vertices(k.mesh))).ToArray();
                // leaves curl up from the ground by themselves: only what a slope or an edit of the terrain adds counts
                var natural = rims.Select(r => r.Max(p => p.y)).ToArray();
                bool turned = d.rotation != null && d.rotation.Length == d.positions.Length, changed = false;
                for (int i = 0; i < d.positions.Length; i++)
                {
                    Vector3 p = d.positions[i];
                    if (!On(t, p)) continue;
                    int k = d.kind[i];
                    var q = turned ? d.rotation[i] : Quaternion.Euler(0f, d.yaw[i], 0f);
                    float before = Worst(t, rims[k], Matrix4x4.TRS(p, q, Vector3.one * d.scale[i])) - natural[k] * d.scale[i], after = before, moved = 0f;
                    if (before > Visible)
                    {
                        if (turned && field.kinds[k].name.StartsWith("Leaves"))
                        {
                            // leaf litter lies on the slope: back onto the terrain as it is now
                            q = Quaternion.FromToRotation(q * Vector3.up, Normal(t, p)) * q;
                            float left = Worst(t, rims[k], Matrix4x4.TRS(p, q, Vector3.one * d.scale[i])) - natural[k] * d.scale[i];
                            moved = Mathf.Max(0.001f, left + 0.005f);
                            if (apply) d.rotation[i] = q;
                            p.y -= moved; after = left - moved;
                            if (apply) { d.positions[i] = p; changed = true; }
                            all.Add(new Result { group = field.name + " " + field.kinds[k].name, before = before, after = after, moved = moved, at = p });
                            continue;
                        }
                        moved = before + 0.005f;
                        p.y -= moved; after = before - moved;
                        if (apply) { d.positions[i] = p; changed = true; }
                    }
                    all.Add(new Result { group = field.name + " " + field.kinds[k].name, before = before, after = after, moved = moved, at = p });
                }
                if (changed) EditorUtility.SetDirty(d);
            }
        }
    }
}
