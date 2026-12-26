using System;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// The heal system: every spell/ability heal goes through Apply, so healing is typed, logged
    /// and measured in one place. Healing has its own typing, like damage (Move.HealType - e.g.
    /// Tez's Mercy is Light; null = plain, untyped healing).
    ///
    /// Planned (README TO DO): Demons and Undead take DAMAGE instead of healing from a LIGHT heal.
    /// That check belongs at the top of Apply once those unit types exist.
    /// </summary>
    public static class Healing
    {
        /// <summary>What a heal actually did: HP restored (after the max-HP cap) out of the amount attempted.</summary>
        public readonly record struct HealResult(int Healed, int Attempted, DamageType? Type)
        {
            public bool WasWasted => Attempted > 0 && Healed == 0;
        }

        /// <summary>How much `move` heals `target` for, before the max-HP cap: HealFlat (+ the healer's INT scaling, see Move.GetHealFlat) + HealPercentMaxHP of the target's max HP, doubled if `target.Types` contains Move.HealsDoubleForType (e.g. Chitin Ward healing a Roachlin).</summary>
        public static int GetAmount(Move move, BaseUnit target, BaseUnit healer = null)
        {
            int amount = move.GetHealFlat(healer) + (int)Math.Round(target.EffectiveMaxHP * move.HealPercentMaxHP);
            if (move.HealsDoubleForType != null && target.Types.Contains(move.HealsDoubleForType))
                amount *= 2;
            return amount;
        }

        /// <summary>Heal `target` by `move`'s amount, typed by move.HealType.</summary>
        public static HealResult Apply(BaseUnit healer, BaseUnit target, Move move) =>
            Apply(healer, target, GetAmount(move, target, healer), move.HealType, move.Name);

        /// <summary>Heal `target` by `amount` (capped at its max HP), logging who healed whom, with what, and how much.</summary>
        public static HealResult Apply(BaseUnit healer, BaseUnit target, int amount, DamageType? type, string sourceName)
        {
            if (target == null || amount <= 0)
                return new HealResult(0, Math.Max(0, amount), type);

            int before = target.HP;
            target.Heal(amount);
            int healed = target.HP - before;

            string typeText = type.HasValue ? $" {type.Value}" : "";
            string who = healer == null || healer == target ? target.Name : $"{healer.Name} -> {target.Name}";
            GameLogger.Log($"[heal] {who}: {sourceName}{typeText} heals {healed} HP (attempted {amount}, now {target.HP}/{target.EffectiveMaxHP})");
            return new HealResult(healed, amount, type);
        }

        /// <summary>Short label for a heal type, for tooltips/log lines: "Light", or "" for untyped healing.</summary>
        public static string TypeLabel(DamageType? type) => type.HasValue ? type.Value.ToString() : "";
    }
}
