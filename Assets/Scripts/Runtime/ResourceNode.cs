using System.Collections;
using UnityEngine;

namespace Wilds
{
    /// <summary>A tree (drops logs) or rock (drops stones). Takes hits, then spawns pickups on the ground.</summary>
    public class ResourceNode : MonoBehaviour
    {
        public ItemType drop = ItemType.Log;
        public int hitsToBreak = 4;
        public int dropCount = 3;
        public GameObject dropPrefab;
        int hp;
        bool dying;
        Vector3 baseScale;

        void OnEnable()
        {
            hp = hitsToBreak; dying = false; baseScale = transform.localScale;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = true;
        }

        public void Hit()
        {
            if (dying) return;
            hp--;
            StopAllCoroutines();
            StartCoroutine(hp <= 0 ? Break() : Shake());
        }

        IEnumerator Shake()
        {
            for (float t = 0; t < 0.18f; t += Time.deltaTime)
            {
                float k = 1f + 0.06f * Mathf.Sin(t * 70f);
                transform.localScale = new Vector3(baseScale.x * k, baseScale.y, baseScale.z * k);
                yield return null;
            }
            transform.localScale = baseScale;
        }

        IEnumerator Break()
        {
            dying = true;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            for (int i = 0; i < dropCount; i++)
            {
                Vector2 o = Random.insideUnitCircle * 1.4f;
                Vector3 p = transform.position + new Vector3(o.x, 0, o.y);
                var ter = Terrain.activeTerrain;
                if (ter != null) p.y = ter.SampleHeight(p) + ter.transform.position.y + 0.15f;
                Instantiate(dropPrefab, p, Quaternion.Euler(0, Random.Range(0, 360f), 0));
            }
            for (float t = 0; t < 0.25f; t += Time.deltaTime)
            {
                transform.localScale = Vector3.Lerp(baseScale, Vector3.zero, t / 0.25f);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
