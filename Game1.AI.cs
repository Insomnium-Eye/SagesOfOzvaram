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
    /// Otherwise the unit falls back to the older combat logic (summon, attack the highest-aggro
    /// reachable hostile, potion, move toward the highest-aggro visible hostile).
    ///
    /// A turn is a loop of single actions (RunAiActionLoop) until the unit runs out of AP, stops
    /// making progress, or decides it's done - so e.g. a kill can be followed by a heal.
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

        private bool CanAiMove(BaseUnit ai) => !ai.IsKnockedDown && !ai.StatusEffects.Any(e => e.PreventsMovement);

        /// <summary>The hand `ai` casts from, or null if it has none (summons/beasts) or can't cast (Silenced).</summary>
        private List<object> GetAiCastableHand(BaseUnit ai)
        {
            if (ai.Class == HeroClass.None || ai.IsSilenced)
                return null;
            return EnsureHandInitialized(ai.Class);
        }

        // ------------------------------------------------------------------ the turn loop

        /// <summary>
        /// One AI turn for any non-neutral AI unit (heroes and hostile creatures): repeats
        /// RunAiStep until it says stop, AP runs out, or an action spends no AP.
        /// </summary>
        private void RunAiActionLoop(BaseUnit ai)
        {
            // Start-of-turn coin flip: heads draws one card, tails goes straight to the other checks.
            if (ai.Class != HeroClass.None && _aiTargetRandom.Next(2) == 0)
            {
                GameLogger.Log($"[AI] {ai.Name} wins the start-of-turn coin flip");
                TryAiDrawCard(ai);
            }

            for (int i = 0; i < MaxAiActionsPerTurn; i++)
            {
                if (!ai.IsAlive || ai.CurrentAP <= 0)
                    return;
                int apBefore = ai.CurrentAP;
                if (!RunAiStep(ai))
                    return;
                if (ai.CurrentAP >= apBefore)
                    return; // no progress - avoid looping on a free action
            }
        }

        /// <summary>One action, in priority order. Returns true to keep going, false when the turn is over.</summary>
        private bool RunAiStep(BaseUnit ai)
        {
            if (TryAiLethalStrike(ai))
                return true;
            if (TryAiHealAlly(ai))
                return true;

            var hostiles = GetVisibleHostiles(ai);
            if (hostiles.Count == 0)
            {
                if (TryAiSelfBuff(ai))
                    return true;
                if (!TryAiWander(ai))
                    AiDrawUntilUnable(ai); // nothing to do - can't even move
                return false;
            }

            // Hostiles in sight, nothing lethal or urgent - the older combat logic.
            if (ai.Class != HeroClass.None && TryAiSummon(ai))
                return true;

            var reachable = GetReachableEnemies(ai, hostiles);
            if (reachable.Count > 0)
            {
                var attackTarget = PickAggroTarget(ai, reachable, reachable.Max(e => ai.GetAggro(e)));
                if (TryAiAttack(ai, attackTarget))
                    return true;
            }

            if (TryAiUtility(ai))
                return true;

            var moveTarget = PickAggroTarget(ai, hostiles, hostiles.Max(e => ai.GetAggro(e)));
            GameLogger.Log($"[AI] {ai.Name} moves toward {moveTarget.Name}");
            int apBeforeMove = ai.CurrentAP;
            if (CanAiMove(ai))
                MoveAiUnitToward(ai, moveTarget);
            TryAiAttack(ai, moveTarget); // may have closed into range
            if (ai.CurrentAP >= apBeforeMove)
                AiDrawUntilUnable(ai); // couldn't move or attack - nothing else to do
            return false;
        }

        // ------------------------------------------------------------------ 1. lethal strike

        private sealed class AiAttackOption
        {
            public Move Move;
            public Weapon Weapon;
            public SpellCard Card; // null for a weapon/racial move
        }

        /// <summary>Every single-target attack `ai` could use: weapon/racial moves, plus attack spell cards from its hand (Level gate, weapon requirement already met).</summary>
        private List<AiAttackOption> GetAiAttackOptions(BaseUnit ai)
        {
            var options = ai.AvailableMovesWithSource
                .Where(e => e.Move.RequiresTarget && !e.Move.HitsCone && !e.Move.IsLeap)
                .Select(e => new AiAttackOption { Move = e.Move, Weapon = e.SourceWeapon })
                .ToList();

            var hand = GetAiCastableHand(ai);
            if (hand == null)
                return options;

            foreach (var card in hand.OfType<SpellCard>())
            {
                var move = card.Effect;
                if (!CardIsUnitAttack(card) || !move.RequiresTarget || move.HitsCone || move.MPCost > ai.Level)
                    continue;
                if (move.RequiredWeaponTypes != null && move.RequiredWeaponTypes.Length > 0
                    && !(ai.EquippedWeapon?.Type is WeaponType t && move.RequiredWeaponTypes.Contains(t)))
                    continue; // would need a weapon swap - not planned for yet
                var weapon = (move.WeaponDamagePercent > 0f || move.WeaponAttackMultiplier > 0f) ? ai.EquippedWeapon : null;
                options.Add(new AiAttackOption { Move = move, Weapon = weapon, Card = card });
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

            AiAttackOption bestOption = null;
            BaseUnit bestVictim = null;
            (int col, int row) bestTile = start;
            float bestHit = -1f;
            int bestCost = int.MaxValue;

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
                    int attackCost = move.DiveScaledAPCost
                        ? AttackResolver.GetAttackAPCost(ai, victim, move, option.Weapon, _hexGrid, _map)
                        : ai.GetEffectiveAPCost(move, option.Weapon);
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
                            bestVictim = victim;
                            bestTile = tile;
                            bestHit = hit;
                            bestCost = totalCost;
                        }
                    }
                }
            }

            if (bestOption == null)
                return false;

            GameLogger.Log($"[AI] {ai.Name} goes for the kill: {bestOption.Move.Name} on {bestVictim.Name} ({bestHit:P0} to hit, {bestCost} AP)");
            _console.Log($"[AI] {ai.Name} sees a kill on {bestVictim.Name} with {bestOption.Move.Name} ({bestHit:P0})");

            if (bestTile != start)
            {
                MoveUnitTowards(ai, bestTile);
                // A trap or a beam on the way can stop (or kill) it short - re-check before swinging.
                if (!ai.IsAlive)
                    return true;
                int distanceNow = HexDistance(HexOf(ai), HexOf(bestVictim));
                if (distanceNow == 0 || bestOption.Move.GetTargetingDistance(ai, bestVictim, distanceNow) > bestOption.Move.GetEffectiveRange(ai, bestOption.Weapon)
                    || ai.GetEffectiveAPCost(bestOption.Move, bestOption.Weapon) > ai.CurrentAP)
                    return true;
            }

            AiExecuteAttack(ai, bestOption.Move, bestOption.Weapon, bestVictim, bestOption.Card);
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
                        DiscardCard(ai.Class, hand, card);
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
                DiscardCard(ai.Class, hand, card);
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
            if (!_classDecks.TryGetValue(ai.Class, out var deck) || deck == null || deck.Count == 0)
                return false;

            var hand = EnsureHandInitialized(ai.Class);
            int cost = GetDrawAPCost(ai);
            if (hand.Count >= MaxHandSize || cost > ai.CurrentAP)
                return false;

            var drawn = DrawCardsFromDeck(ai.Class, 1);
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

        /// <summary>Resolve one AI attack (weapon, racial move or attack spell) with all the usual follow-ups, discarding `card` if it was a spell.</summary>
        private void AiExecuteAttack(BaseUnit ai, Move move, Weapon sourceWeapon, BaseUnit target, SpellCard card = null)
        {
            var aiHex = HexOf(ai);
            var targetHex = HexOf(target);
            BaseUnit primaryTarget = move.HitsCone || !move.RequiresTarget ? null : target;
            HexDirection? aimDirection = move.HitsCone
                ? _hexGrid.GetDirectionTo(aiHex.col, aiHex.row, targetHex.col, targetHex.row)
                : null;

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
                var hand = EnsureHandInitialized(ai.Class);
                DiscardCard(ai.Class, hand, card);
            }
        }
    }
}
