using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Dusk Roachlin Priest summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class DuskRoachlinPriest : BaseUnit
    {
        public DuskRoachlinPriest(Vector2 position = default)
            : base("Dusk Roachlin Priest", maxHP: 18, speed: 5, race: Race.DuskRoachlinPriest, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Roachlin"); // Roachlin type (its Race is its own creature id) - not a Beast; can still use item Actions
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet
            Strength = 4;      // "Attack" on the card
            Intelligence = 11;
            Defense = 5;
            Resistance = 10;
            Accuracy = 7;
            Evasion = 6;
            // plentiful MP, on request - Chitin Ward costs 5 MP per heal and summons don't regenerate MP.
            MaxMP = 30;
            CurrentMP = 30;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Shadow Weave, via RaceAttacks), not weapons or cards.
        }
    }
}
