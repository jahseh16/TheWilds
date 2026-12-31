using System;
using System.Collections.Generic;
using UnityEngine;
using Wilds.Gameplay;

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
        public float grid;

        [NonSerialized] Blueprint plan;
        public Blueprint Plan
        {
            get => plan ?? (label == "Fogata" ? StarterRules.Campfire : StarterRules.Foundation);
            internal set => plan = value;
        }
        public bool IsFire => StarterRules.InitialFuel(Plan) > 0;
        public string Cost => IsFire
            ? $"{Plan.Cost[ItemId.Stick]} palos · {Plan.Cost[ItemId.Leaf]} hojas" +
                (Plan.Cost[ItemId.Stone] > 0 ? $" · {Plan.Cost[ItemId.Stone]} piedras" : "")
            : $"{Plan.Cost[ItemId.Log]} troncos";
    }

    public class BuildSystem : MonoBehaviour
    {
        public BuildDef[] defs;
        [SerializeField] CampfireVisual basicFirePrefab = null;
        [SerializeField] CampfireVisual brazierPrefab = null;
        BuildDef[] menu;
        // TouchUI constructs its menu in Awake, possibly before our own Awake.
        public BuildDef[] Menu => menu ??= CreateMenu();

        BuildDef[] CreateMenu()
        {
            var entries = new List<BuildDef>(defs.Length + 1);
            foreach (var def in defs)
            {
                if (def.Plan == StarterRules.Campfire)
                {
                    entries.Add(FireEntry(def, basicFirePrefab, "Fogata básica", StarterRules.Campfire));
                    entries.Add(FireEntry(def, brazierPrefab, "Brasero", StarterRules.FirePit));
                }
                else entries.Add(def);
            }
            return entries.ToArray();
        }

        static BuildDef FireEntry(BuildDef source, CampfireVisual visual, string name, Blueprint plan)
        {
            if (visual != null && !visual.HasPoint)
                Debug.LogWarning(name + " requiere un punto de fuego hijo. Se usará el prefab temporal.", visual);
            return new BuildDef
            {
                label = name, Plan = plan, halfExtents = source.halfExtents,
                prefab = visual != null && visual.HasPoint ? visual.gameObject : source.prefab
            };
        }

        public Transform player;
        public CameraRig rig;
        public Inventory inventory;
        public Material ghostOk, ghostBad;
        public float placeDistance = 4f;

        public bool Previewing => preview != null;
        public event Action<BuildDef> Placed;
        public event Action Ignited;
        public event Action<string> Message;
        public event Action<bool> PreviewChanged;
        public BuildSiteState Focus => focus?.Site;
        internal ForageField ResourcesNearby { get; private set; }

        readonly BuildService world = new BuildService();
        readonly List<ConstructionView> sites = new List<ConstructionView>();
        readonly List<ConstructionView> pool = new List<ConstructionView>();
        readonly Collider[] blockers = new Collider[32];
        GroundProbe ground;
        Transform inactive;
        ConstructionView preview, focus;
        long[] footprint;
        float rotationOffset, nextFocus;
        PlacementResult placement;

        void Start()
        {
            ground = new GroundProbe();
            ResourcesNearby = new ForageField(ground, this);
            inactive = new GameObject("Construction staging").transform;
            inactive.SetParent(transform, false);
            inactive.gameObject.SetActive(false);
        }

        public void BeginPreview(int index)
        {
            if (player == null || rig == null || ground == null) return;
            EndPreview();
            var def = Menu[index];
            for (int i = 0; i < pool.Count; i++)
                if (pool[i].Definition == def)
                {
                    preview = pool[i];
                    pool.RemoveAt(i);
                    break;
                }
            preview ??= new ConstructionView(def, inactive);
            int width = Mathf.CeilToInt(def.halfExtents.x * 4f);
            footprint = new long[width * width];
            rotationOffset = 0;
            focus = null;
            UpdateGhost();
            preview.Root.SetActive(true);
            PreviewChanged?.Invoke(true);
        }

        void Recycle(ConstructionView view)
        {
            view.Root.SetActive(false);
            view.Site = null;
            pool.Add(view);
        }

        public void EndPreview()
        {
            if (preview == null) return;
            Recycle(preview);
            preview = null;
            PreviewChanged?.Invoke(false);
        }

        public void Rotate()
        {
            if (preview == null) return;
            rotationOffset += preview.Definition.grid > 0 ? 90 : 15;
            UpdateGhost();
        }

        public void Confirm()
        {
            if (preview == null || player == null) return;
            var sample = UpdateGhost();
            if (world.TryMark(preview.Definition.Plan, sample, footprint, out var site) != PlacementResult.Valid)
            {
                Message?.Invoke(placement == PlacementResult.Water ? "Busca terreno seco" :
                    placement == PlacementResult.Reserved ? "Ya hay una obra aquí" :
                    placement == PlacementResult.Slope || placement == PlacementResult.Height ? "Busca un suelo más plano" :
                    "Busca espacio libre a 2–4 m");
                return;
            }
            preview.Site = site;
            sites.Add(preview);
            preview = null;
            PreviewChanged?.Invoke(false);
            Message?.Invoke("Plano marcado");
            RefreshFocus();
        }

        void LateUpdate()
        {
            float elapsed = Time.deltaTime;
            foreach (var view in sites)
                if (view.Site.Burn(elapsed)) view.SetLit(false);
            if (player == null) return;
            ResourcesNearby.Draw(player.position);
            if (preview != null) UpdateGhost();
            else if (Time.time >= nextFocus) RefreshFocus();
        }

        void RefreshFocus()
        {
            nextFocus = Time.time + 0.125f;
            focus = null;
            if (player == null || Previewing) return;
            float best = float.PositiveInfinity;
            var forward = Quaternion.Euler(0, rig.Yaw, 0) * Vector3.forward;
            foreach (var view in sites)
            {
                var p = view.Root.transform.position;
                var delta = p - player.position;
                if (delta.sqrMagnitude > 2.6f * 2.6f) continue;
                float score = delta.sqrMagnitude - 3f * Vector3.Dot(delta.normalized, forward);
                if (score >= best || !Visible(view)) continue;
                focus = view;
                best = score;
            }
        }

        bool Visible(ConstructionView view)
        {
            if (view.Site.Status != BuildStatus.Completed)
                return GroundProbe.Visible(player.position, view.Root.transform.position);
            // A prefab may put its flame anchor inside its own collider.
            return !Physics.Linecast(player.position + Vector3.up * 1.35f, view.FirePosition,
                out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider.transform.IsChildOf(view.Root.transform);
        }

        public bool Use(BuildSiteState target, long revision)
        {
            RefreshFocus();
            if (target == null || target != Focus) return false;
            var view = focus;
            var tr = view.Root.transform;
            float distance = Vector3.Distance(player.position, tr.position);
            if (target.Status == BuildStatus.Completed)
            {
                if (target.IsLit || target.FuelSeconds <= 0)
                {
                    if (target.TryFeed(revision, distance, true, inventory.State))
                        inventory.NotifyChanged();
                    else if (target.FuelSeconds >= target.FuelCapacity) Message?.Invoke("Combustible lleno");
                    else Message?.Invoke("Falta una hoja");
                    return false;
                }
                if (!target.TryIgnite(revision, distance, true)) return false;
                view.SetLit(true);
                Ignited?.Invoke();
                Message?.Invoke(target.Plan == StarterRules.FirePit ? "Brasero encendido" : "Fogata encendida");
                return false;
            }
            var pack = inventory.State;
            bool clear = target.UnitsRemaining > 1 || !Blocked(tr.position, tr.rotation, view.Definition.halfExtents);
            var result = world.TryContribute(target, revision, pack, target.NextMaterial(pack), distance, true, clear);
            if (result != BuildResult.Completed && result != BuildResult.Contributed)
            {
                if (result == BuildResult.Blocked) Message?.Invoke("Despeja el plano y da un paso atrás");
                if (result == BuildResult.MissingMaterial) Message?.Invoke("Faltan materiales para esta obra");
                return false;
            }
            view.ShowProgress();
            inventory.NotifyChanged();
            if (result == BuildResult.Contributed) return true;
            if (!view.Definition.IsFire) { sites.Remove(view); focus = null; }
            Placed?.Invoke(view.Definition);
            Message?.Invoke(view.Definition.IsFire ? "Listo para encender" : "Cimiento terminado");
            return false;
        }

        public void CancelSite(BuildSiteState target, long revision)
        {
            RefreshFocus();
            if (target == null || target != Focus) return;
            var p = focus.Root.transform.position;
            if (world.TryCancel(target, revision, inventory.State, Vector3.Distance(p, player.position),
                true, true, out var drops) != BuildResult.Cancelled) return;
            ResourcesNearby.Drop(p, drops);
            sites.Remove(focus);
            Recycle(focus);
            focus = null;
            inventory.NotifyChanged();
            Message?.Invoke(drops.Length == 0 ? "Plano retirado" : "Plano retirado · Hay materiales en el suelo");
        }

        bool Blocked(Vector3 p, Quaternion rotation, Vector3 extents)
        {
            int n = Physics.OverlapBoxNonAlloc(p + Vector3.up * (extents.y + 0.05f), extents,
                blockers, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == blockers.Length) return true;
            for (int i = 0; i < n; i++) if (!(blockers[i] is TerrainCollider)) return true;
            return false;
        }

        PlacementSample UpdateGhost()
        {
            var def = preview.Definition;
            Vector3 p = player.position + Quaternion.Euler(0, rig.Yaw, 0) * Vector3.forward * placeDistance;
            float yaw = rig.Yaw;
            if (def.grid > 0)
            {
                p.x = Mathf.Round(p.x / def.grid) * def.grid;
                p.z = Mathf.Round(p.z / def.grid) * def.grid;
                yaw = Mathf.Round(yaw / 90f) * 90f;
            }
            var rotation = Quaternion.Euler(0, yaw + rotationOffset, 0);
            bool supported = ground.Sample(ref p, out var normal, out bool wet);
            float low = p.y, high = p.y, minY = normal.y;
            for (int i = 0; i < 4; i++)
            {
                var corner = p + rotation * new Vector3((i & 1) == 0 ? -def.halfExtents.x : def.halfExtents.x,
                    0, (i & 2) == 0 ? -def.halfExtents.z : def.halfExtents.z);
                supported &= ground.Sample(ref corner, out var n, out bool water);
                wet |= water;
                minY = Mathf.Min(minY, n.y);
                low = Mathf.Min(low, corner.y);
                high = Mathf.Max(high, corner.y);
            }
            int width = Mathf.CeilToInt(def.halfExtents.x * 4f);
            int x0 = Mathf.RoundToInt(p.x * 2), z0 = Mathf.RoundToInt(p.z * 2);
            for (int x = 0; x < width; x++)
            for (int z = 0; z < width; z++)
                footprint[x * width + z] = ((long)(x0 + x - width / 2) << 32) | (uint)(z0 + z - width / 2);

            float range = new Vector2(p.x - player.position.x, p.z - player.position.z).magnitude;
            var sample = new PlacementSample(def.grid > 0 ? range : placeDistance, Mathf.Acos(Mathf.Clamp(minY, -1, 1)) * Mathf.Rad2Deg,
                high - low, supported, wet, Blocked(p, rotation, def.halfExtents), false);
            placement = world.CheckPlacement(def.Plan, sample, footprint);
            preview.Root.transform.SetPositionAndRotation(p, rotation);
            preview.Preview(placement == PlacementResult.Valid ? ghostOk : ghostBad);
            return sample;
        }
    }
}
