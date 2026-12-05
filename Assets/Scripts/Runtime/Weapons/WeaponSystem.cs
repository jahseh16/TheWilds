using System;
using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// Carries one weapon of the WeaponLibrary. In first person it is a view model on the camera (bottom right, no shadows);
    /// in third person it sits in the right hand (hand_r) pointing where the survivor faces. An "ARMA" button cycles
    /// empty hands -> weapon 1 -> ... -> empty hands. GOLPEAR still hits (PlayerActions); with a weapon out it adds a recoil kick.
    /// The weapon copies are visual only: colliders, rigidbodies and the pack's demo scripts are removed.
    /// </summary>
    public class WeaponSystem : MonoBehaviour
    {
        [SerializeField] WeaponLibrary library;
        [Tooltip("Right hand bone (hand_r) socket, for third person.")]
        [SerializeField] Transform handSocket;
        [SerializeField] CameraRig rig;
        [SerializeField] PlayerActions actions;
        [Tooltip("-1 = start with empty hands.")]
        [SerializeField] int startWeapon = -1;
        [SerializeField] bool showButton = true;
        [Header("Holding")]
        [SerializeField] Vector3 viewOffset = new Vector3(0.2f, -0.17f, 0.5f);   // first person, camera space (m)
        [SerializeField] Vector3 handOffset = new Vector3(0f, 0.02f, 0.06f);       // third person, from the hand along the body axes

        GameObject current;
        int index = -1;
        Transform viewSocket;
        float kick;
        bool firstPerson;
        bool remote;

        /// <summary>Raised with the new index (-1 = empty hands) every time a weapon is equipped (the network copies it).</summary>
        public event Action<int> Equipped;
        public int Index => index;
        public int Count => library != null ? library.weapons.Count : 0;
        public string CurrentName => index >= 0 && index < Count ? library.weapons[index].displayName : "";

        /// <summary>
        /// Another player's copy (multiplayer): no camera, no view model, no ARMA button; the weapon always sits in the hand.
        /// Call before the component is first enabled. `weapon` = the weapon that player already holds.
        /// </summary>
        public void SetRemote(int weapon)
        {
            remote = true;
            startWeapon = weapon;
            rig = null;
            showButton = false;
        }

        void Start()
        {
            if (remote) { Equip(startWeapon); return; }
            if (rig == null) rig = FindAnyObjectByType<CameraRig>();
            if (actions == null) actions = GetComponent<PlayerActions>();
            var cam = rig != null ? rig.transform : Camera.main != null ? Camera.main.transform : null;
            if (cam != null)
            {
                viewSocket = new GameObject("WeaponView").transform;
                viewSocket.SetParent(cam, false);
                viewSocket.localPosition = viewOffset;
            }
            if (rig != null) { firstPerson = rig.FirstPerson; rig.ViewChanged += OnViewChanged; }
            if (actions != null) actions.Swung += OnSwung;
            if (showButton && Count > 0) BuildButton();
            Equip(startWeapon);
        }

        void OnDestroy()
        {
            if (rig != null) rig.ViewChanged -= OnViewChanged;
            if (actions != null) actions.Swung -= OnSwung;
        }

        /// <summary>Equips weapon i of the library (-1 = empty hands).</summary>
        public void Equip(int i)
        {
            if (current != null) Destroy(current);
            current = null;
            index = i >= 0 && i < Count && library.weapons[i].prefab != null ? i : -1;
            Equipped?.Invoke(index);
            if (index < 0) return;
            current = Instantiate(library.weapons[index].prefab);
            current.name = "Weapon_" + library.weapons[index].displayName;
            foreach (var c in current.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var rb in current.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            foreach (var mb in current.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);   // the pack's SpinWeapon demo script
            Place();
        }

        /// <summary>Next weapon; after the last one, empty hands.</summary>
        public void Next() => Equip(index + 1 >= Count ? -1 : index + 1);

        void OnViewChanged(bool fp) { firstPerson = fp; Place(); }
        void OnSwung() { if (current != null) kick = 1f; }

        void Place()
        {
            if (current == null) return;
            bool fp = firstPerson && viewSocket != null;
            current.transform.SetParent(fp ? viewSocket : transform, false);
            current.transform.localPosition = Vector3.zero;
            current.transform.localRotation = Quaternion.identity;
            foreach (var r in current.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = fp ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        void LateUpdate()
        {
            if (current == null) return;
            if (rig != null && rig.FirstPerson != firstPerson) { firstPerson = rig.FirstPerson; Place(); }   // the view can change without the event
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 6f);
            if (firstPerson && viewSocket != null)
            {
                // view model: bottom right of the view, a short kick back and up on each GOLPEAR
                viewSocket.localPosition = viewOffset + new Vector3(0f, 0.01f, -0.06f) * kick;
                viewSocket.localRotation = Quaternion.Euler(-8f * kick, 0f, 0f);
            }
            else if (handSocket != null)
            {
                // third person: follows the animated hand, points where the survivor faces (after the Animator, in LateUpdate)
                var rot = Quaternion.LookRotation(transform.forward, Vector3.up) * Quaternion.Euler(-8f * kick, 0f, 0f);
                current.transform.SetPositionAndRotation(handSocket.position + rot * handOffset, rot);
            }
        }

        void BuildButton()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var cgo = new GameObject("WeaponCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var go = new GameObject("Arma", typeof(RectTransform), typeof(Image), typeof(Button));
            var r = (RectTransform)go.transform; r.SetParent(cgo.transform, false);
            r.anchorMin = r.anchorMax = new Vector2(1, 0); r.anchoredPosition = new Vector2(-440, 540); r.sizeDelta = new Vector2(170, 90);
            go.GetComponent<Image>().color = new Color(0.30f, 0.30f, 0.28f, 0.85f);
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var lr = (RectTransform)label.transform; lr.SetParent(r, false); lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
            var t = label.GetComponent<Text>(); t.font = font; t.fontSize = 28; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white; t.raycastTarget = false; t.text = "ARMA";
            go.GetComponent<Button>().onClick.AddListener(() => { Next(); t.text = index < 0 ? "ARMA" : "ARMA\n" + (index + 1) + "/" + Count; });
        }
    }
}
