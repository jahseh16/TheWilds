using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// The survivor as a network player (Netcode for GameObjects, co-op 2-4 players, owner authoritative):
    ///  - owner (this device's survivor): moves, jumps, hits and picks up locally with no input lag. The scene's single
    ///    camera (CameraRig), InputBridge, touch HUD and build system are bound to it when it spawns;
    ///  - remote copies: no input, no camera, no HUD. NetworkTransform (owner authority) moves them, NetworkAnimator
    ///    (owner authority) poses them.
    /// The prefab keeps PlayerController, PlayerActions and AvatarAnimator disabled; this component turns on
    /// the right ones in OnNetworkSpawn, so nothing runs with unbound references.
    /// </summary>
    [DisallowMultipleComponent]
    public class NetworkPlayer : NetworkBehaviour
    {
        [SerializeField] PlayerController controller;
        [SerializeField] PlayerActions actions;
        [SerializeField] AvatarAnimator avatar;
        [SerializeField] NetworkTransform netTransform;
        [Tooltip("Height of the name above the feet (m).")]
        [SerializeField] float nameHeight = 2.05f;

        // One byte on visual changes only. Inventory and burn time stay with the owner.
        readonly NetworkVariable<byte> handState = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        internal byte HandState => handState.Value;
        internal void PublishHands(byte value)
        {
            if (IsSpawned && IsOwner && handState.Value != value) handState.Value = value;
        }

        readonly NetworkVariable<FixedString64Bytes> playerName = new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        /// <summary>The local survivor (null until it spawns).</summary>
        public static NetworkPlayer Local { get; private set; }
        public static event System.Action<NetworkPlayer> LocalSpawned;
        /// <summary>Another player's survivor made a sound with its voice (GameAudio plays it).</summary>
        public static event System.Action<NetworkPlayer, VoiceCue> VoiceHeard;
        /// <summary>Every survivor spawned on this device (local and remote), at most 4.</summary>
        public static readonly List<NetworkPlayer> All = new List<NetworkPlayer>(4);
        /// <summary>The name typed in the room menu; the owner publishes it on spawn.</summary>
        public static string PendingName = "Sobreviviente";

        public string DisplayName => playerName.Value.ToString();

        NamePlate plate;
        CharacterController cc;
        float nextGroundCheck;

        public override void OnNetworkSpawn()
        {
            cc = GetComponent<CharacterController>();
            if (!All.Contains(this)) All.Add(this);
            if (IsOwner) BindLocal(); else BindRemote();
            SurvivorHands.Bind(avatar, this);
        }

        public override void OnNetworkDespawn()
        {
            playerName.OnValueChanged -= OnNameChanged;
            if (Local == this) Local = null;
            All.Remove(this);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); Local = null; LocalSpawned = null; VoiceHeard = null; }

        // ---------- this device's survivor ----------

        void BindLocal()
        {
            Local = this;
            var input = FindAnyObjectByType<InputBridge>();
            var rig = FindAnyObjectByType<CameraRig>(FindObjectsInactive.Include);
            var inventory = FindAnyObjectByType<Inventory>();
            if (input != null)
            {
                // keys typed into the menu (E, F, space, V) must not fire as soon as the survivor appears
                input.ConsumeHit(); input.ConsumePickup(); input.ConsumeJump(); input.ConsumeToggleView();
            }

            controller.input = input; controller.rig = rig;
            actions.input = input; actions.inventory = inventory;
            controller.enabled = true;
            actions.enabled = true;
            avatar.enabled = true;

            if (rig != null)
            {
                // the scene camera waits disabled (its Start caches the body to hide in first person): bind, then enable
                rig.target = transform; rig.input = input;
                rig.Yaw = transform.eulerAngles.y;
                rig.enabled = true;
            }
            var hud = FindAnyObjectByType<TouchUI>();
            if (hud != null) hud.BindActions(actions);
            var build = FindAnyObjectByType<BuildSystem>();
            if (build != null) { build.player = transform; build.rig = rig; }
            var trees = FindAnyObjectByType<TreeField>();
            if (trees != null) trees.player = transform;
            var wildlife = FindAnyObjectByType<WildlifeField>();
            if (wildlife != null) wildlife.player = transform;

            playerName.Value = CleanName(PendingName);

            LocalSpawned?.Invoke(this);
        }

        /// <summary>A name that fits the 64-byte network string (61 UTF-8 bytes): trimmed, at most 20 letters.</summary>
        public static string CleanName(string n)
        {
            n = string.IsNullOrWhiteSpace(n) ? "Sobreviviente" : n.Trim();
            if (n.Length > 20) n = n.Substring(0, 20);
            while (System.Text.Encoding.UTF8.GetByteCount(n) > 60) n = n.Substring(0, n.Length - 1);
            return n;
        }

        void Update()
        {
            if (!IsSpawned || !IsOwner || Time.time < nextGroundCheck) return;
            nextGroundCheck = Time.time + 0.5f;
            // safety net: never stay under the terrain (a bad spawn, a hole in the collider): back on top of the ground
            Vector3 p = transform.position;
            var ter = WildsTerrain.At(p);
            if (ter == null) return;
            float ground = ter.SampleHeight(p) + ter.transform.position.y;
            if (p.y > ground - 1.5f) return;
            p.y = ground + 0.3f;
            TeleportTo(p);
        }

        /// <summary>Owner only: the survivor stops answering to the controls while it lies dead.</summary>
        public void SetControl(bool on) { if (IsOwner && controller != null) controller.enabled = on; }

        /// <summary>Owner only: moves the survivor at once (no interpolation on the other devices).</summary>
        public void TeleportTo(Vector3 p)
        {
            if (cc != null) cc.enabled = false;
            if (netTransform != null && IsSpawned) netTransform.Teleport(p, transform.rotation, transform.localScale);
            else transform.position = p;
            if (cc != null) cc.enabled = true;
        }

        /// <summary>Owner only: the other devices hear this survivor's voice. A lost packet is only a sound less.</summary>
        public void ShareVoice(VoiceCue cue) { if (IsSpawned && IsOwner) VoiceRpc(cue); }

        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
        void VoiceRpc(VoiceCue cue) => VoiceHeard?.Invoke(this, cue);

        // ---------- another player's survivor ----------

        void BindRemote()
        {
            controller.enabled = false;
            actions.enabled = false;
            avatar.enabled = false;                    // NetworkAnimator drives the Animator from the owner's parameters

            plate = NamePlate.Create(transform, nameHeight);
            plate.SetText(DisplayName);
            playerName.OnValueChanged += OnNameChanged;
        }

        void OnNameChanged(FixedString64Bytes previous, FixedString64Bytes current) { if (plate != null) plate.SetText(current.ToString()); }
    }
}
