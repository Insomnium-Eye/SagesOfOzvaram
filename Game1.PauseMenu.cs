using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Pause menu (Escape mid-match): Resume / Restart Match / Quit Game. Restart rebuilds the
    /// match in the same mode it was started in (Arena, Debug or Open World), and for Arena/Open
    /// World skips character select by re-picking the same character.
    /// </summary>
    public partial class Game1
    {
        private enum MatchMode { Arena, Debug, OpenWorld }

        private static readonly string[] PauseMenuLabels = { "Resume", "Restart Match", "Quit Game" };

        private bool _pauseMenuActive;
        private int _pauseMenuIndex;
        private MatchMode _currentMatchMode = MatchMode.Arena;

        /// <summary>Which mode the running match was started in - set by ConfirmStartMenuSelection so Restart knows what to rebuild.</summary>
        private void RememberMatchMode(MatchMode mode) => _currentMatchMode = mode;

        private void OpenPauseMenu()
        {
            _pauseMenuActive = true;
            _pauseMenuIndex = 0;
        }

        private void HandlePauseMenuInput(KeyboardState keyboardState, MouseState mouseState)
        {
            bool Pressed(Keys k) => keyboardState.IsKeyDown(k) && !_previousKeyboardState.IsKeyDown(k);

            if (Pressed(Keys.Escape))
            {
                _pauseMenuActive = false;
                return;
            }
            if (Pressed(Keys.S))
                _pauseMenuIndex = (_pauseMenuIndex + 1) % PauseMenuLabels.Length;
            if (Pressed(Keys.W))
                _pauseMenuIndex = (_pauseMenuIndex - 1 + PauseMenuLabels.Length) % PauseMenuLabels.Length;

            var viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            var rects = GetPauseMenuOptionRects(viewportSize);
            for (int i = 0; i < rects.Length; i++)
            {
                if (!rects[i].Contains(mouseState.X, mouseState.Y))
                    continue;
                _pauseMenuIndex = i;
                if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
                {
                    ConfirmPauseMenuSelection();
                    return;
                }
            }

            if (Pressed(Keys.E) || Pressed(Keys.Enter))
                ConfirmPauseMenuSelection();
        }

        private void ConfirmPauseMenuSelection()
        {
            switch (_pauseMenuIndex)
            {
                case 0:
                    _pauseMenuActive = false;
                    break;
                case 1:
                    RestartMatch();
                    break;
                default:
                    Exit();
                    break;
            }
        }

        /// <summary>
        /// Throw the current match away and start a fresh one in the same mode: new map, new
        /// units, fresh decks/hands, turn 1. Arena and Open World re-pick the character the
        /// player chose last time instead of going back through character select.
        /// </summary>
        private void RestartMatch()
        {
            int characterIndex = _selectedCharacterIndex;
            ClearTransientMatchState();

            switch (_currentMatchMode)
            {
                case MatchMode.Debug:
                    EnterTestMode(_activeDebugScenario);
                    _cameraTarget = _turnSystem.CurrentUnit.Position;
                    _hasAutoAdvancedThisTurn = false;
                    _hasAiActedThisTurn = false;
                    break;
                case MatchMode.OpenWorld:
                    EnterOpenWorldMode();
                    _selectedCharacterIndex = characterIndex;
                    ConfirmCharacterSelection();
                    break;
                default:
                    if (_arenaLastPicks != null)
                    {
                        RestartArenaMatch(); // same match type and characters, fresh Round 1
                        break;
                    }
                    EnterOriginalMode();
                    _selectedCharacterIndex = characterIndex;
                    ConfirmCharacterSelection();
                    break;
            }

            ShowCombatMessage("Match restarted.");
        }

        /// <summary>UI/animation state that belongs to the old match and isn't reset by the Enter*Mode functions themselves.</summary>
        private void ClearTransientMatchState()
        {
            _aiTurn = null; // an AI turn mid-way through its actions
            _aiEnchantedWeapons.Clear();
            _pauseMenuActive = false;
            _consoleOpen = false;
            _tileMenuActive = false;
            _openTooltip = null;
            _inspectPanelSubject = null;
            _matchWinner = null;
            _activeAttackEffects.Clear();
            _activeHitReactions.Clear();
            _activeDamageNumbers.Clear();
            _activeAggroIndicators.Clear();
            _targetCandidates.Clear();
            _treeTargetCandidates.Clear();
            _allyTargetCandidates.Clear();
            _tameBeastCandidates.Clear();
            _leapValidTargets.Clear();
            _pendingMove = null;
            _pendingSourceWeapon = null;
            _pendingSpellCard = null;
        }

        private Rectangle[] GetPauseMenuOptionRects(Vector2 viewportSize)
        {
            const int width = 260, height = 44, gap = 14;
            int totalHeight = PauseMenuLabels.Length * height + (PauseMenuLabels.Length - 1) * gap;
            int x = (int)(viewportSize.X - width) / 2;
            int y = (int)(viewportSize.Y - totalHeight) / 2 + 20;
            var rects = new Rectangle[PauseMenuLabels.Length];
            for (int i = 0; i < rects.Length; i++)
                rects[i] = new Rectangle(x, y + i * (height + gap), width, height);
            return rects;
        }

        /// <summary>Dims the battlefield and draws the pause options on top (screen space - call inside a plain _spriteBatch.Begin()).</summary>
        private void DrawPauseMenu(Vector2 viewportSize)
        {
            _spriteBatch.Draw(_whitePixel, new Rectangle(0, 0, (int)viewportSize.X, (int)viewportSize.Y), new Color(0, 0, 0, 170));
            if (_font == null)
                return;

            var rects = GetPauseMenuOptionRects(viewportSize);
            string title = "Paused";
            Vector2 titleSize = _font.MeasureString(title);
            _spriteBatch.DrawString(_font, title, new Vector2((viewportSize.X - titleSize.X) / 2f, rects[0].Y - titleSize.Y - 24), Color.White);

            for (int i = 0; i < rects.Length; i++)
            {
                bool selected = i == _pauseMenuIndex;
                _spriteBatch.Draw(_whitePixel, rects[i], selected ? new Color(255, 200, 0, 230) : new Color(60, 60, 70, 235));
                string label = PauseMenuLabels[i];
                Vector2 size = _font.MeasureString(label);
                _spriteBatch.DrawString(_font, label,
                    new Vector2(rects[i].X + (rects[i].Width - size.X) / 2f, rects[i].Y + (rects[i].Height - size.Y) / 2f),
                    selected ? Color.Black : Color.White);
            }

            string hint = "Esc to resume - W/S or mouse to choose - E or click to confirm";
            Vector2 hintSize = _font.MeasureString(hint);
            _spriteBatch.DrawString(_font, hint, new Vector2((viewportSize.X - hintSize.X) / 2f, rects[^1].Bottom + 24), Color.Gray);
        }
    }
}
