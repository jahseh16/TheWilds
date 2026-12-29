using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.EditorTools
{
    /// <summary>
    /// Wilds -> Ríos por Puntos: rivers, waterfalls and lakes placed by hand on Island_Extension, 100 % under the user's control
    /// (no gravity simulation). Three kinds:
    ///  - Centro: one point per click along the channel bed (numbered spheres, dragged sideways; the selected one has a vertical
    ///    handle for the water height there);
    ///  - Dos Orillas: pairs of clicks = a section with a left and a right bank point (free X/Y/Z with the position handle);
    ///    the water reaches exactly those points and its width and height are interpolated between sections;
    ///  - Lago: contour points (or one point + radius) and a level handle.
    /// The clicks use HandleUtility.AddDefaultControl so the Scene view does not select or deselect objects meanwhile.
    /// With "Regenerar al soltar" the water is rebuilt ~0.6 s after the last change.
    /// </summary>
    public class RiverSplineWindow : EditorWindow
    {
        RiverSpline current;
        bool placing, hasPendingLeft, autoRegen = true;
        Vector3 pendingLeft;
        int sel = -1;
        double regenAt = -1;
        Vector2 scroll;

        [MenuItem("Wilds/Ríos por Puntos")]
        public static void Open()
        {
            var w = GetWindow<RiverSplineWindow>("Ríos por Puntos");
            w.minSize = new Vector2(320, 480);
            w.Show();
        }

        void OnEnable() { SceneView.duringSceneGui += OnScene; OnSelectionChange(); }
        void OnDisable() { SceneView.duringSceneGui -= OnScene; placing = false; }

        void OnSelectionChange()
        {
            var go = Selection.activeGameObject;
            var r = go != null ? go.GetComponentInParent<RiverSpline>() : null;
            if (r != null && r != current) { SetCurrent(r); Repaint(); }
        }

        void SetCurrent(RiverSpline r) { current = r; sel = -1; hasPendingLeft = false; }

        void Update()
        {
            if (regenAt > 0 && EditorApplication.timeSinceStartup > regenAt)
            {
                regenAt = -1;
                if (current != null && RiverSplineBuilder.CanGenerate(current)) { Debug.Log(RiverSplineBuilder.Generate(current)); Repaint(); }
            }
        }

        void Changed()
        {
            if (current == null) return;
            EditorUtility.SetDirty(current); EditorSceneManager.MarkSceneDirty(current.gameObject.scene);
            if (autoRegen) regenAt = EditorApplication.timeSinceStartup + 0.6;
            SceneView.RepaintAll(); Repaint();
        }

        static Terrain FindTerrain()
        {
            var t = RiverSplineBuilder.ValleyTerrain();
            return t != null ? t : Terrain.activeTerrain;
        }

        // ------------------------------------------------------------------ window
        void OnGUI()
        {
            var big = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, fixedHeight = 34 };
            var mid = new GUIStyle(GUI.skin.button) { fontSize = 12, fixedHeight = 26 };
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Ríos, cascadas y lagos por puntos", EditorStyles.boldLabel);

            // river list
            var rivers = Object.FindObjectsByType<RiverSpline>(FindObjectsSortMode.None);
            System.Array.Sort(rivers, (a, b) => string.CompareOrdinal(a.name, b.name));
            if (rivers.Length > 0)
            {
                var names = new string[rivers.Length]; int cur = -1;
                for (int i = 0; i < rivers.Length; i++) { names[i] = $"{rivers[i].name}  ({KindName(rivers[i].kind)})"; if (rivers[i] == current) cur = i; }
                int ns = EditorGUILayout.Popup("Actual", cur, names);
                if (ns != cur && ns >= 0) { SetCurrent(rivers[ns]); Selection.activeGameObject = current.gameObject; SceneView.RepaintAll(); }
            }
            else EditorGUILayout.LabelField("Aún no hay ríos ni lagos en la escena.");

            EditorGUILayout.Space(4);
            if (GUILayout.Button("Nuevo Río / Cascada (1 punto central)", big)) { SetCurrent(NewRiver(RiverKind.Centro)); placing = true; FocusScene(); }
            if (GUILayout.Button("Nuevo Río por Orillas (Izq + Der)", big)) { SetCurrent(NewRiver(RiverKind.DosOrillas)); placing = true; FocusScene(); }
            if (GUILayout.Button("Nuevo Lago / Laguna", big)) { SetCurrent(NewRiver(RiverKind.Lago)); placing = true; FocusScene(); }

            if (current == null) { EditorGUILayout.EndScrollView(); return; }
            var r = current;
            EditorGUILayout.Space(6);
            EditorGUILayout.HelpBox(Help(r.kind), MessageType.Info);

            // placing toggle
            var prev = GUI.backgroundColor;
            if (placing) GUI.backgroundColor = new Color(0.3f, 0.75f, 1f);
            string label = r.kind == RiverKind.Centro ? "Modo Poner Puntos (Clic en Terreno)"
                         : r.kind == RiverKind.DosOrillas ? "Poner Puntos por Orillas (Izq + Der)" : "Poner Puntos de Contorno del Lago";
            bool np = GUILayout.Toggle(placing, placing ? label + ": ACTIVO (Esc)" : label, big);
            GUI.backgroundColor = prev;
            if (np != placing) { placing = np; hasPendingLeft = false; if (placing) FocusScene(); SceneView.RepaintAll(); }

            // settings
            EditorGUILayout.Space(6);
            EditorGUI.BeginChangeCheck();
            float w = r.width, d = r.depth, o = r.offsetY, f = r.fallSlope, lv = r.lakeLevel, rad = r.lakeRadius;
            if (r.kind == RiverKind.Centro)
            {
                w = EditorGUILayout.Slider("Ancho del río (m)", r.width, 2f, 12f);
                d = EditorGUILayout.Slider("Profundidad sobre el fondo (m)", r.depth, 0.15f, 0.6f);
            }
            if (r.kind != RiverKind.Lago)
            {
                o = EditorGUILayout.Slider(new GUIContent("Altura del agua (Offset Y, m)", "Sube o baja toda la superficie del agua."), r.offsetY, -2f, 5f);
                f = EditorGUILayout.Slider(new GUIContent("Caída para cascada (m/m)", "Un tramo que baja esto o más por metro es cascada (agua blanca)."), r.fallSlope, 0.8f, 4f);
            }
            else
            {
                lv = EditorGUILayout.FloatField("Nivel del lago (Y, m)", r.lakeLevel);
                if (r.points.Count < 3) rad = EditorGUILayout.Slider("Radio (lago de 1 punto, m)", r.lakeRadius, 2f, 80f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(r, "Ajustes del agua");
                r.width = w; r.depth = d; r.offsetY = o; r.fallSlope = f; r.lakeLevel = lv; r.lakeRadius = rad; Changed();
            }

            // height buttons
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(r.kind == RiverKind.Lago ? "Nivel del lago" : "Altura de todo el río", EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("▲ Subir 0.25 m", mid)) RaiseAll(0.25f);
                if (GUILayout.Button("▼ Bajar 0.25 m", mid)) RaiseAll(-0.25f);
            }
            int count = SectionCount(r);
            if (r.kind != RiverKind.Lago)
            {
                EditorGUILayout.LabelField(sel >= 0 && sel < count ? $"Sección seleccionada: {sel + 1} de {count}" : $"Sección seleccionada: ninguna (clic en una esfera) - {count} en total", EditorStyles.miniBoldLabel);
                using (new EditorGUI.DisabledScope(sel < 0 || sel >= count))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("▲ Subir sección", mid)) RaiseSection(0.25f);
                        if (GUILayout.Button("▼ Bajar sección", mid)) RaiseSection(-0.25f);
                    }
                    if (r.kind == RiverKind.DosOrillas && sel >= 0 && sel < count)
                    {
                        float cw = Vector2.Distance(new Vector2(r.left[sel].x, r.left[sel].z), new Vector2(r.right[sel].x, r.right[sel].z));
                        EditorGUI.BeginChangeCheck();
                        float nw = EditorGUILayout.Slider("Ancho de la sección (m)", cw, 1f, 30f);
                        if (EditorGUI.EndChangeCheck() && cw > 0.01f)
                        {
                            Undo.RecordObject(r, "Ancho de la sección");
                            Vector3 c = (r.left[sel] + r.right[sel]) * 0.5f, hl = (r.left[sel] - c), hr = (r.right[sel] - c);
                            float k = nw / cw; r.left[sel] = c + new Vector3(hl.x * k, hl.y, hl.z * k); r.right[sel] = c + new Vector3(hr.x * k, hr.y, hr.z * k);
                            Changed();
                        }
                    }
                }
            }
            else EditorGUILayout.LabelField($"Puntos de contorno: {r.points.Count}" + (r.points.Count < 3 ? " (1-2 puntos = lago redondo)" : ""), EditorStyles.miniBoldLabel);

            // actions
            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(count == 0 && !hasPendingLeft))
                    if (GUILayout.Button("Deshacer último punto", big)) UndoLast();
                using (new EditorGUI.DisabledScope(!RiverSplineBuilder.CanGenerate(r)))
                    if (GUILayout.Button("Generar Malla de Agua", big)) { regenAt = -1; Debug.Log(RiverSplineBuilder.Generate(r)); }
            }
            autoRegen = EditorGUILayout.ToggleLeft("Regenerar el agua al soltar (automático)", autoRegen);
            if (r.kind == RiverKind.Centro && r.points.Count >= 2 && GUILayout.Button("Convertir a Dos Orillas (editar cada orilla)", mid))
            {
                Undo.RecordObject(r, "Convertir a orillas"); RiverSplineBuilder.CenterToBanks(r); sel = -1; Changed();
            }
            EditorGUILayout.Space(4);
            var pc = GUI.backgroundColor; GUI.backgroundColor = new Color(1f, 0.55f, 0.5f);
            if (GUILayout.Button(r.kind == RiverKind.Lago ? "Borrar este Lago" : "Borrar este Río", big) &&
                EditorUtility.DisplayDialog("Borrar", $"¿Borrar '{r.name}' con sus puntos y su agua?", "Borrar", "Cancelar"))
            {
                RiverSplineBuilder.Delete(r); current = null; placing = false; SceneView.RepaintAll();
            }
            GUI.backgroundColor = pc;
            if (current != null && !string.IsNullOrEmpty(current.lastReport)) EditorGUILayout.HelpBox(current.lastReport, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        static string KindName(RiverKind k) => k == RiverKind.Centro ? "centro" : k == RiverKind.DosOrillas ? "dos orillas" : "lago";

        static string Help(RiverKind k)
        {
            switch (k)
            {
                case RiverKind.DosOrillas:
                    return "Cada par de clics = una sección: 1º clic orilla IZQUIERDA, 2º clic orilla DERECHA, en la altura de la pared hasta " +
                           "donde quieres el agua. Clic en una esfera para seleccionar la sección: sus flechas mueven cada orilla en X, Y (altura) y Z. " +
                           "Pon las secciones río abajo hasta el lago o el mar; ancho y altura se interpolan suavemente.";
                case RiverKind.Lago:
                    return "Clics alrededor de la orilla = contorno del lago (1 o 2 puntos = lago redondo con radio). La flecha vertical del " +
                           "centro (o Subir / Bajar) fija el nivel; el agua llena hasta donde el terreno sube por encima del nivel.";
                default:
                    return "Clic en el terreno a lo largo del cauce (esferas numeradas; arrástralas para corregir). Clic en una esfera = " +
                           "seleccionarla: su flecha vertical sube o baja el agua en ese punto. El agua siempre baja: si pones los puntos " +
                           "de abajo hacia arriba se invierte sola. Donde la curva cae por un acantilado se crea la cascada.";
            }
        }

        static int SectionCount(RiverSpline r) => r.kind == RiverKind.DosOrillas ? Mathf.Min(r.left.Count, r.right.Count) : r.points.Count;

        static void FocusScene() { if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus(); SceneView.RepaintAll(); }

        void RaiseAll(float dy)
        {
            var r = current; Undo.RecordObject(r, "Altura del agua");
            if (r.kind == RiverKind.Lago) r.lakeLevel += dy; else r.offsetY = Mathf.Clamp(r.offsetY + dy, -2f, 5f);
            Changed();
        }

        void RaiseSection(float dy)
        {
            var r = current; if (sel < 0 || sel >= SectionCount(r)) return;
            Undo.RecordObject(r, "Altura de la sección");
            if (r.kind == RiverKind.DosOrillas) { r.left[sel] += Vector3.up * dy; r.right[sel] += Vector3.up * dy; }
            else { RiverSplineBuilder.SyncLift(r); r.lift[sel] += dy; }
            Changed();
        }

        void UndoLast()
        {
            var r = current;
            if (hasPendingLeft) { hasPendingLeft = false; SceneView.RepaintAll(); return; }
            Undo.RecordObject(r, "Deshacer punto");
            if (r.kind == RiverKind.DosOrillas) { if (r.left.Count > 0) r.left.RemoveAt(r.left.Count - 1); if (r.right.Count > 0) r.right.RemoveAt(r.right.Count - 1); }
            else if (r.points.Count > 0) { r.points.RemoveAt(r.points.Count - 1); if (r.lift.Count > r.points.Count) r.lift.RemoveAt(r.lift.Count - 1); }
            if (sel >= SectionCount(r)) sel = SectionCount(r) - 1;
            Changed();
        }

        RiverSpline NewRiver(RiverKind kind)
        {
            var parent = GameObject.Find(RiverSplineBuilder.WaterRoot);
            string baseName = kind == RiverKind.Lago ? "Lago_" : "Rio_";
            int n = 1; while (GameObject.Find(baseName + n) != null) n++;
            var go = new GameObject(baseName + n);
            Undo.RegisterCreatedObjectUndo(go, "Nuevo río");
            if (parent != null) go.transform.SetParent(parent.transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var r = go.AddComponent<RiverSpline>();
            r.kind = kind; r.terrain = FindTerrain();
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
            if (current.kind == RiverKind.DosOrillas) DrawBanks(); else if (current.kind == RiverKind.Lago) DrawLake(terrain); else DrawCenter(terrain);

            if (!placing || terrain == null) return;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { placing = false; hasPendingLeft = false; e.Use(); Repaint(); return; }
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            var col = terrain.GetComponent<TerrainCollider>();
            if (col == null || !col.Raycast(ray, out var hit, 10000f)) return;

            var r = current;
            Handles.color = new Color(0.15f, 0.6f, 1f, 1f);
            string tip;
            if (r.kind == RiverKind.DosOrillas)
            {
                Handles.DrawWireDisc(hit.point, Vector3.up, 0.6f, 2f);
                if (hasPendingLeft) { Handles.DrawAAPolyLine(4f, pendingLeft, hit.point); tip = $"Sección {SectionCount(r) + 1}: clic = orilla DERECHA"; }
                else tip = $"Sección {SectionCount(r) + 1}: clic = orilla IZQUIERDA";
                if (hasPendingLeft) { Handles.color = new Color(0.2f, 1f, 0.5f); Handles.SphereHandleCap(0, pendingLeft, Quaternion.identity, HandleUtility.GetHandleSize(pendingLeft) * 0.12f, EventType.Repaint); }
            }
            else
            {
                Handles.DrawWireDisc(hit.point, Vector3.up, r.kind == RiverKind.Centro ? r.width * 0.5f : 0.8f, 2f);
                if (r.points.Count > 0) Handles.DrawDottedLine(r.points[r.points.Count - 1] + Vector3.up * 0.4f, hit.point + Vector3.up * 0.4f, 4f);
                tip = r.kind == RiverKind.Lago ? $"Clic: contorno {r.points.Count + 1}" : $"Clic: punto {r.points.Count + 1}";
            }
            Handles.Label(hit.point + Vector3.up * 2f, tip);
            if (e.type == EventType.MouseMove) view.Repaint();
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && HandleUtility.nearestControl == id)
            {
                if (r.kind == RiverKind.DosOrillas)
                {
                    if (!hasPendingLeft) { pendingLeft = hit.point; hasPendingLeft = true; }
                    else
                    {
                        Undo.RecordObject(r, "Añadir sección");
                        r.left.Add(pendingLeft); r.right.Add(hit.point); hasPendingLeft = false; sel = SectionCount(r) - 1;
                        Changed();
                    }
                }
                else
                {
                    Undo.RecordObject(r, "Añadir punto");
                    if (r.kind == RiverKind.Lago && r.points.Count == 0) r.lakeLevel = hit.point.y;   // the first contour click marks the shore
                    r.points.Add(hit.point); RiverSplineBuilder.SyncLift(r); sel = r.points.Count - 1;
                    Changed();
                }
                e.Use(); Repaint();
            }
        }

        bool DragOnGround(int i, Vector3 p, Terrain terrain, out Vector3 np)
        {
            float size = HandleUtility.GetHandleSize(p) * 0.12f;
            int cid = GUIUtility.GetControlID(FocusType.Passive);
            EditorGUI.BeginChangeCheck();
            np = Handles.Slider2D(cid, p, Vector3.up, Vector3.right, Vector3.forward, size, Handles.SphereHandleCap, Vector2.zero);
            bool changed = EditorGUI.EndChangeCheck();
            if (GUIUtility.hotControl == cid && sel != i) { sel = i; Repaint(); }
            if (changed) np.y = RiverSplineBuilder.Ground(terrain, new Vector2(np.x, np.z));
            return changed;
        }

        void DrawCenter(Terrain terrain)
        {
            var r = current; var pts = r.points;
            if (pts.Count >= 2 && Event.current.type == EventType.Repaint)
            {
                var curve = RiverSplineBuilder.Curve(pts, 1f);
                var line = new Vector3[curve.Count];
                for (int i = 0; i < curve.Count; i++) line[i] = new Vector3(curve[i].x, RiverSplineBuilder.Ground(terrain, curve[i]) + 0.4f, curve[i].y);
                Handles.color = new Color(0.1f, 0.65f, 1f, 1f);
                Handles.DrawAAPolyLine(5f, line);
            }
            RiverSplineBuilder.SyncLift(r);
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                Handles.color = i == sel ? Color.yellow : i == 0 ? new Color(0.2f, 1f, 0.5f) : i == pts.Count - 1 ? new Color(1f, 0.6f, 0.2f) : new Color(0.15f, 0.6f, 1f);
                if (DragOnGround(i, p, terrain, out var np)) { Undo.RecordObject(r, "Mover punto"); pts[i] = np; Changed(); }
                float size = HandleUtility.GetHandleSize(p) * 0.12f;
                Handles.Label(p + Vector3.up * (size * 2.2f), (i + 1).ToString(), EditorStyles.whiteLargeLabel);
                if (i != sel) continue;
                // the water level at this point: a disc and a vertical handle (lift)
                var lvl = p + Vector3.up * (r.depth + r.offsetY + r.lift[i]);
                Handles.color = new Color(0.3f, 0.8f, 1f, 1f);
                Handles.DrawWireDisc(lvl, Vector3.up, r.width * 0.5f, 3f);
                Handles.DrawDottedLine(p, lvl, 3f);
                EditorGUI.BeginChangeCheck();
                var nl = Handles.Slider(lvl, Vector3.up, HandleUtility.GetHandleSize(lvl) * 0.9f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(r, "Altura del punto"); r.lift[i] += nl.y - lvl.y; Changed(); }
                Handles.Label(lvl + Vector3.up * 0.6f, $"agua {r.depth + r.offsetY + r.lift[i]:+0.00;-0.00} m");
            }
        }

        void DrawBanks()
        {
            var r = current; int n = SectionCount(r);
            if (n >= 2 && Event.current.type == EventType.Repaint)
            {
                Handles.color = new Color(0.1f, 0.65f, 1f, 1f);
                Handles.DrawAAPolyLine(4f, RiverSplineBuilder.Chain(r.left, 6).ToArray());
                Handles.DrawAAPolyLine(4f, RiverSplineBuilder.Chain(r.right, 6).ToArray());
            }
            for (int i = 0; i < n; i++)
            {
                Vector3 L = r.left[i], R = r.right[i];
                Handles.color = i == sel ? Color.yellow : Color.white;
                Handles.DrawAAPolyLine(i == sel ? 6f : 3f, L, R);
                Handles.Label((L + R) * 0.5f + Vector3.up * 1.2f, $"S{i + 1}  {Vector3.Distance(L, R):F1} m", EditorStyles.whiteLargeLabel);
                if (i == sel)
                {
                    EditorGUI.BeginChangeCheck();
                    var nL = Handles.PositionHandle(L, Quaternion.identity);
                    var nR = Handles.PositionHandle(R, Quaternion.identity);
                    if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(r, "Mover orilla"); r.left[i] = nL; r.right[i] = nR; Changed(); }
                    Handles.Label(L + Vector3.up * 0.5f, "Izq", EditorStyles.boldLabel); Handles.Label(R + Vector3.up * 0.5f, "Der", EditorStyles.boldLabel);
                }
                foreach (var (p, c) in new[] { (L, new Color(0.2f, 1f, 0.5f)), (R, new Color(1f, 0.6f, 0.2f)) })
                {
                    float size = HandleUtility.GetHandleSize(p) * 0.11f;
                    Handles.color = c;
                    if (Handles.Button(p, Quaternion.identity, size, size * 1.3f, Handles.SphereHandleCap)) { sel = i; Repaint(); }
                }
            }
        }

        void DrawLake(Terrain terrain)
        {
            var r = current; var pts = r.points;
            if (pts.Count == 0) return;
            Vector3 c = Vector3.zero; foreach (var p in pts) c += p; c /= pts.Count;
            var lvl = new Vector3(c.x, r.lakeLevel, c.z);
            Handles.color = new Color(0.3f, 0.8f, 1f, 1f);
            if (pts.Count < 3) Handles.DrawWireDisc(new Vector3(pts[0].x, r.lakeLevel, pts[0].z), Vector3.up, r.lakeRadius, 3f);
            else
            {
                var loop = new Vector3[pts.Count + 1];
                for (int i = 0; i <= pts.Count; i++) { var p = pts[i % pts.Count]; loop[i] = new Vector3(p.x, r.lakeLevel, p.z); }
                Handles.DrawAAPolyLine(4f, loop);
            }
            for (int i = 0; i < pts.Count; i++)
            {
                Handles.color = i == sel ? Color.yellow : new Color(0.15f, 0.6f, 1f);
                if (DragOnGround(i, pts[i], terrain, out var np)) { Undo.RecordObject(r, "Mover contorno"); pts[i] = np; Changed(); }
                Handles.Label(pts[i] + Vector3.up * 1.5f, (i + 1).ToString(), EditorStyles.whiteLargeLabel);
            }
            Handles.color = new Color(0.3f, 0.8f, 1f, 1f);
            EditorGUI.BeginChangeCheck();
            var nl = Handles.Slider(lvl, Vector3.up, HandleUtility.GetHandleSize(lvl) * 1.1f, Handles.ArrowHandleCap, 0f);
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(r, "Nivel del lago"); r.lakeLevel = nl.y; Changed(); }
            Handles.Label(lvl + Vector3.up * 1f, $"nivel {r.lakeLevel:F2} m");
        }
    }

    /// <summary>
    /// Builds the water of a RiverSpline. Shared rules:
    ///  - curves are centripetal Catmull-Rom (alpha 0.5: no cusps or self-intersections inside a segment, Yuksel, Schaefer &
    ///    Keyser 2011);
    ///  - every cross-section has 9 vertices: an outer skirt on each side that always ends under the terrain, the bank vertices
    ///    and five inside; rows every ~0.75 m;
    ///  - stretches dropping >= fallSlope m per m (>= 1 m in total) are the waterfall: a separate Water_Cascada mesh (Water_Fall.mat,
    ///    white water in vertex G, see Curtain) that starts and ends on a section of the river (no gap), laid on the upper hull of the cliff profile (smooth,
    ///    never inside the rock), with one flow direction per curtain so the ripples do not band;
    ///  - vertex colour r = depth / 16, g = white water, a = fade at the ends; UV0 = flow (m/s), as Wilds/WaterLite (_VERTEXWATER)
    ///    expects. No depth texture: the depth is baked in the vertices.
    /// The underwater level map (Island2_Underwater) gets every river's and lake's water surface.
    /// </summary>
    public static class RiverSplineBuilder
    {
        const string OutDir = "Assets/Art/Generated/IslandExtension/River";
        const string MatPath = "Assets/Art/Water/Water_River.mat";          // Wilds/WaterLite, vertex water (not Island's water)
        public const string WaterRoot = "Island_Extension_Water";
        const string TerrainName = "Island_Extension";
        const string PathFile = "Assets/Art/Generated/Island_Extension_RiverPath.json";
        const string BucketMap = "Assets/Art/Generated/Island2/Water/Bucket/Island2_WaterLevels.bytes";
        const float Step = 0.75f;
        const float SeaLevel = 0f;
        const int V = 9;
        const float Approach = 4f, Plunge = 15f;                            // metres of river before the lip and after the foot drawn with the waterfall
        const string FallMatPath = "Assets/Art/Water/Water_Fall.mat", FallNoise = "Assets/Art/Water/Water_Waves.png";

        public static float Ground(Terrain t, Vector2 xz)
        {
            if (t == null) return 0f;
            return t.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + t.GetPosition().y;
        }

        public static Terrain ValleyTerrain()
        {
            var go = GameObject.Find(TerrainName);
            return go != null ? go.GetComponent<Terrain>() : null;
        }

        public static bool CanGenerate(RiverSpline r) =>
            r.kind == RiverKind.DosOrillas ? Mathf.Min(r.left.Count, r.right.Count) >= 2 : r.kind == RiverKind.Lago ? r.points.Count >= 1 : r.points.Count >= 2;

        public static void SyncLift(RiverSpline r)
        {
            while (r.lift.Count < r.points.Count) r.lift.Add(0f);
            while (r.lift.Count > r.points.Count) r.lift.RemoveAt(r.lift.Count - 1);
        }

        // ---------------------------------------------------------------- centripetal Catmull-Rom
        static float Knot(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Sqrt(Vector3.Distance(a, b)), 1e-3f);
        static Vector3 L(Vector3 a, Vector3 b, float ta, float tb, float t) => (tb - t) / (tb - ta) * a + (t - ta) / (tb - ta) * b;
        static Vector3 CR(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            float t0 = 0f, t1 = t0 + Knot(p0, p1), t2 = t1 + Knot(p1, p2), t3 = t2 + Knot(p2, p3);
            float t = Mathf.Lerp(t1, t2, u);
            Vector3 a1 = L(p0, p1, t0, t1, t), a2 = L(p1, p2, t1, t2, t), a3 = L(p2, p3, t2, t3, t);
            Vector3 b1 = L(a1, a2, t0, t2, t), b2 = L(a2, a3, t1, t3, t);
            return L(b1, b2, t1, t2, t);
        }
        static Vector3 Ph(List<Vector3> P, int i) => i < 0 ? 2f * P[0] - P[1] : i >= P.Count ? 2f * P[P.Count - 1] - P[P.Count - 2] : P[i];
        static Vector3 XZ(Vector3 p) => new Vector3(p.x, 0f, p.z);

        /// <summary>3D curve through the points (for drawing the banks).</summary>
        public static List<Vector3> Chain(List<Vector3> P, int sub)
        {
            var o = new List<Vector3>();
            if (P.Count < 2) { o.AddRange(P); return o; }
            for (int i = 0; i < P.Count - 1; i++) for (int s = 0; s < sub; s++) o.Add(CR(Ph(P, i - 1), P[i], P[i + 1], Ph(P, i + 2), s / (float)sub));
            o.Add(P[P.Count - 1]);
            return o;
        }

        /// <summary>The XZ curve through the points, resampled every `step` m of arc length; s = point index + fraction.</summary>
        static void CurveP(List<Vector3> P, float step, List<Vector2> outP, List<float> outS)
        {
            var dense = new List<Vector2>(); var ds = new List<float>();
            for (int i = 0; i < P.Count - 1; i++)
            {
                Vector3 p0 = XZ(Ph(P, i - 1)), p1 = XZ(P[i]), p2 = XZ(P[i + 1]), p3 = XZ(Ph(P, i + 2));
                int sub = Mathf.Max(4, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 0.25f));
                for (int s = 0; s < sub; s++) { var v = CR(p0, p1, p2, p3, s / (float)sub); dense.Add(new Vector2(v.x, v.z)); ds.Add(i + s / (float)sub); }
            }
            dense.Add(new Vector2(P[P.Count - 1].x, P[P.Count - 1].z)); ds.Add(P.Count - 1);
            outP.Add(dense[0]); outS.Add(ds[0]); float carry = 0f;
            for (int k = 1; k < dense.Count; k++)
            {
                Vector2 a = dense[k - 1], d = dense[k] - a; float len = d.magnitude; if (len < 1e-5f) continue;
                float t = step - carry;
                while (t <= len) { outP.Add(a + d * (t / len)); outS.Add(Mathf.Lerp(ds[k - 1], ds[k], t / len)); t += step; }
                carry = len - (t - step);
            }
            if ((outP[outP.Count - 1] - dense[dense.Count - 1]).sqrMagnitude > step * step * 0.1f) { outP.Add(dense[dense.Count - 1]); outS.Add(ds[ds.Count - 1]); }
        }

        /// <summary>The centre curve through the points (XZ) every `step` m, for drawing.</summary>
        public static List<Vector2> Curve(List<Vector3> points, float step)
        {
            var P = Dedup(points, null, out _);
            var o = new List<Vector2>(); var s = new List<float>();
            if (P.Count < 2) { foreach (var p in P) o.Add(new Vector2(p.x, p.z)); return o; }
            CurveP(P, step, o, s);
            return o;
        }

        static List<Vector3> Dedup(List<Vector3> pts, List<float> lift, out List<float> liftOut)
        {
            var P = new List<Vector3>(); liftOut = new List<float>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (P.Count > 0 && (XZ(pts[i]) - XZ(P[P.Count - 1])).sqrMagnitude <= 0.09f) continue;
                P.Add(pts[i]); liftOut.Add(lift != null && i < lift.Count ? lift[i] : 0f);
            }
            return P;
        }

        // ---------------------------------------------------------------- rows (cross-sections)
        class Rows
        {
            public int n; public Vector3[] vp; public Color[] vc; public Vector2[] vu; public float[] foam; public bool[] inFall, curtain; public Vector2[] tan;      // foam = white water 0..1, curtain = the falling rows
            public float length; public int falls; public float fallDrop; public int floating; public bool reversed; public string note = "";
            public Rows(int n) { this.n = n; vp = new Vector3[n * V]; vc = new Color[n * V]; vu = new Vector2[n * V]; foam = new float[n]; inFall = new bool[n]; curtain = new bool[n]; tan = new Vector2[n]; }
        }

        /// <summary>Waterfalls on a surface profile S (m) along the stream: marks foam / inFall and lifts S to the upper hull.</summary>
        static void Falls(float[] S, float[] along, float fallSlope, Rows rw)
        {
            int n = S.Length;
            var fallSeg = new bool[n];
            for (int k = 1; k < n; k++) fallSeg[k] = (S[k - 1] - S[k]) / Mathf.Max(along[k] - along[k - 1], 1e-3f) >= fallSlope;
            for (int k = 2; k < n - 1; k++) if (!fallSeg[k] && fallSeg[k - 1] && fallSeg[k + 1]) fallSeg[k] = true;
            for (int k = 1; k < n; k++)
            {
                if (!fallSeg[k] || fallSeg[k - 1]) continue;
                int a = k, b = k; while (b + 1 < n && fallSeg[b + 1]) b++;
                int lip = a - 1, foot = b;
                float drop = S[lip] - S[foot];
                if (drop < 1f) { for (int j = a; j <= b; j++) fallSeg[j] = false; continue; }
                rw.falls++; rw.fallDrop += drop;
                // the curtain falls clear of the rock: upper hull of the profile (smooth, never inside the rock)
                var hull = new List<int>();
                for (int j = lip; j <= foot; j++)
                {
                    while (hull.Count >= 2)
                    {
                        int h0 = hull[hull.Count - 2], h1 = hull[hull.Count - 1];
                        float cross = (along[h1] - along[h0]) * (S[j] - S[h0]) - (S[h1] - S[h0]) * (along[j] - along[h0]);
                        if (cross >= 0f) hull.RemoveAt(hull.Count - 1); else break;
                    }
                    hull.Add(j);
                }
                for (int h = 1; h < hull.Count; h++)
                {
                    int h0 = hull[h - 1], h1 = hull[h]; float span = Mathf.Max(along[h1] - along[h0], 1e-3f);
                    for (int j = h0; j <= h1; j++) S[j] = Mathf.Max(S[j], Mathf.Lerp(S[h0], S[h1], (along[j] - along[h0]) / span));
                }
                // white water: hardly any where the water bends over the lip, broken strands down the face, a boil at the foot, and
                // then patches that thin out over the pool: both ends of the mesh are plain river water, so no line shows
                for (int j = lip; j <= foot; j++)
                {
                    rw.inFall[j] = true; rw.curtain[j] = true;
                    rw.foam[j] = Mathf.Lerp(0.30f, 0.64f, Mathf.SmoothStep(0f, 1f, (S[lip] - S[j]) / drop / 0.45f));
                }
                rw.foam[foot] = 0.74f;
                for (int j = lip - 1; j >= 0 && along[lip] - along[j] < Approach; j--) { rw.inFall[j + 1] = true; rw.foam[j] = Mathf.Max(rw.foam[j], 0.30f * Mathf.SmoothStep(1f, 0f, (along[lip] - along[j]) / (Approach - 1f))); }
                for (int j = foot + 1; j < n && along[j] - along[foot] < Plunge; j++) { rw.inFall[j] = true; rw.foam[j] = Mathf.Max(rw.foam[j], 0.74f * Mathf.SmoothStep(1f, 0f, (along[j] - along[foot]) / (Plunge - 2.5f))); }
            }
        }

        static float EndFade(float along, float total, float level)
        {
            float fade = Mathf.Clamp01(along / 2f) * Mathf.Clamp01((total - along) / 3f);
            if (level < SeaLevel + 0.3f) fade *= Mathf.Clamp01((level - SeaLevel) / 0.3f);
            return fade;
        }

        static Color VColor(float y, float g, float across01, bool skirt, float foam, bool curtain, float fade)
        {
            float a = Mathf.Abs(across01);                       // 0 = middle, 1 = bank
            float vis = skirt ? 0f : Mathf.Max(y - g, 0.35f * (1f - a));      // the real depth: bars and riffles look shallow
            var c = new Color(Mathf.Clamp01(vis / 16f), foam, 0f, fade);
            if (curtain) c.r = skirt ? 0f : 2.5f * (1f - 0.6f * a) / 16f;      // white water: an even depth across the curtain
            else if (foam > 0f) c.r = Mathf.Max(c.r, 0.15f * (1f - a));
            return c;
        }

        /// <summary>Centro: one point per click on the bed.</summary>
        static Rows RowsCenter(RiverSpline r, Terrain terrain)
        {
            float G(float x, float z) => Ground(terrain, new Vector2(x, z));
            SyncLift(r);
            var P = Dedup(r.points, r.lift, out var lifts);
            if (P.Count < 2) return null;
            bool reversed = G(P[0].x, P[0].z) < G(P[P.Count - 1].x, P[P.Count - 1].z);   // water runs downhill: the higher end is the source
            if (reversed) { P.Reverse(); lifts.Reverse(); }
            var cs = new List<Vector2>(); var sp = new List<float>();
            CurveP(P, Step, cs, sp);
            int n = cs.Count; if (n < 2) return null;
            var rw = new Rows(n) { reversed = reversed };
            float half = r.width * 0.5f;
            var bed = new float[n]; var W = new float[n]; var along = new float[n];
            float bedHalf = Mathf.Min(1.2f, half * 0.35f);
            for (int k = 0; k < n; k++)
            {
                var d = cs[Mathf.Min(k + 1, n - 1)] - cs[Mathf.Max(k - 1, 0)]; rw.tan[k] = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.up;
                var rt = new Vector2(rw.tan[k].y, -rw.tan[k].x);
                float lo = float.MaxValue;
                for (int s = -3; s <= 3; s++) { float o = bedHalf * s / 3f; lo = Mathf.Min(lo, G(cs[k].x + rt.x * o, cs[k].y + rt.y * o)); }
                bed[k] = lo;
                if (k > 0) along[k] = along[k - 1] + Vector2.Distance(cs[k], cs[k - 1]);
            }
            // depth over the bed, never rising downstream, smoothed; then the user's height: offset + lift of the points
            for (int k = 0; k < n; k++) W[k] = bed[k] + r.depth;
            for (int k = 1; k < n; k++) W[k] = Mathf.Max(Mathf.Min(W[k], W[k - 1]), bed[k] + 0.05f);
            for (int it = 0; it < 3; it++)
            {
                var sm = (float[])W.Clone();
                for (int k = 1; k < n - 1; k++) sm[k] = W[k - 1] * 0.25f + W[k] * 0.5f + W[k + 1] * 0.25f;
                for (int k = 0; k < n; k++) W[k] = Mathf.Max(sm[k], bed[k] + 0.05f);
            }
            for (int k = 0; k < n; k++)
            {
                int i0 = Mathf.Clamp(Mathf.FloorToInt(sp[k]), 0, lifts.Count - 1), i1 = Mathf.Min(i0 + 1, lifts.Count - 1);
                float f = Mathf.SmoothStep(0f, 1f, sp[k] - i0);
                W[k] = Mathf.Max(W[k] + r.offsetY + Mathf.Lerp(lifts[i0], lifts[i1], f), bed[k] + 0.05f);
            }
            Falls(W, along, r.fallSlope, rw);
            rw.length = along[n - 1];

            float[] ts = { -1.18f, -1f, -0.7f, -0.35f, 0f, 0.35f, 0.7f, 1f, 1.18f };
            for (int k = 0; k < n; k++)
            {
                var rt = new Vector2(rw.tan[k].y, -rw.tan[k].x);
                float fade = EndFade(along[k], rw.length, W[k]);
                float slope = k > 0 ? Mathf.Max((W[k - 1] - W[k]) / Mathf.Max(along[k] - along[k - 1], 1e-3f), 0f) : 0f;
                var flow = rw.tan[k] * Mathf.Clamp(0.5f + 1.5f * slope, 0.5f, 2.5f) * (rw.curtain[k] ? 2f : 1f);
                float dk = W[k] - bed[k];
                for (int j = 0; j < V; j++)
                {
                    float t = ts[j], a = Mathf.Min(Mathf.Abs(t), 1f); bool skirt = Mathf.Abs(t) > 1.01f;
                    float off = t * half + (skirt ? Mathf.Sign(t) * 0.6f : 0f);
                    float px = cs[k].x + rt.x * off, pz = cs[k].y + rt.y * off, g = G(px, pz);
                    float y = rw.curtain[k] && a < 0.99f ? W[k] : Mathf.Min(W[k], g + dk * (1f - a));   // a curtain is flat across
                    if (a >= 1f) y = Mathf.Min(y, g - (skirt ? 0.25f : 0.05f));                            // sides and skirt end inside the earth
                    if (skirt && y > g + 0.05f) rw.floating++;
                    rw.vp[k * V + j] = new Vector3(px, y, pz);
                    rw.vc[k * V + j] = VColor(y, g, a, skirt, rw.foam[k], rw.curtain[k], fade);
                    rw.vu[k * V + j] = flow;
                }
            }
            return rw;
        }

        /// <summary>Dos Orillas: sections of a left and a right bank point; the water reaches exactly those points.</summary>
        static Rows RowsBanks(RiverSpline r, Terrain terrain)
        {
            float G(float x, float z) => Ground(terrain, new Vector2(x, z));
            int m = Mathf.Min(r.left.Count, r.right.Count);
            if (m < 2) return null;
            var Ls = new List<Vector3>(); var Rs = new List<Vector3>();
            for (int i = 0; i < m; i++)
            {
                if (Ls.Count > 0 && (XZ(r.left[i] + r.right[i]) - XZ(Ls[Ls.Count - 1] + Rs[Rs.Count - 1])).sqrMagnitude < 0.36f) continue;   // centres < 0.3 m apart
                Ls.Add(r.left[i]); Rs.Add(r.right[i]);
            }
            if (Ls.Count < 2) return null;
            bool reversed = Ls[0].y + Rs[0].y < Ls[Ls.Count - 1].y + Rs[Rs.Count - 1].y;      // the higher end is the source
            if (reversed) { Ls.Reverse(); Rs.Reverse(); var t = Ls; Ls = Rs; Rs = t; }          // keep left / right as seen downstream
            // rows: both banks on their own Catmull-Rom curve with the same parameter
            var rowL = new List<Vector3>(); var rowR = new List<Vector3>();
            for (int i = 0; i < Ls.Count - 1; i++)
            {
                float len = Vector3.Distance(XZ(Ls[i] + Rs[i]) * 0.5f, XZ(Ls[i + 1] + Rs[i + 1]) * 0.5f);
                int sub = Mathf.Max(2, Mathf.CeilToInt(len / r.rowStep));
                for (int s = 0; s < sub; s++)
                {
                    float u = s / (float)sub;
                    rowL.Add(CR(Ph(Ls, i - 1), Ls[i], Ls[i + 1], Ph(Ls, i + 2), u));
                    rowR.Add(CR(Ph(Rs, i - 1), Rs[i], Rs[i + 1], Ph(Rs, i + 2), u));
                }
            }
            rowL.Add(Ls[Ls.Count - 1]); rowR.Add(Rs[Rs.Count - 1]);
            int n = rowL.Count;
            var rw = new Rows(n) { reversed = reversed };
            var cen = new Vector2[n]; var along = new float[n]; var S = new float[n];
            for (int k = 0; k < n; k++)
            {
                var c = (rowL[k] + rowR[k]) * 0.5f; cen[k] = new Vector2(c.x, c.z);
                S[k] = c.y + r.offsetY;
                if (k > 0) along[k] = along[k - 1] + Vector2.Distance(cen[k], cen[k - 1]);
            }
            for (int k = 0; k < n; k++) { var d = cen[Mathf.Min(k + 1, n - 1)] - cen[Mathf.Max(k - 1, 0)]; rw.tan[k] = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.up; }
            var S0 = (float[])S.Clone();
            Falls(S, along, r.fallSlope, rw);
            rw.length = along[n - 1];

            float[] ts = { -0.2f, 0f, 0.13f, 0.3f, 0.5f, 0.7f, 0.87f, 1f, 1.2f };       // across, from the left bank (0) to the right bank (1)
            int inAir = 0;
            for (int k = 0; k < n; k++)
            {
                float lift = S[k] - S0[k] + r.offsetY;                          // user offset + curtain hull
                Vector3 Lk = rowL[k] + Vector3.up * lift, Rk = rowR[k] + Vector3.up * lift;
                var across = new Vector2(Rk.x - Lk.x, Rk.z - Lk.z); var outR = across.sqrMagnitude > 1e-6f ? across.normalized : new Vector2(rw.tan[k].y, -rw.tan[k].x);
                float fade = EndFade(along[k], rw.length, S[k]);
                float slope = k > 0 ? Mathf.Max((S[k - 1] - S[k]) / Mathf.Max(along[k] - along[k - 1], 1e-3f), 0f) : 0f;
                var flow = rw.tan[k] * Mathf.Clamp(0.5f + 1.5f * slope, 0.5f, 2.5f) * (rw.curtain[k] ? 2f : 1f);
                for (int j = 0; j < V; j++)
                {
                    float t = ts[j]; bool skirt = t < 0f || t > 1f;
                    float tc = Mathf.Clamp01(t);
                    var p = Vector3.Lerp(Lk, Rk, tc);
                    if (skirt) { var o = (t < 0f ? -outR : outR) * 0.8f; p.x += o.x; p.z += o.y; }
                    float g = G(p.x, p.z);
                    float y = p.y;
                    if (skirt) { y = Mathf.Min(y, g - 0.25f); if (y > g + 0.05f) rw.floating++; }
                    else if ((j == 1 || j == V - 2) && y > g + 0.3f && g > SeaLevel) inAir++;            // a bank point the user left in the air
                    rw.vp[k * V + j] = new Vector3(p.x, y, p.z);
                    rw.vc[k * V + j] = VColor(y, g, Mathf.Abs(tc * 2f - 1f), skirt, rw.foam[k], rw.curtain[k], fade);
                    rw.vu[k * V + j] = flow;
                }
            }
            if (inAir > 0) rw.note = $"Ojo: {inAir} puntos de orilla quedan > 30 cm sobre el suelo (agua en el aire): bájalos o acércalos a la pared.";
            return rw;
        }

        class MeshBuild { public List<Vector3> pos = new List<Vector3>(); public List<Color> col = new List<Color>(); public List<Vector2> uv = new List<Vector2>(), uv1 = new List<Vector2>(), uv2 = new List<Vector2>(); public List<int> tri = new List<int>(); }

        /// <summary>Rows into the river mesh and the waterfall mesh; each mesh shares its own section vertices.</summary>
        static void Assemble(Rows rw, Terrain terrain, MeshBuild river, MeshBuild fall)
        {
            int n = rw.n;
            // one flow direction per stretch of white water: the shader's streaks take their phase from world position projected
            // across the flow, so a direction that turns a little from row to row would band the curtain into stripes
            for (int k = 0; k < n; k++)
            {
                if (rw.foam[k] <= 0f || (k > 0 && rw.foam[k - 1] > 0f)) continue;
                int e = k; Vector2 sum = Vector2.zero;
                while (e < n && rw.foam[e] > 0f) { sum += rw.tan[e]; e++; }
                var dir = sum.sqrMagnitude > 1e-6f ? sum.normalized : rw.tan[k];
                for (int j = k; j < e; j++) for (int v = 0; v < V; v++) rw.vu[j * V + v] = dir * rw.vu[j * V + v].magnitude;
            }
            var baseIdx = new Dictionary<int, int>();
            int Section(int k)
            {
                if (baseIdx.TryGetValue(k, out int bi)) return bi;
                bi = river.pos.Count; baseIdx[k] = bi;
                for (int j = 0; j < V; j++) { river.pos.Add(rw.vp[k * V + j]); river.col.Add(rw.vc[k * V + j]); river.uv.Add(rw.vu[k * V + j]); }
                return bi;
            }
            for (int k = 1; k < n; k++)
            {
                if (rw.inFall[k]) { int e = k; while (e + 1 < n && rw.inFall[e + 1]) e++; Curtain(rw, terrain, k - 1, e, fall); k = e; continue; }
                int a0 = Section(k - 1), a1 = Section(k);
                for (int j = 0; j < V - 1; j++) { Tri(river, a0 + j, a1 + j, a0 + j + 1); Tri(river, a0 + j + 1, a1 + j, a1 + j + 1); }
            }
        }

        public const int FallColumns = 21;

        /// <summary>
        /// The waterfall between rows `from` and `to`, finer than the river, for Wilds/WaterLite with _FALLS. UV1 = metres across and the
        /// time (s) the water takes to get there from the top: a texture scrolled in that time runs faster and stretches as the water
        /// falls and bunches up in the pool, without shearing. UV2.x = real depth over the ground (m, negative = buried). Last come
        /// two low curtains of spray over the foot (colour B = 1, UV2.y = height 0..1).
        /// </summary>
        static void Curtain(Rows rw, Terrain terrain, int from, int to, MeshBuild m)
        {
            const int Sub = 2; const float Calm = 0.9f;
            int rows = (to - from) * Sub + 1, start = m.pos.Count, foot = 0;
            float time = 0f, length = 0f, footLength = 0f, footSpeed = Calm, top = rw.vp[from * V + V / 2].y; Vector3 last = Vector3.zero;
            float lipLength = -1f, faceLength = 0f;
            for (int k = from + 1; k <= to; k++) if (rw.curtain[k] && rw.curtain[k - 1]) faceLength += Vector3.Distance(rw.vp[k * V + V / 2], rw.vp[(k - 1) * V + V / 2]);
            for (int r = 0; r < rows; r++)
            {
                int k = from + r / Sub, k1 = Mathf.Min(k + 1, to); float f = r % Sub / (float)Sub;
                Vector3 l = Vector3.Lerp(rw.vp[k * V + 1], rw.vp[k1 * V + 1], f), q = Vector3.Lerp(rw.vp[k * V + V - 2], rw.vp[k1 * V + V - 2], f);
                float y = Mathf.Lerp(rw.vp[k * V + V / 2].y, rw.vp[k1 * V + V / 2].y, f), white = Mathf.Lerp(rw.foam[k], rw.foam[k1], f), fade = Mathf.Lerp(rw.vc[k * V + V / 2].a, rw.vc[k1 * V + V / 2].a, f);
                var flow = Vector2.Lerp(rw.vu[k * V + V / 2], rw.vu[k1 * V + V / 2], f); bool falling = rw.curtain[k] && (f == 0f || rw.curtain[k1]);
                var mid = (l + q) * 0.5f; mid.y = y; float step = r > 0 ? Vector3.Distance(mid, last) : 0f; last = mid; length += step;
                if (falling)
                {
                    if (lipLength < 0f) lipLength = length;
                    foot = r; footLength = length; footSpeed = Mathf.Min(Mathf.Sqrt(Calm * Calm + 7f * Mathf.Max(top - y, 0f)), 7f);
                }
                float speed = falling ? footSpeed : Calm + (footSpeed - Calm) * Mathf.Exp((footLength - length) / 1.5f);
                time += step / speed;
                float width = Vector2.Distance(new Vector2(l.x, l.z), new Vector2(q.x, q.z));
                float free = falling ? Mathf.Clamp01((length - lipLength) / 1.5f) * Mathf.Clamp01((lipLength + faceLength - length) / 1.5f) : 0f;
                for (int c = 0; c < FallColumns; c++)
                {
                    float t = c / (FallColumns - 1f), across = (t - 0.5f) * width;
                    var p = Vector3.Lerp(l, q, t);
                    // the sheet is not a board: thicker cords of water over the ribs of the rock
                    p.y = y + free * Mathf.Sin(t * Mathf.PI) * 0.75f * Mathf.Max(Mathf.PerlinNoise(across * 0.55f + 17f, length * 0.16f + 5f) - 0.3f, 0f);
                    float depth = p.y - Ground(terrain, new Vector2(p.x, p.z));
                    if (!falling) depth = Mathf.Max(depth, 0.35f * (1f - Mathf.Abs(t * 2f - 1f)));       // as VColor does for the river
                    m.pos.Add(p); m.uv.Add(flow); m.uv1.Add(new Vector2(across, time)); m.uv2.Add(new Vector2(Mathf.Clamp(depth, -2f, 8f), 0f));
                    m.col.Add(new Color(Mathf.Clamp01(depth / 16f), white, 0f, fade));
                }
                if (r == 0) continue;
                int a0 = start + (r - 1) * FallColumns, a1 = a0 + FallColumns;
                for (int c = 0; c < FallColumns - 1; c++) { Tri(m, a0 + c, a1 + c, a0 + c + 1); Tri(m, a0 + c + 1, a1 + c, a1 + c + 1); }
            }

            if (foot == 0 || foot + 3 >= rows) return;
            int wet = start + (foot + 1) * FallColumns, c0 = 0, c1 = FallColumns - 1;
            while (c0 < c1 && m.uv2[wet + c0].x < 0.1f) c0++; while (c1 > c0 && m.uv2[wet + c1].x < 0.1f) c1--;
            if (c1 - c0 < 3) return;
            Vector3 A = m.pos[wet + c0], B = m.pos[wet + c1]; var side = B - A; side.y = 0f; float wide = side.magnitude; var down = Vector3.Cross(Vector3.up, side).normalized;
            if (Vector3.Dot(down, m.pos[start + (rows - 1) * FallColumns + FallColumns / 2] - m.pos[wet + FallColumns / 2]) < 0f) down = -down;
            for (int layer = 0; layer < 2; layer++)
            {
                const int Across = 10, Up = 4; float tall = layer == 0 ? 2.6f : 1.5f; int first = m.pos.Count;
                for (int u = 0; u <= Up; u++)
                    for (int c = 0; c <= Across; c++)
                    {
                        float x = c / (float)Across, bow = Mathf.Sin(x * Mathf.PI), h = u / (float)Up;
                        var p = Vector3.Lerp(A, B, x) + down * (-0.7f + layer * 1.3f + bow * 0.9f + h * h * 0.6f); p.y = A.y - 0.05f + h * tall * (0.7f + 0.3f * Mathf.Sin(x * 9f + layer * 2f));
                        m.pos.Add(p); m.uv.Add(Vector2.zero); m.uv1.Add(new Vector2(x * wide * 0.7f + 31f * (layer + 1), h * tall / 1.3f)); m.uv2.Add(new Vector2(1f, h));
                        m.col.Add(new Color(0f, Mathf.Clamp01(bow * 1.4f), 1f, 1f));
                    }
                for (int u = 0; u < Up; u++)
                    for (int c = 0; c < Across; c++) { int i0 = first + u * (Across + 1) + c, i1 = i0 + Across + 1; Tri(m, i0, i1, i0 + 1); Tri(m, i0 + 1, i1, i1 + 1); }
            }
        }

        /// <summary>A triangle wound to face up (the banks may have been clicked right-then-left).</summary>
        static void Tri(MeshBuild m, int a, int b, int c)
        {
            Vector3 u = m.pos[b] - m.pos[a], v = m.pos[c] - m.pos[a];
            if (u.z * v.x - u.x * v.z < 0f) { int t = b; b = c; c = t; }
            m.tri.Add(a); m.tri.Add(b); m.tri.Add(c);
        }

        /// <summary>Lago: flat water at lakeLevel inside the contour (or the circle), out to where the terrain rises over it.</summary>
        static MeshBuild BuildLake(RiverSpline r, Terrain terrain, out string stats)
        {
            var mb = new MeshBuild(); stats = "";
            var pts = r.points; bool circle = pts.Count < 3;
            float level = r.lakeLevel;
            Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = -mn;
            if (circle) { var c = new Vector2(pts[0].x, pts[0].z); mn = c - Vector2.one * r.lakeRadius; mx = c + Vector2.one * r.lakeRadius; }
            else foreach (var p in pts) { mn = Vector2.Min(mn, new Vector2(p.x, p.z)); mx = Vector2.Max(mx, new Vector2(p.x, p.z)); }
            mn -= Vector2.one * 3f; mx += Vector2.one * 3f;
            float step = Mathf.Max(1.25f, Mathf.Max(mx.x - mn.x, mx.y - mn.y) / 180f);
            int nx = Mathf.CeilToInt((mx.x - mn.x) / step) + 1, nz = Mathf.CeilToInt((mx.y - mn.y) / step) + 1;
            float Dist(Vector2 q)                                         // signed distance to the lake outline (< 0 inside)
            {
                if (circle) return Vector2.Distance(q, new Vector2(pts[0].x, pts[0].z)) - r.lakeRadius;
                bool inside = false; float best = float.MaxValue;
                for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                {
                    Vector2 a = new Vector2(pts[i].x, pts[i].z), b = new Vector2(pts[j].x, pts[j].z);
                    if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                    var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    best = Mathf.Min(best, Vector2.Distance(q, a + ab * t));
                }
                return inside ? -best : best;
            }
            var idx = new int[nx * nz]; var gnd = new float[nx * nz]; var dst = new float[nx * nz];
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    var q = new Vector2(mn.x + x * step, mn.y + z * step);
                    float g = Ground(terrain, q); gnd[z * nx + x] = g; float dq = Dist(q); dst[z * nx + x] = dq;
                    // inside the outline (plus 2.5 m to bury the shore), and not far under a hill
                    idx[z * nx + x] = dq < 2.5f && g < level + 1f ? 0 : -1;
                }
            for (int i = 0; i < idx.Length; i++)
            {
                if (idx[i] < 0) continue;
                float x = mn.x + (i % nx) * step, z = mn.y + (i / nx) * step;
                idx[i] = mb.pos.Count;
                mb.pos.Add(new Vector3(x, level, z));
                // alpha fades out over the last metres past the outline: where the shore does not rise above the level (an
                // outline drawn on flat ground) the lake ends soft instead of in grid steps
                float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1f, 2.5f, dst[i]));
                mb.col.Add(new Color(Mathf.Clamp01(Mathf.Max(level - gnd[i], 0f) / 16f), 0f, 0f, fadeOut));
                mb.uv.Add(new Vector2(0.08f, 0.05f));                       // still water: a slow drift for the ripples
            }
            int floating = 0;
            for (int z = 0; z < nz - 1; z++)
                for (int x = 0; x < nx - 1; x++)
                {
                    int a = idx[z * nx + x], b = idx[(z + 1) * nx + x], c = idx[z * nx + x + 1], d = idx[(z + 1) * nx + x + 1];
                    if (a < 0 || b < 0 || c < 0 || d < 0) continue;
                    Tri(mb, a, b, c); Tri(mb, c, b, d);
                }
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    int i = z * nx + x; if (idx[i] < 0) continue;
                    bool edge = x == 0 || z == 0 || x == nx - 1 || z == nz - 1 || idx[i - 1] < 0 || idx[i + 1] < 0 || idx[i - nx] < 0 || idx[i + nx] < 0;
                    if (edge && level - gnd[i] > 0.15f && dst[i] < 1.5f) floating++;     // farther out it has faded already
                }
            stats = $"Lago: nivel {level:F2} m, {mb.tri.Count / 3} triángulos, celda {step:F2} m." +
                    (floating > 0 ? $"\nOjo: {floating} vértices del borde quedan sobre el suelo: amplía el contorno o baja el nivel." : " Bordes enterrados.");
            return mb;
        }

        /// <summary>Turns a Centro river into Dos Orillas: each point becomes a section as wide as the river at the water level.</summary>
        public static void CenterToBanks(RiverSpline r)
        {
            SyncLift(r);
            var terrain = r.terrain != null ? r.terrain : ValleyTerrain();
            r.left.Clear(); r.right.Clear();
            int n = r.points.Count;
            for (int i = 0; i < n; i++)
            {
                var d = XZ(r.points[Mathf.Min(i + 1, n - 1)] - r.points[Mathf.Max(i - 1, 0)]).normalized;
                var rt = new Vector3(d.z, 0f, -d.x);
                var p = r.points[i];
                float y = Ground(terrain, new Vector2(p.x, p.z)) + r.depth + r.lift[i];
                r.left.Add(new Vector3(p.x - rt.x * r.width * 0.5f, y, p.z - rt.z * r.width * 0.5f));
                r.right.Add(new Vector3(p.x + rt.x * r.width * 0.5f, y, p.z + rt.z * r.width * 0.5f));
            }
            r.kind = RiverKind.DosOrillas;
        }

        // ---------------------------------------------------------------- the valley river from the sculpted path
        [System.Serializable] internal class ValleyPath
        {
            public float[] x, z, bed, water, left, right;       // left / right: how far each bank may be from the middle (m)
            public float halfBed;
            public float[] sx, sz, swater, shalf;               // the side stream: middle line, water level, half width
            public float[] spurs;                               // x, z, direction x, z of each spur of land (rocks go on its tip)
        }
        internal static ValleyPath ReadValleyPath() => JsonUtility.FromJson<ValleyPath>(File.ReadAllText(PathFile));

        /// <summary>
        /// Wilds -> Río y poza del valle: rebuilds Rio_Valle and Arroyo_Valle (two banks) and Poza_Valle (round lake) of
        /// Island_Extension from the path file the channel was carved with (Tools/rio/make.py). Each bank point is put a little
        /// inside the ground that rises over the water level, so the water fills the carved channel exactly and its edge is the
        /// terrain's. The objects stay editable in "Ríos por Puntos".
        /// </summary>
        [MenuItem("Wilds/Río y poza del valle (Island_Extension)")]
        public static void BuildValleyMenu() => Debug.Log(BuildValley());

        public static string BuildValley()
        {
            var terrain = ValleyTerrain();
            if (terrain == null) return "Ríos: no " + TerrainName + " in the scene.";
            var path = ReadValleyPath();
            var root = GameObject.Find(WaterRoot);
            if (root == null) root = new GameObject(WaterRoot);
            RiverSpline Fresh(string name, RiverKind kind)
            {
                var old = root.transform.Find(name);
                var r = old != null ? old.GetComponent<RiverSpline>() : null;
                if (r == null) { var go = new GameObject(name); go.transform.SetParent(root.transform, false); r = go.AddComponent<RiverSpline>(); }
                r.kind = kind; r.terrain = terrain; r.points.Clear(); r.lift.Clear(); r.left.Clear(); r.right.Clear();
                return r;
            }

            // the source pool: a round lake at the level the river leaves it with
            const float PoolRadius = 12f, PoolLevel = 27.40f;
            var centre = new Vector2(-614f, 408f);
            var pool = Fresh("Poza_Valle", RiverKind.Lago);
            pool.points.Add(new Vector3(centre.x, PoolLevel, centre.y));
            pool.lakeLevel = PoolLevel; pool.lakeRadius = PoolRadius;

            int first = 0;                                                          // the river starts at the pool's lip: over the pool it hung in the air
            for (int i = 0; i < path.x.Length; i++) if (Vector2.Distance(new Vector2(path.x[i], path.z[i]), centre) < PoolRadius - 3f) first = i + 1;
            var river = Fresh("Rio_Valle", RiverKind.DosOrillas);
            river.rowStep = 2f; river.fallSlope = 0.8f;
            Banks(river, terrain, path.x, path.z, path.water, path.bed, path.left, path.right, first, 3f, 1.5f);
            string report = Generate(pool) + "\n" + Generate(river);

            if (path.sx != null && path.sx.Length > 8)
            {
                var stream = Fresh("Arroyo_Valle", RiverKind.DosOrillas);
                stream.rowStep = 1.5f; stream.fallSlope = 1.2f;
                var reach = new float[path.shalf.Length]; for (int i = 0; i < reach.Length; i++) reach[i] = path.shalf[i] + 1.1f;
                Banks(stream, terrain, path.sx, path.sz, path.swater, null, reach, reach, 0, 2f, 0.5f);
                report += "\n" + Generate(stream);
            }
            return report;
        }

        /// <summary>Bank points every `every` m (1 m where the water falls), each where the terrain rises over the level or a little farther in.</summary>
        static void Banks(RiverSpline r, Terrain terrain, float[] x, float[] z, float[] level, float[] bed, float[] left, float[] right, int first, float every, float from)
        {
            int n = x.Length; float walked = 1e3f;
            Vector2 C(int i) => new Vector2(x[i], z[i]);
            Vector2 Across(int i) { var d = (C(Mathf.Min(i + 6, n - 1)) - C(Mathf.Max(i - 6, 0))).normalized; return new Vector2(d.y, -d.x); }     // right, looking downstream
            for (int i = first; i < n; i++)
            {
                if (i > first) walked += Vector2.Distance(C(i), C(i - 1));
                bool steep = level[Mathf.Max(i - 6, 0)] - level[Mathf.Min(i + 6, n - 1)] > 2f;
                if (walked < (steep ? 1f : every) && i < n - 1) continue;
                if (bed != null && bed[i] < SeaLevel - 1.5f) break;                     // under the sea: the sea sheet covers it
                walked = 0f;
                float Half(float side, float most)
                {
                    float o = 0f;
                    for (int k = Mathf.Max(i - 3, first); k <= Mathf.Min(i + 3, n - 1); k += 3)      // the widest of the stretch this section stands for
                    {
                        float w = from;
                        while (w < most && Ground(terrain, C(k) + Across(k) * (side * w)) < level[k] + 0.08f) w += 0.25f;
                        o = Mathf.Max(o, w);
                    }
                    foreach (float more in new[] { 1.2f, 0.9f, 0.6f, 0.3f })
                        if (Ground(terrain, C(i) + Across(i) * (side * (o + more))) >= level[i]) return o + more;
                    return o;
                }
                Vector2 l = C(i) - Across(i) * Half(-1f, left != null && left.Length == n ? left[i] : 7.5f), q = C(i) + Across(i) * Half(1f, right != null && right.Length == n ? right[i] : 7.5f);
                r.left.Add(new Vector3(l.x, level[i], l.y));
                r.right.Add(new Vector3(q.x, level[i], q.y));
            }
        }

        /// <summary>Olive-brown valley water for Wilds/WaterLite with vertex water: no textures, its own material (Island's water is not touched).</summary>
        static void EnsureRiverMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(MatPath) != null) return;
            var m = new Material(Shader.Find("Wilds/WaterLite")) { renderQueue = 2990 };
            m.EnableKeyword("_VERTEXWATER"); m.SetFloat("_VertexWater", 1f);
            m.SetColor("_ShallowColor", new Color(0.345f, 0.325f, 0.205f));
            m.SetColor("_DeepColor", new Color(0.13f, 0.125f, 0.08f));
            m.SetColor("_SkyColor", new Color(0.19f, 0.19f, 0.13f));
            m.SetFloat("_Absorption", 4.2f);
            m.SetFloat("_WaveStrength", 0.4f);
            m.SetFloat("_WaveScale", 2f);
            m.SetFloat("_FoamWidth", 0.3f);
            m.SetFloat("_ShoreFoam", 0.10f);
            AssetDatabase.CreateAsset(m, MatPath);
        }

        /// <summary>The waterfall's material: the river's, always with its colours, plus fine foam from a noise texture the project already has.</summary>
        static Material FallMaterial(Material river)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(FallMatPath);
            if (m == null) { m = new Material(river); AssetDatabase.CreateAsset(m, FallMatPath); }
            m.shader = river.shader; m.CopyPropertiesFromMaterial(river); m.renderQueue = river.renderQueue;
            m.EnableKeyword("_VERTEXWATER"); m.EnableKeyword("_FALLS"); m.SetFloat("_Falls", 1f);
            m.SetTexture("_FallNoise", AssetDatabase.LoadAssetAtPath<Texture2D>(FallNoise));
            m.SetColor("_FoamColor", new Color(0.76f, 0.77f, 0.72f));          // aerated valley water: warm grey, not pure white
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------------------------------------------------------------- generate
        public static string Generate(RiverSpline r)
        {
            var terrain = r.terrain != null ? r.terrain : ValleyTerrain();
            if (terrain == null) return "Ríos: no " + TerrainName + " in the scene.";
            if (!CanGenerate(r)) return $"{r.name}: not enough points.";
            r.terrain = terrain;
            MeshBuild river, fall = new MeshBuild(); string report;
            if (r.kind == RiverKind.Lago) river = BuildLake(r, terrain, out report);
            else
            {
                var rw = r.kind == RiverKind.DosOrillas ? RowsBanks(r, terrain) : RowsCenter(r, terrain);
                if (rw == null) return $"{r.name}: the points are too close together.";
                river = new MeshBuild();
                Assemble(rw, terrain, river, fall);
                report = $"{rw.n} secciones, {rw.length:F0} m{(rw.reversed ? " (el agua baja desde el último punto)" : "")}.\n" +
                         $"Agua: {river.tri.Count / 3} triángulos. Cascadas: {rw.falls}{(rw.falls > 0 ? $" ({rw.fallDrop:F1} m de caída, {fall.tri.Count / 3} triángulos)" : "")}.\n" +
                         $"Faldones sobre el suelo: {rw.floating}." + (rw.note.Length > 0 ? "\n" + rw.note : "");
            }

            Directory.CreateDirectory(OutDir);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            bool lake = r.kind == RiverKind.Lago;
            r.riverMesh = WriteMesh(r.riverMesh, r.name + (lake ? "_Lago" : "_Agua"), river);
            r.fallMesh = WriteMesh(r.fallMesh, r.name + "_Cascada", fall);
            Child(r, lake ? "Water_Rio" : "Water_Lago", null, mat);
            var rr = Child(r, lake ? "Water_Lago" : "Water_Rio", r.riverMesh, mat);
            var fr = Child(r, "Water_Cascada", r.fallMesh, r.fallMesh != null ? FallMaterial(mat) : mat);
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
            r.lastReport = report + "\n" + map;
            EditorUtility.SetDirty(r);
            EditorSceneManager.MarkSceneDirty(r.gameObject.scene);
            return $"{r.name} ({r.kind}): {river.tri.Count / 3} water tris, {fall.tri.Count / 3} waterfall tris. {report.Replace("\n", " ")} {map}";
        }

        static Mesh WriteMesh(Mesh m, string name, MeshBuild mb)
        {
            string path = m != null ? AssetDatabase.GetAssetPath(m) : "";
            if (mb.tri.Count == 0)
            {
                if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
                return null;
            }
            bool isNew = string.IsNullOrEmpty(path) || m.vertexCount == 0 || Path.GetFileNameWithoutExtension(path) != name;
            if (isNew)
            {
                if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
                path = AssetDatabase.GenerateUniqueAssetPath(OutDir + "/" + name + ".asset");
                m = new Mesh();
            }
            else m.Clear();
            m.name = name;
            m.indexFormat = mb.pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(mb.pos); m.SetColors(mb.col); m.SetUVs(0, mb.uv); if (mb.uv1.Count > 0) { m.SetUVs(1, mb.uv1); m.SetUVs(2, mb.uv2); } m.SetTriangles(mb.tri, 0);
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

        /// <summary>"Borrar este Río / Lago": the object, its points and its meshes.</summary>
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
        /// every hand-placed river and lake, so Island2_Underwater knows where the camera is under water.
        /// </summary>
        public static string UpdateLevelMap()
        {
            var fx = Object.FindAnyObjectByType<UnderwaterEffect>();
            if (fx == null) return "(no Island2_Underwater: level map not updated)";
            var terrain = ValleyTerrain();
            int Gn = fx.gridSize; float gs = fx.cellSize; var org = fx.origin;
            if (Gn <= 0 && terrain != null) { Gn = 513; org = terrain.GetPosition(); gs = terrain.terrainData.size.x / (Gn - 1); }
            if (Gn <= 0) return "(no level grid)";
            var bytes = new byte[Gn * Gn * 2];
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
                    var tint = m.colors; int at = -1;
                    foreach (var p in m.vertices)
                    {
                        if (tint[++at].b > 0.5f) continue;                             // spray, not a water surface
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
            return $"Mapa bajo el agua: {stamped} celdas.";
        }
    }
}
