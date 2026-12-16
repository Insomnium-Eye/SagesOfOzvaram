using System;
using SagesOfOzvaram.Maps;

namespace SagesOfOzvaram.Combat
{
    /// <summary>Numeric values double as the dev console's weather IDs ("weather 01 all" = Rain).</summary>
    public enum WeatherType
    {
        Clear = 0,
        Rain = 1,
    }

    /// <summary>What WeatherSystem.OnNewTurn changed this Turn, so Game1 knows which one-off effects to run (extinguish fires, dry units off, log a message).</summary>
    public enum WeatherChange
    {
        None,
        RainStarted,
        RainStopped,
        /// <summary>WetLingerTurns have passed since the rain stopped - everything it soaked dries off now.</summary>
        RainWetnessDried,
    }

    /// <summary>
    /// The part of the map a weather effect covers. Radius &lt; 0 = the entire map (the only
    /// shape used for now); otherwise every hex within Radius of Center.
    /// </summary>
    public class WeatherArea
    {
        public (int col, int row) Center;
        public int Radius = -1;

        public static WeatherArea EntireMap => new WeatherArea();

        public bool Covers(HexGrid grid, int col, int row) =>
            Radius < 0 || grid.GetDistance(Center.col, Center.row, col, row) <= Radius;
    }

    /// <summary>
    /// Random weather for one combat map - pure game logic, no UI/Map mutation (Game1 reacts to
    /// what OnNewTurn returns). Rain, per the design:
    /// - At the start of every Turn (round), including Turn 1, roll RainChance (33%). On a hit it
    ///   starts raining for 1d10 Turns (the Turn it starts on counts as the first).
    /// - When the rain stops, roll 1d10 for a cooldown: that many Turns pass with no rain roll at
    ///   all before rolling resumes.
    /// - Dirt tiles are Mud while it rains and for MudLingerTurns (3) Turns after it stops.
    /// - Everything the rain soaked stays Wet for WetLingerTurns (3) Turns after it stops (Game1.OnRainStopped).
    /// Which weather a map can have comes from its biome - see ForBiome.
    /// </summary>
    public class WeatherSystem
    {
        public const float RainChance = 0.33f;
        public const int MaxRainTurns = 10;     // rain lasts 1d10 Turns
        public const int MaxCooldownTurns = 10; // 1d10 Turns before the next rain roll
        public const int MudLingerTurns = 3;    // dirt stays Mud this many Turns after the rain stops
        public const int WetLingerTurns = 3;    // rain-soaked units/objects stay Wet this many Turns after the rain stops

        /// <summary>Whether this map can rain at all (see ForBiome). False = OnNewTurn never starts rain on its own; ForceRain still works (dev console).</summary>
        public bool CanRain { get; }

        public WeatherType Current { get; private set; } = WeatherType.Clear;

        /// <summary>Where the current weather applies. The entire map for now.</summary>
        public WeatherArea Area { get; set; } = WeatherArea.EntireMap;

        public bool IsRaining => Current == WeatherType.Rain;

        /// <summary>Turns of rain left, counting the current one. 0 when not raining.</summary>
        public int RainTurnsRemaining { get; private set; }

        /// <summary>Turns left before rain rolls resume after the last rain stopped. 0 = rolling every Turn.</summary>
        public int CooldownTurnsRemaining { get; private set; }

        /// <summary>Turns of post-rain Mud left. 0 once the ground has dried (or while it's still raining - rain itself keeps the ground muddy).</summary>
        public int MudTurnsRemaining { get; private set; }

        /// <summary>Turns left before everything the last rain soaked dries off (see WetLingerTurns). 0 while raining (still being soaked) or once dry.</summary>
        public int WetTurnsRemaining { get; private set; }

        /// <summary>True while dirt tiles count as Mud: during rain, and for MudLingerTurns after it.</summary>
        public bool GroundIsMuddy => IsRaining || MudTurnsRemaining > 0;

        private readonly Random _random;

        public WeatherSystem(bool canRain, Random random = null)
        {
            CanRain = canRain;
            _random = random ?? new Random();
        }

        /// <summary>The weather a map of this biome gets. Forest (and the procedural "mixed" forest/grass map) can rain; anything else stays clear for now.</summary>
        public static WeatherSystem ForBiome(string biomeType, Random random = null)
        {
            bool canRain = biomeType == "forest" || biomeType == "mixed";
            return new WeatherSystem(canRain, random);
        }

        /// <summary>Call exactly once at the start of every Turn (round), including Turn 1.</summary>
        public WeatherChange OnNewTurn()
        {
            if (IsRaining)
            {
                RainTurnsRemaining--;
                if (RainTurnsRemaining > 0)
                    return WeatherChange.None;

                StopRain();
                return WeatherChange.RainStopped;
            }

            if (MudTurnsRemaining > 0)
                MudTurnsRemaining--;

            bool dried = false;
            if (WetTurnsRemaining > 0)
            {
                WetTurnsRemaining--;
                dried = WetTurnsRemaining == 0;
            }

            if (CooldownTurnsRemaining > 0)
            {
                CooldownTurnsRemaining--;
                if (CooldownTurnsRemaining > 0)
                    return dried ? WeatherChange.RainWetnessDried : WeatherChange.None;
            }

            // Fresh rain the same Turn things would have dried: no need to dry them - the new rain
            // keeps them soaked.
            if (CanRain && Dice.Chance(_random, RainChance, "Weather: does rain start"))
            {
                StartRain(Dice.Range(_random, 1, MaxRainTurns, "Weather: rain duration (turns)"));
                return WeatherChange.RainStarted;
            }

            return dried ? WeatherChange.RainWetnessDried : WeatherChange.None;
        }

        /// <summary>Dev tooling: start raining now for `turns` Turns, regardless of CanRain or cooldown.</summary>
        public void ForceRain(int turns) => StartRain(Math.Max(1, turns));

        /// <summary>Dev tooling: stop the rain now (same aftermath as it stopping naturally - cooldown roll and lingering Mud). No-op if it isn't raining.</summary>
        public bool ForceStop()
        {
            if (!IsRaining)
                return false;
            StopRain();
            return true;
        }

        private void StartRain(int turns)
        {
            Current = WeatherType.Rain;
            RainTurnsRemaining = turns;
            CooldownTurnsRemaining = 0;
            MudTurnsRemaining = 0;
            WetTurnsRemaining = 0;
        }

        private void StopRain()
        {
            Current = WeatherType.Clear;
            RainTurnsRemaining = 0;
            CooldownTurnsRemaining = Dice.Range(_random, 1, MaxCooldownTurns, "Weather: dry spell before rain can return (turns)");
            MudTurnsRemaining = MudLingerTurns;
            WetTurnsRemaining = WetLingerTurns;
        }
    }
}
