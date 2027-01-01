if (!Application.isPlaying) throw new System.InvalidOperationException("Play Mode required");
var actor = GameObject.Find("TorchReviewLeader"); var b = actor.GetComponent<Wilds.Cannibal>();
var t = actor.GetComponentsInChildren<Transform>(true).First(x => x.name == "Torch");
var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cannibals/Cannibal_Leader.prefab");
var output = new System.Text.StringBuilder();
foreach (bool remote in new[] {false,true})
{
    b.Appear(actor.transform.position,180,2,true,remote);
    if (!t.gameObject.activeInHierarchy || t.GetComponentsInChildren<ParticleSystem>().Length != 2) throw new System.Exception("Night fire missing");
    b.SetNight(false);
    if (t.gameObject.activeInHierarchy || t.GetComponentsInChildren<Light>(true).Any(x=>x.isActiveAndEnabled)) throw new System.Exception("Day fire active");
    b.SetNight(true);
    if (!t.gameObject.activeInHierarchy) throw new System.Exception("Relight failed");
    output.AppendLine((remote?"Remote body":"Solo/host body")+" day/night PASS");
}
actor.GetComponent<Wilds.CannibalTorch>().Settle();
var light = t.GetComponentInChildren<Light>();
var anchor = t.Find("LightAnchor");
if(anchor!=null && Vector3.Distance(light.transform.position,anchor.position+actor.transform.forward*.4f)>.001f) throw new System.Exception("Light outside anchor");
foreach (var ps in t.GetComponentsInChildren<ParticleSystem>()) output.AppendLine(ps.name+" max="+ps.main.maxParticles+" rate="+ps.emission.rateOverTime.constant+" material="+ps.GetComponent<ParticleSystemRenderer>().sharedMaterial.name);
output.AppendLine("Light range="+light.range+" shadows="+light.shadows+" flicker="+light.GetComponent<Wilds.FireFlicker>().portable);
return output.ToString();
