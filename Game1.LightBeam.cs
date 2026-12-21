using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Light beams (Move.LightBeamTurns &gt; 0, e.g. Dawnfire Smite): the caster picks a tile
    /// within Range (through the same tile-targeting mode as Hallowed Ward, see Game1.Reveal.cs)
    /// and a pillar of light strikes it, then stays there for LightBeamTurns of the caster's own
    /// turns.
    ///   - The strike: an enemy/neutral unit on the tile takes the move's Light damage (always
    ///     hits) and is Blinded; an ally there is healed instead.
    ///   - While it stands: an enemy/neutral unit that enters the tile by ANY movement (walking,
    ///     knockback, charges, blinks, leaps, teleports - see Game1.Movement.cs), or starts its
    ///     turn on it, takes half the strike's damage as Light; an ally is slightly healed
    ///     (LightBeamAllyHealPercent of max HP, Light healing). Every entry counts, so a unit
    ///     knocked back and forth through it is hit each time it passes.
    /// "Ally" = the caster's own team (GetTeamRoot).
    /// </summary>
    public partial class Game1
    {
        private sealed class LightBeam
        {
            public BaseUnit Caster;
            public (int col, int row) Tile;
            public int TurnsRemaining;
            /// <summary>The full strike damage, fixed at cast time (the caster's INT then).</summary>
            public int StrikeDamage;
            public string SourceName;
        }

        private readonly List<LightBeam> _lightBeams = new List<LightBeam>();

        /// <summary>% of max HP an ally regains from walking through/standing in a beam.</summary>
        private const float LightBeamAllyHealPercent = 0.05f;

        /// <summary>How long the strike's Blind lasts (the target's own turns).</summary>
        private const int LightBeamBlindTurns = 2;

        private static int LingeringBeamDamage(LightBeam beam) => Math.Max(1, beam.StrikeDamage / 2);

        // ------------------------------------------------------------ Casting

        /// <summary>Opens the shared tile-targeting mode (Game1.Reveal.cs) for a light beam move.</summary>
        private void CastLightBeam(SpellCard card) => CastReveal(card);

        private void ExecuteLightBeam((int col, int row) tile)
        {
            _playerUnit.SpendAP(_playerUnit.GetEffectiveAPCost(_pendingMove, null));
            _playerUnit.CurrentMP = Math.Max(0, _playerUnit.CurrentMP - _pendingMove.MPCost);

            // A new beam on a tile replaces an old one there.
            _lightBeams.RemoveAll(b => b.Tile == tile);
            var beam = new LightBeam
            {
                Caster = _playerUnit,
                Tile = tile,
                TurnsRemaining = _pendingMove.LightBeamTurns,
                StrikeDamage = _pendingMove.GetDamage(_playerUnit),
                SourceName = _pendingMove.Name,
            };
            _lightBeams.Add(beam);
            GameLogger.Log($"[beam] {_playerUnit.Name} casts {_pendingMove.Name} at ({tile.col},{tile.row}): strike {beam.StrikeDamage} Light, lingers {beam.TurnsRemaining} turns ({LingeringBeamDamage(beam)} dmg / {LightBeamAllyHealPercent * 100f:0}% heal)");

            var onTile = _units.FirstOrDefault(u => u.IsAlive && _hexGrid.WorldToHex(u.Position) == tile);
            if (onTile == null)
                ShowCombatMessage($"{_playerUnit.Name} calls down {_pendingMove.Name} - a pillar of light now stands there for {beam.TurnsRemaining} turns.");
            else if (GetTeamRoot(onTile) == GetTeamRoot(_playerUnit))
                LightBeamHealAlly(beam, onTile);
            else
            {
                int dealt = LightBeamDamage(beam, onTile, beam.StrikeDamage);
                if (onTile.IsAlive)
                {
                    onTile.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Weak Blind",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = LightBeamBlindTurns,
                        AccuracyReductionPercent = 0.40f,
                        Source = _playerUnit,
                    });
                    onTile.ApplyAfflictionPlacementAggro(_playerUnit);
                }
                ShowCombatMessage($"{_playerUnit.Name} calls down {_pendingMove.Name} on {onTile.Name} for {dealt} Light damage"
                    + (onTile.IsAlive ? $" - Blinded for {LightBeamBlindTurns} turns!" : $" - {onTile.Name} is destroyed!"));
            }

            if (_pendingSpellCard != null)
                RemoveCardFromHand(_pendingSpellCard);
            CancelReveal(returnToCardMenu: false);
        }

        // ------------------------------------------------------------ Lingering effect

        /// <summary>Light damage from `beam` to `unit` (mitigated by RES), with a damage number and the usual damage aggro. Returns the damage dealt.</summary>
        private int LightBeamDamage(LightBeam beam, BaseUnit unit, int amount)
        {
            var mitigation = unit.TakeDamage(amount, DamageType.Light, beam.Caster);
            int dealt = mitigation?.FinalDamage ?? amount;
            SpawnDamageNumber(unit, dealt);
            if (beam.Caster != null && beam.Caster.IsAlive)
                unit.ApplyDamageAggro(beam.Caster, dealt);
            _activeHitReactions.Add(new ActiveHitReaction
            {
                Target = unit, Duration = 0.5f, NudgeDirection = Vector2.Zero, NudgeScale = 0f,
                Tint = new Color(255, 235, 150),
            });
            GameLogger.Log($"[beam] {unit.Name} takes {dealt} Light from {beam.SourceName} ({amount} before RES)");
            return dealt;
        }

        private void LightBeamHealAlly(LightBeam beam, BaseUnit ally)
        {
            int amount = Math.Max(1, (int)Math.Round(ally.EffectiveMaxHP * LightBeamAllyHealPercent));
            var result = Healing.Apply(beam.Caster, ally, amount, DamageType.Light, beam.SourceName);
            ShowHealFeedback(ally, result);
            if (result.Healed > 0)
                ShowCombatMessage($"{ally.Name} is soothed by the light, restoring {result.Healed} HP.");
        }

        /// <summary>One unit touching a beam (walking through/onto it, or starting its turn in it): enemies take damage, allies are healed.</summary>
        private void ApplyLightBeamTo(LightBeam beam, BaseUnit unit)
        {
            if (!unit.IsAlive)
                return;
            if (GetTeamRoot(unit) == GetTeamRoot(beam.Caster))
            {
                LightBeamHealAlly(beam, unit);
                return;
            }
            int dealt = LightBeamDamage(beam, unit, LingeringBeamDamage(beam));
            ShowCombatMessage($"{unit.Name} is seared by the {beam.SourceName} beam for {dealt} Light damage{(unit.IsAlive ? "" : $" - {unit.Name} is destroyed!")}");
        }

        /// <summary>
        /// Start of any unit's turn: a unit standing in a beam is affected by it; then the
        /// turn-taker's own beams count down (removed at 0). A dead caster's beams fade at once.
        /// </summary>
        private void OnUnitTurnStartedLightBeams(BaseUnit unit)
        {
            _lightBeams.RemoveAll(b => b.Caster == null || !b.Caster.IsAlive);

            foreach (var beam in _lightBeams.Where(b => b.Caster == unit).ToList())
            {
                beam.TurnsRemaining--;
                if (beam.TurnsRemaining <= 0)
                {
                    _lightBeams.Remove(beam);
                    GameLogger.Log($"[beam] {unit.Name}'s {beam.SourceName} beam at ({beam.Tile.col},{beam.Tile.row}) fades");
                }
            }

            var unitHex = _hexGrid.WorldToHex(unit.Position);
            var standingIn = _lightBeams.FirstOrDefault(b => b.Tile == unitHex);
            if (standingIn != null)
                ApplyLightBeamTo(standingIn, unit);
        }

        // ------------------------------------------------------------ Drawing

        /// <summary>World-space: each beam the player's team can see - a glowing tile and a pulsing pillar of light rising from it.</summary>
        private void DrawLightBeams(GameTime gameTime)
        {
            if (_lightBeams.Count == 0)
                return;
            var visible = (!_testModeActive && _playerUnit != null) ? GetVisibleTilesForTeam(GetTeamRoot(_playerUnit)) : null;
            float t = (float)gameTime.TotalGameTime.TotalSeconds;
            foreach (var beam in _lightBeams)
            {
                if (visible != null && !visible.Contains(beam.Tile))
                    continue;
                Vector2 center = _hexGrid.HexToWorld(beam.Tile.col, beam.Tile.row);
                float pulse = 0.75f + 0.25f * (float)Math.Sin(t * 4f + beam.Tile.col);
                DrawHexFilled(center, new Color(255, 230, 140, (int)(90 * pulse)), new Color(255, 240, 180, (int)(200 * pulse)));

                const int height = 140;
                int outer = 22, inner = 10;
                _spriteBatch.Draw(_whitePixel, new Rectangle((int)center.X - outer / 2, (int)center.Y - height, outer, height + 4),
                    new Color(255, 225, 120) * (0.25f * pulse));
                _spriteBatch.Draw(_whitePixel, new Rectangle((int)center.X - inner / 2, (int)center.Y - height, inner, height + 4),
                    new Color(255, 250, 220) * (0.55f * pulse));
            }
        }

        /// <summary>Tile tooltip line for a beam (see Game1.Inspection).</summary>
        private string DescribeLightBeam((int col, int row) hex)
        {
            var beam = _lightBeams.FirstOrDefault(b => b.Tile == hex);
            return beam == null ? null
                : $"{beam.SourceName}: enemies passing through take {LingeringBeamDamage(beam)} Light damage, {beam.Caster.Name}'s allies regain {LightBeamAllyHealPercent * 100f:0}% max HP. {beam.TurnsRemaining} turn{(beam.TurnsRemaining == 1 ? "" : "s")} left.";
        }
    }
}
