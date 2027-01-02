using System.Collections.Generic;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// A status duration set by its source and decided turn by turn: the effect always lasts
    /// GuaranteedTurns of the victim's own turns; after that, at the end of each of its turns, it
    /// continues with ContinueChance (0.5 = a coin flip), and never past MaxTurns. A fixed
    /// duration of N turns is GuaranteedTurns = MaxTurns = N.
    /// </summary>
    public class RollingDuration
    {
        public int GuaranteedTurns { get; init; } = 1;
        public int MaxTurns { get; init; } = 1;
        public float ContinueChance { get; init; }

        public static RollingDuration Fixed(int turns) => new RollingDuration { GuaranteedTurns = turns, MaxTurns = turns };

        public string Describe() => GuaranteedTurns >= MaxTurns
            ? $"{MaxTurns} turn{(MaxTurns == 1 ? "" : "s")}"
            : $"{GuaranteedTurns}-{MaxTurns} turns ({GuaranteedTurns} certain, then {ContinueChance * 100f:0}% each turn to last longer)";
    }

    /// <summary>Buff = positive (helps the affected unit); Affliction = negative (hurts it) - see BaseUnit.StatusEffects/Buffs/Afflictions.</summary>
    public enum StatusEffectType
    {
        Buff,
        Affliction,
        /// <summary>Neither helpful nor harmful on balance - an environmental state like Wet or Muddy. Not counted in BaseUnit.Buffs/Afflictions.</summary>
        Neutral,
    }

    /// <summary>
    /// WHEN a StatusEffect's own effect actually applies - on request, so buffs/afflictions can
    /// behave differently by type rather than every one being an ad hoc one-off:
    /// - Active: always on for as long as the effect is active - stat modifiers (StrengthBonus
    ///   etc.), CC (Stunned/Deep Sleep's RestrictsActions, PreventsMovement, ZeroesEvasion). No
    ///   TurnTrigger involved at all - TurnSystem never dispatches an Active effect.
    /// - StartOfTurn / EndOfTurn: ticks once per matching turn boundary (see
    ///   StatusEffectTurnTrigger for which boundary) - currently just DamagePercentMaxHPPerTick,
    ///   dispatched by TurnSystem.DispatchTimedEffects (StartOfTurn from OnUnitTurnStart, EndOfTurn
    ///   from NextUnit, right before the turn actually changes). The existing per-turn ticks that
    ///   predate this enum (HealPercentMaxHPPerTurn, GrowsOverTime's stack growth, the generic
    ///   TurnsRemaining countdown - all in BaseUnit.TickStatusEffects) are hardcoded to "start of
    ///   the affected unit's own turn" and were NOT migrated onto this enum - they keep working
    ///   exactly as before. This enum/TurnTrigger pair only drives NEW effects going forward
    ///   (DamagePercentMaxHPPerTick), not a retrofit of everything that already existed.
    /// </summary>
    public enum StatusEffectTiming
    {
        Active,
        StartOfTurn,
        EndOfTurn,
    }

    /// <summary>Which turn boundary a StartOfTurn/EndOfTurn StatusEffect ticks on - meaningless for an Active effect. See StatusEffectTiming.</summary>
    public enum StatusEffectTurnTrigger
    {
        /// <summary>The affected unit's own turn (e.g. Weak Bleed's end-of-turn %maxHP tick).</summary>
        AffectedUnitsTurn,
        /// <summary>One specific OTHER unit's turn - see StatusEffect.TriggerUnit.</summary>
        SpecificUnitsTurn,
        /// <summary>Any unit's turn OTHER than the affected unit's own.</summary>
        AnyOtherUnitsTurn,
        /// <summary>The very next turn to start/end, whoever's it is - a one-shot: TurnSystem.DispatchTimedEffects removes the effect right after it fires once, rather than matching again every subsequent turn.</summary>
        NextTurn,
    }

    /// <summary>
    /// A single active status effect on a unit - the one place stat bonuses, per-turn ticks, and
    /// "this unit can't act normally" menu restrictions all live, instead of being a separate ad
    /// hoc field/flag pair per effect scattered across BaseUnit (how Stun, Deep Sleep, Meditate,
    /// and the temporary stat buffs each used to be handled). A new effect just needs values for
    /// whichever fields it actually uses - see BaseUnit.ApplyStatusEffect/StatusEffects and
    /// Combat.SpellCaster for how these get created and applied.
    /// </summary>
    public class StatusEffect
    {
        public const string WetName = "Wet";
        public const string MuddyName = "Muddy";
        public const string AquaticSurgeName = "Aquatic Surge";
        public const string BeachedName = "Beached";
        public const string SubmergedName = "Submerged";

        /// <summary>
        /// Wet (from rain, on request): a Neutral status that can't be dispelled. Becoming Wet
        /// puts out any Burning, and a Wet unit can't catch fire. While Wet: Fire damage taken
        /// -30%, Electric damage taken +50%. `durationTurns` -1 (the default) = until the rain
        /// that caused it stops (Game1.OnRainWetnessDried removes only these, WeatherSystem.WetLingerTurns after the rain stops); &gt;0 = a fixed number
        /// of the unit's own turns (e.g. a future water spell), counted down like any other effect.
        /// </summary>
        public static StatusEffect CreateWet(int durationTurns = -1) => new StatusEffect
        {
            Name = WetName,
            TurnsRemaining = durationTurns,
            Type = StatusEffectType.Neutral,
            CannotBeDispelled = true,
            RemovesFamiliesOnApply = new[] { BurningFamily },
            BlocksFamilies = new[] { BurningFamily },
            DamageTypeTakenModifiers = new Dictionary<DamageType, float>
            {
                [DamageType.Fire] = -0.30f,
                [DamageType.Electric] = 0.50f,
            },
        };

        /// <summary>Muddy (standing on a Mud tile - see WeatherSystem.GroundIsMuddy): -3 Speed and -20% Evasion. Neutral, can't be dispelled; Game1 adds/removes it every frame based purely on where the unit is standing, so it never lingers off the mud.</summary>
        public static StatusEffect CreateMuddy() => new StatusEffect
        {
            Name = MuddyName,
            Type = StatusEffectType.Neutral,
            CannotBeDispelled = true,
            SpeedBonus = -3,
            EvasionReductionPercent = 0.20f,
        };

        /// <summary>
        /// On land, for a BaseUnit.IsAmphibious unit (on request, Siltfin Mawpike): -3 Speed, -3
        /// Accuracy, -2 Evasion. Same "purely positional, Game1 adds/removes it every frame" rule
        /// Muddy already uses (Game1.ApplyAmphibiousTerrainEffects) - mutually exclusive with
        /// CreateAquaticSurge, never both active at once.
        /// </summary>
        public static StatusEffect CreateBeached() => new StatusEffect
        {
            Name = BeachedName,
            Type = StatusEffectType.Neutral,
            CannotBeDispelled = true,
            SpeedBonus = -3,
            AccuracyBonus = -3,
            EvasionBonus = -2,
        };

        /// <summary>
        /// In water, for a BaseUnit.IsAmphibious unit (on request, Siltfin Mawpike): +3 Speed, +3
        /// Accuracy, +3 Evasion - the mirror-image buff to CreateBeached, same purely-positional
        /// per-frame rule (Game1.ApplyAmphibiousTerrainEffects). Stealth itself (CreateSubmerged)
        /// is a separate, turn-boundary-gated effect, not part of this one.
        /// </summary>
        public static StatusEffect CreateAquaticSurge() => new StatusEffect
        {
            Name = AquaticSurgeName,
            Type = StatusEffectType.Neutral,
            CannotBeDispelled = true,
            SpeedBonus = 3,
            AccuracyBonus = 3,
            EvasionBonus = 3,
        };

        /// <summary>
        /// Stealth granted by being in the water, for a BaseUnit.IsAmphibious unit (on request,
        /// Siltfin Mawpike) - same effect as "Weak Invisibility" (Camouflage), just its own
        /// distinct Name so Game1.ApplyAmphibiousTerrainEffects can tell "currently submerged and
        /// stealthed" apart from a separately-cast Weak Invisibility. Broken the instant the unit
        /// takes any non-Move/Guard action (BaseUnit.SpendAP's existing generic
        /// breaksInvisibility rule - "after it attacks, its stealth ends"), which also sets
        /// BaseUnit.StealthSuppressedUntilNextTurn so it doesn't just reappear next frame while
        /// still in the water - only TurnSystem.OnUnitTurnStart clears that suppression, "until
        /// the start of its next turn."
        /// </summary>
        public static StatusEffect CreateSubmerged() => new StatusEffect
        {
            Name = SubmergedName,
            Type = StatusEffectType.Buff,
            CannotBeDispelled = true,
            InvisibilityRevealRange = 3,
        };

        /// <summary>True = no dispel/cleanse effect may remove this (e.g. Wet, Muddy - they come from the environment, and go away when it changes). No cleanse spell exists yet; any future one must check this.</summary>
        public bool CannotBeDispelled;

        /// <summary>Per-DamageType multiplier on damage taken while this effect is active (e.g. Wet: Fire -0.30, Electric +0.50), applied in BaseUnit.TakeDamage BEFORE DEF/RES mitigation, same spot as a racial vulnerability. Several effects multiply together. Null = none.</summary>
        public Dictionary<DamageType, float> DamageTypeTakenModifiers;

        /// <summary>Per-DamageType multiplier on damage this unit DEALS while this effect is active (e.g. Sunflare Blessing: Fire +X%) - the dealing-side mirror of DamageTypeTakenModifiers, applied in Combat.AttackResolver.ResolveAgainst to the attacker's own hit, before the target's own TakeDamage (so the target's DEF/RES/vulnerabilities still apply normally on top). Several effects multiply together. Null = none.</summary>
        public Dictionary<DamageType, float> DamageTypeDealtModifiers;

        /// <summary>% EffectiveEvasion is multiplicatively reduced by while this effect is active (e.g. Muddy: 0.20 = -20%). Strongest active one wins, same rule as AccuracyReductionPercent.</summary>
        public float EvasionReductionPercent;

        /// <summary>Applying this effect first removes every active effect in these families (e.g. Wet removes Burning). See BaseUnit.ApplyStatusEffect.</summary>
        public string[] RemovesFamiliesOnApply;

        /// <summary>While this effect is active, no effect in these families can be applied (e.g. Wet blocks Burning). See BaseUnit.IsFamilyBlocked.</summary>
        public string[] BlocksFamilies;

        /// <summary>Family name shared by every Burning tier ("Weak Burning", "Minor Burning", ...) - see Family. Look Burning up by this (BaseUnit.GetStatusEffectByFamily/IsBurning), never by one tier's full Name, since the Name changes as it escalates.</summary>
        public const string BurningFamily = "Burning";

        /// <summary>Burning's flat per-tick damage by StatusRank (index = (int)rank): Weak 4, Minor 6, Moderate 8, Major 10, Severe 12.</summary>
        public static readonly int[] BurningDamageByRank = { 4, 6, 8, 10, 12 };

        /// <summary>How many of the burning unit's own end-of-turn ticks it spends at one tier before escalating to the next (Weak -> Minor -> ... -> Severe, which is the cap).</summary>
        public const int BurningEscalatesEveryTurns = 3;

        /// <summary>
        /// The one place Burning is put on a unit, so every source (Flame Burst/Fireball hits, a
        /// FlameTile, unit-to-unit spread) behaves identically. Units only - Trees/grass have
        /// their own separate fire handling in Game1.TickFireAndFlames.
        /// - Not already burning: applies a fresh Weak Burning lasting `durationTurns` (the
        ///   SOURCE decides the duration - e.g. Flame Burst 5, Fireball 3).
        /// - Already burning (any tier): ONLY the remaining duration is reset, to the longer of
        ///   what's left and `durationTurns` (so a shorter fire never cuts a longer burn short).
        ///   The current tier and its 3-turn escalation progress are kept untouched - re-applying
        ///   fire keeps a burn going longer, it doesn't speed up escalation.
        /// Damage, countdown and escalation all happen at the END of the burning unit's OWN turn
        /// (TurnSystem.DispatchTimedEffects), so a 5-turn Flame Burst burn = 3 Weak ticks, then
        /// escalates to Minor, then 2 Minor ticks, then expires.
        /// </summary>
        public static void ApplyOrRefreshBurning(BaseUnit target, int durationTurns, BaseUnit source, StatusRank rank = StatusRank.Weak)
        {
            if (target.IsFamilyBlocked(BurningFamily))
                return; // e.g. Wet - can't catch fire

            var existing = target.GetStatusEffectByFamily(BurningFamily);
            if (existing != null)
            {
                existing.TurnsRemaining = System.Math.Max(existing.TurnsRemaining, durationTurns);
                if (source != null)
                    existing.Source = source;
                // A hotter fire (e.g. Fireball's Moderate) raises a weaker burn to its rank.
                if (existing.Rank.HasValue && existing.Rank.Value < rank)
                {
                    existing.Rank = rank;
                    existing.TicksAtCurrentRank = 0;
                    existing.Name = $"{rank} {BurningFamily}";
                    existing.DamageFlatPerTick = BurningDamageByRank[(int)rank];
                }
                return;
            }

            target.ApplyStatusEffect(new StatusEffect
            {
                Name = $"{rank} {BurningFamily}",
                Family = BurningFamily,
                Type = StatusEffectType.Affliction,
                Timing = StatusEffectTiming.EndOfTurn,
                TurnTrigger = StatusEffectTurnTrigger.AffectedUnitsTurn,
                TurnsRemaining = durationTurns,
                CountsDownOnTick = true,
                Rank = rank,
                EscalatesEveryTurns = BurningEscalatesEveryTurns,
                DamageFlatByRank = BurningDamageByRank,
                DamageFlatPerTick = BurningDamageByRank[(int)rank],
                Source = source,
            });
        }

        /// <summary>Hard floor/ceiling for a rolled tile affliction (e.g. fire catching a unit next to flames).</summary>
        public const float TileAfflictionChanceMin = 0.05f;
        public const float TileAfflictionChanceMax = 0.95f;

        /// <summary>
        /// Chance (0-1) an affliction from a tile/object lands: a FLAT value that ignores the
        /// victim's DEF/RES (and there's no caster INT/STR), clamped to 5-95% for rolled
        /// chances. Guaranteed (100%) and impossible (0%) effects aren't rolls and pass through.
        /// </summary>
        public static float GetTileAfflictionChance(float baseChance) =>
            baseChance >= 1f || baseChance <= 0f ? baseChance
                : System.Math.Clamp(baseChance, TileAfflictionChanceMin, TileAfflictionChanceMax);

        // ------------------------------------------------------------ Silenced

        /// <summary>
        /// Silenced: no Spell/Summon Cards and no Abilities (Summon Portal, Consume Grass,
        /// ...). Syphon is physical and unaffected. Attacks - weapon, magic weapon or racial - and Items still work. No severity.
        /// Also breaks a channel. How long it lasts is up to the SOURCE (its RollingDuration -
        /// e.g. Stilled Tongue: 1 guaranteed turn, then coin flips up to 4).
        /// </summary>
        public const string SilencedName = "Silenced";

        public static StatusEffect CreateSilenced(BaseUnit source, RollingDuration duration) => new StatusEffect
        {
            Name = SilencedName,
            Type = StatusEffectType.Affliction,
            TurnsRemaining = -1, // ended by its RollingDuration, not a countdown
            Rolling = duration,
            Source = source,
        };

        /// <summary>Non-null = this effect's length is decided at the end of each of the victim's own turns by these rules, not by a TurnsRemaining countdown (see Game1.TickRollingDurations).</summary>
        public RollingDuration Rolling;

        /// <summary>How many of the victim's own turns this effect has lasted through so far (RollingDuration).</summary>
        public int TurnsServed;

        /// <summary>
        /// Set when a RollingDuration effect lands on the unit whose turn it currently is (e.g.
        /// a Cleric casting Dawn and Dusk on itself): the end of that partial turn doesn't count
        /// toward its duration (Game1.TickRollingDurations clears this instead).
        /// </summary>
        public bool SkipNextRollTick;

        // ------------------------------------------------------------ Toggle / heal aura

        /// <summary>Non-null = a toggle the unit can switch off for free from its normal turn menu (an option with this label - see Combat.TurnMenuBuilder). Unlike EndEffectLabel it doesn't restrict the turn. E.g. Halo of Tez: "End Halo of Tez".</summary>
        public string ToggleOffLabel;

        /// <summary>MP the unit pays at the start of each of its own turns to keep this going; if it can't, the effect ends. E.g. Halo of Tez: 1.</summary>
        public int UpkeepMP;

        /// <summary>&gt;0 = heal aura: at the start of each of the bearer's turns (after upkeep) every ally within this many tiles, the bearer included, heals HealAuraAmount (Game1.HealAura.cs).</summary>
        public int HealAuraRadius;
        public int HealAuraAmount;
        public DamageType? HealAuraType;

        /// <summary>Units this heal aura has already healed during the bearer's current turn cycle (reset at the start of each of the bearer's turns) - so one that passes by, or is passed by, is healed once per turn, not once per tile.</summary>
        public HashSet<BaseUnit> AuraTouchedThisTurn = new HashSet<BaseUnit>();

        // ------------------------------------------------------------ Shield Wall aura

        /// <summary>
        /// Bearer-side marker: &gt;0 = this effect is an active Shield Wall damage-reduction aura
        /// source (Move.IsShieldWallAura, Game1.ShieldWallAura.cs) - every living ally within this
        /// many tiles of the bearer, the bearer included, is granted a "Shielded" copy of
        /// ShieldWallReductionPercent (DamageTakenReductionPercent, above) for as long as they
        /// stay in range. Unlike HealAuraRadius this doesn't tick/pulse on a schedule - it simply
        /// lasts 1 turn (until the start of the bearer's own next turn) and is torn down
        /// explicitly by Game1.OnUnitTurnStartedShieldWallAura, not the generic TurnsRemaining
        /// countdown (TurnsRemaining is cosmetic here, same as a heal aura toggle's -1).
        /// </summary>
        public int ShieldWallAuraRadius;
        public float ShieldWallReductionPercent;

        /// <summary>Bearer-side: exactly which units currently hold a "Shielded" copy granted BY this aura source, so a unit leaving range (or the aura itself ending) revokes precisely this source's own copy, not some unrelated DamageTakenReductionPercent buff (e.g. Guarded) the unit might separately carry.</summary>
        public HashSet<BaseUnit> ShieldWallCurrentMembers = new HashSet<BaseUnit>();

        /// <summary>Recipient-side: which aura source (bearer) granted this unit's own "Shielded" copy, if any - set only by Game1.ShieldWallAura.cs, so leaving range or the source's aura ending can find and revoke exactly this copy.</summary>
        public BaseUnit ShieldWallGrantedBy;

        // ------------------------------------------------------------ Guarded

        /// <summary>Guardian Step's buff: all damage the unit takes is reduced by 10% (after DEF/RES; true damage too).</summary>
        public const string GuardedName = "Guarded";
        public const float GuardedReductionPercent = 0.10f;

        public static StatusEffect CreateGuarded(BaseUnit source, int durationTurns) => new StatusEffect
        {
            Name = GuardedName,
            Type = StatusEffectType.Buff,
            TurnsRemaining = durationTurns,
            DamageTakenReductionPercent = GuardedReductionPercent,
            Source = source,
        };

        // ------------------------------------------------------------ Counter Stance

        /// <summary>
        /// Counter Stance, on request ("the warrior gains the 'Counter Stance' buff... if taking
        /// damage from a MELEE source, attacks with equipped weapon... if taking damage from a
        /// RANGED attack within 4 tiles, the warrior leaps towards the attacker, and attacks"):
        /// marks the bearer as currently able to reflexively strike back whenever it takes real
        /// damage - see AttackResolver.ResolveAgainst's own dedicated check, right after a hit
        /// lands, for the actual reaction (weapon-based damage, a Game1-free leap toward a
        /// ranged attacker via the same ApplyAdvance Sword Pierce/the old Charge already use).
        /// Combined with a flat DefenseBonus/ResistanceBonus (the "substantial" DEF/RES
        /// increase), applied through the ordinary CastSelfUtility stat-buff path - this flag is
        /// the only part of Counter Stance that path can't already express on its own.
        /// </summary>
        public bool IsCounterStance;

        // ------------------------------------------------------------ Iron Will

        /// <summary>
        /// Iron Will, reworked on request ("instead of giving a DEF/RES buff like many other
        /// spells, it should make it so that the caster is immune to STUN, ROOT, SLEEP, SLOW, or
        /// any other movement limiting effect"): marks the bearer immune to every movement-
        /// limiting effect in the game - see BaseUnit.IsImmuneToMovementImpairment and its three
        /// gated entry points (ApplyStatusEffect for anything carrying PreventsMovement/
        /// RestrictsActions/SpeedReductionPercent - Stunned, Snared, every Root tier, Deep Sleep,
        /// Frostbite's speed hit; ApplySpeedReduction for Slowed; ApplyKnockdown for Knocked
        /// Down - the only three places such an effect can actually land on a unit).
        /// </summary>
        public bool GrantsMovementImpairmentImmunity;

        /// <summary>&gt;0 = every point of damage this unit takes (normal hits after DEF/RES, and true damage such as bleed/burn ticks) is reduced by this fraction. Strongest active one wins. E.g. Guarded: 0.10.</summary>
        public float DamageTakenReductionPercent;

        // ------------------------------------------------------------ Dawn and Dusk

        /// <summary>Dawn and Dusk (Cleric, formerly Purify): Light healing at the start AND end of each of the unit's turns. 3 turns certain, then coin flips, up to 6.</summary>
        public const string DawnAndDuskName = "Dawn and Dusk";
        public const int DawnAndDuskBaseHeal = 4;
        public const float DawnAndDuskIntDivisor = 4f;

        /// <summary>The per-tick heal, fixed when cast: 4 + the caster's INT / 4.</summary>
        public static int DawnAndDuskHeal(BaseUnit caster) =>
            DawnAndDuskBaseHeal + (caster != null ? (int)(caster.EffectiveIntelligence / DawnAndDuskIntDivisor) : 0);

        public static StatusEffect CreateDawnAndDusk(BaseUnit source) => new StatusEffect
        {
            Name = DawnAndDuskName,
            Type = StatusEffectType.Buff,
            TurnsRemaining = -1, // ended by its RollingDuration
            Rolling = new RollingDuration { GuaranteedTurns = 3, MaxTurns = 6, ContinueChance = 0.5f },
            TurnStartEndHeal = DawnAndDuskHeal(source),
            TurnStartEndHealType = DamageType.Light,
            Source = source,
        };

        /// <summary>&gt;0 = heals the unit this much at the START and at the END of each of its own turns (Game1.TurnHeals.cs). E.g. Dawn and Dusk.</summary>
        public int TurnStartEndHeal;

        /// <summary>Heal type of TurnStartEndHeal.</summary>
        public DamageType? TurnStartEndHealType;

        // ------------------------------------------------------------ Blessed

        public const string BlessedName = "Blessed";

        /// <summary>
        /// Blessing of Light: +5 DEF, +5 RES, and every landed WEAPON hit the blessed unit makes
        /// also deals +5 Light damage (its own RES-mitigated hit, like Enchant Weapon's), for
        /// `durationTurns` of the blessed unit's own turns. Recasting refreshes it.
        /// </summary>
        public static StatusEffect CreateBlessed(BaseUnit source, int durationTurns) => new StatusEffect
        {
            Name = BlessedName,
            Type = StatusEffectType.Buff,
            TurnsRemaining = durationTurns,
            DefenseBonus = 5,
            ResistanceBonus = 5,
            WeaponOnHitFlatDamage = 5,
            WeaponOnHitDamageType = DamageType.Light,
            Source = source,
        };

        /// <summary>&gt;0 = every landed hit this unit makes WITH A WEAPON also deals this much extra WeaponOnHitDamageType damage, mitigated on its own (e.g. Blessed: +5 Light). See Combat.AttackResolver.</summary>
        public int WeaponOnHitFlatDamage;

        /// <summary>Damage type for WeaponOnHitFlatDamage.</summary>
        public DamageType WeaponOnHitDamageType = DamageType.Light;

        // ------------------------------------------------------------ Ice Nova

        /// <summary>Frost Nova's affliction: -5% Speed and -5% Evasion for its duration.</summary>
        public const string IceNovaName = "Ice Nova";
        public const float IceNovaSpeedReductionPercent = 0.05f;
        public const float IceNovaEvasionReductionPercent = 0.05f;

        public static StatusEffect CreateIceNova(int durationTurns, BaseUnit source) => new StatusEffect
        {
            Name = IceNovaName,
            Type = StatusEffectType.Affliction,
            TurnsRemaining = durationTurns,
            SpeedReductionPercent = IceNovaSpeedReductionPercent,
            EvasionReductionPercent = IceNovaEvasionReductionPercent,
            Source = source,
        };

        // ------------------------------------------------------------ Frostbite

        /// <summary>Family name shared by every Frostbite tier ("Weak Frostbite", ..., "Severe Frostbite").</summary>
        public const string FrostbiteFamily = "Frostbite";

        /// <summary>Frost damage Frostbite deals every time the victim spends AP, by StatusRank (index = (int)rank): Weak 2, Minor 3, Moderate 4, Major 5, Severe 6. Mitigated by RES like any Frost hit.</summary>
        public static readonly int[] FrostbiteActionDamageByRank = { 2, 3, 4, 5, 6 };

        public const float FrostbiteSpeedReductionPercent = 0.10f;
        public const float FrostbiteAccuracyReductionPercent = 0.15f;
        public const float FrostbiteEvasionReductionPercent = 0.15f;

        /// <summary>
        /// The one place Frostbite is put on a unit - spells/attacks (e.g. Ice Spike), and later
        /// tiles or conditions, all go through here. An affliction that:
        /// - deals Frost damage (FrostbiteActionDamageByRank) every time the victim spends AP
        ///   (BaseUnit.SpendAP -> per-action damage);
        /// - reduces Speed by 10% and Accuracy/Evasion by 15%;
        /// - has its timer refreshed by any Frost damage the victim takes (BaseUnit.ReactToElementalDamage);
        /// - drops one severity tier when the victim takes Fire damage - Weak is removed outright.
        /// Already frostbitten: keeps the stronger tier, and the timer becomes the longer of
        /// what's left and `durationTurns`.
        /// </summary>
        public static void ApplyOrRefreshFrostbite(BaseUnit target, StatusRank rank, int durationTurns, BaseUnit source)
        {
            if (target.IsFamilyBlocked(FrostbiteFamily))
                return;

            var existing = target.GetStatusEffectByFamily(FrostbiteFamily);
            if (existing != null)
            {
                if (existing.Rank.HasValue && rank > existing.Rank.Value)
                    existing.SetFrostbiteRank(rank);
                existing.TurnsRemaining = System.Math.Max(existing.TurnsRemaining, durationTurns);
                existing.RefreshDurationTurns = System.Math.Max(existing.RefreshDurationTurns, durationTurns);
                if (source != null)
                    existing.Source = source;
                return;
            }

            var frostbite = new StatusEffect
            {
                Family = FrostbiteFamily,
                Type = StatusEffectType.Affliction,
                TurnsRemaining = durationTurns,
                RefreshDurationTurns = durationTurns,
                PerActionDamageType = DamageType.Frost,
                SpeedReductionPercent = FrostbiteSpeedReductionPercent,
                AccuracyReductionPercent = FrostbiteAccuracyReductionPercent,
                EvasionReductionPercent = FrostbiteEvasionReductionPercent,
                Source = source,
            };
            frostbite.SetFrostbiteRank(rank);
            target.ApplyStatusEffect(frostbite);
        }

        private void SetFrostbiteRank(StatusRank rank)
        {
            Rank = rank;
            Name = $"{rank} {FrostbiteFamily}";
            DamageFlatPerAction = FrostbiteActionDamageByRank[(int)rank];
        }

        /// <summary>Fire damage on a frostbitten unit: one tier down, or removed entirely if Weak. Returns true if anything changed.</summary>
        public static bool WeakenFrostbite(BaseUnit target)
        {
            var existing = target.GetStatusEffectByFamily(FrostbiteFamily);
            if (existing == null)
                return false;
            if (!existing.Rank.HasValue || existing.Rank.Value == StatusRank.Weak)
                target.RemoveStatusEffect(existing.Name);
            else
                existing.SetFrostbiteRank(existing.Rank.Value - 1);
            return true;
        }

        /// <summary>
        /// Parses a tiered status name a Move inflicts ("Weak Frostbite", "Moderate Burning", ...)
        /// into its rank and family. Returns false for a plain, untiered name.
        /// </summary>
        public static bool TryParseTieredName(string name, out StatusRank rank, out string family)
        {
            rank = StatusRank.Weak;
            family = null;
            if (string.IsNullOrEmpty(name))
                return false;
            int space = name.IndexOf(' ');
            if (space <= 0 || !System.Enum.TryParse(name.Substring(0, space), out rank))
                return false;
            family = name.Substring(space + 1);
            return true;
        }

        /// <summary>Flat damage dealt every time the affected unit spends AP (e.g. Frostbite), as PerActionDamageType, mitigated normally. 0 = none.</summary>
        public int DamageFlatPerAction;

        /// <summary>Damage type for DamageFlatPerAction.</summary>
        public DamageType PerActionDamageType = DamageType.Frost;

        /// <summary>The duration a refresh resets this effect to (e.g. Frostbite on taking Frost damage) - set from the source that applied it.</summary>
        public int RefreshDurationTurns;

        /// <summary>% Speed reduction while active (e.g. Frostbite's 10%), 0-1. Strongest wins, then stacks multiplicatively with Slowed - see BaseUnit.EffectiveSpeed.</summary>
        public float SpeedReductionPercent;

        /// <summary>Groups every tier of one escalating effect under a single name (e.g. "Burning" for "Weak Burning"/"Minor Burning"/...) - null for a normal effect, which is its own family (see EffectiveFamily). BaseUnit.ApplyStatusEffect replaces by family, so a unit never holds two tiers of the same effect at once.</summary>
        public string Family;

        /// <summary>Family if set, otherwise Name.</summary>
        public string EffectiveFamily => Family ?? Name;

        /// <summary>Current severity tier of an escalating effect (e.g. Burning) - null for an effect with no tiers.</summary>
        public StatusRank? Rank;

        /// <summary>&gt;0 = every this-many ticks spent at the current Rank, the effect escalates one tier (up to Severe) - see TryEscalate. 0 = never escalates.</summary>
        public int EscalatesEveryTurns;

        /// <summary>How many ticks this effect has spent at its current Rank - reset to 0 each time it escalates. NOT reset when the effect's duration is refreshed (see ApplyOrRefreshBurning).</summary>
        public int TicksAtCurrentRank;

        /// <summary>Optional per-Rank DamageFlatPerTick table (index = (int)Rank), re-applied on every escalation. Null = DamageFlatPerTick stays fixed.</summary>
        public int[] DamageFlatByRank;

        /// <summary>True = TurnsRemaining counts down when this effect ticks (end of the affected unit's own turn, in TurnSystem.DispatchTimedEffects) instead of at the start of its turn (BaseUnit.TickStatusEffects) - so an N-turn effect deals exactly N ticks. Used by Burning.</summary>
        public bool CountsDownOnTick;

        /// <summary>Counts one tick at the current Rank and, if EscalatesEveryTurns has been reached and the effect isn't already Severe, escalates one tier: bumps Rank, renames to "{Rank} {Family}", re-reads DamageFlatPerTick from DamageFlatByRank, and resets TicksAtCurrentRank. Returns true if it escalated. Called by TurnSystem.DispatchTimedEffects after the tick's damage.</summary>
        public bool TryEscalate()
        {
            if (EscalatesEveryTurns <= 0 || !Rank.HasValue)
                return false;

            TicksAtCurrentRank++;
            if (TicksAtCurrentRank < EscalatesEveryTurns || Rank.Value == StatusRank.Severe)
                return false;

            Rank = Rank.Value + 1;
            TicksAtCurrentRank = 0;
            Name = $"{Rank.Value} {EffectiveFamily}";
            if (DamageFlatByRank != null && (int)Rank.Value < DamageFlatByRank.Length)
                DamageFlatPerTick = DamageFlatByRank[(int)Rank.Value];
            return true;
        }

        public string Name;
        public StatusEffectType Type;

        /// <summary>See StatusEffectTiming. Defaults to Active, which every effect that predates this field (Stunned, Deep Sleep, Meditate, Slowed, Guarding, the temp stat buffs, generic Bleeding) still is - this default changes nothing for any of them.</summary>
        public StatusEffectTiming Timing = StatusEffectTiming.Active;

        /// <summary>See StatusEffectTurnTrigger. Only meaningful when Timing is StartOfTurn/EndOfTurn.</summary>
        public StatusEffectTurnTrigger TurnTrigger = StatusEffectTurnTrigger.AffectedUnitsTurn;

        /// <summary>The one specific unit TurnTrigger.SpecificUnitsTurn compares against - unused by every other TurnTrigger.</summary>
        public BaseUnit TriggerUnit;

        /// <summary>
        /// Aggro System (reworked, on request): whoever INFLICTED this Affliction, if it was an
        /// external hostile unit rather than a self-cast Buff (Guarding, Meditate, Deep Sleep,
        /// ...) - null for those, and for any Affliction applied with no real "attacker" in scope
        /// (e.g. "Summoning Curse"). Read by TurnSystem.DispatchTimedEffects to credit 1 aggro
        /// toward this unit every time a DamagePercentMaxHPPerTick tick actually lands (the
        /// one-time placement credit itself is BaseUnit.ApplyAfflictionPlacementAggro, called
        /// directly wherever the effect is first applied, not read off this field at all).
        /// </summary>
        public BaseUnit Source;

        /// <summary>Pinning only (on request): true once Syphon has been used during THIS particular pin - at that point Combat.TurnMenuBuilder shows ONLY Release, no more Syphon/End, forcing the caster to let go right away rather than cashing in the Syphon benefit AND keeping the "cannot escape" lock going. Starts false on every fresh Pinning (a new Leap always creates a brand new StatusEffect instance), so it has no carry-over between separate pins.</summary>
        public bool SyphonedThisPin;

        /// <summary>True = this effect overrides EffectiveEvasion to exactly 0 for as long as it's active (e.g. Weak Root) - an absolute override, not a flat penalty, so it doesn't matter what the unit's base Evasion actually is.</summary>
        public bool ZeroesEvasion;

        /// <summary>% EffectiveAccuracy is multiplicatively reduced by while this effect is active (e.g. Weak Blind: 0.40 = -40%) - a proportional reduction, not a flat AccuracyBonus penalty, same "% of the stat itself" shape BaseUnit.EffectiveSpeed's own SpeedReductionPercent already uses for Slowed. The STRONGEST active one wins if more than one effect sets this, rather than compounding them together.</summary>
        public float AccuracyReductionPercent;

        /// <summary>% bonus damage taken from EVERY source while this effect is active (e.g. Hunter's Mark: 0.15 = +15%) - applied multiplicatively in BaseUnit.TakeDamage, AFTER DEF/RES mitigation (unlike a racial DamageVulnerability, which applies before it) - on request: "first calculate total damage taking base damage, resistances, etc, then increase that amount" by this %, so mitigation never eats into part of the bonus. The STRONGEST active one wins if more than one effect sets this, same "strongest wins" rule AccuracyReductionPercent already uses, rather than compounding them together.</summary>
        public float DamageTakenPercentBonus;

        /// <summary>% of max HP dealt as true damage (bypassing Defense/Resistance, see BaseUnit.ApplyTrueDamage) each time this effect's StartOfTurn/EndOfTurn TurnTrigger matches (e.g. Weak Bleed's 5%/turn). 0 = no per-tick damage. Meaningless for an Active effect.</summary>
        public float DamagePercentMaxHPPerTick;

        /// <summary>Flat true damage (bypassing Defense/Resistance, see BaseUnit.ApplyTrueDamage) dealt each time this effect's StartOfTurn/EndOfTurn TurnTrigger matches (e.g. Weak Burning's 4/turn) - the flat-number sibling of DamagePercentMaxHPPerTick, dispatched by the same TurnSystem.DispatchTimedEffects. Both may be set; they add together. 0 = none. Meaningless for an Active effect.</summary>
        public int DamageFlatPerTick;

        /// <summary>% of max HP dealt as true damage every time the AFFECTED unit spends AP on anything (see BaseUnit.SpendAP) - e.g. Weak Bleed's 1%-per-action. 0 = none. Independent of Timing/TurnTrigger - this checks on action, not on a turn boundary.</summary>
        public float DamagePercentMaxHPPerAction;

        /// <summary>How many of the affected unit's own turns remain. -1 (the default) = indefinite - persists until something explicitly removes it (Wake Up, End Meditation, Break Stun, an interrupt, ...), not a countdown.</summary>
        public int TurnsRemaining = -1;

        // Flat stat bonuses (negative for a weakening Affliction, once one exists) - see
        // BaseUnit's Effective*/Total* properties, which sum Magnitude() across every active
        // StatusEffect on a unit.
        public int StrengthBonus;
        public int AccuracyBonus;
        public int EvasionBonus;
        public int DefenseBonus;
        public int ResistanceBonus;
        public int IntelligenceBonus;

        /// <summary>Flat Speed bonus (e.g. Beast Bond: +4) - same shape as the 5 bonuses above, summed into BaseUnit.EffectiveSpeed the same way those sum into EffectiveStrength/etc. Its own field since Speed isn't one of the Effective* stats those cover.</summary>
        public int SpeedBonus;

        /// <summary>Flat bonus to BaseUnit.EffectiveMaxHP while this effect is active (e.g. Syphon's own self-buff: +6) - summed the same way the stat bonuses above are. BaseUnit.TickStatusEffects clamps current HP down to EffectiveMaxHP right after removing any expired effect, so an overheal from a since-expired MaxHP buff doesn't linger.</summary>
        public int MaxHPBonus;

        /// <summary>The unit this effect's caster is currently pinning to the ground (Pinning only - see BaseUnit.TryStandUp/Game1's "Stand Up" handling) - unused by every other effect.</summary>
        public BaseUnit PinnedTarget;

        /// <summary>
        /// Grab (the Gloamraven Ossuary's signature ability, on request - "architecturally
        /// similar to... Pinning, but standalone, not sharing its code"): the "Grabbing" effect's
        /// own side of the link - the unit this effect's caster currently has in its talons.
        /// Unused by every other effect. See Game1's Grab region (CastGrab/ExecuteGrab/
        /// TurnMenuBuilder's own "Grabbing" branch) and GrabbedBy below for the captive's side.
        /// </summary>
        public BaseUnit GrabbedTarget;

        /// <summary>The "Grabbed" effect's own side of the link - the unit currently holding the unit this effect is attached to. The mirror of GrabbedTarget, living on the CAPTIVE's own StatusEffect instead of the grabber's. Unused by every other effect.</summary>
        public BaseUnit GrabbedBy;

        /// <summary>
        /// Body Guard, on request: the "Body Guarding {ward}" effect's own side of the link -
        /// the ally/neutral unit this effect's caster is currently guarding. Unused by every
        /// other effect. The effect names are per-pair (dynamic), unlike "Pinning"'s fixed name,
        /// so lookups use this field directly rather than matching on Name - see Game1's own
        /// Body Guard region (CastBodyGuard/ExecuteBodyGuard/MoveUnitTowards' reactive checks)
        /// and Combat.AttackResolver.ResolveBodyGuardIntercept.
        /// </summary>
        public BaseUnit BodyGuardTarget;

        /// <summary>The "Body Guarded by {guard}" effect's own side of the link - the unit currently guarding the unit this effect is attached to. The mirror of BodyGuardTarget, living on the WARD's own StatusEffect instead of the guard's. Unused by every other effect.</summary>
        public BaseUnit BodyGuardedBy;

        /// <summary>
        /// Last Stand, on request (replacing Summon Blade/Shield - see SpellCatalog.LastStand):
        /// the DEF/RES bonus this effect grants at 0 HP, scaling down linearly to 0 at full HP -
        /// "the more beat up you get, the tankier you become." Unlike every other stat bonus
        /// field here (a fixed number, pre-computed once by whatever granted it), this one is
        /// read live off the bearer's CURRENT HP every time BaseUnit.StatusDefenseBonus/
        /// StatusResistanceBonus are evaluated, rather than being updated on a schedule - see
        /// BaseUnit.GetLastStandBonus. 0 = this effect doesn't grant it.
        /// </summary>
        public float LastStandMaxDefResBonus;

        /// <summary>
        /// Rage, reworked on request: while this effect is active, every hit the bearer takes
        /// (BaseUnit.TakeDamage only - a damage-over-time tick via ApplyTrueDamage isn't "getting
        /// hit") adds directly to THIS SAME effect's own StrengthBonus, scaled to how much of its
        /// max HP that one hit cost - so the bonus fades with Rage's own duration like any other
        /// buff, rather than living in a separate always-on effect. Unused by every other effect.
        /// </summary>
        public bool GainsStrengthFromDamageTaken;

        /// <summary>True = while active, the affected unit's turn menu is replaced entirely by just EndEffectLabel (if affordable/allowed) plus End Turn - see BaseUnit.GetRestrictingEffect/TryEndRestrictingEffect.</summary>
        public bool RestrictsActions;
        public string EndEffectLabel;
        public int EndEffectAPCost;

        /// <summary>True = this effect blocks movement specifically WITHOUT restricting the rest of the turn menu (e.g. a future Rooted) - unlike RestrictsActions, the unit can still Attack/Cards/Items/End normally, it just never sees a Move option. See Combat.TurnMenuBuilder.</summary>
        public bool PreventsMovement;

        /// <summary>% of max HP healed at the start of every one of the affected unit's own turns while this effect is active (e.g. Deep Sleep). 0 = no per-turn heal.</summary>
        public float HealPercentMaxHPPerTurn;

        /// <summary>True = this effect gains a stack (see Stacks/MaxStacks) at the start of every one of the affected unit's own turns, each stack re-deriving the stat bonus fields above from StackBonusTable (e.g. Meditate). See StackBonusTable.</summary>
        public bool GrowsOverTime;
        public int Stacks;
        public int MaxStacks = 1;

        /// <summary>For a GrowsOverTime effect: the bonus to apply (to every one of StrengthBonus/AccuracyBonus/DefenseBonus/ResistanceBonus/IntelligenceBonus that's actually in use - a GrowsOverTime effect moves them together, not independently) once Stacks reaches a given count - index 0 = the value for 1 stack, etc. Not necessarily linear (e.g. Meditate: +2/+5/+8, not a flat per-stack multiple), so this is an explicit table rather than a multiplier. BaseUnit.TickStatusEffects re-applies the entry for the new Stacks count to the bonus fields every time this effect grows; the fields above already hold the stack-1 value from whoever first applies the effect (see Combat.SpellCaster.CastMeditateSpell).</summary>
        public int[] StackBonusTable;

        /// <summary>Ending this effect via EndEffectLabel converts its CURRENT bonus (whatever stack it's built up to) into a new fixed-duration Buff with this many turns, instead of just vanishing (e.g. Meditate). 0 = just vanishes (e.g. Stun, Deep Sleep). See BaseUnit.TryEndRestrictingEffect.</summary>
        public int LockInDurationTurns;

        /// <summary>A single hit for this % of max HP or more clears this effect immediately with NO lock-in, even if LockInDurationTurns is set (e.g. Meditate). 0 = can't be interrupted by damage. See BaseUnit.ApplyRawDamage.</summary>
        public float InterruptDamagePercentMaxHP;

        /// <summary>
        /// Invisibility (on request, starting with "Weak" - e.g. Camouflage): &gt;0 = the affected
        /// unit is hidden from every OTHER team's rendering (sprite, HP bar, name, everything -
        /// same all-or-nothing skip Fog of War's own vision check already uses, not a dimmed/
        /// partial draw) UNLESS at least one living unit of that OTHER team is within this many
        /// tiles of it right now - see Game1's unit-drawing loop. 0 (the default) = not invisible
        /// at all. Always visible to the affected unit's OWN team regardless of this value -
        /// invisibility hides you from enemies, not your own side. Broken by any action besides
        /// Move/Guard/End Turn (see BaseUnit.SpendAP's breaksInvisibility parameter) - scoped to
        /// rendering only, same as Fog of War itself, NOT a targeting restriction (Fog of War
        /// doesn't block targeting an unseen enemy either, so this doesn't widen that gap further).
        /// </summary>
        public int InvisibilityRevealRange;

        /// <summary>
        /// Track (on request, reworked a session later into something simpler): &gt;0 = overrides
        /// Game1.SilhouetteExtraRange (normally a flat +3 past ViewRange for everyone) for the
        /// AFFECTED unit's own contribution to the team's Silhouette Zone specifically - e.g.
        /// Track: 5, widening the caster's own silhouette band from 3 to 5 tiles past their
        /// vision. First tried as a full-vision reveal that also saw through Invisibility, but
        /// simplified on request to just this - see Game1.GetSilhouetteTilesForTeam. 0 (the
        /// default) = no override, use the normal flat default for this unit like anyone else.
        /// </summary>
        public int SilhouetteExtraRangeOverride;

        /// <summary>
        /// Vital Shot, reworked on request into a pure setup buff: true = the affected unit's
        /// NEXT attack (the first `AttackResolver.ResolveAgainst` call this matches, consumed
        /// immediately after) is a guaranteed hit (100%, ignoring the move's own BaseAccuracy/the
        /// target's Evasion entirely) AND a guaranteed critical hit (ignoring the move's own
        /// CritChance/backstab roll) - the triggering move's own CritMultiplier still applies
        /// normally on top, same as any other crit. A multi-target move (e.g. Multi-Shot) only
        /// gets this guarantee on the first of its shots to actually resolve, not every one of
        /// them - "the NEXT attack" is singular. False (the default) = no guarantee active.
        /// </summary>
        public bool GuaranteesNextAttackCritAndHit;

        /// <summary>
        /// Sanctified Prelude, on request: true = this unit's NEXT MELEE attack to actually land
        /// (Combat.AttackResolver.ResolveAgainst - move.GetEffectiveRange(attacker, sourceWeapon)
        /// &lt;= 1, and the hit must land) deals NextMeleeAttackBonusDamage flat LIGHT damage on
        /// top (scaled by NextMeleeAttackBonusIntDivisor), mitigated separately - same shape as a
        /// specialist weapon's own flat bonus hit (Move.GetSpecialistBonusDamage) - and ALSO
        /// grants a "Sanctified Strike" card to the caster's hand (Game1.ApplyGrantedCards), the
        /// first and only time this fires while the buff is still active. Both halves are
        /// consumed together - set back to false - the instant that melee hit lands, regardless
        /// of whether anything else on this same StatusEffect (e.g. StrengthBonus) is still
        /// active afterward. False (the default) = no empowerment active.
        /// </summary>
        public bool EmpowersNextMeleeAttack;
        public int NextMeleeAttackBonusDamage;
        public float NextMeleeAttackBonusIntDivisor;
    }
}
