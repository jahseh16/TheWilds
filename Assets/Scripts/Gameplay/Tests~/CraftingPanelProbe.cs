// Run with Unity Pipeline "script run" during Play Mode. Always use a private
// inventory, camera and canvas. Never modify the active player or save a scene.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Wilds.Gameplay;
using static Wilds.Gameplay.ItemId;
using Object = UnityEngine.Object;

public static class CraftingPanelProbe
{
    const int Width = 1820, Height = 960;
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static string Main()
    {
        Check(Application.isPlaying && EventSystem.current != null, "Run in Play Mode with the HUD enabled");
        EventSystem.current.StartCoroutine(Run());
        return "Capture queued";
    }

    static System.Collections.IEnumerator Run()
    {
        var host = new GameObject("Crafting test") { hideFlags = HideFlags.HideAndDontSave };
        var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
        try
        {
            var camera = host.AddComponent<Camera>();
            camera.enabled = true;
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << 5;
            camera.orthographic = true;
            camera.orthographicSize = Height * .0005f;
            camera.aspect = (float)Width / Height;
            camera.farClipPlane = 5;
            host.transform.position = new Vector3(0, -500, 0);
            var canvas = new GameObject("Test canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(host.transform, false);
            canvas.renderMode = RenderMode.WorldSpace;
            var area = (RectTransform)canvas.transform;
            area.sizeDelta = new Vector2(Width, Height);
            area.localPosition = Vector3.forward * 2;
            area.localScale = Vector3.one * .001f;
            canvas.worldCamera = camera;

            var pack = new InventoryState(StarterRules.Limits);
            pack.TryAdd(Stick, 8); pack.TryAdd(Leaf, 11); pack.TryAdd(Stone, 5);
            pack.TryAdd(Sap, 1);
            int notifications = 0;
            bool closed = false;
            var type = typeof(Wilds.TouchUI).Assembly.GetType("Wilds.Gameplay.CraftingPanel", true);
            var panel = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { (RectTransform)canvas.transform, pack, (Action)(() => notifications++),
                    (UnityEngine.Events.UnityAction)(() => closed = true) }, null);
            Canvas.ForceUpdateCanvases();
            type.GetMethod("Open", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel, null);
            var caster = canvas.GetComponentInChildren<GraphicRaycaster>();
            foreach (var t in canvas.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;

            void Shot(string name)
            {
                Canvas.ForceUpdateCanvases();

                var previous = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                try
                {
                    image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    image.Apply();
                    File.WriteAllBytes(Path.Combine(Path.GetTempPath(), name + ".png"), image.EncodeToPNG());
                }
                finally
                {
                    Object.DestroyImmediate(image);
                    RenderTexture.active = previous;
                }
            }

            void Tap(string name, float offset = 0)
            {
                Canvas.ForceUpdateCanvases();
                var button = Array.Find(canvas.GetComponentsInChildren<Button>(), b => b.name == name);
                Check(button != null, "Button missing " + name);
                var pos = RectTransformUtility.WorldToScreenPoint(camera, button.transform.position);
                pos.x += offset;
                var pointer = new PointerEventData(EventSystem.current) { position = pos,
                    button = PointerEventData.InputButton.Left, pointerId = 1 };
                var hits = new List<RaycastResult>();
                caster.Raycast(pointer, hits);
                Check(hits.Count > 0 && hits[0].gameObject == button.gameObject,
                    $"Blocked {name} at {pos} by {(hits.Count == 0 ? "nothing" : hits[0].gameObject.name)}");
                var go = hits[0].gameObject;
                ExecuteEvents.Execute(go, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(go, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(go, pointer, ExecuteEvents.pointerClickHandler);
            }
            yield return null;
            yield return null;
            Shot("Wilds-Cordel");
            Tap("Vaciar");
            Tap("Añadir Leaf"); Tap("Añadir Leaf"); Tap("Quitar Leaf"); Tap("Añadir Leaf");
            Tap("Añadir Leaf"); Tap("Añadir Leaf");
            Tap("Fabricar");
            Check(pack[Leaf] == 7 && pack[Cord] == 1 && notifications == 1, "Cord");
            Tap("stone-axe", -170);
            yield return null;
            Shot("Wilds-Lona");
            Tap("Fabricar"); Tap("Fabricar");
            Check(pack[StoneAxe] == 1 && pack[Stick] == 7 && pack[Stone] == 4 && pack[Cord] == 0 &&
                notifications == 2, "Axe / duplicate");
            yield return null;
            Shot("Wilds-Fabricado");
            Tap("spear"); Tap("Fabricar"); Tap("spear"); Tap("Fabricar");
            Check(pack[Spear] == 1 && pack[Stick] == 5 && notifications == 3, "Spear / limit");
            Tap("reinforced-handle"); Tap("Fabricar");
            Check(pack[StoneAxe] == 1 && pack[Sap] == 1 && notifications == 3, "Missing cord");
            Tap("plant-cord"); Tap("Fabricar"); Tap("reinforced-handle"); Tap("Fabricar");
            Check(pack[ReinforcedAxe] == 1 && pack[StoneAxe] == 0 && pack[Leaf] == 3 &&
                pack[Sap] == 0 && pack[Cord] == 0 && notifications == 5, "Handle");
            Tap("Cerrar");
            Check(closed, "Close");
            Debug.Log("PASS CraftingPanelProbe");
        }
        finally
        {
            Object.DestroyImmediate(host);
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
