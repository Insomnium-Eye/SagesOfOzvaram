using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Lanternmoth Cinderwing summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class LanternmothCinderwing : BaseUnit
    {
        public LanternmothCinderwing(Vector2 position = default)
            : base("Lanternmoth Cinderwing", maxHP: 12, speed: 7, race: Race.LanternmothCinderwing, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Herbivore;
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet
            Strength = 3;      // "Attack" on the card
            Intelligence = 8;
            Defense = 4;
            Resistance = 8;
            Accuracy = 7;
            Evasion = 7;
            // No Inventory/EquippedWeapon - summons fight with their race's innate moves only
            // (Cinder Dust/Ember Spray, via RaceAttacks), not weapons or cards.

            // Ally aura, on request ("implement its ability") - its own card text's "small
            // bursts of mana and calm to nearby allies," now also healing a small amount (on
            // request: "make it so that it also provides a small amount of healing"). See
            // BaseUnit.AllyAuraRange/Game1.ApplyAllyAuras. Mana/heal amounts deliberately small
            // (half the Aetherfluff Beetle's own pure-support 5 MP, since this unit splits its
            // role with a real attack now too); "calm" = a passive aggro reduction, confirmed
            // with the user as the mechanical reading, kept equally small since it fires every
            // single turn in the match, not just once like Clear Mind's own single cast.
            AllyAuraRange = 3;
            AllyAuraManaAmount = 3;
            AllyAuraHealAmount = 2;
            AllyAuraAggroReduction = 1;
        }
    }
}
