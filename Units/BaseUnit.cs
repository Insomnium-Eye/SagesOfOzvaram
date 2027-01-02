using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Maps;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SagesOfOzvaram.Units
{
    /// <summary>
    /// Base class for all game units (heroes, NPCs, enemies, etc).
    /// </summary>
    public abstract class BaseUnit
    {
        public string Name { get; set; }

        /// <summary>No real XP curve/stat-growth table exists yet (GDD §4.2's Journeyman/Expert/Master/Transcendent tiers are still unimplemented) - defaults to 1 as a display placeholder, except the 4 Apprentice hero classes, which start at 5 (see each class's own constructor) so a fresh summoner can already afford a few low-cost cards (see SpellCard/SummonCard cost-vs-Level gating below) without having to grind first. Also gates which Wild creatures are tameable (Tame Beast requires Level &lt;= the caster's own) and, now, which spell/summon cards a caster can afford to cast at all - see LevelUp.</summary>
        public int Level { get; set; } = 1;

        // ------------------------------------------------------------------ Leveling (EXP)
        //
        // On request: slaying an enemy grants the slayer (a summon's Owner) that unit's ExpReward;
        // enough EXP levels it up. Every level raises every stat by LevelStatGrowth; a unit's
        // SpecialStat (heroes: Sorcerer INT, Cleric RES, Hunter STR, Warrior DEF) gets
        // SpecialStatExtraGrowth more, and every 10th level SpecialStatMilestoneBonus more on top.
        // AP never grows - it stays where the unit's rank put it (5 for a Normal hero).

        /// <summary>Every stat's gain per level.</summary>
        public const int LevelStatGrowth = 1;
        /// <summary>Extra gain per level for the unit's SpecialStat (on top of LevelStatGrowth).</summary>
        public const int SpecialStatExtraGrowth = 1;
        /// <summary>Extra SpecialStat gain on every 10th level (10, 20, 30...).</summary>
        public const int SpecialStatMilestoneBonus = 3;

        /// <summary>EXP earned toward the next level.</summary>
        public int Experience { get; set; }

        /// <summary>EXP needed to go from this level to the next.</summary>
        public int ExpToNextLevel => 30 + 10 * Level;

        /// <summary>EXP this unit is worth to whoever slays it - heroes by level, everything else by rank (plus a little per level). Override per unit to specify.</summary>
        public virtual int ExpReward => Class != HeroClass.None
            ? 40 + 5 * Level
            : Rank switch
            {
                UnitRank.Weak => 10,
                UnitRank.Normal => 20,
                UnitRank.Elite => 40,
                UnitRank.Hero => 60,
                UnitRank.Boss => 150,
                UnitRank.Legendary => 300,
                _ => 500,
            } + 2 * (Level - 1);

        /// <summary>The stat that grows faster on level-up. Heroes by class; other units have none (every stat +1) unless they override it.</summary>
        public virtual LevelStat SpecialStat => Class switch
        {
            HeroClass.Sorcerer => LevelStat.Intelligence,
            HeroClass.Cleric => LevelStat.Resistance,
            HeroClass.Hunter => LevelStat.Strength,
            HeroClass.Warrior => LevelStat.Defense,
            _ => LevelStat.None,
        };

        /// <summary>Who landed the killing blow (set by TakeDamage, cleared if the unit is brought back). Game1 uses it for the weapon drop roll.</summary>
        public BaseUnit SlainBy { get; set; }
        /// <summary>EXP the slayer got for this unit, and how many levels that gave it (for the combat log).</summary>
        public int ExpAwarded { get; set; }
        public int LevelsGrantedOnKill { get; set; }
        /// <summary>Game1 already rolled this death's weapon drop.</summary>
        public bool WeaponDropRolled { get; set; }

        /// <summary>How much `stat` rises on reaching `level`.</summary>
        public int LevelGrowthFor(LevelStat stat, int level)
        {
            int amount = LevelStatGrowth;
            if (stat != LevelStat.None && stat == SpecialStat)
                amount += SpecialStatExtraGrowth + (level % 10 == 0 ? SpecialStatMilestoneBonus : 0);
            return amount;
        }

        private void ApplyLevelGrowth(int level, int sign)
        {
            Strength += sign * LevelGrowthFor(LevelStat.Strength, level);
            Accuracy += sign * LevelGrowthFor(LevelStat.Accuracy, level);
            Evasion += sign * LevelGrowthFor(LevelStat.Evasion, level);
            Intelligence += sign * LevelGrowthFor(LevelStat.Intelligence, level);
            Defense += sign * LevelGrowthFor(LevelStat.Defense, level);
            Resistance += sign * LevelGrowthFor(LevelStat.Resistance, level);
            Speed += sign * LevelGrowthFor(LevelStat.Speed, level);
            int hp = LevelGrowthFor(LevelStat.HP, level);
            MaxHP += sign * hp;
            HP = sign > 0 ? HP + hp : Math.Min(Math.Max(1, HP - hp), MaxHP);
            int mp = LevelGrowthFor(LevelStat.MP, level);
            MaxMP += sign * mp;
            CurrentMP = Math.Clamp(CurrentMP + sign * mp, 0, MaxMP);
        }

        public void LevelUp()
        {
            Level++;
            ApplyLevelGrowth(Level, +1);
        }

        /// <summary>Undo one LevelUp exactly, never below Level 1. Dev tooling (the "level" console command).</summary>
        public void LevelDown()
        {
            if (Level <= 1)
                return;
            ApplyLevelGrowth(Level, -1);
            Level--;
        }

        /// <summary>Level up/down one step at a time to `level` (min 1), so stats match a unit that leveled naturally.</summary>
        public void SetLevel(int level)
        {
            level = Math.Max(1, level);
            while (Level < level)
                LevelUp();
            while (Level > level)
                LevelDown();
        }

        /// <summary>Add EXP and level up as many times as it covers. Returns the levels gained.</summary>
        public int GainExperience(int amount)
        {
            Experience += Math.Max(0, amount);
            int gained = 0;
            while (Experience >= ExpToNextLevel)
            {
                Experience -= ExpToNextLevel;
                LevelUp();
                gained++;
            }
            return gained;
        }

        /// <summary>`slayer` (or its Owner, for a summon) killed this unit: credit the EXP once. No EXP for killing an ally.</summary>
        public void CreditKill(BaseUnit slayer)
        {
            if (slayer == null || IsAlive || SlainBy != null)
                return;
            var credited = slayer.Owner ?? slayer;
            if (credited == this || credited.TeamRoot == TeamRoot)
                return;
            SlainBy = credited;
            ExpAwarded = ExpReward;
            LevelsGrantedOnKill = credited.GainExperience(ExpAwarded);
        }

        public int HP { get; set; }
        public int MaxHP { get; set; }

        /// <summary>MaxHP including every active StatusEffect's own MaxHPBonus (e.g. Syphon's +6 self-buff) - every HP-pool-sensitive calculation (Heal's clamp, Faint's threshold, Bleed/DamagePercentMaxHPPerTick's %, the HP bar) reads this, not raw MaxHP, so a temporary MaxHP buff is felt everywhere consistently rather than only in some of them.</summary>
        public int EffectiveMaxHP => MaxHP + StatusEffects.Sum(e => e.MaxHPBonus);

        public int Speed { get; set; }  // Determines turn order

        /// <summary>% Speed lost to a Slowed effect (e.g. Frost Blast), 0-1. Only meaningful while SpeedReductionTurnsRemaining > 0.</summary>
        public float SpeedReductionPercent { get; private set; }

        /// <summary>How many of this unit's own upcoming turns the Slowed effect still applies for - ticks down once per turn regardless of anything else, same pattern as StunBreakCooldownRemaining.</summary>
        public int SpeedReductionTurnsRemaining { get; private set; }

        /// <summary>Sum of every active StatusEffect's own SpeedBonus (e.g. Beast Bond: +4) - same "sum across active effects" pattern StatusStrengthBonus/etc. already use.</summary>
        private int StatusSpeedBonus => StatusEffects.Sum(e => e.SpeedBonus);

        /// <summary>Speed plus any active buff, after any active Slowed reduction - this is what actually drives turn order and TilesPerAP.</summary>
        public int EffectiveSpeed
        {
            get
            {
                float speed = Speed + StatusSpeedBonus;
                if (SpeedReductionTurnsRemaining > 0)
                    speed *= 1f - SpeedReductionPercent;
                // Status-based % reductions (e.g. Frostbite -10%) - strongest wins, same rule as
                // AccuracyReductionPercent/EvasionReductionPercent.
                float statusReduction = StatusEffects.Count > 0 ? StatusEffects.Max(e => e.SpeedReductionPercent) : 0f;
                if (statusReduction > 0f)
                    speed *= 1f - statusReduction;
                return (int)Math.Round(speed);
            }
        }

        /// <summary>Apply a Slowed effect: takes the stronger of any existing reduction% and the longer of any existing duration, rather than either shortening or weakening one already active. Iron Will, on request: a no-op entirely while IsImmuneToMovementImpairment - Slowed is applied here directly rather than through ApplyStatusEffect, so that check alone wouldn't catch it.</summary>
        public void ApplySpeedReduction(float percent, int turns)
        {
            if (IsImmuneToMovementImpairment)
                return;
            SpeedReductionPercent = Math.Max(SpeedReductionPercent, percent);
            SpeedReductionTurnsRemaining = Math.Max(SpeedReductionTurnsRemaining, turns);
        }

        /// <summary>Remove Slowed outright (e.g. cleansed - see Combat.Afflictions).</summary>
        public void ClearSpeedReduction()
        {
            SpeedReductionPercent = 0f;
            SpeedReductionTurnsRemaining = 0;
        }

        public void TickSpeedReduction()
        {
            SpeedReductionTurnsRemaining = Math.Max(0, SpeedReductionTurnsRemaining - 1);
            if (SpeedReductionTurnsRemaining == 0)
                SpeedReductionPercent = 0f;
        }

        /// <summary>Tiles this unit can move per AP spent: 1 by default, +1 for every 15 (effective) Speed.</summary>
        private int OwnTilesPerAP => 1 + EffectiveSpeed / 15;

        /// <summary>
        /// Body Guard, on request ("their speed stat stays intact, HOWEVER... they can only
        /// move the amount of tiles the caster can move - a slight nerf... so the caster can't
        /// move more tiles than they usually can by 'bussing' on the guarded unit"): a guarded
        /// unit's own Speed/EffectiveSpeed/turn order are all untouched - only how far it can
        /// actually walk per AP is capped to whichever is lower, its own or its guard's, since
        /// the guard's own free instant-follow (see Game1.OnUnitEnteredTile) would otherwise let
        /// a slow guard get hauled around at a fast ward's own movement budget for free.
        /// Deliberately reads the guard's OwnTilesPerAP, not its own TilesPerAP (which could
        /// recurse back through this same cap), so even a pathological guard-of-a-guard-of-a-
        /// guard cycle can never stack overflow - each ward is capped by its immediate guard's
        /// own innate movement only, not any further chain beyond that.
        /// </summary>
        public int TilesPerAP
        {
            get
            {
                var guardEffect = StatusEffects.FirstOrDefault(e => e.BodyGuardedBy != null && e.BodyGuardedBy.IsAlive);
                return guardEffect != null ? Math.Min(OwnTilesPerAP, guardEffect.BodyGuardedBy.OwnTilesPerAP) : OwnTilesPerAP;
            }
        }

        /// <summary>Current world position - jumps instantly when set directly. To animate a walk across several tiles instead, use SetMovementPath.</summary>
        public Vector2 Position { get; set; }

        private readonly Queue<Vector2> _movementWaypoints = new Queue<Vector2>();
        private Vector2 _currentWaypointStart;
        private float _currentWaypointElapsed;
        private const float SecondsPerTileMove = 0.2f;

        /// <summary>True while this unit is mid-walk (Position is animating toward SetMovementPath's waypoints).</summary>
        public bool IsMoving => _movementWaypoints.Count > 0;

        /// <summary>
        /// Walk toward each of `waypoints` (one world position per tile) in order, animating
        /// Position smoothly instead of jumping - call UpdateMovementAnimation every frame to
        /// advance it. Replaces any walk already in progress.
        /// </summary>
        public void SetMovementPath(IEnumerable<Vector2> waypoints)
        {
            _movementWaypoints.Clear();
            foreach (var waypoint in waypoints)
                _movementWaypoints.Enqueue(waypoint);

            _currentWaypointStart = Position;
            _currentWaypointElapsed = 0f;
        }

        /// <summary>Advance the current walk animation, if any (no-op otherwise). Call once per frame for every unit.</summary>
        public void UpdateMovementAnimation(float deltaTime)
        {
            if (_movementWaypoints.Count == 0)
                return;

            _currentWaypointElapsed += deltaTime;
            float t = Math.Clamp(_currentWaypointElapsed / SecondsPerTileMove, 0f, 1f);
            Vector2 target = _movementWaypoints.Peek();
            Position = Vector2.Lerp(_currentWaypointStart, target, t);

            if (t >= 1f)
            {
                Position = target;
                _movementWaypoints.Dequeue();
                _currentWaypointStart = Position;
                _currentWaypointElapsed = 0f;
            }
        }

        // ---------------------------------------------------------------- Knockback toss

        /// <summary>
        /// Purely visual flight after a knockback (see Game1.StartKnockbackTosses): Position has
        /// already snapped to the landing tile for game logic; while a toss plays, DrawPosition
        /// follows Points in hopping arcs (one per leg - each bounce starts a new arc) and
        /// DrawRotation spins it Spins full turns (0 = no spin), ending upright.
        /// </summary>
        private sealed class TossState
        {
            public List<Vector2> Points;
            public float[] LegDurations;
            public float[] LegArcHeights;
            public float Delay;
            public float Elapsed;
            public float Spins;
            public float TotalDuration;
        }

        private TossState _toss;

        /// <summary>True while a knockback toss is still playing (including its start delay).</summary>
        public bool IsBeingTossed => _toss != null;

        public void StartToss(List<Vector2> points, float[] legDurations, float[] legArcHeights, float delay, float spins)
        {
            if (points == null || points.Count < 2)
                return;
            _toss = new TossState
            {
                Points = points, LegDurations = legDurations, LegArcHeights = legArcHeights,
                Delay = delay, Spins = spins, TotalDuration = legDurations.Sum(),
            };
        }

        public void UpdateToss(float deltaTime)
        {
            if (_toss == null)
                return;
            _toss.Elapsed += deltaTime;
            if (_toss.Elapsed >= _toss.Delay + _toss.TotalDuration)
                _toss = null;
        }

        /// <summary>Flight levels (reworked on request): screen pixels a flying unit's sprite lifts at High / Sky - fixed per level rather than per height unit, since Sky's 10 units would otherwise throw the sprite far off its tile.</summary>
        public const float FlightLiftPixelsHigh = 36f;
        public const float FlightLiftPixelsSky = 80f;

        private float FlightLiftPixels => FlightLevel switch
        {
            FlightLevel.Sky => FlightLiftPixelsSky,
            FlightLevel.High => FlightLiftPixelsHigh,
            _ => 0f,
        };

        /// <summary>Where to draw this unit right now: its Position (lifted by FlightAltitude, if any - see Game1's matching ground shadow), or a point along a knockback toss (also lifted, on top of the toss's own arc).</summary>
        public Vector2 DrawPosition
        {
            get
            {
                var altitudeLift = new Vector2(0f, FlightLiftPixels);
                if (_toss == null)
                    return Position - altitudeLift;
                float t = _toss.Elapsed - _toss.Delay;
                if (t <= 0f)
                    return _toss.Points[0] - altitudeLift;
                for (int i = 0; i < _toss.LegDurations.Length; i++)
                {
                    float d = _toss.LegDurations[i];
                    if (t <= d || i == _toss.LegDurations.Length - 1)
                    {
                        float u = d > 0f ? Math.Clamp(t / d, 0f, 1f) : 1f;
                        var ground = Vector2.Lerp(_toss.Points[i], _toss.Points[i + 1], u);
                        float height = 4f * _toss.LegArcHeights[i] * u * (1f - u); // parabola, peak mid-leg
                        return ground - new Vector2(0f, height) - altitudeLift;
                    }
                    t -= d;
                }
                return Position - altitudeLift;
            }
        }

        /// <summary>Sprite rotation (radians) while spinning through a Major/Severe toss; 0 otherwise.</summary>
        public float DrawRotation
        {
            get
            {
                if (_toss == null || _toss.Spins <= 0f || _toss.TotalDuration <= 0f)
                    return 0f;
                float p = Math.Clamp((_toss.Elapsed - _toss.Delay) / _toss.TotalDuration, 0f, 1f);
                float eased = 1f - (1f - p) * (1f - p); // fast off the blast, slowing as it lands
                float sign = _toss.Points[^1].X < _toss.Points[0].X ? -1f : 1f;
                return sign * eased * _toss.Spins * MathHelper.TwoPi;
            }
        }

        public float Scale { get; set; } = 1.0f;  // Per-unit scale multiplier

        /// <summary>
        /// Which of the 6 hex directions this unit is facing. Used for facing-dependent
        /// effects like Stab's guaranteed backstab crit (see HexGrid.GetDirectionToNeighbor).
        /// Defaults to East; nothing rotates a unit to face its movement yet.
        /// </summary>
        public HexDirection Facing { get; set; } = HexDirection.East;

        /// <summary>
        /// Every status effect currently active on this unit (Buffs and Afflictions alike - see
        /// StatusEffectType) - temporary stat buffs (Brace, Rally Cry, Steady Hands), Deep Sleep,
        /// Meditate, and Stun all live here as data rather than as separate ad hoc fields/flags.
        /// See ApplyStatusEffect/RemoveStatusEffect/GetRestrictingEffect/TryEndRestrictingEffect,
        /// and Combat.SpellCaster for how most of these actually get created.
        /// </summary>
        public List<StatusEffect> StatusEffects { get; } = new List<StatusEffect>();

        public IEnumerable<StatusEffect> Buffs => StatusEffects.Where(e => e.Type == StatusEffectType.Buff);
        public IEnumerable<StatusEffect> Afflictions => StatusEffects.Where(e => e.Type == StatusEffectType.Affliction);

        /// <summary>Apply (or refresh) a status effect - an existing one with the same Name is replaced outright, never stacked as a second copy.</summary>
        public void ApplyStatusEffect(StatusEffect effect)
        {
            // Something active (e.g. Wet) forbids this family outright (e.g. Burning).
            if (IsFamilyBlocked(effect.EffectiveFamily))
                return;

            // Iron Will, on request ("immune to STUN, ROOT, SLEEP, SLOW, or any other movement
            // limiting effect"): PreventsMovement/RestrictsActions are already the two generic
            // flags Stunned/Snared/Weak Root (and every other Root tier)/Deep Sleep all set, and
            // SpeedReductionPercent is the one Frostbite's own speed hit sets directly on its own
            // StatusEffect - covering all three catches every movement-limiting effect that
            // flows through here without needing to name each one. Slowed (ApplySpeedReduction)
            // and Knockdown (ApplyKnockdown) bypass this method entirely - see their own matching
            // checks below.
            if (IsImmuneToMovementImpairment && (effect.PreventsMovement || effect.RestrictsActions || effect.SpeedReductionPercent > 0f))
                return;

            if (effect.RemovesFamiliesOnApply != null)
                StatusEffects.RemoveAll(e => effect.RemovesFamiliesOnApply.Contains(e.EffectiveFamily));

            StatusEffects.RemoveAll(e => e.Name == effect.Name || e.EffectiveFamily == effect.EffectiveFamily);
            StatusEffects.Add(effect);

            // Height & Flight, on request: "any flying unit that gets Stunned, slept or knocked
            // down should be forced to DESCEND to the ground, taking fall damage, and being
            // grounded until it ascends again." Named rather than keyed off RestrictsActions in
            // general, since Meditating also sets that flag but is self-induced, not one of the
            // three named triggers - see ApplyKnockdown for the Knocked Down leg of this rule.
            if (effect.Name == "Stunned" || effect.Name == "Deep Sleep")
            {
                ForceDescendForIncapacitation();
                ForceDropGrabbedTarget();
            }
        }

        /// <summary>True if an active effect's BlocksFamilies includes `family` (e.g. Wet blocks "Burning") - ApplyStatusEffect refuses such an effect.</summary>
        public bool IsFamilyBlocked(string family) =>
            StatusEffects.Any(e => e.BlocksFamilies != null && e.BlocksFamilies.Contains(family));

        /// <summary>Iron Will, on request: true while any active effect (its own buff) has GrantsMovementImpairmentImmunity set - see ApplyStatusEffect/ApplySpeedReduction/ApplyKnockdown, the three places a movement-limiting effect can actually land.</summary>
        public bool IsImmuneToMovementImpairment => StatusEffects.Any(e => e.GrantsMovementImpairmentImmunity);

        /// <summary>The active effect (if any) of the given family, whatever tier it's currently at (e.g. "Burning" finds "Weak Burning" or "Major Burning") - see StatusEffect.Family.</summary>
        public StatusEffect GetStatusEffectByFamily(string family) => StatusEffects.FirstOrDefault(e => e.EffectiveFamily == family);

        /// <summary>True if this unit has Burning at any tier.</summary>
        public bool IsBurning => GetStatusEffectByFamily(StatusEffect.BurningFamily) != null;

        public bool HasStatusEffect(string name) => StatusEffects.Any(e => e.Name == name);
        public void RemoveStatusEffect(string name) => StatusEffects.RemoveAll(e => e.Name == name);
        public int GetStatusEffectTurnsRemaining(string name) => StatusEffects.FirstOrDefault(e => e.Name == name)?.TurnsRemaining ?? 0;

        /// <summary>The active effect (if any) currently restricting this unit's turn menu to just its own EndEffectLabel + End Turn (e.g. Stunned, Deep Sleep, Meditating) - see TryEndRestrictingEffect. More than one active at once isn't a normal case; whichever comes first wins.</summary>
        public StatusEffect GetRestrictingEffect() => StatusEffects.FirstOrDefault(e => e.RestrictsActions);

        /// <summary>
        /// Attempt the restricting effect's own "end it early" action (Break Stun, Wake Up, End
        /// Meditation): spends EndEffectAPCost AP, then either converts its current bonus into a
        /// locked-in Buff (LockInDurationTurns > 0 and it's actually built up a bonus yet, e.g.
        /// Meditate) or just removes it outright (e.g. Deep Sleep). Stun is a special case even
        /// here - Break Stun additionally requires CanBreakStun and being off its own 5-turn
        /// cooldown, which it then starts on success; no other effect has either rule. No-op
        /// (returns false, nothing spent) if nothing is restricting this unit right now, or its
        /// own conditions (AP, or Stun's extra ones) aren't met.
        /// </summary>
        public bool TryEndRestrictingEffect()
        {
            var effect = GetRestrictingEffect();
            if (effect == null || CurrentAP < effect.EndEffectAPCost)
                return false;

            bool isStun = effect.Name == "Stunned";
            if (isStun && (!CanBreakStun || StunBreakCooldownRemaining > 0))
                return false;

            SpendAP(effect.EndEffectAPCost);
            EndRestrictingEffect(effect);

            if (isStun)
                StunBreakCooldownRemaining = 5;

            return true;
        }

        /// <summary>
        /// Shared "this restricting effect is actually over now" logic - converts its CURRENT
        /// bonus into a fixed-duration Buff (LockInDurationTurns &gt; 0 and it's actually built
        /// one up, e.g. Meditate locking in whatever stack it reached) or just removes it outright
        /// (e.g. Stun/Deep Sleep, LockInDurationTurns 0). Called both when the unit chooses to end
        /// it early (TryEndRestrictingEffect) and when its own TurnsRemaining naturally runs out
        /// (ConsumeRestrictingEffectTurn) - either way should behave identically once it actually
        /// ends, the only difference is whether AP was spent to make it happen sooner.
        /// </summary>
        private void EndRestrictingEffect(StatusEffect effect)
        {
            bool hasBuiltUpABonus = effect.StrengthBonus != 0 || effect.AccuracyBonus != 0 || effect.DefenseBonus != 0
                || effect.ResistanceBonus != 0 || effect.IntelligenceBonus != 0;
            if (effect.LockInDurationTurns > 0 && hasBuiltUpABonus)
            {
                ApplyStatusEffect(new StatusEffect
                {
                    Name = effect.Name,
                    Type = StatusEffectType.Buff,
                    TurnsRemaining = effect.LockInDurationTurns,
                    StrengthBonus = effect.StrengthBonus,
                    AccuracyBonus = effect.AccuracyBonus,
                    DefenseBonus = effect.DefenseBonus,
                    ResistanceBonus = effect.ResistanceBonus,
                    IntelligenceBonus = effect.IntelligenceBonus,
                });
            }
            else
            {
                RemoveStatusEffect(effect.Name);
            }
        }

        /// <summary>
        /// Run once at the start of this unit's own turn (TurnSystem.OnUnitTurnStart): applies
        /// every active effect's per-turn heal (Deep Sleep), grows every GrowsOverTime effect's
        /// stacks (Meditate, capped at MaxStacks), then ticks every effect's own TurnsRemaining
        /// down by one (effects at -1, i.e. indefinite, are left alone) and drops any that just
        /// hit 0.
        /// </summary>
        public void TickStatusEffects()
        {
            foreach (var effect in StatusEffects)
            {
                if (effect.HealPercentMaxHPPerTurn > 0f)
                    Heal((int)Math.Round(EffectiveMaxHP * effect.HealPercentMaxHPPerTurn));

                if (effect.GrowsOverTime)
                {
                    effect.Stacks = Math.Min(effect.MaxStacks, effect.Stacks + 1);

                    // Re-derive the bonus fields from the new stack count (e.g. Meditate:
                    // +2/+5/+8 - not a flat per-stack multiple, so this is a table lookup, not
                    // multiplication). Index 0 = 1 stack; clamp in case Stacks ever exceeds the
                    // table (shouldn't happen - MaxStacks should match the table's length - but a
                    // mismatch here should hold at the table's last entry, not throw).
                    if (effect.StackBonusTable != null && effect.StackBonusTable.Length > 0)
                    {
                        int bonus = effect.StackBonusTable[Math.Min(effect.Stacks, effect.StackBonusTable.Length) - 1];
                        effect.StrengthBonus = bonus;
                        effect.AccuracyBonus = bonus;
                        effect.DefenseBonus = bonus;
                        effect.ResistanceBonus = bonus;
                        effect.IntelligenceBonus = bonus;
                    }
                }

                // A restricting effect (Stun, Deep Sleep, Meditate) only counts down via its own
                // "End Turn" choice (see ConsumeRestrictingEffectTurn) - ticking it here, before
                // the affected unit even gets to act, would let e.g. a 1-turn Stun expire before
                // its restricted menu ever had a chance to show.
                // CountsDownOnTick effects (Burning) count down at the end of the unit's turn in
                // TurnSystem.DispatchTimedEffects instead, alongside their damage tick.
                if (!effect.RestrictsActions && !effect.CountsDownOnTick && effect.TurnsRemaining > 0)
                    effect.TurnsRemaining--;
            }

            StatusEffects.RemoveAll(e => e.TurnsRemaining == 0);

            // A MaxHPBonus effect (e.g. Syphon's self-buff) may have just expired above - clamp
            // current HP back down to the new (possibly lower) EffectiveMaxHP so an overheal from
            // a since-expired buff doesn't linger. A no-op whenever HP was already within range.
            HP = Math.Min(HP, EffectiveMaxHP);
        }

        /// <summary>Consume one turn of whatever's currently restricting this unit (e.g. Stun's own fixed duration, or Meditate's own StatusDurationTurns) - called when "End Turn" is chosen from the restricted menu, or an AI unit fails its end-it-early attempt. Once TurnsRemaining naturally reaches 0 this way, the effect ends exactly like TryEndRestrictingEffect would (locking in a built-up bonus for Meditate, just vanishing for Stun/Deep Sleep - see EndRestrictingEffect) - no AP spent, since this is the effect running its own course, not the unit choosing to end it early. A no-op for an indefinite effect (TurnsRemaining -1, e.g. Deep Sleep - still only ever ends via TryEndRestrictingEffect/Wake Up) or if nothing is restricting this unit right now.</summary>
        public void ConsumeRestrictingEffectTurn()
        {
            var effect = GetRestrictingEffect();
            if (effect == null || effect.TurnsRemaining <= 0)
                return;

            effect.TurnsRemaining--;
            if (effect.TurnsRemaining == 0)
                EndRestrictingEffect(effect);
        }

        // Each StatusEffect's bonus fields already hold its CURRENT total contribution (for a
        // GrowsOverTime effect like Meditate, TickStatusEffects keeps these up to date as Stacks
        // grows - see StackBonusTable) - no further scaling needed here.
        private int StatusStrengthBonus => StatusEffects.Sum(e => e.StrengthBonus);
        private int StatusAccuracyBonus => StatusEffects.Sum(e => e.AccuracyBonus);
        private int StatusEvasionBonus => StatusEffects.Sum(e => e.EvasionBonus);
        private int StatusDefenseBonus => StatusEffects.Sum(e => e.DefenseBonus + GetLastStandBonus(e));
        private int StatusResistanceBonus => StatusEffects.Sum(e => e.ResistanceBonus + GetLastStandBonus(e));
        private int StatusIntelligenceBonus => StatusEffects.Sum(e => e.IntelligenceBonus);

        /// <summary>
        /// Last Stand, on request: the one exception to the "every bonus field already holds its
        /// current value" rule above - scales LIVE off current HP every time it's read (0 at
        /// full HP, up to e.LastStandMaxDefResBonus at 0 HP), rather than being pre-computed and
        /// stored on the effect by whatever granted it, since HP can change from plenty of other
        /// places (any hit, any heal) that would otherwise all need to remember to update it.
        /// </summary>
        private int GetLastStandBonus(StatusEffect e) =>
            e.LastStandMaxDefResBonus > 0f && EffectiveMaxHP > 0
                ? (int)Math.Round(e.LastStandMaxDefResBonus * (1f - Math.Clamp(HP, 0, EffectiveMaxHP) / (float)EffectiveMaxHP))
                : 0;

        /// <summary>Every stat currently sitting away from its base value because of an active StatusEffect, as (StatCode, NetBonus) pairs - a stat with no active effect touching it is left out entirely rather than listed at 0. StatCode is one of "STR"/"ACC"/"DEF"/"RES"/"INT", matching Game1's per-stat icon lookup for the on-screen stat-change display. Negative values (a weakening Affliction) are included the same as positive ones.</summary>
        public IReadOnlyList<(string StatCode, int Bonus)> GetActiveStatBonuses()
        {
            var bonuses = new List<(string StatCode, int Bonus)>();
            if (StatusStrengthBonus != 0) bonuses.Add(("STR", StatusStrengthBonus));
            if (StatusAccuracyBonus != 0) bonuses.Add(("ACC", StatusAccuracyBonus));
            if (StatusEvasionBonus != 0) bonuses.Add(("EVA", StatusEvasionBonus));
            if (StatusDefenseBonus != 0) bonuses.Add(("DEF", StatusDefenseBonus));
            if (StatusResistanceBonus != 0) bonuses.Add(("RES", StatusResistanceBonus));
            if (StatusIntelligenceBonus != 0) bonuses.Add(("INT", StatusIntelligenceBonus));
            return bonuses;
        }

        // Combat stats (first-pass placeholder defaults; each hero overrides these)
        public int Strength { get; set; } = 10;

        /// <summary>Strength including this unit's racial bonus (if its Race grants one, e.g. Lethios +2) and every active status effect's own bonus (e.g. Rally Cry, live Meditate stacks) - combat formulas (damage, Knockdown, the Bleeding DEF-gate) read this, not raw Strength.</summary>
        public int EffectiveStrength => Strength + RaceCatalog.GetModifiers(Race).StrengthBonus + StatusStrengthBonus;

        public int Accuracy { get; set; } = 10;

        /// <summary>Accuracy including every active status effect's own bonus (e.g. Steady Hands, Rally Cry, live Meditate stacks) - Move.GetHitChance reads this, not raw Accuracy.</summary>
        public int EffectiveAccuracy
        {
            get
            {
                int total = Accuracy + StatusAccuracyBonus;
                float reduction = StatusEffects.Count > 0 ? StatusEffects.Max(e => e.AccuracyReductionPercent) : 0f;
                return reduction > 0f ? (int)Math.Round(total * (1f - reduction)) : total;
            }
        }

        /// <summary>Dodge stat - reduces an incoming attack's hit chance by 0.1%/point, the mirror of Accuracy's own +0.1%/point (see Move.GetHitChance).</summary>
        public int Evasion { get; set; } = 10;

        /// <summary>Evasion including this unit's racial bonus, if its Race grants one (e.g. Vectium +5), plus every active status effect's own flat bonus (e.g. Siltfin Mawpike's Aquatic Surge/Beached, on request) - Move.GetHitChance reads this, not raw Evasion. Overridden to exactly 0 while any active StatusEffect has ZeroesEvasion set (e.g. Weak Root) - an absolute override, not a bonus stacked on top, so a racial bonus can't partially offset it.</summary>
        public int EffectiveEvasion
        {
            get
            {
                if (StatusEffects.Any(e => e.ZeroesEvasion))
                    return 0;
                int total = Evasion + RaceCatalog.GetModifiers(Race).EvasionBonus + StatusEvasionBonus;
                // e.g. Muddy's -20% - strongest wins, same rule as AccuracyReductionPercent.
                float reduction = StatusEffects.Count > 0 ? StatusEffects.Max(e => e.EvasionReductionPercent) : 0f;
                return reduction > 0f ? (int)Math.Round(total * (1f - reduction)) : total;
            }
        }

        /// <summary>Magic damage stat - magical weapon moves (e.g. the Sorcerer's Arcane Missile) scale with this instead of Strength.</summary>
        public int Intelligence { get; set; } = 10;

        /// <summary>Intelligence including every active status effect's own bonus (live Meditate stacks included) - Move.GetDamage reads this, not raw Intelligence.</summary>
        public int EffectiveIntelligence => Intelligence + StatusIntelligenceBonus;

        /// <summary>Physical damage reduction - raw armor rating, not a direct percentage; see DefenseMitigationPercent for the diminishing-returns curve that converts it.</summary>
        public int Defense { get; set; } = 10;

        /// <summary>Magic damage reduction - raw armor rating, not a direct percentage; see ResistanceMitigationPercent for the diminishing-returns curve that converts it.</summary>
        public int Resistance { get; set; } = 10;

        public Race Race { get; }

        /// <summary>
        /// This unit's own height, in the Height feature's units (2m each) - purely a function
        /// of Race (see RaceCatalog.RacialModifiers.HeightUnits), same for every unit of that
        /// race regardless of class/level/gear. A grounded unit occupies the height span [the
        /// tile's own Height, that + this]; see Maps.Tile.Height.
        /// </summary>
        public double HeightUnits => RaceCatalog.GetModifiers(Race).HeightUnits;

        /// <summary>Height & Flight, on request: whether this unit can use the Ascend/Descend turn-menu options at all (e.g. the Gloamraven Ossuary) - a generic flag, not a hardcoded Race check, same idiom as IsAmphibious/LeavesBrambleTrail.</summary>
        public bool CanFly { get; set; } = false;

        /// <summary>
        /// Height & Flight, on request: how far this unit is currently floating ABOVE its own
        /// tile's ground height, in Height-feature units - 0 (the default, every non-flying unit
        /// forever) means grounded. Deliberately an OFFSET rather than an absolute altitude, so
        /// walking onto a different tile (once sloped terrain exists) carries it correctly
        /// without any extra sync code: this unit's actual height for Height & Flight purposes
        /// is always `tile.Height + FlightAltitude` (see AttackResolver.ResolveAgainst/Game1.
        /// DrawAttackPreview). Changed only by Ascend/Descend (Game1.ConfirmTurnMenuSelection) or
        /// a forced descent (ForceDescendForIncapacitation).
        /// </summary>
        public double FlightAltitude { get; set; } = 0.0;

        /// <summary>
        /// Flight levels, reworked on request: a flier is always at one of three set heights -
        /// Grounded (0), High (3 units = 6m, ~20 ft - out of melee reach) or Sky (10 units = 20m -
        /// only Range 10+ moves reach it). Changing level costs 1 AP per level moved (Grounded
        /// &lt;-&gt; High 1, High &lt;-&gt; Sky 1, Grounded &lt;-&gt; Sky 2) - see FlightLevelChangeAPCost and
        /// TurnMenuBuilder's "Fly:" options. FlightAltitude stays the real number every height
        /// formula reads; this is just the named view of it.
        /// </summary>
        public FlightLevel FlightLevel
        {
            get => FlightAltitude >= SkyAltitude ? FlightLevel.Sky : FlightAltitude >= HighAltitude ? FlightLevel.High : FlightLevel.Grounded;
            set => FlightAltitude = AltitudeOf(value);
        }

        public const double HighAltitude = 3.0;
        public const double SkyAltitude = 10.0;

        public static double AltitudeOf(FlightLevel level) => level switch
        {
            FlightLevel.Sky => SkyAltitude,
            FlightLevel.High => HighAltitude,
            _ => 0.0,
        };

        /// <summary>AP to move between two flight levels: 1 per level crossed.</summary>
        public static int FlightLevelChangeAPCost(FlightLevel from, FlightLevel to) => Math.Abs((int)to - (int)from);

        public static string FlightLevelName(FlightLevel level) => level switch
        {
            FlightLevel.Sky => "Sky",
            FlightLevel.High => "High",
            _ => "Grounded",
        };

        /// <summary>Height & Flight, on request: fall damage per height unit (2m) of altitude actually lost on a forced descent - a first-pass placeholder, "no formula yet," same as the signed accuracy/evasion rate (Move.HeightAccuracyRatePerUnit).</summary>
        public const float HeightFallDamagePerUnit = 2f;

        /// <summary>
        /// Height & Flight, on request: "any flying unit that gets Stunned, slept or knocked
        /// down should be forced to DESCEND to the ground, taking fall damage, and being
        /// grounded until it ascends again - nothing auto-restores altitude." A no-op for a
        /// grounded or non-flying unit (FlightAltitude already 0).
        /// </summary>
        private void ForceDescendForIncapacitation()
        {
            if (!CanFly || FlightAltitude <= 0)
                return;
            int fallDamage = (int)Math.Round(FlightAltitude * HeightFallDamagePerUnit);
            FlightAltitude = 0.0;
            if (fallDamage > 0)
                TakeDamage(fallDamage, DamageType.Blunt);
        }

        /// <summary>Grab, on request: AP cost of the captive's own "Struggle" escape attempt (Game1.ExecuteStruggle) - a judgment call, same default flat cost most single-shot actions here use (Break Stun, Wake Up, ...).</summary>
        public const int GrabStruggleAPCost = 1;

        /// <summary>
        /// Grab (the Gloamraven Ossuary's signature ability, on request - "architecturally
        /// similar to... Pinning, but standalone"): ends this unit's own "Grabbing" hold, if it
        /// has one - whether voluntary (Let Go), passive (the 20% per-turn chance while holding -
        /// see Game1.ApplyGrabPassiveDrop), a forced drop (this unit becoming Stunned, Slept,
        /// Knocked Back, or Knocked Down - "the momentum causes it to lose its grip," a WIDER
        /// trigger list than ForceDescendForIncapacitation's own, since it includes Knocked Back -
        /// see ApplyStatusEffect/ApplyKnockdown/AttackResolver.ResolveAgainst for the four call
        /// sites), or a won Struggle. The captive falls from its current held altitude - fall
        /// damage via the same HeightFallDamagePerUnit placeholder rate used for a forced
        /// descent above, "no formula yet" per the GDD - and lands wherever it currently is,
        /// since its Position already tracks this unit's own while held (see Game1.
        /// OnUnitEnteredTile). A no-op if this unit isn't actually holding anyone.
        /// </summary>
        public void ForceDropGrabbedTarget()
        {
            var grabbing = StatusEffects.FirstOrDefault(e => e.Name == "Grabbing");
            var captive = grabbing?.GrabbedTarget;
            RemoveStatusEffect("Grabbing");
            if (captive == null || !captive.IsAlive)
                return;

            captive.RemoveStatusEffect("Grabbed");
            double heldAltitude = captive.FlightAltitude;
            int fallDamage = (int)Math.Round(heldAltitude * HeightFallDamagePerUnit);
            captive.FlightAltitude = 0.0;
            GameLogger.Log($"[grab] {Name} drops {captive.Name} from {heldAltitude:0.#} units - {fallDamage} fall damage");
            if (fallDamage > 0)
                captive.TakeDamage(fallDamage, DamageType.Blunt);
        }

        /// <summary>
        /// This unit's class (GDD §4.2). Any unit sharing a class gets that class's weapon
        /// specializations (and eventually spells) via ClassCatalog - shared by class, not by
        /// which specific tier/subclass instance a unit happens to be.
        /// </summary>
        public HeroClass Class { get; }

        /// <summary>
        /// The unit that summoned this one, or null for an independent combatant (every hero
        /// unit today). A summon's team is its Owner's team - see Game1's GetTeamRoot/SameTeam,
        /// used to keep a summon out of its own caster's valid-attack-target lists and to count
        /// toward the caster's side of the FFA win condition instead of as its own contestant.
        /// </summary>
        public BaseUnit Owner { get; set; }

        /// <summary>
        /// Team grouping for independent units (heroes): units sharing a TeamLeader are allies -
        /// e.g. Debug mode's two teams (Sorcerer + Hunter, Warrior + Cleric). Null = the unit is
        /// its own team (the FFA default). A summon follows its Owner's team (see TeamRoot).
        /// </summary>
        public BaseUnit TeamLeader { get; set; }

        /// <summary>Display name for the team this unit leads (only read off a TeamRoot - see Game1.TurnBanner.cs). Null = "&lt;Name&gt;'s Team".</summary>
        public string TeamName { get; set; }

        /// <summary>The unit that stands for this unit's whole team: its Owner (if a summon), then that unit's TeamLeader if it has one. Two units are allies iff their TeamRoots match.</summary>
        public BaseUnit TeamRoot
        {
            get
            {
                var root = Owner ?? this;
                return root.TeamLeader ?? root;
            }
        }

        /// <summary>
        /// How this unit acts on its own turn if it's a summon (Owner != null) - see
        /// SummonBehavior for what each value means and which are actually wired up to anything
        /// yet (today: only ControllableBySummoner is). Meaningless for a hero (Owner == null);
        /// defaults to ControllableBySummoner since every summon defined right now uses it.
        /// </summary>
        public SummonBehavior Behavior { get; set; } = SummonBehavior.ControllableBySummoner;

        /// <summary>
        /// Every Faction this unit belongs to (see Faction - the GDD's 3 canon lore factions,
        /// plus Wild for non-faction creatures). Empty by default - no hero has a faction
        /// assignment mechanic yet; every Units.Summons.* class adds Wild in its own constructor.
        /// A plain list rather than a single value since nothing rules out a unit belonging to
        /// more than one allegiance down the line.
        /// </summary>
        public List<Faction> Factions { get; } = new List<Faction>();

        /// <summary>
        /// This unit's current stance toward everyone else - see Disposition. Only meaningful for
        /// a Wild-faction unit with no Owner yet (a real Faction doesn't need per-unit variance,
        /// and once something has an Owner, Behavior/the FFA team system already decide how it
        /// acts). Defaults to Neutral - the only disposition Tame Beast can ever succeed against,
        /// and the sensible default for a freshly-placed Wild creature (e.g. Game1's "summon" dev
        /// command) until something sets it otherwise.
        /// </summary>
        public Disposition Disposition { get; set; } = Disposition.Neutral;

        /// <summary>
        /// True while this unit is a free-standing, untamed Wild creature - Faction.Wild, no
        /// Owner yet, and still Neutral (Friendly/Hostile Wild creatures are deliberately never
        /// tameable - see Disposition's own doc comments). Doesn't check level against a caster;
        /// that comparison needs the caster's own Level, so it stays in Game1's CastTameBeast
        /// candidate filter instead.
        /// </summary>
        public bool IsTameable => Owner == null && Disposition == Disposition.Neutral && Factions.Contains(Faction.Wild);

        /// <summary>What this unit eats - only meaningful for a Wild creature (see Diet); defaults to Herbivore (the "just wanders" baseline) for anything that never sets it otherwise.</summary>
        public Diet Diet { get; set; } = Diet.Herbivore;

        /// <summary>
        /// How close (in tiles) another unit has to get before this one notices and turns
        /// Hostile on its own, generating aggro toward whoever triggered it - only meaningful for
        /// an ownerless Wild Carnivore (see Game1.RunAggroDrivenSummonAI); 0 means "never - stays
        /// Neutral/wandering until provoked some other way" and is the default for everything
        /// that isn't an actively territorial predator.
        /// </summary>
        public int AngerRange { get; set; } = 0;

        /// <summary>
        /// Radius (in tiles) of this unit's own passive mana aura - 0 (the default) means it has
        /// none. At the start of every OTHER living unit's turn (see Game1.ApplyManaAuras,
        /// subscribed to TurnSystem.UnitTurnStarted), every living unit within this range of THIS
        /// one - friendly, neutral, or enemy alike, no team filtering at all - restores
        /// ManaAuraAmount MP, clamped at MaxMP. Currently only the Aetherfluff Beetle has one (see
        /// its own constructor and SummonCard description) - a generic field rather than a
        /// hardcoded type check, so any future mana-aura creature just needs to set these two.
        /// </summary>
        public int ManaAuraRange { get; set; } = 0;

        /// <summary>MP restored to everything in ManaAuraRange, once per OTHER unit's turn start - see ManaAuraRange.</summary>
        public int ManaAuraAmount { get; set; } = 0;

        /// <summary>
        /// Radius (in tiles) of this unit's own passive ALLY aura - 0 (the default) means it has
        /// none. Same cadence as ManaAuraRange (Game1.ApplyAllyAuras, subscribed to
        /// TurnSystem.UnitTurnStarted, fires at the start of every OTHER living unit's turn), but
        /// team-filtered - only reaches units on THIS unit's own team (GetTeamRoot), unlike
        /// ManaAuraRange's deliberately universal reach - matching the Lanternmoth Cinderwing's
        /// own card text ("nearby allies," on request), the first creature to have one. Within
        /// range, each living ally gets AllyAuraManaAmount MP, AllyAuraHealAmount HP (both
        /// clamped at their own max, 0 = that half does nothing), and every hostile currently
        /// holding aggro toward them has that aggro lowered by AllyAuraAggroReduction (the "calm"
        /// half - a passive, AoE version of Clear Mind's own single-target AggroReduction).
        /// </summary>
        public int AllyAuraRange { get; set; } = 0;

        public int AllyAuraManaAmount { get; set; } = 0;
        public int AllyAuraHealAmount { get; set; } = 0;
        public int AllyAuraAggroReduction { get; set; } = 0;

        /// <summary>
        /// True = this unit drops an Objects.Bramble on every tile it walks onto (on request, the
        /// Brambleboar: "leaves a trail of brambles... behind it, as it walks") - a generic flag
        /// rather than a hardcoded type check, so any future trail-leaving creature just needs to
        /// set this. Checked in Game1.OnUnitEnteredTile; the actual spawn/refresh and the
        /// hazard's own effects on whoever enters an existing patch live in Game1 (map/object
        /// state BaseUnit has no access to).
        /// </summary>
        public bool LeavesBrambleTrail { get; set; } = false;

        /// <summary>
        /// True = this unit's Speed/Accuracy/Evasion swing between a land penalty and a water
        /// bonus (StatusEffect.CreateBeached/CreateAquaticSurge) purely based on its current tile,
        /// and it goes Stealthed (StatusEffect.CreateSubmerged) while in the water - on request,
        /// the Siltfin Mawpike: "when on land, its slow, and has low accuracy/evasion. When in
        /// water, however, it becomes STEALTHED, and has increased speed, accuracy, and evasion."
        /// A generic flag rather than a hardcoded Race check, so any future amphibious creature
        /// just needs to set this - see Game1.ApplyAmphibiousTerrainEffects.
        /// </summary>
        public bool IsAmphibious { get; set; } = false;

        /// <summary>
        /// True = Game1.ApplyAmphibiousTerrainEffects should NOT reinstate this unit's Submerged
        /// stealth even if it's currently standing in the water - set by SpendAP the instant a
        /// real Submerged status just got broken by an action (on request, "after it attacks, its
        /// stealth ends, until the start of its next turn"), cleared by TurnSystem.OnUnitTurnStart
        /// at the start of this unit's own next turn. Meaningless (never read) for a unit that
        /// isn't IsAmphibious.
        /// </summary>
        public bool StealthSuppressedUntilNextTurn { get; set; } = false;

        /// <summary>
        /// How far (in tiles) this unit can see, for the Fog of War system - a team's revealed
        /// area each frame is the union of every one of its living units' own ViewRange (see
        /// Game1.GetVisibleTilesForTeam), so a scouting summon genuinely extends what its owner
        /// can see rather than just adding a body to the field. Set at construction from Rank
        /// (RankCatalog.GetViewRange - on request, "vision remains at 5 regardless of the Hero's
        /// level," driven by Rank instead), NOT from Level - Elite/Hero lands on 5 (every current
        /// hero), Weak/Normal on 3 (every current summon), Boss/Legendary/Mythical on 10. A
        /// plain auto-property rather than read-only specifically so explicit modifiers can still
        /// override it afterward (Open World's own ViewRange = 10 for its one hero, same as
        /// before) - Rank only sets the STARTING value, same as MaxAP already works.
        /// </summary>
        public int ViewRange { get; set; }

        /// <summary>
        /// True for a stationary, non-acting battlefield structure (a Relic - e.g.
        /// Units.Relics.Portal) rather than a normal combatant. Otherwise behaves exactly like
        /// any other BaseUnit - HP/DEF/RES, Owner/team membership, valid as an attack target -
        /// the one thing this actually changes is turn order: TurnSystem.StartNewTurn excludes
        /// any Relic entirely, so it never becomes CurrentUnit and never gets AP/a turn of its
        /// own.
        /// </summary>
        public virtual bool IsRelic => false;

        private readonly Dictionary<BaseUnit, int> _aggro = new Dictionary<BaseUnit, int>();

        /// <summary>
        /// How much THIS unit wants to attack `toward` right now (0-20, see Aggro System) - a
        /// separate value per potential enemy, not one global number. 0 if nothing has ever
        /// raised it. Changed via AddAggro (attacking, taking damage, healing - see
        /// Combat.AttackResolver for the actual trigger points) and wiped via ClearAggro (a new
        /// match starting).
        /// </summary>
        public int GetAggro(BaseUnit toward) => _aggro.TryGetValue(toward, out int value) ? value : 0;

        /// <summary>
        /// Fired whenever AddAggro produces a REAL change (not when clamping at 0 or 20 makes a
        /// request a no-op) - (unit, toward, delta), where `unit` is whichever unit's own aggro
        /// value just changed (the one a floating indicator should appear above) and `delta` is
        /// the actual signed change applied, post-clamp, not just the raw requested amount. A
        /// single hook here covers every aggro trigger in the game (damage, affliction
        /// placement/ticks, healing broadcast, Wild anger, trap triggers, Syphon, ...) since all
        /// of them already route through AddAggro or its two wrapper methods below - see
        /// Game1.SpawnAggroIndicator, the sole subscriber, for the UI-side effect this drives.
        /// </summary>
        public static event Action<BaseUnit, BaseUnit, int> AggroChanged;

        /// <summary>Raise (or lower, with a negative amount) this unit's aggro toward `toward` by `amount`, clamped to the Aggro System's 0-20 range.</summary>
        public void AddAggro(BaseUnit toward, int amount)
        {
            int before = GetAggro(toward);
            int after = Math.Clamp(before + amount, 0, 20);
            if (after == before)
                return;

            _aggro[toward] = after;
            AggroChanged?.Invoke(this, toward, after - before);
        }

        /// <summary>
        /// Aggro System (reworked, on request): how many aggro points a single hit worth
        /// `percentOfMaxHP` (0-100, the receiving unit's own EffectiveMaxHP) generates/removes -
        /// 0-19% is worth 1, then +1 more for every additional 10% band (20-29% = 2, 30-39% = 3,
        /// ...). Shared by both directions of ApplyDamageAggro below, so taking and dealing damage
        /// always agree on the same banding for the same hit.
        /// </summary>
        public static int GetDamageAggroBand(float percentOfMaxHP) =>
            percentOfMaxHP < 20f ? 1 : 2 + (int)Math.Floor((percentOfMaxHP - 20f) / 10f);

        /// <summary>
        /// Aggro System (reworked, on request): call on the unit that just TOOK `damageDealt`
        /// from `dealer`. Taking damage raises this unit's aggro toward `dealer` by the % band
        /// GetDamageAggroBand gives for how big a chunk of this unit's own max HP that hit
        /// represented; dealing damage symmetrically LOWERS `dealer`'s own aggro toward this unit
        /// by that same band (on request: "dealing damage removes aggression the same way taking
        /// it does") - landing a hit satisfies some of the attacker's own aggression toward the
        /// target, rather than aggro only ever climbing. No-op if no damage actually landed or
        /// there's no real dealer to credit/debit (e.g. a self-inflicted true-damage tick, which
        /// goes through BleedSource/StatusEffect.Source instead - see ApplyBleedTick/
        /// TurnSystem.DispatchTimedEffects).
        /// </summary>
        public void ApplyDamageAggro(BaseUnit dealer, int damageDealt)
        {
            if (dealer == null || dealer == this || damageDealt <= 0)
                return;

            float percent = EffectiveMaxHP > 0 ? (damageDealt / (float)EffectiveMaxHP) * 100f : 100f;
            int band = GetDamageAggroBand(percent);
            AddAggro(dealer, band);
            dealer.AddAggro(this, -band);
        }

        /// <summary>
        /// Aggro System (reworked, on request): call on the unit an affliction (Bleeding, Snared,
        /// Stunned, Knocked Down, ...) was just successfully PLACED on, by `inflicter`. Raises
        /// this unit's aggro toward `inflicter` by 1 (receiving an affliction generates aggro
        /// toward whoever placed it - see ApplyBleedTick/TurnSystem.DispatchTimedEffects for the
        /// matching "generates 1 more every tick" half), and symmetrically lowers `inflicter`'s
        /// own aggro toward this unit by 1 ("placing an affliction on a target reduces 1
        /// aggression from the target," on request - placing it satisfies some of the inflicter's
        /// own aggression, same reasoning as ApplyDamageAggro, but this side is NOT repeated on
        /// every tick, only on placement).
        /// </summary>
        public void ApplyAfflictionPlacementAggro(BaseUnit inflicter)
        {
            if (inflicter == null || inflicter == this)
                return;

            AddAggro(inflicter, 1);
            inflicter.AddAggro(this, -1);
        }

        /// <summary>Wipe every aggro value this unit holds - called when a new match starts (EnterOriginalMode/EnterTestMode), matching the GDD's "resets between map sections/chapters" rule (the closest existing equivalent until real sections/chapters exist).</summary>
        public void ClearAggro() => _aggro.Clear();

        /// <summary>
        /// Generic damage-absorption pool, reusable by any "health shield" effect (currently
        /// just Mana Shield) - ApplyRawDamage drains this before HP, so a 20-point shield on a
        /// unit at 50/100 HP absorbs the next 20 damage with HP untouched, same as a unit at
        /// full HP gaining 20 points of overshield. 0 = no shield active.
        /// </summary>
        public int ShieldPoints { get; set; } = 0;

        /// <summary>True while ShieldPoints is being drawn from the SAME pool as CurrentMP (Mana Shield specifically) - draining ShieldPoints also drains CurrentMP by the same amount while this is set. False for a shield that isn't tied to mana.</summary>
        public bool ShieldDrainsMana { get; set; } = false;

        /// <summary>Grant (or refresh, taking the larger) a health shield - see ShieldPoints.</summary>
        public void ApplyShield(int amount, bool drainsMana = false)
        {
            ShieldPoints = Math.Max(ShieldPoints, amount);
            ShieldDrainsMana = drainsMana;
        }

        /// <summary>Drop any active health shield early (e.g. the Sorcerer toggling Mana Shield off).</summary>
        public void ClearShield()
        {
            ShieldPoints = 0;
            ShieldDrainsMana = false;
        }

        /// <summary>Bleed magnitude as a % of MAX HP lost when this unit's turn starts. 0 = not bleeding.</summary>
        public float BleedPercentPerTurn { get; set; } = 0f;

        /// <summary>Whoever inflicted the current BleedPercentPerTurn (see Combat.AttackResolver.InflictMoveStatusEffect's "Bleeding" case) - read by ApplyBleedTick to credit 1 aggro toward them every turn this bleed actually ticks (Aggro System: afflictions generate aggro on every tick, not just on being placed). Stale/irrelevant once BleedPercentPerTurn is back to 0 (CuresBleed), since ApplyBleedTick's own early-return means it's never read at that point.</summary>
        public BaseUnit BleedSource { get; set; }

        /// <summary>True while a "Stunned" StatusEffect is active - see StatusEffects/GetRestrictingEffect.</summary>
        public bool IsStunned => HasStatusEffect("Stunned");

        /// <summary>True while a "Deep Sleep" StatusEffect is active - see StatusEffects/GetRestrictingEffect.</summary>
        public bool IsAsleep => HasStatusEffect("Deep Sleep");

        /// <summary>True while Silenced - no Spell/Summon Cards and no Abilities (see StatusEffect.SilencedName).</summary>
        public bool IsSilenced => HasStatusEffect(StatusEffect.SilencedName);

        /// <summary>True while a "Meditating" StatusEffect (the active, still-growing kind - GrowsOverTime) is active - see StatusEffects/GetRestrictingEffect.</summary>
        public bool IsMeditating => StatusEffects.Any(e => e.Name == "Meditating" && e.GrowsOverTime);

        /// <summary>AP cost to Break Stun (see TryEndRestrictingEffect, which this feeds into for display).</summary>
        public const int StunBreakAPCost = 3;

        /// <summary>How many of this unit's own turns remain before Break Stun is off cooldown again. Ticks down once per turn regardless of whether this unit is currently stunned - see TurnSystem.OnUnitTurnStart. Lives here rather than on the "Stunned" StatusEffect itself since it must keep counting down even after Stun has already ended.</summary>
        public int StunBreakCooldownRemaining { get; private set; }

        /// <summary>
        /// True for a "Summoner" unit (has a real HeroClass) - only these can attempt to Break
        /// Stun; summoned creatures (HeroClass.None) can't. Faint bypasses this entirely too
        /// (see IsFainted) - it's a forced, unbreakable version of Stun with no escape at all.
        /// </summary>
        public bool CanBreakStun => Class != HeroClass.None;

        public void TickStunBreakCooldown() => StunBreakCooldownRemaining = Math.Max(0, StunBreakCooldownRemaining - 1);

        /// <summary>
        /// How many of this unit's own turns remain before the Mireback Slogger's Bulwark
        /// ability (see Combat.AbilityCatalog.Bulwark) is off cooldown again - same
        /// one-cooldown-field-per-mechanic shape as StunBreakCooldownRemaining above, since this
        /// is currently the only Ability that needs one. Ticks down once per turn regardless of
        /// whether Bulwark is currently active - see TurnSystem.OnUnitTurnStart.
        /// </summary>
        public int BulwarkCooldownRemaining { get; private set; }

        public void TickBulwarkCooldown() => BulwarkCooldownRemaining = Math.Max(0, BulwarkCooldownRemaining - 1);

        public void StartBulwarkCooldown(int turns) => BulwarkCooldownRemaining = turns;

        /// <summary>True while Knocked Down (prone): cannot move, and this unit's own accuracy is cut by 75% on any move it attempts (see Move.GetHitChance). Cleared by spending KnockdownStandUpAPCost AP - see TryStandUp.</summary>
        public bool IsKnockedDown { get; private set; }

        /// <summary>AP cost to stand back up, set by whichever hit knocked this unit down (Move.KnockdownStandUpAPCost) rather than a fixed global cost.</summary>
        public int KnockdownStandUpAPCost { get; private set; }

        public void ApplyKnockdown(int standUpApCost)
        {
            // Iron Will, on request ("immune to... any other movement limiting effect") - Knocked
            // Down is tracked here directly (IsKnockedDown/KnockdownStandUpAPCost), not through
            // ApplyStatusEffect, so that check alone wouldn't catch it.
            if (IsImmuneToMovementImpairment)
                return;

            IsKnockedDown = true;
            KnockdownStandUpAPCost = standUpApCost;
            ForceDescendForIncapacitation();
            ForceDropGrabbedTarget();

            // IsKnockedDown/KnockdownStandUpAPCost above stay the actual mechanical state (every
            // real check - Move.GetHitChance's -75%, TurnMenuBuilder's Move->Stand Up swap,
            // TryStandUp itself - reads those, not this) - this is purely a visible mirror, added
            // on request after a report that Knocked Down had no on-screen indicator anywhere at
            // all (see Game1.DrawUnitAfflictions/GetStatusEffectDescriptorParts, which special-
            // cases this exact Name since the real -75% isn't a StatusEffect field to read).
            ApplyStatusEffect(new StatusEffect { Name = "Knocked Down", Type = StatusEffectType.Affliction });
        }

        /// <summary>Clear Knocked Down for free (e.g. cleansed - see Combat.Afflictions), no AP spent.</summary>
        public void ClearKnockdown()
        {
            IsKnockedDown = false;
            KnockdownStandUpAPCost = 0;
            RemoveStatusEffect("Knocked Down");
        }

        /// <summary>Spend KnockdownStandUpAPCost AP to clear Knocked Down. No-op (returns false) if not knocked down or the AP can't be afforded.</summary>
        public bool TryStandUp()
        {
            if (!IsKnockedDown || CurrentAP < KnockdownStandUpAPCost)
                return false;

            SpendAP(KnockdownStandUpAPCost);
            IsKnockedDown = false;
            KnockdownStandUpAPCost = 0;
            RemoveStatusEffect("Knocked Down");
            return true;
        }

        /// <summary>
        /// True once HP drops to 5% of MaxHP or below (recomputed on every HP change, so it
        /// clears again if healed back above the threshold). A forced, unbreakable version of
        /// Stun - unlike Stun, there's no AP granted and no Break Stun option; the unit's turn
        /// is skipped outright every time until HP recovers - see TurnSystem.OnUnitTurnStart.
        /// </summary>
        public bool IsFainted { get; private set; }

        /// <summary>
        /// This unit's power tier (Weak/Normal/Elite/Hero/Boss/Legendary/Mythical) - set once at
        /// construction (see the constructor's `rank` parameter) and, for now, the ONLY thing it
        /// actually drives is starting MaxAP (RankCatalog.GetMaxAP) - on request. The 4 Apprentice
        /// classes are Elite; every summonable creature (Beast-type and both Roachlins) is Normal.
        /// </summary>
        public UnitRank Rank { get; set; }

        // Action Points
        public int MaxAP { get; set; } = 5;
        public int CurrentAP { get; set; } = 5;

        /// <summary>How many cards this unit has drawn this turn. The AP cost doubles each time (1, 2, 4, 8...). Reset at the start of a new turn.</summary>
        public int CardsDrawnThisTurn { get; private set; }

        public void RecordCardDraw() => CardsDrawnThisTurn++;

        public void ResetCardDrawState() => CardsDrawnThisTurn = 0;

        /// <summary>Extra AP queued for this unit's NEXT turn (e.g. Second Wind) - added on top of MaxAP by the next ResetAP, then cleared, so it's a one-time bonus rather than a lasting MaxAP increase.</summary>
        public int BonusAPNextTurn { get; set; }

        /// <summary>Refill AP to MaxAP (plus any BonusAPNextTurn queued by a spell like Second Wind, consumed here). Called automatically when this unit's turn starts.</summary>
        public void ResetAP()
        {
            CurrentAP = MaxAP + BonusAPNextTurn;
            BonusAPNextTurn = 0;
        }

        /// <summary>
        /// Spend `amount` AP (clamped at 0, same as every call site already did individually
        /// before this existed) - the one central place every AP cost in the game now goes
        /// through (attacks, casts, movement, drawing/discarding, Guard, picking up an item,
        /// standing up from Knocked Down, ending a restricting effect early, ...), so a single
        /// check here covers "the affected unit performed an action" for any StatusEffect with
        /// DamagePercentMaxHPPerAction set (e.g. Weak Bleed's 1%-per-action) without needing that
        /// check duplicated at every individual cost site. Also the one place Invisibility breaks
        /// (on request: "any action besides movement, guarding, or ending turns should end
        /// invisibility") - `breaksInvisibility` defaults true for exactly that reason, with only
        /// Move (Game1.MoveUnitTowards) and Guard (Game1's "End"/Guard turn-menu branch) passing
        /// false to stay exempt; End Turn needs no exemption at all since it never calls this to
        /// begin with. Every other action - attacks, casts, abilities, traps, taming, picking up,
        /// summoning, consuming, standing up from Knocked Down, ending a restricting effect early
        /// - keeps the default and correctly ends invisibility, with no extra code needed at any
        /// of those call sites.
        /// </summary>
        public void SpendAP(int amount, bool breaksInvisibility = true)
        {
            if (amount <= 0)
                return;

            CurrentAP = Math.Max(0, CurrentAP - amount);
            ApplyPerActionAfflictionDamage();

            if (breaksInvisibility)
            {
                bool wasInvisible = StatusEffects.Any(e => e.InvisibilityRevealRange > 0);
                StatusEffects.RemoveAll(e => e.InvisibilityRevealRange > 0);

                // Siltfin Mawpike's Submerged stealth, on request ("after it attacks, its stealth
                // ends, until the start of its next turn") - this flag stops
                // Game1.ApplyAmphibiousTerrainEffects' own continuous per-frame check from just
                // reinstating Submerged again next frame while the unit is still sitting in the
                // water; only TurnSystem.OnUnitTurnStart clears it. Harmless no-op for every other
                // unit/effect, since nothing but that same per-frame check ever reads it.
                if (wasInvisible)
                    StealthSuppressedUntilNextTurn = true;
            }
        }

        /// <summary>See SpendAP - applies true damage (bypassing Defense/Resistance, same as a Bleed tick) for every active StatusEffect with DamagePercentMaxHPPerAction set. A no-op (one cheap LINQ scan, no allocation) for the overwhelming majority of units/turns that have no such effect active.</summary>
        private void ApplyPerActionAfflictionDamage()
        {
            foreach (var effect in StatusEffects.Where(e => e.DamagePercentMaxHPPerAction > 0f).ToList())
                ApplyTrueDamage((int)Math.Round(EffectiveMaxHP * effect.DamagePercentMaxHPPerAction));

            // Flat, typed per-action damage (e.g. Frostbite's Frost damage), mitigated normally.
            // Its own tick never counts as "taking Frost damage" for refresh purposes, or
            // Frostbite would renew itself every time it hurt.
            foreach (var effect in StatusEffects.Where(e => e.DamageFlatPerAction > 0).ToList())
            {
                if (!IsAlive)
                    break;
                _suppressElementalReactions = true;
                try
                {
                    var result = TakeDamage(effect.DamageFlatPerAction, effect.PerActionDamageType, effect.Source);
                    PerActionStatusDamage?.Invoke(this, effect, result.FinalDamage);
                }
                finally
                {
                    _suppressElementalReactions = false;
                }
            }
        }

        /// <summary>Raised when a per-action status (e.g. Frostbite) damages a unit: (unit, effect, final damage). Game1 shows the damage number/message.</summary>
        public static event Action<BaseUnit, StatusEffect, int> PerActionStatusDamage;

        /// <summary>Raised when taking elemental damage changes a status: (unit, message), e.g. Fire easing Frostbite.</summary>
        public static event Action<BaseUnit, string> ElementalStatusReaction;

        private bool _suppressElementalReactions;

        /// <summary>
        /// Status reactions to the TYPE of damage just taken (any source: attacks, tiles,
        /// traps): Frost refreshes Frostbite's timer back to what its source set; Fire eases
        /// Frostbite by one tier (Weak is removed).
        /// </summary>
        private void ReactToElementalDamage(DamageType damageType)
        {
            if (_suppressElementalReactions || !IsAlive)
                return;

            var frostbite = GetStatusEffectByFamily(StatusEffect.FrostbiteFamily);
            if (frostbite == null)
                return;

            if (damageType == DamageType.Frost)
            {
                frostbite.TurnsRemaining = Math.Max(frostbite.TurnsRemaining, frostbite.RefreshDurationTurns);
            }
            else if (damageType == DamageType.Fire)
            {
                string before = frostbite.Name;
                StatusEffect.WeakenFrostbite(this);
                var after = GetStatusEffectByFamily(StatusEffect.FrostbiteFamily);
                ElementalStatusReaction?.Invoke(this, after == null
                    ? $"The heat thaws {Name}'s {before}!"
                    : $"The heat eases {Name}'s {before} to {after.Name}.");
            }
        }

        // Mana Points - unlike AP (full refill), MP regenerates a flat amount per turn, tiered
        // by Class (see ClassCatalog.GetManaRegenPerTurn) rather than set per-instance, same
        // "shared by Class" rule as WeaponSpecializations below.
        public int MaxMP { get; set; } = 10;
        public int CurrentMP { get; set; } = 10;

        /// <summary>Flat MP regenerated at the start of this unit's turn - Sorcerer highest, Cleric second, Warrior/Hunter lowest, None (summons) none at all.</summary>
        public int ManaRegenPerTurn => ClassCatalog.GetManaRegenPerTurn(Class);

        /// <summary>Regenerate MP by ManaRegenPerTurn, capped at MaxMP. Called automatically when this unit's turn starts.</summary>
        public void RegenMana() => CurrentMP = Math.Min(MaxMP, CurrentMP + ManaRegenPerTurn);

        /// <summary>AP cost to Guard. Adjustable - some abilities/weapons may raise or lower this.</summary>
        public int GuardAPCost { get; set; } = 2;

        /// <summary>
        /// True while this unit is in a Guard stance (from the "Guard" action), boosting
        /// Defense/Resistance until the start of its next turn.
        /// </summary>
        public bool IsGuarding { get; private set; }

        /// <summary>
        /// Starts Guarding. Also applies a zero-stat "Guarding" marker StatusEffect purely so it
        /// shows up on-screen the same way every other buff does (the existing StatusEffects
        /// name list above a unit, and - since StatusEffects sit in one shared list - alongside
        /// any other active buff, e.g. Brace's "Braced", rather than replacing or hiding it).
        /// Deliberately carries no DefenseBonus/ResistanceBonus of its own: Guard's actual DEF/RES
        /// bonus (GetGuardBonusPercent) is a flat MITIGATION PERCENTAGE added after the
        /// diminishing-returns curve (see EffectiveDefense/EffectiveResistance), not a raw
        /// pre-curve stat point like StatusEffect.DefenseBonus means everywhere else it's used
        /// (e.g. Brace) - folding Guard's bonus into that field would run it through the curve a
        /// second time and silently misreport its real size, so the actual bonus still flows
        /// entirely through the existing IsGuarding path; this marker is presentation only.
        /// </summary>
        public void ApplyGuard()
        {
            IsGuarding = true;
            ApplyStatusEffect(new StatusEffect { Name = "Guarding", Type = StatusEffectType.Buff });
        }

        /// <summary>Clear any active Guard stance (and its display marker - see ApplyGuard). Called automatically when this unit's turn starts.</summary>
        public void ClearGuard()
        {
            IsGuarding = false;
            RemoveStatusEffect("Guarding");
        }

        /// <summary>
        /// Passive DEF/RES bonus (percentage points) from any shield in Inventory - applies
        /// always, not just while Guarding (e.g. an Iron Shield's own 15%). Takes the best if
        /// somehow carrying more than one. 0 if carrying no shield.
        /// </summary>
        public float GetPassiveShieldBonusPercent()
        {
            float best = 0f;
            foreach (var weapon in Inventory)
            {
                if (weapon.ShieldPassiveDefResBonusPercent.HasValue)
                    best = Math.Max(best, weapon.ShieldPassiveDefResBonusPercent.Value * 100f);
            }
            return best;
        }

        /// <summary>
        /// The ADDITIONAL DEF/RES bonus (percentage points) Guard grants right now, on top of
        /// any passive shield bonus: the base 20%, or a shield's own additional Guard bonus if
        /// one is carried (shields replace the base amount rather than stacking with it - e.g.
        /// an Iron Shield's Guard adds 25% on top of its own 15% passive, for 40% total).
        /// </summary>
        public float GetGuardBonusPercent()
        {
            float best = 20f;
            foreach (var weapon in Inventory)
            {
                if (weapon.ShieldGuardBonusPercent.HasValue)
                    best = Math.Max(best, weapon.ShieldGuardBonusPercent.Value * 100f);
            }
            return best;
        }

        /// <summary>
        /// Diminishing-returns constant for DEF/RES, same "asymptotic armor" family WoW and
        /// Skyrim use: mitigation% = 100 * stat / (stat + K). At stat == K, mitigation is
        /// exactly 50%; no amount of DEF/RES alone ever reaches 100% (unlike a flat clamped
        /// percentage), so stacking it keeps paying off but with steadily smaller returns.
        /// </summary>
        private const float ArmorDiminishingReturnsConstant = 100f;

        /// <summary>Defense including this unit's racial bonus (if its Race grants one, e.g. Lethios +2) and every active status effect's own bonus (e.g. Brace, live Meditate stacks) - raw armor rating, not yet run through the diminishing curve. Also what the Knockdown formula and Bleeding's DEF-gate read as "Armor."</summary>
        public int TotalDefense => Defense + RaceCatalog.GetModifiers(Race).DefenseBonus + StatusDefenseBonus;

        /// <summary>Resistance including this unit's racial bonus (if its Race grants one, e.g. Human +7) and every active status effect's own bonus (e.g. Brace, live Meditate stacks) - raw, not yet run through the diminishing curve.</summary>
        public int TotalResistance => Resistance + RaceCatalog.GetModifiers(Race).ResistanceBonus + StatusResistanceBonus;

        /// <summary>Physical mitigation % from TotalDefense (raw Defense + racial bonus, diminishing returns) - before any shield/Guard bonus, which are still flat adds layered on top.</summary>
        public float DefenseMitigationPercent => 100f * TotalDefense / (TotalDefense + ArmorDiminishingReturnsConstant);

        /// <summary>Magical mitigation % from TotalResistance (raw Resistance + racial bonus, diminishing returns) - before any shield/Guard bonus, which are still flat adds layered on top.</summary>
        public float ResistanceMitigationPercent => 100f * TotalResistance / (TotalResistance + ArmorDiminishingReturnsConstant);

        /// <summary>Total physical mitigation %: diminishing-returns Defense, plus any passive shield bonus (always), plus the Guard bonus (only while Guarding) - the shield/Guard layers are still flat percentage-point adds, clamped 0-100 overall.</summary>
        public float EffectiveDefense => Math.Clamp(DefenseMitigationPercent + GetPassiveShieldBonusPercent() + (IsGuarding ? GetGuardBonusPercent() : 0f), 0f, 100f);

        /// <summary>Total magical mitigation %: diminishing-returns Resistance, plus any passive shield bonus (always), plus the Guard bonus (only while Guarding) - the shield/Guard layers are still flat percentage-point adds, clamped 0-100 overall.</summary>
        public float EffectiveResistance => Math.Clamp(ResistanceMitigationPercent + GetPassiveShieldBonusPercent() + (IsGuarding ? GetGuardBonusPercent() : 0f), 0f, 100f);

        /// <summary>
        /// Converts a flat mitigation-percentage-point bonus (Guard's +20%, a shield's passive
        /// bonus) into the equivalent raw DEF/RES stat points it would take to produce that same
        /// mitigation increase from `currentTotalStat` - inverts the same diminishing-returns
        /// curve DefenseMitigationPercent/ResistanceMitigationPercent use. Lets a percentage-based
        /// bonus be shown in the same "+N" units as a raw stat buff (e.g. Brace's +4 DEF) instead
        /// of a generic percentage that reads identically for every unit regardless of their
        /// actual stats - see Game1.DrawUnitStatBonuses, the only caller. Clamps the target
        /// mitigation just under 100% so an already near-capped unit doesn't produce an absurd or
        /// infinite implied value.
        /// </summary>
        public static int MitigationPercentToStatDelta(int currentTotalStat, float mitigationBonusPercent)
        {
            if (mitigationBonusPercent == 0f)
                return 0;

            float currentMitigation = 100f * currentTotalStat / (currentTotalStat + ArmorDiminishingReturnsConstant);
            float targetMitigation = Math.Clamp(currentMitigation + mitigationBonusPercent, 0f, 99.9f);
            float impliedStat = ArmorDiminishingReturnsConstant * targetMitigation / (100f - targetMitigation);
            return (int)Math.Round(impliedStat - currentTotalStat);
        }

        /// <summary>Guard's bonus (while Guarding) plus any passive shield bonus (always), combined into ONE flat DEF-equivalent number via MitigationPercentToStatDelta - see there. 0 if neither is active.</summary>
        public int GetFlatDefenseBonusFromShieldAndGuard()
        {
            float percent = GetPassiveShieldBonusPercent() + (IsGuarding ? GetGuardBonusPercent() : 0f);
            return MitigationPercentToStatDelta(TotalDefense, percent);
        }

        /// <summary>RES counterpart to GetFlatDefenseBonusFromShieldAndGuard - see there.</summary>
        public int GetFlatResistanceBonusFromShieldAndGuard()
        {
            float percent = GetPassiveShieldBonusPercent() + (IsGuarding ? GetGuardBonusPercent() : 0f);
            return MitigationPercentToStatDelta(TotalResistance, percent);
        }

        private readonly List<Weapon> _inventory = new List<Weapon>();

        /// <summary>
        /// Weapons this unit is carrying. Each weapon's attacks are folded into
        /// AvailableMoves alongside the unit's racial move. Add/remove via TryAddToInventory /
        /// RemoveFromInventory so InventoryWeightCapacity is respected and EquippedWeapon stays valid.
        /// </summary>
        public IReadOnlyList<Weapon> Inventory => _inventory;

        /// <summary>Total inventory space every unit has for carrying weapons (GDD-pending; first-pass flat value for every class).</summary>
        public int InventoryWeightCapacity { get; set; } = 20;

        /// <summary>Sum of Weight across everything currently in Inventory.</summary>
        public int CurrentInventoryWeight => Inventory.Sum(w => w.Weight);

        /// <summary>Free inventory space left before hitting InventoryWeightCapacity.</summary>
        public int RemainingInventoryWeight => InventoryWeightCapacity - CurrentInventoryWeight;

        /// <summary>True if this unit has enough remaining capacity to carry the given weapon.</summary>
        public bool CanCarry(Weapon weapon) => weapon != null && weapon.Weight <= RemainingInventoryWeight;

        /// <summary>
        /// Add a weapon to Inventory if there's enough remaining weight capacity for it. Equips
        /// it automatically if this is the unit's first weapon. Returns false (and leaves
        /// Inventory unchanged) if the weapon is too heavy to carry.
        /// </summary>
        public bool TryAddToInventory(Weapon weapon)
        {
            if (!CanCarry(weapon))
                return false;

            _inventory.Add(weapon);
            EquippedWeapon ??= weapon;
            return true;
        }

        /// <summary>
        /// Remove a weapon from Inventory (e.g. Throw Dagger consuming the Dagger). If it was the
        /// EquippedWeapon, falls back to the first remaining weapon, or null if Inventory is now empty.
        /// </summary>
        public bool RemoveFromInventory(Weapon weapon)
        {
            if (!_inventory.Remove(weapon))
                return false;

            if (EquippedWeapon == weapon)
                EquippedWeapon = _inventory.Count > 0 ? _inventory[0] : null;
            return true;
        }

        /// <summary>
        /// The weapon currently in-hand. Attacks from this weapon cost their listed AP; attacks
        /// from any other weapon in Inventory cost +1 AP to cover switching to it (see
        /// GetEffectiveAPCost). Null means no weapon is equipped (only the racial move is "free").
        /// </summary>
        public Weapon EquippedWeapon { get; set; }

        private readonly List<ConsumableItem> _consumables = new List<ConsumableItem>();

        /// <summary>Single-use items this unit is carrying (e.g. the potions Conjure Potions grants, or Meat picked up off the ground - see ConsumableItem/ConsumableCatalog). Every pre-existing consumable (the 3 Minor potions) has Weight 0, so historically this read as "not weight-capped at all" - it now shares the same InventoryWeightCapacity pool as Inventory (see CurrentCarriedWeight/RemainingCarryWeight), it just never actually bumped into it before Meat (Weight 1) existed. Add/remove via AddConsumable/RemoveConsumable - RemoveConsumable doesn't itself check CanCarryConsumable, that's the caller's job before adding (see Game1's "Pick Up" action).</summary>
        public IReadOnlyList<ConsumableItem> Consumables => _consumables;

        public void AddConsumable(ConsumableItem item) => _consumables.Add(item);
        public bool RemoveConsumable(ConsumableItem item) => _consumables.Remove(item);

        /// <summary>Combined weight of everything carried - every Weapon in Inventory plus every ConsumableItem in Consumables - the single "item box" budget a ground pickup (e.g. Meat) is checked against, right alongside weapons.</summary>
        public int CurrentCarriedWeight => CurrentInventoryWeight + Consumables.Sum(c => c.Weight);

        /// <summary>Free item-box space left (Inventory + Consumables combined) before InventoryWeightCapacity - what "Pick Up" (see TurnMenuBuilder/Game1) actually checks, not RemainingInventoryWeight (which stays Weapon-only, e.g. for CanCarry).</summary>
        public int RemainingCarryWeight => InventoryWeightCapacity - CurrentCarriedWeight;

        /// <summary>True if there's enough item-box room left (see RemainingCarryWeight) to add `item` on top of everything already carried.</summary>
        public bool CanCarryConsumable(ConsumableItem item) => item != null && item.Weight <= RemainingCarryWeight;

        /// <summary>
        /// Disarm/the "Pick Up" Action, on request ("weapons should count as items... which SHOULD
        /// add that item to the map, which can be picked up by another unit"): true if there's
        /// enough item-box room left to pick a dropped Weapon up off the ground. Deliberately the
        /// same shared RemainingCarryWeight budget CanCarryConsumable already checks, NOT
        /// CanCarry's own Weapon-only RemainingInventoryWeight - a ground pickup always respects
        /// the combined item box, same as Meat does, so a unit stuffed full of consumables can't
        /// also scoop up a dropped weapon for free. TryAddToInventory still re-checks CanCarry
        /// itself when the pickup actually happens, but since RemainingCarryWeight &lt;=
        /// RemainingInventoryWeight always (consumables only ever shrink the shared budget
        /// further), passing this check already guarantees that one will too.
        /// </summary>
        public bool CanCarryWeapon(Weapon item) => item != null && item.Weight <= RemainingCarryWeight;

        /// <summary>Flat AP cost of the "Pick Up" Action (see TurnMenuBuilder/Game1.ExecutePickUp) - picking up whatever dropped item is on this unit's own tile or one tile away.</summary>
        public const int PickUpAPCost = 1;

        private readonly Dictionary<AmmoType, int> _ammo = new Dictionary<AmmoType, int>();

        /// <summary>How many of `type` this unit is carrying. 0 if none.</summary>
        public int GetAmmo(AmmoType type) => _ammo.TryGetValue(type, out int count) ? count : 0;

        public void AddAmmo(AmmoType type, int amount) => _ammo[type] = GetAmmo(type) + amount;

        /// <summary>Spend `amount` of `type` if there's enough. No-op (returns false) otherwise - a Move requiring ammo it doesn't have is simply unusable, same as unaffordable AP/MP.</summary>
        public bool TryConsumeAmmo(AmmoType type, int amount = 1)
        {
            if (GetAmmo(type) < amount)
                return false;

            _ammo[type] -= amount;
            return true;
        }

        /// <summary>
        /// Weapon types this unit is a specialist in, derived from its Class (e.g. any Hunter
        /// is a Dagger specialist) - not set per-instance, so it stays consistent across every
        /// unit of that class regardless of tier. Grants access to a weapon's SpecialistAttacks;
        /// other units can still carry and use the base Attacks of a type they're not specialized in.
        /// </summary>
        public HashSet<WeaponType> WeaponSpecializations => ClassCatalog.GetWeaponSpecializations(Class);

        /// <summary>
        /// Custom spell-card access, overriding the default. Leave null for the default: a hero
        /// (Class != None) casts All cards of its own Class, anything else casts none. Set it to
        /// give a unit specific cards (DeckAccess.Only) and/or several classes' decks.
        /// </summary>
        public List<DeckAccess> CustomDeckAccess { get; set; }

        /// <summary>Every spell-card deck this unit can cast from - see CustomDeckAccess.</summary>
        public IReadOnlyList<DeckAccess> Decks =>
            CustomDeckAccess ?? (Class != HeroClass.None ? new List<DeckAccess> { DeckAccess.All(Class) } : new List<DeckAccess>());

        /// <summary>True if this unit may cast `card` from any of its Decks.</summary>
        public bool CanCastCard(SpellCard card) => Decks.Any(d => d.Allows(card));

        /// <summary>
        /// A "Spellcaster": casts spell cards from something other than exactly its own hero
        /// class's full deck - specific cards only, other classes' cards, or several decks.
        /// A plain Sorcerer hero is not one (its deck already says "Sorcerer").
        /// </summary>
        public bool IsSpellcaster =>
            Decks.Count > 0 && !(Decks.Count == 1 && Decks[0].AllCards && Decks[0].Class == Class);

        /// <summary>Extra Types beyond the automatic ones (e.g. "Beast", "Undead") - for future use.</summary>
        public List<string> ExtraTypes { get; } = new List<string>();

        /// <summary>True for animals/beasts (Type "Beast" - added in each beast's constructor). Beasts can't use item Actions such as Pick Up.</summary>
        public bool IsBeast => ExtraTypes.Contains("Beast");

        /// <summary>Whether this unit can pick items up off the ground at all - never for beasts or non-creatures (Portal).</summary>
        public bool CanPickUpItems => !IsBeast && !ExtraTypes.Contains("Golem") && Race != Race.GenericPortal;

        /// <summary>Every Type this unit counts as: its Race, "Spellcaster" if IsSpellcaster, then ExtraTypes.</summary>
        public List<string> Types
        {
            get
            {
                var types = new List<string> { Race.DisplayName() };
                if (IsSpellcaster)
                    types.Add("Spellcaster");
                types.AddRange(ExtraTypes);
                return types;
            }
        }

        /// <summary>
        /// Every attack this unit can currently perform: every one of its race's innate moves
        /// (RaceAttacks.GetInnateMoves - a list now, not just one, for a summon with a real
        /// multi-move kit like the Dusk Roachlin), plus every attack (and, if specialized in
        /// that weapon's Type, specialist attack) granted by a weapon in its Inventory. Computed
        /// live so picking up/dropping a weapon is reflected immediately.
        /// </summary>
        public List<Move> AvailableMoves => AvailableMovesWithSource.Select(entry => entry.Move).ToList();

        /// <summary>
        /// Every attack this unit can currently perform, paired with the weapon it came from
        /// (null for a racial move) - lets callers work out weapon-switch AP costs.
        /// </summary>
        public IEnumerable<(Move Move, Weapon SourceWeapon)> AvailableMovesWithSource
        {
            get
            {
                foreach (var move in RaceAttacks.GetInnateMoves(Race))
                    yield return (move, null);
                foreach (var weapon in Inventory)
                {
                    foreach (var move in weapon.Attacks)
                        yield return (move, weapon);

                    if (weapon.Type.HasValue && WeaponSpecializations.Contains(weapon.Type.Value))
                    {
                        foreach (var move in weapon.SpecialistAttacks)
                            yield return (move, weapon);
                    }
                }
            }
        }

        /// <summary>
        /// The AP a move actually costs right now: its own APCost, plus 1 if it belongs to a
        /// weapon other than EquippedWeapon (the cost of putting away the current weapon and
        /// drawing that one). Racial moves (sourceWeapon null) never carry this surcharge.
        /// </summary>
        public int GetEffectiveAPCost(Move move, Weapon sourceWeapon)
        {
            bool needsWeaponSwitch = sourceWeapon != null && sourceWeapon != EquippedWeapon;
            return move.APCost + (needsWeaponSwitch ? 1 : 0);
        }

        // Sprite and rendering
        public Texture2D SpriteTexture { get; set; }
        public string SpriteAssetPath { get; set; }

        /// <summary>
        /// Create a new unit. `rank` sets MaxAP/CurrentAP via RankCatalog.GetMaxAP (see UnitRank) -
        /// a required parameter, same as Race/HeroClass, so it can't be forgotten; a non-combatant
        /// Relic (e.g. Portal) still has to pass one even though it's never actually read for it
        /// (IsRelic excludes it from turn order/AP entirely), so Normal is as good a choice as any.
        /// </summary>
        protected BaseUnit(string name, int maxHP, int speed, Race race, HeroClass heroClass, UnitRank rank, Vector2 position = default)
        {
            Name = name;
            MaxHP = maxHP;
            HP = maxHP;
            Speed = speed;
            Race = race;
            Class = heroClass;
            Rank = rank;
            MaxAP = RankCatalog.GetMaxAP(rank);
            CurrentAP = MaxAP;
            ViewRange = RankCatalog.GetViewRange(rank);
            Position = position;
            SpriteAssetPath = "";
        }
 
        /// <summary>
        /// Load the unit's sprite texture.
        /// </summary>
        public virtual void LoadContent(Microsoft.Xna.Framework.Content.ContentManager content, Microsoft.Xna.Framework.Graphics.GraphicsDevice graphicsDevice)
        {
            if (SpriteTexture != null)
                return; // Already loaded
 
            // Try ContentManager first
            if (!string.IsNullOrEmpty(SpriteAssetPath))
            {
                try
                {
                    SpriteTexture = content.Load<Texture2D>(SpriteAssetPath);
                    return;
                }
                catch
                {
                    // Fall through to file loading
                }
            }
 
            // Fallback: Load directly from disk
            try
            {
                string filePath = Path.Combine("Content", SpriteAssetPath + ".png");
                if (File.Exists(filePath))
                {
                    using (var stream = File.OpenRead(filePath))
                    {
                        SpriteTexture = Texture2D.FromStream(graphicsDevice, stream);
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Sprite file not found: {filePath}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load sprite from disk: {ex.Message}");
            }
        }
 
        /// <summary>
        /// Draw the unit at its position.
        /// </summary>
        public virtual void Draw(SpriteBatch spriteBatch, Vector2 screenPos, float scale = 1.0f)
        {
            if (SpriteTexture != null)
            {
                spriteBatch.Draw(SpriteTexture, screenPos, null, Color.White, 0f, 
                               Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }
 
        /// <summary>
        /// Take damage, mitigated by Defense (Sharp/Blunt) or Resistance (Magical/Light) - see
        /// EffectiveDefense/EffectiveResistance for the diminishing-returns formula. Applied
        /// BEFORE that mitigation: a racial vulnerability bonus (see RaceCatalog), if this
        /// unit's Race is vulnerable to damageType specifically (e.g. Lethios + Frost) - so DEF/RES
        /// still mitigates a portion of the inflated amount, rather than being tacked on after.
        /// Hunter's Mark's own bonus (DamageTakenPercentBonus, below) is the one exception -
        /// applied AFTER mitigation instead, on request.
        /// `attacker` is optional (null = unknown/no real attacker, e.g. none of the current
        /// callers happen to omit it, but a future one might) - only read for the guaranteed
        /// racial reaction below, to credit its own Aggro System placement aggro (see
        /// BaseUnit.ApplyAfflictionPlacementAggro); the damage itself never needed an attacker.
        /// Returns every individual term behind the final number (see DamageMitigationBreakdown),
        /// purely for display - on request, so a combat log line can show its own math - callers
        /// that don't care (every one before this request) just discard it like any other
        /// previously-void method call.
        /// </summary>
        /// <summary>
        /// What TakeDamage would deal for `damage` of `damageType` right now - vulnerabilities,
        /// status modifiers, DEF/RES, Marked, damage-taken reduction - without applying anything.
        /// Shields (ShieldPoints) aren't subtracted here; they absorb afterward. Used by the AI to
        /// judge whether a hit would be lethal.
        /// </summary>
        public DamageMitigationBreakdown PreviewDamageTaken(int damage, DamageType damageType)
        {
            var breakdown = new DamageMitigationBreakdown { InputDamage = damage, IsPhysical = damageType.IsPhysical() };

            var racialMods = RaceCatalog.GetModifiers(Race);
            float rawDamage = damage;
            float vulnerabilityPercent = racialMods.DamageVulnerabilities.TryGetValue(damageType, out float racialVulnerability) ? racialVulnerability : 0f;

            if (vulnerabilityPercent > 0f)
            {
                rawDamage *= 1f + vulnerabilityPercent;
                breakdown.VulnerabilityPercent = vulnerabilityPercent;
            }

            // Status-based per-DamageType modifiers (e.g. Wet: Fire -30%, Electric +50%) - same
            // "before mitigation" spot as the racial vulnerability above. Several multiply.
            float statusTypeMultiplier = 1f;
            var modifierSources = new List<string>();
            foreach (var effect in StatusEffects)
            {
                if (effect.DamageTypeTakenModifiers != null && effect.DamageTypeTakenModifiers.TryGetValue(damageType, out float modifier))
                {
                    statusTypeMultiplier *= 1f + modifier;
                    modifierSources.Add(effect.Name);
                }
            }
            if (modifierSources.Count > 0)
            {
                rawDamage *= statusTypeMultiplier;
                breakdown.StatusTypeModifierPercent = statusTypeMultiplier - 1f;
                breakdown.StatusTypeModifierSource = string.Join("/", modifierSources);
            }

            float mitigation = breakdown.IsPhysical ? EffectiveDefense : EffectiveResistance;
            breakdown.MitigationPercent = mitigation;
            float mitigated = rawDamage * (1f - mitigation / 100f);

            // Hunter's Mark (and anything similar in future): bonus damage from EVERY source
            // while active - strongest-wins, same convention EffectiveAccuracy's own
            // AccuracyReductionPercent already uses. On request ("First calculate total damage
            // taking base damage, resistances, etc, then increase that amount by 15%"), applied
            // AFTER mitigation - a deliberate change from the original design (applied BEFORE
            // mitigation, the same spot a racial DamageVulnerability uses above), which let
            // DEF/RES eat into part of the bonus; this way the full 15% always lands on top of
            // whatever the hit would otherwise have dealt, mitigation already included.
            float markedBonus = StatusEffects.Count > 0 ? StatusEffects.Max(e => e.DamageTakenPercentBonus) : 0f;
            if (markedBonus > 0f)
            {
                mitigated *= 1f + markedBonus;
                breakdown.MarkedBonusPercent = markedBonus;
            }

            // Guarded (Guardian Step) and similar: a straight % off everything taken, last.
            float reduction = DamageTakenReduction;
            if (reduction > 0f)
            {
                mitigated *= 1f - reduction;
                breakdown.GuardedReductionPercent = reduction;
            }

            breakdown.FinalDamage = (int)Math.Round(mitigated);
            return breakdown;
        }

        public virtual DamageMitigationBreakdown TakeDamage(int damage, DamageType damageType = DamageType.Sharp, BaseUnit attacker = null)
        {
            var breakdown = PreviewDamageTaken(damage, damageType);
            var racialMods = RaceCatalog.GetModifiers(Race);
            ApplyRawDamage(breakdown.FinalDamage);
            if (!IsAlive)
                CreditKill(attacker); // EXP to the slayer - every damage source with an attacker
            ReactToElementalDamage(damageType);

            // Rage, reworked on request ("it should add the 'Rage' buff to the caster, which
            // increases the caster's STR every time it gets hit, for every % of MAX HP the
            // caster loses"): judgment call on the exact scaling - +1 STR per 5% max HP lost
            // from THIS hit, rounded to the nearest point. Stacks directly into the Rage
            // effect's own StrengthBonus (see StatusEffect.GainsStrengthFromDamageTaken), so it
            // fades with Rage's own remaining duration like any other buff.
            var rageEffect = StatusEffects.FirstOrDefault(e => e.GainsStrengthFromDamageTaken);
            if (rageEffect != null && breakdown.FinalDamage > 0 && EffectiveMaxHP > 0)
            {
                float percentLost = breakdown.FinalDamage / (float)EffectiveMaxHP * 100f;
                int strGain = (int)Math.Round(percentLost / 5f);
                if (strGain > 0)
                    rageEffect.StrengthBonus += strGain;
            }

            // A guaranteed racial reaction to being hit by a specific DamageType (e.g. Roachlin +
            // Light) - unconditional, no roll, independent of whatever InflictsStatusEffect the
            // attacking move itself carries (or doesn't).
            if (racialMods.GuaranteedWeakBlindFrom == damageType)
            {
                ApplyStatusEffect(new StatusEffect
                {
                    Name = "Weak Blind",
                    Type = StatusEffectType.Affliction,
                    AccuracyReductionPercent = 0.40f,
                    Source = attacker,
                });

                // Aggro System: this is still "placing an affliction," same as any other one -
                // on request, this now generates aggro too, even though it's a guaranteed
                // reaction rather than a rolled InflictsStatusEffect.
                if (attacker != null)
                    ApplyAfflictionPlacementAggro(attacker);
            }

            return breakdown;
        }

        /// <summary>
        /// Execute, on request ("simply kill anything at or below 10% of their maximum health"):
        /// an outright kill, bypassing EVERYTHING - DEF/RES, Guarded/Shield Wall's
        /// DamageTakenReductionPercent, Mana Shield's ShieldPoints absorption, all of it. Unlike
        /// ApplyTrueDamage (which still respects a damage-taken reduction), this always zeroes HP
        /// - "simply kill," not "deal damage equal to current HP through the normal pipeline."
        /// </summary>
        public void Kill()
        {
            HP = 0;
            UpdateFaintStatus();
        }

        /// <summary>
        /// Apply damage that bypasses Defense/Resistance entirely (e.g. bleed ticks).
        /// </summary>
        public int ApplyTrueDamage(int damage)
        {
            // True damage skips DEF/RES, but a damage-taken reduction (Guarded) still applies.
            float reduction = DamageTakenReduction;
            if (reduction > 0f && damage > 0)
                damage = (int)Math.Round(damage * (1f - reduction));
            ApplyRawDamage(damage);
            return damage;
        }

        /// <summary>Strongest active StatusEffect.DamageTakenReductionPercent (0 = none), capped at 100%.</summary>
        public float DamageTakenReduction =>
            StatusEffects.Count > 0 ? Math.Min(1f, StatusEffects.Max(e => e.DamageTakenReductionPercent)) : 0f;

        private void ApplyRawDamage(int damage)
        {
            damage = Math.Max(0, damage);

            // Any status effect with an InterruptDamagePercentMaxHP set (e.g. Meditate) is
            // cleared outright - no lock-in - the moment a single hit meets that threshold,
            // before shield absorption even comes into play; that's still "taking the hit."
            if (EffectiveMaxHP > 0)
            {
                foreach (var effect in StatusEffects.Where(e => e.InterruptDamagePercentMaxHP > 0f
                        && damage >= EffectiveMaxHP * e.InterruptDamagePercentMaxHP)
                    .ToList())
                {
                    RemoveStatusEffect(effect.Name);
                }
            }

            if (ShieldPoints > 0)
            {
                int absorbed = Math.Min(ShieldPoints, damage);
                ShieldPoints -= absorbed;
                damage -= absorbed;

                if (ShieldDrainsMana)
                {
                    CurrentMP = Math.Max(0, CurrentMP - absorbed);
                    if (ShieldPoints <= 0)
                        ShieldDrainsMana = false;
                }
            }

            HP = Math.Max(0, HP - damage);
            UpdateFaintStatus();
        }

        /// <summary>
        /// Heal.
        /// </summary>
        public virtual void Heal(int amount)
        {
            HP = Math.Min(EffectiveMaxHP, HP + amount);
            UpdateFaintStatus();
        }

        /// <summary>
        /// Apply this turn's bleed damage (a % of MAX HP), if bleeding. Called automatically
        /// when this unit's turn starts (see TurnSystem). Bypasses Defense/Resistance - bleed
        /// is true damage.
        /// </summary>
        public void ApplyBleedTick()
        {
            if (BleedPercentPerTurn <= 0f)
                return;

            int bleedDamage = (int)Math.Round(EffectiveMaxHP * BleedPercentPerTurn);
            ApplyTrueDamage(bleedDamage);

            // Aggro System: receiving an affliction generates aggro towards whoever inflicted it
            // every time it TICKS, not just when it's placed (see ApplyAfflictionPlacementAggro
            // for the placement half) - BleedSource is null for a bleed with no tracked inflicter
            // (shouldn't happen in practice, but costs nothing to guard).
            if (BleedSource != null)
                AddAggro(BleedSource, 1);
        }

        private void UpdateFaintStatus()
        {
            IsFainted = EffectiveMaxHP > 0 && HP <= EffectiveMaxHP * 0.05f;
        }

        /// <summary>
        /// Check if unit is alive.
        /// </summary>
        public bool IsAlive => HP > 0;
    }
    /// <summary>The three set flight heights (see BaseUnit.FlightLevel).</summary>
    public enum FlightLevel { Grounded = 0, High = 1, Sky = 2 }
}
