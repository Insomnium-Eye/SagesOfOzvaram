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
    ///   02 AI - you control Team 1 only; every other team is run by the AI (Game1.AI.cs).
    ///      01 Healer: wounded AI Warrior + AI Cleric holding Tez's Mercy
    ///      02 Lethal: AI Hunter a few tiles from a 6 HP Sorcerer
    ///      03 Idle: AI Warrior out of sight on a 16x16 map - buffs, draws, wanders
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
            /// <summary>Fills _units (positions set) and assigns teams. Runs against the fresh map.</summary>
            public Action<Game1> Spawn;
            /// <summary>Runs once decks/hands exist and _playerUnit is set (hand out cards, wound units...). Optional.</summary>
            public Action<Game1> AfterSetup;
            public int MapWidth = 6;
            public int MapHeight = 6;
            /// <summary>True = you control only the first spawned unit's team; every other team is AI-controlled.</summary>
            public bool AiControlsOtherTeams;
        }

        private static readonly Dictionary<int, string> DebugScenarioCategories = new Dictionary<int, string>
        {
            [1] = "Summonables",
            [2] = "AI",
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

            // ---- 02 AI ----
            new DebugScenario
            {
                Category = 2, Id = 1, Name = "AI Healer (wounded Warrior + Cleric) vs Sorcerer",
                MapWidth = 8, MapHeight = 8, AiControlsOtherTeams = true,
                Spawn = g =>
                {
                    var sorcerer = g.PlaceDebugUnit(new ApprenticeSorcerer(), 0, 0);
                    var warrior = g.PlaceDebugUnit(new ApprenticeWarrior(), 5, 5);
                    var cleric = g.PlaceDebugUnit(new ApprenticeCleric(), 6, 6);
                    cleric.TeamLeader = warrior;
                    warrior.HP = (int)(warrior.EffectiveMaxHP * 0.4f);
                },
                AfterSetup = g => g.GiveDebugCard(HeroClass.Cleric, "Tez's Mercy"),
            },
            new DebugScenario
            {
                Category = 2, Id = 2, Name = "AI Lethal (Hunter vs 6 HP Sorcerer)",
                MapWidth = 8, MapHeight = 8, AiControlsOtherTeams = true,
                Spawn = g =>
                {
                    var sorcerer = g.PlaceDebugUnit(new ApprenticeSorcerer(), 1, 1);
                    sorcerer.HP = 6;
                    g.PlaceDebugUnit(new ApprenticeHunter(), 5, 5);
                },
            },
            new DebugScenario
            {
                Category = 2, Id = 3, Name = "AI Idle (Warrior out of sight, 16x16)",
                MapWidth = 16, MapHeight = 16, AiControlsOtherTeams = true,
                Spawn = g =>
                {
                    g.PlaceDebugUnit(new ApprenticeSorcerer(), 0, 0);
                    g.PlaceDebugUnit(new ApprenticeWarrior(), 14, 14);
                },
                AfterSetup = g =>
                {
                    g.GiveDebugCard(HeroClass.Warrior, "Brace");
                    g.GiveDebugCard(HeroClass.Warrior, "Iron Will");
                },
            },
        };

        /// <summary>The player's team in an AiControlsOtherTeams scenario (the first spawned unit's TeamRoot).</summary>
        private BaseUnit _debugPlayerTeam;

        /// <summary>Whether `unit` is AI-controlled inside a Debug match (only in an AiControlsOtherTeams scenario, for every team but the player's).</summary>
        private bool IsDebugAiUnit(BaseUnit unit) =>
            _testModeActive && _activeDebugScenario != null && _activeDebugScenario.AiControlsOtherTeams
            && _debugPlayerTeam != null && GetTeamRoot(unit) != _debugPlayerTeam;

        /// <summary>Put `unit` on tile (col, row) (or the nearest open tile) and add it to the match. Own team unless TeamLeader is set afterward.</summary>
        private BaseUnit PlaceDebugUnit(BaseUnit unit, int col, int row)
        {
            unit.Position = FindValidSpawnPosition(col, row, new Random());
            unit.TeamLeader = null;
            _units.Add(unit);
            return unit;
        }

        /// <summary>Move the named card from `heroClass`'s deck into its hand (or conjure a copy from the catalog if the deck doesn't have it).</summary>
        private void GiveDebugCard(HeroClass heroClass, string cardName)
        {
            var hand = EnsureHandInitialized(heroClass);
            object card = null;
            if (_classDecks.TryGetValue(heroClass, out var deck) && deck != null)
            {
                card = deck.FirstOrDefault(c => c is SpellCard sc && sc.Name == cardName);
                if (card != null)
                    deck.Remove(card);
            }
            card ??= SpellCatalog.GetAllCards().FirstOrDefault(c => c.Name == cardName);
            if (card != null)
                hand.Add(card);
            else
                GameLogger.Log($"[debug] no card named {cardName}");
        }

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
