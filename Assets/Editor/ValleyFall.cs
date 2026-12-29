using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Cascada del valle: rebuilds the water of Rio_Valle (its waterfall is RiverSplineBuilder.Curtain) from the points it
    /// already has and dresses the fall: wet blocks down both sides, at the lip, in the foot and a few that part the sheet, then ferns
    /// and nettles between them and reeds round the pool. The relief, its paint and everything farther away are not touched.
    /// Repeatable: the wet blocks are its own kinds and are replaced; a plant already standing on a spot is not planted twice.
    /// </summary>
    public static class ValleyFall
    {
        const string WetPath = "Assets/Art/Materials/Rock_Alpine_Wet.mat", WetName = "Roca_Mojada_";
        static readonly int[] Blocks = { 0, 3, 4, 6 };                      // the broad and the tall ones of Rocks_Extension

        [MenuItem("Wilds/Cascada del valle (Island_Extension)")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var t = RiverSplineBuilder.ValleyTerrain(); var go = GameObject.Find("Rio_Valle");
            if (t == null || go == null) return "Cascada: no está Island_Extension o Rio_Valle en la escena.";
            var report = new StringBuilder(RiverSplineBuilder.Generate(go.GetComponent<RiverSpline>())).AppendLine();
            Dress(t, report);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
            return report.ToString();
        }

        struct Row { public Vector3 left, right, middle, across, down; public float walked; public bool falling; }      // visible water of one section

        static List<Row> Rows(Mesh mesh)
        {
            var p = mesh.vertices; var c = mesh.colors; var d = new List<Vector2>(); mesh.GetUVs(2, d);
            const int N = RiverSplineBuilder.FallColumns; var rows = new List<Row>();
            for (int r = 0; (r + 1) * N <= p.Length && c[r * N].b < 0.5f; r++)
            {
                int a = r * N, i0 = 0, i1 = N - 1;
                while (i0 < N / 2 && d[a + i0].x < 0.02f) i0++; while (i1 > N / 2 && d[a + i1].x < 0.02f) i1--;
                var side = p[a + N - 1] - p[a]; side.y = 0f;
                rows.Add(new Row { left = p[a + i0], right = p[a + i1], middle = (p[a + i0] + p[a + i1]) * 0.5f, across = side.normalized });
            }
            for (int r = 0; r < rows.Count; r++)
            {
                var q = rows[r]; var step = rows[Mathf.Min(r + 1, rows.Count - 1)].middle - rows[Mathf.Max(r - 1, 0)].middle;
                q.falling = -step.y > 0.5f * new Vector2(step.x, step.z).magnitude; step.y = 0f; q.down = step.normalized;
                q.walked = r > 0 ? rows[r - 1].walked + Vector3.Distance(q.middle, rows[r - 1].middle) : 0f; rows[r] = q;
            }
            return rows;
        }

        internal static void Dress(Terrain t, StringBuilder report)
        {
            var river = GameObject.Find("Rio_Valle").GetComponent<RiverSpline>();
            if (river.fallMesh == null) { report.AppendLine("Cascada: el río no tiene caída."); return; }
            var rows = Rows(river.fallMesh);
            int lip = rows.FindIndex(r => r.falling), foot = rows.FindLastIndex(r => r.falling);
            if (lip < 0) { report.AppendLine("Cascada: no se encuentra la caída."); return; }
            Part(river.fallMesh, Stones(t, rows, lip, foot, report));
            Plants(t, rows, lip, foot, report);
        }

        static float Height(Terrain t, float x, float z) => t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;
        static Vector3 Normal(Terrain t, float x, float z)
        {
            var o = t.transform.position; var s = t.terrainData.size;
            return t.terrainData.GetInterpolatedNormal((x - o.x) / s.x, (z - o.z) / s.z);
        }

        /// <summary>The water breaks white against the blocks that stand in it.</summary>
        static void Part(Mesh mesh, List<Vector3> blocks)
        {
            var p = mesh.vertices; var c = mesh.colors;
            for (int i = 0; i < p.Length; i++)
                foreach (var b in blocks) if (c[i].b < 0.5f) c[i].g = Mathf.Max(c[i].g, 0.86f * Mathf.SmoothStep(1f, 0f, (Vector3.Distance(p[i], b) - 0.8f) / 1.3f));
            mesh.colors = c; EditorUtility.SetDirty(mesh);
        }

        static List<Vector3> Stones(Terrain t, List<Row> rows, int lip, int foot, StringBuilder report)
        {
            var field = GameObject.Find("Rocks_Extension").GetComponent<CoverField>(); var data = field.data; var colliders = field.transform.Find("Colliders");
            // wet stone: the same rock, darker (water fills the pores of the surface and it scatters less light)
            var wet = AssetDatabase.LoadAssetAtPath<Material>(WetPath);
            if (wet == null) { wet = new Material(field.kinds[0].material); AssetDatabase.CreateAsset(wet, WetPath); }
            wet.CopyPropertiesFromMaterial(field.kinds[0].material); wet.SetColor("_BaseColor", new Color(0.74f, 0.79f, 0.84f)); EditorUtility.SetDirty(wet);

            var kinds = new List<CoverField.Kind>(field.kinds); int first = kinds.FindIndex(k => k.name.StartsWith(WetName));
            if (first < 0) first = kinds.Count; else kinds.RemoveRange(first, Blocks.Length);
            foreach (int b in Blocks)
            {
                var k = field.kinds[b];
                kinds.Insert(first + System.Array.IndexOf(Blocks, b), new CoverField.Kind { name = WetName + (b + 1), mesh = k.mesh, material = wet, radius = k.radius, farMesh = k.farMesh, farFrom = k.farFrom, farBlend = k.farBlend });
            }

            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>(); var rot = new List<Quaternion>();
            for (int i = 0; i < data.positions.Length; i++)
            {
                if (data.kind[i] < first || data.kind[i] >= first + Blocks.Length)
                { pos.Add(data.positions[i]); yaw.Add(data.yaw[i]); scale.Add(data.scale[i]); kind.Add(data.kind[i]); rot.Add(data.rotation[i]); continue; }
                foreach (Transform c in colliders) if ((c.position - data.positions[i]).sqrMagnitude < 0.0004f) { Object.DestroyImmediate(c.gameObject); break; }
            }
            int before = pos.Count, solid = 0; var rnd = new System.Random(4127); float R() => (float)rnd.NextDouble();
            // `sink` = share of its height under the ground, more where it is steep; or `surface` = lie on a sheet of water with that normal and stick `up` out of it.
            // A block lies with the slope: level on a 45 degree face its lower side hung in the air
            void Rock(Vector3 at, float s, float sink, Vector3 surface = default, float up = 0f)
            {
                int k = rnd.Next(Blocks.Length); var b = kinds[first + k].mesh.bounds; float turn = R() * 360f; bool inWater = surface != default;
                var n = inWater ? surface : Normal(t, at.x, at.z); if (!inWater) sink += 0.16f * Mathf.InverseLerp(0.9f, 0.6f, n.y);
                var q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), 0.9f) * Quaternion.Euler(R() * 20f - 10f, turn, R() * 20f - 10f);
                var ground = inWater ? at : new Vector3(at.x, Height(t, at.x, at.z), at.z);
                var p = ground + q * Vector3.up * (inWater ? up - b.max.y * s : -(b.min.y + b.size.y * sink) * s);
                pos.Add(p); yaw.Add(turn); scale.Add(s); kind.Add((byte)(first + k)); rot.Add(q);
                if (b.size.y * (1f - sink) * s <= 0.6f) return;                       // low enough to step over
                var go = new GameObject("RockCollider"); go.transform.SetParent(colliders, false); go.transform.SetPositionAndRotation(p, q); go.transform.localScale = Vector3.one * s;
                var col = go.AddComponent<BoxCollider>(); col.center = b.center; col.size = b.size * 0.8f; go.isStatic = true; solid++;
            }
            Vector3 Edge(int r, int side, float outwards) => (side < 0 ? rows[r].left : rows[r].right) + rows[r].across * (side * outwards);

            for (int side = -1; side <= 1; side += 2)
            {
                // down the side, from the lip to the pool: blocks of every size astride the water's edge, never evenly spaced
                float next = rows[lip].walked - 1.2f;
                for (int r = 0; r <= foot + 2 && r < rows.Count; r++)
                {
                    if (rows[r].walked < next) continue;
                    float pick = R(), s = pick < 0.25f ? 1.35f + 0.55f * R() : pick < 0.65f ? 0.85f + 0.4f * R() : 0.45f + 0.3f * R();
                    Rock(Edge(r, side, R() * 0.75f - 0.40f) + rows[r].down * (R() * 0.5f), s, 0.30f + 0.12f * R());
                    var behind = Edge(r, side, 0.7f + R() * 0.9f); float small = 0.35f + 0.45f * R();
                    if (R() < 0.6f && Normal(t, behind.x, behind.z).y > 0.6f) Rock(behind, small, 0.35f);      // a smaller one behind it, where it can lie
                    next = rows[r].walked + 0.75f + 1.25f * R();
                }
                // round the foot and the pool: a heap where the fall lands, then fewer and smaller
                for (int m = 0; m < 13; m++)
                {
                    float f = R() * R(); int r = Mathf.Min(foot + 1 + Mathf.RoundToInt(f * (rows.Count - foot - 3)), rows.Count - 2);
                    var at = Edge(r, side, R() * 1.5f - 1.0f); if (Height(t, at.x, at.z) > rows[r].middle.y + 0.7f) at = Edge(r, side, -0.35f - 0.5f * R());      // not up the wall
                    Rock(at, Mathf.Lerp(m < 3 ? 1.5f : 0.95f, 0.35f, Mathf.Sqrt(f)) * (0.75f + 0.4f * R()), 0.30f);
                }
            }
            // two blocks that stand in the sheet and part it, leaning on one side each, and two in the foot: share of the way down, place
            // across, how far they stick out
            var inWater = new List<Vector3>();
            foreach (var (down, across, up, s) in new[] { (0.34f, 0.87f, 0.30f, 1.5f), (0.63f, 0.16f, 0.34f, 1.7f), (0.97f, 0.30f, 0.38f, 1.5f), (1.00f, 0.76f, 0.46f, 1.3f) })
            {
                var r = rows[Mathf.RoundToInt(Mathf.Lerp(lip, foot, down))]; var p = Vector3.Lerp(r.left, r.right, across);
                var face = Vector3.Cross(r.across, rows[Mathf.Min(rows.IndexOf(r) + 1, foot)].middle - rows[rows.IndexOf(r) - 1].middle).normalized; if (face.y < 0f) face = -face;
                Rock(p, s, 0.5f, face, up); inWater.Add(p);
            }
            field.kinds = kinds.ToArray(); EditorUtility.SetDirty(field);
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray(); data.rotation = rot.ToArray(); EditorUtility.SetDirty(data);
            report.AppendLine($"Cascada: {pos.Count - before} rocas mojadas ({solid} con colisión); {pos.Count} rocas en total.");
            return inWater;
        }

        static void Plants(Terrain t, List<Row> rows, int lip, int foot, StringBuilder report)
        {
            var field = GameObject.Find("GroundCover_Extension").GetComponent<CoverField>(); var data = field.data;
            int K(string name) => System.Array.FindIndex(field.kinds, k => k.name == name);
            int reedA = K("junco_a"), reedB = K("junco_b"), fern2 = K("fern_02"), fern3 = K("fern_03"), fern = K("helecho"), nettle = K("nettle_01"), grass = K("pasto_oliva"), grass2 = K("pasto_oliva2");
            if (Mathf.Min(reedA, reedB, fern2, fern3) < 0 || Mathf.Min(fern, nettle, grass, grass2) < 0) { report.AppendLine("Cascada: faltan plantas en GroundCover_Extension (Wilds/Suelo y pasto alpino)."); return; }
            var pos = new List<Vector3>(data.positions); var yaw = new List<float>(data.yaw); var scale = new List<float>(data.scale); var kind = new List<byte>(data.kind); var rot = new List<Quaternion>(data.rotation);
            var near = pos.FindAll(p => (p - rows[foot].middle).sqrMagnitude < 40f * 40f);
            var rnd = new System.Random(903); float R() => (float)rnd.NextDouble(); int reeds = 0, others = 0;
            bool Put(float x, float z, int k, float s, float lean, float sink)
            {
                var p = new Vector3(x, Height(t, x, z) - sink, z); float turn = R() * 360f;
                foreach (var q in near) if (Mathf.Abs(q.x - x) + Mathf.Abs(q.z - z) < 0.02f) return false;                          // already there
                pos.Add(p); yaw.Add(turn); scale.Add(s); kind.Add((byte)k); rot.Add(Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, Normal(t, x, z)), lean) * Quaternion.Euler(0f, turn, 0f));
                return true;
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 Edge(int r, float outwards) => (side < 0 ? rows[r].left : rows[r].right) + rows[r].across * (side * outwards);
                // ferns, nettles and grass in the damp cracks beside the water, thicker towards the foot
                for (int m = 0; m < 170; m++)
                {
                    float f = 1f - R() * R(); int r = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(lip - 3, foot + 8, f)), 0, rows.Count - 1); float pick = R(), size = R();
                    var p = Edge(r, 0.35f + 2.6f * R() * R());
                    if (Normal(t, p.x, p.z).y < 0.55f || Height(t, p.x, p.z) < rows[r].middle.y + 0.05f) continue;
                    if (pick < 0.36f ? Put(p.x, p.z, fern2, 0.6f + 0.5f * size, 0.5f, 0.03f) : pick < 0.50f ? Put(p.x, p.z, fern3, 0.6f + 0.5f * size, 0.5f, 0.03f) : pick < 0.54f ? Put(p.x, p.z, fern, 0.8f + 0.6f * size, 0.5f, 0.03f)
                        : pick < 0.66f ? Put(p.x, p.z, nettle, 0.6f + 0.4f * size, 0.3f, 0.03f) : Put(p.x, p.z, pick < 0.84f ? grass : grass2, 0.8f + 0.5f * size, 0.5f, 0.02f)) others++;
                }
                // reeds: two groups a side, with open bank between them
                float[] at = side < 0 ? new[] { 3.2f, 10.5f } : new[] { 4.6f, 12.0f };
                foreach (float centre in at)
                    for (int m = 0, many = 16 + rnd.Next(9); m < many; m++)
                    {
                        float along = rows[foot].walked + centre + (R() + R() - 1f) * 2.1f; int r = rows.FindIndex(q => q.walked >= along); if (r < 0) r = rows.Count - 1;
                        var p = Edge(r, R() * 1.5f - 0.75f) + rows[r].down * (R() - 0.5f); float h = Height(t, p.x, p.z), size = R(), pick = R();
                        if (rows[r].middle.y - h > 0.6f || h - rows[r].middle.y > 0.8f) continue;
                        if (Put(p.x, p.z, pick < 0.6f ? reedA : reedB, 0.75f + 0.45f * size, 0f, 0.02f)) reeds++;
                    }
            }
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray(); data.rotation = rot.ToArray(); EditorUtility.SetDirty(data);
            report.AppendLine($"Cascada: {others} helechos, ortigas y matas, {reeds} juncos nuevos; cobertura {pos.Count}.");
        }
    }
}
