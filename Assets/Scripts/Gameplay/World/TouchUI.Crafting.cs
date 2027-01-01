using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Wilds.Gameplay;
using Symbol = Wilds.Gameplay.SiteIcon.Symbol;

namespace Wilds
{
    public partial class TouchUI
    {
        CraftingPanel crafting;
        bool matOpen;
        SiteIcon lighterIcon, crouchIcon;

        void ToggleLighter()
        {
            if (input.Crafting || actions == null || !actions.isActiveAndEnabled) return;
            var pack = inventory.State;
            bool wasLit = pack.TorchLit;
            if (!pack.ToggleLighter()) ShowMessage("Suelta los troncos primero");
            else if (!wasLit && pack.TorchLit) ShowMessage("Antorcha encendida");
        }

        RectTransform canvasRoot, dropButton;

        void BuildCraftControls(RectTransform root, RectTransform actionsPanel)
        {
            canvasRoot = root;
            var size = new Vector2(122, 122);
            lighterIcon = Glyph(Pressable(actionsPanel, "Encendedor", Vector2.zero, new Vector2(115, 525), size, ToggleLighter), 64);
            lighterIcon.Show(Symbol.Lighter);
            crouchIcon = Glyph(Pressable(actionsPanel, "Agacharse", Vector2.zero, new Vector2(263, 525), size,
                () => input.RequestCrouch()), 64);
            crouchIcon.Show(Symbol.Crouch);
            var bag = Pressable(actionsPanel, "Mochila", new Vector2(0.5f, 1), new Vector2(312, -62),
                new Vector2(132, 76), ToggleMat);
            bag.GetComponent<Image>().raycastPadding = new Vector4(0, -22, 0, -22);
            Glyph(bag, 46).Show(Symbol.Bag);

            dropButton = Pressable(actionsPanel, "Soltar tronco", new Vector2(1, 0), new Vector2(-174, 405),
                new Vector2(172, 114), DropLog);
            var log = Glyph(dropButton, 48);
            log.Show(Symbol.Log);
            log.rectTransform.anchoredPosition = new Vector2(-28, 0);
            var arrow = Glyph(dropButton, 42);
            arrow.Show(Symbol.Drop);
            arrow.rectTransform.anchoredPosition = new Vector2(31, 0);
            dropButton.gameObject.SetActive(false);
        }

        void DropLog()
        {
            if (matOpen || build.Previewing || buildMenu.activeSelf || actions == null) return;
            if (build.ResourcesNearby == null || !build.ResourcesNearby.TryDropLog())
                ShowMessage("Busca espacio libre delante");
        }

        void UpdateCraftControls()
        {
            lighterIcon.color = inventory.State.LighterOn ? Amber : Color.white;
            crouchIcon.color = input.Crouch ? Amber : Color.white;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.lKey.wasPressedThisFrame && actionGroup.activeInHierarchy) ToggleLighter();
                if (kb.iKey.wasPressedThisFrame || (matOpen && kb.escapeKey.wasPressedThisFrame)) ToggleMat();
                else if (!matOpen && kb.gKey.wasPressedThisFrame && inventory.Logs > 0) DropLog();
            }
            if (!matOpen) return;
            if (actions == null || !actions.isActiveAndEnabled) { ToggleMat(); return; }
            crafting.Fit();
        }

        void ToggleMat()
        {
            if (matOpen) { CloseMat(); return; }
            if (build.Previewing || actions == null || !actions.isActiveAndEnabled) return;
            crafting ??= new CraftingPanel(canvasRoot, inventory.State, inventory.NotifyChanged, CloseMat);
            matOpen = true;
            input.SetCrafting(true);
            buildMenu.SetActive(false);
            actionGroup.SetActive(false);
            confirmUntil = 0;
            inventoryDirty = true;
            ShownSite = null;
            siteGroup.SetActive(false);
            crafting.Open();
        }

        void CloseMat()
        {
            matOpen = false;
            crafting?.Close();
            if (input != null) input.SetCrafting(false);
            if (actionGroup != null) actionGroup.SetActive(true);
        }

        void RefreshCraftControls()
        {
            if (dropButton != null) dropButton.gameObject.SetActive(inventory.Logs > 0);
            if (matOpen) crafting.Refresh();
        }
    }
}
