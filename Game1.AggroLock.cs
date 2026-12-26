using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Aggro lock (forced targeting). When a unit's aggression toward a hostile unit is
    /// AggroForcedTargetThreshold (10) or more AND it can see that unit (its team's sight, not
    /// hidden by invisibility), the aggressor is fixated on it:
    ///   - its only actions are attacking that unit or moving TOWARD it (or ending its turn);
    ///   - every attack / attack spell can only target that unit;
    ///   - movement may only end on a tile closer to it than where the aggressor started.
    /// Several units at 10+: only the one with the most aggro. A tie: any of the tied ones.
    /// Applies to the AI (RunHeroAI / RunAggroDrivenSummonAI) and to player-controlled units
    /// (turn menu, attack targeting, card casting, movement, leap).
    /// </summary>
    public partial class Game1
    {
        /// <summary>
        /// The unit(s) `aggressor` is fixated on - empty if none. Hostile (other team), alive,
        /// aggro &gt;= 10 and visible to the aggressor; only the highest aggro value counts, so
        /// several are returned only on a tie.
        /// </summary>
        private List<BaseUnit> GetForcedTargets(BaseUnit aggressor)
        {
            var result = new List<BaseUnit>();
            if (aggressor == null || !aggressor.IsAlive)
                return result;

            var team = GetTeamRoot(aggressor);
            var candidates = _units.Where(u => u != aggressor && u.IsAlive && GetTeamRoot(u) != team
                    && aggressor.GetAggro(u) >= AggroForcedTargetThreshold)
                .ToList();
            if (candidates.Count == 0)
                return result;

            var visibleTiles = GetVisibleTilesForTeam(team);
            candidates = candidates.Where(u => visibleTiles.Contains(_hexGrid.WorldToHex(u.Position)) && !IsHiddenFromTeam(u, team)).ToList();
            if (candidates.Count == 0)
                return result;

            int top = candidates.Max(u => aggressor.GetAggro(u));
            result.AddRange(candidates.Where(u => aggressor.GetAggro(u) == top));
            return result;
        }

        /// <summary>The player-controlled unit's current fixation (see GetForcedTargets) - empty if it's free to act.</summary>
        private List<BaseUnit> PlayerForcedTargets => GetForcedTargets(_playerUnit);

        private string DescribeForcedTargets(BaseUnit aggressor, List<BaseUnit> targets) =>
            string.Join(" or ", targets.Select(t => $"{t.Name} ({aggressor.GetAggro(t)} aggro)"));

        /// <summary>Shown when a fixated unit tries something other than attacking / approaching its target.</summary>
        private void ShowFixatedRefusal(string what)
        {
            var forced = PlayerForcedTargets;
            ShowCombatMessage($"{_playerUnit.Name} is ENRAGED towards {DescribeForcedTargets(_playerUnit, forced)} - {what}");
        }

        /// <summary>Distance from `hex` to the nearest of `targets`.</summary>
        private int DistanceToNearest((int col, int row) hex, List<BaseUnit> targets) =>
            targets.Min(t =>
            {
                var th = _hexGrid.WorldToHex(t.Position);
                return _hexGrid.GetDistance(hex.col, hex.row, th.col, th.row);
            });

        /// <summary>True if ending a move on `destination` brings `mover` closer to (one of) its forced target(s) than it is now.</summary>
        private bool IsMoveTowardForced(BaseUnit mover, (int col, int row) destination, List<BaseUnit> targets)
        {
            var start = _hexGrid.WorldToHex(mover.Position);
            return DistanceToNearest(destination, targets) < DistanceToNearest(start, targets);
        }

        /// <summary>
        /// For a no-target attack (hits everything adjacent, or a radius around the attacker):
        /// whether a forced target is inside the area. A fixated unit may only use one that
        /// actually hits its target.
        /// </summary>
        private bool NoTargetAttackHitsForced(Move move, List<BaseUnit> targets)
        {
            int reach = move.HitsRadiusAroundSelf > 0 ? move.HitsRadiusAroundSelf : 1;
            return DistanceToNearest(_hexGrid.WorldToHex(_playerUnit.Position), targets) <= reach;
        }

        /// <summary>Whether `card` would be cast through the unit-targeted attack path (CastSpellAsAttack) - one of the two kinds of card a fixated unit may cast (see CardIsSelfOnly for the other).</summary>
        private bool CardIsUnitAttack(SpellCard card)
        {
            var m = card.Effect;
            if (m.IsBlink || m.IsAllyShield || m.IsBeastBond || m.IsTargetedHeal || m.IsAggroReduction || m.IsAggroGeneration || m.IsCleanse
                || m.IsTargetedBuff || m.IsLightBeam || m.IsReveal || m.IsTargetedAPGrant || m.IsEnchantWeapon
                || SpellIsSkillShot(card) || m.IsTameBeast || m.IsPlaceTrap || m.IsReshuffle)
                return false;
            return SpellCastsAsAttack(card);
        }

        /// <summary>
        /// Whether `card` can only ever affect the caster - Range 0 and not HitsAllAdjacent
        /// guarantees no other unit (ally or enemy) can ever be a target, covering every existing
        /// self-buff/self-heal/self-utility card (Brace, Meditate, Conjure Potions,
        /// Mana Shield, Sanctified Prelude, Bandage Wound, Second Wind, ...). The other kind of
        /// card a fixated (ENRAGED) unit may cast, on request: "they CAN... buff themselves with
        /// potions, etc. They can also place buffs on themselves, but not other allied units."
        /// Deliberately narrower than SpellCaster.IsSelfUtility, which also accepts
        /// HitsAllAdjacent + TargetsAllies (e.g. Rally Cry) - those reach OTHER allies too, not
        /// just the caster, so they stay blocked while fixated. Shield Wall is excluded the same
        /// way despite being Range 0/not HitsAllAdjacent - its damage-reduction aura explicitly
        /// reaches every ally within radius, not just the caster (see Move.IsShieldWallAura).
        /// </summary>
        private static bool CardIsSelfOnly(SpellCard card)
        {
            var m = card.Effect;
            return m.Range == 0 && !m.HitsAllAdjacent && !m.IsShieldWallAura;
        }

        /// <summary>
        /// AI side of the lock: if `aiUnit` is fixated, attack the forced target (PickAggroTarget
        /// breaks a tie) or move toward it and swing if that closed the gap. Returns false (and
        /// does nothing) if it isn't fixated.
        /// </summary>
        private bool TryRunForcedAggroTurn(BaseUnit aiUnit)
        {
            var forced = GetForcedTargets(aiUnit);
            if (forced.Count == 0)
                return false;

            var target = forced.Count == 1 ? forced[0] : PickAggroTarget(aiUnit, forced, aiUnit.GetAggro(forced[0]));
            GameLogger.Log($"[aggro lock] {aiUnit.Name} must attack or approach {target.Name} ({aiUnit.GetAggro(target)} aggro)");
            if (TryAiAttack(aiUnit, target))
                return true;
            MoveAiUnitToward(aiUnit, target);
            TryAiAttack(aiUnit, target);
            return true;
        }

        /// <summary>
        /// Start of a unit's turn: say so if it's fixated (ENRAGED, on request - "10 or more
        /// aggression towards another unit"), so the player knows why its options are limited.
        /// Exact wording on request: "[Unit] is ENRAGED towards [Other unit]! [Unit] MUST attack
        /// or move towards [Other unit]".
        /// </summary>
        private void AnnounceAggroLock(BaseUnit unit)
        {
            var forced = GetForcedTargets(unit);
            if (forced.Count == 0)
                return;
            string targetNames = string.Join(" or ", forced.Select(t => t.Name));
            ShowCombatMessage($"{unit.Name} is ENRAGED towards {targetNames}! {unit.Name} MUST attack or move towards {targetNames}.");
            GameLogger.Log($"[aggro lock] {unit.Name} fixated on {DescribeForcedTargets(unit, forced)}");
        }
    }
}
