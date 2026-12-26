using System;
using System.Linq;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Shield Wall's damage-reduction aura (Move.IsShieldWallAura), on request: "a short, but
    /// very strong damage mitigator for the caster and all allies within 3 tiles... reduce all
    /// incoming damage by 50% until the start of the warrior's next turn... act like an aura,
    /// like the cleric's aura spells, following the warrior wherever he goes." Casting it grants
    /// every living ally currently within range (the caster included) a "Shielded" copy of
    /// StatusEffect.DamageTakenReductionPercent - the exact same flat "last, off everything"
    /// mitigation Guarded already uses in BaseUnit.TakeDamage, so "all incoming damage" needs no
    /// changes there at all.
    ///
    /// Unlike Heal Aura (Game1.HealAura.cs), which only ever pulses a one-shot heal, this grants
    /// a genuinely PERSISTENT buff to everyone currently in range, so it must be explicitly
    /// revoked rather than left to tick out on its own: from a unit that steps out of range
    /// (RefreshShieldWallAura, called from the same OnUnitEnteredTile movement hook Heal Aura
    /// uses, so it re-evaluates on every kind of movement - walking, knockback, blinks,
    /// teleports), and from everyone at once when the aura itself ends at the start of the
    /// caster's own next turn (OnUnitTurnStartedShieldWallAura). Both the aura-source marker
    /// (StatusEffect.ShieldWallAuraRadius) and every granted "Shielded" copy use TurnsRemaining =
    /// -1 (same as a Heal Aura toggle) specifically so BaseUnit.TickStatusEffects' own generic
    /// countdown - which runs BEFORE UnitTurnStarted fires - never removes the aura-source marker
    /// out from under OnUnitTurnStartedShieldWallAura before it gets a chance to clean up the
    /// granted copies too.
    /// </summary>
    public partial class Game1
    {
        private const string ShieldWallGrantedName = "Shielded";

        private void CastShieldWallAura(SpellCard card)
        {
            var move = card.Effect;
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
                TurnsRemaining = -1, // torn down explicitly at the caster's own next turn start, not by the generic countdown
                ShieldWallAuraRadius = move.ShieldWallAuraRadius,
                ShieldWallReductionPercent = move.ShieldWallReductionPercent,
                Source = _playerUnit,
            };
            _playerUnit.ApplyStatusEffect(aura);
            GameLogger.Log($"[aura] {_playerUnit.Name} raises {aura.Name}: -{aura.ShieldWallReductionPercent * 100f:0}% damage taken for allies within {aura.ShieldWallAuraRadius} tiles, until {_playerUnit.Name}'s next turn");
            ShowCombatMessage($"{_playerUnit.Name} raises {aura.Name} - allies within {aura.ShieldWallAuraRadius} tiles take {aura.ShieldWallReductionPercent * 100f:0}% less damage until {_playerUnit.Name}'s next turn.");

            RefreshShieldWallAura(_playerUnit, aura, _hexGrid.WorldToHex(_playerUnit.Position), announce: false);

            RemoveCardFromHand(card);
            _cardMenuActive = false;
            _turnMenuIndex = 0;
            _turnMenuActive = true;
        }

        /// <summary>Recompute exactly who should currently be Shielded by `aura`: grants it to every living ally now within range that didn't already have it, revokes it from anyone who's fallen out of range since the last check.</summary>
        private void RefreshShieldWallAura(BaseUnit bearer, StatusEffect aura, (int col, int row) center, bool announce)
        {
            var team = GetTeamRoot(bearer);
            var inRange = _units.Where(u => u.IsAlive && GetTeamRoot(u) == team
                    && _hexGrid.GetDistance(center.col, center.row, _hexGrid.WorldToHex(u.Position).col, _hexGrid.WorldToHex(u.Position).row) <= aura.ShieldWallAuraRadius)
                .ToList();

            int left = 0;
            foreach (var leaving in aura.ShieldWallCurrentMembers.Where(u => !inRange.Contains(u)).ToList())
            {
                if (leaving.StatusEffects.FirstOrDefault(e => e.Name == ShieldWallGrantedName)?.ShieldWallGrantedBy == bearer)
                {
                    leaving.RemoveStatusEffect(ShieldWallGrantedName);
                    left++;
                }
                aura.ShieldWallCurrentMembers.Remove(leaving);
            }

            int joined = 0;
            foreach (var joining in inRange.Where(u => !aura.ShieldWallCurrentMembers.Contains(u)))
            {
                joining.ApplyStatusEffect(new StatusEffect
                {
                    Name = ShieldWallGrantedName,
                    Type = StatusEffectType.Buff,
                    TurnsRemaining = -1, // revoked explicitly (leaving range, or the aura ending), not a countdown
                    DamageTakenReductionPercent = aura.ShieldWallReductionPercent,
                    ShieldWallGrantedBy = bearer,
                    Source = bearer,
                });
                aura.ShieldWallCurrentMembers.Add(joining);
                joined++;
            }

            if (!announce)
                return;
            if (joined > 0)
                ShowCombatMessage($"{bearer.Name}'s {aura.Name} now shields {aura.ShieldWallCurrentMembers.Count} {(aura.ShieldWallCurrentMembers.Count == 1 ? "unit" : "units")}.");
            if (left > 0)
                ShowCombatMessage($"{left} {(left == 1 ? "unit" : "units")} stepped out of {bearer.Name}'s {aura.Name}.");
        }

        /// <summary>
        /// Movement rule hook (OnUnitEnteredTile): re-evaluate every active Shield Wall aura's
        /// membership whenever ANY unit moves - the mover might be an aura's own bearer (its
        /// center just shifted) or simply an ally stepping into or out of someone else's range.
        /// </summary>
        private void ApplyShieldWallAuraOnEnter(BaseUnit unit, (int col, int row) tile)
        {
            foreach (var bearer in _units.Where(u => u.IsAlive).ToList())
            {
                var aura = bearer.StatusEffects.FirstOrDefault(e => e.ShieldWallAuraRadius > 0);
                if (aura == null)
                    continue;
                var center = bearer == unit ? tile : _hexGrid.WorldToHex(bearer.Position);
                RefreshShieldWallAura(bearer, aura, center, announce: true);
            }
        }

        /// <summary>Start of a unit's turn: if it bears an active Shield Wall aura, it's served its one turn - strip the granted "Shielded" copy from every unit currently holding one from it, then remove the aura source itself.</summary>
        private void OnUnitTurnStartedShieldWallAura(BaseUnit unit)
        {
            if (unit == null || !unit.IsAlive)
                return;

            foreach (var aura in unit.StatusEffects.Where(e => e.ShieldWallAuraRadius > 0).ToList())
            {
                foreach (var member in aura.ShieldWallCurrentMembers.ToList())
                {
                    if (member.StatusEffects.FirstOrDefault(e => e.Name == ShieldWallGrantedName)?.ShieldWallGrantedBy == unit)
                        member.RemoveStatusEffect(ShieldWallGrantedName);
                }
                aura.ShieldWallCurrentMembers.Clear();
                unit.RemoveStatusEffect(aura.Name);
                GameLogger.Log($"[aura] {unit.Name}'s {aura.Name} ends - its turn has come");
                ShowCombatMessage($"{unit.Name}'s {aura.Name} comes down.");
            }
        }
    }
}
