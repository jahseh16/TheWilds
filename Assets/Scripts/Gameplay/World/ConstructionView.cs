using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wilds.Gameplay
{
    // One instance moves from preview to worksite to finished structure.
    internal sealed class ConstructionView
    {
        public readonly BuildDef Definition;
        public readonly GameObject Root;
        public BuildSiteState Site;
        readonly Renderer[] parts;
        readonly Material[][] originals, ghosts;
        readonly ShadowCastingMode[] shadows;
        readonly Collider[] colliders;
        readonly CampfireVisual visual;
        readonly GameObject[] legacyEffects;
        Material lastGhost;
        int revealed;

        public Vector3 FirePosition => visual != null ? visual.FirePoint.position :
            Root.transform.position + Vector3.up * 0.55f;

        public ConstructionView(BuildDef definition, Transform inactiveParent)
        {
            Definition = definition;
            Root = Object.Instantiate(definition.prefab, inactiveParent);
            Root.SetActive(false);
            Root.transform.SetParent(null, false);
            if (definition.IsFire)
            {
                if (Root.TryGetComponent<CampfireVisual>(out var connector) && connector.HasPoint)
                {
                    visual = connector;
                    visual.Initialize();
                }
                else
                {
                    // Compatibility only for the original scene prefab.
                    var tr = Root.transform;
                    legacyEffects = new[] { tr.Find("FireLight")?.gameObject,
                        tr.Find("Sphere")?.gameObject, tr.Find("Core")?.gameObject };
                    SetLit(false);
                }
            }
            colliders = Root.GetComponentsInChildren<Collider>(true);
            foreach (var col in colliders) col.enabled = false;

            // Exclude the entire effects hierarchy from the blueprint, including particles.
            var solids = new List<Renderer>();
            foreach (var renderer in Root.GetComponentsInChildren<Renderer>(true))
            {
                if (visual != null && renderer.transform.IsChildOf(visual.FirePoint)) continue;
                if (legacyEffects != null && System.Array.IndexOf(legacyEffects, renderer.gameObject) >= 0) continue;
                solids.Add(renderer);
            }
            parts = solids.ToArray();
            originals = new Material[parts.Length][];
            ghosts = new Material[parts.Length][];
            shadows = new ShadowCastingMode[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                originals[i] = parts[i].sharedMaterials;
                ghosts[i] = new Material[originals[i].Length];
                shadows[i] = parts[i].shadowCastingMode;
            }
        }

        public void Preview(Material ghost)
        {
            if (lastGhost == ghost) return;
            lastGhost = ghost;
            revealed = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                var materials = ghosts[i];
                for (int slot = 0; slot < materials.Length; slot++) materials[slot] = ghost;
                parts[i].sharedMaterials = materials;
                parts[i].shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        public void ShowProgress()
        {
            lastGhost = null;
            bool done = Site.Status == BuildStatus.Completed;
            int total = Site.Plan.Cost.Total;
            int visible = parts.Length * (total - Site.UnitsRemaining) / total;
            // Hierarchy order defines the build stages, regardless of mesh shape.
            while (revealed < visible)
            {
                parts[revealed].sharedMaterials = originals[revealed];
                parts[revealed].shadowCastingMode = shadows[revealed];
                revealed++;
            }
            if (done) foreach (var col in colliders) col.enabled = true;
        }

        public void SetLit(bool lit)
        {
            if (visual != null) visual.SetLit(lit);
            else foreach (var effect in legacyEffects) if (effect != null) effect.SetActive(lit);
        }
    }
}
