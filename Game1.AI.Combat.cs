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
    /// The circumstance-driven half of the AI (on request). After the global behaviors (lethal
    /// strike, heal an ally below 50% - Game1.AI.cs), each step the unit picks a MODE:
    ///   Attack    - hostiles in sight, nothing urgent: hurt the highest-priority targets.
    ///   Flee      - badly hurt (25% HP) and threatened: escape, defensive buffs, potions.
    ///   Defend    - hurt (50% HP) and threatened, can't flee (Golems), or guarding a hurt ally:
    ///               buffs, shields, taunts, defensive positions.
    ///   Objective - no hostiles in sight: head for the match goal. The only goal so far is
    ///               "defeat every enemy", so this explores (self-buffs, Hallowed Ward, wander).
    ///
    /// Inside a mode every possible action is listed and scored (value per AP, times how much
    /// the mode cares about that kind of action), and the best one is taken. Priority targets
    /// come from aggro. Per-spell rules, all on request:
    ///   - Execute only when nothing else can finish the target (Game1.AI.cs, lethal strike).
    ///   - Divine Rebuke only at targets whose aggro toward the caster is over 10 (or a kill).
    ///   - Area spells are aimed so their center (or, for non-channeled ones, their edge) covers
    ///     the target; channeled ones (Fireball, Arcane Orb) only at targets that won't get away
    ///     (rooted, snared, stunned, asleep, knocked down, slow, channeling) or at groups.
    ///   - Stunning, sleeping or silencing an enemy that is channeling is top priority.
    ///   - Allies are only caught in an attack when it kills a high-priority target.
    ///   - Weapons are swapped only when a spell requires it; Hunters prefer their bow.
    ///   - MP is kept in reserve (enough for a heal) unless the unit carries an MP potion.
    ///   - The AI only ever knows what its team can see.
    /// </summary>
    public partial class Game1
    {
        private enum AiMode { Attack, Flee, Defend, Objective }

        /// <summary>What an action is for - each mode weighs these differently (AiKindMultiplier).</summary>
        private enum AiActionKind { Attack, Approach, Support, Defensive, Escape, Utility }

        private sealed class AiAction
        {
            public string Label;
            public AiActionKind Kind;
            public float Value;
            public float Score;
            public int APCost;      // including any walk first
            public int MPCost;
            public bool Critical;   // may dig into the MP reserve (interrupts, escapes, potions)
            public (int col, int row)? MoveTo;
            public Action Execute;
        }

        /// <summary>Everything one scoring pass needs, worked out once per step.</summary>
        private sealed class AiContext
        {
            public BaseUnit Ai;
            public AiMode Mode;
            public BaseUnit Team;
            public (int col, int row) Start;
            public List<BaseUnit> Hostiles;
            public List<BaseUnit> Allies;        // own team, alive, not the AI itself
            public Dictionary<(int col, int row), int> MoveCost; // reachable tile -> AP to walk there (Start = 0)
            public BaseUnit Priority;            // highest-aggro visible hostile
            public bool PrefersRange;
            public BaseUnit Ward;                // the ally Defend mode is protecting, if any
        }

        private const float AiFleeHpThreshold = 0.25f;
        private const float AiDefendHpThreshold = 0.5f;
        private const float AiMinActionScore = 0.75f;

        /// <summary>Weapons a class would rather hold (on request: the Hunter keeps enemies at range, so she swaps to her bow whenever she can).</summary>
        private static readonly Dictionary<HeroClass, WeaponType[]> AiPreferredWeapons = new Dictionary<HeroClass, WeaponType[]>
        {
            [HeroClass.Hunter] = new[] { WeaponType.Bow, WeaponType.Crossbow },
        };

        /// <summary>Weapons an AI has already enchanted, so Enchant Weapon isn't recast on the same one.</summary>
        private readonly HashSet<Weapon> _aiEnchantedWeapons = new HashSet<Weapon>();

        private static float HpFraction(BaseUnit u) => u.HP / (float)Math.Max(1, u.EffectiveMaxHP);

        private static bool IsChanneling(BaseUnit u) => u.StatusEffects.Any(e => e.Name == ChannelingStatusName);

        /// <summary>Won't get far before a delayed blast lands: rooted, snared, slowed, stunned, asleep, knocked down, channeling, or just slow.</summary>
        private static bool IsPinnedDown(BaseUnit u) =>
            u.IsKnockedDown || IsChanneling(u) || u.Speed <= 2
            || u.StatusEffects.Any(e => e.RestrictsActions || e.PreventsMovement || e.SpeedReductionPercent > 0f);

        // ------------------------------------------------------------------ threat and mode

        /// <summary>The farthest `unit` can hit with a weapon or racial move (hand spells are hidden information).</summary>
        private static int AiMaxKnownRange(BaseUnit unit)
        {
            int best = 1;
            foreach (var (move, weapon) in unit.AvailableMovesWithSource)
                if (move.RequiresTarget || move.HitsCone)
                    best = Math.Max(best, move.GetEffectiveRange(unit, weapon));
            return best;
        }

        /// <summary>How far `hostile` could strike next turn: a full turn of walking plus its longest known reach.</summary>
        private int AiThreatReach(BaseUnit hostile) =>
            (hostile.StatusEffects.Any(e => e.PreventsMovement || e.RestrictsActions) ? 0 : hostile.TilesPerAP * hostile.MaxAP) + AiMaxKnownRange(hostile);

        private bool AiThreatens(BaseUnit hostile, (int col, int row) tile) => HexDistance(HexOf(hostile), tile) <= AiThreatReach(hostile);

        private int AiThreatCount(List<BaseUnit> hostiles, (int col, int row) tile) => hostiles.Count(h => AiThreatens(h, tile));

        private bool AiCanFlee(BaseUnit ai) => !ai.ExtraTypes.Contains("Golem") && !ai.IsRelic && CanAiMove(ai);

        private static bool AiHasProtectCard(List<object> hand) =>
            hand != null && hand.OfType<SpellCard>().Any(c => c.Effect.IsBodyGuard || c.Effect.IsAggroGeneration || c.Effect.IsAreaAggroGeneration
                || c.Effect.IsAllyShield || c.Effect.IsShieldWallAura || c.Name == "Guardian Step");

        /// <summary>A hurt (50% HP or less), threatened ally within 4 tiles - only if `ai` holds a way to protect it.</summary>
        private BaseUnit AiAllyToProtect(BaseUnit ai, List<BaseUnit> hostiles)
        {
            if (!AiHasProtectCard(GetAiCastableHand(ai)))
                return null;
            var aiHex = HexOf(ai);
            var team = GetTeamRoot(ai);
            return _units
                .Where(u => u != ai && u.IsAlive && !u.IsFainted && !u.IsRelic && GetTeamRoot(u) == team
                    && HpFraction(u) <= AiDefendHpThreshold && HexDistance(aiHex, HexOf(u)) <= 4
                    && hostiles.Any(h => AiThreatens(h, HexOf(u))))
                .OrderBy(HpFraction)
                .FirstOrDefault();
        }

        private AiMode DecideAiMode(BaseUnit ai, List<BaseUnit> hostiles, out string why)
        {
            if (hostiles.Count == 0)
            {
                why = "no hostiles in sight";
                return AiMode.Objective;
            }

            int threats = AiThreatCount(hostiles, HexOf(ai));
            float hp = HpFraction(ai);
            if (threats > 0 && hp <= AiFleeHpThreshold)
            {
                if (AiCanFlee(ai))
                {
                    why = $"{hp:P0} HP, {threats} threat(s)";
                    return AiMode.Flee;
                }
                why = $"{hp:P0} HP, {threats} threat(s), can't flee";
                return AiMode.Defend;
            }
            if (threats > 0 && hp <= AiDefendHpThreshold)
            {
                why = $"{hp:P0} HP, {threats} threat(s)";
                return AiMode.Defend;
            }
            var ward = AiAllyToProtect(ai, hostiles);
            if (ward != null)
            {
                why = $"protecting {ward.Name}";
                return AiMode.Defend;
            }
            why = $"{hostiles.Count} hostile(s) in sight";
            return AiMode.Attack;
        }

        private static float AiKindMultiplier(AiMode mode, AiActionKind kind) => (mode, kind) switch
        {
            (AiMode.Attack, AiActionKind.Defensive) => 0.7f,
            (AiMode.Attack, AiActionKind.Escape) => 0.5f,
            (AiMode.Defend, AiActionKind.Attack) => 0.6f,
            (AiMode.Defend, AiActionKind.Approach) => 0.3f,
            (AiMode.Defend, AiActionKind.Defensive) => 1.6f,
            (AiMode.Defend, AiActionKind.Support) => 1.2f,
            (AiMode.Defend, AiActionKind.Escape) => 0.8f,
            (AiMode.Flee, AiActionKind.Attack) => 0.3f,
            (AiMode.Flee, AiActionKind.Approach) => 0f,
            (AiMode.Flee, AiActionKind.Support) => 0.6f,
            (AiMode.Flee, AiActionKind.Defensive) => 1.2f,
            (AiMode.Flee, AiActionKind.Escape) => 2f,
            _ => 1f,
        };

        /// <summary>MP to hold back: enough for the unit's cheapest heal (3 for other casters), none if it carries an MP potion.</summary>
        private int AiMpReserve(BaseUnit ai)
        {
            if (ai.Consumables.Any(c => c.RestoreMP > 0))
                return 0;
            var healCosts = AbilityCatalog.GetAbilitiesFor(ai).Where(m => m.Heals && m.MPCost > 0).Select(m => m.MPCost).ToList();
            var hand = GetAiCastableHand(ai);
            if (hand != null)
                healCosts.AddRange(hand.OfType<SpellCard>().Where(c => c.Effect.Heals && c.Effect.MPCost > 0).Select(c => c.Effect.MPCost));
            if (healCosts.Count > 0)
                return healCosts.Min();
            return ai.Class != HeroClass.None ? Math.Min(3, ai.MaxMP / 4) : 0;
        }

        // ------------------------------------------------------------------ the mode step

        /// <summary>One action in `mode`. Returns true to keep going, false when the turn is over.</summary>
        private bool RunAiModeStep(BaseUnit ai, AiMode mode, List<BaseUnit> hostiles)
        {
            if (TryAiEquipPreferredWeapon(ai, hostiles))
                return true;
            if (mode == AiMode.Objective)
                return RunAiObjectiveStep(ai);

            var ctx = BuildAiContext(ai, mode, hostiles);
            var actions = GatherAiActions(ctx);

            int reserve = AiMpReserve(ai);
            var best = actions
                .Where(a => a.Critical || a.MPCost == 0 || ai.CurrentMP - a.MPCost >= reserve)
                .Where(a => a.Score >= AiMinActionScore)
                .OrderByDescending(a => a.Score)
                .FirstOrDefault();

            // Fleeing: getting away beats trading hits - attack only once there's nowhere safer
            // to go, and never from invisibility (attacking would break it).
            if (mode == AiMode.Flee && (best == null || best.Kind == AiActionKind.Attack))
            {
                bool hidden = ai.StatusEffects.Any(e => e.Name.Contains("Invisib"));
                if (AiRetreatTile(ctx) is (int col, int row) safer)
                {
                    GameLogger.Log($"[AI] {ai.Name} [Flee] retreats to ({safer.col}, {safer.row})");
                    MoveUnitTowards(ai, safer);
                    return true;
                }
                if (hidden)
                    best = null;
            }

            if (best != null)
            {
                string walk = best.MoveTo.HasValue && best.MoveTo.Value != ctx.Start ? $", walking to ({best.MoveTo.Value.col}, {best.MoveTo.Value.row}) first" : "";
                GameLogger.Log($"[AI] {ai.Name} [{mode}] {best.Label} - score {best.Score:0.0}, {best.APCost} AP{walk}");
                if (best.MoveTo.HasValue && best.MoveTo.Value != ctx.Start)
                {
                    // The action itself is re-planned next step, from the tile it's standing on.
                    MoveUnitTowards(ai, best.MoveTo.Value);
                    return true;
                }
                best.Execute();
                return true;
            }

            // Nothing worth doing from here: reposition for the mode, or draw if it can't.
            int apBefore = ai.CurrentAP;
            if (CanAiMove(ai))
            {
                switch (mode)
                {
                    case AiMode.Attack: AiApproach(ctx); break;
                    case AiMode.Flee: AiRetreat(ctx); break;
                    case AiMode.Defend: AiTakeDefensivePosition(ctx); break;
                }
            }
            if (ai.CurrentAP < apBefore)
                return true; // moved - maybe something's in reach now
            AiDrawUntilUnable(ai);
            return false;
        }

        /// <summary>No hostiles in sight. The only objective so far is "defeat every enemy", so: buff up, scout, tame, then explore.</summary>
        private bool RunAiObjectiveStep(BaseUnit ai)
        {
            if (TryAiSelfBuff(ai))
                return true;

            var ctx = BuildAiContext(ai, AiMode.Objective, new List<BaseUnit>());
            var actions = new List<AiAction>();
            var hand = GetAiCastableHand(ai);
            if (hand != null)
            {
                foreach (var card in hand.OfType<SpellCard>().Where(c => AiCanAfford(ai, c)).ToList())
                {
                    if (card.Effect.IsReveal)
                        AddAiRevealAction(ctx, card, actions);
                    else if (card.Effect.IsTameBeast)
                        AddAiTameActions(ctx, card, actions);
                }
            }
            int reserve = AiMpReserve(ai);
            var best = actions.Where(a => a.MPCost == 0 || ai.CurrentMP - a.MPCost >= reserve)
                .Where(a => a.Score >= AiMinActionScore).OrderByDescending(a => a.Score).FirstOrDefault();
            if (best != null)
            {
                GameLogger.Log($"[AI] {ai.Name} [Objective] {best.Label} - score {best.Score:0.0}");
                best.Execute();
                return true;
            }

            // Arena: go pick up a card lying in sight.
            if (TryAiSeekArenaCard(ai))
                return true;

            // Safe and nothing else to do: Forced Sleep if hurt, else Meditate - it ends the turn.
            if (TryAiRest(ai))
                return false;

            if (!TryAiWander(ai))
                AiDrawUntilUnable(ai); // nothing to do - can't even move
            return false;
        }

        /// <summary>Hunters (AiPreferredWeapons) swap to their bow when it's in the pack and nothing is adjacent - 1 AP, same as the Items menu.</summary>
        private bool TryAiEquipPreferredWeapon(BaseUnit ai, List<BaseUnit> hostiles)
        {
            if (!AiPreferredWeapons.TryGetValue(ai.Class, out var preferred) || ai.CurrentAP < 2)
                return false;
            if (ai.EquippedWeapon?.Type is WeaponType held && preferred.Contains(held))
                return false;
            var weapon = ai.Inventory.FirstOrDefault(w => w.Type.HasValue && preferred.Contains(w.Type.Value));
            if (weapon == null)
                return false;
            var aiHex = HexOf(ai);
            if (hostiles.Any(h => HexDistance(aiHex, HexOf(h)) <= 1))
                return false; // too close for a bow - fight with what's in hand

            ai.SpendAP(1);
            ai.EquippedWeapon = weapon;
            ShowCombatMessage($"{ai.Name} draws {weapon.Name}.");
            GameLogger.Log($"[AI] {ai.Name} swaps to preferred weapon {weapon.Name}");
            return true;
        }

        private AiContext BuildAiContext(BaseUnit ai, AiMode mode, List<BaseUnit> hostiles)
        {
            var start = HexOf(ai);
            var moveCost = new Dictionary<(int col, int row), int> { [start] = 0 };
            if (CanAiMove(ai) && ai.CurrentAP > 0)
            {
                var reach = Pathfinder.GetReachableTiles(_hexGrid, _map, start, ai.TilesPerAP, ai.CurrentAP, GetPassageBlockingTiles(ai), GetDestinationBlockingTiles(ai));
                foreach (var (tile, steps) in reach)
                    if (tile != start)
                        moveCost[tile] = (int)Math.Ceiling(steps.tiles / (float)ai.TilesPerAP) + steps.waterTiles;
            }

            var team = GetTeamRoot(ai);
            BaseUnit priority = null;
            if (hostiles.Count > 0)
                priority = PickAggroTarget(ai, hostiles, hostiles.Max(h => ai.GetAggro(h)));

            return new AiContext
            {
                Ai = ai,
                Mode = mode,
                Team = team,
                Start = start,
                Hostiles = hostiles,
                Allies = _units.Where(u => u != ai && u.IsAlive && !u.IsFainted && !u.IsRelic && GetTeamRoot(u) == team).ToList(),
                MoveCost = moveCost,
                Priority = priority,
                PrefersRange = ai.Class == HeroClass.Hunter || ai.Class == HeroClass.Sorcerer || ai.Class == HeroClass.Cleric,
                Ward = mode == AiMode.Defend ? AiAllyToProtect(ai, hostiles) : null,
            };
        }

        private static bool AiCanAfford(BaseUnit ai, SpellCard card) =>
            card.Effect.MPCost <= ai.Level && card.Effect.MPCost <= ai.CurrentMP && ai.GetEffectiveAPCost(card.Effect, null) <= ai.CurrentAP;

        private List<AiAction> GatherAiActions(AiContext ctx)
        {
            var actions = new List<AiAction>();
            AddAiAttackActions(ctx, actions);
            float bestAttack = actions.Where(a => a.Kind == AiActionKind.Attack).Select(a => a.Value).DefaultIfEmpty(0f).Max();
            var bestAttackAction = actions.Where(a => a.Kind == AiActionKind.Attack).OrderByDescending(a => a.Value).FirstOrDefault();
            AddAiSupportActions(ctx, actions, bestAttackAction);
            AddAiLeapActions(ctx, actions);
            AddAiItemActions(ctx, actions);

            foreach (var a in actions)
                a.Score = a.Value * AiKindMultiplier(ctx.Mode, a.Kind) / Math.Max(1, a.APCost);
            return actions;
        }

        // ------------------------------------------------------------------ valuing hits

        /// <summary>A target's weight: 1 plus a tenth of the AI's aggro toward it (so aggro decides priority), more if it's channeling.</summary>
        private float AiPriorityWeight(AiContext ctx, BaseUnit u) =>
            1f + Math.Max(0, ctx.Ai.GetAggro(u)) / 10f + (IsChanneling(u) ? 0.5f : 0f);

        private bool AiIsHighPriority(AiContext ctx, BaseUnit u) =>
            u == ctx.Priority || ctx.Ai.GetAggro(u) >= AggroForcedTargetThreshold;

        /// <summary>Damage after `target`'s own mitigation (shields not subtracted), from `distanceTiles` away - average hit count for a multi-hit move.</summary>
        private int AiPreviewDamage(BaseUnit ai, Move move, Weapon weapon, BaseUnit target, int distanceTiles)
        {
            int raw = move.GetDamage(ai, target, weapon);
            float heightMultiplier = move.GetHeightDamageMultiplier(ai, target, distanceTiles);
            if (heightMultiplier != 1f)
                raw = Math.Max(1, (int)Math.Round(raw * heightMultiplier));
            float hits = move.IsMultiHit ? (move.HitCountMin + move.HitCountMax) / 2f : 1f;
            int total = (int)Math.Round(target.PreviewDamageTaken(raw, move.DamageType).FinalDamage * hits);
            if (move.HasSecondaryDamage)
                total += target.PreviewDamageTaken(move.GetSecondaryDamage(ai), move.SecondaryDamageType).FinalDamage;
            return total;
        }

        /// <summary>What landing status `name` on `u` is worth. Stun/sleep/silence on a channeling unit interrupts it - the top priority.</summary>
        private static float AiStatusWorth(string name, BaseUnit u, out bool interrupts, int followUpAttacks = 0)
        {
            bool disables = name.Contains("Stun") || name.Contains("Sleep") || name.Contains("Silenc");
            interrupts = disables && IsChanneling(u);
            float worth =
                name.Contains("Stun") || name.Contains("Sleep") ? 12f
                : name.Contains("Silenc") ? (u.Class != HeroClass.None ? 10f : 1f)
                : name.Contains("Snare") || name.Contains("Root") ? 5f
                : name.Contains("Mark") ? 6f + 2f * Math.Max(0, followUpAttacks) // worth more with hits still to come
                : name.Contains("Poison") || name.Contains("Bleed") || name.Contains("Burn") ? 4f
                : name.Contains("Frost") || name.Contains("Ice") ? 4f
                : name.Contains("Shock") ? 3f
                : 3f;
            return interrupts ? worth + 40f : worth;
        }

        /// <summary>
        /// Value of `move` landing on `hits` (one entry per shot) from `fromTile`: expected damage
        /// on hostiles weighted by priority, a bonus for kills and statuses, a penalty for allies
        /// and neutrals caught in it. Null if it would hit an ally without killing a
        /// high-priority target (the friendly-fire rule).
        /// </summary>
        private float? AiValueOfHits(AiContext ctx, Move move, Weapon weapon, List<BaseUnit> hits, (int col, int row) fromTile, out bool critical)
        {
            critical = false;
            var ai = ctx.Ai;
            float value = 0f;
            bool hitsAlly = false, killsPriority = false;
            var seen = new HashSet<BaseUnit>();

            foreach (var u in hits)
            {
                if (u == ai || !u.IsAlive || u.IsRelic)
                    continue;
                var uHex = HexOf(u);
                int distance = HexDistance(fromTile, uHex);
                double heightDifference = (TileHeight(fromTile) + ai.FlightAltitude) - (TileHeight(uHex) + u.FlightAltitude);
                float hit = move.Unavoidable ? 1f : move.GetHitChance(ai, u, weapon, distance, heightDifference);
                int damage = AiPreviewDamage(ai, move, weapon, u, distance);
                float effectiveHp = u.HP + u.ShieldPoints;
                float dealt = Math.Min(damage, effectiveHp);
                bool kills = damage > 0 && damage >= effectiveHp;

                if (GetTeamRoot(u) == ctx.Team)
                {
                    hitsAlly = true;
                    value -= hit * dealt * 2.5f + (kills ? 60f * hit : 0f);
                    continue;
                }
                if (!IsHostileTo(ai, u))
                {
                    value -= hit * dealt * 0.3f; // don't poke passive wildlife
                    continue;
                }

                float weight = AiPriorityWeight(ctx, u);
                value += hit * dealt * weight;
                if (kills)
                {
                    value += hit * 20f * weight;
                    if (hit >= 0.5f && AiIsHighPriority(ctx, u))
                        killsPriority = true;
                }

                if (seen.Add(u)) // statuses once per unit, not per shot
                {
                    if (move.InflictsStatusEffect != null && !u.StatusEffects.Any(e => e.Name == move.InflictsStatusEffect))
                    {
                        value += hit * move.StatusEffectChance * AiStatusWorth(move.InflictsStatusEffect, u, out bool interrupts, ai.CurrentAP - 1);
                        critical |= interrupts;
                    }
                    if (move.CanInflictKnockdown && !u.IsKnockedDown)
                        value += hit * 0.15f * 6f;
                    if (move.DisarmsOnHit && u.EquippedWeapon != null)
                        value += hit * 7f;
                }
            }

            // Chain Lightning: each extra jump is worth ~60% of a hit; nearby allies could be struck.
            if (move.Chains && hits.Count == 1 && IsHostileTo(ai, hits[0]))
            {
                var primaryHex = HexOf(hits[0]);
                int nearbyHostiles = ctx.Hostiles.Count(h => h != hits[0] && HexDistance(primaryHex, HexOf(h)) <= move.ChainRange);
                int nearbyAllies = ctx.Allies.Count(a => HexDistance(primaryHex, HexOf(a)) <= move.ChainRange);
                value += 0.6f * 0.5f * value * Math.Min(nearbyHostiles, Math.Max(1, move.ChainJumpsMin)) - 3f * nearbyAllies;
            }

            if (hitsAlly && !killsPriority)
                return null;
            return value;
        }

        /// <summary>Standing bonus for `tile`: ranged units like distance and hate being next to hostiles; hurt units avoid threatened tiles.</summary>
        private float AiTileBonus(AiContext ctx, (int col, int row) tile)
        {
            if (ctx.Hostiles.Count == 0)
                return 0f;
            float bonus = 0f;
            if (ctx.PrefersRange)
            {
                int nearest = ctx.Hostiles.Min(h => HexDistance(tile, HexOf(h)));
                bonus += 0.3f * Math.Min(nearest, 5) - 2f * ctx.Hostiles.Count(h => HexDistance(tile, HexOf(h)) <= 1);
            }
            if (ctx.Mode != AiMode.Attack)
                bonus -= 1.5f * AiThreatCount(ctx.Hostiles, tile);
            return bonus;
        }

        /// <summary>Run `evaluate` as if `ai` stood on `tile` (range, hit chance, area shapes all read Position), then put it back.</summary>
        private T AiEvaluateFrom<T>(BaseUnit ai, (int col, int row) tile, Func<T> evaluate)
        {
            var saved = ai.Position;
            ai.Position = _hexGrid.HexToWorld(tile.col, tile.row);
            try { return evaluate(); }
            finally { ai.Position = saved; }
        }

        // ------------------------------------------------------------------ attack actions

        private void AddAiAttackActions(AiContext ctx, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            foreach (var option in GetAiAllAttackOptions(ai))
            {
                var move = option.Move;
                if (move.IsLeap || move.ExecutesBelowHPPercent > 0f)
                    continue; // Leap is movement (AddAiLeapActions); Execute is only for kills (lethal strike)
                if (move.MPCost > ai.CurrentMP)
                    continue;
                if (move.RequiredAmmoType.HasValue && ai.GetAmmo(move.RequiredAmmoType.Value) < 1)
                    continue;
                if (option.Card != null && option.Card.Effect.IsLightBeam)
                {
                    AddAiLightBeamAction(ctx, option, actions);
                    continue;
                }

                if (SpellIsSkillShotMove(move))
                    AddAiSkillShotActions(ctx, option, actions);
                else if (move.HitsCone)
                    AddAiConeActions(ctx, option, actions);
                else if (!move.RequiresTarget)
                    AddAiSelfCenteredActions(ctx, option, actions);
                else
                    AddAiTargetedAttackActions(ctx, option, actions);
            }
        }

        /// <summary>Tiles `ai` can walk to and still afford `actionCost`, cheapest walk first.</summary>
        private IEnumerable<(int col, int row)> AiTilesAffording(AiContext ctx, int actionCost) =>
            ctx.MoveCost.Where(kv => kv.Value + actionCost <= ctx.Ai.CurrentAP).OrderBy(kv => kv.Value).Select(kv => kv.Key);

        private AiAction AiMakeAttackAction(AiContext ctx, AiAttackOption option, (int col, int row) tile, int actionCost, float value, bool critical, string label, Action execute)
        {
            int walk = ctx.MoveCost.TryGetValue(tile, out int w) ? w : 0;
            return new AiAction
            {
                Label = label,
                Kind = AiActionKind.Attack,
                Value = value + AiTileBonus(ctx, tile),
                APCost = walk + actionCost,
                MPCost = option.Move.MPCost,
                Critical = critical,
                MoveTo = tile == ctx.Start ? null : tile,
                Execute = execute,
            };
        }

        /// <summary>Single-target shapes (plain, line, multi-shot, radius around the target, chains): every visible hostile, from every tile it could strike from.</summary>
        private void AddAiTargetedAttackActions(AiContext ctx, AiAttackOption option, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = option.Move;
            foreach (var target in ctx.Hostiles)
            {
                // Divine Rebuke (on request): only at a target more than 10 aggro toward the caster.
                if (move.DamageByTargetAggro != null && target.GetAggro(ai) <= 10)
                    continue;

                var targetHex = HexOf(target);
                int baseCost = move.DiveScaledAPCost
                    ? AttackResolver.GetAttackAPCost(ai, target, move, option.Weapon, _hexGrid, _map) + (option.SwapTo != null ? 1 : 0)
                    : option.BaseAPCost(ai);
                var tiles = move.DiveScaledAPCost ? new[] { ctx.Start } : AiTilesAffording(ctx, baseCost);

                foreach (var tile in tiles)
                {
                    if (ctx.MoveCost[tile] + baseCost > ai.CurrentAP)
                        continue;
                    int distance = HexDistance(tile, targetHex);
                    if (distance == 0)
                        continue;
                    // A ranged unit swings in melee only at what's already in reach - it never walks into melee.
                    if (ctx.PrefersRange && tile != ctx.Start && (distance <= 1 || move.AttackType == AttackType.Melee))
                        continue;
                    var evaluated = AiEvaluateFrom(ai, tile, () =>
                    {
                        if (move.GetTargetingDistance(ai, target, distance) > move.GetEffectiveRange(ai, option.Weapon))
                            return ((float?)null, false);
                        var hits = AttackResolver.PreviewTargets(ai, target, move, option.Weapon, _hexGrid, _map, _units);
                        float? v = AiValueOfHits(ctx, move, option.Weapon, hits, tile, out bool crit);
                        return (v, crit);
                    });
                    if (evaluated.Item1 is not float value || value <= 0f)
                        continue;
                    var chosenTarget = target;
                    actions.Add(AiMakeAttackAction(ctx, option, tile, baseCost, value, evaluated.Item2,
                        $"{move.Name} on {target.Name}", () => AiExecuteAttackOption(ai, option, chosenTarget)));
                }
            }
        }

        /// <summary>Cones: all six directions from every affordable tile near a hostile.</summary>
        private void AddAiConeActions(AiContext ctx, AiAttackOption option, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = option.Move;
            int cost = option.BaseAPCost(ai);
            int range = move.GetEffectiveRange(ai, option.Weapon);
            foreach (var tile in AiTilesAffording(ctx, cost))
            {
                if (!ctx.Hostiles.Any(h => HexDistance(tile, HexOf(h)) <= range))
                    continue;
                foreach (HexDirection direction in Enum.GetValues(typeof(HexDirection)))
                {
                    var dir = direction;
                    var evaluated = AiEvaluateFrom(ai, tile, () =>
                    {
                        var hits = AttackResolver.PreviewTargets(ai, null, move, option.Weapon, _hexGrid, _map, _units, dir);
                        float? v = AiValueOfHits(ctx, move, option.Weapon, hits, tile, out bool crit);
                        return (v, crit);
                    });
                    if (evaluated.Item1 is not float value || value <= 0f)
                        continue;
                    actions.Add(AiMakeAttackAction(ctx, option, tile, cost, value, evaluated.Item2,
                        $"{move.Name} aimed {dir}", () => AiExecuteAttackOption(ai, option, null, dir)));
                }
            }
        }

        /// <summary>Blasts around the caster (Flame Burst, Frost Nova, Sword Spin...): from every affordable tile.</summary>
        private void AddAiSelfCenteredActions(AiContext ctx, AiAttackOption option, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = option.Move;
            int cost = option.BaseAPCost(ai);
            int radius = Math.Max(1, move.HitsRadiusAroundSelf);
            foreach (var tile in AiTilesAffording(ctx, cost))
            {
                if (!ctx.Hostiles.Any(h => HexDistance(tile, HexOf(h)) <= radius))
                    continue;
                var evaluated = AiEvaluateFrom(ai, tile, () =>
                {
                    var hits = AttackResolver.PreviewTargets(ai, null, move, option.Weapon, _hexGrid, _map, _units);
                    float? v = AiValueOfHits(ctx, move, option.Weapon, hits, tile, out bool crit);
                    return (v, crit);
                });
                if (evaluated.Item1 is not float value || value <= 0f)
                    continue;
                actions.Add(AiMakeAttackAction(ctx, option, tile, cost, value, evaluated.Item2,
                    move.Name, () => AiExecuteAttackOption(ai, option, null)));
            }
        }

        /// <summary>
        /// Tile-aimed spells, cast from where the unit stands: dashes that hit on landing
        /// (Teleport Strike, Charge, Whirlwind - also gap closers/openers), and projectiles
        /// (Fireball, Arcane Orb). A channeled projectile is only aimed at a target that won't
        /// get away, or where it would catch a group, and it costs the rest of the turn.
        /// </summary>
        private void AddAiSkillShotActions(AiContext ctx, AiAttackOption option, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = option.Move;
            int cost = option.BaseAPCost(ai);
            if (cost > ai.CurrentAP)
                return;
            int range = move.GetEffectiveRange(ai, null);
            var start = ctx.Start;
            var occupied = _units.Where(u => u.IsAlive).Select(HexOf).ToHashSet();
            var inRange = _hexGrid.GetHexesInRadius(start.col, start.row, range)
                .Where(h => !ArenaWallBetween(start, h))
                .Where(h => h != start && _hexGrid.IsInBounds(h.col, h.row))
                .Where(h => !move.RequiresUnoccupiedTile || (Pathfinder.IsPassable(_hexGrid, _map, h.col, h.row, occupied) && !IsSolidForProjectile(h)))
                .ToList();

            bool dash = move.TeleportsCaster || move.ChargesCaster || move.HitsPathRadius > 0;
            if (dash)
            {
                int nearestBefore = ctx.Hostiles.Count > 0 ? ctx.Hostiles.Min(h => HexDistance(start, HexOf(h))) : 0;
                foreach (var tile in inRange)
                {
                    var landing = tile;
                    var evaluated = AiEvaluateFrom(ai, landing, () =>
                    {
                        var hits = AttackResolver.PreviewTargets(ai, null, move, option.Weapon ?? (move.HitsPathRadius > 0 ? ai.EquippedWeapon : null),
                            _hexGrid, _map, _units, pathStartHex: move.HitsPathRadius > 0 ? start : null);
                        float? v = AiValueOfHits(ctx, move, option.Weapon, hits, landing, out bool crit);
                        return (v, crit);
                    });
                    if (evaluated.Item1 is not float value)
                        continue;
                    // Gap closer when attacking, gap opener when fleeing (on request).
                    int nearestAfter = ctx.Hostiles.Count > 0 ? ctx.Hostiles.Min(h => HexDistance(landing, HexOf(h))) : 0;
                    var kind = AiActionKind.Attack;
                    if (ctx.Mode == AiMode.Flee)
                    {
                        value += 3f * (nearestAfter - nearestBefore);
                        kind = AiActionKind.Escape;
                    }
                    else if (ctx.Priority != null)
                    {
                        value += 1.2f * (HexDistance(start, HexOf(ctx.Priority)) - HexDistance(landing, HexOf(ctx.Priority)));
                    }
                    if (value <= 0f)
                        continue;
                    actions.Add(new AiAction
                    {
                        Label = $"{move.Name} to ({landing.col}, {landing.row})",
                        Kind = kind,
                        Value = value + AiTileBonus(ctx, landing),
                        APCost = cost,
                        MPCost = move.MPCost,
                        Critical = evaluated.Item2 || ctx.Mode == AiMode.Flee,
                        Execute = () => AiCastSkillShot(ai, option, landing),
                    });
                }
                return;
            }

            if (move.Projectile == null)
                return;
            int radius = Math.Max(0, move.Projectile.ExplosionRadius);
            // Channeled: centered on a hostile that won't get away, or one standing in a group.
            // Otherwise any tile in range - so the edge can catch a target just out of reach.
            IEnumerable<(int col, int row)> centers = move.IsChanneled
                ? ctx.Hostiles.Select(HexOf).Where(h => HexDistance(start, h) <= range)
                : inRange;
            foreach (var center in centers)
            {
                var caught = _units.Where(u => u.IsAlive && u != ai && HexDistance(center, HexOf(u)) <= radius).ToList();
                if (move.IsChanneled)
                {
                    var onCenter = ctx.Hostiles.FirstOrDefault(h => HexOf(h) == center);
                    int hostilesCaught = caught.Count(u => ctx.Hostiles.Contains(u));
                    if (!(onCenter != null && IsPinnedDown(onCenter)) && hostilesCaught < 2)
                        continue;
                }
                if (!caught.Any(u => ctx.Hostiles.Contains(u)))
                    continue;
                float? v = AiValueOfHits(ctx, move, null, caught, start, out bool crit);
                if (v is not float value || value <= 0f)
                    continue;
                var aim = center;
                int apCost = move.IsChanneled ? Math.Max(cost, ai.CurrentAP) : cost; // channeling takes the rest of the turn
                actions.Add(new AiAction
                {
                    Label = $"{move.Name} at ({aim.col}, {aim.row}){(move.IsChanneled ? " (channeled)" : "")}",
                    Kind = AiActionKind.Attack,
                    Value = move.IsChanneled ? value * 0.8f : value,
                    APCost = apCost,
                    MPCost = move.MPCost,
                    Critical = crit,
                    Execute = () => AiCastSkillShot(ai, option, aim),
                });
            }
        }

        /// <summary>Dawnfire Smite: a beam on the priority target's tile (in range), worth more on a target that will stay in it.</summary>
        private void AddAiLightBeamAction(AiContext ctx, AiAttackOption option, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = option.Move;
            int cost = option.BaseAPCost(ai);
            if (cost > ai.CurrentAP)
                return;
            int range = move.GetEffectiveRange(ai, null);
            foreach (var target in ctx.Hostiles)
            {
                var tile = HexOf(target);
                if (HexDistance(ctx.Start, tile) > range)
                    continue;
                int strike = target.PreviewDamageTaken(move.GetDamage(ai), move.DamageType).FinalDamage;
                float value = Math.Min(strike, target.HP + target.ShieldPoints) * AiPriorityWeight(ctx, target) * (IsPinnedDown(target) ? 1.5f : 1f);
                var aim = tile;
                actions.Add(new AiAction
                {
                    Label = $"{move.Name} on {target.Name}'s tile",
                    Kind = AiActionKind.Attack,
                    Value = value,
                    APCost = cost,
                    MPCost = move.MPCost,
                    Execute = () => AiActAs(ai, move, option.Card, () => ExecuteLightBeam(aim)),
                });
            }
        }

        // ------------------------------------------------------------------ leap (gap closer / opener)

        private void AddAiLeapActions(AiContext ctx, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            foreach (var (move, weapon) in ai.AvailableMovesWithSource.Where(e => e.Move.IsLeap).ToList())
            {
                int cost = ai.GetEffectiveAPCost(move, weapon);
                if (cost > ai.CurrentAP || move.MPCost > ai.CurrentMP)
                    continue;
                int range = move.GetEffectiveRange(ai, null);
                var start = ctx.Start;
                var occupied = GetDestinationBlockingTiles(ai);
                var tiles = _hexGrid.GetHexesInRadius(start.col, start.row, range)
                    .Where(h => !ArenaWallBetween(start, h))
                    .Where(h => h != start && _hexGrid.IsInBounds(h.col, h.row) && Pathfinder.IsPassable(_hexGrid, _map, h.col, h.row, occupied))
                    .ToList();
                var leapMove = move;

                if (ctx.Mode == AiMode.Flee)
                {
                    int before = ctx.Hostiles.Min(h => HexDistance(start, HexOf(h)));
                    foreach (var tile in tiles)
                    {
                        int gain = ctx.Hostiles.Min(h => HexDistance(tile, HexOf(h))) - before;
                        if (gain < 2)
                            continue;
                        var dest = tile;
                        actions.Add(new AiAction
                        {
                            Label = $"{move.Name} away to ({dest.col}, {dest.row})", Kind = AiActionKind.Escape, Value = 3f * gain,
                            APCost = cost, MPCost = move.MPCost, Critical = true,
                            Execute = () => AiActAs(ai, leapMove, null, () => ExecuteLeapToTile(dest)),
                        });
                    }
                    continue;
                }

                var target = ctx.Priority;
                if (target == null)
                    continue;
                var targetHex = HexOf(target);
                int distance = HexDistance(start, targetHex);
                if (distance <= 1)
                    continue; // already there
                if (distance <= range && _hexGrid.GetNeighbors(targetHex.col, targetHex.row).Any(n => Pathfinder.IsPassable(_hexGrid, _map, n.col, n.row, occupied)))
                {
                    bool pins = target.EffectiveStrength < ai.EffectiveStrength;
                    var victim = target;
                    actions.Add(new AiAction
                    {
                        Label = $"{move.Name} onto {target.Name}{(pins ? " (pin)" : "")}", Kind = AiActionKind.Approach,
                        Value = 4f + (pins ? 8f : 0f) + distance, APCost = cost, MPCost = move.MPCost,
                        Execute = () => AiActAs(ai, leapMove, null, () => ExecuteLeapOntoUnit(victim)),
                    });
                }
                else if (distance > ai.TilesPerAP + 1)
                {
                    var best = tiles.OrderBy(t => HexDistance(t, targetHex)).First();
                    int closed = distance - HexDistance(best, targetHex);
                    if (closed < 2)
                        continue;
                    var dest = best;
                    actions.Add(new AiAction
                    {
                        Label = $"{move.Name} toward {target.Name}", Kind = AiActionKind.Approach, Value = 1.2f * closed,
                        APCost = cost, MPCost = move.MPCost,
                        Execute = () => AiActAs(ai, leapMove, null, () => ExecuteLeapToTile(dest)),
                    });
                }
            }
        }

        // ------------------------------------------------------------------ support, buffs, debuffs

        /// <summary>Is `u` close enough to a hostile to be worth buffing for a fight?</summary>
        private bool AiNearFight(AiContext ctx, BaseUnit u) => ctx.Hostiles.Any(h => HexDistance(HexOf(u), HexOf(h)) <= 6);

        /// <summary>Whoever `enemy` is most aggressive toward among `ai`'s team (null if none).</summary>
        private BaseUnit AiTopAggroTarget(AiContext ctx, BaseUnit enemy)
        {
            BaseUnit top = null;
            int best = 0;
            foreach (var u in ctx.Allies.Append(ctx.Ai))
            {
                int aggro = enemy.GetAggro(u);
                if (aggro > best)
                {
                    best = aggro;
                    top = u;
                }
            }
            return top;
        }

        private List<BaseUnit> AiTeamInRange(AiContext ctx, int range, bool includeSelf = true) =>
            ctx.Allies.Where(u => HexDistance(ctx.Start, HexOf(u)) <= range).Concat(includeSelf ? new[] { ctx.Ai } : Array.Empty<BaseUnit>()).ToList();

        private void AddAiSupportActions(AiContext ctx, List<AiAction> actions, AiAction bestAttack)
        {
            var ai = ctx.Ai;
            var hand = GetAiCastableHand(ai);
            if (hand != null)
            {
                foreach (var card in hand.OfType<SpellCard>().ToList())
                {
                    var move = card.Effect;
                    if (!AiCanAfford(ai, card) || SpellCastsAsAttack(card) || SpellIsSkillShot(card) || move.IsTargetedHeal || move.IsLightBeam)
                        continue;
                    int cost = ai.GetEffectiveAPCost(move, null);
                    int range = move.GetEffectiveRange(ai, null);

                    void Add(string label, AiActionKind kind, float value, Action execute, int mp = -1, bool critical = false)
                    {
                        if (value <= 0f)
                            return;
                        actions.Add(new AiAction { Label = label, Kind = kind, Value = value, APCost = cost, MPCost = mp >= 0 ? mp : move.MPCost, Critical = critical, Execute = execute });
                    }

                    if (move.IsTargetedBuff)
                    {
                        string buffName = move.TargetedBuff(ai).Name;
                        bool protective = card.Name == "Guardian Step";
                        foreach (var t in AiTeamInRange(ctx, range))
                        {
                            if (t.StatusEffects.Any(e => e.Name == buffName))
                                continue;
                            var target = t;
                            float value = protective
                                ? (ctx.Hostiles.Any(h => AiThreatens(h, HexOf(t))) ? 5f + 10f * (1f - HpFraction(t)) : 0f)
                                : (AiNearFight(ctx, t) ? 4f + 0.15f * (t.EffectiveStrength + t.Intelligence) : 0f);
                            Add($"{card.Name} on {t.Name}", protective ? AiActionKind.Defensive : AiActionKind.Support, value,
                                () => AiActAs(ai, move, card, () => ExecuteTargetedBuff(target)));
                        }
                    }
                    else if (move.IsTargetedAPGrant)
                    {
                        foreach (var t in AiTeamInRange(ctx, range))
                        {
                            var target = t;
                            Add($"{card.Name} on {t.Name}", AiActionKind.Support, AiNearFight(ctx, t) ? 5f + 0.1f * (t.EffectiveStrength + t.Intelligence) : 0f,
                                () => AiActAs(ai, move, card, () => ExecuteTargetedAPGrant(target)));
                        }
                    }
                    else if (move.IsAllyShield)
                    {
                        foreach (var t in AiTeamInRange(ctx, range))
                        {
                            if (t.ShieldPoints > 0 || HpFraction(t) > 0.8f || !ctx.Hostiles.Any(h => AiThreatens(h, HexOf(t))))
                                continue;
                            var target = t;
                            Add($"{card.Name} on {t.Name}", AiActionKind.Defensive, 4f + 10f * (1f - HpFraction(t)),
                                () => AiActAs(ai, move, card, () => ExecuteAllyShield(target)));
                        }
                    }
                    else if (move.IsBodyGuard)
                    {
                        if (ai.StatusEffects.Any(e => e.BodyGuardTarget != null) || HpFraction(ai) < 0.5f)
                            continue;
                        foreach (var t in AiTeamInRange(ctx, range, includeSelf: false))
                        {
                            if (t.StatusEffects.Any(e => e.BodyGuardedBy != null && e.BodyGuardedBy.IsAlive) || HpFraction(t) > 0.6f
                                || !ctx.Hostiles.Any(h => AiThreatens(h, HexOf(t))))
                                continue;
                            var target = t;
                            Add($"{card.Name} on {t.Name}", AiActionKind.Defensive, 6f + 10f * (1f - HpFraction(t)) + (t == ctx.Ward ? 5f : 0f),
                                () => AiActAs(ai, move, card, () => ExecuteBodyGuard(target)));
                        }
                    }
                    else if (move.IsEnchantWeapon)
                    {
                        foreach (var t in AiTeamInRange(ctx, range))
                        {
                            var weapon = t.EquippedWeapon;
                            int index = weapon != null ? t.Inventory.ToList().IndexOf(weapon) : -1;
                            if (index < 0 || _aiEnchantedWeapons.Contains(weapon) || !HasPhysicalAttack(weapon) || !AiNearFight(ctx, t))
                                continue;
                            var target = t;
                            Add($"{card.Name} on {t.Name}'s {weapon.Name}", AiActionKind.Support, 5f, () => AiActAs(ai, move, card, () =>
                            {
                                _enchantTargetUnit = target;
                                _enchantWeaponIndex = index;
                                _aiEnchantedWeapons.Add(weapon);
                                ConfirmEnchantWeaponSelection();
                            }));
                        }
                    }
                    else if (move.IsBeastBond)
                    {
                        foreach (var t in ctx.Allies.Where(u => u.Owner == ai && HexDistance(ctx.Start, HexOf(u)) <= range))
                        {
                            if (t.StatusEffects.Any(e => e.Name == move.InflictsStatusEffect) || !AiNearFight(ctx, t))
                                continue;
                            var target = t;
                            Add($"{card.Name} on {t.Name}", AiActionKind.Support, 5f, () => AiActAs(ai, move, card, () => ExecuteBeastBond(target)));
                        }
                    }
                    else if (move.IsCleanse)
                    {
                        foreach (var t in AiTeamInRange(ctx, range))
                        {
                            var options = Afflictions.GetCleansable(t);
                            for (int i = 0; i < options.Count; i++)
                            {
                                int mp = move.MPCost + options[i].Cost;
                                if (mp > ai.CurrentMP)
                                    continue;
                                var target = t;
                                int index = i;
                                Add($"{card.Name} on {t.Name} ({options[i].Name})", AiActionKind.Support, 6f, () => AiActAs(ai, move, card, () =>
                                {
                                    _cleanseTarget = target;
                                    _cleanseOptions = Afflictions.GetCleansable(target);
                                    _cleanseIndex = index;
                                    ConfirmCleanseSelection();
                                }), mp);
                                break; // the first (worst) affliction per unit
                            }
                        }
                    }
                    else if (move.IsAggroReduction)
                    {
                        // Clear Mind (on request): on an enemy that is aggressive toward the caster.
                        foreach (var enemy in ctx.Hostiles.Where(h => HexDistance(ctx.Start, HexOf(h)) <= range))
                        {
                            int aggro = enemy.GetAggro(ai);
                            if (aggro < 5)
                                continue;
                            var target = enemy;
                            Add($"{card.Name} on {enemy.Name} (aggro {aggro})", AiActionKind.Defensive, 0.8f * aggro,
                                () => AiActAs(ai, move, card, () => ExecuteAggroReduction(target)));
                        }
                    }
                    else if (move.IsAggroGeneration)
                    {
                        if (HpFraction(ai) < 0.5f)
                            continue; // a hurt tank doesn't pull more attention
                        foreach (var enemy in ctx.Hostiles.Where(h => HexDistance(ctx.Start, HexOf(h)) <= range))
                        {
                            var victim = AiTopAggroTarget(ctx, enemy);
                            if (victim == null || victim == ai)
                                continue;
                            var target = enemy;
                            Add($"{card.Name} on {enemy.Name} (was after {victim.Name})", AiActionKind.Defensive, 5f + (HpFraction(victim) < 0.5f ? 6f : 0f),
                                () => AiActAs(ai, move, card, () => ExecuteAggroGeneration(target)));
                        }
                    }
                    else if (move.IsAreaAggroGeneration)
                    {
                        if (HpFraction(ai) < 0.5f)
                            continue;
                        int pulled = ctx.Hostiles.Count(h => HexDistance(ctx.Start, HexOf(h)) <= range && AiTopAggroTarget(ctx, h) is BaseUnit v && v != ai);
                        if (pulled >= 2)
                            Add($"{card.Name} ({pulled} enemies)", AiActionKind.Defensive, 4f * pulled, () => AiActAs(ai, move, card, () => CastChallengingRoar(card)));
                    }
                    else if (move.IsShieldWallAura)
                    {
                        if (ai.StatusEffects.Any(e => e.Name == move.Name))
                            continue;
                        int covered = AiTeamInRange(ctx, move.ShieldWallAuraRadius).Count(u => ctx.Hostiles.Any(h => AiThreatens(h, HexOf(u))));
                        if (covered >= 2)
                            Add($"{card.Name} ({covered} allies)", AiActionKind.Defensive, 4f * covered, () => AiActAs(ai, move, card, () => CastShieldWallAura(card)));
                    }
                    else if (move.IsHealAura)
                    {
                        if (ai.StatusEffects.Any(e => e.Name == move.Name))
                            continue;
                        int hurt = AiTeamInRange(ctx, move.HealAuraRadius).Count(u => HpFraction(u) < 0.9f);
                        if (hurt >= 2)
                            Add($"{card.Name} ({hurt} hurt allies)", AiActionKind.Support, 3f * hurt, () => AiActAs(ai, move, card, () => CastHealAura(card)));
                    }
                    else if (move.IsPlaceTrap)
                    {
                        AddAiTrapAction(ctx, card, actions);
                    }
                    else if (move.IsTameBeast)
                    {
                        AddAiTameActions(ctx, card, actions);
                    }
                    else if (move.IsBlink)
                    {
                        AddAiBlinkActions(ctx, card, actions);
                    }
                    else if (move.HitsAllAdjacent && move.TargetsAllies && SpellCaster.CanResolveInstantly(move))
                    {
                        // Rally Cry, Battle Cry, Consecration: worth it with 2+ allies in the area.
                        var allies = GetAlliesInRange(ai, Math.Max(1, range));
                        string status = move.InflictsStatusEffect;
                        int fresh = allies.Concat(move.IncludesCaster ? new[] { ai } : Array.Empty<BaseUnit>())
                            .Count(u => status == null || !u.StatusEffects.Any(e => e.Name == status));
                        if (fresh >= 2)
                            Add($"{card.Name} ({fresh} allies)", AiActionKind.Support, 3f * fresh, () => AiCastInstantWithAllies(ai, card, allies));
                    }
                    else if (IsSelfBuffCard(card) && !AiAlreadyHasBuff(ai, card))
                    {
                        AddAiSelfBuffAction(ctx, card, actions, bestAttack, cost);
                    }
                }

                // Summons: the strongest affordable creature (TryAiSummon tries them strongest first).
                var summons = hand.OfType<SummonCard>().Where(c => c.ManaCost <= ai.CurrentMP && c.ManaCost <= ai.Level).ToList();
                if (summons.Count > 0 && !ai.IsSilenced)
                {
                    actions.Add(new AiAction
                    {
                        Label = "summon", Kind = AiActionKind.Support, Value = 9f, APCost = 1, MPCost = summons.Min(c => c.ManaCost),
                        Execute = () => TryAiSummon(ai),
                    });
                }
            }

            // Abilities: Bulwark (Mireback Slogger) when it has to hold out.
            foreach (var ability in AbilityCatalog.GetAbilitiesFor(ai))
            {
                if (!ability.IsBulwark || ai.GetEffectiveAPCost(ability, null) > ai.CurrentAP || ability.MPCost > ai.CurrentMP)
                    continue;
                bool threatened = AiThreatCount(ctx.Hostiles, ctx.Start) > 0;
                bool adjacent = ctx.Hostiles.Any(h => HexDistance(ctx.Start, HexOf(h)) <= 1);
                float value = ctx.Mode == AiMode.Attack ? (adjacent && ai.CurrentAP <= ability.APCost ? 3f : 0f) : (threatened ? 8f : 0f);
                if (value <= 0f)
                    continue;
                var bulwark = ability;
                actions.Add(new AiAction
                {
                    Label = ability.Name, Kind = AiActionKind.Defensive, Value = value, APCost = ai.GetEffectiveAPCost(ability, null), MPCost = ability.MPCost,
                    Execute = () => AiActAs(ai, bulwark, null, () => ExecuteBulwark(bulwark)),
                });
            }
        }

        /// <summary>
        /// Self-buffs in combat, timed: attack boosters (Rage, Steady Hands, Vital Shot,
        /// Sanctified Prelude...) right before an attack it can still afford; defensive ones
        /// (Brace, Counter Stance, Last Stand, Mana Shield...) when it has to hold out;
        /// Camouflage to escape.
        /// </summary>
        private void AddAiSelfBuffAction(AiContext ctx, SpellCard card, List<AiAction> actions, AiAction bestAttack, int cost)
        {
            var ai = ctx.Ai;
            var m = card.Effect;
            var hand = GetAiCastableHand(ai);
            bool adjacent = ctx.Hostiles.Any(h => HexDistance(ctx.Start, HexOf(h)) <= 1);
            bool threatened = AiThreatCount(ctx.Hostiles, ctx.Start) > 0;
            float value;
            AiActionKind kind;

            bool escape = m.InvisibilityRevealRange > 0;
            bool defensive = m.DefenseBuff > 0 || m.ResistanceBuff > 0 || m.GrantsCounterStance || m.LastStandMaxDefResBonus > 0f
                || m.IsManaShield || m.GrantsMovementImpairmentImmunity;
            bool booster = m.GrantsRageOnHit || m.GrantsGuaranteedNextAttack || m.EmpowersNextMeleeAttack || m.AccuracyBuff > 0 || m.StrengthBuff > 0 || m.IntelligenceBuff > 0;

            if (escape)
            {
                kind = AiActionKind.Escape;
                value = ctx.Mode == AiMode.Flee ? 10f : 0f;
            }
            else if (defensive)
            {
                kind = AiActionKind.Defensive;
                if (m.LastStandMaxDefResBonus > 0f && HpFraction(ai) > 0.5f)
                    value = 0f;
                else if (m.GrantsCounterStance && !adjacent && !threatened)
                    value = 0f;
                else
                    value = ctx.Mode != AiMode.Attack ? 8f : (threatened && ai.CurrentAP <= cost ? 4f : 0f); // in Attack: only as the turn's last action
            }
            else if (booster)
            {
                kind = AiActionKind.Support;
                bool meleeOnly = m.EmpowersNextMeleeAttack;
                value = bestAttack != null && ai.CurrentAP - cost >= bestAttack.APCost && (!meleeOnly || bestAttack.Label != null && AiBestAttackIsMelee(ctx))
                    ? 3f + 0.4f * bestAttack.Value
                    : 0f;
            }
            else
            {
                kind = AiActionKind.Support;
                value = m.GrantedAP > 0 ? 3f : 0f; // Second Wind etc.
            }
            if (value <= 0f)
                return;
            actions.Add(new AiAction
            {
                Label = card.Name, Kind = kind, Value = value, APCost = cost, MPCost = m.MPCost, Critical = escape,
                Execute = () => TryAiCastInstant(ai, card, hand),
            });
        }

        private bool AiBestAttackIsMelee(AiContext ctx) =>
            ctx.Ai.AvailableMovesWithSource.Any(e => e.Move.AttackType == AttackType.Melee && e.Move.RequiresTarget
                && ctx.Hostiles.Any(h => HexDistance(ctx.Start, HexOf(h)) <= ctx.Ai.TilesPerAP * ctx.Ai.CurrentAP + 1));

        /// <summary>Rally Cry / Battle Cry / Consecration: SpellCaster resolves them with the allies in the area.</summary>
        private void AiCastInstantWithAllies(BaseUnit ai, SpellCard card, List<BaseUnit> allies)
        {
            var result = SpellCaster.Cast(card, ai, allies);
            ShowCombatMessage(result.Message);
            if (!result.Success)
                return;
            GameLogger.Log($"[AI] {ai.Name} casts {card.Name} on {allies.Count} allies");
            if (result.ConsumesCard)
                DiscardCard(ai, EnsureHandInitialized(ai), card);
        }

        /// <summary>Blink / Disengage: escape when fleeing; a ranged unit also hops out of melee.</summary>
        private void AddAiBlinkActions(AiContext ctx, SpellCard card, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = card.Effect;
            if (ctx.Hostiles.Count == 0)
                return;
            var start = ctx.Start;
            int before = ctx.Hostiles.Min(h => HexDistance(start, HexOf(h)));
            bool inMelee = before <= 1;
            if (ctx.Mode != AiMode.Flee && !(ctx.PrefersRange && inMelee))
                return;
            var occupied = GetDestinationBlockingTiles(ai);
            var best = _hexGrid.GetHexesInRadius(start.col, start.row, move.Range)
                .Where(h => !ArenaWallBetween(start, h))
                .Where(h => h != start && Pathfinder.IsPassable(_hexGrid, _map, h.col, h.row, occupied))
                .Select(h => (tile: h, gain: ctx.Hostiles.Min(x => HexDistance(h, HexOf(x))) - before, threats: AiThreatCount(ctx.Hostiles, h)))
                .OrderByDescending(x => x.gain - x.threats)
                .FirstOrDefault();
            if (best.gain < 2)
                return;
            var dest = best.tile;
            actions.Add(new AiAction
            {
                Label = $"{card.Name} to ({dest.col}, {dest.row})", Kind = AiActionKind.Escape, Value = 3f * best.gain,
                APCost = ai.GetEffectiveAPCost(move, null), MPCost = move.MPCost, Critical = ctx.Mode == AiMode.Flee,
                Execute = () => AiActAs(ai, move, card, () => ExecuteBlink(dest)),
            });
        }

        /// <summary>Traps go on the tile in range closest to the way the nearest hostile would come.</summary>
        private void AddAiTrapAction(AiContext ctx, SpellCard card, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = card.Effect;
            if (ctx.Hostiles.Count == 0)
                return;
            var nearest = ctx.Hostiles.OrderBy(h => HexDistance(ctx.Start, HexOf(h))).First();
            var nearestHex = HexOf(nearest);
            if (HexDistance(ctx.Start, nearestHex) < 2)
                return; // too late to lay one
            var occupied = GetDestinationBlockingTiles(ai);
            var trapped = _placedTraps.Select(t => t.Tile).ToHashSet();
            var tile = _hexGrid.GetHexesInRadius(ctx.Start.col, ctx.Start.row, move.GetEffectiveRange(ai, null))
                .Where(h => !ArenaWallBetween(ctx.Start, h))
                .Where(h => h != ctx.Start && Pathfinder.IsPassable(_hexGrid, _map, h.col, h.row, occupied) && !trapped.Contains(h))
                .OrderBy(h => HexDistance(h, nearestHex) + HexDistance(h, ctx.Start))
                .ThenBy(h => HexDistance(h, nearestHex))
                .Select(h => ((int col, int row)?)h)
                .FirstOrDefault();
            if (tile == null)
                return;
            var dest = tile.Value;
            actions.Add(new AiAction
            {
                Label = $"{card.Name} at ({dest.col}, {dest.row})", Kind = AiActionKind.Defensive, Value = card.Name.Contains("Explosive") ? 6f : 4f,
                APCost = ai.GetEffectiveAPCost(move, null), MPCost = move.MPCost,
                Execute = () => AiActAs(ai, move, card, () => ExecutePlaceTrap(dest)),
            });
        }

        private void AddAiTameActions(AiContext ctx, SpellCard card, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = card.Effect;
            int range = move.GetEffectiveRange(ai, null);
            var team = GetTeamRoot(ai);
            var visible = GetVisibleTilesForTeam(team);
            foreach (var beast in _units.Where(u => u.IsAlive && u.IsTameable && u.Level <= ai.Level && HexDistance(ctx.Start, HexOf(u)) <= range
                && visible.Contains(HexOf(u)) && !IsHiddenFromTeam(u, team)))
            {
                var target = beast;
                actions.Add(new AiAction
                {
                    Label = $"{card.Name} on {beast.Name}", Kind = AiActionKind.Utility, Value = 7f * move.BaseAccuracy,
                    APCost = ai.GetEffectiveAPCost(move, null), MPCost = move.MPCost,
                    Execute = () => AiActAs(ai, move, card, () => ExecuteTameBeast(target)),
                });
            }
        }

        /// <summary>Hallowed Ward (on request: to reveal an area): the spot in range hiding the most tiles from the team's sight.</summary>
        private void AddAiRevealAction(AiContext ctx, SpellCard card, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            var move = card.Effect;
            var visible = GetVisibleTilesForTeam(ctx.Team);
            int radius = move.RevealRadius;
            (int col, int row)? bestCenter = null;
            int bestHidden = 0;
            foreach (var center in _hexGrid.GetHexesInRadius(ctx.Start.col, ctx.Start.row, move.GetEffectiveRange(ai, null)))
            {
                if (!_hexGrid.IsInBounds(center.col, center.row) || visible.Contains(center) || ArenaWallBetween(ctx.Start, center))
                    continue;
                int hidden = _hexGrid.GetHexesInRadius(center.col, center.row, radius).Count(h => _hexGrid.IsInBounds(h.col, h.row) && !visible.Contains(h));
                if (hidden > bestHidden)
                {
                    bestHidden = hidden;
                    bestCenter = center;
                }
            }
            if (bestCenter == null || bestHidden < 10)
                return;
            var dest = bestCenter.Value;
            actions.Add(new AiAction
            {
                Label = $"{card.Name} at ({dest.col}, {dest.row}) ({bestHidden} hidden tiles)", Kind = AiActionKind.Utility, Value = bestHidden / 4f,
                APCost = ai.GetEffectiveAPCost(move, null), MPCost = move.MPCost,
                Execute = () => AiActAs(ai, move, card, () => ExecuteReveal(dest)),
            });
        }

        /// <summary>A healing potion when hurt and in trouble (Defend/Flee weigh it up).</summary>
        private void AddAiItemActions(AiContext ctx, List<AiAction> actions)
        {
            var ai = ctx.Ai;
            if (HpFraction(ai) > 0.5f || ai.CurrentAP < 1 || !ai.Consumables.Any(c => c.HealHP > 0))
                return;
            actions.Add(new AiAction
            {
                Label = "healing potion", Kind = AiActionKind.Defensive, Value = 10f, APCost = 1, Critical = true,
                Execute = () => TryAiUtility(ai),
            });
        }

        // ------------------------------------------------------------------ repositioning

        /// <summary>Attack, nothing in reach: melee walks at the priority target; ranged units stop at their reach instead of walking into melee.</summary>
        private void AiApproach(AiContext ctx)
        {
            var ai = ctx.Ai;
            var target = ctx.Priority;
            if (target == null)
                return;
            if (!ctx.PrefersRange)
            {
                GameLogger.Log($"[AI] {ai.Name} moves toward {target.Name}");
                MoveAiUnitToward(ai, target);
                return;
            }
            // Stop at its reach - never closer than 3 tiles, even when only a melee weapon is left.
            int reach = Math.Max(3, GetAiAllAttackOptions(ai).Where(o => o.Move.RequiresTarget).Select(o => o.Move.GetEffectiveRange(ai, o.Weapon)).DefaultIfEmpty(1).Max());
            var targetHex = HexOf(target);
            var tile = ctx.MoveCost.Keys
                .OrderBy(t => Math.Abs(HexDistance(t, targetHex) - reach))
                .ThenByDescending(t => AiTileBonus(ctx, t))
                .ThenBy(t => ctx.MoveCost[t])
                .First();
            if (tile == ctx.Start)
                return;
            GameLogger.Log($"[AI] {ai.Name} closes to range {reach} of {target.Name} at ({tile.col}, {tile.row})");
            MoveUnitTowards(ai, tile);
        }

        /// <summary>Flee: the reachable tile farthest from every threat, out of their reach if possible, near allies - null if nowhere is safer than here.</summary>
        private (int col, int row)? AiRetreatTile(AiContext ctx)
        {
            if (ctx.Hostiles.Count == 0 || !CanAiMove(ctx.Ai))
                return null;
            float Safety((int col, int row) t) =>
                3f * ctx.Hostiles.Min(h => HexDistance(t, HexOf(h))) - 4f * AiThreatCount(ctx.Hostiles, t)
                + (ctx.Allies.Any(a => HexDistance(t, HexOf(a)) <= 2) ? 2f : 0f);
            var best = ctx.MoveCost.Keys.OrderByDescending(Safety).ThenBy(t => ctx.MoveCost[t]).First();
            if (best == ctx.Start || Safety(best) <= Safety(ctx.Start))
                return null;
            return best;
        }

        private void AiRetreat(AiContext ctx)
        {
            if (AiRetreatTile(ctx) is (int col, int row) best)
            {
                GameLogger.Log($"[AI] {ctx.Ai.Name} retreats to ({best.col}, {best.row})");
                MoveUnitTowards(ctx.Ai, best);
            }
        }

        /// <summary>Defend: stand between the ward and its nearest threat; defending itself, take the least-threatened tile near allies, on high ground.</summary>
        private void AiTakeDefensivePosition(AiContext ctx)
        {
            var ai = ctx.Ai;
            (int col, int row) best;
            if (ctx.Ward != null)
            {
                var wardHex = HexOf(ctx.Ward);
                var threat = ctx.Hostiles.OrderBy(h => HexDistance(wardHex, HexOf(h))).First();
                var threatHex = HexOf(threat);
                var candidates = ctx.MoveCost.Keys.Where(t => HexDistance(t, wardHex) == 1).ToList();
                if (candidates.Count == 0 || HexDistance(ctx.Start, wardHex) == 1)
                    return;
                // Leave AP for a Bodyguard/Taunt from there if it can.
                best = candidates.OrderByDescending(t => ctx.MoveCost[t] < ai.CurrentAP)
                    .ThenBy(t => HexDistance(t, threatHex)).ThenBy(t => ctx.MoveCost[t]).First();
                GameLogger.Log($"[AI] {ai.Name} steps in front of {ctx.Ward.Name}");
            }
            else
            {
                float Cover((int col, int row) t) =>
                    -3f * AiThreatCount(ctx.Hostiles, t) + ctx.Allies.Count(a => HexDistance(t, HexOf(a)) <= 1) + (float)TileHeight(t) * 0.5f;
                best = ctx.MoveCost.Keys.OrderByDescending(Cover).First();
                if (Cover(best) <= Cover(ctx.Start))
                    return;
                GameLogger.Log($"[AI] {ai.Name} falls back to a defensive position ({best.col}, {best.row})");
            }
            MoveUnitTowards(ai, best);
        }

        // ------------------------------------------------------------------ acting through the player's spell code

        /// <summary>
        /// Run one of the player's Execute* spell methods for `ai`. They all act on _playerUnit /
        /// _pendingMove / _pendingSpellCard and end by reopening the turn menu, so this points
        /// those at the AI for the one call, then puts everything back. Keeps the AI on exactly
        /// the same rules as a human casting the same spell.
        /// </summary>
        private void AiActAs(BaseUnit ai, Move move, SpellCard card, Action execute)
        {
            var savedPlayer = _playerUnit;
            var savedHand = _availableHandCards;
            int savedHandIndex = _handCardIndex;
            var savedHighlight = _highlightedHandCardIndex;
            bool savedTurnMenu = _turnMenuActive, savedCardMenu = _cardMenuActive;

            _playerUnit = ai;
            _pendingMove = move;
            _pendingSpellCard = card;
            try
            {
                if (move != null)
                    GameLogger.Log($"[AI] {ai.Name} casts {move.Name}");
                execute();
            }
            finally
            {
                _playerUnit = savedPlayer;
                _pendingMove = null;
                _pendingSpellCard = null;
                _availableHandCards = savedHand;
                _handCardIndex = savedHandIndex;
                _highlightedHandCardIndex = savedHighlight;
                _turnMenuActive = savedTurnMenu;
                _cardMenuActive = savedCardMenu;
                _allyTargetModeActive = false;
                _teleportModeActive = false;
                _skillShotModeActive = false;
                _leapModeActive = false;
                _trapPlacementModeActive = false;
                _tameBeastModeActive = false;
                _revealModeActive = false;
                _cleanseModeActive = false;
                _enchantModeActive = false;
            }
        }

        /// <summary>A tile-aimed spell for the AI: dashes through the player's Execute* methods; projectiles and channels directly (the player's version ends the turn through the menu).</summary>
        private void AiCastSkillShot(BaseUnit ai, AiAttackOption option, (int col, int row) tile)
        {
            var move = option.Move;
            var card = option.Card;
            if (move.TeleportsCaster)
            {
                AiActAs(ai, move, card, () => ExecuteTeleportStrike(tile));
                return;
            }
            if (move.HitsPathRadius > 0)
            {
                AiActAs(ai, move, card, () => ExecuteWhirlwind(tile));
                return;
            }
            if (move.ChargesCaster)
            {
                AiActAs(ai, move, card, () => ExecuteCharge(tile));
                return;
            }

            ai.SpendAP(ai.GetEffectiveAPCost(move, null));
            ai.CurrentMP = Math.Max(0, ai.CurrentMP - move.MPCost);
            if (card != null)
                DiscardCard(ai, EnsureHandInitialized(ai), card);
            GameLogger.Log($"[AI] {ai.Name} casts {move.Name} at ({tile.col}, {tile.row})");

            if (!move.IsChanneled)
            {
                LaunchProjectile(ai, move, tile);
                return;
            }

            _channels.Add(new ChannelState { Caster = ai, Move = move, TargetTile = tile });
            ai.ApplyStatusEffect(new StatusEffect
            {
                Name = ChannelingStatusName,
                Type = StatusEffectType.Neutral,
                TurnsRemaining = -1,
                Source = ai,
            });
            ShowCombatMessage($"{ai.Name} begins channeling {move.Name}! It goes off after {move.ChannelOtherUnitTurns} other turns, or at the start of their next turn.");
            ai.CurrentAP = 0; // channeling takes the rest of the turn
        }
    }
}
