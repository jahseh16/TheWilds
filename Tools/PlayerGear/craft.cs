tap("stone-axe"); tap("Fabricar");
if (!pack.CanChop) throw new System.Exception("Axe");
tap("spear"); tap("Fabricar");
if (pack.Damage != 20) throw new System.Exception("Spear");
tap("hand-torch"); tap("Fabricar");
tap("Equipar StoneAxe"); tap("Cerrar");
if (!pack.CanChop || pack[Wilds.Gameplay.ItemId.Torch] != 1) throw new System.Exception("Equipment");
return "Raycasts OK, "+pack.Equipped+" Lighter "+pack.LighterOn;
