using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Siltfin Mawpike summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class SiltfinMawpike : BaseUnit
    {
        public SiltfinMawpike(Vector2 position = default)
            : base("Siltfin Mawpike", maxHP: 16, speed: 8, race: Race.SiltfinMawpike, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Carnivore;
            AngerRange = 3;
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet
            Strength = 8;      // "Attack" on the card - Snap Bite now scales 1:1 with this (on request)
            Intelligence = 3;
            Defense = 6;
            Resistance = 5;
            Accuracy = 8;
            Evasion = 6;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Snap Bite, via RaceAttacks), not weapons or cards.

            // Land/water-dependent stats and Stealth, on request - see BaseUnit.IsAmphibious/
            // Game1.ApplyAmphibiousTerrainEffects. These Speed/Accuracy/Evasion fields above are
            // the baseline both the land penalty and the water bonus swing away from.
            IsAmphibious = true;
        }
    }
}
