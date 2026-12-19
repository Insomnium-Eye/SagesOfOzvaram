using System;
using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Affliction helpers shared by cleansing (Minor Cleanse) and the dev console's "afflict"
    /// command: what can be cleansed off a unit and what it costs, and one place to put any
    /// affliction on a unit by name.
    /// </summary>
    public static class Afflictions
    {
        /// <summary>MP it costs to cleanse a tiered affliction, by StatusRank (index = (int)rank): Weak 1, Minor 2, Moderate 3, Major 4, Severe 5.</summary>
        public static readonly int[] CleanseCostByRank = { 1, 2, 3, 4, 5 };

        /// <summary>MP it costs to cleanse an affliction with no severity (Stunned, Snared, Silenced, Marked, Poisoned, ...).</summary>
        public const int UntieredCleanseCost = 2;

        /// <summary>Afflictions that are game mechanics rather than something a cleanse should touch.</summary>
        private static readonly HashSet<string> NeverCleansable = new HashSet<string> { "Summoning Curse" };

        /// <summary>One affliction a cleanse could remove: its display name, MP cost, and how to remove it.</summary>
        public sealed class Cleansable
        {
            public string Name { get; init; }
            public int Cost { get; init; }
            public Action Remove { get; init; }
        }

        /// <summary>The severity of a status effect: its Rank if it has one, else parsed from a "Weak Root"-style name, else null.</summary>
        public static StatusRank? GetRank(StatusEffect effect)
        {
            if (effect.Rank.HasValue)
                return effect.Rank.Value;
            return StatusEffect.TryParseTieredName(effect.Name, out var rank, out _) ? rank : null;
        }

        /// <summary>MP cost to cleanse this effect (see CleanseCostByRank/UntieredCleanseCost).</summary>
        public static int CleanseCost(StatusEffect effect)
        {
            var rank = GetRank(effect);
            return rank.HasValue ? CleanseCostByRank[(int)rank.Value] : UntieredCleanseCost;
        }

        /// <summary>
        /// Every affliction a cleanse could remove from `unit`: its Affliction-type status
        /// effects (skipping CannotBeDispelled ones and NeverCleansable mechanics), plus the two
        /// afflictions that still live in BaseUnit fields rather than as StatusEffects - generic
        /// Bleeding (BleedPercentPerTurn) and Slowed (SpeedReductionPercent).
        /// </summary>
        public static List<Cleansable> GetCleansable(BaseUnit unit)
        {
            var list = new List<Cleansable>();
            foreach (var effect in unit.Afflictions.ToList())
            {
                if (effect.CannotBeDispelled || NeverCleansable.Contains(effect.Name))
                    continue;
                var e = effect;
                list.Add(new Cleansable
                {
                    Name = e.Name,
                    Cost = CleanseCost(e),
                    Remove = () =>
                    {
                        if (e.Name == "Knocked Down")
                            unit.ClearKnockdown();
                        else
                            unit.RemoveStatusEffect(e.Name);
                    },
                });
            }

            if (unit.BleedPercentPerTurn > 0f)
                list.Add(new Cleansable { Name = "Bleeding", Cost = UntieredCleanseCost, Remove = () => unit.BleedPercentPerTurn = 0f });

            if (unit.SpeedReductionPercent > 0f && unit.SpeedReductionTurnsRemaining > 0)
                list.Add(new Cleansable { Name = "Slowed", Cost = UntieredCleanseCost, Remove = unit.ClearSpeedReduction });

            return list;
        }

        // ------------------------------------------------------------ Dev console

        /// <summary>Affliction names the dev console's "afflict" command accepts (case-insensitive, spaces optional).</summary>
        public static readonly string[] ConsoleNames =
        {
            "Bleeding", "Burning", "Frostbite", "Poisoned", "Snared", "Stunned", "Silenced",
            "IceNova", "Slowed", "Marked", "KnockedDown", "Blind", "Root",
        };

        /// <summary>Tiered afflictions, where the console's [Rank] argument matters.</summary>
        public static readonly HashSet<string> RankedConsoleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Bleeding", "Burning", "Frostbite",
        };

        /// <summary>
        /// Put the affliction named `name` (one of ConsoleNames) on `target` through the same
        /// code the game's real sources use, so it behaves identically. `source` may be null (no
        /// one to credit aggro to). Returns a short description of what was applied, or null if
        /// the name isn't recognised. `turns` is ignored by afflictions with no duration
        /// (Bleeding, Knocked Down, Blind).
        /// </summary>
        public static string Apply(BaseUnit target, string name, StatusRank rank, int turns, BaseUnit source)
        {
            string key = name.Replace(" ", "").ToLowerInvariant();
            switch (key)
            {
                case "bleeding":
                case "bleed":
                    target.BleedPercentPerTurn = Math.Max(target.BleedPercentPerTurn, BleedEffect.GetPercent(rank));
                    target.BleedSource = source;
                    return $"{rank} Bleeding ({target.BleedPercentPerTurn * 100f:0}% max HP per turn)";
                case "burning":
                case "burn":
                    if (target.IsFamilyBlocked(StatusEffect.BurningFamily))
                        return "nothing - it can't catch fire right now (Wet?)";
                    StatusEffect.ApplyOrRefreshBurning(target, turns, source, rank);
                    return $"{rank} Burning for {turns} turns";
                case "frostbite":
                    StatusEffect.ApplyOrRefreshFrostbite(target, rank, turns, source);
                    return $"{rank} Frostbite for {turns} turns";
                case "poisoned":
                case "poison":
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Poisoned",
                        Type = StatusEffectType.Affliction,
                        Timing = StatusEffectTiming.EndOfTurn,
                        TurnTrigger = StatusEffectTurnTrigger.AffectedUnitsTurn,
                        TurnsRemaining = turns,
                        DamagePercentMaxHPPerTick = 0.05f,
                        Source = source,
                    });
                    return $"Poisoned for {turns} turns";
                case "snared":
                case "snare":
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Snared",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = turns,
                        PreventsMovement = true,
                        Source = source,
                    });
                    return $"Snared for {turns} turns";
                case "stunned":
                case "stun":
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Stunned",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = turns,
                        RestrictsActions = true,
                        EndEffectLabel = "Break Stun",
                        EndEffectAPCost = BaseUnit.StunBreakAPCost,
                        Source = source,
                    });
                    return $"Stunned for {turns} turns";
                case "silenced":
                case "silence":
                    target.ApplyStatusEffect(StatusEffect.CreateSilenced(source, RollingDuration.Fixed(turns)));
                    return $"Silenced for {turns} turns";
                case "icenova":
                    target.ApplyStatusEffect(StatusEffect.CreateIceNova(turns, source));
                    return $"Ice Nova for {turns} turns";
                case "slowed":
                case "slow":
                    target.ApplySpeedReduction(0.30f, turns);
                    return $"Slowed (-30% Speed) for {turns} turns";
                case "marked":
                case "mark":
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Marked",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = turns,
                        DamageTakenPercentBonus = 0.15f,
                        Source = source,
                    });
                    return $"Marked for {turns} turns";
                case "knockeddown":
                case "knockdown":
                    target.ApplyKnockdown(Knockback.CollisionStandUpAPCost);
                    return "Knocked Down";
                case "blind":
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Weak Blind",
                        Type = StatusEffectType.Affliction,
                        AccuracyReductionPercent = 0.40f,
                        Source = source,
                    });
                    return "Weak Blind (-40% Accuracy)";
                case "root":
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Weak Root",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = turns,
                        PreventsMovement = true,
                        ZeroesEvasion = true,
                        Source = source,
                    });
                    return $"Weak Root for {turns} turns";
                default:
                    return null;
            }
        }
    }
}
