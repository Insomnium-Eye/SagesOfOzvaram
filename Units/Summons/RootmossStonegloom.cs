using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Rootmoss Stonegloom summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class RootmossStonegloom : BaseUnit
    {
        public RootmossStonegloom(Vector2 position = default)
            : base("Rootmoss Stonegloom", maxHP: 30, speed: 3, race: Race.RootmossStonegloom, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Herbivore;
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet
            Strength = 9;      // "Attack" on the card - Stone Slam now scales 1:1 with this (on request); unchanged number, old baseDamage-5/STR-2.25 formula landed on the same 9
            Intelligence = 3;
            Defense = 12;
            Resistance = 7;
            Accuracy = 6;
            Evasion = 3;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Stone Slam, via RaceAttacks), not weapons or cards.
        }
    }
}
