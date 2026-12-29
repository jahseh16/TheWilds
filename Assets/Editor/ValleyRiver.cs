using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Río y arroyo del valle: puts the channel designed by Tools/rio/make.py (its header says how to run it) into
    /// Island_Extension: uneven river, gravel bars, spurs of land and the side stream.
    ///  - heights: only the cells the design changes; what stands on them (trees, rocks and their colliders) follows the ground;
    ///  - trees: only those standing in the new water or on its edge are taken out;
    ///  - water meshes (RiverSplineBuilder.BuildValley), rocks on the spurs and along the stream, wetness mask, and then soil,
    ///    grass and reeds (AlpineGround), which starts from the paint of the design.
    /// Repeatable: run twice it changes nothing more. Island is not touched.
    /// </summary>
    public static class ValleyRiver
    {
        const string Dir = "Library/rio", PathFile = "Assets/Art/Generated/Island_Extension_RiverPath.json";

        [MenuItem("Wilds/Río y arroyo del valle (Island_Extension)")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var t = RiverSplineBuilder.ValleyTerrain();
            if (t == null) return "Río: no está Island_Extension en la escena.";
            foreach (var f in new[] { "/heights.f32", "/weights.f32", "/path.json" })
                if (!File.Exists(Dir + f)) return "Río: falta " + Dir + f + " (lo escribe Tools/rio/make.py).";
            var report = new StringBuilder();
            File.Copy(Dir + "/path.json", PathFile, true); AssetDatabase.ImportAsset(PathFile);

            var follow = Relief(t, report);
            var path = RiverSplineBuilder.ReadValleyPath();
            Trees(t, path, follow, report);
            Rocks(t, path, follow, report);
            report.AppendLine(RiverSplineBuilder.BuildValley());

            // AlpineGround paints from these weights (the ones before its own clearings)
            File.Copy(Dir + "/weights.f32", AlpineGround.WeightCache, true);
            ForestMaskBaker.Bake(t);
            AlpineGround.Populate(t, report);
            ValleyFall.Dress(t, report);                                // wet blocks and plants round the waterfall
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
            return report.ToString();
        }

        /// <summary>Writes the heights; returns how much the ground moved at a point.</summary>
        static System.Func<float, float, float> Relief(Terrain t, StringBuilder report)
        {
            var td = t.terrainData; int res = td.heightmapResolution; var o = t.transform.position;
            var bytes = File.ReadAllBytes(Dir + "/heights.f32");
            if (bytes.Length != res * res * 4) throw new System.Exception("Río: heights.f32 no es de " + res + " px.");
            var plan = new float[res, res]; System.Buffer.BlockCopy(bytes, 0, plan, 0, bytes.Length);
            var h = td.GetHeights(0, 0, res, res); var moved = new float[res, res]; int n = 0;
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    if (plan[z, x] >= 0f) { moved[z, x] = (plan[z, x] - h[z, x]) * td.size.y; h[z, x] = plan[z, x]; n++; }
            td.SetHeights(0, 0, h); td.SyncHeightmap(); EditorUtility.SetDirty(td);
            t.Flush();
            report.AppendLine($"Relieve: {n} alturas del cauce.");
            return (x, z) =>
            {
                float fx = Mathf.Clamp((x - o.x) / td.size.x * (res - 1), 0f, res - 1.001f), fz = Mathf.Clamp((z - o.z) / td.size.z * (res - 1), 0f, res - 1.001f);
                int i = (int)fx, j = (int)fz; fx -= i; fz -= j;
                return Mathf.Lerp(Mathf.Lerp(moved[j, i], moved[j, i + 1], fx), Mathf.Lerp(moved[j + 1, i], moved[j + 1, i + 1], fx), fz);
            };
        }

        static void Trees(Terrain t, RiverSplineBuilder.ValleyPath path, System.Func<float, float, float> follow, StringBuilder report)
        {
            var data = Object.FindAnyObjectByType<TreeField>().data;
            float Near(float[] px, float[] pz, float x, float z, out int at)
            {
                float best = 1e9f; at = 0;
                for (int i = 0; i < px.Length; i++) { float d = (px[i] - x) * (px[i] - x) + (pz[i] - z) * (pz[i] - z); if (d < best) { best = d; at = i; } }
                return Mathf.Sqrt(best);
            }
            var pos = new List<Vector3>(); var yaw = new List<float>(); var scale = new List<float>(); var kind = new List<byte>();
            int cut = 0, reseated = 0;
            for (int i = 0; i < data.positions.Length; i++)
            {
                var p = data.positions[i];
                if (p.x < 0f)
                {
                    float d = Near(path.sx, path.sz, p.x, p.z, out int a);
                    bool inWay = d < path.shalf[a] + 1.3f;
                    if (!inWay && Near(path.x, path.z, p.x, p.z, out int b) < 12f) inWay = t.SampleHeight(p) + t.transform.position.y < path.water[b] + 0.25f;
                    if (inWay) { cut++; continue; }
                    float dy = follow(p.x, p.z); if (Mathf.Abs(dy) > 0.004f) { p.y += dy; reseated++; }
                }
                pos.Add(p); yaw.Add(data.yaw[i]); scale.Add(data.scale[i]); kind.Add(data.kind[i]);
            }
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray();
            EditorUtility.SetDirty(data);
            report.AppendLine($"Árboles: {cut} quitados del cauce, {reseated} reasentados, quedan {pos.Count}.");
        }

        static void Rocks(Terrain t, RiverSplineBuilder.ValleyPath path, System.Func<float, float, float> follow, StringBuilder report)
        {
            var field = GameObject.Find("Rocks_Extension").GetComponent<CoverField>(); var data = field.data; float oy = t.transform.position.y;
            var pos = new List<Vector3>(data.positions); var yaw = new List<float>(data.yaw); var scale = new List<float>(data.scale);
            var kind = new List<byte>(data.kind); var rot = new List<Quaternion>(data.rotation);
            var colliders = field.transform.Find("Colliders"); int reseated = 0, removed = 0, added = 0;

            foreach (Transform c in colliders) { var p = c.position; p.y += follow(p.x, p.z); c.position = p; }
            for (int i = pos.Count - 1; i >= 0; i--)
            {
                var p = pos[i]; bool blocks = false;
                if (scale[i] > 0.45f)
                    for (int k = 0; k < path.sx.Length && !blocks; k++) blocks = new Vector2(p.x - path.sx[k], p.z - path.sz[k]).magnitude < path.shalf[k] * 0.6f;
                float dy = follow(p.x, p.z);
                if (Mathf.Abs(dy) > 0.004f) { pos[i] = new Vector3(p.x, p.y + dy, p.z); reseated++; }
                if (!blocks) continue;
                foreach (Transform c in colliders) if (Mathf.Abs(c.position.x - p.x) + Mathf.Abs(c.position.z - p.z) < 0.02f) { Object.DestroyImmediate(c.gameObject); break; }
                pos.RemoveAt(i); yaw.RemoveAt(i); scale.RemoveAt(i); kind.RemoveAt(i); rot.RemoveAt(i); removed++;
            }

            var rnd = new System.Random(6120); float R() => (float)rnd.NextDouble();
            void Rock(float x, float z, float s, float sink)
            {
                int k = rnd.Next(7); float turn = R() * 360f; var b = field.kinds[k].mesh.bounds;
                foreach (var q0 in pos) if (Mathf.Abs(q0.x - x) + Mathf.Abs(q0.z - z) < 0.02f) return;            // already there
                var td = t.terrainData; var n = td.GetInterpolatedNormal((x - t.transform.position.x) / td.size.x, z / td.size.z);
                var q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), 0.75f) * Quaternion.Euler(0f, turn, 0f);
                var p = new Vector3(x, t.SampleHeight(new Vector3(x, 0f, z)) + oy - (b.min.y + b.size.y * sink) * s, z);
                pos.Add(p); yaw.Add(turn); scale.Add(s); kind.Add((byte)k); rot.Add(q); added++;
                if (b.size.y * (1f - sink) * s <= 0.6f) return;                                                    // low enough to step over
                var go = new GameObject("RockCollider"); go.transform.SetParent(colliders, false);
                go.transform.SetPositionAndRotation(p, q); go.transform.localScale = Vector3.one * s;
                var col = go.AddComponent<BoxCollider>(); col.center = b.center; col.size = b.size * 0.8f; go.isStatic = true;
            }
            // the spurs: a few blocks at the tip, smaller ones round them
            for (int i = 0; i + 3 < path.spurs.Length; i += 4)
            {
                var c = new Vector2(path.spurs[i], path.spurs[i + 1]); var into = new Vector2(path.spurs[i + 2], path.spurs[i + 3]); var along = new Vector2(into.y, -into.x);
                for (int m = 0; m < 10; m++)
                {
                    float s = m == 0 ? 1.05f + 0.35f * R() : m < 3 ? 0.6f + 0.3f * R() : 0.22f + 0.3f * R();
                    var p = c + along * ((R() - 0.5f) * (m < 3 ? 3.5f : 7f)) + into * (m == 0 ? 0.4f : R() * 2.6f - 0.9f);
                    Rock(p.x, p.y, s, 0.28f);
                }
            }
            // the stream: blocks round the spring, then small stones along both edges
            Vector2 S(int i) => new Vector2(path.sx[i], path.sz[i]);
            var up = (S(0) - S(6)).normalized; var across = new Vector2(up.y, -up.x);
            for (int m = 0; m < 9; m++)
            {
                float a = (m / 8f - 0.5f) * 3.4f; var p = S(0) + (up * Mathf.Cos(a) + across * Mathf.Sin(a)) * (1.5f + 0.7f * R());
                Rock(p.x, p.y, m % 3 == 0 ? 0.8f + 0.3f * R() : 0.4f + 0.3f * R(), 0.25f);
            }
            for (int i = 8; i < path.sx.Length - 10; i += 5)
                for (int side = -1; side <= 1; side += 2)
                {
                    float pick = R(); var d = (S(i + 4) - S(i - 4)).normalized; var o = new Vector2(d.y, -d.x) * side;
                    var p = S(i) + o * (path.shalf[i] + R() * 0.8f - 0.25f) + d * (R() * 1.6f - 0.8f); float s = R() < 0.12f ? 0.5f + 0.2f * R() : 0.16f + 0.24f * R();
                    if (pick < 0.6f) Rock(p.x, p.y, s, 0.25f);
                }
            data.positions = pos.ToArray(); data.yaw = yaw.ToArray(); data.scale = scale.ToArray(); data.kind = kind.ToArray(); data.rotation = rot.ToArray();
            EditorUtility.SetDirty(data);
            report.AppendLine($"Rocas: {reseated} reasentadas, {removed} quitadas del arroyo, {added} nuevas; {pos.Count} en total.");
        }
    }
}
