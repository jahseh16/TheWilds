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
    }

    /// <summary>The weapons the player can carry, filled by Wilds -> Armas -> Configurar Low Poly Weapons (and again by itself
    /// whenever the pack is re-imported). Shared data: per-player state lives in WeaponSystem.</summary>
    [CreateAssetMenu(fileName = "WeaponLibrary", menuName = "Wilds/Weapon Library")]
    public class WeaponLibrary : ScriptableObject
    {
        public List<WeaponEntry> weapons = new List<WeaponEntry>();
    }
}
