using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Wilds
{
    /// <summary>
    /// Fires the firearm in hand. The owner aims with a ray from the camera through the crosshair (screen centre), plays
    /// the shot at once (flash, tracer, sound, recoil) and sends one RPC to the server with what it hit. The server checks
    /// the shot (shooter alive, the weapon it holds, range), applies the damage (PlayerHealth) or knocks the practice
    /// target, and relays the shot to the other devices for their flash, tracer and sound.
    /// With empty hands GOLPEAR still chops (PlayerActions).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerShooter : NetworkBehaviour
    {
        [SerializeField] WeaponSystem weapons;
        [SerializeField] PlayerActions actions;
        [SerializeField] PlayerHealth health;
        [SerializeField] NetworkPlayer player;
        [Tooltip("Additive particle material for the muzzle flash, tracer and impact spark.")]
        [SerializeField] Material fxMaterial;

        static readonly RaycastHit[] Hits = new RaycastHit[16];
        float nextShot;
        Camera cam;
        ShotFx fx;
        AvatarAnimator avatar;

        public override void OnNetworkSpawn()
        {
            fx = new ShotFx(transform, fxMaterial, IsOwner);
            avatar = GetComponent<AvatarAnimator>();
            if (IsOwner && actions != null) actions.FireOverride = HandleFire;
        }

        public override void OnNetworkDespawn()
        {
            if (actions != null && actions.FireOverride == HandleFire) actions.FireOverride = null;
            fx?.Dispose();
        }

        void LateUpdate() => fx?.Tick(Time.deltaTime);

        void Update()
        {
            // R: reload pose (no ammo yet, only the animation)
            if (IsOwner && avatar != null && weapons != null && weapons.Index >= 0 && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                avatar.Reload();
        }

        /// <summary>PlayerActions asks every frame; true = a firearm is out and the press belongs to it.</summary>
        bool HandleFire(bool pressed)
        {
            var entry = weapons != null ? weapons.Current : null;
            if (entry == null) return false;
            entry.Stats(out _, out float interval, out float range, out bool automatic);
            bool trigger = pressed || (automatic && actions.input != null && actions.input.HitHeld);
            if (!trigger || Time.time < nextShot || (health != null && !health.Alive)) return true;
            nextShot = Time.time + interval;
            Fire(range);
            return true;
        }

        void Fire(float range)
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 end = ray.origin + ray.direction * range;
            bool hitSomething = false;
            ulong targetPlayer = ulong.MaxValue;
            int targetDummy = -1;

            int n = Physics.RaycastNonAlloc(ray, Hits, range, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.collider.transform.IsChildOf(transform) || h.distance >= best) continue;   // never our own body
                best = h.distance; end = h.point; hitSomething = true;
                var ph = h.collider.GetComponentInParent<PlayerHealth>();
                targetPlayer = ph != null ? ph.NetworkObjectId : ulong.MaxValue;
                var st = h.collider.GetComponentInParent<ShootingTarget>();
                targetDummy = st != null ? st.Id : -1;
            }

            Vector3 muzzle = weapons.MuzzlePosition ?? (transform.position + Vector3.up * 1.4f);
            weapons.Kick();
            if (avatar != null) avatar.Shoot();
            fx.Play(muzzle, end, hitSomething);
            ShootRpc(muzzle, end, targetPlayer, targetDummy, hitSomething);
        }

        [Rpc(SendTo.Server)]
        void ShootRpc(Vector3 muzzle, Vector3 end, ulong targetPlayer, int targetDummy, bool hitSomething, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;          // only the owner fires its survivor
            if (health != null && !health.Alive) return;
            var lib = weapons != null ? weapons.Library : null;
            int w = player != null ? player.WeaponIndex : -1;
            if (lib == null || w < 0 || w >= lib.weapons.Count) return;
            lib.weapons[w].Stats(out int damage, out _, out float range, out _);
            if ((end - transform.position).sqrMagnitude > (range + 10f) * (range + 10f)) return;   // farther than the weapon reaches

            if (targetPlayer != ulong.MaxValue && targetPlayer != NetworkObjectId &&
                NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetPlayer, out var no) && no.TryGetComponent(out PlayerHealth victim))
                victim.ServerDamage(damage, OwnerClientId);
            if (targetDummy >= 0) DummyHitRpc(targetDummy, damage);
            ShotFxRpc(muzzle, end, hitSomething);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ShotFxRpc(Vector3 muzzle, Vector3 end, bool hitSomething)
        {
            if (IsOwner) return;                                                 // the shooter already saw it
            if (weapons != null) { weapons.Kick(); if (weapons.MuzzlePosition is Vector3 m) muzzle = m; }
            fx.Play(muzzle, end, hitSomething);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DummyHitRpc(int id, int damage)
        {
            var t = ShootingTarget.Get(id);
            if (t != null) t.Hit(damage);
        }
    }
}
