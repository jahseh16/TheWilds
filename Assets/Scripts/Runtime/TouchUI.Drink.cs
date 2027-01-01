using UnityEngine;

namespace Wilds
{
    /// <summary>BEBER: appears next to fresh water. For now it only makes the sound (there is no thirst yet).</summary>
    public partial class TouchUI
    {
        GameObject drinkButton;
        GameAudio sound;

        void BuildDrinkControl(RectTransform actionsPanel)
        {
            sound = FindAnyObjectByType<GameAudio>();
            drinkButton = Pressable(actionsPanel, "Beber", new Vector2(1, 0), new Vector2(-622, 240), new Vector2(150, 150),
                () => { if (sound != null) sound.Drink(); }).gameObject;
            Caption((RectTransform)drinkButton.transform, "BEBER", 28);
            drinkButton.SetActive(false);
        }

        void UpdateDrinkControl()
        {
            bool show = sound != null && sound.CanDrink;
            if (drinkButton.activeSelf != show) drinkButton.SetActive(show);
        }
    }
}
