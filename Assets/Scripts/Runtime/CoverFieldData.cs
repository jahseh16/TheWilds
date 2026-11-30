using UnityEngine;

namespace Wilds
{
    /// <summary>Every ground-cover instance of the island (grass, ferns, flowers, bushes), baked by the editor builder.</summary>
    public class CoverFieldData : ScriptableObject
    {
        public Vector3[] positions = new Vector3[0];
        public float[] yaw = new float[0];
        public float[] scale = new float[0];
        public byte[] kind = new byte[0];
        public Quaternion[] rotation = new Quaternion[0];   // optional full rotation (leaf litter lies on the slope); empty = yaw only
    }
}
