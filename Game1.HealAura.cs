using System;
using System.Linq;
using Microsoft.Xna.Framework;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Heal auras (Move.IsHealAura, e.g. Halo of Tez) and free toggles (StatusEffect.ToggleOffLabel).
    /// Casting puts a lasting buff on the caster. Every one of the caster's turns it pays the
    /// upkeep MP (can't = the aura ends), then heals every ally within the radius, the caster
    /// included. It lasts until the caster picks "End ..." on its turn menu, runs out of MP, or
    /// it's dispelled. Passive heals draw no aggro.
    ///
    /// The aura lingers around the bearer in real time (the movement rule, Game1.Movement.cs):
    /// every tile the bearer passes through heals allies within range of THAT tile, and an ally
    /// moving into range of a bearer is healed too - each ally at most once per bearer turn
    /// (StatusEffect.AuraTouchedThisTurn, reset when the bearer's turn starts).
    /// </summary>
    public partial class Game1
    {
        private void CastHealAura(SpellCard card)
        {
            var move = card.Effect;
            if (_playerUnit.StatusEffects.Any(e => e.Name == move.Name))
            {
                ShowCombatMessage($"{move.Name} is already active - end it from the turn menu first.");
                return;
            }
            int apCost = _playerUnit.GetEffectiveAPCost(move, null);
            if (apCost > _playerUnit.CurrentAP || move.MPCost > _playerUnit.CurrentMP)
            {
                ShowCombatMessage($"Not enough AP/MP for {move.Name}.");
                return;
            }

            _playerUnit.SpendAP(apCost);
            _playerUnit.CurrentMP = Math.Max(0, _playerUnit.CurrentMP - move.MPCost);

            var aura = new StatusEffect
            {
                Name = move.Name,
                Type = StatusEffectType.Buff,
                TurnsRemaining = -1, // until turned off, unpaid or dispelled
                HealAuraRadius = move.HealAuraRadius,
                HealAuraAmount = move.GetHealAuraAmount(_playerUnit),
                HealAuraType = move.HealType,
                UpkeepMP = move.HealAuraUpkeepMP,
                ToggleOffLabel = $"End {move.Name}",
                Source = _playerUnit,
            };
            _playerUnit.ApplyStatusEffect(aura);
            GameLogger.Log($"[aura] {_playerUnit.Name} raises {aura.Name}: heals allies within {aura.HealAuraRadius} for {aura.HealAuraAmount} each turn, {aura.UpkeepMP} MP/turn");
            ShowCombatMessage($"{_playerUnit.Name} raises {aura.Name} - allies within {aura.HealAuraRadius} tiles heal {aura.HealAuraAmount} HP each turn ({aura.UpkeepMP} MP/turn).");

            // First pulse right away, so casting it does something this turn.
            PulseHealAura(_playerUnit, aura, _hexGrid.WorldToHex(_playerUnit.Position));

            RemoveCardFromHand(card);
            _cardMenuActive = false;
            _turnMenuIndex = 0;
            _turnMenuActive = true;
        }

        /// <summary>Start of a unit's turn: each of its heal auras charges upkeep (ending if unpaid) and pulses.</summary>
        private void OnUnitTurnStartedHealAura(BaseUnit unit)
        {
            if (unit == null || !unit.IsAlive)
                return;

            foreach (var aura in unit.StatusEffects.Where(e => e.HealAuraRadius > 0).ToList())
            {
                if (aura.UpkeepMP > 0)
                {
                    if (unit.CurrentMP < aura.UpkeepMP)
                    {
                        unit.RemoveStatusEffect(aura.Name);
                        GameLogger.Log($"[aura] {unit.Name}'s {aura.Name} fades - {unit.CurrentMP} MP, needs {aura.UpkeepMP}");
                        ShowCombatMessage($"{unit.Name}'s {aura.Name} fades - not enough MP to sustain it.");
                        continue;
                    }
                    unit.CurrentMP -= aura.UpkeepMP;
                }
                aura.AuraTouchedThisTurn.Clear(); // a new turn: everyone can be healed again
                PulseHealAura(unit, aura, _hexGrid.WorldToHex(unit.Position));
            }
        }

        /// <summary>Heal every living ally of `bearer` within the aura's radius of `center` (bearer included) that it hasn't healed yet this turn.</summary>
        private void PulseHealAura(BaseUnit bearer, StatusEffect aura, (int col, int row) center)
        {
            var team = GetTeamRoot(bearer);
            int healedCount = 0;
            foreach (var ally in _units.Where(u => u.IsAlive && GetTeamRoot(u) == team).ToList())
            {
                var hex = ally == bearer ? center : _hexGrid.WorldToHex(ally.Position);
                if (_hexGrid.GetDistance(center.col, center.row, hex.col, hex.row) > aura.HealAuraRadius)
                    continue;
                if (TryAuraHeal(bearer, aura, ally))
                    healedCount++;
            }
            if (healedCount > 0)
                ShowCombatMessage($"{bearer.Name}'s {aura.Name} mends {healedCount} {(healedCount == 1 ? "ally" : "allies")} for {aura.HealAuraAmount} HP.");
        }

        /// <summary>Heal `ally` from `aura` unless it was already touched this turn. Marks it touched only if it actually needed healing, so a full-HP ally passed early can still benefit later in the turn if it gets hurt.</summary>
        private bool TryAuraHeal(BaseUnit bearer, StatusEffect aura, BaseUnit ally)
        {
            if (aura.AuraTouchedThisTurn.Contains(ally) || ally.HP >= ally.EffectiveMaxHP)
                return false;
            aura.AuraTouchedThisTurn.Add(ally);
            var result = Healing.Apply(bearer, ally, aura.HealAuraAmount, aura.HealAuraType, aura.Name);
            ShowHealFeedback(ally, result);
            return result.Healed > 0;
        }

        /// <summary>
        /// Movement rule hook (OnUnitEnteredTile): `unit` just entered `tile`. If it bears heal
        /// auras they pulse from that tile; if it's an ally entering a bearer's range, it's healed.
        /// Once per ally per bearer turn either way.
        /// </summary>
        private void ApplyHealAurasOnEnter(BaseUnit unit, (int col, int row) tile)
        {
            foreach (var aura in unit.StatusEffects.Where(e => e.HealAuraRadius > 0).ToList())
                PulseHealAura(unit, aura, tile);

            var team = GetTeamRoot(unit);
            foreach (var bearer in _units.Where(b => b != unit && b.IsAlive && GetTeamRoot(b) == team).ToList())
            {
                var bearerHex = _hexGrid.WorldToHex(bearer.Position);
                foreach (var aura in bearer.StatusEffects.Where(e => e.HealAuraRadius > 0))
                {
                    if (_hexGrid.GetDistance(bearerHex.col, bearerHex.row, tile.col, tile.row) > aura.HealAuraRadius)
                        continue;
                    if (TryAuraHeal(bearer, aura, unit))
                        ShowCombatMessage($"{unit.Name} steps into {bearer.Name}'s {aura.Name} and is mended for {aura.HealAuraAmount} HP.");
                }
            }
        }

        /// <summary>Switch off a toggle effect (the turn menu's free "End ..." option).</summary>
        private void EndToggleEffect(BaseUnit unit, string effectName, bool manual)
        {
            if (!unit.StatusEffects.Any(e => e.Name == effectName))
                return;
            unit.RemoveStatusEffect(effectName);
            GameLogger.Log($"[aura] {unit.Name} ends {effectName}{(manual ? "" : " (forced)")}");
            ShowCombatMessage($"{unit.Name} lets {effectName} fade.");
        }

        /// <summary>World-space: a faint golden ring marking each visible heal aura's edge.</summary>
        private void DrawHealAuras(GameTime gameTime)
        {
            var visible = (!_testModeActive && _playerUnit != null) ? GetVisibleTilesForTeam(GetTeamRoot(_playerUnit)) : null;
            float pulse = 0.75f + 0.25f * (float)Math.Sin(gameTime.TotalGameTime.TotalSeconds * 2.0);
            foreach (var bearer in _units.Where(u => u.IsAlive))
            {
                var aura = bearer.StatusEffects.FirstOrDefault(e => e.HealAuraRadius > 0);
                if (aura == null)
                    continue;
                var center = _hexGrid.WorldToHex(bearer.Position);
                if (visible != null && !visible.Contains(center))
                    continue;
                foreach (var (col, row) in _hexGrid.GetHexesInRadius(center.col, center.row, aura.HealAuraRadius))
                {
                    if (!_hexGrid.IsInBounds(col, row) || _hexGrid.GetDistance(center.col, center.row, col, row) != aura.HealAuraRadius)
                        continue;
                    DrawHexFilled(_hexGrid.HexToWorld(col, row), new Color(255, 225, 130, (int)(18 * pulse)), new Color(255, 225, 130, (int)(90 * pulse)));
                }
            }
        }
    }
}
