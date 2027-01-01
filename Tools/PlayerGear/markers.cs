if (!Application.isPlaying || GameObject.Find("ReviewCamera") == null) throw new System.InvalidOperationException("Review scene only");
var world = new GameObject("Test islands");
foreach (var tile in new[]{"Island","IslandExtension"}) {
    var t = Terrain.CreateTerrainGameObject(AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/Art/Generated/"+tile+"Terrain.asset"));
    t.transform.SetParent(world.transform);
    t.transform.position = new Vector3(tile=="Island"?0:-700,-10,0);
    t.GetComponent<Terrain>().drawHeightmap=false;
}
var field = new GameObject("Trees"); field.SetActive(false); field.transform.SetParent(world.transform);
var trees = field.AddComponent<Wilds.TreeField>(); trees.enabled=false; trees.farImpostors=false;
trees.data = AssetDatabase.LoadAssetAtPath<Wilds.TreeFieldData>("Assets/Art/Generated/TreeField.asset");
trees.kinds = Enumerable.Range(0,trees.data.kind.Max()+1).Select(i=>new Wilds.TreeField.Kind()).ToArray();
field.SetActive(true);
var sites = AssetDatabase.LoadAssetAtPath<Wilds.WildlifeSites>("Assets/Art/Generated/WildlifeSites.asset");
var ground = new Wilds.CannibalGround(sites,trees);
var root = new GameObject("Markers"); root.transform.SetParent(world.transform);
var type = typeof(Wilds.CannibalDirector).Assembly.GetType("Wilds.PatrolMarkers");
type.GetMethod("Plant",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{root.transform,sites,ground,new Vector3(367,15,190)});
return string.Join("\n",root.GetComponentsInChildren<MeshRenderer>().Select(r=>r.name+" "+r.bounds.center+" size "+r.bounds.size+" "+r.sharedMaterial.name));
