using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Something that can be hit for resources. For a tree of the TreeField (field set, treeIndex >= 0) this is only the
    /// invisible hit object of one static tree: the hit is passed to TreeField.HitTree, which keeps that tree's health (created
    /// on the first hit), throws bark chips and, at 0, swaps the tree for a stump and cut logs. Nothing moves, stretches or
    /// wobbles. Any other node breaks in place after hitsToBreak hits and drops its items.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        public ItemType drop = ItemType.Log;
        public int hitsToBreak = 4;
        public int dropCount = 3;
        public GameObject dropPrefab;
        [System.NonSerialized] public TreeField field;
        [System.NonSerialized] public int treeIndex = -1;
        int hits;

        public void Hit(Vector3 from)
        {
            if (field != null && treeIndex >= 0) { field.HitTree(treeIndex, this, from); return; }
            if (++hits < hitsToBreak) return;
            for (int i = 0; i < dropCount && dropPrefab != null; i++)
            {
                Vector2 o = Random.insideUnitCircle * 1.4f;
                Vector3 p = transform.position + new Vector3(o.x, 0, o.y);
                var ter = Terrain.activeTerrain;
                if (ter != null) p.y = ter.SampleHeight(p) + ter.transform.position.y + 0.15f;
                Instantiate(dropPrefab, p, Quaternion.Euler(0, Random.Range(0, 360f), 0));
            }
            Destroy(gameObject);
        }
    }
}
