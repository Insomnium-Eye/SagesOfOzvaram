using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Units;
using SagesOfOzvaram.Units.Heroes;
using SagesOfOzvaram.Units.Summons;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Arena mode, on request: a match of rounds between the 4 casters.
    ///
    ///   Start Menu "Arena" -> match type: Free for all (4 units, one survivor wins) or Team match
    ///   (2 vs 2 - pick two different characters, the other two are the rival team).
    ///
    ///   Every caster: Level 10 (leveled up normally from its starting level), one starting weapon only (Sorcerer Rhinewood Staff, Cleric Light
    ///   Mace, Warrior Iron Sword, Hunter Longbow - no shields, no other weapons), NO deck. At the
    ///   start of every round hands are emptied and each caster picks 3 of 5 random cards from its
    ///   class's + generic spells, with one Mulligan (redraw the 5) per round. The AI picks its own.
    ///
    ///   Round 1: a solid wall splits the map into two mirrored halves. Each half holds two casters
    ///   (Team match: one team per half; Free for all: two rivals per half), 4 Dusk Roachlins and a
    ///   Dusk Roachlin Priest, and 5 cards lying on the ground - walking over one gives that caster a
    ///   random class/generic spell. Nothing crosses the wall: no sight, targeting, area effects,
    ///   blinks or leaps (see ArenaWallBetween). The round ends once BOTH sides are done (Roachlins
    ///   and Priest dead, or that side's casters all down). Round 2 isn't designed yet.
    ///
    ///   Losing every caster on a team still ends the match as before (Team: that team loses;
    ///   Free for all: the last caster standing wins). Arena monsters don't count as a team.
    /// </summary>
    public partial class Game1
    {
        private enum ArenaMatchType { FreeForAll, Team }

        private static readonly string[] ArenaModeLabels = { "Free for all", "Team match" };
        private static readonly string[] ArenaModeDescriptions =
        {
            "Four casters, one survivor wins.",
            "Two vs two - pick two characters; the other two are your rivals.",
        };

        private const int ArenaStartingLevel = 10;
        private const int ArenaCardOfferSize = 5;
        private const int ArenaCardPicks = 3;
        private const int ArenaMulligansPerRound = 1;
        private const int ArenaCardPickupsPerSide = 5;
        private const int ArenaRoachlinsPerSide = 4;
        private const int ArenaHalfWidth = 10;
        private const int ArenaMapHeight = 15;

        private ArenaMatchType _arenaMatchType;
        private int _arenaModeIndex;

        /// <summary>True while an Arena match (character select included) is running.</summary>
        private bool _arenaActive;
        private int _arenaRound;
        /// <summary>The wall's column while a split round is running, -1 otherwise.</summary>
        private int _arenaWallCol = -1;
        private bool _arenaRoundOver;
        private readonly bool[] _arenaSideDone = new bool[2];

        /// <summary>The player's own casters (1 in Free for all, 2 in Team match) - the player controls each on its own turn.</summary>
        private readonly List<BaseUnit> _arenaPlayerUnits = new List<BaseUnit>();
        /// <summary>Round monsters and the side (0 west, 1 east) each belongs to - not a team for the win check.</summary>
        private readonly Dictionary<BaseUnit, int> _arenaMonsters = new Dictionary<BaseUnit, int>();
        /// <summary>Character-select portrait indices picked so far (Team match needs 2).</summary>
        private readonly List<int> _arenaCharacterPicks = new List<int>();
        /// <summary>Last match's picks, so Restart Match can replay it without character select.</summary>
        private List<int> _arenaLastPicks;
        private string _arenaMatchOverText;
        private string _arenaMatchOverSubtext;

        private sealed class ArenaCardPickup
        {
            public (int col, int row) Tile;
        }

        private readonly List<ArenaCardPickup> _arenaCardPickups = new List<ArenaCardPickup>();
        private readonly Random _arenaRandom = new Random();

        // ---- card pick screen
        private readonly Queue<BaseUnit> _arenaPickQueue = new Queue<BaseUnit>();
        private BaseUnit _arenaPickUnit;
        private List<SpellCard> _arenaPickOffer = new List<SpellCard>();
        private readonly HashSet<int> _arenaPickChosen = new HashSet<int>();
        /// <summary>0..4 = a card, 5 = Mulligan, 6 = Confirm.</summary>
        private int _arenaPickCursor;
        private readonly Dictionary<BaseUnit, int> _arenaMulligansLeft = new Dictionary<BaseUnit, int>();

        // ------------------------------------------------------------------ the wall

        /// <summary>0 = west of the wall, 1 = east, -1 = the wall itself (or no wall up).</summary>
        private int ArenaSide((int col, int row) hex) =>
            _arenaWallCol < 0 ? -1 : hex.col < _arenaWallCol ? 0 : hex.col > _arenaWallCol ? 1 : -1;

        /// <summary>True if `a` and `b` are on opposite sides of the Arena wall - nothing passes between them. Always false with no wall up.</summary>
        private bool ArenaWallBetween((int col, int row) a, (int col, int row) b)
        {
            if (_arenaWallCol < 0)
                return false;
            int sa = ArenaSide(a), sb = ArenaSide(b);
            return sa >= 0 && sb >= 0 && sa != sb;
        }

        /// <summary>Leaving Arena (another mode started): drop every Arena rule.</summary>
        private void ResetArenaState()
        {
            _arenaActive = false;
            _arenaRound = 0;
            _arenaWallCol = -1;
            _arenaRoundOver = false;
            _arenaSideDone[0] = _arenaSideDone[1] = false;
            _arenaPlayerUnits.Clear();
            _arenaMonsters.Clear();
            _arenaCharacterPicks.Clear();
            _arenaCardPickups.Clear();
            _arenaPickQueue.Clear();
            _arenaPickUnit = null;
            _arenaMulligansLeft.Clear();
            _arenaMatchOverText = null;
            _arenaMatchOverSubtext = null;
        }

        // ------------------------------------------------------------------ mode select

        private void OpenArenaModeSelect()
        {
            _arenaModeIndex = 0;
            _gameState = GameState.ArenaModeSelect;
        }

        private Rectangle[] GetArenaModeRects(Vector2 viewportSize)
        {
            const int width = 260, height = 44, gap = 40;
            int total = ArenaModeLabels.Length * height + (ArenaModeLabels.Length - 1) * gap;
            var origin = new Vector2((viewportSize.X - width) / 2f, (viewportSize.Y - total) / 2f);
            var rects = new Rectangle[ArenaModeLabels.Length];
            for (int i = 0; i < rects.Length; i++)
                rects[i] = new Rectangle((int)origin.X, (int)(origin.Y + i * (height + gap)), width, height);
            return rects;
        }

        private void HandleArenaModeSelectInput(KeyboardState keyboardState, MouseState mouseState)
        {
            bool Pressed(Keys k) => keyboardState.IsKeyDown(k) && !_previousKeyboardState.IsKeyDown(k);

            if (Pressed(Keys.Escape))
            {
                _gameState = GameState.StartMenu;
                return;
            }
            if (Pressed(Keys.S))
                _arenaModeIndex = (_arenaModeIndex + 1) % ArenaModeLabels.Length;
            if (Pressed(Keys.W))
                _arenaModeIndex = (_arenaModeIndex - 1 + ArenaModeLabels.Length) % ArenaModeLabels.Length;

            var rects = GetArenaModeRects(new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height));
            for (int i = 0; i < rects.Length; i++)
            {
                if (!rects[i].Contains(mouseState.X, mouseState.Y))
                    continue;
                _arenaModeIndex = i;
                if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
                {
                    EnterArenaCharacterSelect((ArenaMatchType)i);
                    return;
                }
            }

            if (Pressed(Keys.E) || Pressed(Keys.Enter))
                EnterArenaCharacterSelect((ArenaMatchType)_arenaModeIndex);
        }

        private void DrawArenaModeSelect(Vector2 viewportSize)
        {
            _spriteBatch.Draw(_whitePixel, new Rectangle(0, 0, (int)viewportSize.X, (int)viewportSize.Y), new Color(20, 20, 30));
            if (_font == null)
                return;

            string title = "Arena - choose a match";
            Vector2 titleSize = _font.MeasureString(title);
            _spriteBatch.DrawString(_font, title, new Vector2((viewportSize.X - titleSize.X) / 2f, 160), Color.White);

            var rects = GetArenaModeRects(viewportSize);
            for (int i = 0; i < rects.Length; i++)
            {
                bool selected = i == _arenaModeIndex;
                _spriteBatch.Draw(_whitePixel, rects[i], selected ? new Color(255, 200, 0, 220) : new Color(60, 60, 70));
                DrawTextCentered(ArenaModeLabels[i], rects[i], selected ? Color.Black : Color.White);
                Vector2 descSize = _font.MeasureString(ArenaModeDescriptions[i]) * 0.8f;
                _spriteBatch.DrawString(_font, ArenaModeDescriptions[i],
                    new Vector2((viewportSize.X - descSize.X) / 2f, rects[i].Bottom + 6), Color.LightGray, 0f, Vector2.Zero, 0.8f, SpriteEffects.None, 0f);
            }

            string hint = "W/S or mouse to choose - Click or E to confirm - Esc to go back";
            Vector2 hintSize = _font.MeasureString(hint);
            _spriteBatch.DrawString(_font, hint, new Vector2((viewportSize.X - hintSize.X) / 2f, viewportSize.Y - 60), Color.Gray);
        }

        // ------------------------------------------------------------------ character select

        /// <summary>Four fresh casters (portrait order: Sorcerer, Warrior, Cleric, Hunter) for the normal character-select screen.</summary>
        private void EnterArenaCharacterSelect(ArenaMatchType type)
        {
            ResetArenaState();
            RememberMatchMode(MatchMode.Arena);
            _arenaActive = true;
            _arenaMatchType = type;
            _testModeActive = false;
            _openWorldModeActive = false;
            _activeDebugScenario = null;
            _playerUnit = null;
            _playerHero = null;

            _units.Clear();
            _units.AddRange(NewArenaCasters());
            _selectedCharacterIndex = 0;
            _gameState = GameState.CharacterSelect;
        }

        private static List<BaseUnit> NewArenaCasters() => new List<BaseUnit>
        {
            new ApprenticeSorcerer(),
            new ApprenticeWarrior(),
            new ApprenticeCleric(),
            new ApprenticeHunter(),
        };

        private string ArenaCharacterSelectTitle() => _arenaMatchType == ArenaMatchType.Team
            ? $"Team match - select two characters ({_arenaCharacterPicks.Count}/2)"
            : "Free for all - select your character";

        /// <summary>Character select's confirm while in Arena: Free for all starts at once; Team match toggles a pick and starts on the second.</summary>
        private void ArenaConfirmCharacter()
        {
            int index = _selectedCharacterIndex;
            if (_arenaMatchType == ArenaMatchType.FreeForAll)
            {
                StartArenaMatch(new List<int> { index });
                return;
            }

            if (_arenaCharacterPicks.Contains(index))
                _arenaCharacterPicks.Remove(index); // un-pick
            else
                _arenaCharacterPicks.Add(index);

            if (_arenaCharacterPicks.Count == 2)
                StartArenaMatch(_arenaCharacterPicks.ToList());
        }

        /// <summary>Restart Match: same match type and characters, a fresh Round 1.</summary>
        private void RestartArenaMatch()
        {
            var picks = _arenaLastPicks?.ToList() ?? new List<int> { 0 };
            var type = _arenaMatchType;
            EnterArenaCharacterSelect(type);
            StartArenaMatch(picks);
        }

        // ------------------------------------------------------------------ match setup

        private void StartArenaMatch(List<int> picks)
        {
            _arenaLastPicks = picks.ToList();
            var casters = _units.ToList(); // the 4 character-select casters
            var mine = picks.Select(i => casters[i]).ToList();
            var others = casters.Where(c => !mine.Contains(c)).OrderBy(_ => _arenaRandom.Next()).ToList();

            _arenaPlayerUnits.Clear();
            _arenaPlayerUnits.AddRange(mine);
            foreach (var c in casters)
            {
                c.TeamLeader = null;
                c.TeamName = null;
            }

            // Who stands on which half: the player's side is always the west.
            List<BaseUnit> west, east;
            if (_arenaMatchType == ArenaMatchType.Team)
            {
                mine[1].TeamLeader = mine[0];
                mine[0].TeamName = "Your Team";
                others[1].TeamLeader = others[0];
                others[0].TeamName = "Rival Team";
                west = mine;
                east = others;
            }
            else
            {
                west = new List<BaseUnit> { mine[0], others[0] }; // a random rival shares your half
                east = new List<BaseUnit> { others[1], others[2] };
            }

            _playerUnit = mine[0];
            _playerHero = mine[0];

            foreach (var c in casters)
                ArenaPrepareCaster(c);

            GameLogger.ResetForNewMatch();
            _hasLoggedAnyUnitTurn = false;
            StartArenaRound1(west, east);
        }

        /// <summary>Level 10 (stats grown by real level-ups), its one starting weapon, no deck and an empty hand.</summary>
        private void ArenaPrepareCaster(BaseUnit caster)
        {
            caster.SetLevel(ArenaStartingLevel); // real level-ups, so stats grow (AP doesn't)
            foreach (var weapon in caster.Inventory.ToList())
                caster.RemoveFromInventory(weapon);
            Weapon starting = caster.Class switch
            {
                HeroClass.Sorcerer => WeaponCatalog.RhinewoodStaff,
                HeroClass.Cleric => WeaponCatalog.LightMace,
                HeroClass.Warrior => WeaponCatalog.IronSword,
                HeroClass.Hunter => WeaponCatalog.Longbow,
                _ => null,
            };
            caster.EquippedWeapon = null;
            if (starting != null && caster.TryAddToInventory(starting))
                caster.EquippedWeapon = starting;

            _unitDecks[caster] = new List<object>(); // Arena casters have no deck - cards come from picks and pickups
            _unitHands[caster] = new List<object>();
            _unitDiscardPiles[caster] = new List<object>();
        }

        // ------------------------------------------------------------------ round 1

        private void StartArenaRound1(List<BaseUnit> west, List<BaseUnit> east)
        {
            _arenaRound = 1;
            _arenaRoundOver = false;
            _arenaSideDone[0] = _arenaSideDone[1] = false;
            _arenaMonsters.Clear();
            _arenaCardPickups.Clear();

            int width = ArenaHalfWidth * 2 + 1;
            _arenaWallCol = ArenaHalfWidth;
            _hexGrid = new HexGrid(width, ArenaMapHeight, tileSize: 32f);
            _map = BuildArenaSplitMap(width, ArenaMapHeight, _arenaWallCol);
            _console.SetMap(_map);

            // Map objects first (trees block tiles), then everything else goes on tiles reachable
            // from each side's own start, so nothing ends up walled off by terrain.
            _units.Clear();
            ArenaClearBoardState();
            SeedMapObjects();

            var casters = west.Concat(east).ToList();
            var sides = new[] { west, east };
            for (int side = 0; side < 2; side++)
            {
                int edgeCol = side == 0 ? 0 : width - 1;
                var top = ArenaFindOpenTile(side, (edgeCol, 1), null);
                var reachable = ArenaReachableFrom(top);
                var bottom = ArenaFindOpenTile(side, (edgeCol, ArenaMapHeight - 2), reachable);

                var spots = new[] { top, bottom };
                for (int i = 0; i < sides[side].Count; i++)
                {
                    var caster = sides[side][i];
                    caster.Position = _hexGrid.HexToWorld(spots[i].col, spots[i].row);
                    caster.HP = caster.MaxHP;
                    caster.CurrentMP = caster.MaxMP;
                    caster.CurrentAP = caster.MaxAP;
                    _units.Add(caster);
                }

                // Roachlins: spread out at random, at least 4 tiles from either caster.
                BaseUnit priest = null;
                var pack = new List<BaseUnit>();
                for (int i = 0; i < ArenaRoachlinsPerSide + 1; i++)
                {
                    var card = i == 0 ? SummonCatalog.DuskRoachlinPriest : SummonCatalog.DuskRoachlin;
                    var tile = ArenaPickSpawnTile(side, reachable, spots, minDistance: 4);
                    if (tile == null)
                        continue;
                    var monster = CreateSummonUnit(card, _hexGrid.HexToWorld(tile.Value.col, tile.Value.row));
                    monster.Owner = null;
                    monster.Factions.Remove(Faction.Wild); // a real opponent (full AI), not a wild critter
                    monster.LoadContent(Content, GraphicsDevice);
                    priest ??= monster;
                    monster.TeamLeader = priest == monster ? null : priest;
                    pack.Add(monster);
                    _units.Add(monster);
                    _arenaMonsters[monster] = side;
                }
                if (priest != null)
                    priest.TeamName = side == 0 ? "West Roachlins" : "East Roachlins";

                // Five cards lying around.
                for (int i = 0; i < ArenaCardPickupsPerSide; i++)
                {
                    var tile = ArenaPickSpawnTile(side, reachable, spots, minDistance: 2);
                    if (tile != null)
                        _arenaCardPickups.Add(new ArenaCardPickup { Tile = tile.Value });
                }
            }

            foreach (var caster in casters)
                caster.LoadContent(Content, GraphicsDevice);

            ArenaStartTurnSystem();
            ShowCombatMessage("Round 1: clear your half of the arena - 4 Dusk Roachlins and a Priest.");
            GameLogger.Log($"[arena] Round 1 ({_arenaMatchType}): west {string.Join(", ", west.Select(u => u.Name))} | east {string.Join(", ", east.Select(u => u.Name))}");

            BeginArenaCardPicks();
        }

        /// <summary>A procedural half, mirrored onto the other side (both halves get the same terrain), with a solid wall column between them.</summary>
        private Map BuildArenaSplitMap(int width, int height, int wallCol)
        {
            var half = new MapGenerator(Environment.TickCount).GenerateMap(wallCol, height, scale: 0.08f, octaves: 4);
            var map = new Map(width, height) { Name = "Arena - Round 1", BiomeType = half.BiomeType };
            for (int col = 0; col < width; col++)
            {
                for (int row = 0; row < height; row++)
                {
                    var tile = map.GetTile(col, row);
                    if (col == wallCol)
                    {
                        tile.Type = "wall";
                        tile.Passable = false;
                        continue;
                    }
                    var source = half.GetTile(col < wallCol ? col : width - 1 - col, row);
                    tile.Type = source.Type;
                    tile.Passable = source.Passable;
                    tile.Height = source.Height;
                }
            }
            return map;
        }

        /// <summary>Hazards, traps, items and other leftovers from whatever ran before - the fresh board starts clean.</summary>
        private void ArenaClearBoardState()
        {
            _placedTraps.Clear();
            _flameTiles.Clear();
            _brambles.Clear();
            _lightBeams.Clear();
            ClearChannelsAndProjectiles();
            _droppedItems.Clear();
            _openWorldChunkCache.Clear();
        }

        /// <summary>Every tile walkable from `start` (terrain and trees only - units ignored).</summary>
        private HashSet<(int col, int row)> ArenaReachableFrom((int col, int row) start)
        {
            var none = new HashSet<(int col, int row)>();
            var reach = Pathfinder.GetReachableTiles(_hexGrid, _map, start, 1, 999f, none, none);
            var tiles = reach.Keys.ToHashSet();
            tiles.Add(start);
            return tiles;
        }

        private bool ArenaTileOpen((int col, int row) hex)
        {
            var occupied = _units.Select(HexOf).ToHashSet();
            var tile = _map.GetTile(hex.col, hex.row);
            return tile != null && tile.Type != "water" && Pathfinder.IsPassable(_hexGrid, _map, hex.col, hex.row, occupied)
                && !_arenaCardPickups.Any(p => p.Tile == hex);
        }

        /// <summary>The open tile on `side` nearest `near` (and in `reachable`, if given).</summary>
        private (int col, int row) ArenaFindOpenTile(int side, (int col, int row) near, HashSet<(int col, int row)> reachable)
        {
            var best = (col: -1, row: -1);
            int bestDistance = int.MaxValue;
            for (int col = 0; col < _hexGrid.Width; col++)
            {
                for (int row = 0; row < _hexGrid.Height; row++)
                {
                    var hex = (col, row);
                    if (ArenaSide(hex) != side || !ArenaTileOpen(hex) || (reachable != null && !reachable.Contains(hex)))
                        continue;
                    int d = _hexGrid.GetDistance(col, row, near.col, near.row);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = hex;
                    }
                }
            }
            return best.col >= 0 ? best : near;
        }

        /// <summary>A random open, reachable tile on `side`, at least `minDistance` from every tile in `avoid` (relaxed if nothing qualifies).</summary>
        private (int col, int row)? ArenaPickSpawnTile(int side, HashSet<(int col, int row)> reachable, (int col, int row)[] avoid, int minDistance)
        {
            for (int min = minDistance; min >= 0; min--)
            {
                var candidates = reachable
                    .Where(h => ArenaSide(h) == side && ArenaTileOpen(h) && avoid.All(a => HexDistance(a, h) >= min))
                    .ToList();
                if (candidates.Count > 0)
                    return candidates[_arenaRandom.Next(candidates.Count)];
            }
            return null;
        }

        private void ArenaStartTurnSystem()
        {
            AttackResolver.Barrier = ArenaWallBetween; // also set in Initialize - the wall stops every attack shape
            _testModeActive = false;
            _turnSystem = new TurnSystem(_units);
            HookChannelingEvents();
            _turnSystem.UnitTurnStarted += LogUnitTurnDivider;
            _turnSystem.UnitTurnStarted += LogUnitAggro;
            _turnSystem.UnitTurnStarted += ApplyManaAuras;
            _turnSystem.UnitTurnStarted += ApplyAllyAuras;
            _turnSystem.UnitTurnStarted += ApplyGrabPassiveDrop;
            _turnSystem.UnitTurnStarted += TickWeather;
            _turnSystem.UnitTurnEnded += RainEndOfTurnSweep;
            _turnSystem.UnitTurnStarted += TickFireAndFlames;
            _turnSystem.UnitTurnStarted += TickBrambles;
            _turnSystem.TimedEffectDamageDealt += ShowTimedEffectDamage;
            _turnSystem.StatusEffectEscalated += ShowStatusEffectEscalated;
            _turnSystem.UnitTurnStarted += ResetCombatMessageCount;
            LogUnitTurnDivider(_turnSystem.CurrentUnit);
            LogUnitAggro(_turnSystem.CurrentUnit);
            ApplyManaAuras(_turnSystem.CurrentUnit);
            ApplyAllyAuras(_turnSystem.CurrentUnit);
            _lastFireTickTurn = -1;
            _lastBrambleTickTurn = -1;
            _weather = WeatherSystem.ForBiome(_map.BiomeType);
            _lastWeatherTickTurn = -1;
            TickWeather(_turnSystem.CurrentUnit);
            ResetCombatMessageCount(_turnSystem.CurrentUnit);

            _renderer.CameraPosition = _playerUnit.Position;
            _cameraTarget = _playerUnit.Position;
            _cameraZoomTarget = 2.5f;
            _lastTurnStartUnit = null;
            _hasAutoAdvancedThisTurn = false;
            _hasAiActedThisTurn = false;

            _turnMenuActive = false;
            _cardMenuActive = false;
            _itemsMenuActive = false;
            _itemDetailActive = false;
            _attackMenuActive = false;
            _targetingModeActive = false;
            _coneAimingModeActive = false;
            _teleportModeActive = false;
            _allyTargetModeActive = false;
            _skillShotModeActive = false;
            _enchantModeActive = false;
            _enchantTargetUnit = null;
            _cleanseModeActive = false;
            _cleanseTarget = null;
            _revealModeActive = false;
            _tameBeastModeActive = false;
            _trapPlacementModeActive = false;
            _leapModeActive = false;
            _releaseModeActive = false;
            _abilitiesMenuActive = false;
            _abilityPortalPlacementModeActive = false;
            _summonPlacementModeActive = false;
            _portalPlacementModeActive = false;
            _movementModeActive = false;
            _viewingMap = false;
        }

        // ------------------------------------------------------------------ round progress

        /// <summary>
        /// Per frame while a split round runs: a side is done once its Roachlins are all dead or
        /// its casters are all down; the round ends when both are. Returns true when it just ended
        /// (GameState is now MatchOver, showing the round result).
        /// </summary>
        private bool UpdateArenaRound()
        {
            if (!_arenaActive || _arenaRoundOver || _arenaWallCol < 0)
                return false;

            for (int side = 0; side < 2; side++)
            {
                if (_arenaSideDone[side])
                    continue;
                bool monstersLeft = _arenaMonsters.Any(m => m.Value == side && m.Key.IsAlive);
                bool castersUp = _units.Any(u => u.Class != HeroClass.None && !u.IsFainted && ArenaSide(HexOf(u)) == side);
                if (monstersLeft && castersUp)
                    continue;

                _arenaSideDone[side] = true;
                string name = side == 0 ? "west" : "east";
                string what = monstersLeft ? "has no casters left standing" : "is clear of Roachlins";
                ShowCombatMessage($"The {name} half {what}." + (_arenaSideDone[1 - side] ? "" : " Waiting for the other half."));
                GameLogger.Log($"[arena] Round {_arenaRound}: {name} side done ({what})");
            }

            if (!_arenaSideDone[0] || !_arenaSideDone[1])
                return false;

            _arenaRoundOver = true;
            _arenaMatchOverText = $"Round {_arenaRound} complete!";
            _arenaMatchOverSubtext = "Round 2 isn't built yet. Press E to return to the Start Menu.";
            _matchWinner = null;
            _gameState = GameState.MatchOver;
            return true;
        }

        /// <summary>Match-over text for a decided Arena match (a whole team down).</summary>
        private void SetArenaWinnerText(BaseUnit winnerRoot)
        {
            if (winnerRoot == null)
                _arenaMatchOverText = "Draw!";
            else if (_arenaMatchType == ArenaMatchType.Team)
                _arenaMatchOverText = _arenaPlayerUnits.Any(u => GetTeamRoot(u) == winnerRoot) ? "Your team wins!" : "The rival team wins!";
            else
                _arenaMatchOverText = _arenaPlayerUnits.Contains(winnerRoot) ? $"{winnerRoot.Name} survives - you win!" : $"{winnerRoot.Name} is the last one standing.";
            _arenaMatchOverSubtext = "Press E to return to the Start Menu.";
        }

        // ------------------------------------------------------------------ cards on the ground

        /// <summary>A caster on a card's tile (walking over it counts) picks it up: a random spell for its class, or a generic one.</summary>
        private void UpdateArenaCardPickups()
        {
            if (!_arenaActive || _arenaCardPickups.Count == 0)
                return;

            foreach (var pickup in _arenaCardPickups.ToList())
            {
                var caster = _units.FirstOrDefault(u => u.Class != HeroClass.None && u.IsAlive && !u.IsFainted && HexOf(u) == pickup.Tile);
                if (caster == null)
                    continue;
                var hand = EnsureHandInitialized(caster);
                if (hand.Count >= MaxHandSize)
                    continue;

                var pool = ArenaCardPool(caster);
                if (pool.Count == 0)
                    continue;
                var card = pool[_arenaRandom.Next(pool.Count)];
                hand.Add(card);
                _arenaCardPickups.Remove(pickup);

                bool mine = GetTeamRoot(caster) == GetTeamRoot(_playerUnit);
                ShowCombatMessage(mine ? $"{caster.Name} picks up a card: {card.Name}!" : $"{caster.Name} picks up a card.");
                GameLogger.Log($"[arena] {caster.Name} picks up {card.Name} at ({pickup.Tile.col}, {pickup.Tile.row})");
            }
        }

        private void DrawArenaCardPickups(HashSet<(int col, int row)> fogVisibleTiles)
        {
            foreach (var pickup in _arenaCardPickups)
            {
                if (fogVisibleTiles != null && !fogVisibleTiles.Contains(pickup.Tile))
                    continue;
                var center = _hexGrid.HexToWorld(pickup.Tile.col, pickup.Tile.row);
                var outer = new Rectangle((int)(center.X - 6), (int)(center.Y - 8), 12, 16);
                var inner = new Rectangle(outer.X + 1, outer.Y + 1, outer.Width - 2, outer.Height - 2);
                _spriteBatch.Draw(_whitePixel, outer, new Color(60, 40, 90));
                _spriteBatch.Draw(_whitePixel, inner, new Color(235, 215, 160));
                _spriteBatch.Draw(_whitePixel, new Rectangle(inner.X + 3, inner.Y + 4, inner.Width - 6, inner.Height - 8), new Color(120, 80, 180));
            }
        }

        // ------------------------------------------------------------------ card picks (3 of 5, one Mulligan)

        /// <summary>`caster`'s class spells plus generic ones it's high enough level to cast.</summary>
        private List<SpellCard> ArenaCardPool(BaseUnit caster) =>
            SpellCatalog.GetSpellsForClass(caster.Class).Where(c => c.Effect.MPCost <= caster.Level).ToList();

        private List<SpellCard> ArenaDrawOffer(BaseUnit caster) =>
            ArenaCardPool(caster).OrderBy(_ => _arenaRandom.Next()).Take(ArenaCardOfferSize).ToList();

        /// <summary>Round start: empty every caster's hand; the AI picks at once, the player's casters get the pick screen one by one.</summary>
        private void BeginArenaCardPicks()
        {
            _arenaPickQueue.Clear();
            foreach (var caster in _units.Where(u => u.Class != HeroClass.None))
            {
                _unitHands[caster] = new List<object>();
                _arenaMulligansLeft[caster] = ArenaMulligansPerRound;
                if (_arenaPlayerUnits.Contains(caster))
                    _arenaPickQueue.Enqueue(caster);
                else
                    ArenaAiPickCards(caster);
            }
            NextArenaCardPick();
        }

        private void NextArenaCardPick()
        {
            if (_arenaPickQueue.Count == 0)
            {
                _arenaPickUnit = null;
                _gameState = GameState.Playing;
                return;
            }
            _arenaPickUnit = _arenaPickQueue.Dequeue();
            _arenaPickOffer = ArenaDrawOffer(_arenaPickUnit);
            _arenaPickChosen.Clear();
            _arenaPickCursor = 0;
            _gameState = GameState.ArenaCardPick;
        }

        /// <summary>The AI keeps the 3 it likes best: damage first, then heals, then the rest (some randomness so it isn't predictable).</summary>
        private void ArenaAiPickCards(BaseUnit caster)
        {
            var offer = ArenaDrawOffer(caster);
            float Score(SpellCard c)
            {
                var m = c.Effect;
                float score = SpellCastsAsAttack(c) || (m.Projectile != null && m.BaseDamage > 0) ? 3f
                    : (m.HealFlat > 0 || m.HealPercentMaxHP > 0f) ? 2.5f
                    : 1.5f;
                return score + (float)_arenaRandom.NextDouble() * 1.5f;
            }
            var kept = offer.OrderByDescending(Score).Take(ArenaCardPicks).ToList();
            _unitHands[caster] = kept.Cast<object>().ToList();
            GameLogger.Log($"[arena] {caster.Name} (AI) picks {string.Join(", ", kept.Select(c => c.Name))} from {string.Join(", ", offer.Select(c => c.Name))}");
        }

        private void ArenaMulligan()
        {
            if (_arenaPickUnit == null || _arenaMulligansLeft.GetValueOrDefault(_arenaPickUnit) <= 0)
                return;
            _arenaMulligansLeft[_arenaPickUnit]--;
            _arenaPickOffer = ArenaDrawOffer(_arenaPickUnit);
            _arenaPickChosen.Clear();
            _arenaPickCursor = 0;
        }

        private void ArenaConfirmPicks()
        {
            int needed = Math.Min(ArenaCardPicks, _arenaPickOffer.Count);
            if (_arenaPickUnit == null || _arenaPickChosen.Count != needed)
                return;
            var kept = _arenaPickChosen.OrderBy(i => i).Select(i => _arenaPickOffer[i]).ToList();
            _unitHands[_arenaPickUnit] = kept.Cast<object>().ToList();
            GameLogger.Log($"[arena] {_arenaPickUnit.Name} picks {string.Join(", ", kept.Select(c => c.Name))}");
            NextArenaCardPick();
        }

        private void ArenaTogglePick(int index)
        {
            if (index < 0 || index >= _arenaPickOffer.Count)
                return;
            if (!_arenaPickChosen.Remove(index) && _arenaPickChosen.Count < ArenaCardPicks)
                _arenaPickChosen.Add(index);
        }

        private void ArenaActivatePickCursor()
        {
            if (_arenaPickCursor < ArenaCardOfferSize)
                ArenaTogglePick(_arenaPickCursor);
            else if (_arenaPickCursor == ArenaCardOfferSize)
                ArenaMulligan();
            else
                ArenaConfirmPicks();
        }

        private (Rectangle[] cards, Rectangle mulligan, Rectangle confirm) GetArenaPickRects(Vector2 viewportSize)
        {
            int count = Math.Max(1, _arenaPickOffer.Count);
            const int gap = 16;
            int cardWidth = Math.Min(200, (int)((viewportSize.X - 80 - gap * (count - 1)) / count));
            int cardHeight = (int)(cardWidth * 1.35f);
            int total = count * cardWidth + (count - 1) * gap;
            int x0 = (int)((viewportSize.X - total) / 2f);
            int y0 = (int)(viewportSize.Y / 2f - cardHeight / 2f - 30);
            var cards = new Rectangle[count];
            for (int i = 0; i < count; i++)
                cards[i] = new Rectangle(x0 + i * (cardWidth + gap), y0, cardWidth, cardHeight);

            const int buttonWidth = 220, buttonHeight = 44;
            int by = y0 + cardHeight + 30;
            var mulligan = new Rectangle((int)(viewportSize.X / 2f) - buttonWidth - 10, by, buttonWidth, buttonHeight);
            var confirm = new Rectangle((int)(viewportSize.X / 2f) + 10, by, buttonWidth, buttonHeight);
            return (cards, mulligan, confirm);
        }

        private void HandleArenaCardPickInput(KeyboardState keyboardState, MouseState mouseState)
        {
            bool Pressed(Keys k) => keyboardState.IsKeyDown(k) && !_previousKeyboardState.IsKeyDown(k);
            int slots = ArenaCardOfferSize + 2;

            if (Pressed(Keys.D) || Pressed(Keys.Right))
                _arenaPickCursor = (_arenaPickCursor + 1) % slots;
            if (Pressed(Keys.A) || Pressed(Keys.Left))
                _arenaPickCursor = (_arenaPickCursor - 1 + slots) % slots;
            if (Pressed(Keys.S) || Pressed(Keys.Down))
                _arenaPickCursor = _arenaPickCursor < ArenaCardOfferSize ? ArenaCardOfferSize + 1 : _arenaPickCursor;
            if (Pressed(Keys.W) || Pressed(Keys.Up))
                _arenaPickCursor = _arenaPickCursor >= ArenaCardOfferSize ? 0 : _arenaPickCursor;
            if (Pressed(Keys.M))
                ArenaMulligan();

            var (cards, mulligan, confirm) = GetArenaPickRects(new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height));
            bool clicked = mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released;
            bool moved = mouseState.X != _previousMouseState.X || mouseState.Y != _previousMouseState.Y;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].Contains(mouseState.X, mouseState.Y))
                {
                    if (moved || clicked) _arenaPickCursor = i;
                    if (clicked) ArenaTogglePick(i);
                }
            }
            if (mulligan.Contains(mouseState.X, mouseState.Y))
            {
                if (moved || clicked) _arenaPickCursor = ArenaCardOfferSize;
                if (clicked) ArenaMulligan();
            }
            if (confirm.Contains(mouseState.X, mouseState.Y))
            {
                if (moved || clicked) _arenaPickCursor = ArenaCardOfferSize + 1;
                if (clicked) { ArenaConfirmPicks(); return; }
            }

            if (Pressed(Keys.E) || Pressed(Keys.Enter) || Pressed(Keys.Space))
                ArenaActivatePickCursor();
        }

        private void DrawArenaCardPick(Vector2 viewportSize)
        {
            _spriteBatch.Draw(_whitePixel, new Rectangle(0, 0, (int)viewportSize.X, (int)viewportSize.Y), new Color(20, 20, 30));
            if (_font == null || _arenaPickUnit == null)
                return;

            string title = $"Round {_arenaRound} - {_arenaPickUnit.Name}: choose {ArenaCardPicks} of {_arenaPickOffer.Count} cards";
            Vector2 titleSize = _font.MeasureString(title);
            _spriteBatch.DrawString(_font, title, new Vector2((viewportSize.X - titleSize.X) / 2f, 50), Color.White);

            var (cards, mulligan, confirm) = GetArenaPickRects(viewportSize);
            for (int i = 0; i < cards.Length && i < _arenaPickOffer.Count; i++)
            {
                var card = _arenaPickOffer[i];
                bool chosen = _arenaPickChosen.Contains(i);
                bool hovered = _arenaPickCursor == i;
                Color border = chosen ? Color.LimeGreen : hovered ? Color.Gold : new Color(70, 70, 85);
                var r = cards[i];
                _spriteBatch.Draw(_whitePixel, new Rectangle(r.X - 4, r.Y - 4, r.Width + 8, r.Height + 8), border);
                _spriteBatch.Draw(_whitePixel, r, chosen ? new Color(30, 55, 35) : new Color(35, 35, 48));

                float y = r.Y + 10;
                foreach (var line in WrapTextAtScale(card.Name, r.Width - 16, 1f))
                {
                    _spriteBatch.DrawString(_font, line, new Vector2(r.X + 8, y), Color.Gold);
                    y += 20;
                }
                string meta = $"{card.ClassLabel}   AP {card.Effect.APCost}  MP {card.Effect.MPCost}";
                _spriteBatch.DrawString(_font, meta, new Vector2(r.X + 8, y), Color.LightBlue, 0f, Vector2.Zero, 0.7f, SpriteEffects.None, 0f);
                y += 20;
                foreach (var line in WrapTextAtScale(card.Description ?? "", r.Width - 16, 0.7f))
                {
                    if (y > r.Bottom - 30)
                    {
                        _spriteBatch.DrawString(_font, "...", new Vector2(r.X + 8, y), Color.LightGray, 0f, Vector2.Zero, 0.7f, SpriteEffects.None, 0f);
                        break;
                    }
                    _spriteBatch.DrawString(_font, line, new Vector2(r.X + 8, y), Color.LightGray, 0f, Vector2.Zero, 0.7f, SpriteEffects.None, 0f);
                    y += 15;
                }
                if (chosen)
                    DrawTextCentered("PICKED", new Rectangle(r.X, r.Bottom - 26, r.Width, 22), Color.LimeGreen);
            }

            int mulligansLeft = _arenaMulligansLeft.GetValueOrDefault(_arenaPickUnit);
            bool canMulligan = mulligansLeft > 0;
            bool mulliganHovered = _arenaPickCursor == ArenaCardOfferSize;
            _spriteBatch.Draw(_whitePixel, mulligan, !canMulligan ? new Color(40, 40, 45) : mulliganHovered ? new Color(255, 200, 0, 220) : new Color(60, 60, 70));
            DrawTextCentered($"Mulligan ({mulligansLeft} left)", mulligan, !canMulligan ? Color.Gray : mulliganHovered ? Color.Black : Color.White);

            int needed = Math.Min(ArenaCardPicks, _arenaPickOffer.Count);
            bool ready = _arenaPickChosen.Count == needed;
            bool confirmHovered = _arenaPickCursor == ArenaCardOfferSize + 1;
            _spriteBatch.Draw(_whitePixel, confirm, !ready ? new Color(40, 40, 45) : confirmHovered ? new Color(255, 200, 0, 220) : new Color(50, 110, 60));
            DrawTextCentered($"Confirm ({_arenaPickChosen.Count}/{needed})", confirm, !ready ? Color.Gray : confirmHovered ? Color.Black : Color.White);

            string hint = "A/D or mouse to move - E or click to pick/unpick - M to Mulligan - Confirm when 3 are picked";
            Vector2 hintSize = _font.MeasureString(hint);
            _spriteBatch.DrawString(_font, hint, new Vector2((viewportSize.X - hintSize.X) / 2f, viewportSize.Y - 60), Color.Gray);
        }

        // ------------------------------------------------------------------ AI

        /// <summary>No enemies in sight: walk to the nearest card on the ground this team can see.</summary>
        private bool TryAiSeekArenaCard(BaseUnit ai)
        {
            if (!_arenaActive || _arenaCardPickups.Count == 0 || ai.Class == HeroClass.None || !CanAiMove(ai) || ai.CurrentAP < 1)
                return false;
            if (EnsureHandInitialized(ai).Count >= MaxHandSize)
                return false;

            var here = HexOf(ai);
            var visible = GetVisibleTilesForTeam(GetTeamRoot(ai));
            var target = _arenaCardPickups
                .Where(p => visible.Contains(p.Tile) && !ArenaWallBetween(here, p.Tile))
                .OrderBy(p => HexDistance(here, p.Tile))
                .FirstOrDefault();
            if (target == null)
                return false;

            GameLogger.Log($"[AI] {ai.Name} heads for the card at ({target.Tile.col}, {target.Tile.row})");
            var before = ai.CurrentAP;
            MoveUnitTowards(ai, target.Tile);
            return ai.CurrentAP < before || ai.IsMoving;
        }
    }
}
