using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Abilities: a new category of action, distinct from a unit's weapon/racial Attack Menu
    /// moves, its class's Cards, and the generic Actions ("Pick Up") slot - something a unit just
    /// HAS, granted innately by its Rank, Race, or (once a stable per-unit identity exists beyond
    /// its C# type) its own individual Id, rather than drawn from a hand or equipped. Reuses
    /// Combat.Move for the actual cost/range/effect data (same as a racial move or a specially-
    /// flagged SpellCard already does for Blink/Tame Beast/Place Trap/Reshuffle) rather than
    /// inventing a parallel data shape - an ability's "kind" is still just a Move.Is* flag, kept
    /// OUT of AvailableMovesWithSource/the Attack Menu/AttackResolver the same way those are,
    /// handled directly by Game1 (CastSummonPortal) since it needs targeting/world-state access
    /// Move alone can't provide. GetAbilitiesFor(unit) is the one place every granting rule lives,
    /// so a future Race- or unit-specific ability just adds another check there, not a new system.
    /// </summary>
    public static class AbilityCatalog
    {
        /// <summary>
        /// First ability, on request: granted to every Elite- or Hero-rank unit (the 4 Apprentice
        /// heroes are Elite - see Units.Heroes.* constructors/UnitRank - plus any future named
        /// Hero-rank character). Conjures a Generic Portal nearby - same mechanics, cost, and
        /// range as Phase 1 of CastSummon (2 AP/5 MP, Game1.GenericPortalPlacementRange tiles) -
        /// but as its OWN standalone action, not tied to summoning a creature in the same breath.
        /// Game1.PlayerHasActiveGenericPortal/GetGenericPortalSurcharge both key off ANY living
        /// Portal owned by the caster, regardless of which path created it, so a portal placed
        /// via this ability already waives the normal summon-a-creature surcharge for free - no
        /// extra plumbing needed for that half of the request.
        /// </summary>
        public static readonly Move SummonPortal = new Move(
            "Summon Portal", "Conjures a Generic Portal nearby, so creatures can be summoned without paying the usual portal surcharge.",
            apCost: 2, mpCost: 5, range: 0, baseAccuracy: 1f, baseDamage: 0, isSummonPortal: true);

        /// <summary>
        /// Moved here from Combat.RaceAttacks' innate-move list, on request: an Aetherfluff
        /// Beetle's Consume only ever does anything while it's standing on a grass tile, so it
        /// fits the Ability shape (something a unit just HAS, shown only when it can currently be
        /// used) better than an always-present Attack Menu entry that's a no-op everywhere else.
        /// Still handled by Game1.ExecuteConsume via Move.IsConsume, unchanged - eats the grass
        /// object off the caster's own tile (range 0, no targeting) and drops a Mana Powder item.
        /// </summary>
        public static readonly Move ConsumeGrass = new Move(
            "Consume Grass", "Eats the grass beneath it, leaving a pinch of Mana Powder behind.",
            apCost: 1, mpCost: 0, range: 0, baseAccuracy: 1f, baseDamage: 0, isConsume: true);

        /// <summary>
        /// Every ability `unit` currently has access to RIGHT NOW - by Rank (Elite/Hero get
        /// Summon Portal) and, for Consume Grass specifically, by Race AND whether `standingOnGrass`
        /// is true this instant (computed by the caller - Game1.OpenAbilitiesMenu/
        /// Combat.TurnMenuBuilder.Build - since AbilityCatalog has no map/tile access of its own).
        /// A future pass can add further Race- or unit-specific grants here too without changing
        /// how any of this is consumed elsewhere.
        /// </summary>
        public static List<Move> GetAbilitiesFor(BaseUnit unit, bool standingOnGrass = false) =>
            GetAbilitiesWithSourceFor(unit, standingOnGrass).Select(entry => entry.Ability).ToList();

        /// <summary>Same as GetAbilitiesFor, paired with what grants each one (shown in the unit inspect panel).</summary>
        public static List<(Move Ability, AbilitySource Source)> GetAbilitiesWithSourceFor(BaseUnit unit, bool standingOnGrass = false)
        {
            var abilities = new List<(Move, AbilitySource)>();

            if (unit.Rank == UnitRank.Elite || unit.Rank == UnitRank.Hero)
                abilities.Add((SummonPortal, AbilitySource.Rank));

            if (unit.Race == Race.AetherfluffBeetle && standingOnGrass)
                abilities.Add((ConsumeGrass, AbilitySource.Race));

            return abilities;
        }
    }

    /// <summary>What grants an ability: the unit's Race or its Rank.</summary>
    public enum AbilitySource
    {
        Race,
        Rank,
    }
}
