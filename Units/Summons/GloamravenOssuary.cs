using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Gloamraven Ossuary summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class GloamravenOssuary : BaseUnit
    {
        public GloamravenOssuary(Vector2 position = default)
            : base("Gloamraven Ossuary", maxHP: 14, speed: 9, race: Race.GloamravenOssuary, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Carnivore;
            AngerRange = 3;
            SpriteAssetPath = "imgs/sprites/units/Beasts/GloamravenOssuary/GloamravenOssuary_Sprite_1"; // AI placeholder art (crow), watermarked
            Strength = 7;      // "Attack" on the card - Precision Strike now scales 1:1 with this (on request)
            Intelligence = 6;
            Defense = 5;
            Resistance = 6;
            Accuracy = 10;
            Evasion = 8;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Precision Strike, via RaceAttacks), not weapons or cards.
            CanFly = true; // Height & Flight, on request: the first flying unit - see Game1's Ascend/Descend turn-menu options.
        }
    }
}
