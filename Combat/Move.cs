using System.Linq;
using System;
using System.Collections.Generic;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// A slow projectile that exists on the map between turns (e.g. Fireball). When it goes off it
    /// travels InitialTiles toward its target tile, then TilesPerTurn at the start of every other
    /// unit's turn. It explodes on reaching the target tile, or earlier on entering a tile with a
    /// unit or something solid (tree, wall, impassable terrain). The explosion hits every unit
    /// within ExplosionRadius: full damage and InnerStatusChance within ExplosionInnerRadius,
    /// OuterDamageMultiplier and OuterStatusChance further out - unless Rings is set, which
    /// replaces that two-zone split with any number of bands (e.g. Arcane Orb: 100% / 85% / 50%,
    /// each with its own knockback severity, away from the blast centre). PlacesFlames sets the area alight.
    /// </summary>
    /// <summary>One band of a projectile's explosion: everything out to MaxDistance tiles (and past the previous band).</summary>
    public sealed record BlastRing(int MaxDistance, float DamageMultiplier, float StatusChance, StatusRank? Knockback = null)
    {
        /// <summary>Tiles this band knocks a unit back (0 = none) - see Combat.Knockback.Tiles.</summary>
        public int KnockbackTiles => Knockback.HasValue ? Combat.Knockback.Tiles(Knockback.Value) : 0;
    }

    public class ProjectileSpec
    {
        public int InitialTiles { get; init; } = 3;
        public int TilesPerTurn { get; init; } = 1;
        public int ExplosionRadius { get; init; } = 2;
        public int ExplosionInnerRadius { get; init; } = 1;
        public float OuterDamageMultiplier { get; init; } = 1f;
        public float InnerStatusChance { get; init; } = 1f;
        public float OuterStatusChance { get; init; } = 1f;
        public bool PlacesFlames { get; init; }

        /// <summary>
        /// Optional damage bands, nearest first: a unit at distance d uses the first ring with
        /// d <= MaxDistance. KnockbackTiles pushes it straight away from the blast centre.
        /// Null = the classic two-zone InnerRadius/Outer split with no knockback.
        /// </summary>
        public IReadOnlyList<BlastRing> Rings { get; init; }

        /// <summary>The band a unit <paramref name="distance"/> tiles from the centre falls in, or null if outside the blast.</summary>
        public BlastRing GetRing(int distance)
        {
            if (Rings != null)
                return Rings.FirstOrDefault(r => distance <= r.MaxDistance);
            if (distance > ExplosionRadius)
                return null;
            return distance <= ExplosionInnerRadius
                ? new BlastRing(ExplosionInnerRadius, 1f, InnerStatusChance)
                : new BlastRing(ExplosionRadius, OuterDamageMultiplier, OuterStatusChance);
        }

        /// <summary>All bands, nearest first (the classic split expressed as two rings).</summary>
        public IReadOnlyList<BlastRing> GetRings() => Rings ?? new[]
        {
            new BlastRing(ExplosionInnerRadius, 1f, InnerStatusChance),
            new BlastRing(ExplosionRadius, OuterDamageMultiplier, OuterStatusChance),
        };

        /// <summary>One line for the on-map object's tooltip (what this projectile is).</summary>
        public string MapDescription { get; init; } = "A slow projectile drifting toward its target.";

        // Look, set per spell (see Game1.DrawProjectileSprite): three nested glow layers from
        // outside in, the color of its path markers, and its explosion flash.
        public Microsoft.Xna.Framework.Color OuterColor { get; init; } = new Microsoft.Xna.Framework.Color(200, 40, 10, 200);
        public Microsoft.Xna.Framework.Color MidColor { get; init; } = new Microsoft.Xna.Framework.Color(255, 110, 20, 230);
        public Microsoft.Xna.Framework.Color CoreColor { get; init; } = new Microsoft.Xna.Framework.Color(255, 220, 90, 255);
        public Microsoft.Xna.Framework.Color PathColor { get; init; } = new Microsoft.Xna.Framework.Color(255, 170, 60, 200);
        public Microsoft.Xna.Framework.Color ExplosionColor { get; init; } = new Microsoft.Xna.Framework.Color(255, 150, 40);
        /// <summary>Sprite size multiplier (1 = Fireball).</summary>
        public float SpriteScale { get; init; } = 1f;
    }

    /// <summary>
    /// A single attack a unit can perform - either an innate race-based move (every unit of a
    /// race has the same one, always available for free) or one granted later by an equipped
    /// weapon. Damage, hit chance and knockback scale off the attacker's stats via the Get*
    /// methods below rather than being fixed numbers.
    /// </summary>
    public class Move
    {
        public string Name { get; }

        /// <summary>
        /// A second, separately-mitigated damage component dealt alongside the main hit (e.g. Ice
        /// Spike: moderate Frost + a little Sharp). 0 = none. Amount = SecondaryBaseDamage +
        /// attacker STR x SecondaryStrengthScaling (rounded), multiplied by a crit like the main hit.
        /// </summary>
        public int SecondaryBaseDamage { get; }
        public DamageType SecondaryDamageType { get; }
        public float SecondaryStrengthScaling { get; }

        /// <summary>A second status rolled independently of InflictsStatusEffect (e.g. Ice Spike: 5% Bleeding). Null = none.</summary>
        public string SecondaryStatusEffect { get; }
        public float SecondaryStatusEffectChance { get; }

        /// <summary>Chain (e.g. Chain Lightning): after hitting the primary target, rolls ChainJumpsMin..ChainJumpsMax jumps; each jumps to a random unhit unit within ChainRange tiles of the LAST unit struck. 0 = doesn't chain. See AttackResolver.ResolveChain.</summary>
        public int ChainJumpsMin { get; }
        public int ChainJumpsMax { get; }
        public int ChainRange { get; }
        /// <summary>Damage multiplier for every chained (non-primary) hit, e.g. 0.6 = 60%.</summary>
        public float ChainDamageMultiplier { get; }
        public bool Chains => ChainJumpsMax > 0;

        /// <summary>Unavoidable: this move's hits ignore Accuracy and Evasion entirely and always land. Chain jumps are always Unavoidable, even when the primary hit isn't.</summary>
        public bool Unavoidable { get; }

        /// <summary>Enchant Weapon: pick a unit in range, then one of its weapons, which gets ObjectModifier.CreateEnchantWeapon(caster) - handled by Game1.CastEnchantWeapon, not AttackResolver or SpellCaster.</summary>
        public bool IsEnchantWeapon { get; }

        /// <summary>
        /// Channeled: &gt;0 = casting pays AP/MP up front, ends the caster's turn and puts it in a
        /// "Channeling" state; the move goes off once this many OTHER units' turns have ended, or
        /// at the start of the caster's own next turn, whichever comes first. Stun, Deep Sleep or
        /// Silence cancels it (the MP stays spent). See Game1.Channeling.cs.
        /// </summary>
        public int ChannelOtherUnitTurns { get; init; }

        /// <summary>Non-null = a traveling projectile fired at a chosen TILE (skill shot) rather than an instant hit on a unit - see ProjectileSpec / Game1.Channeling.cs.</summary>
        public ProjectileSpec Projectile { get; init; }

        public bool IsChanneled => ChannelOtherUnitTurns > 0;

        /// <summary>
        /// The typing of this move's healing (HealFlat/HealPercentMaxHP), like a DamageType for
        /// damage - e.g. Tez's Mercy heals with Light. Null = plain, untyped healing (first aid,
        /// rest, potions). See Combat.Healing.
        /// </summary>
        public DamageType? HealType { get; init; }

        /// <summary>True if this move heals at all.</summary>
        public bool Heals => HealFlat > 0 || HealPercentMaxHP > 0f;

        /// <summary>
        /// A pure single-target heal cast on a unit within Range (e.g. Tez's Mercy, Mercy Reach):
        /// picked through Game1's ally-targeting mode, resolved by Combat.Healing. Excludes
        /// self-only (Range 0) and adjacent-ally (HitsAllAdjacent) heals, which SpellCaster casts
        /// instantly, and anything that also deals damage.
        /// </summary>
        public bool IsTargetedHeal => Heals && TargetsAllies && Range > 0 && !HitsAllAdjacent && BaseDamage == 0;

        /// <summary>
        /// How much this move lowers a single enemy/neutral target's aggro toward the caster
        /// (e.g. Clear Mind, 5). 0 = not an aggro-reduction move. Cast through
        /// Game1.CastAggroReduction; fails if the target has no aggro toward the caster.
        /// </summary>
        public int AggroReduction { get; init; }

        /// <summary>
        /// How much this move raises a single enemy/neutral target's aggro toward the caster
        /// (e.g. Taunt, 7) - the generating-side mirror of AggroReduction. 0 = not an
        /// aggro-generation move. Cast through Game1.CastAggroGeneration; unlike AggroReduction,
        /// always succeeds even at 0 existing aggro - on request ("function similarly to Clear
        /// Mind, but generate aggression"), a taunt is precisely for demanding attention from a
        /// target with little or none yet, so there's nothing to "fail" the way calming an
        /// already-calm target does.
        /// </summary>
        public int AggroGeneration { get; init; }

        /// <summary>True for a single-target "demand this enemy/neutral unit's attention" move (see AggroGeneration).</summary>
        public bool IsAggroGeneration => AggroGeneration > 0;

        /// <summary>
        /// Challenging Roar, on request (replacing Summon Blade/Shield - see
        /// SpellCatalog.ChallengingRoar): &gt;0 = an AoE version of AggroGeneration - no
        /// targeting step, generates this much aggression from EVERY enemy/neutral unit within
        /// Range of the caster at once (self-centered, like HitsRadiusAroundSelf but without
        /// dealing any damage), rather than one chosen target getting the full amount. Cast
        /// through Game1.CastChallengingRoar, its own instant dispatch shape - not
        /// SpellCaster.CastSelfUtility (it affects OTHER units, not the caster) and not
        /// AttackResolver (it deals no damage at all).
        /// </summary>
        public int AreaAggroGeneration { get; init; }

        /// <summary>True for an AoE "demand everyone nearby's attention at once" move (see AreaAggroGeneration).</summary>
        public bool IsAreaAggroGeneration => AreaAggroGeneration > 0;

        /// <summary>
        /// Last Stand, on request (replacing Summon Blade/Shield alongside Challenging Roar):
        /// &gt;0 = this move grants Last Stand (StatusEffect.LastStandMaxDefResBonus) to the
        /// caster for StatusDurationTurns - a self buff whose DEF/RES bonus scales UP the lower
        /// the bearer's current HP is, from 0 at full HP up to this value at 0 HP. Same
        /// self-utility shape the 5 flat stat buffs above already use
        /// (SpellCaster.IsSelfUtility/CastSelfUtility), just read live off current HP instead of
        /// being a fixed number - see BaseUnit.GetLastStandBonus. 0 (the default) doesn't grant
        /// it at all.
        /// </summary>
        public float LastStandMaxDefResBonus { get; init; }

        /// <summary>
        /// Body Guard, on request: a single-target cast on an ally or neutral unit within Range
        /// that links caster and target as guard/ward (StatusEffect.BodyGuardTarget/BodyGuardedBy)
        /// rather than dealing damage or granting a plain buff - its own dispatch shape, cast
        /// through Game1.CastBodyGuard/ExecuteBodyGuard. See Game1's Body Guard region for the
        /// three reactive rules this actually enforces (stay adjacent/warn-and-end, intercept an
        /// approaching enemy, swap places or intercept a ranged hit).
        /// </summary>
        public bool IsBodyGuard { get; init; }

        /// <summary>
        /// Rage, reworked on request: "it should not provide stat changes to the caster, but it
        /// should add the 'Rage' buff to the caster, which increases the caster's STR every time
        /// it gets hit, for every % of MAX HP the caster loses." Resolved as a plain self-utility
        /// cast (SpellCaster.IsSelfUtility/CastSelfUtility, same shape every other self-buff
        /// already uses) that applies a StatusEffect with no numeric bonus of its own
        /// (StrengthBonus starts at 0) but GainsStrengthFromDamageTaken set - BaseUnit.TakeDamage
        /// grows that same effect's own StrengthBonus in place on every hit taken while it's
        /// active, scaled to the % of max HP that hit cost.
        /// </summary>
        public bool GrantsRageOnHit { get; init; }

        /// <summary>
        /// Counter Stance, on request: true = CastSelfUtility's generic stat-buff path (already
        /// used for this card's own "substantial" DefenseBuff/ResistanceBuff) also marks the
        /// resulting StatusEffect's own IsCounterStance - see StatusEffect.IsCounterStance's own
        /// doc comment for the actual reflexive-counter-attack logic, which lives in
        /// AttackResolver.ResolveAgainst since it needs the grid/map/unit list this Move-level
        /// flag alone can't reach.
        /// </summary>
        public bool GrantsCounterStance { get; init; }

        /// <summary>
        /// Disarm, reworked on request ("cause the target to drop whatever weapon they have
        /// equipped... only if the target's STR is lower than the caster, should it be
        /// guaranteed. If the STR is equal, there should be a 95% chance... the higher the
        /// target's STR is over the caster's, the chance goes lower... 20 or more [higher], the
        /// chance should be 1%, and then remain at 1%"): true = this move isn't a damage formula
        /// at all - a BaseUnit.RemoveFromInventory of the target's own EquippedWeapon, chance-
        /// gated purely by the STR difference above (no separate ACC/EVA roll - see Move.
        /// Unavoidable on this card). See AttackResolver.ResolveAgainst's own dedicated branch,
        /// which skips the normal crit/damage-breakdown/TakeDamage pipeline entirely for this -
        /// either the weapon drops or nothing happens. The dropped weapon itself becomes a real
        /// Combat.DroppedItem on the ground (AttackOutcome.DisarmedWeapon - Game1.ApplyDisarms
        /// does the actual drop, AttackResolver has no map/dropped-item state of its own to touch),
        /// pickup-able by anyone via the same "Pick Up" Action a dropped Meat already uses.
        /// </summary>
        public bool DisarmsOnHit { get; init; }

        /// <summary>
        /// Iron Will, reworked on request ("instead of giving a DEF/RES buff like many other
        /// spells, it should make it so that the caster is immune to STUN, ROOT, SLEEP, SLOW, or
        /// any other movement limiting effect"): CastSelfUtility's generic stat-buff path marks
        /// the resulting StatusEffect's own GrantsMovementImpairmentImmunity - see
        /// StatusEffect.GrantsMovementImpairmentImmunity's own doc comment for the actual
        /// immunity logic, which lives in BaseUnit (ApplyStatusEffect/ApplySpeedReduction/
        /// ApplyKnockdown) since that's the only place every movement-limiting effect in the
        /// game actually lands.
        /// </summary>
        public bool GrantsMovementImpairmentImmunity { get; init; }

        /// <summary>
        /// Mighty Slash, reworked on request into "a simple damage amplifier move": &gt;0 = this
        /// move's ENTIRE damage is the equipped weapon's own first/basic Attack (sourceWeapon.
        /// Attacks[0] - e.g. a Sword's Slash, a Dagger's Stab), fully resolved as that move would
        /// normally hit (its own FlatBase/StrengthDivisor/Guard-multiplier/specialist bonus all
        /// included), then multiplied by this value (1.5 = 150%) - see GetDamageBreakdown's own
        /// early branch for it. A deliberately different shape from WeaponDamagePercent (which
        /// only scales a SLICE of flat weapon power, added on top of this move's own BaseDamage/
        /// StrengthDivisor) - this move has no base/STR formula of its own at all once this is
        /// set; it's purely "however hard your weapon already hits, 150% of that." Requires
        /// Game1.CastSpellAsAttack to pass the real equipped weapon through as sourceWeapon, same
        /// as WeaponDamagePercent needs. 0 (the default) leaves every other move untouched.
        /// </summary>
        public float WeaponAttackMultiplier { get; init; }

        /// <summary>
        /// A single-target cleanse (e.g. Minor Cleanse): removes ONE affliction of the caster's
        /// choice from a unit within Range, costing MPCost plus that affliction's own cleanse cost
        /// (Combat.Afflictions.CleanseCost). Cast through Game1.CastCleanse.
        /// </summary>
        public bool IsCleanse { get; init; }

        /// <summary>
        /// A buff cast on one unit of the caster's own team within Range (the caster included),
        /// e.g. Blessing of Light: builds the StatusEffect to apply, given the caster. Null = not
        /// a targeted buff. Cast through Game1.CastTargetedBuff.
        /// </summary>
        public Func<BaseUnit, StatusEffect> TargetedBuff { get; init; }

        public bool IsTargetedBuff => TargetedBuff != null;

        /// <summary>
        /// Reveal spell (e.g. Hallowed Ward): &gt;0 = cast on any tile within Range, making every
        /// tile within this radius of it fully visible to the caster's team for RevealTurns of
        /// the caster's own turns. See Game1.CastReveal.
        /// </summary>
        public int RevealRadius { get; init; }

        /// <summary>How many of the caster's own turns a RevealRadius area lasts.</summary>
        public int RevealTurns { get; init; }

        public bool IsReveal => RevealRadius > 0;

        /// <summary>
        /// Light beam (e.g. Dawnfire Smite): &gt;0 = cast on a tile within Range; strikes whoever
        /// is there (this move's damage as Light, plus Blind) and then stays on that tile for
        /// this many of the caster's own turns, hurting enemies and healing allies who pass
        /// through or stand in it. See Game1.LightBeam.cs.
        /// </summary>
        public int LightBeamTurns { get; init; }

        public bool IsLightBeam => LightBeamTurns > 0;

        /// <summary>Heal INT scaling: a heal adds the healer's INT / this on top of HealFlat (0 = none). E.g. Mercy Reach.</summary>
        public float HealIntelligenceDivisor { get; init; }

        /// <summary>HealFlat plus the healer's INT scaling (HealIntelligenceDivisor), before any max-HP cap.</summary>
        public int GetHealFlat(BaseUnit healer) =>
            HealFlat + (HealIntelligenceDivisor > 0f && healer != null ? (int)(healer.EffectiveIntelligence / HealIntelligenceDivisor) : 0);

        /// <summary>
        /// A Types entry (BaseUnit.Types - Race plus ExtraTypes) that gets DOUBLE healing from
        /// this move, e.g. "Roachlin" for Chitin Ward (the Dusk Roachlin Priest's heal ability,
        /// on request: "Roachlin type units get healed for TWICE the ammount"). Null = no bonus,
        /// every target heals the same. Applied in Combat.Healing.GetAmount.
        /// </summary>
        public string HealsDoubleForType { get; init; }

        /// <summary>
        /// Chance (0-1) this hit ALSO ignites the target's own tile (Game1.TryIgniteTile,
        /// directFire: true - the same grass-ignition primitive Flame Burst's always-on
        /// IgnitesGrassInRadius uses, just gated by a per-hit roll instead of unconditional and
        /// aimed at the single target's tile instead of a radius). On request, Lanternmoth
        /// Cinderwing's new fire attack: "a chance to burn the unit and/or the tile" - the
        /// unit-burn half is just the existing InflictsStatusEffect "Weak Burning"/
        /// StatusEffectChance, rolled independently of this. Resolved in
        /// AttackResolver.ResolveAgainst (sets AttackOutcome.IgnitesTargetTile), applied by
        /// Game1.ApplyFireIgnitions since AttackResolver has no map/GrassPatch state of its own.
        /// </summary>
        public float TileIgniteChance { get; init; }

        /// <summary>
        /// Pull to caster (e.g. Mercy Reach): the targeted ally is pulled to a free tile adjacent
        /// to the caster, passing through every tile on the way (the movement rule, see
        /// Game1.Movement.cs). Handled in Game1.ExecuteTargetedHeal.
        /// </summary>
        public bool PullsToCaster { get; init; }

        /// <summary>
        /// For an ally-area utility spell (HitsAllAdjacent + TargetsAllies): the caster gets the
        /// effect too, and the spell still works with no ally in range (e.g. Consecration).
        /// The area is every ally within Range of the caster (Range 1 = adjacent).
        /// </summary>
        public bool IncludesCaster { get; init; }

        /// <summary>
        /// Damage set by the target's aggression toward the attacker (e.g. Divine Rebuke): the
        /// hit's base damage is this table's entry at that aggro value - one entry per aggro
        /// value 0-20, 20 being the most aggro a unit can hold. Replaces BaseDamage. Null = not
        /// aggro-based.
        /// </summary>
        public int[] DamageByTargetAggro { get; init; }

        /// <summary>With DamageByTargetAggro: the aggro damage is raised by this fraction per point of the attacker's INT (0.01 = +1% per INT), so INT scales every tier in proportion and the low tiers stay small.</summary>
        public float AggroDamagePercentPerInt { get; init; }

        /// <summary>
        /// Heal aura toggle (e.g. Halo of Tez): &gt;0 = casting it puts a lasting aura on the caster
        /// that, every one of its turns, heals every ally within this many tiles (caster included)
        /// for HealAuraBase + INT / HealAuraIntDivisor, for HealAuraUpkeepMP MP a turn, until the
        /// caster turns it off, can't pay, or it's dispelled. See Game1.HealAura.cs.
        /// </summary>
        public int HealAuraRadius { get; init; }
        public int HealAuraBase { get; init; }
        public float HealAuraIntDivisor { get; init; }
        public int HealAuraUpkeepMP { get; init; }
        public bool IsHealAura => HealAuraRadius > 0;

        /// <summary>
        /// Shield Wall, reworked on request ("a short, but very strong damage mitigator for the
        /// caster and all allies within 3 tiles... reduce all incoming damage by 50% until the
        /// start of the warrior's next turn... act like an aura, like the cleric's aura spells,
        /// following the warrior wherever he goes"): &gt;0 = casting it raises a damage-reduction
        /// aura around the caster of this radius (caster included) that grants every living ally
        /// currently inside it a "Shielded" copy of ShieldWallReductionPercent off ALL incoming
        /// damage (StatusEffect.DamageTakenReductionPercent - the same "last, flat % off
        /// everything" pipeline Guarded already uses in BaseUnit.TakeDamage, no changes needed
        /// there), lasting exactly 1 turn - until the start of the caster's own next turn - and
        /// following the caster/allies in real time as they move, same shape Heal Aura
        /// (HealAuraRadius) already established, just granting a damage-reduction buff to
        /// everyone currently in range instead of pulsing heals. See Game1.ShieldWallAura.cs.
        /// </summary>
        public int ShieldWallAuraRadius { get; init; }
        public float ShieldWallReductionPercent { get; init; }
        public bool IsShieldWallAura => ShieldWallAuraRadius > 0;

        /// <summary>
        /// Whirlwind, reworked on request ("select a tile within a medium range. The caster will
        /// then 'spin' towards that target, dealing damage... to anything within a radius of the
        /// path"): &gt;0 = this TargetsTile move doesn't just land on the picked tile - the caster
        /// dashes there in a straight line (same movement rule every other straight-line move
        /// uses - Teleport Strike, Leap, Mercy Reach's pull - passing through every tile on the
        /// way, cut short by an obstruction), and every living unit within this many hexes of ANY
        /// point along the ACTUAL path traveled (start to wherever the dash really ended, not
        /// just the final tile) takes damage, same "no team filter" rule every other AoE shape
        /// (HitsAllAdjacent/HitsCone/HitsRadius*) already uses. Damage itself is the normal
        /// WeaponDamagePercent/StrengthDivisor formula (a slice of the equipped weapon's power
        /// plus a little Strength) - no RequiredWeaponTypes gate, since the request just says
        /// "based on the weapon equipped," not "requires a specific one" the way Mighty Slash
        /// did. See AttackResolver.GetPathTargets/Game1.ExecuteWhirlwind.
        /// </summary>
        public int HitsPathRadius { get; init; }

        /// <summary>
        /// Execute, on request ("simply kill anything at or below 10% of their maximum health,
        /// fails otherwise"): &gt;0 = this move isn't a damage formula at all - a binary HP-
        /// threshold check instead. If the target's current HP is at or below this fraction of
        /// its own EffectiveMaxHP, it dies outright (BaseUnit.Kill - bypasses DEF/RES, Guarded/
        /// Shield Wall, Mana Shield, everything); otherwise the move fails completely (no damage,
        /// no partial effect). See AttackResolver.ResolveAgainst's own dedicated branch, which
        /// skips the normal crit/damage-breakdown/TakeDamage pipeline entirely for this - it's
        /// either a kill or nothing, never a number.
        /// </summary>
        public float ExecutesBelowHPPercent { get; init; }

        /// <summary>
        /// Charge, reworked on request ("should be able to target a tile, not exclusively a
        /// unit"): true = this TargetsTile move dashes the caster there in a straight line (same
        /// movement rule Teleport Strike/Whirlwind/Leap already share - passing through every
        /// tile on the way, cut short by an obstruction), then resolves its hit from the landing
        /// tile (typically HitsRadiusAroundSelf, same shape Teleport Strike uses) - "mostly used
        /// as a gap closer," so a tile with nothing nearby is a perfectly normal, undamaging use.
        /// Its own dedicated dispatch/messaging (Game1.ExecuteCharge) rather than reusing
        /// TeleportsCaster, purely so the combat log reads "charges" instead of "teleports" -
        /// mechanically identical to Teleport Strike otherwise.
        /// </summary>
        public bool ChargesCaster { get; init; }

        /// <summary>
        /// Sanctified Prelude, on request: true = casting this move (a self-buff) also empowers
        /// the caster's NEXT MELEE attack to land (the landing move's own AttackType == Melee -
        /// NOT a range check, see AttackType's own doc comment for why) with
        /// NextMeleeAttackBonusDamage flat bonus LIGHT damage (scaled by
        /// NextMeleeAttackBonusIntDivisor), AND grants a Sanctified Strike card straight to the
        /// caster's hand the instant that hit lands - see StatusEffect.EmpowersNextMeleeAttack and
        /// Combat.AttackResolver.ResolveAgainst for where this is actually consumed. Both halves
        /// fire together and only once per cast ("should only be placed in the caster's hand ONCE
        /// while the buff lasts") - a second landed melee hit before the buff's own duration runs
        /// out does neither again. Any other buff riding along on the same StatusEffect (e.g.
        /// StrengthBuff) is independent and keeps ticking for its own full duration regardless.
        /// </summary>
        public bool EmpowersNextMeleeAttack { get; init; }

        /// <summary>Flat bonus LIGHT damage on the next melee hit EmpowersNextMeleeAttack grants - see that field's own doc comment.</summary>
        public int NextMeleeAttackBonusDamage { get; init; }

        /// <summary>With EmpowersNextMeleeAttack: that bonus LIGHT damage is raised by INT / this divisor (0 = no INT scaling).</summary>
        public float NextMeleeAttackBonusIntDivisor { get; init; }

        /// <summary>
        /// Melee or Ranged, on request ("Attacks themselves should have the type 'Melee' or
        /// 'Ranged'") - an explicit classification, NOT inferred from Range (see AttackType's own
        /// doc comment for why that would be wrong: the Cleric's own Mace Bash is Melee at an
        /// effective range of 2, Sword Pierce is Melee at a base Range of 2, Throw Dagger is
        /// Ranged despite sharing a weapon with the Melee Stab). Defaults to Melee (the enum's
        /// own 0 value) for every move that's never actually an attack (self/ally buffs, heals,
        /// utility) - harmless, since AttackResolver.ResolveAgainst only ever reads this on a
        /// move that just landed a real hit.
        /// </summary>
        public AttackType AttackType { get; init; }

        /// <summary>
        /// Sunflare Blessing (Sunflare Touch), on request: &gt;0 = this move's buff raises the
        /// target's own damage DEALT of DamageType.Fire by this fraction (0.2 = +20%) while
        /// active - see StatusEffect.DamageTypeDealtModifiers, applied in
        /// AttackResolver.ResolveAgainst to the BUFFED unit's own hits, not the caster's.
        /// </summary>
        public float FireDamageDealtBonusPercent { get; init; }

        /// <summary>With the same buff: lowers the target's own damage TAKEN of DamageType.Frost by this fraction (0.3 = -30%) - see StatusEffect.DamageTypeTakenModifiers, the existing mechanism Wet's own Fire/Electric modifiers already use.</summary>
        public float FrostDamageTakenReductionPercent { get; init; }

        /// <summary>With the same buff: true = the target can't be inflicted with Frostbite at any severity, or with Ice Nova (Frost Nova's own affliction), while active - "impossible for that target to get frozen" read as every frost-elemental affliction in the game, not just Frostbite. See StatusEffect.BlocksFamilies/BaseUnit.IsFamilyBlocked, the existing mechanism Wet already uses to block Burning.</summary>
        public bool GrantsFreezeImmunity { get; init; }

        /// <summary>The aura's per-turn heal for `caster`: HealAuraBase + INT / HealAuraIntDivisor.</summary>
        public int GetHealAuraAmount(BaseUnit caster) =>
            HealAuraBase + (HealAuraIntDivisor > 0f && caster != null ? (int)(caster.EffectiveIntelligence / HealAuraIntDivisor) : 0);

        /// <summary>Base damage DamageByTargetAggro gives at `aggro`.</summary>
        public int GetAggroDamage(int aggro) =>
            DamageByTargetAggro == null || DamageByTargetAggro.Length == 0 ? 0
            : DamageByTargetAggro[Math.Clamp(aggro, 0, DamageByTargetAggro.Length - 1)];

        /// <summary>
        /// A next-turn AP grant cast on ANY living unit within Range, the caster included (e.g.
        /// Tez's Vigil) - picked through Game1's ally-targeting mode. A Range 0 AP grant (Second
        /// Wind) stays caster-only and instant, through SpellCaster.CastSelfUtility.
        /// </summary>
        public bool IsTargetedAPGrant => GrantedAP > 0 && Range > 0 && !HitsAllAdjacent && BaseDamage == 0;

        /// <summary>True for a single-target "calm this enemy/neutral unit" move (see AggroReduction).</summary>
        public bool IsAggroReduction => AggroReduction > 0;

        /// <summary>Skill shot: aimed at a TILE within Range, not a unit (see Game1.CastSkillShot). Projectile moves are always tile-targeted too.</summary>
        public bool TargetsTile { get; init; }

        /// <summary>The chosen tile must be empty: no unit, passable terrain, no tree/obstacle.</summary>
        public bool RequiresUnoccupiedTile { get; init; }

        /// <summary>The caster teleports onto the chosen tile, then the move resolves from there (e.g. Teleport Strike, with HitsRadiusAroundSelf = 1 to hit everything adjacent).</summary>
        public bool TeleportsCaster { get; init; }

        /// <summary>Mana Burn: +this much damage per point of the TARGET's current MP. A target with no MP takes no damage at all from this move.</summary>
        public float DamagePerTargetMP { get; init; }

        /// <summary>
        /// Multi-hit (e.g. Arcane Barrage): one use fires HitCountMin-HitCountMax hits (rolled) at
        /// the same target, each rolling its own hit and crit. PerHitDamageVariance = how far
        /// each hit's damage can swing either way (0.4 = 60%-140% of normal). Stops early if the
        /// target goes down. 0 = a normal single hit.
        /// </summary>
        public int HitCountMin { get; init; }
        public int HitCountMax { get; init; }
        public float PerHitDamageVariance { get; init; }
        public bool IsMultiHit => HitCountMax > 1;

        /// <summary>Multi-hit misfire (Arcane Barrage): each hit has this chance to stray onto a random tile within MisfireRadius of the target instead (rolled before the normal hit roll). A stray hit strikes whatever unit is on that tile - normal hit roll vs that unit - or a tree, or nothing.</summary>
        public float MisfireChance { get; init; }
        public int MisfireRadius { get; init; }

        /// <summary>
        /// Per-hit animation, set by the spell: every hit/bolt of this move gets its own
        /// projectile, launched AnimationStaggerSeconds after the previous one, curving up to
        /// AnimationArcPixels to a random side, drawn at AnimationProjectileScale size.
        /// 0/0/1 = the old behavior (straight, simultaneous, full size).
        /// </summary>
        public float AnimationStaggerSeconds { get; init; }
        public float AnimationArcPixels { get; init; }
        public float AnimationProjectileScale { get; init; } = 1f;

        /// <summary>How long this move's InflictsStatusEffect lasts when that status uses a turn-by-turn duration (e.g. Silenced). Null = a fixed StatusDurationTurns.</summary>
        public RollingDuration StatusRollingDuration { get; init; }

        public bool HasSecondaryDamage => SecondaryBaseDamage > 0 || SecondaryStrengthScaling > 0f;

        public int GetSecondaryDamage(BaseUnit attacker) =>
            HasSecondaryDamage ? (int)Math.Round(SecondaryBaseDamage + attacker.EffectiveStrength * SecondaryStrengthScaling) : 0;
        public string Description { get; }
        public int APCost { get; }
        public int MPCost { get; }
        public int Range { get; }                    // hex distance

        /// <summary>
        /// How far above/below the attacker's own height this move can reach, in Height-feature
        /// units - on request ("An attack's range should also be represented by height... each
        /// range value should translate to one height value"). Null (every move, unless set
        /// here) means "use Range itself as the default" (see ResolvedHeightReachAbove/Below) -
        /// melee included, with no special case ("lets set melee to 1, not 0.5, that was an
        /// oversight on my part"). An explicit override (even 0.0) is for a move whose reach
        /// doesn't track Range at all, e.g. the Gloamraven Ossuary's basic attack (0/0 - it has
        /// to be at the same height as its target to hit it at all).
        /// </summary>
        public double? HeightReachAboveSelf { get; init; }
        public double? HeightReachBelowSelf { get; init; }

        /// <summary>Resolved HeightReachAboveSelf, defaulting to Range when not explicitly overridden.</summary>
        public double ResolvedHeightReachAbove => HeightReachAboveSelf ?? Range;
        /// <summary>Resolved HeightReachBelowSelf, defaulting to Range when not explicitly overridden.</summary>
        public double ResolvedHeightReachBelow => HeightReachBelowSelf ?? Range;

        /// <summary>
        /// Dive strikes (Precision Strike, reworked on request - "the further and higher the
        /// Ossuary is, the more the AP cost and damage, but lower the accuracy"). Everything
        /// scales off one number, the dive's STEPS (GetDiveSteps): tiles beyond adjacent, plus
        /// flight levels above the target. Adjacent on the ground = 0 steps; 3 tiles away from
        /// Sky over a grounded target = 4 steps.
        ///   - AP (DiveScaledAPCost, optional; Precision Strike leaves it off): base AP + 1 per 2 steps.
        ///   - Damage (DamagePercentPerDiveStep): x(1 + this * steps).
        ///   - Accuracy (DiveStepAccuracyPenalty): -this per step, replacing the generic
        ///     per-height-unit accuracy bonus for this move.
        ///   - MovesAdjacentToTarget: the attacker lands beside the target afterward, hit or miss
        ///     (Game1.ApplyDiveLanding) and drops to Grounded.
        /// </summary>
        public bool DiveScaledAPCost { get; init; }

        /// <summary>Damage bonus = the attacker's raw Defense / this (0 = none). Golem Slam hits harder the tougher the golem is.</summary>
        public float DefenseDivisor { get; init; }
        public float DamagePercentPerDiveStep { get; init; }
        public float DiveStepAccuracyPenalty { get; init; }
        public bool MovesAdjacentToTarget { get; init; }

        /// <summary>Flight levels: accuracy lost per level between attacker and target (on top of each level counting as a tile of distance).</summary>
        public const float FlightLevelAccuracyPenalty = 0.20f;

        /// <summary>How many flight levels apart two units are (0 for a null target, e.g. a Tree).</summary>
        public static int GetFlightLevelGap(BaseUnit attacker, BaseUnit target) =>
            attacker == null || target == null ? 0 : System.Math.Abs((int)attacker.FlightLevel - (int)target.FlightLevel);

        /// <summary>
        /// Distance to `target` as far as this move's Range is concerned: horizontal tiles plus 1
        /// per flight level between them - except for a dive strike (Precision Strike), whose
        /// Range is purely horizontal since its height is already part of its dive steps.
        /// </summary>
        public int GetTargetingDistance(BaseUnit attacker, BaseUnit target, int horizontalDistance) =>
            DiveStepAccuracyPenalty > 0f ? horizontalDistance : horizontalDistance + GetFlightLevelGap(attacker, target);

        /// <summary>Dive steps for a dive strike: tiles beyond adjacent, plus flight levels the attacker is above the target.</summary>
        public static int GetDiveSteps(BaseUnit attacker, BaseUnit target, int distanceTiles) =>
            System.Math.Max(0, distanceTiles - 1)
            + (attacker != null && target != null ? System.Math.Max(0, (int)attacker.FlightLevel - (int)target.FlightLevel) : 0);

        /// <summary>Damage multiplier from DamagePercentPerDiveStep - 1 for any non-dive move.</summary>
        public float GetHeightDamageMultiplier(BaseUnit attacker, BaseUnit target, int distanceTiles)
        {
            if (DamagePercentPerDiveStep <= 0f || attacker == null || target == null)
                return 1f;
            return 1f + DamagePercentPerDiveStep * GetDiveSteps(attacker, target, distanceTiles);
        }
        public DamageType DamageType { get; }         // which stat (DEF/RES) mitigates this hit
        public AttackAnimationType AnimationType { get; } // Slash (default - melee swing near the target) or Shooting (projectile from attacker to target) - see Game1's attack-animation spawning

        public int BaseDamage { get; }
        public float StrengthDivisor { get; }         // damage bonus = Strength / StrengthDivisor; 0 = no STR scaling
        public float IntelligenceDivisor { get; }     // damage bonus = Intelligence / IntelligenceDivisor; 0 = no INT scaling (magical weapons use this instead of STR)

        public bool HitsAllAdjacent { get; }          // true = hits every adjacent enemy instead of one chosen target (e.g. Sword Spin)
        public bool HitsCone { get; }                 // true = aimed at a direction (not a single target) and hits every unit in that 60-degree cone out to Range (e.g. Frost Blast) - see HexGrid.GetHexesInCone

        public float BaseAccuracy { get; }            // 0-1 hit chance before the attacker's Accuracy stat is applied
        public float AccuracyFalloffPerTile { get; }  // accuracy lost per tile of distance beyond range 1 (e.g. Throw Dagger); 0 = no falloff, accuracy is flat regardless of how far within Range the target is

        /// <summary>
        /// Distance-banded accuracy override, for a non-monotonic curve a flat falloff can't
        /// express - e.g. a Longbow that's unreliable up close, best at mid-range, and falls off
        /// (but less severely) at long range. Each entry is (minDistance, maxDistance, accuracy);
        /// if the target's actual distance falls in a band, that band's accuracy REPLACES
        /// BaseAccuracy entirely (the attacker's Accuracy stat and any specialist bonus still
        /// apply on top, same as normal). Null/empty = no bands, just use BaseAccuracy.
        /// </summary>
        public List<(int MinDistance, int MaxDistance, float Accuracy)> AccuracyBands { get; }

        public int KnockbackBase { get; }             // tiles pushed back on hit, 0 = none
        public int KnockbackDamagePerTile { get; }    // +1 extra tile per this many damage dealt; 0 = no scaling

        public float CritChance { get; }              // 0-1 chance to critically hit
        public float CritMultiplier { get; }          // damage multiplier on a crit
        public bool GuaranteedCritOnBackstab { get; } // if true, a backstab always crits regardless of CritChance

        public string InflictsStatusEffect { get; }   // e.g. "Bleeding", null if none
        public float StatusEffectChance { get; }      // 0-1 chance the status effect is applied on a hit (default: always)
        public StatusRank? BleedRank { get; }          // severity if InflictsStatusEffect is "Bleeding"; see BleedEffect

        public AmmoType? RequiredAmmoType { get; }     // e.g. Arrow for Arrow Shot - null means no ammo needed (melee/magic/Bow Whack). Consumed 1 per use - see AttackResolver.Resolve and BaseUnit.TryConsumeAmmo

        public float BonusDamageVsGuardingMultiplier { get; } // damage multiplier when the target is Guarding; 1 = no bonus
        public int AttackerAdvanceTiles { get; }              // tiles the ATTACKER moves toward the target on use (e.g. a thrust); 0 = none.
                                                               // Blocked if an enemy already occupies the tile - not enforced yet, no targeting/movement engine exists.
        public bool ConsumesWeapon { get; }                   // true for thrown/single-use attacks (e.g. Throw Dagger) that remove the weapon from Inventory on use

        public bool CanInflictKnockdown { get; }               // true if this move can inflict Knocked Down (see GetKnockdownChance)
        public float KnockdownChanceIfStrongerSTR { get; }     // chance (0-1) when attacker.EffectiveStrength > target.EffectiveStrength + target.TotalDefense (Defense stands in for Armor - no separate Armor stat exists yet)
        public float KnockdownChanceOtherwise { get; }         // chance (0-1) otherwise
        public int KnockdownStandUpAPCost { get; }              // AP the target must spend to stand back up, if this move knocks it down

        // Non-attack effect fields, added for the generic support/utility spells (GDD §4.1
        // Generic Spells) - a Move's damage-formula fields above stay 0/unset for these, since
        // they aren't attacks. No spell-casting execution exists yet, so these are read by
        // nothing today; they exist so each spell's headline number (heal amount, AP granted,
        // status duration) is real data on the card rather than only prose. The more elaborate
        // per-spell mechanics (Meditate's stacking/interrupt, Forced Sleep's wake condition,
        // etc.) are still too state-machine-y to reduce to a flat field, so those stay prose-only
        // in each SpellCard's Description until a real status-effect system exists to run them.
        public int HealFlat { get; }               // flat HP restored on use, 0 = none
        public float HealPercentMaxHP { get; }      // % of max HP restored (e.g. per-turn regen while a state is active), 0 = none
        public int GrantedAP { get; }               // bonus AP granted to the caster, 0 = none
        public int StatusDurationTurns { get; }     // how many turns InflictsStatusEffect lasts, 0 = instant/not duration-based
        public bool TargetsAllies { get; }          // true = affects allies (self and/or adjacent allies) rather than an enemy target
        public float SpeedReductionPercent { get; } // % Speed reduction when InflictsStatusEffect is "Slowed" (e.g. Frost Blast), 0-1; lasts StatusDurationTurns - see BaseUnit.ApplySpeedReduction
        public bool IsBlink { get; }                // true = an instant self-teleport to any passable, unoccupied tile within Range (e.g. Blink, Disengage) - handled by Game1's teleport targeting mode, not AttackResolver
        public bool IsManaShield { get; }           // true = grants the caster a health shield equal to their remaining MP after paying this move's own cost, drained in lockstep with MP (see BaseUnit.ShieldPoints/ApplyShield) - casting again while already shielded toggles it off instead of re-paying
        public bool IsAllyShield { get; }           // true = lets the caster pick itself OR any other unit in range to grant a health shield to (e.g. Arcane Shield) - the shield's size is GetDamage(caster) (reusing BaseDamage/StrengthDivisor/IntelligenceDivisor as the shield-magnitude formula, not an attack), handled by Game1's ally-targeting mode, not AttackResolver
        public bool IsSleepSpell { get; }           // true = puts the caster into Deep Sleep (e.g. Forced Sleep) via BaseUnit.ApplySleep(HealPercentMaxHP) - no targeting needed (always self), handled by Game1's CastSleepSpell, not AttackResolver
        public bool IsMeditateSpell { get; }        // true = starts (or, if already meditating, ends and locks in) Meditate's growing stack buff - see BaseUnit.StartMeditating/EndMeditationAndLockIn, handled by Game1's CastMeditateSpell, not AttackResolver
        public bool IsConjurePotions { get; }       // true = grants the caster one each of a Minor HP/MP/AP Potion (Combat.ConsumableCatalog) via BaseUnit.AddConsumable, no targeting needed (always self) - handled by Combat.SpellCaster.CastConjurePotions, not AttackResolver
        public bool CuresBleed { get; }              // true = clears the target's BleedPercentPerTurn to 0 on cast (e.g. Bandage Wound) - handled alongside HealFlat/HealPercentMaxHP in SpellCaster.CastSelfUtility, not AttackResolver
        public bool IsTameBeast { get; }             // true = attempts to tame a nearby Wild/Neutral/unowned beast at or below the caster's Level within Range (BaseAccuracy = success chance) - handled by Game1's tame-beast targeting mode, not AttackResolver or SpellCaster
        public bool IsPlaceTrap { get; }             // true = places a persistent Objects.Trap on an empty tile within Range instead of attacking immediately, visible only to the caster's own team - this Move's own BaseDamage/InflictsStatusEffect etc. are unused for it (the Trap object carries its own hardcoded trigger-time effect instead, since there's no caster present when it actually goes off - see Game1.CreateBearatTrap); only APCost/MPCost/Range matter here - handled by Game1's trap-placement targeting mode and _placedTraps tracking, not AttackResolver or SpellCaster
        public bool IsLeap { get; }                  // true = pounces to either an empty tile within Range OR directly onto a living unit within Range (e.g. the Dusk Roachlin's Leap) - deals no damage of its own; landing on a unit whose EffectiveStrength is lower than the caster's applies Knocked Down to them and "Pinning" to the caster (see Game1.ExecuteLeapOntoUnit). Handled by Game1's own dedicated tile-or-unit targeting mode (opened from ConfirmAttackMenuSelection, not the generic attack-target list), not AttackResolver - also excluded from GetUsableAttacks' AI candidate list for the same reason every other specially-flagged move is (AttackResolver doesn't know what to do with it)
        public bool IsMultiShot { get; }             // true = resolves as 3 total shots spread across the primary target plus up to 2 more nearby enemies (within Range of the attacker, closest to the primary target first) instead of one hit on one target - see AttackResolver.GetMultiShotTargets for the exact 1/2/3-target distribution (3-on-primary / 2-and-1 / one-each)
        public WeaponType[] RequiredWeaponTypes { get; } // non-null/non-empty = this move can't be cast unless a weapon of one of these Types is equipped (e.g. Multi-Shot: Bow or Crossbow) - Game1.CastSpellAsAttack auto-equips a matching one from Inventory if the equipped weapon doesn't already qualify, charging the usual +1 AP draw cost, same as switching weapons for a normal attack. The ACTUAL attack resolves with sourceWeapon null (the move's own BaseDamage/StrengthDivisor, not whatever AttackPower the required weapon itself carries - several weapons, including Bow/Crossbow, don't have one migrated yet) - this only gates/auto-equips the weapon TYPE, nothing about damage scaling - UNLESS WeaponDamagePercent is also set (e.g. Arrow Rain), in which case Game1.CastSpellAsAttack passes the real equipped weapon through instead, specifically so that term can read its actual AttackPower
        public bool IsReshuffle { get; }             // true = shuffles every card in the caster's class discard pile back into their deck, each one cloned with its MP cost +1 (see Move.WithMPCostIncrease) - auto-granted to a hand once that class's deck AND hand are both empty (Game1.EnsureReshuffleCardIfNeeded), never drawn normally (not part of SpellCatalog.AllCards) - handled by Game1.CastReshuffle, not AttackResolver or SpellCaster
        public bool IsSummonPortal { get; }          // true = conjures a Generic Portal on an empty tile within Range instead of attacking - an Ability (see Combat.AbilityCatalog), not a SpellCard/racial move, granted innately by Rank/Race/unit identity rather than drawn/equipped. Same cost/range/mechanics as Phase 1 of Game1.CastSummon, just standalone - handled by Game1.CastSummonPortal, not AttackResolver or SpellCaster
        public bool IsConsume { get; }               // true = eats the caster's own tile's grass object (Maps.Tile.HasGrassObject - on request, every grass tile always has one) instead of attacking, leaving a Mana Powder item behind to pick up (e.g. the Aetherfluff Beetle's Consume) - no targeting needed (always the caster's own tile), handled by Game1.ExecuteConsume, not AttackResolver - also excluded from GetUsableAttacks' AI candidate list, same reason IsLeap already is
        public bool IsBulwark { get; }               // true = locks the caster into an immobile stance (StatusEffect.PreventsMovement) with 99% damage reduction (DamageTakenReductionPercent) until the start of its next turn, on a 2-turn cooldown (BaseUnit.BulwarkCooldownRemaining) - an Ability (see Combat.AbilityCatalog), not a SpellCard/racial move, granted by Race (the Mireback Slogger's own Bulwark, on request). No targeting needed (always self) - handled by Game1.ExecuteBulwark, not AttackResolver or SpellCaster
        public bool IsGrab { get; }                  // true = Grab (the Gloamraven Ossuary's signature Ability, on request): targets a living unit within Range the same ally-targeting-step shape IsBeastBond/IsTargetedHeal already use (Game1's _allyTargetModeActive) - the real AP cost is height-difference-scaled (not this Move's own declared APCost, which is just the 1-AP floor for menu-affordability purposes), computed and charged in Game1.ExecuteGrab, not AttackResolver or SpellCaster
        public bool HitsLine { get; }                // true = pierces through the primary target and out the other side, hitting every unit near the straight line from the attacker through the target out to Range (e.g. Piercing Shot) - targeting itself is unchanged (still just "pick one target within range"), the piercing is AttackResolver's own target-list expansion after that pick - see AttackResolver.PathChecker
        public bool IsBeastBond { get; }             // true = lets the caster pick one of its OWN tamed beasts (BaseUnit.Owner == caster) within Range to grant StrengthBuff/SpeedBuff to for StatusDurationTurns (e.g. Beast Bond) - refuses outright, no AP/MP spent, if the caster has no living tamed beast at all ("Requires an active Tame Beast"). Same ally-targeting-step shape IsAllyShield already uses (Game1's _allyTargetModeActive), just restricted to the caster's own beasts instead of every ally in range - handled by Game1.CastBeastBond/ExecuteBeastBond, not AttackResolver or SpellCaster

        /// <summary>&gt;0 = this move hits EVERY living unit (any team, same "no filter" rule HitsAllAdjacent/HitsCone already use) within this many hexes of the chosen target's position, instead of just the one target picked (e.g. Arrow Rain: 4) - targeting itself is still a normal single-enemy pick (same as HitsLine's own "still just pick one target in range"), this just expands the hit-list afterward, around where that pick landed rather than around the attacker. See AttackResolver.GetRadiusTargets. 0 = no radius, normal single-target.</summary>
        public int HitsRadius { get; }

        /// <summary>&gt;0 = this move hits EVERY living unit (any team, same "no filter" rule HitsAllAdjacent/HitsCone already use) within this many hexes of the ATTACKER's OWN position - no separate target pick at all, same "just confirm and resolve" shape HitsAllAdjacent already uses (e.g. Flame Burst: 3), just a wider/configurable radius instead of a fixed 1. Distinct from HitsRadius, which is centered on a separately-picked target (e.g. Arrow Rain) rather than the caster. See AttackResolver.GetRadiusAroundSelfTargets. 0 = no self-centered radius.</summary>
        public int HitsRadiusAroundSelf { get; }

        /// <summary>True = on resolve, every live GrassPatch within HitsRadiusAroundSelf hexes of the caster (caster's own tile excluded) is ignited into a FlameTile via Game1.TryIgniteTile, regardless of whether any unit was hit (e.g. Flame Burst). See Game1.ApplyMoveTileEffects.</summary>
        public bool IgnitesGrassInRadius { get; }

        /// <summary>False = this move needs no target pick at all: it fires the moment it's cast/confirmed, even if nothing is in range to hit, and resolves around the caster (e.g. Flame Burst, Sword Spin). True = the caster must pick a unit (or tile/direction) first. Defaults to false for HitsAllAdjacent/HitsRadiusAroundSelf moves and true for everything else; pass requiresTarget explicitly to override. Read by Game1's cast/attack-menu dispatch and the AI's usability check instead of re-deriving it from the area flags.</summary>
        public bool RequiresTarget { get; }

        /// <summary>&gt;0 = a fraction (0-1) of the EQUIPPED weapon's EffectivePower is added on top of BaseDamage for this move's damage (e.g. Arrow Rain: 0.5 = +50% of whatever bow/crossbow is equipped) - a deliberately different shape from the normal "weapon AttackPower REPLACES BaseDamage entirely" rule every plain weapon attack/RequiredWeaponTypes move otherwise uses, since this move wants "a small flat base, PLUS a slice of the weapon's own power," not one or the other. Reads Weapon.EffectivePower rather than raw AttackPower specifically so an un-migrated weapon (the Longbow/Crossbow this move requires, neither has a real AttackPower yet) still contributes something sensible instead of 0. Needs Game1.CastSpellAsAttack to actually pass the real equipped weapon through as sourceWeapon for this to read anything at all (see RequiredWeaponTypes's own doc comment) - 0 (the default) leaves the original replace-not-add behavior completely untouched for every other move.</summary>
        public float WeaponDamagePercent { get; }

        // Temporary stat buff fields (e.g. Brace, Rally Cry, Steady Hands) - a flat bonus to the
        // named stat for StatusDurationTurns, applied via BaseUnit.ApplyBuff/ticked down by
        // BaseUnit.TickBuffs (called from TurnSystem.OnUnitTurnStart, same place Stun/Speed
        // reduction tick). Folded into EffectiveStrength/EffectiveAccuracy/EffectiveIntelligence/
        // TotalDefense/TotalResistance, so anything already reading those (combat math, the
        // HP/stat display) picks the buff up for free. Recasting the same InflictsStatusEffect
        // name on a unit that still has it refreshes the duration/magnitude rather than stacking
        // - see ApplyBuff. Also reused by EndMeditationAndLockIn to lock in Meditate's stacks.
        public int StrengthBuff { get; }
        public int AccuracyBuff { get; }
        public int DefenseBuff { get; }
        public int ResistanceBuff { get; }
        public int IntelligenceBuff { get; }

        /// <summary>Flat Speed bonus for StatusDurationTurns (e.g. Beast Bond: +4) - same shape/lifecycle as the 5 stat buffs above (StatusEffect.SpeedBonus, summed into BaseUnit.EffectiveSpeed), just its own field since Speed isn't one of the Effective* stats those already cover. 0 = no Speed buff.</summary>
        public int SpeedBuff { get; }

        /// <summary>&gt;0 = this move grants Invisibility (see StatusEffect.InvisibilityRevealRange) to its target(s) for StatusDurationTurns, same self-utility shape the 5 stat buffs above already use (e.g. Camouflage: 3). 0 = doesn't grant it at all.</summary>
        public int InvisibilityRevealRange { get; }

        /// <summary>&gt;0 = this move grants Track (see StatusEffect.SilhouetteExtraRangeOverride) to the caster for StatusDurationTurns - widens the caster's own Silhouette Zone contribution from the normal flat +3 past ViewRange to this value instead (e.g. Track: 5). Same self-utility shape the 5 stat buffs above already use. 0 = doesn't grant it at all.</summary>
        public int SilhouetteExtraRangeOverride { get; }

        /// <summary>true = this move grants Vital Shot (see StatusEffect.GuaranteesNextAttackCritAndHit) to the caster for StatusDurationTurns - the caster's NEXT attack is a guaranteed hit and a guaranteed critical hit. Same self-utility shape the 5 stat buffs above already use. false (the default) = doesn't grant it at all.</summary>
        public bool GrantsGuaranteedNextAttack { get; }

        public Move(string name, string description, int apCost, int mpCost, int range,
                    float baseAccuracy, int baseDamage, DamageType damageType = DamageType.Magical,
                    float strengthDivisor = 0f, float intelligenceDivisor = 0f,
                    int knockbackBase = 0, int knockbackDamagePerTile = 0,
                    string inflictsStatusEffect = null, StatusRank? bleedRank = null,
                    float critChance = 0f, float critMultiplier = 2f, bool guaranteedCritOnBackstab = false,
                    float statusEffectChance = 1f,
                    float bonusDamageVsGuardingMultiplier = 1f, int attackerAdvanceTiles = 0,
                    bool consumesWeapon = false, bool hitsAllAdjacent = false, bool hitsCone = false,
                    int healFlat = 0, float healPercentMaxHP = 0f, int grantedAP = 0,
                    int statusDurationTurns = 0, bool targetsAllies = false, float speedReductionPercent = 0f,
                    bool canInflictKnockdown = false, float knockdownChanceIfStrongerStr = 0f, float knockdownChanceOtherwise = 0f,
                    int knockdownStandUpApCost = 1, float accuracyFalloffPerTile = 0f,
                    List<(int MinDistance, int MaxDistance, float Accuracy)> accuracyBands = null,
                    AmmoType? requiredAmmoType = null, AttackAnimationType animationType = AttackAnimationType.Slash,
                    bool isBlink = false, bool isManaShield = false, bool isAllyShield = false, bool isSleepSpell = false, bool isMeditateSpell = false,
                    bool isConjurePotions = false, bool curesBleed = false, bool isTameBeast = false, bool isPlaceTrap = false, bool isLeap = false, bool isReshuffle = false, bool isSummonPortal = false, bool isConsume = false, bool isBulwark = false, bool isGrab = false,
                    bool isMultiShot = false, WeaponType[] requiredWeaponTypes = null, bool hitsLine = false,
                    int strengthBuff = 0, int accuracyBuff = 0, int defenseBuff = 0, int resistanceBuff = 0, int intelligenceBuff = 0,
                    int invisibilityRevealRange = 0, bool isBeastBond = false, int speedBuff = 0,
                    int hitsRadius = 0, float weaponDamagePercent = 0f, int silhouetteExtraRangeOverride = 0,
                    bool grantsGuaranteedNextAttack = false, int hitsRadiusAroundSelf = 0, bool ignitesGrassInRadius = false, bool? requiresTarget = null,
                    int secondaryBaseDamage = 0, DamageType secondaryDamageType = DamageType.Sharp, float secondaryStrengthScaling = 0f,
                    string secondaryStatusEffect = null, float secondaryStatusEffectChance = 0f,
                    int chainJumpsMin = 0, int chainJumpsMax = 0, int chainRange = 0, float chainDamageMultiplier = 1f,
                    bool unavoidable = false, bool isEnchantWeapon = false)
        {
            Name = name;
            Unavoidable = unavoidable;
            IsEnchantWeapon = isEnchantWeapon;
            ChainJumpsMin = chainJumpsMin;
            ChainJumpsMax = chainJumpsMax;
            ChainRange = chainRange;
            ChainDamageMultiplier = chainDamageMultiplier;
            SecondaryBaseDamage = secondaryBaseDamage;
            SecondaryDamageType = secondaryDamageType;
            SecondaryStrengthScaling = secondaryStrengthScaling;
            SecondaryStatusEffect = secondaryStatusEffect;
            SecondaryStatusEffectChance = secondaryStatusEffectChance;
            Description = description;
            APCost = apCost;
            MPCost = mpCost;
            Range = range;
            AnimationType = animationType;
            BaseAccuracy = baseAccuracy;
            AccuracyFalloffPerTile = accuracyFalloffPerTile;
            AccuracyBands = accuracyBands;
            BaseDamage = baseDamage;
            StrengthDivisor = strengthDivisor;
            IntelligenceDivisor = intelligenceDivisor;
            KnockbackBase = knockbackBase;
            KnockbackDamagePerTile = knockbackDamagePerTile;
            InflictsStatusEffect = inflictsStatusEffect;
            BleedRank = bleedRank;
            RequiredAmmoType = requiredAmmoType;
            DamageType = damageType;
            CritChance = critChance;
            CritMultiplier = critMultiplier;
            GuaranteedCritOnBackstab = guaranteedCritOnBackstab;
            StatusEffectChance = statusEffectChance;
            BonusDamageVsGuardingMultiplier = bonusDamageVsGuardingMultiplier;
            AttackerAdvanceTiles = attackerAdvanceTiles;
            ConsumesWeapon = consumesWeapon;
            HitsAllAdjacent = hitsAllAdjacent;
            HitsCone = hitsCone;
            HealFlat = healFlat;
            HealPercentMaxHP = healPercentMaxHP;
            GrantedAP = grantedAP;
            StatusDurationTurns = statusDurationTurns;
            TargetsAllies = targetsAllies;
            SpeedReductionPercent = speedReductionPercent;
            CanInflictKnockdown = canInflictKnockdown;
            KnockdownChanceIfStrongerSTR = knockdownChanceIfStrongerStr;
            KnockdownChanceOtherwise = knockdownChanceOtherwise;
            KnockdownStandUpAPCost = knockdownStandUpApCost;
            IsBlink = isBlink;
            IsManaShield = isManaShield;
            IsAllyShield = isAllyShield;
            IsSleepSpell = isSleepSpell;
            IsMeditateSpell = isMeditateSpell;
            IsConjurePotions = isConjurePotions;
            CuresBleed = curesBleed;
            IsTameBeast = isTameBeast;
            IsPlaceTrap = isPlaceTrap;
            IsLeap = isLeap;
            IsReshuffle = isReshuffle;
            IsSummonPortal = isSummonPortal;
            IsConsume = isConsume;
            IsBulwark = isBulwark;
            IsGrab = isGrab;
            IsMultiShot = isMultiShot;
            RequiredWeaponTypes = requiredWeaponTypes;
            HitsLine = hitsLine;
            StrengthBuff = strengthBuff;
            AccuracyBuff = accuracyBuff;
            DefenseBuff = defenseBuff;
            ResistanceBuff = resistanceBuff;
            IntelligenceBuff = intelligenceBuff;
            InvisibilityRevealRange = invisibilityRevealRange;
            IsBeastBond = isBeastBond;
            SpeedBuff = speedBuff;
            HitsRadius = hitsRadius;
            WeaponDamagePercent = weaponDamagePercent;
            SilhouetteExtraRangeOverride = silhouetteExtraRangeOverride;
            GrantsGuaranteedNextAttack = grantsGuaranteedNextAttack;
            HitsRadiusAroundSelf = hitsRadiusAroundSelf;
            IgnitesGrassInRadius = ignitesGrassInRadius;
            RequiresTarget = requiresTarget ?? !(hitsAllAdjacent || hitsRadiusAroundSelf > 0);
        }

        /// <summary>
        /// A copy of this Move, identical in every field except MPCost (increased by `amount`) -
        /// used by the Reshuffle mechanic (Game1.CastReshuffle) to give a reshuffled SpellCard's
        /// Effect a permanently higher cost without mutating the shared, catalog-wide Move
        /// instance every other copy of that card (in every other class's deck/hand/discard pile)
        /// still uses. Every field is read back off `this` and passed straight through to a new
        /// Move - mechanical, but the only way to get a modified copy at all, since every field
        /// here is a read-only property with no setter.
        /// </summary>
        public Move WithMPCostIncrease(int amount)
        {
            return new Move(Name, Description, APCost, MPCost + amount, Range,
                BaseAccuracy, BaseDamage, DamageType,
                StrengthDivisor, IntelligenceDivisor,
                KnockbackBase, KnockbackDamagePerTile,
                InflictsStatusEffect, BleedRank,
                CritChance, CritMultiplier, GuaranteedCritOnBackstab,
                StatusEffectChance,
                BonusDamageVsGuardingMultiplier, AttackerAdvanceTiles,
                ConsumesWeapon, HitsAllAdjacent, HitsCone,
                HealFlat, HealPercentMaxHP, GrantedAP,
                StatusDurationTurns, TargetsAllies, SpeedReductionPercent,
                CanInflictKnockdown, KnockdownChanceIfStrongerSTR, KnockdownChanceOtherwise,
                KnockdownStandUpAPCost, AccuracyFalloffPerTile,
                AccuracyBands,
                RequiredAmmoType, AnimationType,
                IsBlink, IsManaShield, IsAllyShield, IsSleepSpell, IsMeditateSpell,
                IsConjurePotions, CuresBleed, IsTameBeast, IsPlaceTrap, IsLeap, IsReshuffle, IsSummonPortal, IsConsume, IsBulwark, IsGrab,
                IsMultiShot, RequiredWeaponTypes, HitsLine,
                StrengthBuff, AccuracyBuff, DefenseBuff, ResistanceBuff, IntelligenceBuff,
                InvisibilityRevealRange, IsBeastBond, SpeedBuff,
                HitsRadius, WeaponDamagePercent, SilhouetteExtraRangeOverride, GrantsGuaranteedNextAttack, HitsRadiusAroundSelf, IgnitesGrassInRadius, RequiresTarget,
                SecondaryBaseDamage, SecondaryDamageType, SecondaryStrengthScaling,
                SecondaryStatusEffect, SecondaryStatusEffectChance,
                ChainJumpsMin, ChainJumpsMax, ChainRange, ChainDamageMultiplier,
                Unavoidable, IsEnchantWeapon)
            { ChannelOtherUnitTurns = ChannelOtherUnitTurns, Projectile = Projectile, StatusRollingDuration = StatusRollingDuration,
              TargetsTile = TargetsTile, RequiresUnoccupiedTile = RequiresUnoccupiedTile, TeleportsCaster = TeleportsCaster,
              DamagePerTargetMP = DamagePerTargetMP,
              HitCountMin = HitCountMin, HitCountMax = HitCountMax, PerHitDamageVariance = PerHitDamageVariance,
              MisfireChance = MisfireChance, MisfireRadius = MisfireRadius,
              AnimationStaggerSeconds = AnimationStaggerSeconds, AnimationArcPixels = AnimationArcPixels, AnimationProjectileScale = AnimationProjectileScale,
              HealType = HealType, AggroReduction = AggroReduction, AggroGeneration = AggroGeneration, IsCleanse = IsCleanse, TargetedBuff = TargetedBuff,
              RevealRadius = RevealRadius, RevealTurns = RevealTurns, LightBeamTurns = LightBeamTurns,
              HealIntelligenceDivisor = HealIntelligenceDivisor, HealsDoubleForType = HealsDoubleForType, TileIgniteChance = TileIgniteChance, PullsToCaster = PullsToCaster, IncludesCaster = IncludesCaster,
              DamageByTargetAggro = DamageByTargetAggro, AggroDamagePercentPerInt = AggroDamagePercentPerInt,
              HealAuraRadius = HealAuraRadius, HealAuraBase = HealAuraBase, HealAuraIntDivisor = HealAuraIntDivisor, HealAuraUpkeepMP = HealAuraUpkeepMP,
              EmpowersNextMeleeAttack = EmpowersNextMeleeAttack, NextMeleeAttackBonusDamage = NextMeleeAttackBonusDamage, NextMeleeAttackBonusIntDivisor = NextMeleeAttackBonusIntDivisor,
              AttackType = AttackType,
              FireDamageDealtBonusPercent = FireDamageDealtBonusPercent, FrostDamageTakenReductionPercent = FrostDamageTakenReductionPercent, GrantsFreezeImmunity = GrantsFreezeImmunity,
              IsBodyGuard = IsBodyGuard, GrantsRageOnHit = GrantsRageOnHit, GrantsCounterStance = GrantsCounterStance, DisarmsOnHit = DisarmsOnHit,
              GrantsMovementImpairmentImmunity = GrantsMovementImpairmentImmunity, WeaponAttackMultiplier = WeaponAttackMultiplier,
              AreaAggroGeneration = AreaAggroGeneration, LastStandMaxDefResBonus = LastStandMaxDefResBonus,
              ShieldWallAuraRadius = ShieldWallAuraRadius, ShieldWallReductionPercent = ShieldWallReductionPercent,
              HitsPathRadius = HitsPathRadius, ExecutesBelowHPPercent = ExecutesBelowHPPercent, ChargesCaster = ChargesCaster,
              HeightReachAboveSelf = HeightReachAboveSelf, HeightReachBelowSelf = HeightReachBelowSelf,
              DiveScaledAPCost = DiveScaledAPCost, DamagePercentPerDiveStep = DamagePercentPerDiveStep,
              DiveStepAccuracyPenalty = DiveStepAccuracyPenalty, MovesAdjacentToTarget = MovesAdjacentToTarget,
              DefenseDivisor = DefenseDivisor };
        }

        /// <summary>
        /// Damage this move deals when used by the given attacker: a flat base + Strength/StrengthDivisor
        /// + Intelligence/IntelligenceDivisor, multiplied if the target is Guarding and this move has a
        /// bonus for that, plus a weapon specialist's bonus INT damage if sourceWeapon grants one (e.g.
        /// the Cleric's Mace bonus). The flat base is sourceWeapon.AttackPower if that weapon has been
        /// migrated to the per-weapon power system (see Weapon.AttackPower) - different weapons of the
        /// same kind (a Rusty vs. a Steel Dagger) hit differently despite sharing the same move - and
        /// falls back to this move's own BaseDamage otherwise (racial moves always use BaseDamage, since
        /// they have no weapon). Does NOT apply crits or the target's DEF/RES - see GetHitChance and
        /// BaseUnit.TakeDamage for those. Just GetDamageBreakdown's own Total - see that for the actual
        /// per-term math (on request, so the terminal/dev-console combat log can show its work).
        /// </summary>
        public int GetDamage(BaseUnit attacker, BaseUnit target = null, Weapon sourceWeapon = null)
            => GetDamageBreakdown(attacker, target, sourceWeapon).Total;

        /// <summary>
        /// Same formula as GetDamage, but returns every individual term instead of just the final
        /// total - on request, so a combat log line can show its own math (base, STR/INT scaling,
        /// Guarding multiplier, specialist INT bonus) rather than just the resulting number. GetDamage
        /// itself is just this method's Total, so there's exactly one place this formula is written.
        /// </summary>
        public DamageBreakdown GetDamageBreakdown(BaseUnit attacker, BaseUnit target = null, Weapon sourceWeapon = null)
        {
            var breakdown = new DamageBreakdown();
            float bonus = 0f;

            // Mighty Slash, reworked on request: "150% of normal damage" means 150% of the
            // ENTIRE normal-attack result (flat weapon power, STR scaling, Guard multiplier,
            // specialist bonus all included), not just a slice of flat weapon power the way
            // WeaponDamagePercent below works - so this resolves the weapon's own first/basic
            // Attack (its full formula, including any crit/guard/specialist terms IT carries)
            // and multiplies that whole thing, rather than computing anything of its own. Early
            // return - none of this move's own FlatBase/StrengthDivisor/etc. below ever applies
            // once WeaponAttackMultiplier is set.
            if (WeaponAttackMultiplier > 0f && sourceWeapon != null && sourceWeapon.Attacks.Count > 0)
            {
                var normalAttack = sourceWeapon.Attacks[0];
                var normalBreakdown = normalAttack.GetDamageBreakdown(attacker, target, sourceWeapon);
                breakdown.WeaponNormalDamage = normalBreakdown.Total;
                breakdown.WeaponAttackMultiplier = WeaponAttackMultiplier;
                breakdown.Total = (int)Math.Round(normalBreakdown.Total * WeaponAttackMultiplier);
                return breakdown;
            }

            // WeaponDamagePercent (e.g. Arrow Rain): a deliberately different shape from every
            // other move's "weapon AttackPower REPLACES BaseDamage" rule below - here the weapon
            // contributes a SLICE of its AttackPower ON TOP OF a small flat BaseDamage instead of
            // replacing it outright, so the card can read as "small base + a fraction of your
            // weapon + a little STR" rather than "whichever one of base/weapon is bigger."
            if (WeaponDamagePercent > 0f)
            {
                breakdown.FlatBase = BaseDamage;
                breakdown.WeaponDamagePercent = WeaponDamagePercent;
                breakdown.WeaponDamageBonus = (sourceWeapon?.EffectivePower ?? 0) * WeaponDamagePercent;
                bonus += breakdown.WeaponDamageBonus;
            }
            else
            {
                breakdown.FlatBase = sourceWeapon?.AttackPower ?? BaseDamage;
            }
            // ObjectModifier.AttackPowerBonus on this particular weapon instance.
            if (sourceWeapon != null)
                breakdown.FlatBase += sourceWeapon.ModifierAttackPowerBonus;

            if (StrengthDivisor > 0f)
            {
                breakdown.AttackerEffectiveStrength = attacker.EffectiveStrength;
                breakdown.StrengthDivisor = StrengthDivisor;
                breakdown.StrBonus = attacker.EffectiveStrength / StrengthDivisor;
                bonus += breakdown.StrBonus;
            }
            if (DefenseDivisor > 0f)
            {
                breakdown.AttackerDefense = attacker.Defense;
                breakdown.DefenseDivisor = DefenseDivisor;
                breakdown.DefBonus = attacker.Defense / DefenseDivisor;
                bonus += breakdown.DefBonus;
            }
            if (IntelligenceDivisor > 0f)
            {
                breakdown.AttackerEffectiveIntelligence = attacker.EffectiveIntelligence;
                breakdown.IntelligenceDivisor = IntelligenceDivisor;
                breakdown.IntBonus = attacker.EffectiveIntelligence / IntelligenceDivisor;
                bonus += breakdown.IntBonus;
            }

            // Divine Rebuke: base damage from the target's aggression toward the attacker.
            if (DamageByTargetAggro != null)
            {
                int aggro = target?.GetAggro(attacker) ?? 0;
                breakdown.TargetAggro = aggro;
                breakdown.UsesTargetAggro = target != null;
                breakdown.FlatBase = GetAggroDamage(aggro);
                if (AggroDamagePercentPerInt > 0f)
                {
                    breakdown.AttackerEffectiveIntelligence = attacker.EffectiveIntelligence;
                    breakdown.AggroIntPercent = attacker.EffectiveIntelligence * AggroDamagePercentPerInt;
                    breakdown.IntBonus = breakdown.FlatBase * breakdown.AggroIntPercent;
                    bonus += breakdown.IntBonus;
                }
            }

            // Mana Burn: scales with the target's current MP - and an empty target takes nothing.
            if (DamagePerTargetMP > 0f && target != null)
            {
                breakdown.TargetMP = target.CurrentMP;
                breakdown.DamagePerTargetMP = DamagePerTargetMP;
                breakdown.TargetMPBonus = target.CurrentMP * DamagePerTargetMP;
                bonus += breakdown.TargetMPBonus;
                if (target.CurrentMP <= 0)
                {
                    breakdown.NoManaToBurn = true;
                    breakdown.Total = 0;
                    return breakdown;
                }
            }

            float total = breakdown.FlatBase + bonus;

            if (target != null && target.IsGuarding && BonusDamageVsGuardingMultiplier > 1f)
            {
                total *= BonusDamageVsGuardingMultiplier;
                breakdown.GuardMultiplierApplied = true;
                breakdown.GuardMultiplier = BonusDamageVsGuardingMultiplier;
            }

            if (IsSpecialist(attacker, sourceWeapon) && sourceWeapon.SpecialistIntDamageBonusDivisor > 0f)
            {
                breakdown.SpecialistIntelligenceDivisor = sourceWeapon.SpecialistIntDamageBonusDivisor;
                breakdown.SpecialistIntBonus = attacker.EffectiveIntelligence / sourceWeapon.SpecialistIntDamageBonusDivisor;
                total += breakdown.SpecialistIntBonus;
            }

            breakdown.Total = (int)Math.Round(total);
            return breakdown;
        }

        /// <summary>
        /// Hit chance (0-1) for the given attacker against target: BaseAccuracy (or, if
        /// AccuracyBands is set and covers the actual distance, that band's accuracy instead -
        /// e.g. a Longbow's close/mid/far curve) + Accuracy stat * 0.1%/point, plus a weapon
        /// specialist's flat accuracy bonus if sourceWeapon grants one (e.g. the Hunter's Bow
        /// bonus or the Cleric's Mace bonus), minus target's Evasion * 0.1%/point (same rate as
        /// Accuracy, just working the other way - null target = no Evasion applied, e.g. a
        /// preview with nothing selected yet). distanceTiles is the actual hex distance to the
        /// target this use (0/unknown = no bands/falloff applied) - only matters for a move with
        /// AccuracyBands or AccuracyFalloffPerTile set.
        /// </summary>
        /// <summary>
        /// Accuracy swing per Height-feature unit of height difference between attacker and
        /// target (e.g. shooting down at a lower target, or being shot at from below) - a
        /// first-pass placeholder rate, on request ("No numbers in mind for now, lets just
        /// test"). See GetHitChance's heightDifference parameter.
        /// </summary>
        public const float HeightAccuracyRatePerUnit = 0.05f;

        public float GetHitChance(BaseUnit attacker, BaseUnit target = null, Weapon sourceWeapon = null, int distanceTiles = 0, double heightDifference = 0.0)
        {
            float chance = BaseAccuracy;

            // Flight levels (on request): every level between attacker and target counts as one
            // more tile of distance (for AccuracyBands/AccuracyFalloffPerTile below) AND costs
            // FlightLevelAccuracyPenalty on its own. Terrain height (tile Height) still gives the
            // old signed per-unit bonus - shooting down is easier, up is harder - with the flight
            // part of heightDifference taken back out so it isn't counted twice.
            // A dive strike replaces all of that with its own per-step penalty.
            int levelGap = GetFlightLevelGap(attacker, target);
            if (DiveStepAccuracyPenalty > 0f)
                chance -= DiveStepAccuracyPenalty * GetDiveSteps(attacker, target, distanceTiles);
            else
            {
                double terrainDifference = heightDifference - (attacker.FlightAltitude - (target?.FlightAltitude ?? 0.0));
                chance += (float)terrainDifference * HeightAccuracyRatePerUnit;
                chance -= FlightLevelAccuracyPenalty * levelGap;
                distanceTiles += levelGap;
            }

            if (AccuracyBands != null)
            {
                foreach (var band in AccuracyBands)
                {
                    if (distanceTiles >= band.MinDistance && distanceTiles <= band.MaxDistance)
                    {
                        chance = band.Accuracy;
                        break;
                    }
                }
            }

            chance += attacker.EffectiveAccuracy * 0.001f;

            if (target != null)
                chance -= target.EffectiveEvasion * 0.001f;

            if (IsSpecialist(attacker, sourceWeapon))
                chance += sourceWeapon.SpecialistAccuracyBonus;

            // Falls off the further the target actually is, beyond the first (adjacent) tile.
            if (AccuracyFalloffPerTile > 0f && distanceTiles > 1)
                chance -= AccuracyFalloffPerTile * (distanceTiles - 1);

            // Knocked Down: -75% accuracy on anything the attacker attempts while prone.
            if (attacker.IsKnockedDown)
                chance *= 0.25f;

            // No upper clamp - accuracy is allowed to exceed 100%, giving buffer room before
            // accuracy-lowering effects (e.g. Blind) actually bring a hit below guaranteed.
            return Math.Max(chance, 0f);
        }

        /// <summary>
        /// This move's actual range for the given attacker: Range, plus sourceWeapon's
        /// SpecialistRangeBonus if the attacker specializes in it (e.g. a Cleric's mace head
        /// detaching on a chain to reach an extra tile). Unchanged for a racial move (sourceWeapon null).
        /// </summary>
        public int GetEffectiveRange(BaseUnit attacker, Weapon sourceWeapon)
        {
            return IsSpecialist(attacker, sourceWeapon) ? Range + sourceWeapon.SpecialistRangeBonus : Range;
        }

        /// <summary>
        /// Extra flat damage (of a possibly different DamageType than this move's own) a
        /// specialist deals on top of a normal hit - e.g. the Cleric's +3 Light damage on Mace
        /// Bash. (0, Sharp) if not a specialist or sourceWeapon doesn't grant one - check Amount
        /// before using Type.
        /// </summary>
        public (int Amount, DamageType Type) GetSpecialistBonusDamage(BaseUnit attacker, Weapon sourceWeapon)
        {
            if (!IsSpecialist(attacker, sourceWeapon) || sourceWeapon.SpecialistFlatDamageBonus <= 0 || !sourceWeapon.SpecialistFlatDamageBonusType.HasValue)
                return (0, DamageType.Sharp);

            return (sourceWeapon.SpecialistFlatDamageBonus, sourceWeapon.SpecialistFlatDamageBonusType.Value);
        }

        /// <summary>
        /// Stat difference that doubles (or halves) the odds of an affliction landing - see
        /// GetStatusEffectChance. Lower = stats matter more.
        /// </summary>
        public const float AfflictionOddsDoublingPoints = 10f;

        /// <summary>Chance (0-1) this hit's main InflictsStatusEffect lands on target - see the static overload.</summary>
        public float GetStatusEffectChance(BaseUnit attacker, BaseUnit target) =>
            GetStatusEffectChance(attacker, target, StatusEffectChance, DamageType);

        /// <summary>Chance (0-1) this hit's SecondaryStatusEffect lands, scaled by the secondary damage type's stats.</summary>
        public float GetSecondaryStatusEffectChance(BaseUnit attacker, BaseUnit target) =>
            GetStatusEffectChance(attacker, target, SecondaryStatusEffectChance, HasSecondaryDamage ? SecondaryDamageType : DamageType);

        /// <summary>
        /// Chance (0-1) an affliction from a unit's attack/spell lands. The base chance is
        /// converted to odds and scaled by the attacker's power vs the target's resistance:
        ///   odds' = odds * 2^((power - resist) / AfflictionOddsDoublingPoints)
        /// where power/resist are STR vs DEF for a physical source type (Sharp/Blunt) and
        /// INT vs RES for everything else. Equal stats leave the base chance unchanged. The
        /// odds form keeps the result inside (0, 1) without a hard cap. A base chance of
        /// 100% (guaranteed) or 0% is returned untouched. Afflictions from tiles/weather/
        /// objects don't come through here - see StatusEffect.GetTileAfflictionChance.
        /// </summary>
        public static float GetStatusEffectChance(BaseUnit attacker, BaseUnit target, float baseChance, DamageType sourceType)
        {
            if (baseChance >= 1f || baseChance <= 0f || attacker == null || target == null)
                return baseChance;

            bool physical = sourceType.IsPhysical();
            int power = physical ? attacker.EffectiveStrength : attacker.EffectiveIntelligence;
            int resist = physical ? target.TotalDefense : target.TotalResistance;

            double odds = baseChance / (1.0 - baseChance);
            odds *= Math.Pow(2.0, (power - resist) / AfflictionOddsDoublingPoints);
            return (float)(odds / (1.0 + odds));
        }

        /// <summary>
        /// Chance (0-1) this hit knocks the target down: KnockdownChanceIfStrongerSTR if the
        /// attacker's Strength beats the target's Strength + Defense (Defense standing in for
        /// Armor), KnockdownChanceOtherwise if not. 0 if this move can't inflict Knockdown at all.
        /// </summary>
        public float GetKnockdownChance(BaseUnit attacker, BaseUnit target)
        {
            if (!CanInflictKnockdown)
                return 0f;

            return attacker.EffectiveStrength > target.EffectiveStrength + target.TotalDefense
                ? KnockdownChanceIfStrongerSTR
                : KnockdownChanceOtherwise;
        }

        private static bool IsSpecialist(BaseUnit attacker, Weapon sourceWeapon)
        {
            return sourceWeapon != null && sourceWeapon.Type.HasValue
                && attacker.WeaponSpecializations.Contains(sourceWeapon.Type.Value);
        }

        /// <summary>Tiles a hit target is knocked back, given the damage actually dealt.</summary>
        public int GetKnockbackTiles(int damageDealt)
        {
            if (KnockbackBase <= 0 && KnockbackDamagePerTile <= 0)
                return 0;

            int bonus = KnockbackDamagePerTile > 0 ? damageDealt / KnockbackDamagePerTile : 0;
            return KnockbackBase + bonus;
        }

        /// <summary>Whether this hit is guaranteed to crit, given whether it's a backstab (see IsBackstab).</summary>
        public bool IsGuaranteedCrit(bool isBackstab) => isBackstab && GuaranteedCritOnBackstab;

        /// <summary>
        /// True if the attacker is standing directly behind the target - i.e. on the tile
        /// opposite the direction the target is Facing. Only meaningful at range 1 (adjacent
        /// tiles); returns false for anything else.
        /// </summary>
        public static bool IsBackstab(HexGrid grid, BaseUnit attacker, BaseUnit target)
        {
            var attackerHex = grid.WorldToHex(attacker.Position);
            var targetHex = grid.WorldToHex(target.Position);

            HexDirection? directionToAttacker = grid.GetDirectionToNeighbor(targetHex.col, targetHex.row, attackerHex.col, attackerHex.row);
            return directionToAttacker.HasValue && directionToAttacker.Value == target.Facing.Opposite();
        }
    }
}
