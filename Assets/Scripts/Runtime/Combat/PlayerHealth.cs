using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Wilds
{
    /// <summary>
    /// A survivor's life in a room (100 HP), server authoritative: only the server changes `hp` (through ServerDamage and the slow
    /// healing), every device reads it. The owner sees LifeHud: a bar (top left) and a red flash when hit. At 0 HP the server
    /// refills it and tells the owner to respawn at the island's start spot (the owner moves its own survivor: NetworkTransform
    /// is owner authoritative). Playing alone, SoloLife does the same without a network.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHealth : NetworkBehaviour, ISurvivorLife
    {
        public const int Max = LifeHud.Max;
        /// <summary>Not a player: the island itself (cannibals).</summary>
        public const ulong Nobody = ulong.MaxValue;
        const float DeathSeconds = 2.5f;

        readonly NetworkVariable<int> hp = new NetworkVariable<int>(Max, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public int Current => hp.Value;
        public bool Alive => hp.Value > 0;
        /// <summary>This device's survivor lost life (GameAudio plays it).</summary>
        public static event System.Action LocalHurt;
        internal static void TellHurt() => LocalHurt?.Invoke();

        LifeHud hud;
        float nextHeal;                                                 // server only

        public override void OnNetworkSpawn()
        {
            hp.OnValueChanged += OnHpChanged;
            if (!IsOwner) return;
            hud = LifeHud.Create(transform); hud.Show(hp.Value);
        }

        public override void OnNetworkDespawn() => hp.OnValueChanged -= OnHpChanged;

        public void Wound(int amount) => ServerDamage(amount, Nobody);

        /// <summary>Server only: takes `amount` HP; at 0 the survivor respawns full.</summary>
        public void ServerDamage(int amount, ulong attacker)
        {
            if (!IsServer || amount <= 0 || hp.Value <= 0) return;
            nextHeal = Time.time + LifeHud.HealAfter;
            int left = hp.Value - amount;
            if (left > 0) { hp.Value = left; return; }
            hp.Value = 0;
            var menu = NetworkMenu.Instance;
            Vector3 spot = menu != null ? menu.RespawnPoint(OwnerClientId) : transform.position + Vector3.up;
            string by = "";
            if (attacker != Nobody && NetworkManager.SpawnManager.GetPlayerNetworkObject(attacker) is NetworkObject a && a.TryGetComponent(out NetworkPlayer np)) by = np.DisplayName;
            StartCoroutine(RespawnAfterDeath(spot, by));
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || hp.Value <= 0 || hp.Value >= Max || Time.time < nextHeal) return;
            nextHeal = Time.time + LifeHud.HealEvery;
            hp.Value++;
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
            if (hud != null) hud.Flash(0.8f);
            var actions = GetComponent<PlayerActions>();
            if (actions != null) actions.Say(string.IsNullOrEmpty(killer) ? "Has muerto: reapareces en el inicio" : "Te eliminó " + killer + ": reapareces en el inicio");
        }

        void OnHpChanged(int previous, int current)
        {
            if (!IsOwner) return;
            if (current < previous) LocalHurt?.Invoke();
            var av = GetComponent<AvatarAnimator>();
            if (current < previous && current > 0) { hud.Flash(0.3f); if (av != null) av.Hit(); }
            else if (current <= 0)
            {
                hud.Flash(0.8f);
                if (av != null) av.Die();
                var np = GetComponent<NetworkPlayer>();
                if (np != null) np.SetControl(false);
            }
            hud.Show(current);
        }
    }
}
