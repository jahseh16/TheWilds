using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Ríos por Puntos: rivers and waterfalls placed point by point on Island2_Terrain, 100 % under the user's control
    /// (no gravity simulation). "Modo Poner Puntos" adds a point per left click on the terrain; every point can be dragged
    /// sideways in the Scene view; "Generar Malla de Agua" builds the water (RiverSplineBuilder).
    /// The click uses HandleUtility.AddDefaultControl so the Scene view does not select or deselect objects meanwhile.
    /// </summary>
    public class RiverSplineWindow : EditorWindow
    {
        RiverSpline current;
        bool placing;
        Vector2 scroll;

        [MenuItem("Wilds/Ríos por Puntos")]
        public static void Open()
        {
            var w = GetWindow<RiverSplineWindow>("Ríos por Puntos");
            w.minSize = new Vector2(300, 420);
            w.Show();
        }

        void OnEnable() { SceneView.duringSceneGui += OnScene; OnSelectionChange(); }
        void OnDisable() { SceneView.duringSceneGui -= OnScene; placing = false; }

        void OnSelectionChange()
        {
            var go = Selection.activeGameObject;
            var r = go != null ? go.GetComponentInParent<RiverSpline>() : null;
            if (r != null && r != current) { current = r; Repaint(); }
        }

        static Terrain FindTerrain()
        {
            var go = GameObject.Find("Island2_Terrain");
            var t = go != null ? go.GetComponent<Terrain>() : null;
            return t != null ? t : Terrain.activeTerrain;
        }

        // ------------------------------------------------------------------ window
        void OnGUI()
        {
            var big = new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold, fixedHeight = 38 };
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Ríos y cascadas por puntos", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("1. Nuevo Río / Cascada.  2. Activa Modo Poner Puntos y haz clic en el terreno a lo largo del cauce " +
                                    "(esferas numeradas; arrástralas para corregir).  3. Generar Malla de Agua.\n" +
                                    "El agua siempre baja: si pones los puntos de abajo hacia arriba se invierte sola. Donde la curva cae por un " +
                                    "acantilado se crea la cascada.", MessageType.Info);

            // river list
            var rivers = Object.FindObjectsByType<RiverSpline>(FindObjectsSortMode.None);
            System.Array.Sort(rivers, (a, b) => string.CompareOrdinal(a.name, b.name));
            if (rivers.Length > 0)
            {
                var names = new string[rivers.Length]; int sel = -1;
                for (int i = 0; i < rivers.Length; i++) { names[i] = $"{rivers[i].name}  ({rivers[i].points.Count} puntos)"; if (rivers[i] == current) sel = i; }
                int ns = EditorGUILayout.Popup("Río actual", sel, names);
                if (ns != sel && ns >= 0) { current = rivers[ns]; Selection.activeGameObject = current.gameObject; SceneView.RepaintAll(); }
            }
            else EditorGUILayout.LabelField("Aún no hay ríos en la escena.");

            EditorGUILayout.Space(4);
            if (GUILayout.Button("Nuevo Río / Cascada", big)) { current = NewRiver(); placing = true; SceneView.RepaintAll(); }

            using (new EditorGUI.DisabledScope(current == null))
            {
                var prev = GUI.backgroundColor;
                if (placing) GUI.backgroundColor = new Color(0.3f, 0.75f, 1f);
                bool np = GUILayout.Toggle(placing, placing ? "Modo Poner Puntos: ACTIVO (Esc para salir)" : "Modo Poner Puntos (Clic en Terreno)", big);
                GUI.backgroundColor = prev;
                if (np != placing) { placing = np; if (placing) FocusScene(); SceneView.RepaintAll(); }

                if (current != null)
                {
                    EditorGUILayout.Space(6);
                    EditorGUI.BeginChangeCheck();
                    float w = EditorGUILayout.Slider("Ancho del río (m)", current.width, 2f, 12f);
                    float d = EditorGUILayout.Slider("Profundidad (m)", current.depth, 0.15f, 0.6f);
                    float f = EditorGUILayout.Slider(new GUIContent("Caída para cascada (m/m)", "Un tramo que baja esto o más por metro es cascada (agua blanca)."), current.fallSlope, 0.8f, 4f);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(current, "Ajustes del río"); current.width = w; current.depth = d; current.fallSlope = f; EditorUtility.SetDirty(current); SceneView.RepaintAll(); }
                    EditorGUILayout.LabelField("Puntos", current.points.Count.ToString());

                    EditorGUILayout.Space(4);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(current.points.Count == 0))
                            if (GUILayout.Button("Deshacer último punto", big))
                            {
                                Undo.RecordObject(current, "Deshacer punto"); current.points.RemoveAt(current.points.Count - 1);
                                EditorUtility.SetDirty(current); SceneView.RepaintAll();
                            }
                        using (new EditorGUI.DisabledScope(current.points.Count < 2))
                            if (GUILayout.Button("Generar Malla de Agua", big)) Debug.Log(RiverSplineBuilder.Generate(current));
                    }
                    EditorGUILayout.Space(4);
                    var pc = GUI.backgroundColor; GUI.backgroundColor = new Color(1f, 0.55f, 0.5f);
                    if (GUILayout.Button("Borrar este Río", big) &&
                        EditorUtility.DisplayDialog("Borrar río", $"¿Borrar '{current.name}' con sus puntos y su agua?", "Borrar", "Cancelar"))
                    {
                        RiverSplineBuilder.Delete(current); current = null; placing = false; SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = pc;
                    if (current != null && !string.IsNullOrEmpty(current.lastReport)) EditorGUILayout.HelpBox(current.lastReport, MessageType.None);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        static void FocusScene() { if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus(); }

        RiverSpline NewRiver()
        {
            var parent = GameObject.Find("Island2_Water");
            int n = 1; while (GameObject.Find("Rio_" + n) != null) n++;
            var go = new GameObject("Rio_" + n);
            Undo.RegisterCreatedObjectUndo(go, "Nuevo río");
            if (parent != null) go.transform.SetParent(parent.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var r = go.AddComponent<RiverSpline>();
            r.terrain = FindTerrain();
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
            return r;
        }

        // ------------------------------------------------------------------ scene view
        void OnScene(SceneView view)
        {
            if (current == null) return;
            var e = Event.current;
            var terrain = current.terrain != null ? current.terrain : FindTerrain();
            var pts = current.points;

            // the curve the water will follow
            if (pts.Count >= 2 && e.type == EventType.Repaint)
            {
                var curve = RiverSplineBuilder.Curve(pts, 1f);
                var line = new Vector3[curve.Count];
                for (int i = 0; i < curve.Count; i++) line[i] = new Vector3(curve[i].x, RiverSplineBuilder.Ground(terrain, curve[i]) + 0.4f, curve[i].y);
                Handles.color = new Color(0.1f, 0.65f, 1f, 1f);
                Handles.DrawAAPolyLine(5f, line);
            }

            // numbered points, dragged on the horizontal plane and dropped back onto the ground
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                float size = HandleUtility.GetHandleSize(p) * 0.12f;
                Handles.color = i == 0 ? new Color(0.2f, 1f, 0.5f) : i == pts.Count - 1 ? new Color(1f, 0.6f, 0.2f) : new Color(0.15f, 0.6f, 1f);
                EditorGUI.BeginChangeCheck();
                var np = Handles.Slider2D(p, Vector3.up, Vector3.right, Vector3.forward, size, Handles.SphereHandleCap, Vector2.zero);
                if (EditorGUI.EndChangeCheck())
                {
                    np.y = RiverSplineBuilder.Ground(terrain, new Vector2(np.x, np.z));
                    Undo.RecordObject(current, "Mover punto"); pts[i] = np; EditorUtility.SetDirty(current); Repaint();
                }
                Handles.Label(p + Vector3.up * (size * 2.2f), (i + 1).ToString(), EditorStyles.whiteLargeLabel);
            }

            if (!placing || terrain == null) return;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { placing = false; e.Use(); Repaint(); return; }
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            var col = terrain.GetComponent<TerrainCollider>();
            if (col == null || !col.Raycast(ray, out var hit, 10000f)) return;
            Handles.color = new Color(0.15f, 0.6f, 1f, 1f);
            Handles.DrawWireDisc(hit.point, Vector3.up, current.width * 0.5f, 2f);
            if (pts.Count > 0) Handles.DrawDottedLine(pts[pts.Count - 1] + Vector3.up * 0.4f, hit.point + Vector3.up * 0.4f, 4f);
            Handles.Label(hit.point + Vector3.up * 2f, $"Clic: punto {pts.Count + 1}");
            if (e.type == EventType.MouseMove) view.Repaint();
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && HandleUtility.nearestControl == id)
            {
                Undo.RecordObject(current, "Añadir punto");
                pts.Add(hit.point);
                EditorUtility.SetDirty(current); EditorSceneManager.MarkSceneDirty(current.gameObject.scene);
                e.Use(); Repaint();
            }
        }
    }

    /// <summary>
    /// Builds the water of a RiverSpline:
    ///  - the points are joined by a centripetal Catmull-Rom curve (alpha 0.5: no cusps or self-intersections inside a segment,
    ///    Yuksel, Schaefer & Keyser 2011) and resampled every 0.75 m;
    ///  - the surface sits `depth` over the channel bed (lowest ground across the middle of the channel), never rising downstream
    ///    and never under the bed; each cross-section has 7 vertices: flat where the channel holds it, hugging the ground towards
    ///    a side without a bank, and an outer skirt that always ends under the terrain (the edges never float);
    ///  - stretches that drop >= fallSlope m per m are the waterfall: they go to a separate Water_Cascada mesh (white water,
    ///    vertex G) sharing the exact border vertices with the river (no gap), the curtain leaves the lip along the straight
    ///    line to the foot of the cliff, and a short foam plunge follows;
    ///  - vertex colour r = depth / 16, g = white water, a = fade at the ends; UV0 = flow (m/s), as Wilds/WaterLite (_VERTEXWATER)
    ///    expects. No depth texture: the depth is baked in the vertices.
    /// The underwater level map (Island2_Underwater) gets every river's water surface.
    /// </summary>
    public static class RiverSplineBuilder
    {
        const string OutDir = "Assets/Art/Generated/Island2/Water/Rivers";
        const string MatPath = "Assets/Art/Generated/Island2/Island2_WaterBucket.mat";
        const string BucketMap = "Assets/Art/Generated/Island2/Water/Bucket/Island2_WaterLevels.bytes";
        const float Step = 0.75f;
        const float SeaLevel = 0f;

        public static float Ground(Terrain t, Vector2 xz)
        {
            if (t == null) return 0f;
            return t.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + t.GetPosition().y;
        }

        // ---------------------------------------------------------------- centripetal Catmull-Rom
        static float Knot(Vector2 a, Vector2 b) => Mathf.Max(Mathf.Sqrt(Vector2.Distance(a, b)), 1e-3f);
        static Vector2 L(Vector2 a, Vector2 b, float ta, float tb, float t) => (tb - t) / (tb - ta) * a + (t - ta) / (tb - ta) * b;
        static Vector2 CR(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float u)
        {
            float t0 = 0f, t1 = t0 + Knot(p0, p1), t2 = t1 + Knot(p1, p2), t3 = t2 + Knot(p2, p3);
            float t = Mathf.Lerp(t1, t2, u);
            Vector2 a1 = L(p0, p1, t0, t1, t), a2 = L(p1, p2, t1, t2, t), a3 = L(p2, p3, t2, t3, t);
            Vector2 b1 = L(a1, a2, t0, t2, t), b2 = L(a2, a3, t1, t3, t);
            return L(b1, b2, t1, t2, t);
        }

        /// <summary>The curve through the points (XZ), resampled every `step` metres of arc length.</summary>
        public static List<Vector2> Curve(List<Vector3> points, float step)
        {
            var P = new List<Vector2>();
            foreach (var p in points) { var q = new Vector2(p.x, p.z); if (P.Count == 0 || (q - P[P.Count - 1]).sqrMagnitude > 0.09f) P.Add(q); }
            var dense = new List<Vector2>();
            if (P.Count < 2) { dense.AddRange(P); return dense; }
            for (int i = 0; i < P.Count - 1; i++)
            {
                Vector2 p0 = i > 0 ? P[i - 1] : 2f * P[0] - P[1];
                Vector2 p3 = i + 2 < P.Count ? P[i + 2] : 2f * P[i + 1] - P[i];
                int sub = Mathf.Max(4, Mathf.CeilToInt(Vector2.Distance(P[i], P[i + 1]) / 0.25f));
                for (int s = 0; s < sub; s++) dense.Add(CR(p0, P[i], P[i + 1], p3, s / (float)sub));
            }
            dense.Add(P[P.Count - 1]);
            var cs = new List<Vector2> { dense[0] }; float carry = 0f;
            for (int k = 1; k < dense.Count; k++)
            {
                Vector2 a = dense[k - 1], d = dense[k] - a; float len = d.magnitude; if (len < 1e-5f) continue;
                float t = step - carry;
                while (t <= len) { cs.Add(a + d * (t / len)); t += step; }
                carry = len - (t - step);
            }
            if ((cs[cs.Count - 1] - dense[dense.Count - 1]).sqrMagnitude > step * step * 0.1f) cs.Add(dense[dense.Count - 1]);
            return cs;
        }

        class MeshBuild { public List<Vector3> pos = new List<Vector3>(); public List<Color> col = new List<Color>(); public List<Vector2> uv = new List<Vector2>(); public List<int> tri = new List<int>(); }

        public static string Generate(RiverSpline r)
        {
            var terrain = r.terrain != null ? r.terrain : GameObject.Find("Island2_Terrain")?.GetComponent<Terrain>();
            if (terrain == null) return "Ríos: no Island2_Terrain in the scene.";
            if (r.points.Count < 2) return $"{r.name}: needs at least 2 points.";
            r.terrain = terrain;
            float G(float x, float z) => Ground(terrain, new Vector2(x, z));

            // water runs downhill: the higher end is the source
            var pts = new List<Vector3>(r.points);
            bool reversed = G(pts[0].x, pts[0].z) < G(pts[pts.Count - 1].x, pts[pts.Count - 1].z);
            if (reversed) pts.Reverse();
            var cs = Curve(pts, Step);
            int n = cs.Count;
            if (n < 2) return $"{r.name}: the points are too close together.";

            float half = r.width * 0.5f, depth = r.depth;
            var tan = new Vector2[n]; var bed = new float[n]; var W = new float[n]; var along = new float[n];
            float bedHalf = Mathf.Min(1.2f, half * 0.35f);
            for (int k = 0; k < n; k++)
            {
                var d = cs[Mathf.Min(k + 1, n - 1)] - cs[Mathf.Max(k - 1, 0)]; tan[k] = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.up;
                var rt = new Vector2(tan[k].y, -tan[k].x);
                float lo = float.MaxValue;
                for (int s = -3; s <= 3; s++) { float o = bedHalf * s / 3f; lo = Mathf.Min(lo, G(cs[k].x + rt.x * o, cs[k].y + rt.y * o)); }
                bed[k] = lo;
                if (k > 0) along[k] = along[k - 1] + Vector2.Distance(cs[k], cs[k - 1]);
            }
            // surface: depth over the bed, never rising downstream, never under the bed; smoothed
            for (int k = 0; k < n; k++) W[k] = bed[k] + depth;
            for (int k = 1; k < n; k++) W[k] = Mathf.Max(Mathf.Min(W[k], W[k - 1]), bed[k] + 0.05f);
            for (int it = 0; it < 3; it++)
            {
                var sm = (float[])W.Clone();
                for (int k = 1; k < n - 1; k++) sm[k] = W[k - 1] * 0.25f + W[k] * 0.5f + W[k + 1] * 0.25f;
                for (int k = 0; k < n; k++) W[k] = Mathf.Max(sm[k], bed[k] + 0.05f);
            }

            // waterfalls: runs of segments dropping >= fallSlope m/m (one-segment gaps closed), at least 1 m high in total
            var fallSeg = new bool[n];
            for (int k = 1; k < n; k++) fallSeg[k] = (W[k - 1] - W[k]) / Mathf.Max(along[k] - along[k - 1], 1e-3f) >= r.fallSlope;
            for (int k = 2; k < n - 1; k++) if (!fallSeg[k] && fallSeg[k - 1] && fallSeg[k + 1]) fallSeg[k] = true;
            var foam = new float[n]; var inFall = new bool[n]; int falls = 0; float fallDrop = 0f;
            for (int k = 1; k < n; k++)
            {
                if (!fallSeg[k] || fallSeg[k - 1]) continue;
                int a = k, b = k; while (b + 1 < n && fallSeg[b + 1]) b++;
                int lip = a - 1, foot = b;
                float drop = W[lip] - W[foot];
                if (drop < 1f) { for (int j = a; j <= b; j++) fallSeg[j] = false; continue; }
                falls++; fallDrop += drop;
                // the curtain falls clear of the rock: the upper hull of the draped profile (a smooth, never-rising sheet that is
                // never inside the rock), so the steps of a terraced cliff do not show through as horizontal lines
                var hull = new List<int>();
                for (int j = lip; j <= foot; j++)
                {
                    while (hull.Count >= 2)
                    {
                        int h0 = hull[hull.Count - 2], h1 = hull[hull.Count - 1];
                        float cross = (along[h1] - along[h0]) * (W[j] - W[h0]) - (W[h1] - W[h0]) * (along[j] - along[h0]);
                        if (cross >= 0f) hull.RemoveAt(hull.Count - 1); else break;
                    }
                    hull.Add(j);
                }
                for (int h = 1; h < hull.Count; h++)
                {
                    int h0 = hull[h - 1], h1 = hull[h]; float span = Mathf.Max(along[h1] - along[h0], 1e-3f);
                    for (int j = h0; j <= h1; j++) W[j] = Mathf.Max(W[j], Mathf.Lerp(W[h0], W[h1], (along[j] - along[h0]) / span));
                }
                for (int j = a; j <= b; j++) inFall[j] = true;
                for (int j = lip; j <= foot; j++) foam[j] = 1f;
                // plunge: white water for ~2 m after the foot, still in the waterfall object
                for (int j = foot + 1, m = 0; j < n && m < 3; j++, m++) { inFall[j] = true; foam[j] = Mathf.Max(foam[j], 0.7f - 0.22f * m); }
            }

            // cross-sections: skirt, -1, -0.5, 0, 0.5, 1, skirt
            float[] ts = { -1.18f, -1f, -0.5f, 0f, 0.5f, 1f, 1.18f };
            const int V = 7;
            var vp = new Vector3[n * V]; var vc = new Color[n * V]; var vu = new Vector2[n * V];
            int floating = 0; float total = along[n - 1];
            var wet = new List<Vector3>();
            for (int k = 0; k < n; k++)
            {
                var rt = new Vector2(tan[k].y, -tan[k].x);
                float fade = Mathf.Clamp01(along[k] / 2f) * Mathf.Clamp01((total - along[k]) / 3f);
                if (W[k] < SeaLevel + 0.3f) fade *= Mathf.Clamp01((W[k] - SeaLevel) / 0.3f);
                float slope = k > 0 ? Mathf.Max((W[k - 1] - W[k]) / Mathf.Max(along[k] - along[k - 1], 1e-3f), 0f) : 0f;
                var flow = tan[k] * Mathf.Clamp(0.5f + 1.5f * slope, 0.5f, 2.5f);
                float dk = W[k] - bed[k];
                for (int j = 0; j < V; j++)
                {
                    float t = ts[j], a = Mathf.Min(Mathf.Abs(t), 1f); bool skirt = Mathf.Abs(t) > 1.01f;
                    float off = t * half + (skirt ? Mathf.Sign(t) * 0.6f : 0f);
                    float px = cs[k].x + rt.x * off, pz = cs[k].y + rt.y * off, g = G(px, pz);
                    float y = foam[k] >= 1f && a < 0.99f ? W[k] : Mathf.Min(W[k], g + dk * (1f - a));   // a curtain is flat across
                    if (a >= 1f) y = Mathf.Min(y, g - (skirt ? 0.25f : 0.05f));     // sides and skirt always end inside the earth
                    if (skirt && y > g + 0.05f) floating++;
                    float vis = skirt ? 0f : Mathf.Max(y - g, 1.2f * (1f - a));
                    var c = new Color(Mathf.Clamp01(vis / 16f), foam[k], 0f, fade);
                    // white water: one even depth across the curtain (y - ground alternates on a terraced cliff -> banded alpha)
                    if (foam[k] >= 1f) c.r = skirt ? 0f : 2.5f * (1f - 0.6f * a) / 16f;
                    else if (foam[k] > 0f) c.r = Mathf.Max(c.r, 0.15f * (1f - a));
                    vp[k * V + j] = new Vector3(px, y, pz); vc[k * V + j] = c; vu[k * V + j] = flow * (foam[k] > 0.5f ? 2f : 1f);
                    if (y > g + 0.02f) wet.Add(new Vector3(px, y, pz));
                }
            }

            // one flow direction per stretch of white water: the shader's streaks take their phase from world position projected
            // across the flow, so a direction that turns a little from section to section (hundreds of metres from the origin)
            // would band the curtain into horizontal stripes
            for (int k = 0; k < n; k++)
            {
                if (foam[k] <= 0f || (k > 0 && foam[k - 1] > 0f)) continue;
                int e = k; Vector2 sum = Vector2.zero;
                while (e < n && foam[e] > 0f) { sum += tan[e]; e++; }
                var dir = sum.sqrMagnitude > 1e-6f ? sum.normalized : tan[k];
                for (int j = k; j < e; j++) for (int v = 0; v < V; v++) vu[j * V + v] = dir * vu[j * V + v].magnitude;
            }

            // segments into the river or the waterfall mesh; each mesh shares its section vertices
            var river = new MeshBuild(); var fall = new MeshBuild();
            var baseIdx = new Dictionary<(bool, int), int>();
            int Section(MeshBuild m, bool isFall, int k)
            {
                if (baseIdx.TryGetValue((isFall, k), out int bi)) return bi;
                bi = m.pos.Count; baseIdx[(isFall, k)] = bi;
                for (int j = 0; j < V; j++) { m.pos.Add(vp[k * V + j]); m.col.Add(vc[k * V + j]); m.uv.Add(vu[k * V + j]); }
                return bi;
            }
            for (int k = 1; k < n; k++)
            {
                var m = inFall[k] ? fall : river;
                int a0 = Section(m, inFall[k], k - 1), a1 = Section(m, inFall[k], k);
                for (int j = 0; j < V - 1; j++) m.tri.AddRange(new[] { a0 + j, a1 + j, a0 + j + 1, a0 + j + 1, a1 + j, a1 + j + 1 });
            }

            // assets and scene objects
            Directory.CreateDirectory(OutDir);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            r.riverMesh = WriteMesh(r.riverMesh, r.name + "_Agua", river);
            r.fallMesh = WriteMesh(r.fallMesh, r.name + "_Cascada", fall);
            var rr = Child(r, "Water_Rio", r.riverMesh, mat);
            var fr = Child(r, "Water_Cascada", r.fallMesh, mat);
            var tod = Object.FindAnyObjectByType<TimeOfDay>();
            if (tod != null)
            {
                var list = new List<Renderer>();
                if (tod.water != null) foreach (var x in tod.water) if (x != null && !list.Contains(x)) list.Add(x);
                foreach (var x in new[] { rr, fr }) if (x != null && !list.Contains(x)) list.Add(x);
                Undo.RecordObject(tod, "water list"); tod.water = list.ToArray(); EditorUtility.SetDirty(tod);
            }
            AssetDatabase.SaveAssets();
            string map = UpdateLevelMap();

            r.lastReport = $"{n} secciones, {along[n - 1]:F0} m de río{(reversed ? " (puntos invertidos: el agua baja desde el último)" : "")}.\n" +
                           $"Agua: {river.tri.Count / 3} triángulos. Cascadas: {falls}{(falls > 0 ? $" ({fallDrop:F1} m de caída, {fall.tri.Count / 3} triángulos)" : "")}.\n" +
                           $"Bordes sobre el suelo: {floating}. {map}";
            EditorUtility.SetDirty(r);
            EditorSceneManager.MarkSceneDirty(r.gameObject.scene);
            return $"River '{r.name}': {n} sections, {along[n - 1]:F0} m, water {river.tri.Count / 3} tris, waterfalls {falls} ({fall.tri.Count / 3} tris), floating skirt vertices {floating}. {map}";
        }

        static Mesh WriteMesh(Mesh m, string name, MeshBuild mb)
        {
            string path = m != null ? AssetDatabase.GetAssetPath(m) : "";
            if (mb.tri.Count == 0)
            {
                if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
                return null;
            }
            bool isNew = string.IsNullOrEmpty(path) || m.vertexCount == 0;
            if (isNew)
            {
                if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
                path = AssetDatabase.GenerateUniqueAssetPath(OutDir + "/" + name + ".asset");
                m = new Mesh();
            }
            else m.Clear();
            m.name = name;
            m.indexFormat = mb.pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(mb.pos); m.SetColors(mb.col); m.SetUVs(0, mb.uv); m.SetTriangles(mb.tri, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(m, path);                // data first, then the asset
            EditorUtility.SetDirty(m);
            return m;
        }

        static Renderer Child(RiverSpline r, string name, Mesh mesh, Material mat)
        {
            var tr = r.transform.Find(name);
            if (mesh == null) { if (tr != null) Undo.DestroyObjectImmediate(tr.gameObject); return null; }
            GameObject go;
            if (tr == null) { go = new GameObject(name); Undo.RegisterCreatedObjectUndo(go, "Agua del río"); go.transform.SetParent(r.transform, false); }
            else go = tr.gameObject;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);       // the vertices are in world space
            var mf = go.GetComponent<MeshFilter>(); if (mf == null) mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>(); if (mr == null) mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }

        /// <summary>"Borrar este Río": the object, its points and its meshes.</summary>
        public static void Delete(RiverSpline r)
        {
            foreach (var m in new[] { r.riverMesh, r.fallMesh })
                if (m != null) { var p = AssetDatabase.GetAssetPath(m); if (!string.IsNullOrEmpty(p)) AssetDatabase.DeleteAsset(p); }
            var scene = r.gameObject.scene;
            Undo.DestroyObjectImmediate(r.gameObject);
            var tod = Object.FindAnyObjectByType<TimeOfDay>();
            if (tod != null && tod.water != null)
            {
                var list = new List<Renderer>(); foreach (var x in tod.water) if (x != null) list.Add(x);
                tod.water = list.ToArray(); EditorUtility.SetDirty(tod);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("River deleted. " + UpdateLevelMap());
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>
        /// Rebuilds the underwater level map: the water bucket's map (when its water is still in the scene) plus the surface of
        /// every hand-placed river, so Island2_Underwater knows where the camera is under water.
        /// </summary>
        public static string UpdateLevelMap()
        {
            var fx = Object.FindAnyObjectByType<UnderwaterEffect>();
            if (fx == null) return "(no Island2_Underwater: level map not updated)";
            var terrain = GameObject.Find("Island2_Terrain")?.GetComponent<Terrain>();
            int Gn = fx.gridSize; float gs = fx.cellSize; var org = fx.origin;
            if (Gn <= 0 && terrain != null) { Gn = 513; org = terrain.GetPosition(); gs = terrain.terrainData.size.x / (Gn - 1); }
            if (Gn <= 0) return "(no level grid)";
            var bytes = new byte[Gn * Gn * 2];
            // base: the bucket's lake / rivers, if that water is still in the scene
            bool bucket = false;
            var root = GameObject.Find("Island2_Water");
            if (root != null) foreach (Transform c in root.transform) if (c.name.StartsWith("Water_")) bucket = true;
            if (bucket && File.Exists(BucketMap))
            {
                var b = File.ReadAllBytes(BucketMap);
                if (b.Length == bytes.Length) System.Array.Copy(b, bytes, b.Length);
            }
            else if (terrain != null)
            {
                for (int gi = 0; gi < Gn * Gn; gi++)
                {
                    var wp = org + new Vector3((gi % Gn) * gs, 0f, (gi / Gn) * gs);
                    if (Ground(terrain, new Vector2(wp.x, wp.z)) < SeaLevel) { ushort v = (ushort)Mathf.RoundToInt((SeaLevel + 100f) * 100f); bytes[2 * gi] = (byte)(v & 255); bytes[2 * gi + 1] = (byte)(v >> 8); }
                }
            }
            int stamped = 0;
            foreach (var r in Object.FindObjectsByType<RiverSpline>(FindObjectsSortMode.None))
                foreach (var m in new[] { r.riverMesh, r.fallMesh })
                {
                    if (m == null) continue;
                    var vs = m.vertices;
                    foreach (var p in vs)
                    {
                        if (terrain != null && p.y <= Ground(terrain, new Vector2(p.x, p.z)) + 0.02f) continue;
                        int gx = Mathf.RoundToInt((p.x - org.x) / gs), gz = Mathf.RoundToInt((p.z - org.z) / gs);
                        if (gx < 0 || gz < 0 || gx >= Gn || gz >= Gn) continue;
                        int gi = gz * Gn + gx; ushort v = (ushort)Mathf.Clamp(Mathf.RoundToInt((p.y + 100f) * 100f), 1, 65535);
                        ushort old = (ushort)(bytes[2 * gi] | (bytes[2 * gi + 1] << 8));
                        if (v > old) { bytes[2 * gi] = (byte)(v & 255); bytes[2 * gi + 1] = (byte)(v >> 8); stamped++; }
                    }
                }
            Directory.CreateDirectory(OutDir);
            string lp = OutDir + "/Island2_WaterLevels_Rios.bytes";
            File.WriteAllBytes(lp, bytes); AssetDatabase.ImportAsset(lp);
            Undo.RecordObject(fx, "level map");
            fx.levelMap = AssetDatabase.LoadAssetAtPath<TextAsset>(lp); fx.gridSize = Gn; fx.cellSize = gs; fx.origin = org;
            EditorUtility.SetDirty(fx);
            return $"Mapa bajo el agua: {stamped} celdas de río.";
        }
    }
}
