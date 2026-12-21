using System.Linq;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Status effects that heal at the start AND end of the affected unit's own turns
    /// (StatusEffect.TurnStartEndHeal, e.g. Dawn and Dusk). The amount is fixed when the buff
    /// is cast; healing goes through Combat.Healing (typed, logged) and draws no aggro.
    /// </summary>
    public partial class Game1
    {
        private void OnUnitTurnStartedTurnHeals(BaseUnit unit) => ApplyTurnHeals(unit, "start");

        private void OnUnitTurnEndedTurnHeals(BaseUnit unit) => ApplyTurnHeals(unit, "end");

        private void ApplyTurnHeals(BaseUnit unit, string when)
        {
            if (unit == null || !unit.IsAlive)
                return;

            foreach (var effect in unit.StatusEffects.Where(e => e.TurnStartEndHeal > 0).ToList())
            {
                if (unit.HP >= unit.EffectiveMaxHP)
                {
                    GameLogger.Log($"[heal] {unit.Name}: {effect.Name} ({when} of turn) - already at full HP");
                    continue;
                }
                var result = Healing.Apply(effect.Source, unit, effect.TurnStartEndHeal, effect.TurnStartEndHealType, $"{effect.Name} ({when} of turn)");
                ShowHealFeedback(unit, result);
                if (result.Healed > 0)
                    ShowCombatMessage($"{effect.Name} restores {result.Healed} HP to {unit.Name} ({unit.HP}/{unit.EffectiveMaxHP}).");
            }
        }
    }
}
