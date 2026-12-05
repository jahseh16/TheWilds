using System.Collections.Generic;
using UnityEngine;

namespace Wilds
{
    [System.Serializable]
    public class WeaponEntry
    {
        public string displayName;
        public GameObject prefab;
        [Tooltip("Length of the model along its barrel (m), measured on import.")]
        public float length = 0.3f;
        [Tooltip("Held in one hand (pistols, revolvers).")]
        public bool oneHanded;

        /// <summary>Firing stats from the weapon's class (the pack has no stats): damage per hit, seconds between shots,
        /// range (m) and whether holding the trigger keeps firing.</summary>
        public void Stats(out int damage, out float interval, out float range, out bool automatic)
        {
            string n = displayName ?? "";
            if (n.Contains("Sniper") || n.Contains("BoltRifle") || n.Contains("Old Rifle")) { damage = 60; interval = 1.1f; range = 250f; automatic = false; }
            else if (n.Contains("Machinegun")) { damage = 12; interval = 0.09f; range = 160f; automatic = true; }
            else if (n.Contains("AssaultRifle")) { damage = 15; interval = 0.12f; range = 180f; automatic = true; }
            else if (n.Contains("SMG")) { damage = 10; interval = 0.08f; range = 90f; automatic = true; }
            else { damage = 22; interval = 0.3f; range = 70f; automatic = false; }   // pistols and revolvers
        }
    }

    /// <summary>The weapons the player can carry, filled by Wilds -> Armas -> Configurar Low Poly Weapons (and again by itself
    /// whenever the pack is re-imported). Shared data: per-player state lives in WeaponSystem.</summary>
    [CreateAssetMenu(fileName = "WeaponLibrary", menuName = "Wilds/Weapon Library")]
    public class WeaponLibrary : ScriptableObject
    {
        public List<WeaponEntry> weapons = new List<WeaponEntry>();
    }
}
