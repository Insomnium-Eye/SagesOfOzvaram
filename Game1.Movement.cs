using System;
using System.Linq;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// The movement rule (see Combat.UnitMovement): every kind of movement carries the unit
    /// through each tile on the way, and each tile it enters gets its interactions at that
    /// moment. Walking (MoveUnitTowards), knockback (Knockback.ApplyPush), charges/thrusts
    /// (AttackResolver.ApplyAdvance), blinks, leaps, teleports and Release all go through here.
    /// </summary>
    public partial class Game1
    {
        private void HookMovementRule() => UnitMovement.TileEntered = OnUnitEnteredTile;

        /// <summary>
        /// `unit` has just entered `tile`: a light beam there affects it, then a trap there
        /// triggers. Returns true if the movement must stop here (a trap was sprung, or the
        /// unit died).
        /// </summary>
        private bool OnUnitEnteredTile(BaseUnit unit, (int col, int row) tile, MovementKind kind)
        {
            if (unit == null || !unit.IsAlive)
                return true;

            var beam = _lightBeams.FirstOrDefault(b => b.Tile == tile);
            if (beam != null)
            {
                GameLogger.Log($"[move] {unit.Name} passes through the {beam.SourceName} beam at ({tile.col},{tile.row}) ({kind})");
                ApplyLightBeamTo(beam, unit);
                if (!unit.IsAlive)
                    return true;
            }

            // Heal auras (Halo of Tez) linger around their bearer as it moves, and reach allies who move into them.
            ApplyHealAurasOnEnter(unit, tile);

            // Shield Wall's damage-reduction aura: same "follows the bearer, reaches whoever
            // steps into range" shape as Heal Aura, just granting a buff instead of pulsing heals.
            ApplyShieldWallAuraOnEnter(unit, tile);

            // Body Guard, on request ("the caster must follow the guarded unit when that
            // guarded unit moves"): lives HERE rather than only in MoveUnitTowards, since this
            // one hook fires for every tile ANY movement carries a unit through - walking,
            // knockback, charges/thrusts, blinks, leaps, teleports, Release, Mercy Reach pulls
            // alike (see this file's own class doc comment) - so the guard follows no matter how
            // its ward got moved, not just a deliberate walk. Uses `tile` (the ward's actual new
            // position right now) rather than unit.Position, which for an animated walk doesn't
            // reach its final value until the walk's own real-time animation catches up.
            var wardEffect = unit.StatusEffects.FirstOrDefault(e => e.BodyGuardedBy != null && e.BodyGuardedBy.IsAlive);
            if (wardEffect != null)
            {
                var guard = wardEffect.BodyGuardedBy;
                var guardHex = _hexGrid.WorldToHex(guard.Position);
                if (_hexGrid.GetDistance(tile.col, tile.row, guardHex.col, guardHex.row) > 1)
                {
                    var occupiedForGuard = _units.Where(u => u.IsAlive && u != guard).Select(u => _hexGrid.WorldToHex(u.Position)).ToHashSet();
                    var freeAdjacent = _hexGrid.GetNeighbors(tile.col, tile.row)
                        .Where(n => _hexGrid.IsInBounds(n.col, n.row) && !occupiedForGuard.Contains(n))
                        .OrderBy(n => _hexGrid.GetDistance(n.col, n.row, guardHex.col, guardHex.row))
                        .ToList();
                    if (freeAdjacent.Count > 0)
                    {
                        guard.Position = _hexGrid.HexToWorld(freeAdjacent[0].col, freeAdjacent[0].row);
                        GameLogger.Log($"[bodyguard] {guard.Name} follows {unit.Name} to stay adjacent");
                    }
                    // No free tile beside the new position: the guard just can't follow this
                    // instant (fully boxed in) - the link stays active rather than breaking, on
                    // the chance a tile frees up before this matters again.
                }
            }

            // Grab, on request ("the ossuary can move... making it so it can pick up a target,
            // move it over a more dangerous tile, then drop it"): the captive shares whichever
            // tile the grabber actually flew to, carried along for free by any kind of movement
            // (walking, knockback, ...) this hook already covers - same shape Body Guard's own
            // follow just above uses, just sharing the exact tile instead of staying adjacent,
            // since the captive isn't walking under its own power at all.
            var grabbing = unit.StatusEffects.FirstOrDefault(e => e.Name == "Grabbing" && e.GrabbedTarget != null && e.GrabbedTarget.IsAlive);
            if (grabbing != null)
                grabbing.GrabbedTarget.Position = _hexGrid.HexToWorld(tile.col, tile.row);

            var trap = _placedTraps.FirstOrDefault(t => _hexGrid.GetDistance(t.Tile.col, t.Tile.row, tile.col, tile.row) <= t.Range);
            if (trap != null)
            {
                GameLogger.Log($"[move] {unit.Name} springs {trap.Name} at ({tile.col},{tile.row}) ({kind}) - movement stops there");
                TriggerTrap(trap, unit);
                return true;
            }

            // Brambles (Objects.Bramble, on request): checked BEFORE a trail-leaver potentially
            // lays a FRESH one on this same tile below, so walking onto virgin ground never
            // damages the mover with a patch that didn't exist a moment ago - only an
            // already-existing patch (its own earlier trail, or anyone else's) actually triggers.
            // Passable - never returns true, unlike the trap above.
            var bramble = _brambles.FirstOrDefault(b => b.Tile == tile);
            if (bramble != null)
                ApplyBrambleEffect(bramble, unit);

            if (unit.LeavesBrambleTrail && unit.IsAlive)
                SpawnOrRefreshBramble(tile, unit);

            return !unit.IsAlive;
        }

        /// <summary>
        /// Carry `unit` in a straight line to `destination` (teleports, blinks, leaps, Release),
        /// passing through every tile between. Places it on the tile where it actually ended
        /// (earlier than `destination` if a trap stopped it or it died on the way) and returns
        /// that tile.
        /// </summary>
        private (int col, int row) MoveUnitStraightTo(BaseUnit unit, (int col, int row) destination, MovementKind kind)
        {
            var start = _hexGrid.WorldToHex(unit.Position);
            if (start == destination)
                return destination;

            var line = UnitMovement.StraightLine(_hexGrid, start, destination);
            int stopIndex = UnitMovement.Traverse(unit, line, kind);
            var end = line[stopIndex];
            unit.Position = _hexGrid.HexToWorld(end.col, end.row);
            if (end != destination)
                GameLogger.Log($"[move] {unit.Name}'s {kind} toward ({destination.col},{destination.row}) is cut short at ({end.col},{end.row})");
            return end;
        }

        /// <summary>
        /// Dive strikes (Move.MovesAdjacentToTarget - Precision Strike): after the attack
        /// resolves, hit or miss, the attacker lands on the free tile beside the target that's
        /// closest to where it dove from, travelling there in a straight line (so the movement
        /// rule's tile effects apply), and ends the dive Grounded (on request). Stays put
        /// horizontally if it's already adjacent or there's no free tile beside the target.
        /// </summary>
        private void ApplyDiveLanding(BaseUnit attacker, Move move, BaseUnit target)
        {
            if (move == null || !move.MovesAdjacentToTarget || target == null || !attacker.IsAlive)
                return;

            if (attacker.CanFly && attacker.FlightLevel != FlightLevel.Grounded)
            {
                attacker.FlightLevel = FlightLevel.Grounded;
                GameLogger.Log($"[dive] {attacker.Name} ends its dive on the ground");
            }

            var fromHex = _hexGrid.WorldToHex(attacker.Position);
            var targetHex = _hexGrid.WorldToHex(target.Position);
            if (_hexGrid.GetDistance(fromHex.col, fromHex.row, targetHex.col, targetHex.row) <= 1)
                return;

            var occupied = GetDestinationBlockingTiles(attacker);
            var landing = _hexGrid.GetNeighbors(targetHex.col, targetHex.row)
                .Where(n => _hexGrid.IsInBounds(n.col, n.row) && Pathfinder.IsPassable(_hexGrid, _map, n.col, n.row, occupied))
                .OrderBy(n => _hexGrid.GetDistance(n.col, n.row, fromHex.col, fromHex.row))
                .Cast<(int col, int row)?>()
                .FirstOrDefault();
            if (landing == null)
            {
                GameLogger.Log($"[dive] {attacker.Name} has nowhere to land beside {target.Name} - stays put");
                return;
            }

            var end = MoveUnitStraightTo(attacker, landing.Value, MovementKind.Leap);
            GameLogger.Log($"[dive] {attacker.Name} lands at ({end.col},{end.row}) beside {target.Name}");
        }

        /// <summary>
        /// Mercy Reach (Move.PullsToCaster): pull ally `target` to the free tile next to the
        /// caster closest to it - flying through every tile on the way, so beams/traps there
        /// apply - then heal it a little (Move.GetHealFlat). Refused, nothing spent, if there's
        /// nothing to do: already adjacent (or no free tile beside the caster) and at full HP.
        /// </summary>
        private void ExecuteMercyPull(BaseUnit target)
        {
            var move = _pendingMove;
            var casterHex = _hexGrid.WorldToHex(_playerUnit.Position);
            var targetHex = _hexGrid.WorldToHex(target.Position);
            bool adjacent = _hexGrid.GetDistance(casterHex.col, casterHex.row, targetHex.col, targetHex.row) <= 1;

            (int col, int row)? landing = null;
            if (!adjacent)
            {
                var occupied = GetDestinationBlockingTiles(target);
                var free = _hexGrid.GetNeighbors(casterHex.col, casterHex.row)
                    .Where(n => _hexGrid.IsInBounds(n.col, n.row) && Pathfinder.IsPassable(_hexGrid, _map, n.col, n.row, occupied))
                    .OrderBy(n => _hexGrid.GetDistance(n.col, n.row, targetHex.col, targetHex.row))
                    .ToList();
                if (free.Count > 0)
                    landing = free[0];
            }

            bool canHeal = target.HP < target.EffectiveMaxHP;
            if (landing == null && !canHeal)
            {
                ShowCombatMessage(adjacent
                    ? $"{target.Name} is already at your side and at full health."
                    : $"There's no room beside {_playerUnit.Name} to pull {target.Name} to, and they're at full health.");
                return;
            }

            _playerUnit.SpendAP(_playerUnit.GetEffectiveAPCost(move, null));
            _playerUnit.CurrentMP = Math.Max(0, _playerUnit.CurrentMP - move.MPCost);

            if (landing != null)
            {
                // Pulled away: a pin it was holding, or one holding it, breaks.
                target.RemoveStatusEffect("Pinning");
                var end = MoveUnitStraightTo(target, landing.Value, MovementKind.Pull);
                ReleasePinOnMovedTarget(target);
                GameLogger.Log($"[pull] {_playerUnit.Name}'s {move.Name} pulls {target.Name} from ({targetHex.col},{targetHex.row}) to ({end.col},{end.row})");
                if (target.IsAlive)
                    ShowCombatMessage(end == landing.Value
                        ? $"{_playerUnit.Name} pulls {target.Name} to their side!"
                        : $"{_playerUnit.Name} pulls {target.Name}, but the pull is cut short at ({end.col}, {end.row})!");
            }
            else if (!adjacent)
                ShowCombatMessage($"There's no room beside {_playerUnit.Name} to pull {target.Name} to.");

            if (target.IsAlive && canHeal)
            {
                var result = Healing.Apply(_playerUnit, target, move);
                ShowHealFeedback(target, result);
                if (result.Healed > 0 && GetTeamRoot(target) == GetTeamRoot(_playerUnit))
                    BroadcastAggroToHostiles(_playerUnit, 1);
                ShowCombatMessage($"{_playerUnit.Name}'s {move.Name} restores {result.Healed} Light HP to {target.Name} ({target.HP}/{target.EffectiveMaxHP}).");
            }

            if (_pendingSpellCard != null)
                RemoveCardFromHand(_pendingSpellCard);
            CancelAllyTarget(returnToCardMenu: false);
        }
    }
}
