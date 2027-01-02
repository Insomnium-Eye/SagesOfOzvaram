using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Aetherfluff Beetle summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class AetherfluffBeetle : BaseUnit
    {
        public AetherfluffBeetle(Vector2 position = default)
            : base("Aetherfluff Beetle", maxHP: 10, speed: 5, race: Race.AetherfluffBeetle, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Herbivore;
            SpriteAssetPath = "imgs/sprites/units/Beasts/AetherfluffBeetle/AetherfluffBeetle_Sprite_1";
            Strength = 0;      // "Attack" on the card
            Intelligence = 2;
            Defense = 4;
            Resistance = 4;
            Accuracy = 5;
            Evasion = 8;
            // Mana aura - see BaseUnit.ManaAuraRange/Game1.ApplyManaAuras: at the start of every
            // OTHER unit's turn, everything within 4 tiles of this beetle restores 5 MP,
            // regardless of team.
            ManaAuraRange = 4;
            ManaAuraAmount = 5;
            // a deep MP pool to match its mana theme (on request) - also what makes Mana Burn worth casting on it.
            MaxMP = 25;
            CurrentMP = 25;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Nudge, via RaceAttacks), not weapons or cards.
        }
    }
}
