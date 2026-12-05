using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The nickname floating over another player's head: one TextMesh with the built-in font (one draw call, no Canvas),
    /// turned to face the camera, hidden beyond `maxDistance`. No shadows, no lighting.
    /// </summary>
    public class NamePlate : MonoBehaviour
    {
        [SerializeField] float maxDistance = 45f;
        TextMesh text;
        MeshRenderer mr;
        Transform cam;

        public static NamePlate Create(Transform owner, float height)
        {
            var go = new GameObject("NamePlate");
            go.transform.SetParent(owner, false);
            go.transform.localPosition = Vector3.up * height;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var t = go.AddComponent<TextMesh>();
            t.font = font; t.fontSize = 48; t.characterSize = 0.045f;
            t.anchor = TextAnchor.LowerCenter; t.alignment = TextAlignment.Center;
            t.color = new Color(1f, 1f, 1f, 0.92f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = font.material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var p = go.AddComponent<NamePlate>();
            p.text = t; p.mr = r;
            return p;
        }

        public void SetText(string s) { if (text != null) text.text = s; }

        void LateUpdate()
        {
            if (cam == null) { var c = Camera.main; if (c == null) return; cam = c.transform; }
            Vector3 to = transform.position - cam.position;
            bool show = to.sqrMagnitude < maxDistance * maxDistance;
            if (mr.enabled != show) mr.enabled = show;
            if (show) transform.rotation = Quaternion.LookRotation(to, Vector3.up);   // faces the viewer, reads left to right
        }
    }
}
