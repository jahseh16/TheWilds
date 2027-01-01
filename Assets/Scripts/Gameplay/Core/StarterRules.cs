using static Wilds.Gameplay.ItemId;

namespace Wilds.Gameplay
{
    // Playable data for headless tests and initial balancing before authoring Unity assets.
    public static class StarterRules
    {
        static ItemAmount Of(ItemId item, int count = 1) => new ItemAmount(item, count);

        public static readonly ItemSet Limits = new ItemSet(
            Of(Stick, 10), Of(Stone, 5), Of(Leaf, 40), Of(Sap, 10), Of(Cord, 10),
            Of(Spear), Of(StoneAxe), Of(ReinforcedAxe), Of(Lighter), Of(Torch));

        public static readonly Recipe SimpleSpear = new Recipe("spear", Of(Spear), Of(Stick, 2));
        public static readonly Recipe PlantCord = new Recipe("plant-cord", Of(Cord), Of(Leaf, 4));
        public static readonly Recipe Axe = new Recipe("stone-axe", Of(StoneAxe), Of(Stick), Of(Stone), Of(Cord));
        public static readonly Recipe Reinforce = new Recipe("reinforced-handle", Of(ReinforcedAxe),
            Of(StoneAxe), Of(Sap), Of(Cord));

        public static readonly Recipe HandTorch = new Recipe("hand-torch", Of(Torch), Of(Stick), Of(Leaf, 3), Of(Cord));
        public const int TorchSeconds = 180;
        public const int CampfireSeconds = 120;
        public const int FirePitSeconds = 300;
        public const int SecondsPerLeaf = 15;

        public static int InitialFuel(Blueprint plan) =>
            plan.Id == Campfire.Id ? CampfireSeconds : plan.Id == FirePit.Id ? FirePitSeconds : 0;

        public static readonly Blueprint Campfire = new Blueprint("campfire", 12, 0.15f, Of(Stick, 2), Of(Leaf, 7));
        public static readonly Blueprint Shelter = new Blueprint("leaf-shelter", 18, 0.35f, Of(Stick, 8), Of(Leaf, 12));
        public static readonly Blueprint Fence = new Blueprint("stick-fence", 18, 0.35f, Of(Stick, 4));
        // Existing 3 m grid foundation, now affordable in two trips with shoulder slots.
        public static readonly Blueprint Foundation = new Blueprint("foundation", 21, 0.7f, Of(Log, 4));
        public static readonly Blueprint Cabin = new Blueprint("cabin", 18, 0.35f, Of(Log, 12));
        public static readonly Blueprint FirePit = new Blueprint("fire-pit", 12, 0.15f,
            Of(Stick, 4), Of(Stone, 8), Of(Leaf, 7));
    }
}
