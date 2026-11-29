using System;
using UnityEngine;

namespace Wilds
{
    [Serializable]
    public class BuildDef
    {
        public string label;
        public GameObject prefab;
        public int logs;
        public int stones;
        public Vector3 halfExtents = new Vector3(0.6f, 0.3f, 0.6f);
        public float grid;          // >0 snaps position to this grid and yaw to 90 degrees
    }

    /// <summary>Placement with a green/red ghost preview; confirm spends the cost and spawns the real prefab.</summary>
    public class BuildSystem : MonoBehaviour
    {
        public BuildDef[] defs;
        public Transform player;
        public CameraRig rig;
        public Inventory inventory;
        public Material ghostOk, ghostBad;
        public float placeDistance = 4f;

        public bool Previewing { get; private set; }
        public event Action<BuildDef> Placed;
        public event Action<string> Message;
        public event Action<bool> PreviewChanged;

        BuildDef cur;
        GameObject ghost;
        Renderer[] ghostRenderers;
        bool valid;
        bool lastShownValid;
        Vector3 pos;
        Quaternion rot;

        public void BeginPreview(int index)
        {
            EndPreview();
            cur = defs[index];
            ghost = Instantiate(cur.prefab);
            foreach (var c in ghost.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (var l in ghost.GetComponentsInChildren<Light>()) Destroy(l);
            foreach (var p in ghost.GetComponentsInChildren<ParticleSystem>()) Destroy(p);
            ghostRenderers = ghost.GetComponentsInChildren<Renderer>();
            lastShownValid = !true;
            Previewing = true;
            PreviewChanged?.Invoke(true);
            UpdateGhost();
        }

        public void EndPreview()
        {
            if (ghost != null) Destroy(ghost);
            ghost = null;
            if (Previewing) { Previewing = false; PreviewChanged?.Invoke(false); }
        }

        public void Confirm()
        {
            if (!Previewing) return;
            if (!valid)
            {
                Message?.Invoke(inventory.Has(cur.logs, cur.stones) ? "No se puede construir aquí" : "Faltan materiales");
                return;
            }
            inventory.Spend(cur.logs, cur.stones);
            Instantiate(cur.prefab, pos, rot);
            var def = cur;
            EndPreview();
            Placed?.Invoke(def);
        }

        void Update() { if (Previewing) UpdateGhost(); }

        void UpdateGhost()
        {
            Vector3 p = player.position + Quaternion.Euler(0, rig.Yaw, 0) * Vector3.forward * placeDistance;
            float yaw = rig.Yaw;
            if (cur.grid > 0f)
            {
                p.x = Mathf.Round(p.x / cur.grid) * cur.grid;
                p.z = Mathf.Round(p.z / cur.grid) * cur.grid;
                yaw = Mathf.Round(yaw / 90f) * 90f;
            }
            float h = 0f; Vector3 normal = Vector3.up;
            var ter = Terrain.activeTerrain;
            if (ter != null)
            {
                Vector3 lp = p - ter.transform.position;
                var size = ter.terrainData.size;
                h = ter.SampleHeight(p) + ter.transform.position.y;
                normal = ter.terrainData.GetInterpolatedNormal(Mathf.Clamp01(lp.x / size.x), Mathf.Clamp01(lp.z / size.z));
            }
            pos = new Vector3(p.x, h, p.z);
            rot = Quaternion.Euler(0, yaw, 0);

            bool free = !Physics.CheckBox(pos + Vector3.up * (cur.halfExtents.y + 0.25f), cur.halfExtents, rot, ~0, QueryTriggerInteraction.Ignore);
            valid = free && normal.y > 0.93f && inventory.Has(cur.logs, cur.stones);

            ghost.transform.SetPositionAndRotation(pos, rot);
            if (valid != lastShownValid)
            {
                lastShownValid = valid;
                var m = valid ? ghostOk : ghostBad;
                foreach (var r in ghostRenderers)
                {
                    var arr = r.sharedMaterials;
                    for (int i = 0; i < arr.Length; i++) arr[i] = m;
                    r.sharedMaterials = arr;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }
    }
}
