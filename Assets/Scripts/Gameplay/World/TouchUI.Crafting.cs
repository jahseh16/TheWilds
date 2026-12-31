using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Wilds.Gameplay;
using Symbol = Wilds.Gameplay.SiteIcon.Symbol;

namespace Wilds
{
    public partial class TouchUI
    {
        static readonly ItemId[] ingredients = { ItemId.Stick, ItemId.Leaf, ItemId.Stone,
            ItemId.Sap, ItemId.Cord, ItemId.StoneAxe };
        static readonly string[] itemNames = { "Tronco", "Piedra", "Palo", "Hoja", "Savia",
            "Cordel", "Lanza", "Hacha", "Hacha reforzada" };
        static readonly Symbol[] symbols = { Symbol.Log, Symbol.Stone, Symbol.Stick, Symbol.Leaf,
            Symbol.Sap, Symbol.Cord, Symbol.Spear, Symbol.Axe, Symbol.Reinforced };
        static readonly Vector2 middle = new Vector2(0.5f, 0.5f);
        static readonly Color linen = new Color(0.96f, 0.93f, 0.81f);
        static readonly Color muted = new Color(0.58f, 0.65f, 0.61f);

        CraftingMat mat;
        bool matOpen;
        RectTransform canvasRoot, backdrop, cloth, dropButton;
        readonly Text[] stockLabels = new Text[ingredients.Length], mixLabels = new Text[ingredients.Length];
        Text[] recipeLabels;
        SiteIcon[] recipeIcons;
        Text gear, status, makeLabel;
        UnityEngine.UI.Button make;

        void BuildCraftControls(RectTransform root, RectTransform actionsPanel)
        {
            canvasRoot = root;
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
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.iKey.wasPressedThisFrame || (matOpen && kb.escapeKey.wasPressedThisFrame)) ToggleMat();
                else if (!matOpen && kb.gKey.wasPressedThisFrame && inventory.Logs > 0) DropLog();
            }
            if (!matOpen) return;
            if (actions == null || !actions.isActiveAndEnabled) { ToggleMat(); return; }
            var screen = canvasRoot.rect.size;
            float scale = Mathf.Min(1f, Mathf.Min(screen.x / 1560f, screen.y / 880f));
            if (!Mathf.Approximately(cloth.localScale.x, scale)) cloth.localScale = Vector3.one * scale;
        }

        void ToggleMat()
        {
            if (matOpen) { CloseMat(); return; }
            if (build.Previewing || actions == null || !actions.isActiveAndEnabled) return;
            if (mat == null) CreateMat();
            matOpen = true;
            input.SetCrafting(true);
            buildMenu.SetActive(false);
            actionGroup.SetActive(false);
            backdrop.gameObject.SetActive(true);
            confirmUntil = 0;
            inventoryDirty = true;
            ShownSite = null;
            siteGroup.SetActive(false);
            RefreshCraftControls();
        }

        void CloseMat()
        {
            matOpen = false;
            mat.Clear();
            if (input != null) input.SetCrafting(false);
            if (backdrop != null) backdrop.gameObject.SetActive(false);
            if (actionGroup != null) actionGroup.SetActive(true);
        }

        // Create the touch surface only on first use. All slots stay at fixed positions
        // so a held pointer cannot start moving a different stack as quantities change.
        void CreateMat()
        {
            mat = new CraftingMat(inventory.State);
            backdrop = Panel(canvasRoot, "Crafting", Vector2.zero, Vector2.one, new Color(0.025f, 0.04f, 0.04f, 0.87f));
            cloth = Panel(backdrop, "Lona", middle, middle, new Color(0.095f, 0.155f, 0.15f));
            cloth.sizeDelta = new Vector2(1500, 820);
            var inset = Panel(cloth, "Mezcla", middle, middle, new Color(0.14f, 0.215f, 0.203f));
            inset.sizeDelta = new Vector2(460, 660);
            inset.anchoredPosition = new Vector2(-22, -44);
            MatText(cloth, "MOCHILA", -505, 333, 400, 34, linen);
            MatText(cloth, "LONA", -22, 333, 400, 34, linen);
            MatText(cloth, "RECETAS", 441, 333, 350, 34, linen);
            var close = Pressable(cloth, "Cerrar", middle, new Vector2(676, 337), new Vector2(108, 108), ToggleMat);
            Glyph(close, 46).Show(Symbol.Remove);

            for (int i = 0; i < ingredients.Length; i++)
            {
                float x = i % 2 * 216 - 108, y = 190 - i / 2 * 167;
                stockLabels[i] = StackControl(ingredients[i], x - 505, y, false);
                mixLabels[i] = StackControl(ingredients[i], x - 22, y, true);
            }
            gear = MatText(cloth, "", -505, -298, 450, 24, muted, 110);
            Button(cloth, "Vaciar", "Vaciar lona", middle, new Vector2(-22, -300), new Vector2(280, 98),
                26, () => { mat.Clear(); RefreshCraftControls(); });

            recipeLabels = new Text[mat.RecipeCount];
            recipeIcons = new SiteIcon[mat.RecipeCount];
            for (int i = 0; i < mat.RecipeCount; i++)
            {
                var recipe = mat.RecipeAt(i);
                var row = Pressable(cloth, recipe.Id, middle, new Vector2(473, 215 - i * 120),
                    new Vector2(462, 108), () => SelectRecipe(recipe));
                var icon = Glyph(row, 52);
                icon.rectTransform.anchoredPosition = new Vector2(-182, 0);
                icon.Show(symbols[(int)recipe.Output.Item]);
                recipeIcons[i] = icon;
                recipeLabels[i] = MatText(row, "", 32, 0, 368, 24, linen, 102);
            }
            status = MatText(cloth, "", 473, -209, 470, 24, linen, 74);
            var submit = Pressable(cloth, "Fabricar", middle, new Vector2(473, -309), new Vector2(424, 112), Craft);
            make = submit.GetComponent<UnityEngine.UI.Button>();
            makeLabel = MatText(submit, "FABRICAR", 0, 0, 400, 31, Amber);
        }

        Text MatText(RectTransform parent, string value, float x, float y, float width, int size, Color color, float height = 62)
        {
            var text = Label(parent, "Label", size, TextAnchor.MiddleCenter, middle,
                new Vector2(x, y), new Vector2(width, height));
            text.rectTransform.pivot = middle;
            text.color = color;
            text.text = value;
            return text;
        }

        Text StackControl(ItemId item, float x, float y, bool removeItem)
        {
            var cell = Pressable(cloth, item.ToString(), middle, new Vector2(x, y), new Vector2(202, 148), null);
            var press = cell.gameObject.AddComponent<MatStackButton>();
            press.Hud = this;
            press.Item = item;
            press.Remove = removeItem;
            var icon = Glyph(cell, 51);
            icon.Show(symbols[(int)item]);
            icon.rectTransform.anchoredPosition = new Vector2(0, 24);
            icon.color = removeItem ? Amber : linen;
            return MatText(cell, "", 0, -32, 188, 25, linen);
        }

        internal bool ChangeSelection(ItemId item, bool removeItem)
        {
            if (!matOpen || !(removeItem ? mat.Remove(item) : mat.Add(item))) return false;
            RefreshCraftControls();
            return true;
        }

        void SelectRecipe(Recipe recipe)
        {
            mat.Clear();
            foreach (var item in ingredients)
                for (int i = 0; i < recipe.Inputs[item]; i++)
                    if (!mat.Add(item)) break;
            RefreshCraftControls();
        }

        static string Product(ItemId item)
        {
            switch (item)
            {
                case ItemId.Cord: return "Cordel vegetal";
                case ItemId.StoneAxe: return "Hacha de piedra";
                case ItemId.Spear: return "Lanza simple";
                default: return "Mango reforzado";
            }
        }

        void Craft()
        {
            if (!matOpen || !mat.CanCraft) return;
            var product = mat.Match.Output.Item;
            if (!mat.TryCraft()) return;
            inventory.NotifyChanged();
            status.text = "Listo · " + Product(product);
        }

        void RefreshCraftControls()
        {
            if (dropButton != null) dropButton.gameObject.SetActive(inventory.Logs > 0);
            if (!matOpen) return;
            var pack = inventory.State;
            for (int i = 0; i < ingredients.Length; i++)
            {
                var item = ingredients[i];
                int remaining = pack[item] - mat[item];
                stockLabels[i].text = $"{itemNames[(int)item]}  {remaining}";
                stockLabels[i].color = remaining > 0 ? linen : muted;
                mixLabels[i].transform.parent.gameObject.SetActive(mat[item] > 0);
                mixLabels[i].text = $"{itemNames[(int)item]}  ×{mat[item]}";
            }
            gear.text = $"Lanza  {pack[ItemId.Spear]}   ·   Hacha  {pack[ItemId.StoneAxe]}\nHacha reforzada  {pack[ItemId.ReinforcedAxe]}";
            var match = mat.Match;
            bool compatible = false;
            for (int i = 0; i < mat.RecipeCount; i++)
            {
                var recipe = mat.RecipeAt(i);
                bool fits = mat.Compatible(recipe);
                compatible |= fits;
                var tint = recipe == match ? Amber : fits ? linen : muted;
                var needs = "";
                foreach (var item in ingredients)
                {
                    int count = recipe.Inputs[item] - (fits ? mat[item] : 0);
                    if (count <= 0) continue;
                    if (needs.Length > 0) needs += " · ";
                    string name = itemNames[(int)item];
                    needs += count == 1 ? name : $"{count} {name}s";
                }
                if (fits && mat.Total > 0 && needs.Length > 0) needs = "Falta " + needs;
                recipeLabels[i].text = Product(recipe.Output.Item) + "\n" + (needs == "" ? "Completa" : needs);
                recipeLabels[i].color = recipeIcons[i].color = tint;
            }
            make.interactable = mat.CanCraft;
            makeLabel.color = make.interactable ? Amber : muted;
            status.text = match != null ? (make.interactable ? Product(match.Output.Item) : "Sin espacio o materiales") :
                !compatible ? "Combinación desconocida" : mat.Total > 0 ? "Toca la lona para retirar" : "Toca materiales o una receta";
        }
    }
}
