using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Objects;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Two systems, first used by Fireball:
    ///
    /// CHANNELING (Move.ChannelOtherUnitTurns): the caster picks a target tile, pays AP/MP right
    /// away, and its turn ends. It is "Channeling" until either that many OTHER units' turns have
    /// ended, or its own next turn starts - then the move goes off at the start of that next unit
    /// turn. Stun, Deep Sleep, Silence or death cancels it; the MP is lost.
    ///
    /// TRAVELING PROJECTILES (Move.Projectile): a projectile on the map that moves along a line to
    /// the chosen tile - InitialTiles the moment it's released, then TilesPerTurn at the start of
    /// every OTHER unit's turn (not the caster's). It explodes on reaching that tile, or earlier
    /// on entering a tile holding a unit or something solid - and also if a unit walks into it.
    /// </summary>
    public partial class Game1
    {
        private const string ChannelingStatusName = "Channeling";

        private sealed class ChannelState
        {
            public BaseUnit Caster;
            public Move Move;
            public (int col, int row) TargetTile;
            public int OtherTurnsEnded;
            public bool Ready;
        }

        private sealed class TravelingProjectile
        {
            public BaseUnit Caster;
            public Move Move;
            public (int col, int row) Tile;
            public (int col, int row) TargetTile;
            public List<(int col, int row)> Path;
            public int PathIndex = -1; // index into Path of Tile; -1 = still at the launch tile
            public Vector2 DrawPosition;
        }

        private sealed class ExplosionFlash
        {
            public (int col, int row) Center;
            public int Radius;
            public float TimeLeft;
            public Color Color;
        }

        private const float ExplosionFlashSeconds = 1.1f;

        private readonly List<ChannelState> _channels = new List<ChannelState>();
        private readonly List<TravelingProjectile> _projectiles = new List<TravelingProjectile>();
        private readonly List<ExplosionFlash> _explosionFlashes = new List<ExplosionFlash>();

        // Skill-shot targeting: pick any tile within Range (not a unit).
        private bool _skillShotModeActive;
        private HashSet<(int col, int row)> _skillShotValidTiles = new HashSet<(int col, int row)>();

        /// <summary>True for a card cast through skill-shot targeting (a projectile and/or a channel) rather than the normal paths.</summary>
        private static bool SpellIsSkillShot(SpellCard card) => card.Effect.Projectile != null || card.Effect.TargetsTile;

        private void HookChannelingEvents()
        {
            HookMovementRule();
            _turnSystem.UnitTurnStarted += AnnounceAggroLock;
            _turnSystem.UnitTurnStarted += OnUnitTurnStartedHealAura;
            _turnSystem.UnitTurnStarted += OnUnitTurnStartedShieldWallAura;
            _turnSystem.UnitTurnEnded += CountChannelTurn;
            _turnSystem.UnitTurnStarted += OnUnitTurnStartedChannelsAndProjectiles;
            _turnSystem.UnitTurnStarted += OnUnitTurnStartedTurnHeals;
            _turnSystem.UnitTurnEnded += OnUnitTurnEndedTurnHeals; // before the duration roll, so the last turn's end heal still lands
            _turnSystem.UnitTurnEnded += TickRollingDurations;
            _turnSystem.UnitTurnStarted += TickRevealZones;
            _turnSystem.UnitTurnStarted += OnUnitTurnStartedLightBeams;
        }

        private static readonly Random SilenceRandom = new Random();

        /// <summary>
        /// End of a unit's own turn: every status of its with a RollingDuration (e.g. Stilled
        /// Tongue's Silence) has served one more turn. Within its guaranteed turns it simply
        /// continues; at the cap it ends; otherwise it rolls ContinueChance (a coin flip at 50%).
        /// </summary>
        private void TickRollingDurations(BaseUnit unit)
        {
            foreach (var effect in unit.StatusEffects.Where(e => e.Rolling != null).ToList())
            {
                if (effect.SkipNextRollTick)
                {
                    effect.SkipNextRollTick = false; // applied mid-turn: this partial turn doesn't count
                    continue;
                }
                var rules = effect.Rolling;
                effect.TurnsServed++;
                bool continues;
                if (effect.TurnsServed >= rules.MaxTurns)
                {
                    GameLogger.Log($"[roll] {unit.Name} {effect.Name}: turn {effect.TurnsServed} of max {rules.MaxTurns} - no roll, it ends");
                    continues = false;
                }
                else if (effect.TurnsServed < rules.GuaranteedTurns)
                {
                    continues = true;
                }
                else if (Math.Abs(rules.ContinueChance - 0.5f) < 0.001f)
                {
                    continues = Dice.CoinFlip(SilenceRandom, $"{unit.Name} {effect.Name} coin flip (turn {effect.TurnsServed} of max {rules.MaxTurns})",
                        $"{effect.Name} continues", $"{effect.Name} ends");
                }
                else
                {
                    continues = Dice.Chance(SilenceRandom, rules.ContinueChance, $"{unit.Name} {effect.Name} lasts another turn (turn {effect.TurnsServed} of max {rules.MaxTurns})");
                }

                if (continues)
                {
                    ShowCombatMessage($"{unit.Name} is still {effect.Name} (turn {effect.TurnsServed} of up to {rules.MaxTurns}).");
                    continue;
                }
                unit.RemoveStatusEffect(effect.Name);
                ShowCombatMessage(effect.Name == StatusEffect.SilencedName
                    ? $"{unit.Name} can speak again - the Silence wears off."
                    : $"{unit.Name} is no longer {effect.Name}.");
            }
        }

        private void ClearChannelsAndProjectiles()
        {
            _channels.Clear();
            _projectiles.Clear();
            _explosionFlashes.Clear();
            _revealZones.Clear();
            _lightBeams.Clear();
            _revealModeActive = false;
            _skillShotModeActive = false;
            _skillShotValidTiles.Clear();
        }

        // ------------------------------------------------------------ Casting

        private void CastSkillShot(SpellCard card)
        {
            var move = card.Effect;
            int apCost = _playerUnit.GetEffectiveAPCost(move, null);
            if (apCost > _playerUnit.CurrentAP || move.MPCost > _playerUnit.CurrentMP)
            {
                ShowCombatMessage($"Not enough AP/MP for {move.Name}.");
                return;
            }

            var casterHex = _hexGrid.WorldToHex(_playerUnit.Position);
            int range = move.GetEffectiveRange(_playerUnit, null);
            var occupied = _units.Where(u => u.IsAlive).Select(u => _hexGrid.WorldToHex(u.Position)).ToHashSet();
            _skillShotValidTiles = _hexGrid.GetHexesInRadius(casterHex.col, casterHex.row, range)
                .Where(h => !ArenaWallBetween(casterHex, h))
                .Where(h => h != casterHex && _hexGrid.IsInBounds(h.col, h.row))
                .Where(h => !move.RequiresUnoccupiedTile
                    || (Pathfinder.IsPassable(_hexGrid, _map, h.col, h.row, occupied) && !IsSolidForProjectile(h)))
                .ToHashSet();
            if (_skillShotValidTiles.Count == 0)
            {
                ShowCombatMessage($"No valid tile in range for {move.Name}.");
                return;
            }

            _pendingMove = move;
            _pendingSpellCard = card;
            _cardMenuActive = false;
            _skillShotModeActive = true;
        }

        private void HandleSkillShotInput(KeyboardState keyboardState, MouseState mouseState)
        {
            if (keyboardState.IsKeyDown(Keys.E) && !_previousKeyboardState.IsKeyDown(Keys.E))
            {
                CancelSkillShot(returnToCardMenu: true);
                return;
            }

            if (mouseState.LeftButton != ButtonState.Pressed || _previousMouseState.LeftButton != ButtonState.Released)
                return;

            var viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            var clickedHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
            if (_skillShotValidTiles.Contains(clickedHex))
                ConfirmSkillShot(clickedHex);
        }

        private void ConfirmSkillShot((int col, int row) targetTile)
        {
            var caster = _playerUnit;
            var move = _pendingMove;
            if (move.TeleportsCaster)
            {
                ExecuteTeleportStrike(targetTile);
                return;
            }
            if (move.HitsPathRadius > 0)
            {
                ExecuteWhirlwind(targetTile);
                return;
            }
            if (move.ChargesCaster)
            {
                ExecuteCharge(targetTile);
                return;
            }
            caster.SpendAP(caster.GetEffectiveAPCost(move, null));
            caster.CurrentMP = Math.Max(0, caster.CurrentMP - move.MPCost);
            if (_pendingSpellCard != null)
                RemoveCardFromHand(_pendingSpellCard);
            CancelSkillShot(returnToCardMenu: false);

            if (!move.IsChanneled)
            {
                LaunchProjectile(caster, move, targetTile);
                return;
            }

            _channels.Add(new ChannelState { Caster = caster, Move = move, TargetTile = targetTile });
            caster.ApplyStatusEffect(new StatusEffect
            {
                Name = ChannelingStatusName,
                Type = StatusEffectType.Neutral,
                TurnsRemaining = -1,
                Source = caster,
            });
            ShowCombatMessage($"{caster.Name} begins channeling {move.Name}! It goes off after {move.ChannelOtherUnitTurns} other turns, or at the start of their next turn.");

            // Channeling takes the rest of the caster's turn.
            _turnMenuActive = false;
            _turnSystem.NextUnit();
        }

        /// <summary>
        /// Teleport the caster onto `tile`, then resolve the move from there - AttackResolver pays
        /// AP/MP and hits every unit within HitsRadiusAroundSelf (1 = adjacent). Adjacent trees
        /// take the same damage.
        /// </summary>
        private void ExecuteTeleportStrike((int col, int row) tile)
        {
            var caster = _playerUnit;
            var move = _pendingMove;
            var card = _pendingSpellCard;

            // Movement rule: the caster passes through every tile on the way; a trap there
            // stops it early and the strike goes off from wherever it ended up.
            var intended = tile;
            tile = MoveUnitStraightTo(caster, tile, MovementKind.Teleport);
            ReleasePinOnMovedTarget(caster);
            if (!caster.IsAlive)
            {
                if (card != null)
                    RemoveCardFromHand(card);
                CancelSkillShot(returnToCardMenu: false);
                return;
            }
            ShowCombatMessage(tile == intended
                ? $"{caster.Name} teleports to ({tile.col}, {tile.row})!"
                : $"{caster.Name}'s teleport is cut short at ({tile.col}, {tile.row})!");

            var outcomes = AttackResolver.Resolve(caster, null, move, null, _hexGrid, _map, _units);
            SpawnAttackAnimations(caster, move, outcomes);
            StartKnockbackTosses(outcomes);
            ShowCombatMessage(outcomes.Count > 0
                    ? BuildCombatLogMessage(caster, move, outcomes)
                    : $"{caster.Name}'s {move.Name} lands with no unit nearby.",
                BuildDamageCalcLines(move, outcomes));
            ShowCounterAttacks(outcomes);
            ApplyDisarms(outcomes);
            ApplyFireIgnitions(outcomes);
            ApplyBrambleDestruction(outcomes);

            int treeDamage = move.GetDamage(caster);
            foreach (var hex in _hexGrid.GetNeighbors(tile.col, tile.row))
            {
                var tree = _trees.FirstOrDefault(t => t.IsActive && t.Tile == hex);
                if (tree == null)
                    continue;
                tree.TakeDamage(treeDamage, move.DamageType);
                ShowCombatMessage($"{move.Name} hits the Tree at ({hex.col}, {hex.row}) for {treeDamage} damage!");
                if (!tree.IsActive)
                {
                    ShowCombatMessage("The Tree falls, dropping a Wood.");
                    _droppedItems.Add(new DroppedItem(ConsumableCatalog.Wood, _hexGrid.HexToWorld(tree.Tile.col, tree.Tile.row)));
                    RemoveTree(tree);
                }
            }

            if (card != null)
                RemoveCardFromHand(card);
            CancelSkillShot(returnToCardMenu: false);
        }

        /// <summary>
        /// Charge (Move.ChargesCaster), reworked on request ("should be able to target a tile,
        /// not exclusively a unit"): dashes the caster to the picked tile in a straight line -
        /// same movement rule Teleport Strike already uses, passing through every tile on the
        /// way, cut short by an obstruction - then resolves the hit from the landing tile
        /// (HitsRadiusAroundSelf, same shape Teleport Strike uses). Mechanically identical to
        /// ExecuteTeleportStrike; its own copy exists purely so the message reads "charges"
        /// instead of "teleports."
        /// </summary>
        private void ExecuteCharge((int col, int row) tile)
        {
            var caster = _playerUnit;
            var move = _pendingMove;
            var card = _pendingSpellCard;

            // Movement rule: the caster passes through every tile on the way; a trap there
            // stops it early and the charge lands wherever it ended up.
            var intended = tile;
            tile = MoveUnitStraightTo(caster, tile, MovementKind.Advance);
            ReleasePinOnMovedTarget(caster);
            if (!caster.IsAlive)
            {
                if (card != null)
                    RemoveCardFromHand(card);
                CancelSkillShot(returnToCardMenu: false);
                return;
            }
            ShowCombatMessage(tile == intended
                ? $"{caster.Name} charges to ({tile.col}, {tile.row})!"
                : $"{caster.Name}'s charge is cut short at ({tile.col}, {tile.row})!");

            var outcomes = AttackResolver.Resolve(caster, null, move, null, _hexGrid, _map, _units);
            SpawnAttackAnimations(caster, move, outcomes);
            StartKnockbackTosses(outcomes);
            ShowCombatMessage(outcomes.Count > 0
                    ? BuildCombatLogMessage(caster, move, outcomes)
                    : $"{caster.Name}'s {move.Name} lands with no one nearby.",
                BuildDamageCalcLines(move, outcomes));
            ShowCounterAttacks(outcomes);
            ApplyDisarms(outcomes);
            ApplyFireIgnitions(outcomes);
            ApplyBrambleDestruction(outcomes);

            if (card != null)
                RemoveCardFromHand(card);
            CancelSkillShot(returnToCardMenu: false);
        }

        /// <summary>
        /// Whirlwind (Move.HitsPathRadius), on request: "select a tile within a medium range. The
        /// caster will then 'spin' towards that target, dealing damage... to anything within a
        /// radius of the path." Dashes the caster in a straight line toward the picked tile - same
        /// movement rule every other straight-line move uses (Teleport Strike, Leap, Mercy
        /// Reach's pull), passing through every tile on the way, cut short by an obstruction -
        /// then resolves damage against everyone within Move.HitsPathRadius hexes of the ACTUAL
        /// path traveled (see AttackResolver.GetPathTargets), using whatever weapon is currently
        /// equipped (WeaponDamagePercent/StrengthDivisor - no required weapon type, unlike Mighty
        /// Slash, since the request just says "based on the weapon equipped").
        /// </summary>
        private void ExecuteWhirlwind((int col, int row) tile)
        {
            var caster = _playerUnit;
            var move = _pendingMove;
            var card = _pendingSpellCard;
            var sourceWeapon = caster.EquippedWeapon;

            var startHex = _hexGrid.WorldToHex(caster.Position);
            var intended = tile;
            var end = MoveUnitStraightTo(caster, tile, MovementKind.Leap);
            ReleasePinOnMovedTarget(caster);
            if (!caster.IsAlive)
            {
                if (card != null)
                    RemoveCardFromHand(card);
                CancelSkillShot(returnToCardMenu: false);
                return;
            }
            ShowCombatMessage(end == intended
                ? $"{caster.Name} spins toward ({end.col}, {end.row})!"
                : $"{caster.Name}'s spin is cut short at ({end.col}, {end.row})!");

            var outcomes = AttackResolver.Resolve(caster, null, move, sourceWeapon, _hexGrid, _map, _units, pathStartHex: startHex);
            SpawnAttackAnimations(caster, move, outcomes);
            StartKnockbackTosses(outcomes);
            ShowCombatMessage(outcomes.Count > 0
                    ? BuildCombatLogMessage(caster, move, outcomes)
                    : $"{caster.Name}'s {move.Name} finds nothing to hit.",
                BuildDamageCalcLines(move, outcomes));
            ShowCounterAttacks(outcomes);
            ApplyDisarms(outcomes);
            ApplyFireIgnitions(outcomes);
            ApplyBrambleDestruction(outcomes);

            if (card != null)
                RemoveCardFromHand(card);
            CancelSkillShot(returnToCardMenu: false);
        }

        private void CancelSkillShot(bool returnToCardMenu)
        {
            _skillShotModeActive = false;
            _skillShotValidTiles.Clear();
            _pendingMove = null;
            _pendingSpellCard = null;
            if (returnToCardMenu)
            {
                _cardMenuActive = true;
            }
            else
            {
                _turnMenuIndex = 0;
                _turnMenuActive = true;
            }
        }

        // ------------------------------------------------------------ Turn hooks

        private void CountChannelTurn(BaseUnit unitWhoseTurnEnded)
        {
            foreach (var channel in _channels)
            {
                if (unitWhoseTurnEnded == channel.Caster)
                    continue;
                channel.OtherTurnsEnded++;
                if (channel.OtherTurnsEnded >= channel.Move.ChannelOtherUnitTurns)
                    channel.Ready = true;
            }
        }

        private void OnUnitTurnStartedChannelsAndProjectiles(BaseUnit unit)
        {
            CheckChannelInterruptions();

            // Projectiles already on the map move first, so one released this very turn start
            // doesn't also take its first 1-tile step.
            foreach (var projectile in _projectiles.ToList())
            {
                if (unit == projectile.Caster)
                    continue;
                for (int i = 0; i < projectile.Move.Projectile.TilesPerTurn && _projectiles.Contains(projectile); i++)
                    StepProjectile(projectile);
            }

            foreach (var channel in _channels.ToList())
            {
                if (!channel.Ready && unit != channel.Caster)
                    continue;
                _channels.Remove(channel);
                channel.Caster.RemoveStatusEffect(ChannelingStatusName);
                ShowCombatMessage($"{channel.Caster.Name} releases {channel.Move.Name}!");
                LaunchProjectile(channel.Caster, channel.Move, channel.TargetTile);
            }
        }

        /// <summary>Stun, Deep Sleep, Silence or death breaks a channel. Checked every frame and at each turn start.</summary>
        private void CheckChannelInterruptions()
        {
            foreach (var channel in _channels.ToList())
            {
                var caster = channel.Caster;
                string reason = !caster.IsAlive ? "falls"
                    : caster.IsStunned ? "is stunned"
                    : caster.IsAsleep ? "falls asleep"
                    : caster.IsSilenced ? "is silenced"
                    : null;
                if (reason == null)
                    continue;
                _channels.Remove(channel);
                caster.RemoveStatusEffect(ChannelingStatusName);
                ShowCombatMessage($"{caster.Name} {reason} - the {channel.Move.Name} fizzles out!");
            }
        }

        /// <summary>Per frame while Playing: channel interruptions, a unit walking into a projectile, and fading explosion flashes.</summary>
        private void UpdateChannelsAndProjectiles(float deltaSeconds)
        {
            CheckChannelInterruptions();

            foreach (var projectile in _projectiles.ToList())
            {
                if (projectile.PathIndex >= 0 && _units.Any(u => u.IsAlive && _hexGrid.WorldToHex(u.Position) == projectile.Tile))
                    Explode(projectile, projectile.Tile);
            }

            foreach (var projectile in _projectiles)
            {
                var target = _hexGrid.HexToWorld(projectile.Tile.col, projectile.Tile.row);
                projectile.DrawPosition = Vector2.Lerp(projectile.DrawPosition, target, 1f - (float)Math.Exp(-8f * deltaSeconds));
            }

            foreach (var flash in _explosionFlashes)
                flash.TimeLeft -= deltaSeconds;
            _explosionFlashes.RemoveAll(f => f.TimeLeft <= 0f);
        }

        // ------------------------------------------------------------ Projectile

        private void LaunchProjectile(BaseUnit caster, Move move, (int col, int row) targetTile)
        {
            var origin = _hexGrid.WorldToHex(caster.Position);
            int distance = _hexGrid.GetDistance(origin.col, origin.row, targetTile.col, targetTile.row);
            var projectile = new TravelingProjectile
            {
                Caster = caster,
                Move = move,
                Tile = origin,
                TargetTile = targetTile,
                Path = _hexGrid.GetHexesOnLineThroughTarget(origin.col, origin.row, targetTile.col, targetTile.row, distance),
                DrawPosition = caster.Position,
            };
            _projectiles.Add(projectile);

            if (projectile.Path.Count == 0)
            {
                Explode(projectile, origin);
                return;
            }

            for (int i = 0; i < move.Projectile.InitialTiles && _projectiles.Contains(projectile); i++)
                StepProjectile(projectile);
        }

        /// <summary>Move one tile along the path; explode on a unit, something solid, or the target tile.</summary>
        private void StepProjectile(TravelingProjectile projectile)
        {
            if (projectile.PathIndex + 1 >= projectile.Path.Count)
            {
                Explode(projectile, projectile.Tile);
                return;
            }

            projectile.PathIndex++;
            var next = projectile.Path[projectile.PathIndex];
            if (!_hexGrid.IsInBounds(next.col, next.row))
            {
                Explode(projectile, projectile.Tile);
                return;
            }

            projectile.Tile = next;
            bool hitsUnit = _units.Any(u => u.IsAlive && _hexGrid.WorldToHex(u.Position) == next);
            if (hitsUnit || IsSolidForProjectile(next) || next == projectile.TargetTile)
                Explode(projectile, next);
        }

        private bool IsSolidForProjectile((int col, int row) hex)
        {
            var tile = _map.GetTile(hex.col, hex.row);
            if (tile != null && !tile.Passable)
                return true;
            if (_trees.Any(t => t.IsActive && t.Tile == hex))
                return true;
            return tile != null && tile.Objects.Any(o => o.Blocking);
        }

        private void Explode(TravelingProjectile projectile, (int col, int row) center)
        {
            _projectiles.Remove(projectile);
            var spec = projectile.Move.Projectile;
            var move = projectile.Move;

            // Farthest first, so units on the rim are pushed clear before the ones nearer the
            // centre are knocked outward into them.
            var hits = _units
                .Where(u => u.IsAlive)
                .Select(u => (Unit: u, Distance: _hexGrid.GetDistance(center.col, center.row, _hexGrid.WorldToHex(u.Position).col, _hexGrid.WorldToHex(u.Position).row)))
                .Select(x => (x.Unit, x.Distance, Ring: spec.GetRing(x.Distance)))
                .Where(x => x.Ring != null)
                .OrderByDescending(x => x.Distance)
                .Select(x => (x.Unit, x.Ring.DamageMultiplier, x.Ring.StatusChance, x.Ring.Knockback))
                .ToList();

            // Where it came from: the previous path tile, or the launch tile if it never moved.
            var arrivedFrom = projectile.PathIndex > 0 && projectile.Path[projectile.PathIndex] == center
                ? projectile.Path[projectile.PathIndex - 1]
                : projectile.PathIndex >= 0 && projectile.Path[projectile.PathIndex] != center ? projectile.Path[projectile.PathIndex]
                : _hexGrid.WorldToHex(projectile.Caster.Position);
            if (arrivedFrom == center)
                arrivedFrom = _hexGrid.WorldToHex(projectile.Caster.Position);

            var outcomes = AttackResolver.ResolveExplosion(projectile.Caster, move, hits, _hexGrid, _map, _units, center, arrivedFrom);
            foreach (var outcome in outcomes.Where(o => o.Hit))
                SpawnDamageNumber(outcome.Target, outcome.Damage);
            StartKnockbackTosses(outcomes);

            if (spec.PlacesFlames)
            {
                foreach (var hex in _hexGrid.GetHexesInRadius(center.col, center.row, spec.ExplosionRadius))
                {
                    if (!_hexGrid.IsInBounds(hex.col, hex.row) || ArenaWallBetween(center, hex))
                        continue;
                    TryIgniteTree(hex.col, hex.row, 1f);
                    PlaceFlame(hex.col, hex.row);
                }
            }

            _explosionFlashes.Add(new ExplosionFlash { Center = center, Radius = spec.ExplosionRadius, TimeLeft = ExplosionFlashSeconds, Color = spec.ExplosionColor });
            string message = outcomes.Count > 0
                ? BuildCombatLogMessage(projectile.Caster, move, outcomes).Replace($" used {move.Name}:", $"'s {move.Name} explodes:")
                : $"{projectile.Caster.Name}'s {move.Name} explodes, but nobody is caught in the blast.";
            ShowCombatMessage(message, BuildDamageCalcLines(move, outcomes));
        }

        /// <summary>
        /// Sets a tile alight with a FlameTile: grass burns as usual (TryIgniteTile, direct fire);
        /// any other open ground gets a FlameTile with no grass under it, so it simply burns out.
        /// Water and impassable tiles never hold flames.
        /// </summary>
        private void PlaceFlame(int col, int row)
        {
            var tile = _map.GetTile(col, row);
            if (tile == null || !tile.Passable || tile.Type == "water" || _flameTiles.Any(f => f.Tile == (col, row)))
                return;
            if (_grassPatches.Any(g => g.Tile == (col, row)))
            {
                TryIgniteTile(col, row, directFire: true);
                return;
            }
            _flameTiles.Add(new FlameTile((col, row), FlameTileDurationTurns));
        }

        // ------------------------------------------------------------ Drawing

        /// <summary>World-space: skill-shot targeting, channel target markers, projectiles, explosion flashes. Call inside the camera-transformed batch.</summary>
        private void DrawChannelsAndProjectiles(Vector2 viewportSize, MouseState mouseState)
        {
            if (_skillShotModeActive)
            {
                var hoveredHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
                foreach (var hex in _skillShotValidTiles)
                    DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row), new Color(255, 140, 40, 45), new Color(255, 160, 60, 90));

                if (_skillShotValidTiles.Contains(hoveredHex) && _pendingMove?.Projectile != null)
                {
                    var casterHex = _hexGrid.WorldToHex(_playerUnit.Position);
                    int distance = _hexGrid.GetDistance(casterHex.col, casterHex.row, hoveredHex.col, hoveredHex.row);
                    var look = _pendingMove.Projectile;
                    foreach (var hex in _hexGrid.GetHexesOnLineThroughTarget(casterHex.col, casterHex.row, hoveredHex.col, hoveredHex.row, distance))
                        DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row), look.PathColor * 0.45f, look.PathColor * 0.8f);
                    foreach (var hex in _hexGrid.GetHexesInRadius(hoveredHex.col, hoveredHex.row, look.ExplosionRadius))
                        if (_hexGrid.IsInBounds(hex.col, hex.row))
                            DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row), look.ExplosionColor * 0.2f, look.ExplosionColor * 0.45f);
                    DrawHexFilled(_hexGrid.HexToWorld(hoveredHex.col, hoveredHex.row), look.ExplosionColor * 0.65f, Color.White);
                }
                else if (_skillShotValidTiles.Contains(hoveredHex) && _pendingMove != null && _pendingMove.TeleportsCaster)
                {
                    foreach (var hex in _hexGrid.GetNeighbors(hoveredHex.col, hoveredHex.row))
                        DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row), new Color(170, 100, 255, 90), new Color(200, 150, 255, 180));
                    DrawHexFilled(_hexGrid.HexToWorld(hoveredHex.col, hoveredHex.row), new Color(170, 100, 255, 170), Color.White);
                }
            }

            foreach (var channel in _channels)
            {
                var look = channel.Move.Projectile;
                DrawHexFilled(_hexGrid.HexToWorld(channel.TargetTile.col, channel.TargetTile.row),
                    (look?.ExplosionColor ?? Color.OrangeRed) * 0.25f, (look?.ExplosionColor ?? Color.OrangeRed) * 0.9f);
            }

            foreach (var projectile in _projectiles)
            {
                var spec = projectile.Move.Projectile;
                DrawHexFilled(_hexGrid.HexToWorld(projectile.TargetTile.col, projectile.TargetTile.row), spec.ExplosionColor * 0.25f, spec.ExplosionColor * 0.9f);
                for (int i = projectile.PathIndex + 1; i < projectile.Path.Count; i++)
                {
                    var p = _hexGrid.HexToWorld(projectile.Path[i].col, projectile.Path[i].row);
                    _spriteBatch.Draw(_whitePixel, new Rectangle((int)p.X - 2, (int)p.Y - 2, 4, 4), projectile.Move.Projectile.PathColor);
                }
                DrawProjectileSprite(projectile.DrawPosition, projectile.Move.Projectile);
            }

            foreach (var flash in _explosionFlashes)
            {
                float t = flash.TimeLeft / ExplosionFlashSeconds;
                foreach (var hex in _hexGrid.GetHexesInRadius(flash.Center.col, flash.Center.row, flash.Radius))
                {
                    if (!_hexGrid.IsInBounds(hex.col, hex.row))
                        continue;
                    int d = _hexGrid.GetDistance(flash.Center.col, flash.Center.row, hex.col, hex.row);
                    // Every ring of the blast stays clearly visible (inner rings brighter), and the
                    // outermost ring gets an outline so the full radius reads at a glance.
                    float falloff = 1f - 0.5f * d / (float)Math.Max(1, flash.Radius);
                    Color edge = d == flash.Radius ? flash.Color * t : Color.Transparent;
                    DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row), flash.Color * (0.75f * t * falloff), edge);
                }
            }
        }

        /// <summary>A pulsing three-layer orb, colored and sized by the spell's own ProjectileSpec (Fireball orange, Arcane Orb violet, ...).</summary>
        private void DrawProjectileSprite(Vector2 center, ProjectileSpec spec)
        {
            float pulse = 1f + 0.12f * (float)Math.Sin(Environment.TickCount / 90.0);
            foreach (var (size, color) in new[] { (22, spec.OuterColor), (16, spec.MidColor), (9, spec.CoreColor) })
            {
                int s = (int)(size * pulse * spec.SpriteScale);
                _spriteBatch.Draw(_whitePixel, new Rectangle((int)center.X - s / 2, (int)center.Y - s / 2, s, s), color);
            }
        }
    }
}
