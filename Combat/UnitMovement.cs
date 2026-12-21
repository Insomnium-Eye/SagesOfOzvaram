using System;
using System.Collections.Generic;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram.Combat
{
    /// <summary>How a unit is being moved (for logs / future per-kind rules).</summary>
    public enum MovementKind { Walk, Knockback, Advance, Teleport, Leap, Step, Pull }

    /// <summary>
    /// Movement rule: a unit never jumps from A to B. Every kind of movement (walking,
    /// knockback, charges, blinks, leaps, teleports, stepping off a pin) carries the unit
    /// through each tile between start and destination, in order, and every tile it enters
    /// gets its interactions there and then (light beams, traps, ...).
    ///
    /// Game1 registers <see cref="TileEntered"/>. Movement code calls <see cref="Enter"/> once
    /// per tile entered (the start tile excluded, a tile entered twice, e.g. on a knockback
    /// bounce, counts twice). If it returns true the movement stops on that tile (a trap
    /// snapped shut, or the unit died).
    /// </summary>
    public static class UnitMovement
    {
        /// <summary>(unit, tile entered, kind) => true if the movement must stop on this tile.</summary>
        public static Func<BaseUnit, (int col, int row), MovementKind, bool> TileEntered;

        /// <summary>Report that `unit` has just entered `tile`. Returns true if it must stop there.</summary>
        public static bool Enter(BaseUnit unit, (int col, int row) tile, MovementKind kind)
        {
            bool stop = TileEntered?.Invoke(unit, tile, kind) ?? false;
            return stop || !unit.IsAlive;
        }

        /// <summary>
        /// The tiles a unit passes through flying in a straight line from `from` to `to`
        /// (teleports, leaps, blinks): `from` excluded, `to` included.
        /// </summary>
        public static List<(int col, int row)> StraightLine(HexGrid grid, (int col, int row) from, (int col, int row) to)
        {
            int distance = grid.GetDistance(from.col, from.row, to.col, to.row);
            var line = grid.GetHexesOnLineThroughTarget(from.col, from.row, to.col, to.row, distance);
            if (line.Count == 0 || line[line.Count - 1] != to)
                line.Add(to);
            return line;
        }

        /// <summary>
        /// Carry `unit` along `path` (start excluded), calling Enter for each tile. Returns the
        /// index into `path` where it stopped (path.Count - 1 if it went all the way).
        /// </summary>
        public static int Traverse(BaseUnit unit, IReadOnlyList<(int col, int row)> path, MovementKind kind)
        {
            for (int i = 0; i < path.Count; i++)
                if (Enter(unit, path[i], kind))
                    return i;
            return path.Count - 1;
        }
    }
}
