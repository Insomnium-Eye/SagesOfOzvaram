using System;
using System.Collections.Generic;

namespace SagesOfOzvaram.Combat
{
    /// <summary>
    /// Every gameplay dice roll goes through here so it is logged - to the terminal (GameLogger)
    /// and, via Rolled, the in-game dev console. Lines look like:
    ///   [roll] Hit Apprentice Warrior (Sword Slash): d100 = 42.7, needs under 88 -> SUCCESS
    ///   [roll] Chain Lightning jumps: 3-5 = 4
    ///   [roll] Apprentice Cleric Silence coin flip: heads -> continues
    /// A chance of 0 or less is skipped silently (nothing could happen - e.g. a move with no
    /// crit chance); a guaranteed one (1 or more) is logged as guaranteed without rolling.
    /// </summary>
    public static class Dice
    {
        /// <summary>Raised with each roll line (Game1 forwards it to the dev console).</summary>
        public static event Action<string> Rolled;

        private static void Log(string line)
        {
            GameLogger.Log(line);
            Rolled?.Invoke(line);
        }

        /// <summary>True with probability `chance` (0-1).</summary>
        public static bool Chance(Random rng, double chance, string what)
        {
            if (chance <= 0)
                return false;
            if (chance >= 1)
            {
                Log($"[roll] {what}: guaranteed (100%) -> SUCCESS");
                return true;
            }
            double roll = rng.NextDouble() * 100.0;
            bool success = roll < chance * 100.0;
            Log($"[roll] {what}: d100 = {roll:0.0}, needs under {chance * 100.0:0.#} -> {(success ? "SUCCESS" : "FAIL")}");
            return success;
        }

        /// <summary>A whole number from minInclusive to maxInclusive.</summary>
        public static int Range(Random rng, int minInclusive, int maxInclusive, string what)
        {
            int value = rng.Next(minInclusive, maxInclusive + 1);
            Log($"[roll] {what}: {minInclusive}-{maxInclusive} = {value}");
            return value;
        }

        /// <summary>A decimal number from min to max (e.g. a damage variance multiplier).</summary>
        public static float Float(Random rng, float min, float max, string what)
        {
            float value = min + (float)rng.NextDouble() * (max - min);
            Log($"[roll] {what}: {min:0.##}-{max:0.##} = {value:0.00}");
            return value;
        }

        /// <summary>A fair coin: true = heads.</summary>
        public static bool CoinFlip(Random rng, string what, string headsMeans, string tailsMeans)
        {
            bool heads = rng.Next(2) == 0;
            Log($"[roll] {what}: {(heads ? "heads" : "tails")} -> {(heads ? headsMeans : tailsMeans)}");
            return heads;
        }

        /// <summary>One item picked at random; logs which (and out of how many) when there was a real choice.</summary>
        public static T Pick<T>(Random rng, IReadOnlyList<T> items, string what, Func<T, string> describe = null)
        {
            int index = rng.Next(items.Count);
            if (items.Count > 1)
                Log($"[roll] {what}: picked #{index + 1} of {items.Count} -> {(describe != null ? describe(items[index]) : items[index]?.ToString())}");
            return items[index];
        }
    }
}
