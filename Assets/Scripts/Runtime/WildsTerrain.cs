using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Which Terrain to ask. With a second tile in the scene (Island_Extension) Terrain.activeTerrain is documented only
    /// as "the main terrain", with no guaranteed order, so the code that needs the island, or the tile under a point,
    /// goes through here instead.
    /// </summary>
    public static class WildsTerrain
    {
        const string IslandName = "Island";
        static readonly List<Terrain> tiles = new List<Terrain>(4);

        /// <summary>The island tile ("Island"); any other scene (one terrain only) falls back to Terrain.activeTerrain.</summary>
        public static Terrain Main
        {
            get
            {
                Terrain.GetActiveTerrains(tiles);
                for (int i = 0; i < tiles.Count; i++)
                    if (tiles[i].name == IslandName) return tiles[i];
                return Terrain.activeTerrain;
            }
        }

        /// <summary>The tile whose footprint holds this point (x, z); outside every tile, the island.</summary>
        public static Terrain At(Vector3 p)
        {
            Terrain.GetActiveTerrains(tiles);
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                if (t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return t;
            }
            return Main;
        }
    }
}
