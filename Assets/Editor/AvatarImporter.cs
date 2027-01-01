using UnityEngine;

namespace Wilds.EditorTools
{
    // Compatibility entry point for editor integrations. The binary legacy pipeline is retired.
    public static class AvatarImporter
    {
        public static GameObject Import(string source, string output, Material material)
        {
            Debug.Log("Wilds: legacy avatar import retired, using Survivalist Humanoid");
            return CharacterMovementTestSetup.BuildPlayerVisual();
        }
    }
}
