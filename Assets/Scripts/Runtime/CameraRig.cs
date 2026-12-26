using System;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// Player camera driven by InputBridge.LookDelta, with two views and a smooth switch between them:
    ///  - third person: orbits behind the player; a sphere cast against the terrain, trunks, logs and buildings pulls the
    ///    camera in at once when something is in the way and lets it ease back out (no popping through geometry); it never
    ///    goes below the terrain surface;
    ///  - first person: at eye height; the survivor's body is hidden from the camera but keeps casting its shadow.
    /// The choice is remembered (PlayerPrefs). Runs before TreeField/CoverField (their order is 1000), so they cull with the
    /// final camera of the frame.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public Transform target;
        public InputBridge input;
        public float distance = 5.5f;
        public float height = 1.6f;
        public float Yaw;
        public float Pitch = 22f;
        public float eyeHeight = 1.62f;          // survivor is ~1.75 m tall
        public float switchTime = 0.3f;          // seconds for the 1st <-> 3rd person move
        public float collisionRadius = 0.3f;
        public float lookDamping = 14f;          // 1/s: the view follows the finger quickly and settles smoothly (frame-rate independent)

        public bool FirstPerson { get; private set; }
        public event Action<bool> ViewChanged;

        const string Key = "wilds_view_first_person";
        float blend;                             // 0 = third person .. 1 = first person
        float camDist;
        Renderer[] body;
        UnityEngine.Rendering.ShadowCastingMode[] bodyShadows;
        bool bodyHidden;
        float targetYaw, targetPitch, appliedYaw = float.NaN, appliedPitch = float.NaN;

        void Start()
        {
            FirstPerson = PlayerPrefs.GetInt(Key, 0) == 1;
            blend = FirstPerson ? 1f : 0f;
            camDist = distance;
            if (target != null)
            {
                body = target.GetComponentsInChildren<Renderer>(true);
                bodyShadows = new UnityEngine.Rendering.ShadowCastingMode[body.Length];
                for (int i = 0; i < body.Length; i++) bodyShadows[i] = body[i].shadowCastingMode;
            }
            ShowBody(!FirstPerson);
        }

        public void Toggle() { SetFirstPerson(!FirstPerson); }

        public void SetFirstPerson(bool on)
        {
            if (on == FirstPerson) return;
            FirstPerson = on;
            PlayerPrefs.SetInt(Key, on ? 1 : 0); PlayerPrefs.Save();
            if (!on) Pitch = Mathf.Clamp(Pitch, -8f, 60f);
            ViewChanged?.Invoke(on);
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (input != null && input.ConsumeToggleView()) Toggle();
            Vector2 look = input != null ? input.LookDelta : Vector2.zero;
            // the finger moves a target view; the camera eases towards it with an exponential damping (1 - e^(-k dt), the
            // same result at 20 or 60 FPS). Yaw/Pitch set from outside (respawn, view switch, probes) are taken as they are.
            if (Yaw != appliedYaw || Pitch != appliedPitch) { targetYaw = Yaw; targetPitch = Pitch; }
            targetYaw += look.x;
            targetPitch = FirstPerson ? Mathf.Clamp(targetPitch - look.y, -75f, 80f) : Mathf.Clamp(targetPitch - look.y, -8f, 60f);
            float follow = 1f - Mathf.Exp(-lookDamping * Time.unscaledDeltaTime);
            Yaw = Mathf.Lerp(Yaw, targetYaw, follow); Pitch = Mathf.Lerp(Pitch, targetPitch, follow);
            appliedYaw = Yaw; appliedPitch = Pitch;
            var rot = Quaternion.Euler(Pitch, Yaw, 0f);

            // third-person position, kept out of the geometry
            Vector3 pivot = target.position + Vector3.up * height;
            Vector3 back = rot * Vector3.back;
            float want = distance;
            if (Physics.SphereCast(pivot, collisionRadius, back, out var hit, distance + collisionRadius, ~0, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
                want = Mathf.Max(0.6f, hit.distance - 0.05f);
            camDist = want < camDist ? want : Mathf.MoveTowards(camDist, want, 5f * Time.deltaTime);   // in at once, out gently
            Vector3 third = pivot + back * camDist;
            var ter = WildsTerrain.At(third);
            if (ter != null)
            {
                float ground = ter.SampleHeight(third) + ter.transform.position.y + 0.35f;
                if (third.y < ground) third.y = ground;
            }

            // first-person position: the eyes, a little in front of the head
            Vector3 first = target.position + Vector3.up * eyeHeight + Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * 0.12f;

            blend = Mathf.MoveTowards(blend, FirstPerson ? 1f : 0f, Time.unscaledDeltaTime / Mathf.Max(0.01f, switchTime));
            float k = blend * blend * (3f - 2f * blend);
            transform.SetPositionAndRotation(Vector3.Lerp(third, first, k), rot);
            ShowBody(k < 0.55f);                                         // hidden as the camera enters the head
        }

        void ShowBody(bool show)
        {
            if (body == null || bodyHidden == !show) return;
            bodyHidden = !show;
            for (int i = 0; i < body.Length; i++)
                if (body[i] != null) body[i].shadowCastingMode = show ? bodyShadows[i] : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }
    }
}
