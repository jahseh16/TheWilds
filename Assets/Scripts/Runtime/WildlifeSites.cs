using UnityEngine;

namespace Wilds
{
    public enum SiteKind : byte { DeerHerd, Hunters, Rabbit }

    /// <summary>
    /// Where the animals of both islands live, and where there is fresh water, baked by Wilds -> Fauna, sonido y peces
    /// (LifeSetup): fixed territories checked against the ground, the trees and the water, plus one bit per metre that says
    /// "a river, stream, pool or lake covers this". Read only at runtime.
    /// </summary>
    [PreferBinarySerialization]
    public class WildlifeSites : ScriptableObject
    {
        public Vector3[] positions = new Vector3[0];
        public SiteKind[] kinds = new SiteKind[0];

        [Header("Fresh water map")]
        public Vector2 origin;                      // world x, z of cell (0, 0)
        public float cell = 1f;
        public int width, height;
        public byte[] bits = new byte[0];

        /// <summary>True where a river, stream, pool or lake covers the ground (not the sea).</summary>
        public bool Wet(Vector3 p)
        {
            int x = Mathf.FloorToInt((p.x - origin.x) / cell), z = Mathf.FloorToInt((p.z - origin.y) / cell);
            if (x < 0 || z < 0 || x >= width || z >= height) return false;
            int i = z * width + x;
            return (bits[i >> 3] & (1 << (i & 7))) != 0;
        }
    }
}
