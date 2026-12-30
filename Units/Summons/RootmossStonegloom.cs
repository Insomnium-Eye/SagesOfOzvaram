using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Units.Summons
{
    /// <summary>
    /// Rootmoss Stonegloom summon unit - stats match its SummonCard (see Combat.SummonCatalog).
    /// Reworked on request into a Golem: a large, very slow stone creature that's hard to kill
    /// (high HP, DEF and RES). Fights with Golem Slam (melee, STR + DEF, likely stun) and
    /// Boulder Toss (4 tiles, ~60% hit, 20% stun) - see RaceAttacks.
    /// </summary>
    public class RootmossStonegloom : BaseUnit
    {
        public RootmossStonegloom(Vector2 position = default)
            : base("Rootmoss Stonegloom", maxHP: 45, speed: 1, race: Race.RootmossStonegloom, heroClass: HeroClass.None, rank: UnitRank.Normal, position)
        {
            Factions.Add(Faction.Wild);
            ExtraTypes.Add("Golem"); // new Type - stone, not an animal: no item Actions, drops no meat
            SpriteAssetPath = "imgs/sprites/units/Pawn_Sprite_1"; // placeholder - no unique art yet
            Strength = 9;
            Intelligence = 3;
            Defense = 16;
            Resistance = 14;
            Accuracy = 6;
            Evasion = 2;
            // No Inventory/EquippedWeapon - fights with its race's innate moves only (RaceAttacks).
        }
    }
}
