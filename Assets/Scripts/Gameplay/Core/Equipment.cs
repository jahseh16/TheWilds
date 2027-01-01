namespace Wilds.Gameplay
{
    public sealed partial class InventoryState
    {
        public ItemId? Equipped { get; private set; }
        public bool LighterOn { get; private set; }
        public bool TorchLit { get; private set; }
        public float Fuel { get; private set; }
        public int TorchStage => Fuel > StarterRules.TorchSeconds * 2 / 3f ? 0 :
            Fuel > StarterRules.TorchSeconds / 3f ? 1 : 2;
        public int Damage => Equipped == ItemId.Spear ? 20 : !CanChop ? 8 :
            Equipped == ItemId.ReinforcedAxe ? 35 : 25;

        void Received(ItemId item)
        {
            if (item == ItemId.Torch) Fuel = StarterRules.TorchSeconds;
            if (HandItem(item)) Equip(item);
        }

        static bool HandItem(ItemId item) => item == ItemId.Spear || item == ItemId.Torch ||
            item == ItemId.StoneAxe || item == ItemId.ReinforcedAxe;

        public bool Equip(ItemId? item)
        {
            if (item.HasValue && (!HandItem(item.Value) || this[item.Value] == 0)) return false;
            Equipped = item;
            if (item != ItemId.Torch) TorchLit = false;
            else if (LighterOn && !Shoulders.IsLoaded) TorchLit = true;
            return true;
        }

        public bool ToggleLighter()
        {
            if (Shoulders.IsLoaded || this[ItemId.Lighter] == 0) return false;
            LighterOn = !LighterOn;
            if (LighterOn && Equipped == ItemId.Torch) TorchLit = true;
            return true;
        }

        public void Extinguish() => LighterOn = TorchLit = false;

        // Only a burning torch consumes fuel. Putting it away saves its remaining charge.
        public bool Burn(float seconds)
        {
            if (Shoulders.IsLoaded) Extinguish();
            if (!TorchLit || !(seconds > 0)) return false;
            Fuel = System.Math.Max(0, Fuel - seconds);
            return Fuel == 0 && TryRemove(ItemId.Torch);
        }
    }
}
