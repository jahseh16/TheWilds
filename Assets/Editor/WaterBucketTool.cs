using UnityEditor;
using UnityEditor.TerrainTools;
using UnityEngine;

namespace Wilds.EditorTools
{
    /// <summary>
    /// "Balde de Agua" as a terrain tool: Terrain Inspector -> Paint Terrain -> pick "Balde de Agua" in the tool list (next to
    /// Raise or Lower, Paint Texture, Set Height...). A left click on the terrain moves the water bucket there and pours the water
    /// at once (gravity simulation of WaterBucketGenerator). The Inspector shows the bucket settings, "Derramar" and "Borrar Agua".
    /// The tool never writes the heightmap: OnPaint returns false.
    /// </summary>
    public class WaterBucketTool : TerrainPaintTool<WaterBucketTool>
    {
        Editor bucketEditor;
        bool clickHandled;

        public override string GetName() => "Balde de Agua";
        public override string GetDescription() =>
            "Clic izquierdo sobre el terreno: coloca el balde ahí y derrama el agua por gravedad (sigue los canales que excaves, " +
            "llena los cuencos hasta su desborde y baja al mar). No modifica el relieve.";

        static WaterSource Bucket(Terrain terrain, bool create)
        {
            WaterSource best = null;
            foreach (var w in Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None))
                if (best == null || w.name == "WaterSource_Spring") best = w;
            if (best == null && create)
            {
                var go = new GameObject("WaterSource_Spring");
                Undo.RegisterCreatedObjectUndo(go, "Crear Balde de Agua");
                best = go.AddComponent<WaterSource>();
                best.output = GameObject.Find("Island2_Water")?.transform;
            }
            if (best != null && best.terrain == null) best.terrain = terrain;
            if (best != null) WaterBucketGenerator.EnsureVisual(best);
            return best;
        }

        public override void OnInspectorGUI(Terrain terrain, IOnInspectorGUI editContext)
        {
            EditorGUILayout.HelpBox("Clic izquierdo sobre el terreno = mover el balde ahí y derramar el agua al instante.", MessageType.Info);
            var src = Bucket(terrain, false);
            if (src == null) { EditorGUILayout.LabelField("Aún no hay balde: haz clic en el terreno para crearlo."); return; }
            EditorGUILayout.ObjectField("Balde", src, typeof(WaterSource), true);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Derramar / Generar Agua", GUILayout.Height(28))) Debug.Log(WaterBucketGenerator.Generate(src, true));
                if (GUILayout.Button("Borrar Agua", GUILayout.Height(28))) Debug.Log(WaterBucketGenerator.ClearWater(src));
            }
            EditorGUILayout.Space();
            Editor.CreateCachedEditor(src, null, ref bucketEditor);
            // the bucket's own settings (river width, depth over the bed, lake level...) without its buttons
            var so = bucketEditor.serializedObject; so.Update();
            var it = so.GetIterator(); bool enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                if (it.name == "m_Script" || it.name == "visual" || it.name == "lastReport") continue;
                EditorGUILayout.PropertyField(it, true);
            }
            so.ApplyModifiedProperties();
            if (!string.IsNullOrEmpty(src.lastReport)) EditorGUILayout.HelpBox(src.lastReport, MessageType.None);
        }

        public override void OnSceneGUI(Terrain terrain, IOnSceneGUI editContext)
        {
            var e = Event.current;
            if (e.type == EventType.MouseUp || e.type == EventType.MouseLeaveWindow) clickHandled = false;
            if (!editContext.hitValidTerrain) return;
            var hit = editContext.raycastHit;
            Handles.color = new Color(0.15f, 0.6f, 1f, 1f);
            Handles.DrawWireDisc(hit.point, hit.normal, 2.5f, 3f);
            Handles.DrawWireDisc(hit.point, hit.normal, 0.6f, 3f);
            Handles.Label(hit.point + Vector3.up * 2.5f, "Balde de agua: clic para derramar");
            if (e.type == EventType.MouseMove) editContext.Repaint(RepaintFlags.Scene);
        }

        public override bool OnPaint(Terrain terrain, IOnPaint editContext)
        {
            // OnPaint runs on the click and on every drag step: pour once per click
            var e = Event.current;
            if (clickHandled || e == null || e.button != 0) return false;
            clickHandled = true;
            var size = terrain.terrainData.size; var o = terrain.GetPosition();
            var p = new Vector3(o.x + editContext.uv.x * size.x, 0f, o.z + editContext.uv.y * size.z);
            p.y = terrain.SampleHeight(p) + o.y + 0.3f;
            var src = Bucket(terrain, true);
            Undo.RecordObject(src.transform, "Mover Balde de Agua");
            src.transform.position = p;
            // generate after this terrain event (it creates objects and saves assets)
            EditorApplication.delayCall += () => { if (src != null) Debug.Log(WaterBucketGenerator.Generate(src, true)); };
            return false;                                       // the heightmap is never touched
        }
    }
}
