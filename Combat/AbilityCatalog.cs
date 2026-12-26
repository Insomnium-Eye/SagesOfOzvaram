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
        /// The Dusk Roachlin Priest's unique heal ability, on request ("give it a unique heal
        /// ABILITY, which allows it to target an ally, and heal it. Roachlin type units get
        /// healed for TWICE the ammount. Scaless off INT, and costs MP"). Shaped exactly like
        /// Tez's Mercy/Mercy Reach (Move.IsTargetedHeal: Heals, TargetsAllies, Range &gt; 0, no
        /// BaseDamage) so it runs through that same proven Game1.CastTargetedHeal/
        /// ExecuteTargetedHeal ally-targeting path with zero new targeting code - just reached
        /// from the Abilities menu instead of a SpellCard, since the Priest (HeroClass.None) has
        /// no deck/hand of its own. HealsDoubleForType "Roachlin" is the new double-healing rule
        /// (see Combat.Healing.GetAmount) - matches both this unit's own Type (ExtraTypes.Add
        /// "Roachlin") and the plain Dusk Roachlin's (Race.Roachlin.DisplayName() == "Roachlin").
        /// Typed Dark (not Light, like every other heal) to match Shadow Weave's own school -
        /// the Priest mends wounds with the same shadow magic it attacks with.
        /// </summary>
        public static readonly Move ChitinWard = new Move(
            "Chitin Ward", "Knits an ally's wounds shut with living shadow - roachlin kin mend twice as deep.",
            apCost: 1, mpCost: 5, range: 4, baseAccuracy: 1f, baseDamage: 0,
            healFlat: 4, targetsAllies: true)
            { HealType = DamageType.Dark, HealIntelligenceDivisor = 2.5f, HealsDoubleForType = "Roachlin" };

        /// <summary>
        /// The Mireback Slogger's unique defensive ability, on request: "turns it into a wall,
        /// granting it 99% damage reduction from all sources, but making it immobile, until the
        /// start of its next turn. Has a 2 turn cooldown." No targeting needed (always self) -
        /// handled by Game1.ExecuteBulwark, which builds the "Bulwark" StatusEffect directly
        /// (StatusEffect.DamageTakenReductionPercent = 0.99f for the damage reduction - the same
        /// generic "strongest active reduction, capped at 100%" field Guarded/Shield Wall's own
        /// "Shielded" copy already use - and PreventsMovement = true for the immobility, the same
        /// field Snared/Root already use) rather than routing through Move's own buff fields, since
        /// an Ability has no generic self-buff path (Combat.SpellCaster.CastSelfUtility) to reuse -
        /// that's only ever reached from the Attack Menu/Cards. The 2-turn cooldown is new -
        /// BaseUnit.BulwarkCooldownRemaining, the first cooldown field for anything besides Break
        /// Stun, ticked the same way (TurnSystem.OnUnitTurnStart) and checked by Game1.ExecuteBulwark
        /// before letting the ability fire again.
        /// </summary>
        public static readonly Move Bulwark = new Move(
            "Bulwark", "Locks into an immovable stance, shrugging off nearly everything thrown at it until its next turn.",
            apCost: 1, mpCost: 0, range: 0, baseAccuracy: 1f, baseDamage: 0, isBulwark: true);

        /// <summary>
        /// The Gloamraven Ossuary's signature ability, on request (Height &amp; Flight's Grab
        /// kit - see the GDD). No accuracy roll (guaranteed once in range) and no fixed AP cost -
        /// `apCost: 1` here is just the floor for the menu's own affordability check
        /// (TurnMenuBuilder); the REAL cost, scaled by the height difference between the Ossuary
        /// and whichever target is actually picked, is computed in Game1.ExecuteGrab. Targets any
        /// OTHER living unit within Range via the same ally-targeting-step shape IsBeastBond/
        /// IsTargetedHeal already use (Game1.CastGrab/ExecuteGrab), not AttackResolver.
        /// </summary>
        public static readonly Move Grab = new Move(
            "Grab", "Swoops down and seizes a target in its talons, carrying it aloft to drop.",
            apCost: 1, mpCost: 0, range: 2, baseAccuracy: 1f, baseDamage: 0, isGrab: true);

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

            if (unit.Race == Race.DuskRoachlinPriest)
                abilities.Add((ChitinWard, AbilitySource.Race));

            if (unit.Race == Race.MirebackSlogger)
                abilities.Add((Bulwark, AbilitySource.Race));

            if (unit.Race == Race.GloamravenOssuary)
                abilities.Add((Grab, AbilitySource.Race));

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
