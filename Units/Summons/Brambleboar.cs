using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Brambleboar summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// </summary>
    public class Brambleboar : BaseUnit
    {
        public Brambleboar(Vector2 position = default)
            : base("Brambleboar", maxHP: 10, speed: 10, race: Race.Brambleboar, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Beast"); // animal - no item Actions (Pick Up)
            Diet = Diet.Omnivore;
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet

            // Reworked on request: "a fast unit with a very low damaging attack... It should be
            // easy to kill." Speed raised 6 -> 10 (the fastest creature in the roster, ahead of
            // the Dusk Roachlin's own 9); Strength lowered 10 -> 3 so Gore's existing flat 1:1
            // scaling now deals very little; HP/Defense/Resistance all lowered so it goes down
            // fast too.
            Strength = 3;      // "Attack" on the card - Gore still scales 1:1 with this
            Intelligence = 2;
            Defense = 3;
            Resistance = 3;
            Accuracy = 7;
            Evasion = 5;
            // No Inventory/EquippedWeapon - summons fight with their race's innate move only
            // (Gore, via RaceAttacks), not weapons or cards.

            // Bramble trail, on request - see BaseUnit.LeavesBrambleTrail/Game1.OnUnitEnteredTile.
            LeavesBrambleTrail = true;
        }
    }
}
