using UnityEngine;

namespace Wilds
{
    /// <summary>All tree placements of the island, baked by the editor builder.</summary>
    public class TreeFieldData : ScriptableObject
    {
        public Vector3[] positions = new Vector3[0];
        public float[] yaw = new float[0];
        public float[] scale = new float[0];
        public byte[] kind = new byte[0];
    }

}
