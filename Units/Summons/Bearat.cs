using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Bearat summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class Bearat : BaseUnit
    {
        public Bearat(Vector2 position = default)
            : base("Bearat", maxHP: 24, speed: 6, race: Race.Bearat, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Carnivore;
            AngerRange = 3;
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet
            Strength = 18;     // "Attack" on the card - Maul scales 1:1 with this; raised from 11, on request ("Maul deals very little damage... should be much higher, as this should be a simple 'attack' summon")
            Intelligence = 2;
            Defense = 9;
            Resistance = 4;
            Accuracy = 7;
            Evasion = 5;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Maul, via RaceAttacks), not weapons or cards.
        }
    }
}
