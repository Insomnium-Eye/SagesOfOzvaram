using System;
using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// The "weapon" a slain enemy sometimes drops (10%, on request - see Game1's death sweep).
    /// It's only ever on the ground: picking it up (the normal Pick Up action) turns it into a
    /// random weapon relevant to the picker's class (RelevantWeapons), added to its inventory.
    /// </summary>
    public class WeaponCache : Item
    {
        public const float DropChance = 0.10f;

        public WeaponCache()
            : base("Weapon", "A dropped weapon. Whoever picks it up gets a random weapon suited to their class.")
        {
        }

        public override ItemCategory Category => ItemCategory.Weapon;

        /// <summary>Weapons each class can make use of (its starting kit's kinds, plus the Crossbow for the Hunter). Fresh instances each call.</summary>
        public static List<Weapon> RelevantWeapons(HeroClass heroClass) => heroClass switch
        {
            HeroClass.Sorcerer => new List<Weapon> { WeaponCatalog.Wand, WeaponCatalog.RhinewoodStaff, WeaponCatalog.Dagger, WeaponCatalog.GlassShield },
            HeroClass.Cleric => new List<Weapon> { WeaponCatalog.LightMace, WeaponCatalog.IronShield },
            HeroClass.Warrior => new List<Weapon> { WeaponCatalog.IronSword, WeaponCatalog.IronShield, WeaponCatalog.Dagger },
            HeroClass.Hunter => new List<Weapon> { WeaponCatalog.Longbow, WeaponCatalog.Crossbow, WeaponCatalog.FlintlockPistol, WeaponCatalog.Dagger },
            _ => new List<Weapon>(),
        };

        /// <summary>The relevant weapons `unit` still has room to carry.</summary>
        public static List<Weapon> CarryableFor(BaseUnit unit) =>
            RelevantWeapons(unit.Class).Where(unit.CanCarryWeapon).ToList();
    }
}
