using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.UI;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Cleanse spells (Move.IsCleanse, e.g. Minor Cleanse): two steps, same shape as Enchant Weapon.
    ///   1. Pick a unit within range (the caster counts) that has at least one cleansable
    ///      affliction (Combat.Afflictions.GetCleansable).
    ///   2. Pick which affliction to remove from a list showing each one's MP cost. Confirming
    ///      pays the move's AP and MPCost + that affliction's cleanse cost, removes it, and
    ///      consumes the card. An affliction the caster can't afford is refused, nothing spent.
    /// E cancels step 1 back to the Cards menu; "Back" in step 2 returns to step 1.
    /// Cleansing a unit on the caster's own team broadcasts the usual cleanse aggro (+2 to every
    /// hostile in range); cleansing an enemy or neutral unit generates none.
    /// </summary>
    public partial class Game1
    {
        private bool _cleanseModeActive;
        private List<BaseUnit> _cleanseCandidates = new List<BaseUnit>();
        private BaseUnit _cleanseTarget;
        private List<Afflictions.Cleansable> _cleanseOptions = new List<Afflictions.Cleansable>();
        private int _cleanseIndex;

        private bool IsCleansePickingUnit => _cleanseModeActive && _cleanseTarget == null;
        private bool IsCleanseMenuOpen => _cleanseModeActive && _cleanseTarget != null;

        private int CleanseTotalCost(Afflictions.Cleansable option) => (_pendingMove?.MPCost ?? 0) + option.Cost;

        private void CastCleanse(SpellCard card)
        {
            var move = card.Effect;
            int apCost = _playerUnit.GetEffectiveAPCost(move, null);
            if (apCost > _playerUnit.CurrentAP || move.MPCost > _playerUnit.CurrentMP)
            {
                ShowCombatMessage($"Not enough AP/MP for {move.Name}.");
                return;
            }

            var casterHex = _hexGrid.WorldToHex(_playerUnit.Position);
            int range = move.GetEffectiveRange(_playerUnit, null);
            _cleanseCandidates = _units.Where(u => !ArenaWallBetween(HexOf(_playerUnit), HexOf(u)) && u.IsAlive
                    && (u == _playerUnit || _hexGrid.GetDistance(casterHex.col, casterHex.row, _hexGrid.WorldToHex(u.Position).col, _hexGrid.WorldToHex(u.Position).row) <= range)
                    && Afflictions.GetCleansable(u).Count > 0)
                .ToList();

            if (_cleanseCandidates.Count == 0)
            {
                ShowCombatMessage($"No one in range has an affliction to cleanse.");
                return;
            }

            _pendingMove = move;
            _pendingSpellCard = card;
            _cleanseTarget = null;
            _cardMenuActive = false;
            _cleanseModeActive = true;
        }

        private void HandleCleanseInput(KeyboardState keyboardState, MouseState mouseState)
        {
            if (IsCleanseMenuOpen)
            {
                HandleCleanseMenuInput(keyboardState, mouseState);
                return;
            }

            if (keyboardState.IsKeyDown(Keys.E) && !_previousKeyboardState.IsKeyDown(Keys.E))
            {
                CancelCleanse(returnToCardMenu: true);
                return;
            }

            if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
            {
                Vector2 viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
                var clickedHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
                var target = _cleanseCandidates.FirstOrDefault(u => _hexGrid.WorldToHex(u.Position) == clickedHex);
                if (target == null)
                    return;

                _cleanseTarget = target;
                _cleanseOptions = Afflictions.GetCleansable(target);
                _cleanseIndex = 0;
            }
        }

        private void HandleCleanseMenuInput(KeyboardState keyboardState, MouseState mouseState)
        {
            int count = _cleanseOptions.Count + 1; // + Back
            bool Pressed(Keys k) => keyboardState.IsKeyDown(k) && !_previousKeyboardState.IsKeyDown(k);

            if (Pressed(Keys.S))
                _cleanseIndex = (_cleanseIndex + 1) % count;
            if (Pressed(Keys.W))
                _cleanseIndex = (_cleanseIndex - 1 + count) % count;

            var viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            var rects = GetCleanseMenuRects(viewportSize);
            for (int i = 0; i < rects.Count; i++)
            {
                if (!rects[i].Contains(mouseState.Position))
                    continue;
                _cleanseIndex = i;
                if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
                {
                    ConfirmCleanseSelection();
                    return;
                }
            }

            if (Pressed(Keys.E))
                ConfirmCleanseSelection();
        }

        private void ConfirmCleanseSelection()
        {
            if (_cleanseIndex >= _cleanseOptions.Count) // Back
            {
                _cleanseTarget = null;
                return;
            }

            var option = _cleanseOptions[_cleanseIndex];
            int mpCost = CleanseTotalCost(option);
            if (mpCost > _playerUnit.CurrentMP)
            {
                ShowCombatMessage($"Not enough MP to cleanse {option.Name} ({mpCost} MP needed, {_playerUnit.CurrentMP} left).");
                return;
            }

            var target = _cleanseTarget;
            _playerUnit.SpendAP(_playerUnit.GetEffectiveAPCost(_pendingMove, null));
            _playerUnit.CurrentMP = Math.Max(0, _playerUnit.CurrentMP - mpCost);
            option.Remove();

            GameLogger.Log($"[cleanse] {_playerUnit.Name} casts {_pendingMove.Name} on {target.Name}: removed {option.Name} for {mpCost} MP");
            _activeHitReactions.Add(new ActiveHitReaction
            {
                Target = target, Duration = 0.6f, NudgeDirection = Vector2.Zero, NudgeScale = 0f,
                Tint = new Color(235, 245, 255),
            });

            // Same rule as healing: only cleansing the caster's own team draws attention.
            if (GetTeamRoot(target) == GetTeamRoot(_playerUnit))
                BroadcastAggroToHostiles(_playerUnit, 2);

            string who = target == _playerUnit ? "themself" : target.Name;
            ShowCombatMessage($"{_playerUnit.Name} casts {_pendingMove.Name} on {who}, removing {option.Name} ({mpCost} MP).");

            if (_pendingSpellCard != null)
                RemoveCardFromHand(_pendingSpellCard);
            CancelCleanse(returnToCardMenu: false);
        }

        private void CancelCleanse(bool returnToCardMenu)
        {
            _cleanseModeActive = false;
            _cleanseTarget = null;
            _cleanseCandidates.Clear();
            _cleanseOptions.Clear();
            _pendingMove = null;
            _pendingSpellCard = null;
            if (returnToCardMenu)
            {
                _cardMenuActive = true;
            }
            else
            {
                _turnMenuIndex = 0;
                _turnMenuActive = true;
            }
        }

        // ------------------------------------------------------------ Drawing

        /// <summary>World-space: every unit that can be cleansed, pale silver-white, brighter under the mouse, with its afflictions listed on hover. Call inside the camera-transformed batch.</summary>
        private void DrawCleanseTargetHighlights(Vector2 viewportSize, MouseState mouseState)
        {
            if (!_cleanseModeActive)
                return;
            var hoveredHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
            foreach (var candidate in _cleanseCandidates)
            {
                bool hovered = IsCleansePickingUnit ? _hexGrid.WorldToHex(candidate.Position) == hoveredHex : candidate == _cleanseTarget;
                Color fill = hovered ? new Color(240, 240, 255, 180) : new Color(190, 200, 230, 110);
                DrawHexFilled(candidate.Position, fill, hovered ? Color.White : Color.LightSteelBlue);

                if (hovered && IsCleansePickingUnit && _font != null)
                {
                    string preview = string.Join(", ", Afflictions.GetCleansable(candidate).Select(o => $"{o.Name} ({CleanseTotalCost(o)} MP)"));
                    Vector2 size = _font.MeasureString(preview) * 0.4f;
                    _spriteBatch.DrawString(_font, RichTextLayout.Sanitize(preview, _font), candidate.Position + new Vector2(-size.X / 2f, 22f),
                        new Color(225, 235, 255), 0f, Vector2.Zero, 0.4f, Microsoft.Xna.Framework.Graphics.SpriteEffects.None, 0f);
                }
            }
        }

        private const int CleanseMenuWidth = 440;

        private List<Rectangle> GetCleanseMenuRects(Vector2 viewportSize)
        {
            var rects = new List<Rectangle>();
            int lineHeight = _font?.LineSpacing ?? 18;
            int x = (int)(viewportSize.X - CleanseMenuWidth) / 2;
            int y = 140 + lineHeight + 16;
            for (int i = 0; i <= _cleanseOptions.Count; i++)
            {
                int h = lineHeight + 12;
                rects.Add(new Rectangle(x, y, CleanseMenuWidth, h));
                y += h + 6;
            }
            return rects;
        }

        /// <summary>Screen-space: the affliction picker (step 2). Call inside a plain _spriteBatch.Begin().</summary>
        private void DrawCleanseScreenUI(Vector2 viewportSize)
        {
            if (_font == null || !IsCleanseMenuOpen)
                return;

            var rects = GetCleanseMenuRects(viewportSize);
            var panel = new Rectangle(rects[0].X - 12, 140 - 10, CleanseMenuWidth + 24, rects[^1].Bottom - 140 + 22);
            _spriteBatch.Draw(_whitePixel, panel, new Color(20, 20, 30, 235));
            string who = _cleanseTarget == _playerUnit ? "yourself" : _cleanseTarget.Name;
            _spriteBatch.DrawString(_font, RichTextLayout.Sanitize($"Cleanse which affliction from {who}?", _font), new Vector2(rects[0].X, 140), RichColors.Header);

            for (int i = 0; i < rects.Count; i++)
            {
                bool selected = i == _cleanseIndex;
                var r = rects[i];
                _spriteBatch.Draw(_whitePixel, r, selected ? new Color(255, 200, 0, 220) : new Color(55, 55, 68, 230));
                if (i == _cleanseOptions.Count)
                {
                    _spriteBatch.DrawString(_font, "Back", new Vector2(r.X + 10, r.Y + 6), selected ? Color.Black : Color.White);
                    continue;
                }

                var option = _cleanseOptions[i];
                int cost = CleanseTotalCost(option);
                bool affordable = cost <= _playerUnit.CurrentMP;
                Color text = selected ? Color.Black : affordable ? Color.White : RichColors.Muted;
                string costText = $"{cost} MP" + (affordable ? "" : " - not enough MP");
                _spriteBatch.DrawString(_font, RichTextLayout.Sanitize(option.Name, _font), new Vector2(r.X + 10, r.Y + 6), text);
                Vector2 costSize = _font.MeasureString(costText);
                _spriteBatch.DrawString(_font, costText, new Vector2(r.Right - costSize.X - 10, r.Y + 6), text);
            }
        }
    }
}
