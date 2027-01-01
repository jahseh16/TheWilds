var es = UnityEngine.EventSystems.EventSystem.current;
System.Action<string> tap = name => {
    Canvas.ForceUpdateCanvases();
    var button = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None).First(b => b.name == name);
    var pointer = new UnityEngine.EventSystems.PointerEventData(es) { position = button.transform.position };
    var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
    es.RaycastAll(pointer, hits);
    if (!button.interactable || hits.Count==0 || hits[0].gameObject != button.gameObject) throw new System.Exception("Blocked "+name);
    UnityEngine.EventSystems.ExecuteEvents.Execute(button.gameObject, pointer, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
};
var host = GameObject.Find("Gear test");
var input = host.GetComponent<Wilds.InputBridge>();
var pack = host.GetComponent<Wilds.Inventory>().State;
