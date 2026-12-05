using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// A practice target of the shooting range. Every device has the same targets in the scene with the same Id, so a
    /// hit confirmed by the server (PlayerShooter) is shown everywhere: a red flash, the damage taken, and after 100
    /// points it falls back and stands up again 3 s later.
    /// </summary>
    public class ShootingTarget : MonoBehaviour
    {
        public int Id;
        [SerializeField] Transform pivot;
        [SerializeField] Renderer[] flashRenderers;
        [SerializeField] TextMesh label;

        static readonly Dictionary<int, ShootingTarget> Registry = new Dictionary<int, ShootingTarget>();
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock mpb;
        int taken;
        float flash, down;

        public static ShootingTarget Get(int id) => Registry.TryGetValue(id, out var t) && t != null ? t : null;

        void OnEnable() { Registry[Id] = this; }
        void OnDisable() { if (Registry.TryGetValue(Id, out var t) && t == this) Registry.Remove(Id); }

        public void Hit(int damage)
        {
            if (down > 0f) return;
            taken += damage;
            flash = 0.15f;
            SetTint(new Color(1f, 0.15f, 0.1f));
            if (taken >= 100) { down = 3f; taken = 0; }
            if (label != null) label.text = down > 0f ? "¡Derribada!" : taken + " / 100";
            enabled = true;
        }

        void SetTint(Color c)
        {
            if (flashRenderers == null) return;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in flashRenderers)
            {
                if (r == null) continue;
                if (c.a <= 0f) r.SetPropertyBlock(null);
                else { mpb.SetColor(BaseColor, c); r.SetPropertyBlock(mpb); }
            }
        }

        void Update()
        {
            if (flash > 0f) { flash -= Time.deltaTime; if (flash <= 0f) SetTint(Color.clear); }
            if (pivot != null)
            {
                float goal = down > 0f ? -80f : 0f;
                var r = Quaternion.Euler(goal, 0f, 0f);
                pivot.localRotation = Quaternion.RotateTowards(pivot.localRotation, r, Time.deltaTime * (down > 0f ? 400f : 120f));
            }
            if (down > 0f)
            {
                down -= Time.deltaTime;
                if (down <= 0f && label != null) label.text = "0 / 100";
            }
        }
    }
}
