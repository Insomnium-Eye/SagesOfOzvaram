using System;
using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Outcome of a Move hitting (or missing) one target - enough detail for the caller to show
    /// a combat log line without re-deriving what happened.
    /// </summary>
    public class AttackOutcome
    {
        public BaseUnit Target { get; set; }
        public bool Hit { get; set; }
        public bool Crit { get; set; }
        public bool Backstab { get; set; }
        public int Damage { get; set; }
        public string StatusApplied { get; set; } // e.g. "Bleeding"/"Stunned", null if none landed
        public int KnockbackTiles { get; set; }    // tiles actually travelled, bounce leg included (may be less than the max if a unit was in the way)
        public int KnockbackBounces { get; set; }  // times it slammed into something solid and bounced back (see Knockback.ApplyPush)
        /// <summary>Units this target was knocked into (damaged, maybe Knocked Down) - empty if none.</summary>
        public List<Knockback.Collision> KnockbackCollisions { get; set; } = new List<Knockback.Collision>();
        /// <summary>The knockback's flight path in world space (start, impact points, landing) for the toss animation; null if not knocked back.</summary>
        public List<Microsoft.Xna.Framework.Vector2> KnockbackPath { get; set; }
        /// <summary>How hard it was knocked back (Major/Severe spin in the air).</summary>
        public StatusRank? KnockbackSeverity { get; set; }
        public bool TargetFainted { get; set; }

        /// <summary>Execute (Move.ExecutesBelowHPPercent): true = this hit killed the target outright via the HP-threshold check, not a damage number.</summary>
        public bool Executed { get; set; }

        /// <summary>Execute: true = the target was above the HP threshold, so the move did nothing at all (distinct from a miss - it connected, the condition just wasn't met).</summary>
        public bool ExecuteFailed { get; set; }

        /// <summary>Counter Stance, on request: set when this outcome's own Target (the one taking damage, not Attacker) had an active Counter Stance buff and struck back reflexively. The Move used for that counter-attack and its own resolved AttackOutcome, so Game1 can animate/log it as a follow-up - AttackResolver has no UI of its own to do that directly. Null/null for a hit that didn't trigger one.</summary>
        public Move CounterAttackMove { get; set; }
        public AttackOutcome CounterAttackOutcome { get; set; }

        /// <summary>Disarm: the Target's own EquippedWeapon, just removed from its Inventory by a successful disarm - Game1.ApplyDisarms turns this into a real Combat.DroppedItem on the ground (AttackResolver has no map/dropped-item state of its own to touch). Null if nothing was disarmed.</summary>
        public Weapon DisarmedWeapon { get; set; }

        /// <summary>Disarm: true = either the STR-based chance roll failed, or the target had no weapon equipped to begin with - distinct from a miss, since the hit itself still landed.</summary>
        public bool DisarmFailed { get; set; }

        /// <summary>Move.TileIgniteChance's roll landed on this hit - Game1.ApplyFireIgnitions turns this into a real Game1.TryIgniteTile call on the Target's own tile (AttackResolver has no map/GrassPatch state of its own to touch directly).</summary>
        public bool IgnitesTargetTile { get; set; }

        /// <summary>True if this hit came from a chain jump (Chain Lightning) rather than the primary target.</summary>
        public bool Chained { get; set; }

        /// <summary>For a multi-hit move (Arcane Barrage): which hit this was, 1-based. 0 = not multi-hit.</summary>
        public int HitNumber { get; set; }

        /// <summary>This hit misfired onto MisfireTile instead of the intended target. Target is whoever was standing there (null if nobody - Game1 then checks the tile for a tree).</summary>
        public bool Misfired { get; set; }
        public (int col, int row)? MisfireTile { get; set; }
        public BaseUnit IntendedTarget { get; set; }

        /// <summary>Set by Game1 when a misfire with no unit on its tile hits a tree there instead.</summary>
        public int StrayTreeDamage { get; set; }

        /// <summary>Whoever got credited with a level-up from this hit (see ResolveAgainst's kill check) - null unless this hit actually killed a Wild-faction unit. Credited to the attacker's Owner if it has one (a summon's kill makes its summoner stronger, not the summon itself), otherwise the attacker directly.</summary>
        public BaseUnit LeveledUpUnit { get; set; }
        /// <summary>Who got EXP for this kill, and how much (null/0 if this hit didn't kill or killed an ally).</summary>
        public BaseUnit ExpCredited { get; set; }
        public int ExpGained { get; set; }

        /// <summary>Every term behind Damage's own number (base/STR/INT/Guarding/specialist) - null if this hit missed. On request, so a combat log line can show its own math - see Move.GetDamageBreakdown.</summary>
        public DamageBreakdown DamageCalc { get; set; }

        /// <summary>Every term behind how Damage became the actual HP lost (racial vulnerability, Marked-style bonus, DEF/RES mitigation) - null if this hit missed. See BaseUnit.TakeDamage's own return value.</summary>
        public DamageMitigationBreakdown Mitigation { get; set; }

        /// <summary>Same as Mitigation, but for a specialist's separate flat bonus-damage hit (e.g. the Cleric's Mace +3 Light) if this move/weapon pairing grants one - null if it doesn't, same as Mitigation if it missed makes no sense to check (a specialist bonus hit never misses on its own, it rides along with the main hit already landing).</summary>
        public DamageMitigationBreakdown BonusMitigation { get; set; }

        /// <summary>Same as BonusMitigation, but for Sanctified Prelude's own bonus LIGHT hit (StatusEffect.EmpowersNextMeleeAttack) - null unless that buff actually fired on this exact hit.</summary>
        public DamageMitigationBreakdown PreludeBonusMitigation { get; set; }

        /// <summary>The SpellCard Sanctified Prelude's empowerment grants to the attacker's hand the moment it fires on this hit (see PreludeBonusMitigation) - null unless that just happened. Game1.ApplyGrantedCards reads this after AttackResolver.Resolve returns and adds it to the attacker's own class hand - AttackResolver itself has no hand/deck state to touch directly.</summary>
        public SpellCard GrantedCard { get; set; }

        /// <summary>The move's own second damage component (Move.SecondaryBaseDamage, e.g. Ice Spike's Sharp), if it has one.</summary>
        public DamageMitigationBreakdown SecondaryMitigation { get; set; }

        /// <summary>Extra hits from ObjectModifiers on the weapon used (e.g. Enchant Weapon's arcane damage), one per modifier that applied.</summary>
        public List<(string ModifierName, int Damage, DamageMitigationBreakdown Mitigation)> ModifierHits { get; } = new List<(string, int, DamageMitigationBreakdown)>();
    }

    /// <summary>
    /// Resolves a chosen Move against its target(s): spends AP/MP, rolls hit/crit, applies
    /// damage/status/knockback/advance, and handles weapon-switch/consumption. Pure game logic -
    /// no rendering or input - callers (e.g. Game1's attack submenu) drive it once a target (or,
    /// for a HitsAllAdjacent move, no target at all) has been confirmed.
    /// </summary>
    public static class AttackResolver
    {
        private static readonly Random Rng = new Random();

        /// <summary>
        /// Resolve `move` (sourced from `sourceWeapon`, null for a racial move) used by
        /// `attacker`. For a single-target move, `primaryTarget` is who it hits; for a
        /// HitsAllAdjacent move (e.g. Sword Spin), primaryTarget is ignored and every living
        /// unit adjacent to the attacker is hit instead; for a HitsRadiusAroundSelf move (e.g.
        /// Flame Burst), primaryTarget is likewise ignored and every living unit within that
        /// radius of the attacker's own position is hit instead; for a HitsCone move (e.g. Frost Blast),
        /// both primaryTarget and aimDirection matter differently - aimDirection is required and
        /// every living unit in that 60-degree cone out to Range is hit (see HexGrid.GetHexesInCone);
        /// for a HitsLine move (e.g. Piercing Shot), primaryTarget is still a normal single-target
        /// pick, but everyone near the straight line from attacker through it (out to Range) is
        /// hit too, not just primaryTarget itself (see PathChecker).
        /// Callers should already have confirmed attacker.GetEffectiveAPCost(move, sourceWeapon)
        /// &lt;= attacker.CurrentAP (and MP cost) before calling - this clamps rather than
        /// validates, so it never goes negative.
        /// </summary>
        public static List<AttackOutcome> Resolve(BaseUnit attacker, BaseUnit primaryTarget, Move move,
            Weapon sourceWeapon, HexGrid grid, Map map, IEnumerable<BaseUnit> allUnits, HexDirection? aimDirection = null,
            (int col, int row)? pathStartHex = null, bool isCounterAttack = false)
        {
            attacker.SpendAP(GetAttackAPCost(attacker, primaryTarget, move, sourceWeapon, grid, map));
            attacker.CurrentMP = Math.Max(0, attacker.CurrentMP - move.MPCost);

            // Callers should already have confirmed there's enough ammo before getting here
            // (see Game1.ConfirmAttackMenuSelection) - this just spends it, 1 per use regardless
            // of how many targets a HitsAllAdjacent/HitsCone move ends up hitting.
            if (move.RequiredAmmoType.HasValue)
                attacker.TryConsumeAmmo(move.RequiredAmmoType.Value);

            // Using a weapon other than the equipped one already paid the +1 AP switch cost
            // (GetEffectiveAPCost) - so drawing it now is "free" and becomes the equipped weapon.
            if (sourceWeapon != null)
                attacker.EquippedWeapon = sourceWeapon;

            var unitsSnapshot = allUnits as IList<BaseUnit> ?? allUnits.ToList();

            var targets = SelectTargets(attacker, primaryTarget, move, sourceWeapon, grid, map, unitsSnapshot, aimDirection, pathStartHex, resolveBodyGuard: true);

            var outcomes = new List<AttackOutcome>();
            if (move.IsMultiHit && targets.Count == 1)
            {
                outcomes.AddRange(ResolveMultiHit(attacker, targets[0], move, sourceWeapon, grid, map, unitsSnapshot));
                targets = new List<BaseUnit>();
            }
            foreach (var target in targets)
                outcomes.Add(ResolveAgainst(attacker, target, move, sourceWeapon, grid, map, unitsSnapshot, isCounterAttack: isCounterAttack));

            if (move.Chains && outcomes.Count == 1 && outcomes[0].Hit)
                outcomes.AddRange(ResolveChain(attacker, outcomes[0].Target, move, sourceWeapon, grid, map, unitsSnapshot));

            // Throw Dagger etc. - consume the weapon AFTER it's done its job this use.
            if (move.ConsumesWeapon && sourceWeapon != null)
                attacker.RemoveFromInventory(sourceWeapon);

            return outcomes;
        }

        /// <summary>
        /// Who `move` would hit if `attacker` used it right now from where it stands - the same
        /// target shapes Resolve uses (cone, radius, line, path, multi-shot...), with no cost
        /// paid, no rolls and no Body Guard swap. One entry per shot (Multi-Shot can repeat a
        /// target). Chains aren't followed. Used by the AI to score options before acting.
        /// </summary>
        public static List<BaseUnit> PreviewTargets(BaseUnit attacker, BaseUnit primaryTarget, Move move,
            Weapon sourceWeapon, HexGrid grid, Map map, IEnumerable<BaseUnit> allUnits, HexDirection? aimDirection = null,
            (int col, int row)? pathStartHex = null)
        {
            var unitsSnapshot = allUnits as IList<BaseUnit> ?? allUnits.ToList();
            return SelectTargets(attacker, primaryTarget, move, sourceWeapon, grid, map, unitsSnapshot, aimDirection, pathStartHex, resolveBodyGuard: false);
        }

        private static List<BaseUnit> SelectTargets(BaseUnit attacker, BaseUnit primaryTarget, Move move, Weapon sourceWeapon,
            HexGrid grid, Map map, IList<BaseUnit> unitsSnapshot, HexDirection? aimDirection, (int col, int row)? pathStartHex, bool resolveBodyGuard)
        {
            List<BaseUnit> targets;
            if (move.HitsPathRadius > 0 && pathStartHex.HasValue)
                targets = GetPathTargets(attacker, pathStartHex.Value, move, sourceWeapon, grid, unitsSnapshot);
            else if (move.HitsCone && aimDirection.HasValue)
                targets = GetConeTargets(attacker, move, sourceWeapon, aimDirection.Value, grid, unitsSnapshot);
            else if (move.HitsAllAdjacent)
                targets = GetAdjacentTargets(attacker, grid, unitsSnapshot);
            else if (move.HitsRadiusAroundSelf > 0)
                targets = GetRadiusAroundSelfTargets(attacker, move, grid, unitsSnapshot);
            else if (move.IsMultiShot)
                targets = GetMultiShotTargets(attacker, primaryTarget, move, grid, unitsSnapshot);
            else if (move.HitsLine)
                targets = PathChecker(attacker, primaryTarget, move, grid, unitsSnapshot);
            else if (move.HitsRadius > 0)
                targets = GetRadiusTargets(attacker, primaryTarget, move, grid, unitsSnapshot);
            else
            {
                // Body Guard, on request: a plain single-target hit aimed at a guarded unit is
                // intercepted by its guard instead - scoped to this one plain shape (not
                // HitsCone/HitsAllAdjacent/HitsRadius*/HitsLine/IsMultiShot), since the request
                // describes a single focused attack and a single traveling projectile, not an
                // AoE blast catching the ward incidentally.
                if (primaryTarget != null && resolveBodyGuard)
                    primaryTarget = ResolveBodyGuardIntercept(primaryTarget, attacker, grid, map, unitsSnapshot);
                targets = primaryTarget != null ? new List<BaseUnit> { primaryTarget } : new List<BaseUnit>();
            }
            targets.RemoveAll(t => Separated(attacker, t, grid));
            return targets;
        }

        /// <summary>
        /// Arena wall (Game1.Arena.cs): true when `from` and `to` are on opposite sides of a
        /// dividing wall, so nothing on one side can reach the other. Null when no wall is up.
        /// </summary>
        public static Func<(int col, int row), (int col, int row), bool> Barrier;

        /// <summary>Copy a kill's EXP credit (BaseUnit.CreditKill) onto the outcome for the combat log.</summary>
        private static void NoteKill(BaseUnit target, AttackOutcome outcome)
        {
            if (target.IsAlive || target.SlainBy == null || outcome.ExpCredited != null)
                return;
            outcome.ExpCredited = target.SlainBy;
            outcome.ExpGained = target.ExpAwarded;
            if (target.LevelsGrantedOnKill > 0)
                outcome.LeveledUpUnit = target.SlainBy;
        }

        /// <summary>True if `a` and `b` stand on opposite sides of the arena wall (see Barrier).</summary>
        public static bool Separated(BaseUnit a, BaseUnit b, HexGrid grid) =>
            Barrier != null && a != null && b != null && Barrier(grid.WorldToHex(a.Position), grid.WorldToHex(b.Position));

        /// <summary>
        /// Body Guard, on request: if `target` currently has a living guard
        /// (StatusEffect.BodyGuardedBy), the guard intercepts a single-target hit aimed at its
        /// ward instead of letting it land - swapping places with the ward outright if
        /// `attacker` is already adjacent ("when that unit is attacked [in melee], the warrior
        /// will SWAP PLACES with the guarded unit, and take the damage instead"), or stepping
        /// into the tile between attacker and ward otherwise ("the warrior will INTERCEPT the
        /// projectile, moving to the tile adjacent to the guarded unit, where the projectile is
        /// traveling"). Both are instant position swaps/snaps, not a real walk (no AP, no
        /// Pathfinder route, no UnitMovement.Enter on the tiles in between) - a reflexive block,
        /// not a deliberate move. Returns the guard as the new target if it intercepted,
        /// otherwise `target` unchanged (no living guard, or - ranged case only - nowhere free
        /// to step into, in which case the hit lands on the ward after all).
        /// </summary>
        private static BaseUnit ResolveBodyGuardIntercept(BaseUnit target, BaseUnit attacker, HexGrid grid, Map map, IList<BaseUnit> allUnits)
        {
            var guardEffect = target.StatusEffects.FirstOrDefault(e => e.BodyGuardedBy != null && e.BodyGuardedBy.IsAlive);
            var guard = guardEffect?.BodyGuardedBy;
            if (guard == null || guard == attacker)
                return target;

            var attackerHex = grid.WorldToHex(attacker.Position);
            var targetHex = grid.WorldToHex(target.Position);

            if (grid.GetDistance(attackerHex.col, attackerHex.row, targetHex.col, targetHex.row) <= 1)
            {
                var targetPos = target.Position;
                target.Position = guard.Position;
                guard.Position = targetPos;
                return guard;
            }

            var guardHex = grid.WorldToHex(guard.Position);
            var interceptDirection = grid.GetDirectionTo(targetHex.col, targetHex.row, attackerHex.col, attackerHex.row);
            var interceptHex = grid.GetNeighborCoords(targetHex.col, targetHex.row, interceptDirection);
            if (interceptHex == guardHex)
                return guard; // already standing right where it would step

            var occupied = allUnits.Where(u => u.IsAlive && u != guard).Select(u => grid.WorldToHex(u.Position)).ToHashSet();
            if (grid.IsInBounds(interceptHex.col, interceptHex.row) && Pathfinder.IsPassable(grid, map, interceptHex.col, interceptHex.row, occupied))
            {
                guard.Position = grid.HexToWorld(interceptHex.col, interceptHex.row);
                return guard;
            }

            return target;
        }

        /// <summary>
        /// Arrow Rain's own target list (on request): targeting is still a normal single-enemy
        /// pick (primaryTarget, same as HitsLine's own "still just pick one target in range"),
        /// but the actual hit-list is every living unit (any team, same "no filter" rule
        /// HitsAllAdjacent/HitsCone already use - this is a ground-zero blast, not a friend-or-foe
        /// check) within Move.HitsRadius hexes of wherever that pick landed, not just the one
        /// originally clicked. The attacker itself is excluded, same convention GetAdjacentTargets
        /// already uses, on the assumption the caster aimed this away from themselves.
        /// </summary>
        private static List<BaseUnit> GetRadiusTargets(BaseUnit attacker, BaseUnit primaryTarget, Move move, HexGrid grid, IList<BaseUnit> allUnits)
        {
            if (primaryTarget == null)
                return new List<BaseUnit>();

            var centerHex = grid.WorldToHex(primaryTarget.Position);
            return allUnits.Where(u => u != attacker && u.IsAlive
                    && grid.GetDistance(centerHex.col, centerHex.row, grid.WorldToHex(u.Position).col, grid.WorldToHex(u.Position).row) <= move.HitsRadius)
                .ToList();
        }

        private static List<BaseUnit> GetAdjacentTargets(BaseUnit attacker, HexGrid grid, IList<BaseUnit> allUnits)
        {
            var attackerHex = grid.WorldToHex(attacker.Position);
            var adjacentHexes = grid.GetNeighbors(attackerHex.col, attackerHex.row).ToHashSet();
            return allUnits.Where(u => u != attacker && u.IsAlive && adjacentHexes.Contains(grid.WorldToHex(u.Position))).ToList();
        }

        /// <summary>
        /// Flame Burst's own target list (on request): no separate target pick at all, same
        /// "just confirm and resolve" shape GetAdjacentTargets already uses - every living unit
        /// (any team, same "no filter" rule HitsAllAdjacent/HitsCone already use) within
        /// Move.HitsRadiusAroundSelf hexes of the ATTACKER's OWN position, attacker excluded.
        /// Distinct from GetRadiusTargets, which is centered on a separately-picked target
        /// (e.g. Arrow Rain) rather than the caster.
        /// </summary>
        private static List<BaseUnit> GetRadiusAroundSelfTargets(BaseUnit attacker, Move move, HexGrid grid, IList<BaseUnit> allUnits)
        {
            var attackerHex = grid.WorldToHex(attacker.Position);
            return allUnits.Where(u => u != attacker && u.IsAlive
                    && grid.GetDistance(attackerHex.col, attackerHex.row, grid.WorldToHex(u.Position).col, grid.WorldToHex(u.Position).row) <= move.HitsRadiusAroundSelf)
                .ToList();
        }

        /// <summary>
        /// Multi-Shot's own target list (on request): 3 total shots, spread across the primary
        /// target plus up to 2 more enemies (a different team than the attacker, via the same
        /// Owner-rooted team check Game1.GetTeamRoot uses) within the move's own Range of the
        /// attacker - closest to the PRIMARY target first (not just closest to the attacker), so
        /// the extra arrows favor whatever's actually clustered around where the shot is aimed,
        /// not some other enemy that merely happens to also be in range. How many distinct
        /// targets end up in range decides the split: 1 found = all 3 shots on it; 2 found = 2
        /// shots on the primary, 1 on the other; 3 (or more - only the 2 closest extras are ever
        /// used) = one shot each. The returned list has one entry PER SHOT (the primary may
        /// appear more than once) - Resolve's own foreach already resolves one outcome per list
        /// entry, so repeating a target here is what makes it take multiple independent hit/
        /// damage rolls rather than needing any special-casing in Resolve itself.
        /// </summary>
        private static List<BaseUnit> GetMultiShotTargets(BaseUnit attacker, BaseUnit primaryTarget, Move move, HexGrid grid, IList<BaseUnit> allUnits)
        {
            if (primaryTarget == null)
                return new List<BaseUnit>();

            var attackerHex = grid.WorldToHex(attacker.Position);
            var primaryHex = grid.WorldToHex(primaryTarget.Position);
            int range = move.GetEffectiveRange(attacker, null);
            BaseUnit attackerTeam = attacker.TeamRoot;

            var extras = allUnits.Where(u => u != attacker && u != primaryTarget && u.IsAlive
                    && u.TeamRoot != attackerTeam
                    && grid.GetDistance(attackerHex.col, attackerHex.row, grid.WorldToHex(u.Position).col, grid.WorldToHex(u.Position).row) <= range)
                .OrderBy(u => grid.GetDistance(primaryHex.col, primaryHex.row, grid.WorldToHex(u.Position).col, grid.WorldToHex(u.Position).row))
                .Take(2)
                .ToList();

            var distinctTargets = new List<BaseUnit> { primaryTarget };
            distinctTargets.AddRange(extras);

            return distinctTargets.Count switch
            {
                1 => new List<BaseUnit> { distinctTargets[0], distinctTargets[0], distinctTargets[0] },
                2 => new List<BaseUnit> { distinctTargets[0], distinctTargets[0], distinctTargets[1] },
                _ => new List<BaseUnit> { distinctTargets[0], distinctTargets[1], distinctTargets[2] },
            };
        }

        /// <summary>
        /// Piercing Shot's own target list ("PathChecker"). Two earlier attempts both reported
        /// wrong, directly: a world-space "thick line" distance-to-segment check (a fixed-radius
        /// tube around the straight line) missed a unit standing no less in the way, then the
        /// exact single-file hex line that replaced it (`HexGrid.GetHexesOnLineThroughTarget`
        /// alone, no width at all) STILL missed one - a single-file line only ever includes ONE
        /// hex per step along the path, so a unit sitting right beside that path (e.g. the
        /// Warrior next to the Cleric, both roughly on the way to the Sorcerer in the report that
        /// caught this) falls just outside it even though the line visibly passes over its tile
        /// too. Fixed by giving the line actual width in HEX terms rather than continuous world
        /// space: the thin single-file path PLUS every one of those hexes' own immediate neighbors
        /// (a one-hex "dilation" of the path) - a corridor three hexes wide along most of its
        /// length instead of one, wide enough to catch a unit standing directly beside the exact
        /// line without reaching far enough to also catch someone merely in the general area.
        /// </summary>
        private static List<BaseUnit> PathChecker(BaseUnit attacker, BaseUnit primaryTarget, Move move, HexGrid grid, IList<BaseUnit> allUnits)
        {
            if (primaryTarget == null)
                return new List<BaseUnit>();

            var attackerHex = grid.WorldToHex(attacker.Position);
            var targetHex = grid.WorldToHex(primaryTarget.Position);
            int range = move.GetEffectiveRange(attacker, null);

            var centerLine = grid.GetHexesOnLineThroughTarget(attackerHex.col, attackerHex.row, targetHex.col, targetHex.row, range);
            var lineHexes = new HashSet<(int col, int row)>(centerLine);
            foreach (var (col, row) in centerLine)
                foreach (var neighbor in grid.GetNeighbors(col, row))
                    lineHexes.Add(neighbor);

            return allUnits.Where(u => u != attacker && u.IsAlive && lineHexes.Contains(grid.WorldToHex(u.Position))).ToList();
        }

        private static List<BaseUnit> GetConeTargets(BaseUnit attacker, Move move, Weapon sourceWeapon, HexDirection direction, HexGrid grid, IList<BaseUnit> allUnits)
        {
            var attackerHex = grid.WorldToHex(attacker.Position);
            int range = move.GetEffectiveRange(attacker, sourceWeapon);
            var coneHexes = grid.GetHexesInCone(attackerHex.col, attackerHex.row, direction, range).ToHashSet();
            return allUnits.Where(u => u != attacker && u.IsAlive && coneHexes.Contains(grid.WorldToHex(u.Position))).ToList();
        }

        /// <summary>
        /// Whirlwind's own target list (Move.HitsPathRadius): every living unit (any team, same
        /// "no filter" rule every other AoE shape uses) within the path's radius of the
        /// straight-line path from `startHex` (where the dash began, by the time this runs the
        /// caster has already arrived at its CURRENT position - see Game1.ExecuteWhirlwind) to
        /// here - the same hex-corridor "dilate the line by its own immediate neighbors" trick
        /// Piercing Shot's own PathChecker uses, just repeated once per radius step instead of
        /// exactly once (radius 1 = PathChecker's own proven 3-hexes-wide corridor). Includes
        /// startHex itself (GetHexesOnLineThroughTarget excludes the origin by construction) so a
        /// unit standing right where the spin began is caught too. Caster excluded.
        ///
        /// The radius used is the GREATER of Move.HitsPathRadius and sourceWeapon's own reach
        /// (the longest Range among its Attacks), on request: "if the warrior has a sword with a
        /// range of 2, the whirlwind should extend its range so that it goes by 2 from the
        /// warrior's path." A normal 1-range weapon (or none equipped) leaves HitsPathRadius
        /// untouched; a longer-reaching one widens the corridor to match, so the spin always
        /// covers at least as far as the weapon itself could actually strike.
        /// </summary>
        private static List<BaseUnit> GetPathTargets(BaseUnit attacker, (int col, int row) startHex, Move move, Weapon sourceWeapon, HexGrid grid, IList<BaseUnit> allUnits)
        {
            var endHex = grid.WorldToHex(attacker.Position);
            int distance = grid.GetDistance(startHex.col, startHex.row, endHex.col, endHex.row);

            var corridor = new HashSet<(int col, int row)> { startHex };
            if (distance > 0)
                corridor.UnionWith(grid.GetHexesOnLineThroughTarget(startHex.col, startHex.row, endHex.col, endHex.row, distance));

            int weaponRange = sourceWeapon != null && sourceWeapon.Attacks.Count > 0 ? sourceWeapon.Attacks.Max(a => a.Range) : 0;
            int radius = Math.Max(move.HitsPathRadius, weaponRange);
            for (int i = 0; i < radius; i++)
                foreach (var hex in corridor.ToList())
                    foreach (var neighbor in grid.GetNeighbors(hex.col, hex.row))
                        corridor.Add(neighbor);

            return allUnits.Where(u => u != attacker && u.IsAlive && corridor.Contains(grid.WorldToHex(u.Position))).ToList();
        }

        /// <summary>Multi-hit: roll how many hits, then resolve each against `target` with its own damage variance roll. Stops once the target is down.</summary>
        private static List<AttackOutcome> ResolveMultiHit(BaseUnit attacker, BaseUnit target, Move move, Weapon sourceWeapon,
            HexGrid grid, Map map, IList<BaseUnit> allUnits)
        {
            var outcomes = new List<AttackOutcome>();
            int hits = Dice.Range(Rng, move.HitCountMin, move.HitCountMax, $"{move.Name} hit count");
            for (int i = 1; i <= hits; i++)
            {
                if (!target.IsAlive || target.IsFainted)
                {
                    GameLogger.Log($"{move.Name}: {target.Name} is down - the remaining {hits - i + 1} fizzle out");
                    break;
                }
                float variance = move.PerHitDamageVariance > 0f
                    ? Dice.Float(Rng, 1f - move.PerHitDamageVariance, 1f + move.PerHitDamageVariance, $"{move.Name} hit {i} damage variance")
                    : 1f;
                AttackOutcome outcome;
                if (move.MisfireChance > 0f && Dice.Chance(Rng, move.MisfireChance, $"{move.Name} hit {i} misfires"))
                {
                    var targetHex = grid.WorldToHex(target.Position);
                    var tiles = grid.GetHexesInRadius(targetHex.col, targetHex.row, move.MisfireRadius)
                        .Where(h => h != targetHex && grid.IsInBounds(h.col, h.row))
                        .ToList();
                    var tile = Dice.Pick(Rng, tiles, $"{move.Name} hit {i} stray landing tile", h => $"({h.col}, {h.row})");
                    var struck = allUnits.FirstOrDefault(u => u.IsAlive && grid.WorldToHex(u.Position) == tile);
                    outcome = struck != null
                        ? ResolveAgainst(attacker, struck, move, sourceWeapon, grid, map, allUnits, variance)
                        : new AttackOutcome();
                    outcome.Misfired = true;
                    outcome.MisfireTile = tile;
                    outcome.IntendedTarget = target;
                }
                else
                {
                    outcome = ResolveAgainst(attacker, target, move, sourceWeapon, grid, map, allUnits, variance);
                }
                outcome.HitNumber = i;
                outcomes.Add(outcome);
            }
            return outcomes;
        }

        /// <summary>
        /// A projectile's explosion (e.g. Fireball): hits each listed unit with `move` - always
        /// lands (no hit roll), damage scaled by that unit's multiplier, and the move's status
        /// rolled at that unit's base chance (100% stays guaranteed; lower chances still scale
        /// with the caster's INT vs the target's RES). No AP/MP is spent here.
        /// </summary>
        /// <param name="center">Blast centre: knockback pushes straight away from it.</param>
        /// <param name="arrivedFrom">The tile the projectile came from - a unit standing ON the centre is pushed onward in the direction of travel.</param>
        public static List<AttackOutcome> ResolveExplosion(BaseUnit attacker, Move move,
            IEnumerable<(BaseUnit Target, float DamageMultiplier, float StatusChance, StatusRank? Knockback)> hits,
            HexGrid grid, Map map, IEnumerable<BaseUnit> allUnits,
            (int col, int row) center, (int col, int row) arrivedFrom)
        {
            var unitsSnapshot = allUnits as IList<BaseUnit> ?? allUnits.ToList();
            var outcomes = new List<AttackOutcome>();
            hits = hits.Where(h => !Separated(attacker, h.Target, grid)).ToList();
            foreach (var (target, multiplier, chance, knockback) in hits)
            {
                if (!target.IsAlive)
                    continue; // e.g. already dropped by an earlier unit being slammed into it
                outcomes.Add(ResolveAgainst(attacker, target, move, null, grid, map, unitsSnapshot,
                    multiplier, unavoidable: true, statusChanceOverride: chance,
                    knockback: knockback.HasValue
                        ? new KnockbackOverride(Knockback.Tiles(knockback.Value), knockback.Value, center, arrivedFrom)
                        : null));
            }
            return outcomes;
        }

        /// <summary>Knockback set by the caller (an explosion) instead of the move: how far, and the point it pushes away from.</summary>
        private sealed record KnockbackOverride(int Tiles, StatusRank Severity, (int col, int row) Origin, (int col, int row) FallbackFrom);

        /// <summary>
        /// Chain Lightning's jumps: rolls ChainJumpsMin..ChainJumpsMax, then each jump strikes a
        /// random living unit (any team, never the attacker, never one already struck) within
        /// ChainRange tiles of the last unit struck, at ChainDamageMultiplier damage. Every jump
        /// is Unavoidable (always hits, ignoring ACC/EVA) but rolls its own crit/status. Stops
        /// early only if no unit is in reach.
        /// </summary>
        private static List<AttackOutcome> ResolveChain(BaseUnit attacker, BaseUnit firstTarget, Move move, Weapon sourceWeapon,
            HexGrid grid, Map map, IList<BaseUnit> allUnits)
        {
            var outcomes = new List<AttackOutcome>();
            var struck = new HashSet<BaseUnit> { firstTarget };
            var current = firstTarget;
            int jumps = Dice.Range(Rng, move.ChainJumpsMin, move.ChainJumpsMax, $"{move.Name} jumps");

            for (int i = 0; i < jumps; i++)
            {
                var fromHex = grid.WorldToHex(current.Position);
                var candidates = allUnits.Where(u => u != attacker && u.IsAlive && !struck.Contains(u) && !Separated(attacker, u, grid)
                        && grid.GetDistance(fromHex.col, fromHex.row, grid.WorldToHex(u.Position).col, grid.WorldToHex(u.Position).row) <= move.ChainRange)
                    .ToList();
                if (candidates.Count == 0)
                    break;

                var next = Dice.Pick(Rng, candidates, $"{move.Name} jump {i + 1} target", u => u.Name);
                struck.Add(next);
                var outcome = ResolveAgainst(attacker, next, move, sourceWeapon, grid, map, allUnits, move.ChainDamageMultiplier, unavoidable: true);
                outcome.Chained = true;
                outcomes.Add(outcome);
                current = next;
            }
            return outcomes;
        }

        /// <summary>How far away a ranged attacker can still be and have Counter Stance leap to meet it, on request: "If taking damage from a RANGED attack within 4 tiles, the warrior leaps towards the attacker."</summary>
        private const int CounterStanceLeapRange = 4;

        /// <summary>Attacker height minus target height (each = its tile's Height + FlightAltitude) - positive when the attacker is above.</summary>
        public static double GetHeightDifference(BaseUnit attacker, BaseUnit target, HexGrid grid, Map map)
        {
            var a = grid.WorldToHex(attacker.Position);
            var t = grid.WorldToHex(target.Position);
            return ((map?.GetTile(a.col, a.row)?.Height ?? 0.0) + attacker.FlightAltitude)
                 - ((map?.GetTile(t.col, t.row)?.Height ?? 0.0) + target.FlightAltitude);
        }

        /// <summary>The AP `move` really costs against `target`: GetEffectiveAPCost, plus 1 per 2 dive steps (Move.GetDiveSteps) for a DiveScaledAPCost move (Precision Strike) when there's a specific target.</summary>
        public static int GetAttackAPCost(BaseUnit attacker, BaseUnit target, Move move, Weapon sourceWeapon, HexGrid grid, Map map)
        {
            int baseCost = attacker.GetEffectiveAPCost(move, sourceWeapon);
            if (!move.DiveScaledAPCost || target == null)
                return baseCost;
            var a = grid.WorldToHex(attacker.Position);
            var t = grid.WorldToHex(target.Position);
            int steps = Move.GetDiveSteps(attacker, target, grid.GetDistance(a.col, a.row, t.col, t.row));
            return baseCost + steps / 2;
        }

        private static AttackOutcome ResolveAgainst(BaseUnit attacker, BaseUnit target, Move move, Weapon sourceWeapon,
            HexGrid grid, Map map, IList<BaseUnit> allUnits, float damageMultiplier = 1f, bool unavoidable = false,
            float? statusChanceOverride = null, KnockbackOverride knockback = null, bool isCounterAttack = false)
        {
            unavoidable |= move.Unavoidable;
            var outcome = new AttackOutcome { Target = target };
            if (target == null || !target.IsAlive)
                return outcome;

            bool isBackstab = Move.IsBackstab(grid, attacker, target);
            outcome.Backstab = isBackstab;

            var attackerHex = grid.WorldToHex(attacker.Position);
            var targetHex = grid.WorldToHex(target.Position);
            int distanceTiles = grid.GetDistance(attackerHex.col, attackerHex.row, targetHex.col, targetHex.row);

            // Height & Flight, on request: a hard gate BEFORE anything else (even Vital
            // Shot/Unavoidable) - if the move's own height reach band doesn't overlap the
            // target's own height span at all, it simply can't reach it, full stop. Each unit's
            // own actual height is its tile's Height plus its own FlightAltitude (0 for every
            // grounded/non-flying unit, so this collapses to tile height alone until Flight is
            // actually in use - see BaseUnit.FlightAltitude).
            double attackerHeight = (map?.GetTile(attackerHex.col, attackerHex.row)?.Height ?? 0.0) + attacker.FlightAltitude;
            double targetHeight = (map?.GetTile(targetHex.col, targetHex.row)?.Height ?? 0.0) + target.FlightAltitude;
            // Flight levels (on request): for a single-target move with no explicit height reach,
            // flying height is handled as extra distance (1 tile per level - see
            // Move.GetTargetingDistance) instead of raw height units, so only terrain height
            // goes through the reach-band check. AoE moves and explicit overrides (Precision
            // Strike can't dive upward) keep the full height check.
            bool levelsAsDistance = move.RequiresTarget && !move.HeightReachAboveSelf.HasValue && !move.HeightReachBelowSelf.HasValue;
            double bandAttacker = levelsAsDistance ? attackerHeight - attacker.FlightAltitude : attackerHeight;
            double bandTarget = levelsAsDistance ? targetHeight - target.FlightAltitude : targetHeight;
            double targetSpanMin = bandTarget;
            double targetSpanMax = bandTarget + target.HeightUnits;
            double attackerReachMin = bandAttacker - move.ResolvedHeightReachBelow;
            double attackerReachMax = bandAttacker + move.ResolvedHeightReachAbove;
            if (attackerReachMax < targetSpanMin || attackerReachMin > targetSpanMax)
            {
                GameLogger.Log($"[roll] {attacker.Name} {move.Name} can't reach {target.Name}: out of height reach");
                return outcome; // out of height reach - a hard miss, nothing else happens
            }
            int levelGap = Move.GetFlightLevelGap(attacker, target);
            if (levelsAsDistance && levelGap > 0 && distanceTiles + levelGap > move.GetEffectiveRange(attacker, sourceWeapon))
            {
                GameLogger.Log($"[roll] {attacker.Name} {move.Name} can't reach {target.Name}: {distanceTiles} tiles + {levelGap} flight levels is beyond range");
                return outcome;
            }
            double heightDifference = attackerHeight - targetHeight;
            // Dive damage (Precision Strike): scales with how far above the target the attacker is.
            damageMultiplier *= move.GetHeightDamageMultiplier(attacker, target, distanceTiles);

            // Vital Shot, on request: the attacker's NEXT attack (the first ResolveAgainst call
            // this matches) is a guaranteed hit AND a guaranteed crit, ignoring the move's own
            // BaseAccuracy/CritChance/backstab roll entirely - consumed immediately so it can
            // never apply to more than one resolved hit, even from a multi-target move like
            // Multi-Shot (only its first-resolved shot gets the guarantee).
            var vitalShot = attacker.StatusEffects.FirstOrDefault(e => e.GuaranteesNextAttackCritAndHit);
            bool guaranteedHitAndCrit = vitalShot != null;
            if (guaranteedHitAndCrit)
                attacker.RemoveStatusEffect(vitalShot.Name);

            // Unavoidable (e.g. Chain Lightning's arcs): always hits, ignoring ACC/EVA.
            if (guaranteedHitAndCrit)
                GameLogger.Log($"[roll] {attacker.Name} {move.Name} hits {target.Name}: no roll - Vital Shot guarantees a hit and a crit");
            else if (unavoidable)
                GameLogger.Log($"[roll] {attacker.Name} {move.Name} hits {target.Name}: no roll - Unavoidable");

            if (!guaranteedHitAndCrit && !unavoidable)
            {
                float hitChance = move.GetHitChance(attacker, target, sourceWeapon, distanceTiles, heightDifference);
                if (!Dice.Chance(Rng, hitChance, $"{attacker.Name} {move.Name} hits {target.Name}"))
                {
                    // Aggro System (reworked, on request): a miss deals 0% damage, so it generates
                    // no aggro at all now - only actually taking damage does (see ApplyDamageAggro
                    // below). This is a deliberate change from the old flat "+5 just for being
                    // attacked, hit or miss" rule.
                    return outcome; // miss - nothing else happens
                }
            }

            outcome.Hit = true;

            // Disarm, reworked on request ("cause the target to drop whatever weapon they have
            // equipped... only if the target's STR is lower than the caster, should it be
            // guaranteed. If the STR is equal, there should be a 95% chance... the higher the
            // target's STR is over the caster's, the chance goes lower... 20 or more, the chance
            // should be 1%, and then remain at 1%"): a chance roll, not a damage formula - linear
            // from 95% at equal STR down to 1% at a 20-point (or greater) STR deficit, guaranteed
            // below that. No weapon equipped at all is an automatic failure, same message as a
            // failed roll - either way, nothing to disarm.
            if (move.DisarmsOnHit)
            {
                var weaponToDisarm = target.EquippedWeapon;
                int strDiff = weaponToDisarm != null ? target.EffectiveStrength - attacker.EffectiveStrength : 0;
                float disarmChance = strDiff < 0 ? 1f : strDiff == 0 ? 0.95f : 0.95f - Math.Min(strDiff, 20) / 20f * 0.94f;

                if (weaponToDisarm == null || !Dice.Chance(Rng, disarmChance, $"{attacker.Name} {move.Name} disarms {target.Name}"))
                {
                    outcome.DisarmFailed = true;
                    return outcome;
                }

                target.RemoveFromInventory(weaponToDisarm);
                outcome.DisarmedWeapon = weaponToDisarm;
                target.ApplyAfflictionPlacementAggro(attacker);
                return outcome;
            }

            // Execute, on request: a binary HP-threshold check, not a damage formula - either the
            // target dies outright (BaseUnit.Kill, bypassing DEF/RES/Guarded/Shield Wall/Mana
            // Shield entirely - "simply kill") or the whole move fails with no effect at all.
            // Still runs the normal aggro/fainted/leveling side effects a real kill would, just
            // without ever touching GetDamageBreakdown/TakeDamage/crit - there's no number here.
            if (move.ExecutesBelowHPPercent > 0f)
            {
                bool executes = target.EffectiveMaxHP > 0 && target.HP <= target.EffectiveMaxHP * move.ExecutesBelowHPPercent;
                if (!executes)
                {
                    outcome.ExecuteFailed = true;
                    return outcome;
                }

                int killDamage = target.HP;
                target.Kill();
                outcome.Executed = true;
                outcome.Damage = killDamage;
                target.ApplyDamageAggro(attacker, outcome.Damage);
                outcome.TargetFainted = target.IsFainted;
                target.CreditKill(attacker);
                NoteKill(target, outcome);
                return outcome;
            }

            bool crit = guaranteedHitAndCrit || move.IsGuaranteedCrit(isBackstab)
                || Dice.Chance(Rng, move.CritChance, $"{attacker.Name} {move.Name} crits {target.Name}");
            outcome.Crit = crit;

            var damageCalc = move.GetDamageBreakdown(attacker, target, sourceWeapon);
            int damage = damageCalc.Total;
            if (crit)
                damage = (int)Math.Round(damage * move.CritMultiplier);
            if (damageMultiplier != 1f)
                damage = Math.Max(1, (int)Math.Round(damage * damageMultiplier));

            // Sunflare Blessing (and anything similar in future): a per-DamageType dealt bonus on
            // the ATTACKER's own buffs (e.g. +Fire%), the dealing-side mirror of
            // StatusEffect.DamageTypeTakenModifiers - applied to the main hit before the
            // target's own TakeDamage, so DEF/RES/vulnerabilities on the target side still apply
            // normally on top. Several such buffs multiply together.
            float dealtMultiplier = 1f;
            foreach (var effect in attacker.StatusEffects)
            {
                if (effect.DamageTypeDealtModifiers != null && effect.DamageTypeDealtModifiers.TryGetValue(move.DamageType, out float dealtModifier))
                    dealtMultiplier *= 1f + dealtModifier;
            }
            if (dealtMultiplier != 1f)
                damage = Math.Max(1, (int)Math.Round(damage * dealtMultiplier));

            outcome.Damage = damage;
            outcome.DamageCalc = damageCalc;

            outcome.Mitigation = target.TakeDamage(damage, move.DamageType, attacker);

            // A specialist's bonus flat damage (possibly a different DamageType, e.g. the
            // Cleric's +3 Light on Mace Bash) is mitigated separately from the main hit, but
            // still counts toward the SAME aggro band as the main hit - one hit, one band, not two.
            var (bonusDamage, bonusDamageType) = move.GetSpecialistBonusDamage(attacker, sourceWeapon);
            if (bonusDamage > 0)
            {
                outcome.BonusMitigation = target.TakeDamage(bonusDamage, bonusDamageType, attacker);
                outcome.Damage += bonusDamage;
            }

            // ObjectModifiers on the weapon used (e.g. Enchant Weapon: physical hits also deal
            // arcane Magical damage scaled by the ENCHANTER's INT) - each its own RES-mitigated hit.
            if (sourceWeapon != null && target.IsAlive)
            {
                foreach (var modifier in sourceWeapon.Modifiers)
                {
                    int extra = modifier.GetOnHitDamage(move);
                    if (extra <= 0 || !target.IsAlive)
                        continue;
                    var mitigation = target.TakeDamage(extra, modifier.OnHitDamageType, attacker);
                    outcome.ModifierHits.Add((modifier.Name, extra, mitigation));
                    outcome.Damage += extra;
                }

                // Buffs on the ATTACKER that imbue whatever weapon it swings (e.g. Blessed: +5 Light).
                foreach (var effect in attacker.StatusEffects.Where(e => e.WeaponOnHitFlatDamage > 0).ToList())
                {
                    if (!target.IsAlive)
                        break;
                    var mitigation = target.TakeDamage(effect.WeaponOnHitFlatDamage, effect.WeaponOnHitDamageType, attacker);
                    outcome.ModifierHits.Add((effect.Name, effect.WeaponOnHitFlatDamage, mitigation));
                    outcome.Damage += effect.WeaponOnHitFlatDamage;
                }
            }

            // A move's own second damage component (e.g. Ice Spike: Frost main hit + a little
            // Sharp) - mitigated separately by its own type, crits like the main hit.
            if (move.HasSecondaryDamage && target.IsAlive)
            {
                int secondary = move.GetSecondaryDamage(attacker);
                if (crit)
                    secondary = (int)Math.Round(secondary * move.CritMultiplier);
                if (damageMultiplier != 1f)
                    secondary = (int)Math.Round(secondary * damageMultiplier);
                if (secondary > 0)
                {
                    outcome.SecondaryMitigation = target.TakeDamage(secondary, move.SecondaryDamageType, attacker);
                    outcome.Damage += secondary;
                }
            }

            // Sanctified Prelude, on request: the caster's NEXT MELEE attack to land (move.
            // AttackType == Melee - NOT a range check; "Melee hits aren't necessarily 1 or less
            // in range... Attacks themselves should have the type 'Melee' or 'Ranged'" - see
            // AttackType's own doc comment for why range alone would be wrong here, e.g. the
            // Cleric's own Mace Bash) gets a bonus flat LIGHT hit (mitigated separately, same
            // shape as a specialist's own bonus hit above) AND grants a Sanctified Strike card to
            // the caster's hand (outcome.GrantedCard - Game1.ApplyGrantedCards does the actual
            // grant, AttackResolver itself has no hand/deck state to touch). Both consumed
            // together, the instant this fires, so a second melee hit before the buff's own
            // duration runs out does neither again.
            if (move.AttackType == AttackType.Melee)
            {
                var prelude = attacker.StatusEffects.FirstOrDefault(e => e.EmpowersNextMeleeAttack);
                if (prelude != null)
                {
                    int preludeBonus = prelude.NextMeleeAttackBonusDamage
                        + (prelude.NextMeleeAttackBonusIntDivisor > 0f ? (int)(attacker.EffectiveIntelligence / prelude.NextMeleeAttackBonusIntDivisor) : 0);
                    outcome.PreludeBonusMitigation = target.TakeDamage(preludeBonus, DamageType.Light, attacker);
                    outcome.Damage += preludeBonus;
                    outcome.GrantedCard = SpellCatalog.SanctifiedStrike;
                    prelude.EmpowersNextMeleeAttack = false;
                }
            }

            // Aggro System (reworked, on request): taking damage raises the target's aggro
            // toward the attacker (banded by % of the target's own max HP - see
            // BaseUnit.GetDamageAggroBand), and dealing damage symmetrically lowers the
            // attacker's own aggro toward the target by that same band.
            target.ApplyDamageAggro(attacker, outcome.Damage);

            outcome.TargetFainted = target.IsFainted;

            // Leveling: BaseUnit.TakeDamage already credited the slayer's EXP - note it for the log.
            NoteKill(target, outcome);

            // A status the target currently can't receive (e.g. Burning on a Wet unit) doesn't
            // land at all - no log line, no placement aggro.
            // Each status is rolled independently: the main one, then SecondaryStatusEffect.
            foreach (var (status, chance) in new[] { (move.InflictsStatusEffect, statusChanceOverride.HasValue
                ? Move.GetStatusEffectChance(attacker, target, statusChanceOverride.Value, move.DamageType)
                : move.GetStatusEffectChance(attacker, target)), (move.SecondaryStatusEffect, move.GetSecondaryStatusEffectChance(attacker, target)) })
            {
                if (status == null || !target.IsAlive)
                    continue;
                string inflictedFamily = StatusEffect.TryParseTieredName(status, out _, out var tieredFamily) ? tieredFamily : status;
                if (target.IsFamilyBlocked(inflictedFamily)
                    || !Dice.Chance(Rng, chance, $"{move.Name} inflicts {status} on {target.Name}"))
                    continue;

                InflictMoveStatusEffect(attacker, target, move, status);
                outcome.StatusApplied = outcome.StatusApplied != null ? outcome.StatusApplied + ", " + status : status;
                // Aggro System: placing an affliction reduces 1 aggro from the target (and
                // generates 1 toward the attacker) - see ApplyAfflictionPlacementAggro.
                target.ApplyAfflictionPlacementAggro(attacker);
            }

            if (target.IsAlive && move.TileIgniteChance > 0f
                && Dice.Chance(Rng, move.TileIgniteChance, $"{move.Name} ignites {target.Name}'s tile"))
            {
                outcome.IgnitesTargetTile = true;
            }

            if (target.IsAlive && Dice.Chance(Rng, move.GetKnockdownChance(attacker, target), $"{move.Name} knocks down {target.Name}"))
            {
                target.ApplyKnockdown(move.KnockdownStandUpAPCost);
                outcome.StatusApplied = outcome.StatusApplied != null ? outcome.StatusApplied + ", Knocked Down" : "Knocked Down";
                target.ApplyAfflictionPlacementAggro(attacker); // Knocked Down counts as an affliction placement too
            }

            if (target.IsAlive || knockback == null)
            {
                var push = ApplyKnockback(attacker, target, move, damage, grid, map, allUnits, knockback);
                if (push != null)
                {
                    outcome.KnockbackTiles = push.Value.Result.TilesTravelled;
                    outcome.KnockbackBounces = push.Value.Result.Bounces;
                    outcome.KnockbackCollisions = push.Value.Result.Collisions;
                    outcome.KnockbackPath = push.Value.Result.Path;
                    outcome.KnockbackSeverity = push.Value.Severity;

                    // Grab, on request: "if the ossuary is stunned, slept, or knocked back, it
                    // should let go immediately... the momentum causes it to lose its grip" -
                    // unlike the general flying-grounding rule (Stun/Sleep/Knocked Down only),
                    // this trigger list also includes Knocked Back. A no-op if `target` (the one
                    // just pushed) isn't actually holding anyone.
                    target.ForceDropGrabbedTarget();
                }
            }

            if (move.AttackerAdvanceTiles > 0)
                ApplyAdvance(attacker, target, move, grid, map, allUnits);

            // Counter Stance, on request: "if taking damage from a MELEE source, attacks with
            // equipped weapon, with a slight STR bonus; if taking damage from a RANGED attack
            // within 4 tiles, the warrior leaps towards the attacker, and attacks with weapon,
            // with a slight STR [bonus]." isCounterAttack guards the counter-attack ITSELF from
            // triggering a further counter (two Countering units trading hits would otherwise
            // ping-pong forever) - at most one retaliation per hit, ever. Positions/distance are
            // read fresh here, AFTER this hit's own knockback/advance above have already moved
            // people, so the leap check always reflects where everyone actually ended up.
            if (!isCounterAttack && outcome.Damage > 0 && target.IsAlive && attacker != null && attacker.IsAlive && attacker != target)
            {
                var counterStance = target.StatusEffects.FirstOrDefault(e => e.IsCounterStance);
                if (counterStance != null)
                {
                    var atkHex = grid.WorldToHex(attacker.Position);
                    var defHex = grid.WorldToHex(target.Position);
                    int dist = grid.GetDistance(defHex.col, defHex.row, atkHex.col, atkHex.row);

                    bool withinReach = move.AttackType == AttackType.Melee || dist <= CounterStanceLeapRange;
                    if (withinReach)
                    {
                        if (move.AttackType != AttackType.Melee && dist > 1)
                        {
                            var leap = new Move("Counter Stance Leap", "", apCost: 0, mpCost: 0, range: 1,
                                baseAccuracy: 1f, baseDamage: 0, attackerAdvanceTiles: dist - 1) { AttackType = AttackType.Melee };
                            ApplyAdvance(target, attacker, leap, grid, map, allUnits);
                        }

                        var counterMove = new Move("Counter Stance", "A reflexive strike.",
                            apCost: 0, mpCost: 0, range: 1, baseAccuracy: 0.9f, baseDamage: 0,
                            strengthDivisor: 8f, weaponDamagePercent: 1f, damageType: DamageType.Sharp)
                            { AttackType = AttackType.Melee };

                        var counterOutcomes = Resolve(target, attacker, counterMove, target.EquippedWeapon, grid, map, allUnits, isCounterAttack: true);
                        if (counterOutcomes.Count > 0)
                        {
                            outcome.CounterAttackMove = counterMove;
                            outcome.CounterAttackOutcome = counterOutcomes[0];
                        }
                    }
                }
            }

            return outcome;
        }

        private static void InflictMoveStatusEffect(BaseUnit attacker, BaseUnit target, Move move, string status)
        {
            // Tiered Frostbite ("Weak Frostbite", "Moderate Frostbite", ...) - see StatusEffect.ApplyOrRefreshFrostbite.
            if (StatusEffect.TryParseTieredName(status, out var frostRank, out var frostFamily) && frostFamily == StatusEffect.FrostbiteFamily)
            {
                StatusEffect.ApplyOrRefreshFrostbite(target, frostRank, move.StatusDurationTurns, attacker);
                return;
            }

            switch (status)
            {
                case "Snared":
                    // Take the longer of this and any Snare already active, same reasoning as
                    // Stunned below. RestrictsActions is deliberately left false - Snared only
                    // removes the Move option (see Combat.TurnMenuBuilder/StatusEffect.PreventsMovement),
                    // everything else on the turn menu still works.
                    int snareTurns = Math.Max(target.GetStatusEffectTurnsRemaining("Snared"), move.StatusDurationTurns);
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Snared",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = snareTurns,
                        PreventsMovement = true,
                        Source = attacker,
                    });
                    break;
                case "Bleeding":
                    // Take the stronger of any existing bleed and this hit's rank - a weaker
                    // follow-up hit shouldn't downgrade a bleed a harder hit already applied.
                    // Whoever lands the hit that WINS that comparison is credited as the
                    // BleedSource (Aggro System: a bleed generates aggro toward its inflicter
                    // every turn it ticks, not just when placed) - a weaker follow-up that loses
                    // the comparison doesn't steal credit for a harder bleed it didn't cause.
                    float newPercent = BleedEffect.GetPercent(move.BleedRank ?? StatusRank.Weak);
                    if (newPercent >= target.BleedPercentPerTurn)
                        target.BleedSource = attacker;
                    target.BleedPercentPerTurn = Math.Max(target.BleedPercentPerTurn, newPercent);
                    break;
                case "Stunned":
                    // Take the longer of this and any Stun already active, rather than shortening
                    // one a harder hit already applied.
                    int turns = Math.Max(target.GetStatusEffectTurnsRemaining("Stunned"), move.StatusDurationTurns);
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Stunned",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = turns,
                        RestrictsActions = true,
                        EndEffectLabel = "Break Stun",
                        EndEffectAPCost = BaseUnit.StunBreakAPCost,
                        Source = attacker,
                    });
                    break;
                case StatusEffect.SilencedName:
                    // Duration comes from the source (the move). Re-silencing restarts it.
                    target.ApplyStatusEffect(StatusEffect.CreateSilenced(attacker,
                        move.StatusRollingDuration ?? RollingDuration.Fixed(Math.Max(1, move.StatusDurationTurns))));
                    break;
                case StatusEffect.IceNovaName:
                    // Re-casting refreshes it (ApplyStatusEffect replaces by name), never shortens it.
                    target.ApplyStatusEffect(StatusEffect.CreateIceNova(
                        Math.Max(target.GetStatusEffectTurnsRemaining(StatusEffect.IceNovaName), move.StatusDurationTurns), attacker));
                    break;
                case "Slowed":
                    target.ApplySpeedReduction(move.SpeedReductionPercent, move.StatusDurationTurns);
                    break;
                case "Marked":
                    // Take the longer of this and any Mark already active, same reasoning as
                    // Snared/Stunned above - a follow-up Hunter's Mark shouldn't shorten one
                    // already ticking. See StatusEffect.DamageTakenPercentBonus/BaseUnit.TakeDamage.
                    // 15%, on request (lowered from an original 25%, applied before DEF/RES
                    // mitigation - that whole calculation was reworked at the same time, see
                    // TakeDamage's own doc comment on why it moved to after mitigation instead).
                    int markTurns = Math.Max(target.GetStatusEffectTurnsRemaining("Marked"), move.StatusDurationTurns);
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Marked",
                        Type = StatusEffectType.Affliction,
                        TurnsRemaining = markTurns,
                        DamageTakenPercentBonus = 0.15f,
                        Source = attacker,
                    });
                    break;
                case "Poisoned":
                    // On request ("Poison should deal damage at the end of the unit's turn, as
                    // in, if the cleric is poisoned, it should deal damage at the end of ITS
                    // turn") - same EndOfTurn/AffectedUnitsTurn shape Weak Bleed already uses
                    // (TurnSystem.DispatchTimedEffects), so it ticks at the end of the POISONED
                    // unit's own turn specifically, not the caster's, and already generates 1
                    // aggro toward Source per tick for free (the same generic crediting Weak
                    // Bleed's own tick gets - nothing Poison-specific needed for that). 5% max HP
                    // per tick, a judgment call matching Weak Bleed's own rate (no number was
                    // specified) - true damage, bypassing Defense/Resistance, same as any other
                    // DamagePercentMaxHPPerTick effect. Take the longer of this and any Poison
                    // already active, same refresh rule every other duration-based affliction here
                    // already follows.
                    int poisonTurns = Math.Max(target.GetStatusEffectTurnsRemaining("Poisoned"), move.StatusDurationTurns);
                    target.ApplyStatusEffect(new StatusEffect
                    {
                        Name = "Poisoned",
                        Type = StatusEffectType.Affliction,
                        Timing = StatusEffectTiming.EndOfTurn,
                        TurnTrigger = StatusEffectTurnTrigger.AffectedUnitsTurn,
                        TurnsRemaining = poisonTurns,
                        DamagePercentMaxHPPerTick = 0.05f,
                        Source = attacker,
                    });
                    break;
                case "Minor Burning":
                case "Moderate Burning":
                case "Major Burning":
                case "Severe Burning":
                    StatusEffect.TryParseTieredName(status, out var burnRank, out _);
                    StatusEffect.ApplyOrRefreshBurning(target, move.StatusDurationTurns, attacker, burnRank);
                    break;
                case "Weak Burning":
                    // Burning (on request): a flat-damage DOT that starts at Weak and escalates a
                    // tier every 3 of the victim's own turns; duration comes from the move
                    // (StatusDurationTurns, e.g. Flame Burst 5). A hit on an already-burning unit
                    // only resets the duration - see StatusEffect.ApplyOrRefreshBurning.
                    StatusEffect.ApplyOrRefreshBurning(target, move.StatusDurationTurns, attacker);
                    break;
            }
        }

        /// <summary>
        /// Push the target away from the attacker (or from an explosion's centre, see
        /// KnockbackOverride) in a straight line, stopping early if it'd leave the map or land on
        /// an obstacle/another unit.
        /// </summary>
        private static (Knockback.PushResult Result, StatusRank Severity)? ApplyKnockback(BaseUnit attacker, BaseUnit target, Move move, int damageDealt,
            HexGrid grid, Map map, IList<BaseUnit> allUnits, KnockbackOverride knockback = null)
        {
            int tiles = knockback?.Tiles ?? move.GetKnockbackTiles(damageDealt);
            if (tiles <= 0)
                return null;

            var targetHex = grid.WorldToHex(target.Position);
            var originHex = knockback?.Origin ?? grid.WorldToHex(attacker.Position);
            var direction = originHex == targetHex && knockback != null
                ? grid.GetDirectionTo(knockback.FallbackFrom.col, knockback.FallbackFrom.row, originHex.col, originHex.row)
                : grid.GetDirectionTo(originHex.col, originHex.row, targetHex.col, targetHex.row);
            var severity = knockback?.Severity ?? Knockback.SeverityForTiles(tiles);

            var result = Knockback.ApplyPush(attacker, target, direction, tiles, severity, grid, map, allUnits);
            return (result, severity);
        }

        /// <summary>Move the attacker toward the target (e.g. Sword Pierce's thrust), stopping before the target's own tile or at the first obstacle.</summary>
        private static void ApplyAdvance(BaseUnit attacker, BaseUnit target, Move move, HexGrid grid, Map map, IList<BaseUnit> allUnits)
        {
            var attackerHex = grid.WorldToHex(attacker.Position);
            var targetHex = grid.WorldToHex(target.Position);
            var direction = grid.GetDirectionTo(attackerHex.col, attackerHex.row, targetHex.col, targetHex.row);
            var occupied = allUnits.Where(u => u != attacker).Select(u => grid.WorldToHex(u.Position)).ToHashSet();

            var current = attackerHex;
            for (int i = 0; i < move.AttackerAdvanceTiles; i++)
            {
                var next = grid.GetNeighborCoords(current.col, current.row, direction);
                if (!Pathfinder.IsPassable(grid, map, next.col, next.row, occupied))
                    break;

                current = next;
                attacker.Position = grid.HexToWorld(current.col, current.row);
                if (UnitMovement.Enter(attacker, current, MovementKind.Advance))
                    break; // movement rule: a trap/beam on the way can stop the thrust there
            }

            attacker.Position = grid.HexToWorld(current.col, current.row);
        }
    }
}
