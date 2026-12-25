using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Maps;
using SagesOfOzvaram.Objects;
using SagesOfOzvaram.UI;
using SagesOfOzvaram.Units;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SagesOfOzvaram
{
    /// <summary>
    /// The Tile menu: clicking a map tile (while the turn menu is open, or while free-looking
    /// with View Map) opens a small option list next to that tile plus an info panel describing it.
    /// The options are "Tile" (selected by default; it's the info panel itself), "Move to Tile",
    /// any tile Actions (GetTileActions - only "Pick Up" exists today; future Pull Lever, Mine Ore,
    /// Cook, ... go there), then "Back".
    /// </summary>
    public partial class Game1
    {
        private bool _tileMenuActive = false;
        private (int col, int row) _tileMenuHex;
        private int _tileMenuIndex = 0;

        /// <summary>True if the Tile menu was opened from View Map, so "Back" returns there instead of to the turn menu.</summary>
        private bool _tileMenuReturnsToViewMap = false;

        private const int TileMenuOptionHeight = 28;
        private const int TileMenuWidth = 230;

        private struct TileMenuOption
        {
            public string Id;
            public string Label;
            public DroppedItem PickUpTarget;
            public BaseUnit InspectTarget;
        }

        /// <summary>Opens the Tile menu on `hex`. No-op for an out-of-bounds click.</summary>
        private void OpenTileMenu((int col, int row) hex, bool fromViewMap)
        {
            if (!_hexGrid.IsInBounds(hex.col, hex.row))
                return;

            _bodyGuardMoveConfirmPending = null;
            _tileMenuHex = hex;
            _tileMenuIndex = 0;
            _tileMenuReturnsToViewMap = fromViewMap;
            _tileMenuActive = true;
            _turnMenuActive = false;
            _viewingMap = false;
            _unitDetailBoxUnit = null;
            _openTooltip = null;
            _inspectPanelSubject = null;
            _inspectPanelHits.Clear();
            _inspectPanelRect = Rectangle.Empty;
        }

        /// <summary>Closes the Tile menu and returns to wherever it was opened from (turn menu or View Map).</summary>
        private void CloseTileMenu(bool forceTurnMenu = false)
        {
            _tileMenuActive = false;

            if (_tileMenuReturnsToViewMap && !forceTurnMenu)
            {
                // Camera stays where it is; View Map's cursor-follow takes over again from here.
                _viewMapCameraLockFramesRemaining = ViewMapCameraLockFrames;
                _viewingMap = true;
            }
            else
            {
                _turnMenuIndex = 0;
                _turnMenuActive = true;
            }
        }

        private List<TileMenuOption> GetTileMenuOptions()
        {
            var options = new List<TileMenuOption>
            {
                new TileMenuOption { Id = "Tile", Label = "Tile" }
            };

            if (TryGetMoveToTileCost(_tileMenuHex, out int apCost))
            {
                bool affordable = apCost <= _playerUnit.CurrentAP;
                options.Add(new TileMenuOption
                {
                    Id = "MoveToTile",
                    // Out of reach this turn: still offered, same as Move mode - walks as far as AP allows.
                    Label = affordable ? $"Move to Tile ({apCost} AP)" : "Move Toward Tile"
                });
            }

            options.AddRange(GetTileActions(_tileMenuHex));

            // One "Inspect" entry per fully identified unit on the tile. Highlighting it swaps the
            // tile panel for that unit's full stat sheet (DrawUnitDetailBox) - the same sheet View
            // Map's unit click used to open before clicks opened this menu instead.
            foreach (var unit in _units.Where(u => _hexGrid.WorldToHex(u.Position) == _tileMenuHex
                && GetUnitVisibilityToPlayer(u) == UnitVisibility.Full))
                options.Add(new TileMenuOption { Id = "Inspect", Label = $"Inspect {unit.Name}", InspectTarget = unit });

            options.Add(new TileMenuOption { Id = "Back", Label = "Back" });
            return options;
        }

        /// <summary>
        /// Every Action (see the turn menu's "Actions") the player's unit can currently perform
        /// on `hex`. Only "Pick Up" exists today. Future tile Actions (Pull Lever, Mine Ore,
        /// Cook, ...) get added here, following the turn menu's rule of only listing what can
        /// actually be done right now.
        /// </summary>
        private List<TileMenuOption> GetTileActions((int col, int row) hex)
        {
            var actions = new List<TileMenuOption>();
            var unitHex = _hexGrid.WorldToHex(_playerUnit.Position);
            bool inReach = _hexGrid.GetDistance(unitHex.col, unitHex.row, hex.col, hex.row) <= 1;

            if (inReach && _playerUnit.CanPickUpItems && _playerUnit.CurrentAP >= BaseUnit.PickUpAPCost)
            {
                foreach (var dropped in _droppedItems.Where(d => _hexGrid.WorldToHex(d.Position) == hex))
                {
                    if (dropped.Item is ConsumableItem consumable && _playerUnit.CanCarryConsumable(consumable))
                        actions.Add(new TileMenuOption { Id = "PickUp", Label = $"Pick Up {consumable.Name}", PickUpTarget = dropped });
                }
            }

            return actions;
        }

        /// <summary>
        /// True if the player's unit could start moving toward `hex` right now: the turn menu
        /// itself offers a plain "Move" (not Stand Up, not pinned, has Speed/AP, not boxed in),
        /// `hex` isn't its own tile, and a path exists. `apCost` is the full AP cost of that path.
        /// </summary>
        private bool TryGetMoveToTileCost((int col, int row) hex, out int apCost)
        {
            apCost = 0;
            var start = _hexGrid.WorldToHex(_playerUnit.Position);
            if (hex == start)
                return false;

            bool canMove = GetTurnMenuOptions().Any(o => o.Id == "Move" && o.Label == "Move");
            if (!canMove)
                return false;

            var path = Pathfinder.FindPath(_hexGrid, _map, start, hex, _playerUnit.TilesPerAP,
                GetPassageBlockingTiles(_playerUnit), GetDestinationBlockingTiles(_playerUnit));
            if (path == null || path.Count == 0)
                return false;

            int water = path.Count(p => _map.GetTile(p.col, p.row)?.Type == "water");
            apCost = (int)Math.Ceiling(path.Count / (float)_playerUnit.TilesPerAP) + water;
            return true;
        }

        /// <summary>
        /// The Tile menu's option rectangles, anchored just off the tile's own screen position
        /// (the camera is frozen while the menu is open, so they stay put) and clamped onscreen.
        /// </summary>
        private Rectangle[] GetTileMenuOptionRects(Vector2 viewportSize, int optionCount)
        {
            Vector2 tileScreen = _renderer.WorldToScreen(_hexGrid.HexToWorld(_tileMenuHex.col, _tileMenuHex.row), viewportSize);
            Vector2 anchor = tileScreen + new Vector2(40, -40);
            anchor.X = MathHelper.Clamp(anchor.X, 10, viewportSize.X - TileMenuWidth - 10);
            anchor.Y = MathHelper.Clamp(anchor.Y, 10, viewportSize.Y - optionCount * TileMenuOptionHeight - 10);

            var rects = new Rectangle[optionCount];
            for (int i = 0; i < optionCount; i++)
                rects[i] = new Rectangle((int)anchor.X, (int)anchor.Y + i * TileMenuOptionHeight, TileMenuWidth, TileMenuOptionHeight);
            return rects;
        }

        /// <summary>W/S or hover to highlight, click or E to confirm. Clicking a different map tile re-opens the menu on that tile instead.</summary>
        private void HandleTileMenuInput(KeyboardState keyboardState, MouseState mouseState)
        {
            var options = GetTileMenuOptions();
            _tileMenuIndex = Math.Clamp(_tileMenuIndex, 0, options.Count - 1);

            if (keyboardState.IsKeyDown(Keys.S) && !_previousKeyboardState.IsKeyDown(Keys.S))
                _tileMenuIndex = (_tileMenuIndex + 1) % options.Count;
            if (keyboardState.IsKeyDown(Keys.W) && !_previousKeyboardState.IsKeyDown(Keys.W))
                _tileMenuIndex = (_tileMenuIndex - 1 + options.Count) % options.Count;

            Vector2 viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            Rectangle[] rects = GetTileMenuOptionRects(viewportSize, options.Count);
            bool clicked = mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released;

            HandleInspectPanelScroll(mouseState);

            bool overOption = false;
            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i].Contains(mouseState.X, mouseState.Y))
                {
                    overOption = true;
                    _tileMenuIndex = i;
                    if (clicked)
                    {
                        _openTooltip = null;
                        ConfirmTileMenuSelection(options[i]);
                        return;
                    }
                }
            }

            if (clicked && !overOption && HandleInspectPanelClick(new Point(mouseState.X, mouseState.Y)))
            {
                SyncInspectPanelSubject(GetTileMenuOptions());
                return;
            }

            if (clicked && !overOption)
            {
                var clickedHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
                if (_hexGrid.IsInBounds(clickedHex.col, clickedHex.row))
                {
                    OpenTileMenu(clickedHex, _tileMenuReturnsToViewMap);
                    return;
                }
            }

            SyncInspectPanelSubject(options);

            if (keyboardState.IsKeyDown(Keys.E) && !_previousKeyboardState.IsKeyDown(Keys.E))
                ConfirmTileMenuSelection(options[_tileMenuIndex]);
        }

        private void ConfirmTileMenuSelection(TileMenuOption option)
        {
            switch (option.Id)
            {
                case "Tile":
                case "Inspect":
                    // Info only - the panel/stat sheet already shows while highlighted.
                    break;

                case "MoveToTile":
                    if (!ConfirmBodyGuardMove(_tileMenuHex))
                        break;
                    MoveUnitTowards(_playerUnit, _tileMenuHex);
                    CloseTileMenu(forceTurnMenu: true);
                    break;

                case "PickUp":
                    ExecutePickUp(_playerUnit, option.PickUpTarget);
                    _tileMenuIndex = 0;
                    break;

                case "Back":
                    CloseTileMenu();
                    break;
            }
        }

        // ---------------------------------------------------------------- inspect panel + tooltips

        /// <summary>Clickable spans of the inspect panel as last drawn (screen space) - hit-tested by HandleTileMenuInput.</summary>
        private readonly List<(Rectangle rect, RichSpan span)> _inspectPanelHits = new List<(Rectangle, RichSpan)>();
        private Rectangle _inspectPanelRect = Rectangle.Empty;
        private Rectangle _tooltipRect = Rectangle.Empty;
        private int _inspectPanelScroll = 0;
        private string _inspectPanelSubject = null;
        private Tooltip _openTooltip = null;
        private Point _openTooltipAnchor;
        private Rectangle _openTooltipSourceRect;

        private const float InspectPanelX = 14f;
        private const float InspectPanelY = 100f;
        private const float InspectPanelTextWidth = 380f;
        private const float TooltipTextWidth = 320f;

        /// <summary>Which panel the highlighted option shows: the inspected unit, or the tile.</summary>
        private BaseUnit GetInspectedUnit(List<TileMenuOption> options)
        {
            var highlighted = options[Math.Clamp(_tileMenuIndex, 0, options.Count - 1)];
            return highlighted.Id == "Inspect" ? highlighted.InspectTarget : null;
        }

        private List<RichLine> BuildInspectPanelLines(List<TileMenuOption> options)
        {
            var unit = GetInspectedUnit(options);
            return unit != null ? BuildUnitInspectLines(unit) : BuildTileInspectLines(_tileMenuHex);
        }

        /// <summary>Resets scroll and closes the tooltip whenever the panel switches to a different subject.</summary>
        private void SyncInspectPanelSubject(List<TileMenuOption> options)
        {
            var unit = GetInspectedUnit(options);
            string subject = unit != null ? $"unit:{unit.GetHashCode()}" : $"tile:{_tileMenuHex.col},{_tileMenuHex.row}";
            if (subject == _inspectPanelSubject)
                return;
            _inspectPanelSubject = subject;
            _inspectPanelScroll = 0;
            _openTooltip = null;
            _inspectPanelHits.Clear();
        }

        /// <summary>Clicking a unit's name in the tile panel jumps to its Inspect option.</summary>
        private void HighlightInspectOption(BaseUnit unit)
        {
            var options = GetTileMenuOptions();
            int index = options.FindIndex(o => o.Id == "Inspect" && o.InspectTarget == unit);
            if (index >= 0)
                _tileMenuIndex = index;
        }

        /// <summary>
        /// Handles a click that might land on the inspect panel or an open tooltip. Returns true
        /// if it was consumed there (so it shouldn't also re-target the map).
        /// </summary>
        private bool HandleInspectPanelClick(Point mouse)
        {
            foreach (var (rect, span) in _inspectPanelHits)
            {
                if (!rect.Contains(mouse))
                    continue;
                // Clicking the same text again closes its tooltip.
                bool sameTooltip = _openTooltip != null && _openTooltipSourceRect == rect;
                _openTooltip = null;
                span.OnClick?.Invoke();
                if (span.Tooltip != null && !sameTooltip)
                {
                    _openTooltip = span.Tooltip;
                    _openTooltipAnchor = mouse;
                    _openTooltipSourceRect = rect;
                }
                return true;
            }

            if (_openTooltip != null && _tooltipRect.Contains(mouse))
                return true; // clicking the tooltip itself keeps it open

            // Anywhere else just dismisses an open tooltip (without also re-targeting the map).
            bool hadTooltip = _openTooltip != null;
            _openTooltip = null;
            return hadTooltip || _inspectPanelRect.Contains(mouse);
        }

        private void HandleInspectPanelScroll(MouseState mouseState)
        {
            if (!_inspectPanelRect.Contains(mouseState.X, mouseState.Y))
                return;
            int delta = mouseState.ScrollWheelValue - _previousMouseState.ScrollWheelValue;
            if (delta == 0)
                return;
            _inspectPanelScroll = Math.Max(0, _inspectPanelScroll + (delta > 0 ? -3 : 3)); // clamped when drawn
            _openTooltip = null;
        }

        /// <summary>True while the mouse is over the inspect panel - the scroll wheel scrolls it instead of zooming.</summary>
        private bool IsMouseOverInspectPanel(MouseState mouseState) =>
            _tileMenuActive && _inspectPanelRect.Contains(mouseState.X, mouseState.Y);

        /// <summary>Highlights the selected tile. Drawn in world space alongside the movement-range overlay.</summary>
        private void DrawTileMenuHighlight()
        {
            if (!_tileMenuActive)
                return;
            Vector2 worldPos = _hexGrid.HexToWorld(_tileMenuHex.col, _tileMenuHex.row);
            DrawHexFilled(worldPos, new Color(255, 200, 0, 50), new Color(255, 200, 0, 255));
        }

        /// <summary>The option list next to the tile, the inspect panel on the left, and any open tooltip on top.</summary>
        private void DrawTileMenu(Vector2 viewportSize)
        {
            var options = GetTileMenuOptions();
            _tileMenuIndex = Math.Clamp(_tileMenuIndex, 0, options.Count - 1);

            DrawInspectPanel(BuildInspectPanelLines(options), viewportSize);

            Rectangle[] rects = GetTileMenuOptionRects(viewportSize, options.Count);
            for (int i = 0; i < options.Count; i++)
            {
                bool selected = i == _tileMenuIndex;
                Color bg = selected ? new Color(255, 200, 0, 220) : new Color(0, 0, 0, 200);
                Color textColor = selected ? Color.Black : Color.White;
                _spriteBatch.Draw(_whitePixel, rects[i], bg);
                _spriteBatch.DrawString(_font, RichTextLayout.Sanitize(options[i].Label, _font), new Vector2(rects[i].X + 8, rects[i].Y + 6), textColor);
            }

            if (_openTooltip != null)
                DrawTooltip(_openTooltip, _openTooltipAnchor, viewportSize);
            else
                _tooltipRect = Rectangle.Empty;

            DrawBottomHint(viewportSize, "Click underlined text for details - click another tile to inspect it - E to select");
        }

        /// <summary>
        /// Draws `lines` as the scrollable inspect panel on the left edge, recording every
        /// clickable span's screen rectangle in _inspectPanelHits. Clickable spans get a faint underline.
        /// </summary>
        private void DrawInspectPanel(List<RichLine> lines, Vector2 viewportSize)
        {
            _inspectPanelHits.Clear();
            var visual = RichTextLayout.Wrap(lines, _font, InspectPanelTextWidth);
            float lineHeight = _font.LineSpacing;
            float width = RichTextLayout.MeasureWidth(visual);

            int maxVisible = Math.Max(3, (int)((viewportSize.Y - InspectPanelY - 70f) / lineHeight));
            bool overflows = visual.Count > maxVisible;
            int visibleCount = overflows ? maxVisible - 1 : visual.Count; // reserve a line for the scroll hint
            _inspectPanelScroll = Math.Clamp(_inspectPanelScroll, 0, Math.Max(0, visual.Count - visibleCount));

            int shownLines = overflows ? maxVisible : visual.Count;
            _inspectPanelRect = new Rectangle((int)InspectPanelX - 10, (int)InspectPanelY - 10,
                (int)Math.Max(width, 200f) + 20, (int)(shownLines * lineHeight) + 20);
            _spriteBatch.Draw(_whitePixel, _inspectPanelRect, new Color(15, 15, 20, 230));

            for (int i = 0; i < visibleCount && i + _inspectPanelScroll < visual.Count; i++)
            {
                float y = InspectPanelY + i * lineHeight;
                foreach (var placed in visual[i + _inspectPanelScroll])
                {
                    var pos = new Vector2(InspectPanelX + placed.X, y);
                    var rect = new Rectangle((int)pos.X, (int)pos.Y, (int)placed.Size.X, (int)lineHeight);
                    if (placed.Span.Icon != null)
                    {
                        var iconRect = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
                        _spriteBatch.Draw(placed.Span.Icon, iconRect, Color.White);
                        if (placed.Span.IsClickable)
                            _inspectPanelHits.Add((rect, placed.Span));
                        continue;
                    }

                    _spriteBatch.DrawString(_font, placed.Text, pos, placed.Span.Color);
                    if (!placed.Span.IsClickable || placed.Text.Trim().Length == 0)
                        continue;

                    _inspectPanelHits.Add((rect, placed.Span));
                    var underline = new Rectangle(rect.X, rect.Bottom - 3, rect.Width, 1);
                    _spriteBatch.Draw(_whitePixel, underline, placed.Span.Color * 0.5f);
                }
            }

            if (overflows)
            {
                bool more = _inspectPanelScroll + visibleCount < visual.Count;
                string hint = more ? "(scroll for more)" : "(top: scroll up)";
                _spriteBatch.DrawString(_font, hint, new Vector2(InspectPanelX, InspectPanelY + visibleCount * lineHeight), RichColors.Muted);
            }
        }

        private void DrawTooltip(Tooltip tooltip, Point anchor, Vector2 viewportSize)
        {
            var allLines = new List<RichLine> { new RichLine().Add(tooltip.Title, tooltip.TitleColor) };
            allLines.AddRange(tooltip.Lines);
            var visual = RichTextLayout.Wrap(allLines, _font, TooltipTextWidth);
            float lineHeight = _font.LineSpacing;
            float width = RichTextLayout.MeasureWidth(visual);
            float height = visual.Count * lineHeight;

            float x = MathHelper.Clamp(anchor.X + 16, 10, Math.Max(10, viewportSize.X - width - 20));
            float y = MathHelper.Clamp(anchor.Y + 12, 10, Math.Max(10, viewportSize.Y - height - 20));

            _tooltipRect = new Rectangle((int)x - 8, (int)y - 6, (int)width + 16, (int)height + 12);
            var border = new Rectangle(_tooltipRect.X - 1, _tooltipRect.Y - 1, _tooltipRect.Width + 2, _tooltipRect.Height + 2);
            _spriteBatch.Draw(_whitePixel, border, tooltip.TitleColor * 0.8f);
            _spriteBatch.Draw(_whitePixel, _tooltipRect, new Color(25, 25, 35, 245));

            for (int i = 0; i < visual.Count; i++)
                foreach (var placed in visual[i])
                {
                    var pos = new Vector2(x + placed.X, y + i * lineHeight);
                    if (placed.Span.Icon != null)
                        _spriteBatch.Draw(placed.Span.Icon, new Rectangle((int)pos.X + 1, (int)pos.Y + 1, (int)placed.Size.X - 2, (int)placed.Size.Y - 2), Color.White);
                    else
                        _spriteBatch.DrawString(_font, placed.Text, pos, placed.Span.Color);
                }
        }
    }
}
