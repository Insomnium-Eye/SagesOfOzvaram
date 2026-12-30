using System;
using System.Collections.Generic;
using System.Linq;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;
using SagesOfOzvaram.Units.Heroes;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Debug scenarios, on request: preset Debug matches started from the dev console (works on
    /// the Start Menu too) with "debug &lt;CategoryID&gt; &lt;ScenarioID&gt;", e.g. "debug 01 01".
    /// Each one uses the normal Debug setup (EnterTestMode: 6x6 map, every unit controlled on its
    /// own turn, test decks) but spawns its own units and keeps standard AP/MP/level.
    ///
    /// Categories:
    ///   01 Summonables - one creature vs a hero, on opposite teams.
    ///      01 Gloamraven Ossuary vs Apprentice Sorcerer
    ///      02 Rootmoss Stonegloom vs Apprentice Sorcerer
    ///
    /// To add one: add an entry to DebugScenarios below.
    /// </summary>
    public partial class Game1
    {
        private sealed class DebugScenario
        {
            public int Category;
            public int Id;
            public string Name;
            /// <summary>Fills _units (positions set) and assigns teams. Runs against the fresh 6x6 map.</summary>
            public Action<Game1> Spawn;
        }

        private static readonly Dictionary<int, string> DebugScenarioCategories = new Dictionary<int, string>
        {
            [1] = "Summonables",
        };

        private static readonly List<DebugScenario> DebugScenarios = new List<DebugScenario>
        {
            new DebugScenario
            {
                Category = 1, Id = 1, Name = "Gloamraven Ossuary vs Sorcerer",
                Spawn = g => g.SpawnHeroVsSummon(new ApprenticeSorcerer(), SummonCatalog.GloamravenOssuary),
            },
            new DebugScenario
            {
                Category = 1, Id = 2, Name = "Rootmoss Stonegloom vs Sorcerer",
                Spawn = g => g.SpawnHeroVsSummon(new ApprenticeSorcerer(), SummonCatalog.RootmossStonegloom),
            },
        };

        /// <summary>The scenario the current Debug match was started with (null = the default 4-class Debug match). RestartMatch replays it.</summary>
        private DebugScenario _activeDebugScenario;

        /// <summary>A hero in the top-left corner (Team 1) vs a summon creature in the bottom-right (Team 2, its own team leader).</summary>
        private void SpawnHeroVsSummon(BaseUnit hero, SummonCard creatureCard)
        {
            var rand = new Random();
            hero.Position = FindValidSpawnPosition(0, 0, rand);
            hero.TeamLeader = null;
            _units.Add(hero);

            var creature = CreateSummonUnit(creatureCard, FindValidSpawnPosition(_map.Width - 1, _map.Height - 1, rand));
            creature.Owner = null;
            creature.TeamLeader = creature; // its own team - not "Neutral/Wild" on the turn banner
            _units.Add(creature);

            GameLogger.Log($"[teams] Debug scenario teams: {hero.Name} vs {creature.Name}");
        }

        /// <summary>Dev-console "debug &lt;CategoryID&gt; &lt;ScenarioID&gt;" handler (see DevConsole.DebugCallback).</summary>
        private List<string> DevDebugCommand(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[0], out int category) || !int.TryParse(args[1], out int id))
                return ListDebugScenarios("Usage: debug <CategoryID> <ScenarioID>, e.g. 'debug 01 01'. Scenarios:");

            var scenario = DebugScenarios.FirstOrDefault(s => s.Category == category && s.Id == id);
            if (scenario == null)
                return ListDebugScenarios($"Error: no debug scenario {category:00} {id:00}. Scenarios:");

            ClearTransientMatchState();
            string result = EnterTestMode(scenario);
            _cameraTarget = _turnSystem.CurrentUnit.Position;
            _hasAutoAdvancedThisTurn = false;
            _hasAiActedThisTurn = false;
            _consoleOpen = false;
            return new List<string> { result };
        }

        private static List<string> ListDebugScenarios(string header)
        {
            var lines = new List<string> { header };
            lines.AddRange(DebugScenarios.Select(s =>
                $"  {s.Category:00} {s.Id:00} - {DebugScenarioCategories.GetValueOrDefault(s.Category, "?")}: {s.Name}"));
            return lines;
        }
    }
}
