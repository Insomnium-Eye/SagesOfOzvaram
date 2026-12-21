using System.Collections.Generic;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Knockback severity, on the same Weak..Severe scale as afflictions (StatusRank): how far a
    /// hit sends a unit flying. Fixed tile counts for now (may become dynamic later):
    /// Weak 1, Minor 2, Moderate 4, Major 6, Severe 10.
    ///
    /// Bounce rule (ApplyPush): a unit pushed into something solid - a wall/impassable terrain,
    /// a blocking object such as a tree, the map edge, or ANOTHER UNIT - bounces off it and
    /// travels back the other way for (tiles still left - 1). Tiles already travelled count
    /// toward the total. E.g. 6 tiles with a wall 2 tiles away: 2 tiles in, hits the wall
    /// (4 left - 1), 3 tiles back.
    ///
    /// A unit that gets slammed into takes CollisionDamage(severity) Blunt damage (through the
    /// normal TakeDamage, so DEF applies) and rolls KnockdownChance(severity) to be Knocked Down.
    /// The pushed unit itself takes nothing extra.
    /// </summary>
    public static class Knockback
    {
        public static int Tiles(StatusRank severity) => severity switch
        {
            StatusRank.Weak => 1,
            StatusRank.Minor => 2,
            StatusRank.Moderate => 4,
            StatusRank.Major => 6,
            StatusRank.Severe => 10,
            _ => 0,
        };

        /// <summary>Severity of a push given only its tile count (older moves that set raw tiles): nearest band at or below.</summary>
        public static StatusRank SeverityForTiles(int tiles) =>
            tiles >= 10 ? StatusRank.Severe : tiles >= 6 ? StatusRank.Major : tiles >= 4 ? StatusRank.Moderate
            : tiles >= 2 ? StatusRank.Minor : StatusRank.Weak;

        /// <summary>Blunt damage a unit takes when another unit is knocked into it: the severity's tile count (Major 6, Severe 10).</summary>
        public static int CollisionDamage(StatusRank severity) => Tiles(severity);

        /// <summary>Chance a unit that gets slammed into is Knocked Down.</summary>
        public static float KnockdownChance(StatusRank severity) => severity switch
        {
            StatusRank.Weak => 0.10f,
            StatusRank.Minor => 0.20f,
            StatusRank.Moderate => 0.35f,
            StatusRank.Major => 0.50f,
            StatusRank.Severe => 0.75f,
            _ => 0f,
        };

        /// <summary>AP a unit knocked down by a collision must spend to stand up.</summary>
        public const int CollisionStandUpAPCost = 1;

        /// <summary>A unit the pushed unit slammed into, and what it suffered.</summary>
        public sealed class Collision
        {
            public BaseUnit Victim;
            public int Damage;
            public bool KnockedDown;
            public bool Fainted;
            /// <summary>Index into PushResult.Path of the moment of impact (for timing the victim's flinch).</summary>
            public int ImpactPathIndex;
        }

        /// <summary>Result of a push: tiles actually travelled (both legs), how many times it bounced, and any units it hit.</summary>
        /// <remarks>
        /// Path is the flight in world space for the toss animation (Game1.StartKnockbackTosses):
        /// the start, every impact point (the edge between the unit's tile and whatever it hit),
        /// and the landing tile. Each consecutive pair is one arc.
        /// </remarks>
        public sealed record PushResult(int TilesTravelled, int Bounces, List<Collision> Collisions,
            List<Microsoft.Xna.Framework.Vector2> Path);

        private static readonly System.Random Rng = new System.Random();

        /// <summary>
        /// Pushes <paramref name="target"/> up to <paramref name="tiles"/> in <paramref name="direction"/>,
        /// bouncing off solid tiles and units as described on the class. Moves the unit, damages /
        /// may knock down units it slams into (credited to <paramref name="attacker"/>); returns what happened.
        /// </summary>
        public static PushResult ApplyPush(BaseUnit attacker, BaseUnit target, HexDirection direction, int tiles,
            StatusRank severity, HexGrid grid, Map map, IList<BaseUnit> allUnits)
        {
            var current = grid.WorldToHex(target.Position);
            int remaining = tiles, travelled = 0, bounces = 0;
            var collisions = new List<Collision>();
            var path = new List<Microsoft.Xna.Framework.Vector2> { grid.HexToWorld(current.col, current.row) };

            while (remaining > 0)
            {
                var next = grid.GetNeighborCoords(current.col, current.row, direction);
                BaseUnit blocker = null;
                foreach (var u in allUnits)
                    if (u != target && u.IsAlive && grid.WorldToHex(u.Position) == next) { blocker = u; break; }

                if (blocker != null || IsSolid(grid, map, next))
                {
                    // Slam into it: lose 1 from what's left, then fly back the other way.
                    remaining -= 1;
                    direction = direction.Opposite();
                    bounces++;
                    string what = blocker != null ? blocker.Name : $"something solid at {next}";
                    GameLogger.Log($"[knockback] {target.Name} slams into {what} - bounces back {remaining} tile{(remaining == 1 ? "" : "s")}");
                    // Impact point: halfway to the solid tile (the unit hits its edge, not its centre).
                    path.Add(Microsoft.Xna.Framework.Vector2.Lerp(grid.HexToWorld(current.col, current.row), grid.HexToWorld(next.col, next.row), 0.5f));
                    if (blocker != null)
                    {
                        var hit = HitBlocker(attacker, target, blocker, severity);
                        hit.ImpactPathIndex = path.Count - 1;
                        collisions.Add(hit);
                    }
                    continue;
                }

                current = next;
                travelled++;
                remaining--;

                // Movement rule (UnitMovement): the unit physically flies through every tile -
                // each one it enters gets its interactions now (light beams, traps). A trap
                // snapping shut, or the unit dying, ends the flight right there.
                target.Position = grid.HexToWorld(current.col, current.row);
                if (UnitMovement.Enter(target, current, MovementKind.Knockback))
                {
                    GameLogger.Log($"[knockback] {target.Name}'s flight is stopped at {current}");
                    break;
                }
            }

            path.Add(grid.HexToWorld(current.col, current.row));
            if (travelled > 0)
                target.Position = grid.HexToWorld(current.col, current.row);
            return new PushResult(travelled, bounces, collisions, path);
        }

        private static Collision HitBlocker(BaseUnit attacker, BaseUnit pushed, BaseUnit blocker, StatusRank severity)
        {
            var hit = new Collision { Victim = blocker };
            int before = blocker.HP;
            blocker.TakeDamage(CollisionDamage(severity), DamageType.Blunt, attacker);
            hit.Damage = before - blocker.HP;
            if (attacker != null && hit.Damage > 0)
                blocker.ApplyDamageAggro(attacker, hit.Damage);
            GameLogger.Log($"[knockback] {blocker.Name} takes {hit.Damage} Blunt damage ({severity} collision: {CollisionDamage(severity)} before DEF)");

            if (blocker.IsAlive && !blocker.IsKnockedDown
                && Dice.Chance(Rng, KnockdownChance(severity), $"{pushed.Name} slams into {blocker.Name} - knock down ({severity})"))
            {
                blocker.ApplyKnockdown(CollisionStandUpAPCost);
                hit.KnockedDown = true;
            }
            hit.Fainted = blocker.IsFainted;
            return hit;
        }

        /// <summary>Something a pushed unit bounces off: off the map, impassable terrain, or a blocking object (trees included).</summary>
        private static bool IsSolid(HexGrid grid, Map map, (int col, int row) hex)
        {
            if (!grid.IsInBounds(hex.col, hex.row))
                return true;
            var tile = map.GetTile(hex.col, hex.row);
            if (tile == null || !tile.Passable || tile.Type == "mountain")
                return true;
            foreach (var obj in tile.Objects)
                if (obj.Blocking)
                    return true;
            return false;
        }
    }
}
