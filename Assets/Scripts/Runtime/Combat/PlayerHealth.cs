using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace Wilds
{
    /// <summary>
    /// A survivor's life (100 HP), server authoritative: only the server changes `hp` (through ServerDamage), every
    /// device reads it. The owner sees a health bar (top left) and a red flash when hit. At 0 HP the server refills it
    /// and tells the owner to respawn at the island's start spot (the owner moves its own survivor: NetworkTransform is
    /// owner authoritative).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHealth : NetworkBehaviour
    {
        public const int Max = 100;
        const float DeathSeconds = 2.5f;

        readonly NetworkVariable<int> hp = new NetworkVariable<int>(Max, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public int Current => hp.Value;
        public bool Alive => hp.Value > 0;
        /// <summary>This device's survivor lost life (GameAudio plays it).</summary>
        public static event System.Action LocalHurt;

        RectTransform fill;
        Image flash;
        Text hpText;
        float flashAlpha;

        public override void OnNetworkSpawn()
        {
            hp.OnValueChanged += OnHpChanged;
            if (IsOwner) BuildHud();
        }

        public override void OnNetworkDespawn() => hp.OnValueChanged -= OnHpChanged;

        /// <summary>Server only: takes `amount` HP; at 0 the survivor respawns full.</summary>
        public void ServerDamage(int amount, ulong attacker)
        {
            if (!IsServer || amount <= 0 || hp.Value <= 0) return;
            int left = hp.Value - amount;
            if (left > 0) { hp.Value = left; return; }
            hp.Value = 0;
            var menu = NetworkMenu.Instance;
            Vector3 spot = menu != null ? menu.RespawnPoint(OwnerClientId) : transform.position + Vector3.up;
            string by = "";
            if (NetworkManager.SpawnManager.GetPlayerNetworkObject(attacker) is NetworkObject a && a.TryGetComponent(out NetworkPlayer np)) by = np.DisplayName;
            StartCoroutine(RespawnAfterDeath(spot, by));
        }

        /// <summary>The survivor lies dead for a moment (Death01 plays on every device), then comes back with full life.</summary>
        System.Collections.IEnumerator RespawnAfterDeath(Vector3 spot, string by)
        {
            yield return new WaitForSeconds(DeathSeconds);
            RespawnRpc(spot, new FixedString64Bytes(by));
            hp.Value = Max;
        }

        [Rpc(SendTo.Owner)]
        void RespawnRpc(Vector3 spot, FixedString64Bytes killerName)
        {
            string killer = killerName.ToString();
            var np = GetComponent<NetworkPlayer>();
            if (np != null) { np.TeleportTo(spot); np.SetControl(true); }
            var av = GetComponent<AvatarAnimator>();
            if (av != null) av.Revive();
            flashAlpha = 0.8f;
            var actions = GetComponent<PlayerActions>();
            if (actions != null) actions.Say(string.IsNullOrEmpty(killer) ? "Has muerto: reapareces en el inicio" : "Te eliminó " + killer + ": reapareces en el inicio");
        }

        void OnHpChanged(int previous, int current)
        {
            if (!IsOwner) return;
            if (current < previous) LocalHurt?.Invoke();
            var av = GetComponent<AvatarAnimator>();
            if (current < previous && current > 0) { flashAlpha = 0.45f; if (av != null) av.Hit(); }
            else if (current <= 0)
            {
                flashAlpha = 0.8f;
                if (av != null) av.Die();
                var np = GetComponent<NetworkPlayer>();
                if (np != null) np.SetControl(false);
            }
            RefreshBar();
        }

        void Update()
        {
            if (flash == null || flashAlpha <= 0f) return;
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.deltaTime * 1.6f);
            flash.color = new Color(0.85f, 0.05f, 0.03f, flashAlpha);
            flash.enabled = flashAlpha > 0f;
        }

        void RefreshBar()
        {
            if (fill == null) return;
            float t = Mathf.Clamp01(hp.Value / (float)Max);
            fill.anchorMax = new Vector2(t, 1f);
            fill.GetComponent<Image>().color = Color.Lerp(new Color(0.85f, 0.18f, 0.12f), new Color(0.35f, 0.80f, 0.30f), t);
            hpText.text = hp.Value + " / " + Max;
        }

        void BuildHud()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var cgo = new GameObject("HealthCanvas", typeof(Canvas), typeof(CanvasScaler));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 3;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)cgo.transform;

            // red hit flash over the whole screen (no raycasts: touches go through)
            var fgo = new GameObject("HitFlash", typeof(RectTransform), typeof(Image));
            var fr = (RectTransform)fgo.transform; fr.SetParent(root, false);
            fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one; fr.offsetMin = fr.offsetMax = Vector2.zero;
            flash = fgo.GetComponent<Image>(); flash.raycastTarget = false; flash.enabled = false;

            // health bar: top left, under the inventory and goal lines
            var bg = new GameObject("HealthBar", typeof(RectTransform), typeof(Image));
            var br = (RectTransform)bg.transform; br.SetParent(root, false);
            br.anchorMin = br.anchorMax = new Vector2(0f, 1f); br.pivot = new Vector2(0f, 1f);
            br.anchoredPosition = new Vector2(40f, -185f); br.sizeDelta = new Vector2(360f, 34f);
            var bgi = bg.GetComponent<Image>(); bgi.color = new Color(0.04f, 0.05f, 0.06f, 0.65f); bgi.raycastTarget = false;
            var fl = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill = (RectTransform)fl.transform; fill.SetParent(br, false);
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(3f, 3f); fill.offsetMax = new Vector2(-3f, -3f);
            fl.GetComponent<Image>().raycastTarget = false;
            var tgo = new GameObject("Hp", typeof(RectTransform), typeof(Text), typeof(Outline));
            var tr = (RectTransform)tgo.transform; tr.SetParent(br, false);
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
            hpText = tgo.GetComponent<Text>(); hpText.font = font; hpText.fontSize = 24; hpText.fontStyle = FontStyle.Bold;
            hpText.alignment = TextAnchor.MiddleCenter; hpText.color = Color.white; hpText.raycastTarget = false;
            RefreshBar();
        }
    }
}
