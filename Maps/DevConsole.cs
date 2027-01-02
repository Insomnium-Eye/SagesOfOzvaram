using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace SagesOfOzvaram.Maps
{
    /// <summary>
    /// Developer console for map creation and testing.
    /// Only enabled in editor/dev mode.
    /// </summary>
    public class DevConsole
    {
        private Map _map;
        private AssetRegistry _assetRegistry;
        private List<string> _commandHistory = new();
        private List<string> _output = new();
        private int _historyIndex = -1;
        private const int MAX_OUTPUT_LINES = 100;

        public bool IsEnabled { get; set; } = true;
        public bool IsOpen { get; set; } = false;

        /// <summary>
        /// Set by Game1 after construction - DevConsole itself knows nothing about spells, cards,
        /// or hands (that's all game-state owned by Game1), so "add card &lt;ID&gt;" just hands the
        /// typed ID off to whatever Game1 wires up here and prints back whatever it returns.
        /// </summary>
        public Func<int, string> AddCardCallback { get; set; }

        /// <summary>
        /// Set by Game1 after construction - "list cards all" (or bare "list cards") passes null
        /// for every card; "list cards &lt;ClassID&gt;" passes that class ID (0=Generic, 1=Sorcerer,
        /// 2=Warrior, 3=Cleric, 4=Hunter - DevConsole doesn't know about HeroClass itself, just
        /// forwards the raw int) to list only that class's OWN cards, Generic excluded even for
        /// 1-4. Either way, prints whatever lines come back
        /// (one card ID + name per line).
        /// </summary>
        public Func<int?, List<string>> ListCardsCallback { get; set; }

        /// <summary>
        /// Set by Game1 after construction - "test mode" hands off to Game1 entirely (swapping
        /// to the 6x6 test map, spawning all 4 classes, building the "every card, Untested
        /// first" test deck, giving everyone effectively unlimited AP/MP, ...) and prints back
        /// whatever status line it returns. Pre-release dev tooling only - see Game1.EnterTestMode.
        /// Test Mode is currently what the game boots directly into (see Game1.Initialize); use
        /// "original mode" (OriginalModeCallback) to switch back to the normal map/setup.
        /// </summary>
        public Func<string> TestModeCallback { get; set; }

        /// <summary>Set by Game1 after construction - "original mode" switches back to the normal 20x15 procedural map, character select, and standard decks/AP/MP, undoing "test mode" entirely. See Game1.EnterOriginalMode.</summary>
        public Func<string> OriginalModeCallback { get; set; }

        /// <summary>Set by Game1 after construction - "openworld mode" (on request) switches to Open World: a single hero exploring a procedurally generated, chunk-streamed map with no combat wired in yet. Goes through the same character-select screen Arena uses. See Game1.EnterOpenWorldMode.</summary>
        public Func<string> OpenWorldModeCallback { get; set; }

        /// <summary>
        /// Set by Game1 after construction - "summon &lt;UnitID&gt; &lt;TeamID&gt;" hands the raw
        /// (unitId, teamId) pair off to Game1, which opens tile-click placement for that summon
        /// (bypassing AP/MP/hand entirely - dev tooling, not the normal card-cast path) and
        /// prints back whatever status/prompt line it returns. UnitID is a SummonCard.Id (1001+ -
        /// see "list cards"); TeamID is a numeric class ID (on request, replacing an earlier
        /// exact-unit-Name string so it's typeable without quoting a spaced name): 0 = Neutral
        /// (no owner), 1 = Sorcerer, 2 = Warrior, 3 = Cleric, 4 = Hunter - see
        /// HandleSummonCommand's own parsing.
        /// </summary>
        public Func<int, int, string> SummonCallback { get; set; }

        /// <summary>Wired to Game1.DevWeatherCommand by Game1 - receives every argument after "weather" ([] = show status, ["01", "all"] = rain over the entire map, ["00", "all"] = clear - see Game1.DevWeatherCommand) and returns a status line.</summary>
        public Func<string[], string> WeatherCallback { get; set; }

        /// <summary>Wired to Game1.DevLevelCommand - receives every argument after "level" ([] = list units with their IDs, ["2", "20"] = unit 2 to Level 20, ["all", "20"]) and returns the output lines.</summary>
        public Func<string[], List<string>> LevelCallback { get; set; }

        /// <summary>Wired to Game1.DevAfflictCommand - receives every argument after "afflict" ([] = list units and affliction names, ["2", "burning", "moderate", "4"]) and returns the output lines.</summary>
        public Func<string[], List<string>> AfflictCallback { get; set; }

        /// <summary>Wired to Game1.DevAggroCommand - receives every argument after "aggro" ([] = list units and their aggro, ["3", "1", "15"] = unit 3's aggro toward unit 1 becomes 15) and returns the output lines.</summary>
        public Func<string[], List<string>> AggroCallback { get; set; }

        /// <summary>Set by Game1 - "debug &lt;CategoryID&gt; &lt;ScenarioID&gt;" starts a preset Debug match (see Game1.DebugScenarios.cs). Works from the Start Menu.</summary>
        public Func<string[], List<string>> DebugCallback { get; set; }

        public DevConsole(Map map, AssetRegistry assetRegistry)
        {
            _map = map;
            _assetRegistry = assetRegistry;
            AddOutput("Developer Console initialized. Type 'help' for commands.");
        }

        /// <summary>Point every tile/object/map command at a different Map instance - needed whenever Game1 swaps the active map out from under the console (e.g. EnterTestMode's 6x6 test map), since the console otherwise keeps operating on whatever Map it was constructed with.</summary>
        public void SetMap(Map map)
        {
            _map = map;
        }

        /// <summary>Append a line to the console's own output log (visible with `~`) from outside a typed command - e.g. Game1's per-turn Aggro System summary. Same output list/history a typed command's own result lands in, just reachable without one.</summary>
        public void Log(string text) => AddOutput(text);

        /// <summary>
        /// Execute a console command.
        /// </summary>
        public void ExecuteCommand(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return;

            AddOutput($"> {input}");
            _commandHistory.Add(input);
            _historyIndex = -1;

            string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string command = parts[0].ToLower();

            try
            {
                switch (command)
                {
                    case "help":
                        ShowHelp();
                        break;
                    case "tile":
                        HandleTileCommand(parts);
                        break;
                    case "object":
                        HandleObjectCommand(parts);
                        break;
                    case "map":
                        HandleMapCommand(parts);
                        break;
                    case "clear":
                        ClearOutput();
                        break;
                    case "add":
                        HandleAddCommand(parts);
                        break;
                    case "list":
                        HandleListCommand(parts);
                        break;
                    case "test":
                        HandleTestCommand(parts);
                        break;
                    case "original":
                        HandleOriginalCommand(parts);
                        break;
                    case "openworld":
                        HandleOpenWorldCommand(parts);
                        break;
                    case "summon":
                        HandleSummonCommand(parts);
                        break;
                    case "level":
                        if (LevelCallback == null)
                            AddOutput("Error: level command not connected to the console.");
                        else
                            foreach (var line in LevelCallback(parts.Skip(1).ToArray()))
                                AddOutput(line);
                        break;
                    case "aggro":
                        if (AggroCallback == null)
                            AddOutput("Error: aggro command not connected to the console.");
                        else
                            foreach (var line in AggroCallback(parts.Skip(1).ToArray()))
                                AddOutput(line);
                        break;
                    case "debug":
                        if (DebugCallback == null)
                            AddOutput("Error: debug command not connected to the console.");
                        else
                            foreach (var line in DebugCallback(parts.Skip(1).ToArray()))
                                AddOutput(line);
                        break;
                    case "afflict":
                        if (AfflictCallback == null)
                            AddOutput("Error: afflict command not connected to the console.");
                        else
                            foreach (var line in AfflictCallback(parts.Skip(1).ToArray()))
                                AddOutput(line);
                        break;
                    case "weather":
                        AddOutput(WeatherCallback != null
                            ? WeatherCallback(parts.Skip(1).ToArray())
                            : "Error: weather system not connected to the console.");
                        break;
                    default:
                        AddOutput($"Unknown command: {command}. Type 'help' for available commands.");
                        break;
                }
            }
            catch (Exception ex)
            {
                AddOutput($"Error: {ex.Message}");
            }
        }

        private void HandleTileCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: tile <action> [args...]");
                return;
            }

            string action = parts[1].ToLower();

            switch (action)
            {
                case "create":
                    TileCreate(parts);
                    break;
                case "set":
                    TileSet(parts);
                    break;
                case "info":
                    TileInfo(parts);
                    break;
                default:
                    AddOutput($"Unknown tile action: {action}");
                    break;
            }
        }

        private void TileCreate(string[] parts)
        {
            // tile create <col> <row> <type> [--passable true/false] [--roofed true/false]
            if (parts.Length < 5)
            {
                AddOutput("Usage: tile create <col> <row> <type> [--passable true/false] [--roofed true/false]");
                return;
            }

            int col = int.Parse(parts[2]);
            int row = int.Parse(parts[3]);
            string type = parts[4];

            if (!_map.IsInBounds(col, row))
            {
                AddOutput($"Error: Coordinates ({col}, {row}) out of bounds!");
                return;
            }

            Tile tile = _map.GetTile(col, row);
            tile.Type = type;

            // Parse optional flags
            for (int i = 5; i < parts.Length - 1; i++)
            {
                if (parts[i] == "--passable")
                    tile.Passable = bool.Parse(parts[i + 1]);
                if (parts[i] == "--roofed")
                    tile.Roofed = bool.Parse(parts[i + 1]);
            }

            AddOutput($"Created tile at ({col}, {row}): type={type}, passable={tile.Passable}, roofed={tile.Roofed}");
        }

        private void TileSet(string[] parts)
        {
            // tile set <col> <row> <property> <value>
            if (parts.Length < 5)
            {
                AddOutput("Usage: tile set <col> <row> <property> <value>");
                return;
            }

            int col = int.Parse(parts[2]);
            int row = int.Parse(parts[3]);
            string property = parts[4].ToLower();
            string value = string.Join(" ", parts.Skip(5));

            Tile tile = _map.GetTile(col, row);
            if (tile == null)
            {
                AddOutput($"Error: No tile at ({col}, {row})");
                return;
            }

            switch (property)
            {
                case "type":
                    tile.Type = value;
                    AddOutput($"Set tile ({col}, {row}) type to '{value}'");
                    break;
                case "passable":
                    tile.Passable = bool.Parse(value);
                    AddOutput($"Set tile ({col}, {row}) passable to {tile.Passable}");
                    break;
                case "roofed":
                    tile.Roofed = bool.Parse(value);
                    AddOutput($"Set tile ({col}, {row}) roofed to {tile.Roofed}");
                    break;
                case "stat":
                    // tile set <col> <row> stat <statname> <value>
                    if (parts.Length < 6)
                    {
                        AddOutput("Usage: tile set <col> <row> stat <statname> <value>");
                        return;
                    }
                    string statName = parts[5];
                    float statValue = float.Parse(parts[6]);
                    tile.StatModifiers[statName] = statValue;
                    AddOutput($"Set tile ({col}, {row}) stat '{statName}' to {statValue}");
                    break;
                default:
                    AddOutput($"Unknown property: {property}");
                    break;
            }
        }

        private void TileInfo(string[] parts)
        {
            // tile info <col> <row>
            if (parts.Length < 4)
            {
                AddOutput("Usage: tile info <col> <row>");
                return;
            }

            int col = int.Parse(parts[2]);
            int row = int.Parse(parts[3]);

            Tile tile = _map.GetTile(col, row);
            if (tile == null)
            {
                AddOutput($"Error: No tile at ({col}, {row})");
                return;
            }

            AddOutput($"Tile ({col}, {row}):");
            AddOutput($"  Type: {tile.Type}");
            AddOutput($"  Passable: {tile.Passable}");
            AddOutput($"  Roofed: {tile.Roofed}");
            AddOutput($"  Stat Modifiers: {string.Join(", ", tile.StatModifiers.Select(kv => $"{kv.Key}={kv.Value}"))}");
            AddOutput($"  Objects: {tile.Objects.Count}");
            foreach (var obj in tile.Objects)
            {
                AddOutput($"    - {obj.Id} ({obj.Type}) height={obj.Height}");
            }
        }

        private void HandleObjectCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: object <action> [args...]");
                return;
            }

            string action = parts[1].ToLower();

            switch (action)
            {
                case "place":
                    ObjectPlace(parts);
                    break;
                case "remove":
                    ObjectRemove(parts);
                    break;
                case "list":
                    ObjectList(parts);
                    break;
                case "set":
                    ObjectSet(parts);
                    break;
                default:
                    AddOutput($"Unknown object action: {action}");
                    break;
            }
        }

        private void ObjectPlace(string[] parts)
        {
            // object place <id> <assetkey> <col> <row> [--height 0] [--blocking true] [--walkable false] [--rotation 0]
            if (parts.Length < 5)
            {
                AddOutput("Usage: object place <id> <assetkey> <col> <row> [--height 0] [--blocking true] [--walkable false]");
                return;
            }

            string id = parts[2];
            string assetKey = parts[3];
            int col = int.Parse(parts[4]);
            int row = int.Parse(parts[5]);

            // Check if asset exists
            if (!_assetRegistry.Contains(assetKey))
            {
                AddOutput($"Error: Asset '{assetKey}' not found in registry!");
                return;
            }

            if (!_map.IsInBounds(col, row))
            {
                AddOutput($"Error: Coordinates ({col}, {row}) out of bounds!");
                return;
            }

            // Check if ID already exists
            if (_map.AllObjectsById.ContainsKey(id))
            {
                AddOutput($"Error: Object with ID '{id}' already exists!");
                return;
            }

            MapObject obj = new MapObject(id, "generic", assetKey, col, row);

            // Parse optional parameters
            for (int i = 6; i < parts.Length - 1; i++)
            {
                if (parts[i] == "--height")
                    obj.Height = int.Parse(parts[i + 1]);
                if (parts[i] == "--blocking")
                    obj.Blocking = bool.Parse(parts[i + 1]);
                if (parts[i] == "--walkable")
                    obj.Walkable = bool.Parse(parts[i + 1]);
                if (parts[i] == "--rotation")
                    obj.Rotation = float.Parse(parts[i + 1]);
            }

            _map.AddObject(obj);
            AddOutput($"Placed object '{id}' ({assetKey}) at ({col}, {row}) height={obj.Height}");
        }

        private void ObjectRemove(string[] parts)
        {
            // object remove <id>
            if (parts.Length < 3)
            {
                AddOutput("Usage: object remove <id>");
                return;
            }

            string id = parts[2];

            if (!_map.AllObjectsById.ContainsKey(id))
            {
                AddOutput($"Error: Object '{id}' not found!");
                return;
            }

            _map.RemoveObject(id);
            AddOutput($"Removed object '{id}'");
        }

        private void ObjectList(string[] parts)
        {
            // object list [col] [row]
            if (parts.Length == 2)
            {
                // List all objects
                AddOutput($"All objects ({_map.AllObjectsById.Count}):");
                foreach (var obj in _map.AllObjectsById.Values)
                {
                    AddOutput($"  {obj.Id} ({obj.Type}) at ({obj.Col}, {obj.Row}) height={obj.Height}");
                }
            }
            else if (parts.Length >= 4)
            {
                // List objects at specific tile
                int col = int.Parse(parts[2]);
                int row = int.Parse(parts[3]);

                var objects = _map.GetObjectsAt(col, row);
                AddOutput($"Objects at ({col}, {row}): {objects.Count}");
                foreach (var obj in objects)
                {
                    AddOutput($"  {obj.Id} ({obj.Type}) height={obj.Height}");
                }
            }
            else
            {
                AddOutput("Usage: object list [col] [row]");
            }
        }

        private void ObjectSet(string[] parts)
        {
            // object set <id> <property> <value>
            if (parts.Length < 5)
            {
                AddOutput("Usage: object set <id> <property> <value>");
                return;
            }

            string id = parts[2];
            string property = parts[3].ToLower();
            string value = string.Join(" ", parts.Skip(4));

            MapObject obj = _map.GetObject(id);
            if (obj == null)
            {
                AddOutput($"Error: Object '{id}' not found!");
                return;
            }

            switch (property)
            {
                case "height":
                    obj.Height = int.Parse(value);
                    break;
                case "blocking":
                    obj.Blocking = bool.Parse(value);
                    break;
                case "walkable":
                    obj.Walkable = bool.Parse(value);
                    break;
                case "rotation":
                    obj.Rotation = float.Parse(value);
                    break;
                default:
                    AddOutput($"Unknown property: {property}");
                    return;
            }

            AddOutput($"Set object '{id}' {property} to {value}");
        }

        private void HandleAddCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: add card <CardID>");
                return;
            }

            string action = parts[1].ToLower();
            switch (action)
            {
                case "card":
                    AddCard(parts);
                    break;
                default:
                    AddOutput($"Unknown add action: {action}");
                    break;
            }
        }

        private void AddCard(string[] parts)
        {
            // add card <CardID> (an integer - see "list cards" for the ID of every card)
            if (parts.Length < 3)
            {
                AddOutput("Usage: add card <CardID> (integer - see 'list cards')");
                return;
            }

            if (!int.TryParse(parts[2], out int cardId))
            {
                AddOutput($"Error: CardID must be an integer, got '{parts[2]}'. Try 'list cards' to find one.");
                return;
            }

            if (AddCardCallback == null)
            {
                AddOutput("Error: card system not connected to the console.");
                return;
            }

            AddOutput(AddCardCallback(cardId));
        }

        private void HandleListCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: list cards all | list cards <ClassID>");
                return;
            }

            string action = parts[1].ToLower();
            switch (action)
            {
                case "cards":
                    ListCards(parts);
                    break;
                default:
                    AddOutput($"Unknown list action: {action}");
                    break;
            }
        }

        private void ListCards(string[] parts)
        {
            if (ListCardsCallback == null)
            {
                AddOutput("Error: card system not connected to the console.");
                return;
            }

            // "list cards" and "list cards all" both mean "every card" (null); anything else in
            // that slot must be an integer class ID (0=Generic, 1=Sorcerer, 2=Warrior, 3=Cleric, 4=Hunter).
            int? classId = null;
            if (parts.Length >= 3 && !parts[2].Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(parts[2], out int parsed))
                {
                    AddOutput($"Error: expected 'all' or a class ID (0-3), got '{parts[2]}'.");
                    return;
                }
                classId = parsed;
            }

            foreach (var line in ListCardsCallback(classId))
                AddOutput(line);
        }

        private void HandleTestCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: test mode");
                return;
            }

            string action = parts[1].ToLower();
            switch (action)
            {
                case "mode":
                    if (TestModeCallback == null)
                    {
                        AddOutput("Error: test mode not connected to the console.");
                        break;
                    }
                    AddOutput(TestModeCallback());
                    break;
                default:
                    AddOutput($"Unknown test action: {action}");
                    break;
            }
        }

        private void HandleOriginalCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: original mode");
                return;
            }

            string action = parts[1].ToLower();
            switch (action)
            {
                case "mode":
                    if (OriginalModeCallback == null)
                    {
                        AddOutput("Error: original mode not connected to the console.");
                        break;
                    }
                    AddOutput(OriginalModeCallback());
                    break;
                default:
                    AddOutput($"Unknown original action: {action}");
                    break;
            }
        }

        private void HandleOpenWorldCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: openworld mode");
                return;
            }

            string action = parts[1].ToLower();
            switch (action)
            {
                case "mode":
                    if (OpenWorldModeCallback == null)
                    {
                        AddOutput("Error: openworld mode not connected to the console.");
                        break;
                    }
                    AddOutput(OpenWorldModeCallback());
                    break;
                default:
                    AddOutput($"Unknown openworld action: {action}");
                    break;
            }
        }

        /// <summary>summon &lt;UnitID&gt; &lt;TeamID&gt; - UnitID is a SummonCard.Id (see "list cards"), TeamID is a numeric class ID (0 = Neutral, 1 = Sorcerer, 2 = Warrior, 3 = Cleric, 4 = Hunter), on request - replacing an earlier "exact on-field unit Name" string, which needed quoting for any spaced hero name like "Apprentice Hunter" and was fiddly to type/paste reliably.</summary>
        private void HandleSummonCommand(string[] parts)
        {
            if (parts.Length != 3)
            {
                AddOutput("Usage: summon <UnitID> <TeamID> (TeamID: 0=Neutral, 1=Sorcerer, 2=Warrior, 3=Cleric, 4=Hunter)");
                return;
            }

            if (!int.TryParse(parts[1], out int unitId))
            {
                AddOutput($"Error: UnitID must be an integer, got '{parts[1]}'. Try 'list cards' to find one.");
                return;
            }

            if (!int.TryParse(parts[2], out int teamId) || teamId < 0 || teamId > 4)
            {
                AddOutput($"Error: TeamID must be 0-4 (0=Neutral, 1=Sorcerer, 2=Warrior, 3=Cleric, 4=Hunter), got '{parts[2]}'.");
                return;
            }

            if (SummonCallback == null)
            {
                AddOutput("Error: summon system not connected to the console.");
                return;
            }

            AddOutput(SummonCallback(unitId, teamId));
        }

        private void HandleMapCommand(string[] parts)
        {
            if (parts.Length < 2)
            {
                AddOutput("Usage: map <action> [args...]");
                return;
            }

            string action = parts[1].ToLower();

            switch (action)
            {
                case "info":
                    AddOutput($"Map: {_map.Name} ({_map.Width}x{_map.Height})");
                    AddOutput($"Biome: {_map.BiomeType}");
                    AddOutput($"Objects: {_map.AllObjectsById.Count}");
                    break;
                case "clear":
                    _map.ClearObjects();
                    AddOutput("Cleared all objects from map");
                    break;
                default:
                    AddOutput($"Unknown map action: {action}");
                    break;
            }
        }

        private void ShowHelp()
        {
            AddOutput("=== Developer Console Commands ===");
            AddOutput("tile create <col> <row> <type> [--passable true/false] [--roofed true/false]");
            AddOutput("tile set <col> <row> <property> <value>");
            AddOutput("tile info <col> <row>");
            AddOutput("object place <id> <assetkey> <col> <row> [--height 0] [--blocking true] [--walkable false]");
            AddOutput("object remove <id>");
            AddOutput("object list [col] [row]");
            AddOutput("object set <id> <property> <value>");
            AddOutput("map info");
            AddOutput("map clear");
            AddOutput("list cards all - list every spell/summon card's integer ID and name");
            AddOutput("list cards <ClassID> - list only that class's own cards, Generic excluded (0=Generic, 1=Sorcerer, 2=Warrior, 3=Cleric, 4=Hunter)");
            AddOutput("add card <CardID> - add a spell/summon card (by integer ID) to the player's hand for testing");
            AddOutput("summon <UnitID> <TeamID> - spawn a summon creature directly onto a clicked tile, bypassing AP/MP/hand entirely. TeamID: 0=Neutral, 1=Sorcerer, 2=Warrior, 3=Cleric, 4=Hunter");
            AddOutput("debug <CategoryID> <ScenarioID> - start a preset Debug match with standard AP/MP (works from the Start Menu). 'debug' alone lists them. 01 01 = Gloamraven Ossuary vs Sorcerer, 01 02 = Rootmoss Stonegloom vs Sorcerer, 02 01-07 = AI scenarios (healer, lethal, idle, squad, interrupt, flee, area)");
            AddOutput("test mode - enter Test Mode: 6x6 grass map, all 4 classes spawned, unlimited AP/MP, deck has every card (Untested first) - pre-release dev tooling, currently the default on launch");
            AddOutput("original mode - switch back to the normal 20x15 procedural map, character select, and standard decks/AP/MP");
            AddOutput("weather - show the current weather");
            AddOutput("weather <WeatherID> <Area> [turns] - summon weather, e.g. 'weather 01 all'. WeatherID: 00=Clear, 01=Rain. Area: all (entire map; ranges later). Rain lasts 1d10 turns unless [turns] is given");
            AddOutput("level - list every unit with its UnitID and current Level");
            AddOutput("aggro - list every unit with its UnitID and all current aggression");
            AddOutput("aggro <FromUnitID/All> <TowardUnitID/All> <0-20> - set how aggressive one unit is toward another, e.g. 'aggro 3 1 15' (unit 3 now has 15 aggression toward unit 1)");
            AddOutput("afflict - list every unit with its UnitID, and every affliction name");
            AddOutput("afflict <UnitID/All> <Affliction> [Rank] [Turns] - put an affliction on a unit, e.g. 'afflict 2 burning moderate 4'. Rank (Weak..Severe, default Weak) matters for Bleeding/Burning/Frostbite; Turns default 3");
            AddOutput("level <UnitID/All> <Level> - set one unit (UnitID from 'level') or every current unit to that Level, stats included");
            AddOutput("clear - Clear console output");
            AddOutput("help - Show this message");
        }

        private void AddOutput(string text)
        {
            _output.Add(text);
            if (_output.Count > MAX_OUTPUT_LINES)
                _output.RemoveAt(0);
        }

        private void ClearOutput()
        {
            _output.Clear();
        }

        public List<string> GetOutput()
        {
            return new List<string>(_output);
        }

        public string GetPreviousCommand()
        {
            if (_commandHistory.Count == 0) return "";
            _historyIndex = Math.Min(_historyIndex + 1, _commandHistory.Count - 1);
            return _commandHistory[_commandHistory.Count - 1 - _historyIndex];
        }

        public string GetNextCommand()
        {
            if (_historyIndex <= 0) return "";
            _historyIndex--;
            return _commandHistory[_commandHistory.Count - 1 - _historyIndex];
        }
    }
}
