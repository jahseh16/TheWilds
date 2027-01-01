using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Wilds.Gameplay
{
    // The modal owns exactly one raycast surface behind its buttons. All artwork,
    // counters and text are passive, even when drawn on top of a button.
    internal sealed class CraftingPanel
    {
        static readonly ItemId[] materials = { ItemId.Stick, ItemId.Leaf, ItemId.Stone,
            ItemId.Sap, ItemId.Cord, ItemId.StoneAxe };
        static readonly string[] names = { "Tronco", "Piedra", "Palo", "Hoja", "Savia",
            "Cordel", "Lanza", "Hacha", "Hacha reforzada", "Encendedor", "Antorcha" };
        // Row-major order in the 4 x 2 atlas. Indexed by stable ItemId.
        static readonly int[] tiles = { -1, 2, 0, 1, 3, 4, 6, 5, 7 };
        static readonly Vector2 center = new Vector2(.5f, .5f);
        static readonly Color paper = new Color32(242, 234, 204, 255);
        static readonly Color gold = new Color32(238, 179, 78, 255);
        static readonly Color quiet = new Color32(176, 176, 149, 255);
        static readonly Color ink = new Color32(25, 27, 20, 255);
        static readonly Color slot = new Color32(14, 17, 12, 159);
        static readonly Color edge = new Color32(197, 188, 136, 85);
        static readonly Color selected = new Color32(119, 87, 33, 215);

        readonly RectTransform root, modal, board;
        readonly CraftingBackdrop backdrop;
        readonly Font stencil = Resources.Load<Font>("Crafting/SairaStencilOne-Regular");
        readonly Font condensed = Resources.Load<Font>("Crafting/BarlowCondensed-SemiBold");
        readonly Texture2D atlas = Resources.Load<Texture2D>("Crafting/Items");
        readonly InventoryState pack;
        readonly CraftingMat mat;
        readonly Action changed;
        readonly Text[] stock = new Text[materials.Length], amounts = new Text[materials.Length];
        readonly RawImage[] objects = new RawImage[materials.Length];
        readonly Image[] stacks = new Image[materials.Length], mix = new Image[materials.Length];
        readonly Image[] rows, flags;
        readonly Text[] costs;
        readonly Text title, status, makeLabel;
        readonly Text[] gearLabels = new Text[4];
        static readonly ItemId[] gear = { ItemId.StoneAxe, ItemId.ReinforcedAxe, ItemId.Spear, ItemId.Torch };
        static readonly string[] shortNames = { "Hacha", "Reforzada", "Lanza", "Antorcha" };
        readonly RawImage result;
        readonly Button make, clear;
        Recipe focus;
        bool suggestion;

        internal CraftingPanel(RectTransform root, InventoryState pack, Action changed, UnityAction close)
        {
            this.root = root;
            this.pack = pack;
            this.changed = changed;
            mat = new CraftingMat(pack);
            modal = Rect(root, "Crafting", 0, 0, 0, 0);
            modal.anchorMin = Vector2.zero;
            modal.anchorMax = Vector2.one;
            // The dark base masks the live HUD under the translucent camera still.
            modal.gameObject.AddComponent<Image>().color = new Color32(10, 13, 17, 255);
            var backing = modal.gameObject.AddComponent<Canvas>();
            backing.overrideSorting = true;
            backing.sortingOrder = 30;
            modal.gameObject.AddComponent<GraphicRaycaster>();
            var glass = Rect(modal, "Fondo", 0, 0, 0, 0);
            glass.anchorMin = Vector2.zero;
            glass.anchorMax = Vector2.one;
            backdrop = glass.gameObject.AddComponent<CraftingBackdrop>();
            board = Rect(modal, "Banco", 0, 0, 1770, 900);

            Heading(-852, "MOCHILA", 462);
            Heading(-346, "LONA", 674);
            Heading(374, "RECETAS", 386);
            var exit = Control(board, "Cerrar", 819, 389, 100, 98, slot, close);
            Label(exit, "×", 0, 4, 96, 86, paper);
            for (int i = 0; i < materials.Length; i++)
            {
                var item = materials[i];
                float x = -740 + i % 2 * 238, y = 235 - i / 2 * 174;
                var cell = Stack(board, item, false, x, y, 222, 164);
                stacks[i] = cell.GetComponent<Image>();
                objects[i] = Icon(cell, item, 0, 17, 114);
                Label(cell, names[(int)item].ToUpperInvariant(), -14, -57, 156, 29, paper, false, TextAnchor.MiddleLeft);
                stock[i] = Label(cell, "", 75, -57, 54, 32, gold, false, TextAnchor.MiddleRight);
            }
            for (int i = 0; i < gear.Length; i++)
            {
                var id = gear[i];
                var cell = Control(board, "Equipar " + id, -740 + i % 2 * 238, -255 - i / 2 * 103, 222, 92, slot, () => ToggleGear(id));
                Icon(cell, id, -76, 0, 60);
                gearLabels[i] = Label(cell, "", 29, 0, 150, 26, paper);
            }

            Texture(board, Resources.Load<Texture2D>("Crafting/Canvas"), -9, -49, 714, 766);
            title = Label(board, "", -9, 208, 572, 42, paper, true);
            result = Icon(board, ItemId.StoneAxe, -9, 44, 249);
            status = Label(board, "", -9, -117, 592, 31, paper);
            for (int i = 0; i < materials.Length; i++)
            {
                var cell = Stack(board, materials[i], true, 0, 0, 154, 112);
                mix[i] = cell.GetComponent<Image>();
                Icon(cell, materials[i], -29, 0, 73);
                amounts[i] = Label(cell, "", 39, 0, 66, 29, paper);
            }
            var reset = Control(board, "Vaciar", -9, -340, 264, 82, slot, Reset);
            clear = reset.GetComponent<Button>();
            Label(reset, "VACIAR LONA", 0, 0, 254, 28, paper);

            rows = new Image[mat.RecipeCount];
            flags = new Image[rows.Length];
            costs = new Text[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                var recipe = mat.RecipeAt(i);
                var row = Control(board, recipe.Id, 617, 260 - 120 * i, 488, 110, slot, () => Choose(recipe));
                rows[i] = row.GetComponent<Image>();
                flags[i] = Bar(row, -240, 0, 8, 110, gold);
                Icon(row, recipe.Output.Item, -171, 0, 88);
                Label(row, Product(recipe), 55, 23, 326, 35, paper, false, TextAnchor.MiddleLeft);
                costs[i] = Label(row, Cost(recipe), 55, -23, 326, 26, quiet, false, TextAnchor.MiddleLeft);
            }
            var submit = Control(board, "Fabricar", 617, -349, 488, 110, gold, Craft);
            make = submit.GetComponent<Button>();
            makeLabel = Label(submit, "FABRICAR", 0, 0, 480, 44, ink, true);
        }

        internal void Fit()
        {
            Vector2 size = root.rect.size;
            float scale = Mathf.Min(size.x / 1820, size.y / 960);
            if (!Mathf.Approximately(board.localScale.x, scale)) board.localScale = Vector3.one * scale;
        }

        internal void Open()
        {
            Fit();
            modal.gameObject.SetActive(true);
            backdrop.Capture(Camera.main);
            modal.SetAsLastSibling();
            Choose(mat.Suggested ?? mat.RecipeAt(0));
            suggestion = true;
        }

        internal void Close()
        {
            mat.Clear();
            if (modal != null) modal.gameObject.SetActive(false);
        }

        void Reset() => Choose(null);

        void Choose(Recipe recipe)
        {
            suggestion = false;
            focus = recipe;
            mat.Select(recipe);
            Refresh();
        }

        internal bool ChangeSelection(ItemId item, bool remove)
        {
            if (remove && mat[item] == 0) return false;
            if (!remove && pack[item] == 0)
            {
                status.text = "Sin existencias · " + names[(int)item];
                return false;
            }
            // Starting a manual mix replaces the suggestion shown on opening.
            if (suggestion && !remove) mat.Clear();
            suggestion = false;
            if (!(remove ? mat.Remove(item) : mat.Add(item))) return false;
            focus = mat.Match;
            if (focus == null && mat.Total > 0)
                for (int i = 0; i < mat.RecipeCount; i++)
                    if (mat.Compatible(mat.RecipeAt(i))) { focus = mat.RecipeAt(i); break; }
            Refresh();
            return true;
        }

        void Craft()
        {
            var recipe = mat.Match;
            if (recipe == null || !mat.TryCraft()) { Refresh(); return; }
            suggestion = false;
            focus = null;
            changed();
            Refresh();
            title.text = Product(recipe).ToUpperInvariant();
            ShowItem(result, recipe.Output.Item);
            result.gameObject.SetActive(true);
            status.rectTransform.anchoredPosition = new Vector2(-9, -117);
            status.text = "Fabricado  +1   ·   En mochila  " + pack[recipe.Output.Item];
        }

        internal void Refresh()
        {
            int shown = 0;
            foreach (var item in materials)
                if (mat[item] > 0 || (focus != null && focus.Inputs[item] > 0)) shown++;
            int index = 0;
            for (int i = 0; i < materials.Length; i++)
            {
                var item = materials[i];
                int quantity = mat[item], required = focus?.Inputs[item] ?? 0;
                stock[i].text = pack[item].ToString();
                stock[i].color = pack[item] > 0 ? gold : quiet;
                objects[i].color = pack[item] > 0 ? Color.white : new Color(1, 1, 1, .44f);
                stacks[i].color = quantity > 0 ? selected : slot;
                mix[i].gameObject.SetActive(quantity > 0 || required > 0);
                if (!mix[i].gameObject.activeSelf) continue;
                int count = shown <= 3 ? shown : Mathf.Min(3, shown - index / 3 * 3);
                mix[i].rectTransform.anchoredPosition = new Vector2(-9 + (index % 3 - (count - 1) * .5f) * 172,
                    -214 + (shown > 3 && index < 3 ? 127 : 0));
                amounts[i].text = required > 0 ? $"{quantity}/{required}" : "×" + quantity;
                amounts[i].color = quantity < required ? gold : paper;
                index++;
            }
            for (int i = 0; i < gear.Length; i++)
            {
                bool held = pack.Equipped == gear[i];
                gearLabels[i].text = shortNames[i] + (held ? "  •" : "  " + pack[gear[i]]);
                gearLabels[i].color = held ? gold : pack[gear[i]] > 0 ? paper : quiet;
            }
            for (int i = 0; i < rows.Length; i++)
            {
                var recipe = mat.RecipeAt(i);
                rows[i].color = recipe == focus ? selected : slot;
                flags[i].enabled = recipe == focus;
                costs[i].color = recipe == focus ? paper : quiet;
            }
            clear.interactable = shown > 0;
            title.text = focus == null ? "MEZCLA LIBRE" : Product(focus).ToUpperInvariant();
            result.gameObject.SetActive(focus != null);
            if (focus != null) ShowItem(result, focus.Output.Item);
            status.rectTransform.anchoredPosition = new Vector2(-9, focus == null ? 66 : -117);
            status.text = Reason();
            make.interactable = mat.CanCraft;
            make.targetGraphic.color = make.interactable ? gold : new Color32(66, 70, 53, 255);
            makeLabel.color = make.interactable ? ink : quiet;
        }

        string Reason()
        {
            if (focus == null) return mat.Total == 0 ? "Elige materiales o una receta" : "Combinación desconocida";
            var product = focus.Output.Item;
            if (pack[product] >= pack.Limits[product])
                return pack.Limits[product] == 1 ? "Ya tienes este objeto" : "Sin espacio en la mochila";
            if (mat.CanCraft) return "Listo para fabricar";
            foreach (var item in materials)
            {
                int missing = focus.Inputs[item] - pack[item];
                if (missing > 0) return "Falta en mochila · " + names[(int)item] + " ×" + missing;
            }
            return "Añade los materiales que faltan";
        }

        static string Product(Recipe recipe)
        {
            switch (recipe.Output.Item)
            {
                case ItemId.Cord: return "Cordel vegetal";
                case ItemId.StoneAxe: return "Hacha de piedra";
                case ItemId.Spear: return "Lanza simple";
                case ItemId.Torch: return "Antorcha";
                default: return "Mango reforzado";
            }
        }

        static string Cost(Recipe recipe)
        {
            string text = "";
            foreach (var item in materials)
            {
                int n = recipe.Inputs[item];
                if (n == 0) continue;
                if (text.Length > 0) text += " · ";
                text += n == 1 ? names[(int)item] : $"{n} {names[(int)item].ToLowerInvariant()}s";
            }
            return text;
        }

        void Heading(float left, string text, float width)
        {
            Bar(board, left + width / 2, 343, width, 2, edge);
            Bar(board, left + 40, 343, 80, 5, gold);
            Label(board, text, left + width / 2, 393, width, 48, paper, true, TextAnchor.MiddleLeft);
        }

        void ToggleGear(ItemId item)
        {
            if (!pack.Equip(pack.Equipped == item ? (ItemId?)null : item))
            {
                status.text = "Fabrica este objeto primero";
                return;
            }
            changed();
            Refresh();
            status.text = !pack.Equipped.HasValue ? "Guardado" : item == ItemId.Torch ?
                $"Antorcha · {Mathf.CeilToInt(pack.Fuel)} s · Usa el encendedor" : names[(int)item] + " en mano";
        }

        RectTransform Stack(RectTransform parent, ItemId item, bool remove, float x, float y, float w, float h)
        {
            var rect = Control(parent, (remove ? "Quitar " : "Añadir ") + item, x, y, w, h, slot, null);
            var press = rect.gameObject.AddComponent<MatStackButton>();
            press.Panel = this;
            press.Item = item;
            press.Remove = remove;
            rect.GetComponent<Button>().onClick.AddListener(press.Click);
            return rect;
        }

        static RectTransform Control(RectTransform parent, string name, float x, float y, float w, float h,
            Color color, UnityAction click)
        {
            var rect = Rect(parent, name, x, y, w, h);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = color;
            bg.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = colors.disabledColor = Color.white;
            colors.pressedColor = new Color(.73f, .72f, .62f);
            colors.fadeDuration = .06f;
            button.colors = colors;
            if (click != null) button.onClick.AddListener(click);
            Bar(rect, 0, (h - 2) / 2, w, 2, edge);
            Bar(rect, 0, (2 - h) / 2, w, 2, edge);
            return rect;
        }

        static RectTransform Rect(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = center;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        static Image Bar(RectTransform parent, float x, float y, float w, float h, Color color)
        {
            var bar = Rect(parent, "Detalle", x, y, w, h).gameObject.AddComponent<Image>();
            bar.raycastTarget = false;
            bar.color = color;
            return bar;
        }

        static RawImage Texture(RectTransform parent, Texture2D texture, float x, float y, float w, float h)
        {
            var image = Rect(parent, texture.name, x, y, w, h).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        RawImage Icon(RectTransform parent, ItemId item, float x, float y, float size)
        {
            var image = Texture(parent, atlas, x, y, size, size);
            ShowItem(image, item);
            return image;
        }

        static void ShowItem(RawImage image, ItemId item)
        {
            var torch = image.GetComponentInChildren<SiteIcon>(true);
            image.enabled = item != ItemId.Torch;
            if (torch != null) torch.gameObject.SetActive(!image.enabled);
            if (!image.enabled)
            {
                if (torch == null)
                {
                    var rect = Rect(image.rectTransform, "Antorcha", 0, 0, image.rectTransform.sizeDelta.x, image.rectTransform.sizeDelta.y);
                    rect.gameObject.AddComponent<CanvasRenderer>();
                    torch = rect.gameObject.AddComponent<SiteIcon>();
                    torch.Show(SiteIcon.Symbol.Torch);
                    torch.raycastTarget = false;
                    torch.color = gold;
                }
                return;
            }
            int tile = tiles[(int)item];
            image.uvRect = new Rect(tile % 4 * .25f + .002f, tile < 4 ? .504f : .004f, .246f, .492f);
        }

        Text Label(RectTransform parent, string value, float x, float y, float width, int size, Color color,
            bool header = false, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var text = Rect(parent, "Texto", x, y, width, size * 1.55f).gameObject.AddComponent<Text>();
            text.font = header ? stencil : condensed;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }
    }
}
