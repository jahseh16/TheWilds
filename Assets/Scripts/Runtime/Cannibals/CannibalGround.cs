using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Where a cannibal can walk: the same idea as WildlifeField for the animals. Trees only have colliders close to the survivor,
    /// so a NavMesh would not see them: trunks come from the tree index; rivers, sea and cliffs from the ground. What the players
    /// build, rocks and logs do have colliders everywhere and are felt with a sphere cast.
    /// </summary>
    public class CannibalGround
    {
        struct Tile { public Terrain terrain; public TerrainData data; public Vector3 pos, size; }
        const float MinHeight = 0.9f, MaxSlope = 38f, Body = 0.34f;

        readonly Tile[] tiles;
        readonly WildlifeSites sites; readonly TreeField trees;
        readonly RaycastHit[] hits = new RaycastHit[8];
        readonly float cosSlope = Mathf.Cos(MaxSlope * Mathf.Deg2Rad);

        public CannibalGround(WildlifeSites sites, TreeField trees)
        {
            this.sites = sites; this.trees = trees;
            var all = Terrain.activeTerrains; tiles = new Tile[all.Length];
            for (int i = 0; i < all.Length; i++) tiles[i] = new Tile { terrain = all[i], data = all[i].terrainData, pos = all[i].transform.position, size = all[i].terrainData.size };
        }

        bool At(Vector3 p, out Tile tile)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                var t = tiles[i];
                if (p.x < t.pos.x || p.x > t.pos.x + t.size.x || p.z < t.pos.z || p.z > t.pos.z + t.size.z) continue;
                tile = t; return true;
            }
            tile = default; return false;
        }

        /// <summary>Puts p on the ground; false where nobody walks: sea, river, pool, steep rock, outside the islands.</summary>
        public bool Snap(ref Vector3 p)
        {
            if (!At(p, out var t)) return false;
            float h = t.terrain.SampleHeight(p) + t.pos.y;
            if (h < MinHeight || (sites != null && sites.Wet(p))) return false;
            if (t.data.GetInterpolatedNormal((p.x - t.pos.x) / t.size.x, (p.z - t.pos.z) / t.size.z).y < cosSlope) return false;
            p.y = h; return true;
        }

        public bool Trunk(Vector3 p, float radius, out Vector3 trunk) { trunk = default; return trees != null && trees.NearestTrunk(p, radius, out trunk); }

        /// <summary>Nothing in the way from p, this far in this direction.</summary>
        public bool Open(Vector3 p, float heading, float look)
        {
            var dir = Dir(heading); var half = p + dir * (look * 0.5f); var ahead = p + dir * look;
            if (!Snap(ref half) || !Snap(ref ahead)) return false;
            // a trunk already beside it does not count: only the ones it would walk into
            if (Trunk(half, 0.7f, out var a) && Vector3.Dot(Flat(a - p), dir) > 0.2f) return false;
            if (Trunk(ahead, 0.7f, out var b) && Vector3.Dot(Flat(b - p), dir) > 0.2f) return false;
            int n = Physics.SphereCastNonAlloc(p + Vector3.up * 0.95f, Body, dir, hits, look, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (hits[i].distance > 0f && !(hits[i].collider is TerrainCollider) && !(hits[i].collider is CharacterController)) return false;
            return true;
        }

        /// <summary>How much of the straight way from a to b can be walked, 0..1.</summary>
        public float Way(Vector3 a, Vector3 b)
        {
            int free = 0; const int n = 12;
            for (int i = 1; i <= n; i++) { var p = Vector3.Lerp(a, b, i / (float)n); if (Snap(ref p)) free++; }
            return free / (float)n;
        }

        /// <summary>No hill between two heads.</summary>
        public bool Sees(Vector3 a, Vector3 b)
        {
            float d = Vector3.Distance(a, b); int n = Mathf.Clamp((int)(d / 5f), 2, 14);
            for (int i = 1; i < n; i++)
            {
                var p = Vector3.Lerp(a, b, i / (float)n);
                if (At(p, out var t) && t.terrain.SampleHeight(p) + t.pos.y > p.y) return false;
            }
            return true;
        }

        /// <summary>No tree close to the line between two places: these firs have branches down to the ground.</summary>
        public bool Unhidden(Vector3 a, Vector3 b)
        {
            float d = Flat(b - a).magnitude;
            for (float s = 2f; s < d - 3f; s += 2.2f) if (Trunk(Vector3.Lerp(a, b, s / d), 1.7f, out _)) return false;
            return true;
        }

        public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        public static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        public static Vector3 Dir(float deg) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad), 0f, Mathf.Cos(deg * Mathf.Deg2Rad));
    }
}
