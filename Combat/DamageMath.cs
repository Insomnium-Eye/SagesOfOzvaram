namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Every individual term behind one Move.GetDamage result (see Move.GetDamageBreakdown) - on
    /// request, so a combat log line can show its own math instead of just the final number. Pure
    /// display data, same role AttackOutcome already plays - not read by any further game logic.
    /// A field left at its default (0/false) means that term didn't apply to this particular hit
    /// (e.g. AttackerEffectiveIntelligence/IntelligenceDivisor/IntBonus all stay 0 for a move with
    /// no INT scaling at all).
    /// </summary>
    public class DamageBreakdown
    {
        public float FlatBase;

        public int AttackerEffectiveStrength;
        public float StrengthDivisor;
        public float StrBonus;

        /// <summary>Move.DefenseDivisor (Golem Slam): the attacker's Defense, the divisor and the resulting bonus.</summary>
        public int AttackerDefense;
        public float DefenseDivisor;
        public float DefBonus;

        public int AttackerEffectiveIntelligence;
        public float IntelligenceDivisor;
        public float IntBonus;

        public bool GuardMultiplierApplied;
        public float GuardMultiplier;

        public float SpecialistIntelligenceDivisor;
        public float SpecialistIntBonus;

        /// <summary>Mana Burn (Move.DamagePerTargetMP): the target's MP at the time, the per-MP rate, and the resulting bonus. NoManaToBurn = the target had none, so the whole hit is 0.</summary>
        public int TargetMP;
        public float DamagePerTargetMP;
        public float TargetMPBonus;
        public bool NoManaToBurn;

        /// <summary>Divine Rebuke (Move.DamageByTargetAggro): the target's aggro toward the attacker that set FlatBase.</summary>
        public int TargetAggro;
        public bool UsesTargetAggro;
        /// <summary>Divine Rebuke's INT scaling: the % its aggro damage was raised by (INT x Move.AggroDamagePercentPerInt). IntBonus holds the resulting amount.</summary>
        public float AggroIntPercent;

        /// <summary>0 = this move doesn't scale off the equipped weapon's AttackPower at all (e.g. Arrow Rain: 0.5 = +50%, added ON TOP of FlatBase rather than replacing it - see Move.WeaponDamagePercent).</summary>
        public float WeaponDamagePercent;
        public float WeaponDamageBonus;

        /// <summary>Mighty Slash (Move.WeaponAttackMultiplier): the equipped weapon's own first Attack, fully resolved as a normal hit, BEFORE this move's multiplier - and the multiplier itself (e.g. 1.5 = 150%). 0 = this move doesn't work this way.</summary>
        public int WeaponNormalDamage;
        public float WeaponAttackMultiplier;

        /// <summary>The same value Move.GetDamage returns - FlatBase + every bonus term above, rounded. Pre-crit, pre-mitigation.</summary>
        public int Total;
    }

    /// <summary>
    /// Every individual term behind one BaseUnit.TakeDamage call (see its own return value) - on
    /// request, so a combat log line can show exactly how the move's pre-mitigation damage
    /// (DamageBreakdown.Total, crit-multiplied if it crit) became the actual HP lost: a racial
    /// vulnerability and/or a Marked-style DamageTakenPercentBonus inflating it, then DEF/RES
    /// mitigating a portion back off. Pure display data, same role DamageBreakdown plays.
    /// </summary>
    public class DamageMitigationBreakdown
    {
        /// <summary>The damage passed INTO TakeDamage - already crit-multiplied if this hit crit, not yet adjusted by anything below.</summary>
        public int InputDamage;

        /// <summary>0 = no racial vulnerability applied (see Combat.RaceCatalog.RacialModifiers.DamageVulnerabilities).</summary>
        public float VulnerabilityPercent;

        /// <summary>Net status-based modifier for this DamageType (e.g. -0.30 for Fire vs a Wet target), applied before mitigation. 0 = none. See StatusEffect.DamageTypeTakenModifiers.</summary>
        public float StatusTypeModifierPercent;

        /// <summary>Name(s) of the effect(s) behind StatusTypeModifierPercent, for the damage log (e.g. "Wet").</summary>
        public string StatusTypeModifierSource;

        /// <summary>0 = no Marked-style bonus applied (see StatusEffect.DamageTakenPercentBonus).</summary>
        public float MarkedBonusPercent;

        /// <summary>0 = no damage-taken reduction applied (see StatusEffect.DamageTakenReductionPercent, e.g. Guarded).</summary>
        public float GuardedReductionPercent;

        /// <summary>The target's EffectiveDefense or EffectiveResistance, whichever actually mitigated this hit - see IsPhysical.</summary>
        public float MitigationPercent;

        /// <summary>True = MitigationPercent is EffectiveDefense (a physical DamageType); false = EffectiveResistance.</summary>
        public bool IsPhysical;

        /// <summary>The actual amount subtracted from the target's HP/shield - every term above, applied in order, rounded.</summary>
        public int FinalDamage;
    }
}
