using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds
{
    // Once per island load, independent of who hosts. Sites are baked on dry land.
    internal static class PatrolMarkers
    {
        static readonly string[] names = { "SkullStake", "ChiefStaff", "SkullStaffVariant" };

        internal static void Plant(Transform parent, WildlifeSites sites, CannibalGround ground, Vector3 start)
        {
            if (sites == null) return;
            var placed = new Vector3[6];
            var hits = new Collider[8];
            int count = 0;
            for (int side = 0; side < 2; side++)
            {
                int onTile = 0;
                foreach (var center in sites.positions)
                {
                    if ((center.x < 0 ? 1 : 0) != side) continue;
                    if (onTile == names.Length) break;
                    for (int j = 0; j < 12; j++)
                    {
                        float yaw = (j * 137 + count * 41) % 360;
                        var p = center + CannibalGround.Dir(yaw) * (8 + j);
                        if (CannibalGround.Flat(p - start).sqrMagnitude < 150 * 150 ||
                            !ground.Snap(ref p) || ground.Trunk(p, 1.7f, out _) ||
                            !ground.Open(p, yaw + 90, 4) || !ground.Open(p, yaw - 90, 4)) continue;
                        bool blocked = false;
                        for (int i = 0; i < count; i++)
                            if (CannibalGround.Flat(p - placed[i]).sqrMagnitude < 95 * 95) blocked = true;
                        if (blocked) continue;
                        int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * .4f, p + Vector3.up * 1.7f,
                            .32f, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        for (int i = 0; i < n; i++) if (!(hits[i] is TerrainCollider)) blocked = true;
                        if (blocked) continue;
                        var model = Resources.Load<GameObject>("Equipment/" + names[onTile++]);
                        var marker = Object.Instantiate(model, parent, false);
                        marker.name = model.name;
                        marker.transform.position = p;
                        marker.transform.rotation = Quaternion.Euler(0, yaw + 180, 0) * marker.transform.rotation;
                        var r = marker.GetComponentInChildren<MeshRenderer>();
                        marker.transform.position += Vector3.up * (p.y - r.bounds.min.y - .12f);
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.lightProbeUsage = LightProbeUsage.Off;
                        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        var group = marker.AddComponent<LODGroup>();
                        group.SetLODs(new[] { new LOD(.025f, new Renderer[] { r }) });
                        group.RecalculateBounds();
                        placed[count++] = p;
                        break;
                    }
                }
            }
        }
    }
}
