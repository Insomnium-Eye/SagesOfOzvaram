using System.Collections.Generic;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Which cards have actually been play-tested, by Name (stable even when a card's numeric Id
    /// shifts due to the catalog changing - see SpellCard/SummonCard.Id's own doc comment on that
    /// instability). This is plain source data, not runtime state - when the user reports a card
    /// as tested, its name gets added here and the game rebuilt, so "tested" status survives
    /// every relaunch across a long testing session instead of resetting each time. Read via
    /// SpellCard.Tested/SummonCard.Tested; only Combat.TestMode (the deck-ordering logic) and the
    /// card UI (an indicator) should ever need to check it directly.
    /// </summary>
    public static class TestedCards
    {
        public static readonly HashSet<string> Names = new HashSet<string>
        {
            // Add a card's exact Name here once the user confirms they've tested it.
            "Arcane Bolt", // reported as "Arcane Missile" - that's the Wand's weapon move, not a card; this is the actual SpellCard being tested
            "Meditate",
            "Forced Sleep",
            "Second Wind",
            "Conjure Potions",
            "Brace",
            "Dusk Roachlin",
            "Rally Cry",
            "Steady Hands",
            "Bandage Wound",
            "Place Trap",
            "Eagle Eye",
            "Tame Beast",
            "Multi-Shot",
            "Piercing Shot",
            "Explosive Trap",
            "Camouflage",
            "Beast Bond",
            "Hunter's Mark",
            "Disengage",
            "Arrow Rain",
            "Net Shot",
            "Tez's Mercy",
            "Clear Mind",
            "Minor Cleanse",
            "Radiant Bolt",
            "Blessing of Light",
            "Hallowed Ward",
            "Tez's Vigil",
            "Dawnfire Smite",
            "Mercy Reach",
            "Dawn and Dusk",
            "Consecration",
            "Guardian Step",
            "Divine Rebuke",
            "Halo of Tez",
            "Sanctified Prelude",
            "Sunflare Touch",
            "Poison Shot", // reported as "Poison arrow" - the card's own name is "Poison Shot"
            "Track",
            "Vital Shot",
            "Mana Shield",
            "Blink",
            "Flame Burst",
            "Ice Spike",
            "Enchant Weapon",
            "Frost Nova",
            "Fireball",
            "Arcane Shield",
            "Chain Lightning",
            "Stilled Tongue",
            "Teleport Strike",
            "Mana Burn",
            "Arcane Barrage",
            "Arcane Orb",
            "Taunt",
            "Bodyguard", // reported as "Body Guard" - the card's own name is "Bodyguard"
            "Rage",
            "Mighty Slash",
            "Challenging Roar",
            "Last Stand",
            "Juggernaut's Resolve",
            "Whirlwind",
            "Shield Wall",
            "Execute",
            "Charge",
            "Battle Cry",
            "Counter Stance",
            "Disarm",
            "Iron Will",
            "Aetherfluff Beetle",
            "Dusk Roachlin Priest",
            "Bearat",
            "Mireback Slogger",
            "Lanternmoth Cinderwing",
            "Brambleboar",
            "Gloamraven Ossuary",
            "Siltfin Mawpike",
            "Rootmoss Stonegloom",
        };
    }
}
