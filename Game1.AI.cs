using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Global AI behaviors, on request - they apply to every AI unit regardless of rank or type:
    ///   1. Lethal strike (hostile AI only): if any attack or attack spell can kill a visible
    ///      enemy OR neutral this turn - counting movement first - do it, whatever the hit chance.
    ///      The highest hit chance wins among several lethal options, then the cheapest in AP.
    ///   2. Heal: a unit with a targeted heal (spell card or ability) heals the most-wounded ally
    ///      in range below 50% HP (itself included).
    ///   3. No visible hostiles: cast self-buffs it doesn't already have.
    ///   4. No visible hostiles and nothing left to use: move in a random direction.
    /// Card draws (casters only): a coin flip at the start of the turn draws one card (hand
    /// limit 10). When the unit has nothing else to do (it can't wander, or can neither attack
    /// nor move toward a hostile) it draws cards until it can't anymore (AP, full hand, empty deck).
    /// Otherwise the unit picks a MODE from its circumstances (Attack, Flee, Defend, Objective -
    /// see Game1.AI.Combat.cs) and takes the best-scoring action for that mode.
    ///
    /// A turn is a series of single actions, one per Update once the previous one's movement
    /// has finished playing (RunAiActionLoop starts it, ContinueAiTurn takes each next step),
    /// until the unit runs out of AP, stops making progress, or decides it's done. Waiting
    /// matters: a unit's Position only reaches a tile once its walk animation ends, so an
    /// attack right after a move in the same frame would be measured from the old tile.
    /// The aggro lock (Game1.AggroLock.cs) still overrides all of this.
    /// </summary>
    public partial class Game1
    {
        /// <summary>Safety cap on actions per AI turn (each must also spend AP to continue).</summary>
        private const int MaxAiActionsPerTurn = 8;

        /// <summary>An ally below this fraction of max HP gets healed (behavior 2).</summary>
        private const float AiHealThreshold = 0.5f;

        private (int col, int row) HexOf(BaseUnit unit) => _hexGrid.WorldToHex(unit.Position);

        private int HexDistance((int col, int row) a, (int col, int row) b) => _hexGrid.GetDistance(a.col, a.row, b.col, b.row);

        private double TileHeight((int col, int row) hex) => _map.GetTile(hex.col, hex.row)?.Height ?? 0.0;

        // ------------------------------------------------------------------ who's who

        /// <summary>A living, non-relic unit on another team that isn't a passive wild creature (an ownerless Wild unit that isn't Hostile).</summary>
        private bool IsHostileTo(BaseUnit ai, BaseUnit other) =>
            other.IsAlive && !other.IsFainted && !other.IsRelic
            && GetTeamRoot(other) != GetTeamRoot(ai)
            && !(other.Owner == null && other.Factions.Contains(Faction.Wild) && other.Disposition != Disposition.Hostile);

        /// <summary>Every unit `ai`'s team can see (fog of war, not hidden by invisibility) that passes `filter`.</summary>
        private List<BaseUnit> GetVisibleUnitsFor(BaseUnit ai, Func<BaseUnit, bool> filter)
        {
            var team = GetTeamRoot(ai);
            var visible = GetVisibleTilesForTeam(team);
            return _units.Where(u => u != ai && filter(u) && visible.Contains(HexOf(u)) && !IsHiddenFromTeam(u, team)).ToList();
        }

        private List<BaseUnit> GetVisibleHostiles(BaseUnit ai) => GetVisibleUnitsFor(ai, u => IsHostileTo(ai, u));

        /// <summary>Free to walk: not knocked down, not rooted, and not holding a pin (walking off would leave its victim).</summary>
        private bool CanAiMove(BaseUnit ai) => !ai.IsKnockedDown && !ai.StatusEffects.Any(e => e.PreventsMovement || e.PinnedTarget != null);

        /// <summary>The hand `ai` casts from, or null if it has none (summons/beasts) or can't cast (Silenced).</summary>
        private List<object> GetAiCastableHand(BaseUnit ai)
        {
            if (ai.Class == HeroClass.None || ai.IsSilenced)
                return null;
            return EnsureHandInitialized(ai);
        }

        // ------------------------------------------------------------------ the turn loop

        /// <summary>The AI turn in progress (null when none): whose it is and how far it's got.</summary>
        private sealed class AiTurnState
        {
            public BaseUnit Unit;
            public int Steps;
            public AiMode? Mode; // last mode announced, so the log only notes changes
        }

        private AiTurnState _aiTurn;

        /// <summary>
        /// Start one AI turn for any non-neutral AI unit (heroes and hostile creatures): the
        /// start-of-turn card coin flip, then the first action. Update calls ContinueAiTurn for
        /// each next action once AiReadyForNextStep says the last one has finished playing.
        /// </summary>
        private void RunAiActionLoop(BaseUnit ai)
        {
            // Start-of-turn coin flip: heads draws one card, tails goes straight to the other checks.
            if (ai.Class != HeroClass.None && _aiTargetRandom.Next(2) == 0)
            {
                GameLogger.Log($"[AI] {ai.Name} wins the start-of-turn coin flip");
                TryAiDrawCard(ai);
            }

            _aiTurn = new AiTurnState { Unit = ai };
            ContinueAiTurn();
        }

        /// <summary>An AI turn is waiting for its next step and nothing is still walking (attack animations are already gated by Update).</summary>
        private bool AiReadyForNextStep() => _aiTurn != null && !_units.Any(u => u.IsMoving);

        /// <summary>Take the AI turn's next action, or end the turn: out of AP, dead, no progress, the step said stop, or the safety cap.</summary>
        private void ContinueAiTurn()
        {
            var turn = _aiTurn;
            if (turn == null)
                return;
            var ai = turn.Unit;
            if (ai != _turnSystem.CurrentUnit || !ai.IsAlive || ai.IsFainted || ai.CurrentAP <= 0 || turn.Steps >= MaxAiActionsPerTurn)
            {
                _aiTurn = null;
                return;
            }

            turn.Steps++;
            int apBefore = ai.CurrentAP;
            bool keepGoing = RunAiStep(ai);
            if (!keepGoing || ai.CurrentAP >= apBefore)
                _aiTurn = null; // done, or no progress - avoid looping on a free action
        }

        /// <summary>One action, in priority order. Returns true to keep going, false when the turn is over.</summary>
        private bool RunAiStep(BaseUnit ai)
        {
            // Asleep, meditating, stunned...: nothing more this turn.
            if (ai.GetRestrictingEffect() != null)
                return false;

            // Pinning (Dusk Roachlin) allows only what the player's menu allows: Syphon - used
            // whenever it can be (on request; physical, so Silence doesn't stop it) - then the Release it forces; otherwise hold the pin.
            var pin = ai.StatusEffects.FirstOrDefault(e => e.Name == "Pinning");
            if (pin != null)
            {
                if (pin.SyphonedThisPin || pin.PinnedTarget == null || !pin.PinnedTarget.IsAlive)
                    return AiReleasePin(ai) && RunAiStep(ai); // Release is free - carry on from the new tile
                var syphon = RaceAttacks.RoachlinSyphon;
                if (ai.CurrentAP >= syphon.APCost && ai.CurrentMP >= syphon.MPCost)
                {
                    GameLogger.Log($"[AI] {ai.Name} syphons its pinned {pin.PinnedTarget.Name}");
                    CastSyphon(ai);
                    return true;
                }
                return false; // keeps the pin
            }

            if (TryAiLethalStrike(ai))
                return true;
            if (TryAiHealAlly(ai))
                return true;

            var hostiles = GetVisibleHostiles(ai);
            var mode = DecideAiMode(ai, hostiles, out string why);
            if (_aiTurn != null && _aiTurn.Mode != mode)
            {
                _aiTurn.Mode = mode;
                GameLogger.Log($"[AI] {ai.Name} mode: {mode} ({why})");
            }
            return RunAiModeStep(ai, mode, hostiles); // Game1.AI.Combat.cs
        }

        // ------------------------------------------------------------------ 1. lethal strike

        private sealed class AiAttackOption
        {
            public Move Move;
            public Weapon Weapon;
            public SpellCard Card;   // null for a weapon/racial move
            public Weapon SwapTo;    // a spell that needs a weapon from the inventory equipped first (+1 AP)

            /// <summary>AP including the weapon swap, for a target-independent move.</summary>
            public int BaseAPCost(BaseUnit ai) => ai.GetEffectiveAPCost(Move, Weapon) + (SwapTo != null ? 1 : 0);
        }

        /// <summary>Every single-target attack `ai` could use: weapon/racial moves, plus attack spell cards from its hand (Level gate; a required weapon is equipped, or carried and swapped to for +1 AP).</summary>
        private List<AiAttackOption> GetAiAttackOptions(BaseUnit ai) =>
            GetAiAllAttackOptions(ai).Where(o => o.Move.RequiresTarget && !o.Move.HitsCone && !o.Move.IsLeap && !SpellIsSkillShotMove(o.Move)).ToList();

        private static bool SpellIsSkillShotMove(Move move) => move.Projectile != null || move.TargetsTile;

        /// <summary>
        /// Every attack `ai` could use, any shape (single target, cone, area, skill shot, leap):
        /// weapon/racial moves plus attack spell cards from its hand. A card that needs a weapon
        /// type `ai` isn't holding is only offered if one is in the inventory (SwapTo, +1 AP) -
        /// weapons are swapped only when a spell requires it.
        /// </summary>
        private List<AiAttackOption> GetAiAllAttackOptions(BaseUnit ai)
        {
            var options = ai.AvailableMovesWithSource
                .Where(e => !e.Move.IsGrab) // Grab isn't planned for by the AI yet
                .Select(e => new AiAttackOption { Move = e.Move, Weapon = e.SourceWeapon })
                .ToList();

            var hand = GetAiCastableHand(ai);
            if (hand == null)
                return options;

            foreach (var card in hand.OfType<SpellCard>())
            {
                var move = card.Effect;
                if (move.MPCost > ai.Level)
                    continue;
                bool isAttack = SpellIsSkillShot(card) ? move.BaseDamage > 0 || move.HitsPathRadius > 0 : SpellCastsAsAttack(card);
                if (!isAttack)
                    continue;

                Weapon swapTo = null;
                if (move.RequiredWeaponTypes != null && move.RequiredWeaponTypes.Length > 0
                    && !(ai.EquippedWeapon?.Type is WeaponType t && move.RequiredWeaponTypes.Contains(t)))
                {
                    swapTo = ai.Inventory.FirstOrDefault(w => w.Type.HasValue && move.RequiredWeaponTypes.Contains(w.Type.Value));
                    if (swapTo == null)
                        continue; // can't meet the requirement at all
                }
                var held = swapTo ?? ai.EquippedWeapon;
                var weapon = (move.WeaponDamagePercent > 0f || move.WeaponAttackMultiplier > 0f) ? held : null;
                options.Add(new AiAttackOption { Move = move, Weapon = weapon, Card = card, SwapTo = swapTo });
            }
            return options;
        }

        /// <summary>Whether a hit from `move` would bring `target` to 0 HP (shields included), ignoring crits and hit chance.</summary>
        private bool IsAiHitLethal(BaseUnit ai, Move move, Weapon weapon, BaseUnit target, int distanceTiles)
        {
            if (move.ExecutesBelowHPPercent > 0f && target.HP <= target.EffectiveMaxHP * move.ExecutesBelowHPPercent)
                return true;

            int raw = move.GetDamage(ai, target, weapon);
            float heightMultiplier = move.GetHeightDamageMultiplier(ai, target, distanceTiles);
            if (heightMultiplier != 1f)
                raw = Math.Max(1, (int)Math.Round(raw * heightMultiplier));

            int total = target.PreviewDamageTaken(raw, move.DamageType).FinalDamage * (move.IsMultiHit ? Math.Max(1, move.HitCountMin) : 1);
            if (move.HasSecondaryDamage)
                total += target.PreviewDamageTaken(move.GetSecondaryDamage(ai), move.SecondaryDamageType).FinalDamage;

            return total > 0 && total >= target.HP + target.ShieldPoints;
        }

        /// <summary>
        /// Behavior 1. Hostile AI only (callers skip it for neutral creatures). Considers every
        /// tile it can reach while still affording the attack, picks the lethal option with the
        /// best hit chance (then the cheapest), moves there if needed and attacks.
        /// </summary>
        private bool TryAiLethalStrike(BaseUnit ai)
        {
            var team = GetTeamRoot(ai);
            var victims = GetVisibleUnitsFor(ai, u => u.IsAlive && !u.IsFainted && !u.IsRelic && GetTeamRoot(u) != team);
            if (victims.Count == 0)
                return false;

            var options = GetAiAttackOptions(ai);
            if (options.Count == 0)
                return false;

            var start = HexOf(ai);
            var reach = CanAiMove(ai)
                ? Pathfinder.GetReachableTiles(_hexGrid, _map, start, ai.TilesPerAP, ai.CurrentAP, GetPassageBlockingTiles(ai), GetDestinationBlockingTiles(ai))
                : new Dictionary<(int col, int row), (int tiles, int waterTiles)>();
            reach[start] = (0, 0);

            var lethal = new List<(AiAttackOption Option, BaseUnit Victim, (int col, int row) Tile, float Hit, int Cost)>();

            foreach (var option in options)
            {
                var move = option.Move;
                if (move.MPCost > ai.CurrentMP)
                    continue;
                if (move.RequiredAmmoType.HasValue && ai.GetAmmo(move.RequiredAmmoType.Value) < 1)
                    continue;

                foreach (var victim in victims)
                {
                    var victimHex = HexOf(victim);
                    if (!IsAiHitLethal(ai, move, option.Weapon, victim, HexDistance(start, victimHex)))
                        continue;

                    // A dive's cost and damage depend on where it starts - only from here.
                    int attackCost = (move.DiveScaledAPCost
                        ? AttackResolver.GetAttackAPCost(ai, victim, move, option.Weapon, _hexGrid, _map)
                        : ai.GetEffectiveAPCost(move, option.Weapon)) + (option.SwapTo != null ? 1 : 0);
                    AiAttackOption bestOption = null;
                    (int col, int row) bestTile = start;
                    float bestHit = -1f;
                    int bestCost = int.MaxValue;
                    int range = move.GetEffectiveRange(ai, option.Weapon);

                    foreach (var (tile, steps) in reach)
                    {
                        if (move.DiveScaledAPCost && tile != start)
                            continue;
                        int moveCost = tile == start ? 0 : (int)Math.Ceiling(steps.tiles / (float)ai.TilesPerAP) + steps.waterTiles;
                        int totalCost = moveCost + attackCost;
                        if (totalCost > ai.CurrentAP)
                            continue;

                        int distance = HexDistance(tile, victimHex);
                        if (distance == 0 || move.GetTargetingDistance(ai, victim, distance) > range)
                            continue;

                        double heightDifference = (TileHeight(tile) + ai.FlightAltitude) - (TileHeight(victimHex) + victim.FlightAltitude);
                        float hit = move.Unavoidable ? 1f : move.GetHitChance(ai, victim, option.Weapon, distance, heightDifference);

                        if (hit > bestHit + 0.0001f || (Math.Abs(hit - bestHit) <= 0.0001f && totalCost < bestCost))
                        {
                            bestOption = option;
                            bestTile = tile;
                            bestHit = hit;
                            bestCost = totalCost;
                        }
                    }
                    if (bestOption != null)
                        lethal.Add((bestOption, victim, bestTile, bestHit, bestCost));
                }
            }

            // Execute only when nothing else can finish that target (on request).
            lethal = lethal.Where(l => l.Option.Move.ExecutesBelowHPPercent <= 0f
                    || !lethal.Any(o => o.Victim == l.Victim && o.Option.Move.ExecutesBelowHPPercent <= 0f))
                .ToList();
            if (lethal.Count == 0)
                return false;

            var best = lethal.OrderByDescending(l => l.Hit).ThenBy(l => l.Cost).First();
            GameLogger.Log($"[AI] {ai.Name} goes for the kill: {best.Option.Move.Name} on {best.Victim.Name} ({best.Hit:P0} to hit, {best.Cost} AP)");
            _console.Log($"[AI] {ai.Name} sees a kill on {best.Victim.Name} with {best.Option.Move.Name} ({best.Hit:P0})");

            if (best.Tile != start)
            {
                // Walk there now; the strike itself is the next step, once the walk has played
                // out and the unit really stands on that tile (this check runs again from there).
                MoveUnitTowards(ai, best.Tile);
                return true;
            }

            AiExecuteAttackOption(ai, best.Option, best.Victim);
            return true;
        }

        // ------------------------------------------------------------------ 2. heal allies

        /// <summary>
        /// Behavior 2. Heals the most-wounded ally (by HP %) below AiHealThreshold within range of
        /// one of `ai`'s targeted heals - spell cards (Tez's Mercy, Sunflare Touch) or abilities
        /// (Chitin Ward). Also self-only heal cards (Bandage Wound, ...) when `ai` itself is the one below.
        /// </summary>
        private bool TryAiHealAlly(BaseUnit ai)
        {
            if (ai.CurrentAP < 1)
                return false;

            var team = GetTeamRoot(ai);
            var wounded = _units
                .Where(u => u.IsAlive && !u.IsFainted && !u.IsRelic && GetTeamRoot(u) == team && u.EffectiveMaxHP > 0
                    && u.HP < u.EffectiveMaxHP * AiHealThreshold)
                .OrderBy(u => u.HP / (float)u.EffectiveMaxHP)
                .ToList();
            if (wounded.Count == 0)
                return false;

            var heals = new List<(Move Move, SpellCard Card)>();
            foreach (var ability in AbilityCatalog.GetAbilitiesFor(ai))
                if (ability.IsTargetedHeal && !ability.PullsToCaster)
                    heals.Add((ability, null));
            var hand = GetAiCastableHand(ai);
            if (hand != null)
                foreach (var card in hand.OfType<SpellCard>())
                    if (card.Effect.IsTargetedHeal && !card.Effect.PullsToCaster && card.Effect.MPCost <= ai.Level)
                        heals.Add((card.Effect, card));

            var aiHex = HexOf(ai);
            foreach (var ally in wounded)
            {
                int distance = HexDistance(aiHex, HexOf(ally));
                // Strongest heal for this ally first.
                foreach (var (move, card) in heals.OrderByDescending(h => Healing.GetAmount(h.Move, ally, ai)))
                {
                    if (ai.GetEffectiveAPCost(move, null) > ai.CurrentAP || move.MPCost > ai.CurrentMP)
                        continue;
                    if (distance > move.GetEffectiveRange(ai, null))
                        continue;

                    GameLogger.Log($"[AI] {ai.Name} heals {ally.Name} ({ally.HP}/{ally.EffectiveMaxHP}) with {move.Name}");
                    ApplyTargetedHeal(ai, ally, move);
                    if (card != null)
                        DiscardCard(ai, hand, card);
                    return true;
                }
            }

            // Self-only heal cards (range 0) for the caster itself.
            if (hand != null && wounded.Contains(ai))
            {
                foreach (var card in hand.OfType<SpellCard>().ToList())
                {
                    var m = card.Effect;
                    if ((m.HealFlat > 0 || m.HealPercentMaxHP > 0f) && CardIsSelfOnly(card) && SpellCaster.CanResolveInstantly(m)
                        && !m.IsSleepSpell && !m.IsMeditateSpell // resting has its own rules (TryAiRest)
                        && m.MPCost <= ai.Level && TryAiCastInstant(ai, card, hand))
                        return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ 3. buffs / draw

        /// <summary>Whether `card` is a self-cast that leaves a buff (stats, AP, shield, potions...) rather than only healing.</summary>
        private static bool IsSelfBuffCard(SpellCard card)
        {
            var m = card.Effect;
            if (!CardIsSelfOnly(card) || !SpellCaster.CanResolveInstantly(m) || m.IsSleepSpell || m.IsMeditateSpell)
                return false;
            return m.IsManaShield || m.IsConjurePotions
                || m.StrengthBuff > 0 || m.AccuracyBuff > 0 || m.DefenseBuff > 0 || m.ResistanceBuff > 0 || m.IntelligenceBuff > 0
                || m.SpeedBuff > 0 || m.GrantedAP > 0 || m.InvisibilityRevealRange > 0 || m.SilhouetteExtraRangeOverride > 0
                || m.GrantsGuaranteedNextAttack || m.GrantsRageOnHit || m.LastStandMaxDefResBonus > 0f
                || m.GrantsCounterStance || m.GrantsMovementImpairmentImmunity;
        }

        /// <summary>Don't recast a buff that's already running (Mana Shield would even toggle itself off).</summary>
        private static bool AiAlreadyHasBuff(BaseUnit ai, SpellCard card)
        {
            var m = card.Effect;
            if (m.IsManaShield)
                return ai.ShieldPoints > 0;
            return ai.StatusEffects.Any(e => e.Name == card.Name || e.Name == m.Name
                || (m.InflictsStatusEffect != null && e.Name == m.InflictsStatusEffect));
        }

        /// <summary>Casts an instant self spell through SpellCaster (which pays AP/MP itself) and discards it if it was used up.</summary>
        private bool TryAiCastInstant(BaseUnit ai, SpellCard card, List<object> hand)
        {
            if (ai.GetEffectiveAPCost(card.Effect, null) > ai.CurrentAP || card.Effect.MPCost > ai.CurrentMP)
                return false;

            var result = SpellCaster.Cast(card, ai, new List<BaseUnit>());
            if (!result.Success)
                return false;

            ShowCombatMessage(result.Message);
            GameLogger.Log($"[AI] {ai.Name} casts {card.Name}");
            if (result.ConsumesCard)
                DiscardCard(ai, hand, card);
            return true;
        }

        /// <summary>Behavior 3a: cast the first self-buff in hand that isn't already active.</summary>
        private bool TryAiSelfBuff(BaseUnit ai)
        {
            var hand = GetAiCastableHand(ai);
            if (hand == null)
                return false;

            foreach (var card in hand.OfType<SpellCard>().ToList())
            {
                if (!IsSelfBuffCard(card) || card.Effect.MPCost > ai.Level || AiAlreadyHasBuff(ai, card))
                    continue;
                if (TryAiCastInstant(ai, card, hand))
                    return true;
            }
            return false;
        }

        /// <summary>A caster draws one card, paying the usual (doubling) draw cost. False if it can't: no class, empty deck, hand full (10) or not enough AP.</summary>
        private bool TryAiDrawCard(BaseUnit ai)
        {
            if (ai.Class == HeroClass.None)
                return false;
            if (!_unitDecks.TryGetValue(ai, out var deck) || deck == null || deck.Count == 0)
                return false;

            var hand = EnsureHandInitialized(ai);
            int cost = GetDrawAPCost(ai);
            if (hand.Count >= MaxHandSize || cost > ai.CurrentAP)
                return false;

            var drawn = DrawCardsFromDeck(ai, 1);
            if (drawn.Count == 0)
                return false;

            hand.Add(drawn[0]);
            ai.SpendAP(cost);
            ai.RecordCardDraw();
            ShowCombatMessage($"{ai.Name} draws a card.");
            GameLogger.Log($"[AI] {ai.Name} draws a card");
            return true;
        }

        /// <summary>Nothing left to do: keep drawing until the hand is full, the deck is empty or the next draw is unaffordable.</summary>
        private void AiDrawUntilUnable(BaseUnit ai)
        {
            int drawn = 0;
            while (drawn < MaxHandSize && TryAiDrawCard(ai))
                drawn++;
            if (drawn > 0)
                GameLogger.Log($"[AI] {ai.Name} has nothing to do - drew {drawn} card(s)");
        }

        /// <summary>Step off a pin onto the free adjacent tile fewest visible hostiles can reach (the player's Release, same rules).</summary>
        private bool AiReleasePin(BaseUnit ai)
        {
            var here = HexOf(ai);
            var occupied = GetDestinationBlockingTiles(ai);
            var hostiles = GetVisibleHostiles(ai);
            var tiles = _hexGrid.GetNeighbors(here.col, here.row)
                .Where(h => _hexGrid.IsInBounds(h.col, h.row) && Pathfinder.IsPassable(_hexGrid, _map, h.col, h.row, occupied))
                .ToList();
            if (tiles.Count == 0)
                return false;
            var tile = tiles.OrderBy(t => hostiles.Count(h => HexDistance(t, HexOf(h)) <= 1)).First();
            AiActAs(ai, null, null, () => ExecuteRelease(tile));
            return true;
        }

        // ------------------------------------------------------------------ resting: Meditate / Forced Sleep

        /// <summary>A tile it shouldn't sit still on: burning, brambles, or under an enemy's light beam (flames next door count too - they spread).</summary>
        private bool AiTileIsDangerous(BaseUnit ai, (int col, int row) tile)
        {
            if (_flameTiles.Any(f => HexDistance(f.Tile, tile) <= 1))
                return true;
            if (_brambles.Any(b => b.Tile == tile))
                return true;
            var team = GetTeamRoot(ai);
            return _lightBeams.Any(b => b.Tile == tile && b.Caster != null && GetTeamRoot(b.Caster) != team);
        }

        /// <summary>
        /// Rest when it's safe (on request), as the turn's last action: Forced Sleep when below
        /// 50% HP, otherwise Meditate - only with no enemy in sight and not on a dangerous tile.
        /// Either lasts until an enemy is detected (AiKeepsResting).
        /// </summary>
        private bool TryAiRest(BaseUnit ai)
        {
            var hand = GetAiCastableHand(ai);
            if (hand == null || GetVisibleHostiles(ai).Count > 0 || AiTileIsDangerous(ai, HexOf(ai)) || ai.GetRestrictingEffect() != null)
                return false;
            bool hurt = ai.HP < ai.EffectiveMaxHP * 0.5f;
            foreach (var card in hand.OfType<SpellCard>().ToList())
            {
                var m = card.Effect;
                bool wanted = (m.IsSleepSpell && hurt) || m.IsMeditateSpell;
                if (!wanted || m.MPCost > ai.Level || (m.IsMeditateSpell && hurt && hand.OfType<SpellCard>().Any(c => c.Effect.IsSleepSpell && c.Effect.MPCost <= ai.CurrentMP && c.Effect.MPCost <= ai.Level)))
                    continue; // hurt with Forced Sleep available: sleep instead of meditating
                if (TryAiCastInstant(ai, card, hand))
                    return true;
            }
            return false;
        }

        /// <summary>Stay Meditating / asleep this turn: no enemy in sight, a safe tile, and (asleep) not already back at full HP.</summary>
        private bool AiKeepsResting(BaseUnit ai, StatusEffect effect)
        {
            bool meditating = effect.Name == "Meditating";
            bool asleep = effect.Name == "Deep Sleep";
            if (!meditating && !asleep)
                return false;
            if (asleep && ai.HP >= ai.EffectiveMaxHP)
                return false;
            return GetVisibleHostiles(ai).Count == 0 && !AiTileIsDangerous(ai, HexOf(ai));
        }

        // ------------------------------------------------------------------ 4. wander

        /// <summary>Behavior 4: pick a random direction and walk as far along it as the remaining AP allows.</summary>
        private bool TryAiWander(BaseUnit ai)
        {
            if (!CanAiMove(ai) || ai.CurrentAP < 1)
                return false;

            var start = HexOf(ai);
            var reach = Pathfinder.GetReachableTiles(_hexGrid, _map, start, ai.TilesPerAP, ai.CurrentAP, GetPassageBlockingTiles(ai), GetDestinationBlockingTiles(ai));
            reach.Remove(start);
            if (reach.Count == 0)
                return false;

            double angle = _aiTargetRandom.NextDouble() * Math.PI * 2.0;
            var direction = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            var destination = reach.Keys
                .OrderByDescending(hex => Vector2.Dot(_hexGrid.HexToWorld(hex.col, hex.row) - ai.Position, direction))
                .First();

            GameLogger.Log($"[AI] {ai.Name} sees no hostiles - wanders toward ({destination.col}, {destination.row})");
            MoveUnitTowards(ai, destination);
            return true;
        }

        // ------------------------------------------------------------------ shared attack execution

        /// <summary>Swap to the weapon the option's spell needs (if any, 1 AP), then resolve it against `target` / `aimDirection`.</summary>
        private void AiExecuteAttackOption(BaseUnit ai, AiAttackOption option, BaseUnit target, HexDirection? aimDirection = null)
        {
            if (option.SwapTo != null && ai.EquippedWeapon != option.SwapTo)
            {
                ai.SpendAP(1);
                ai.EquippedWeapon = option.SwapTo;
                ShowCombatMessage($"{ai.Name} draws {option.SwapTo.Name}.");
                GameLogger.Log($"[AI] {ai.Name} swaps to {option.SwapTo.Name} for {option.Move.Name}");
            }
            AiExecuteAttack(ai, option.Move, option.Weapon, target, option.Card, aimDirection);
        }

        /// <summary>Resolve one AI attack (weapon, racial move or attack spell) with all the usual follow-ups, discarding `card` if it was a spell.</summary>
        private void AiExecuteAttack(BaseUnit ai, Move move, Weapon sourceWeapon, BaseUnit target, SpellCard card = null, HexDirection? aimDirection = null)
        {
            var aiHex = HexOf(ai);
            BaseUnit primaryTarget = move.HitsCone || !move.RequiresTarget ? null : target;
            if (move.HitsCone && !aimDirection.HasValue && target != null)
            {
                var targetHex = HexOf(target);
                aimDirection = _hexGrid.GetDirectionTo(aiHex.col, aiHex.row, targetHex.col, targetHex.row);
            }

            var outcomes = AttackResolver.Resolve(ai, primaryTarget, move, sourceWeapon, _hexGrid, _map, _units, aimDirection);
            ApplyDiveLanding(ai, move, primaryTarget);
            ApplyStrayHitsToTrees(ai, move, outcomes);
            ApplyMoveTileEffects(ai, move);
            SpawnAttackAnimations(ai, move, outcomes);
            StartKnockbackTosses(outcomes);
            ShowCombatMessage(BuildCombatLogMessage(ai, move, outcomes), BuildDamageCalcLines(move, outcomes));
            ApplyGrantedCards(ai, outcomes);
            ShowCounterAttacks(outcomes);
            ApplyDisarms(outcomes);
            ApplyFireIgnitions(outcomes);
            ApplyBrambleDestruction(outcomes);

            if (card != null)
            {
                var hand = EnsureHandInitialized(ai);
                DiscardCard(ai, hand, card);
            }
        }
    }
}
