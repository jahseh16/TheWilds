using UnityEditor;
using UnityEngine;

namespace Wilds.EditorTools
{
    public static class CombatAnimSetup
    {
        [MenuItem("Wilds/Personajes/Verificar controladores Humanoid")]
        public static void Setup()
        {
            CharacterMovementTestSetup.BuildPlayerVisual();
            Debug.Log("Wilds: using the new Humanoid controllers. Dedicated punch, pickup and firearm clips are pending.");
        }
    }
}
