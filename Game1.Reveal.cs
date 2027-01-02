using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Reveal spells (Move.RevealRadius &gt; 0, e.g. Hallowed Ward): the caster picks any tile
    /// within the move's (very long) Range, and every tile within RevealRadius of it becomes
    /// fully visible to the caster's whole team for RevealTurns of the caster's own turns - fog
    /// lifted, units there shown in full, and Invisibility seen through. A revealed area is just
    /// added to GetVisibleTilesForTeam/GetSilhouetteTilesForTeam, so everything that already
    /// reads Fog of War (drawing, inspection, AI turn batching) picks it up for free.
    /// </summary>
    public partial class Game1
    {
        private sealed class RevealZone
        {
            public BaseUnit Caster;
            public (int col, int row) Center;
            public int Radius;
            /// <summary>Counted down at the start of each of the caster's own turns; removed at 0.</summary>
            public int TurnsRemaining;
            public HashSet<(int col, int row)> Tiles;
        }

        private readonly List<RevealZone> _revealZones = new List<RevealZone>();

        private bool _revealModeActive;
        private HashSet<(int col, int row)> _revealValidTiles = new HashSet<(int col, int row)>();

        /// <summary>Every tile a reveal zone currently shows to `teamRoot`'s team.</summary>
        private IEnumerable<(int col, int row)> GetRevealedTilesForTeam(BaseUnit teamRoot) =>
            _revealZones.Where(z => GetTeamRoot(z.Caster) == teamRoot).SelectMany(z => z.Tiles);

        /// <summary>True if `hex` is inside one of `teamRoot`'s reveal zones (used to see through Invisibility).</summary>
        private bool IsRevealedForTeam(BaseUnit teamRoot, (int col, int row) hex) =>
            _revealZones.Any(z => GetTeamRoot(z.Caster) == teamRoot && z.Tiles.Contains(hex));

        /// <summary>Start of a unit's own turn: its reveal zones tick down, and expire at 0. A dead caster's zones end at once.</summary>
        private void TickRevealZones(BaseUnit unit)
        {
            _revealZones.RemoveAll(z => !z.Caster.IsAlive); // a dead caster's turn never comes to count them down
            foreach (var zone in _revealZones.Where(z => z.Caster == unit).ToList())
            {
                zone.TurnsRemaining--;
                if (zone.TurnsRemaining <= 0)
                {
                    _revealZones.Remove(zone);
                    GameLogger.Log($"[reveal] {unit.Name}'s revealed area at ({zone.Center.col},{zone.Center.row}) fades");
                }
            }
        }

        // ------------------------------------------------------------ Casting

        private void CastReveal(SpellCard card)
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
            _revealValidTiles = _hexGrid.GetHexesInRadius(casterHex.col, casterHex.row, range)
                .Where(h => !ArenaWallBetween(casterHex, h))
                .Where(h => _hexGrid.IsInBounds(h.col, h.row))
                .ToHashSet();

            _pendingMove = move;
            _pendingSpellCard = card;
            _cardMenuActive = false;
            _revealModeActive = true;
        }

        private void HandleRevealInput(KeyboardState keyboardState, MouseState mouseState)
        {
            if (keyboardState.IsKeyDown(Keys.E) && !_previousKeyboardState.IsKeyDown(Keys.E))
            {
                CancelReveal(returnToCardMenu: true);
                return;
            }

            if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
            {
                Vector2 viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
                var clickedHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
                if (!_revealValidTiles.Contains(clickedHex))
                    return;
                if (_pendingMove.IsLightBeam)
                    ExecuteLightBeam(clickedHex);
                else
                    ExecuteReveal(clickedHex);
            }
        }

        private void ExecuteReveal((int col, int row) center)
        {
            _playerUnit.SpendAP(_playerUnit.GetEffectiveAPCost(_pendingMove, null));
            _playerUnit.CurrentMP = Math.Max(0, _playerUnit.CurrentMP - _pendingMove.MPCost);

            var tiles = _hexGrid.GetHexesInRadius(center.col, center.row, _pendingMove.RevealRadius)
                .Where(h => _hexGrid.IsInBounds(h.col, h.row))
                .ToHashSet();
            _revealZones.Add(new RevealZone
            {
                Caster = _playerUnit,
                Center = center,
                Radius = _pendingMove.RevealRadius,
                TurnsRemaining = _pendingMove.RevealTurns,
                Tiles = tiles,
            });

            var teamRoot = GetTeamRoot(_playerUnit);
            var found = _units.Where(u => u.IsAlive && GetTeamRoot(u) != teamRoot && tiles.Contains(_hexGrid.WorldToHex(u.Position))).ToList();
            GameLogger.Log($"[reveal] {_playerUnit.Name} casts {_pendingMove.Name} at ({center.col},{center.row}), radius {_pendingMove.RevealRadius}, {_pendingMove.RevealTurns} turns: "
                + (found.Count == 0 ? "nothing found" : string.Join(", ", found.Select(u => u.Name))));
            ShowCombatMessage($"{_playerUnit.Name} casts {_pendingMove.Name}, revealing the area for {_pendingMove.RevealTurns} turns"
                + (found.Count == 0 ? " - nothing there." : $" - {found.Count} unit{(found.Count == 1 ? "" : "s")} found."));

            if (_pendingSpellCard != null)
                RemoveCardFromHand(_pendingSpellCard);
            CancelReveal(returnToCardMenu: false);
        }

        private void CancelReveal(bool returnToCardMenu)
        {
            _revealModeActive = false;
            _revealValidTiles.Clear();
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

        /// <summary>
        /// World-space, drawn after the fog: a soft gold tint over the player's team's active
        /// reveal zones, and while aiming, the area the cast would reveal under the cursor.
        /// </summary>
        private void DrawRevealZonesAndPreview(Vector2 viewportSize, MouseState mouseState)
        {
            if (_playerUnit != null)
            {
                var teamRoot = GetTeamRoot(_playerUnit);
                foreach (var zone in _revealZones.Where(z => GetTeamRoot(z.Caster) == teamRoot))
                    foreach (var hex in zone.Tiles)
                        DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row), new Color(255, 225, 120, 22), new Color(255, 225, 120, 50));
            }

            if (!_revealModeActive || _pendingMove == null)
                return;

            var hoveredHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
            if (!_revealValidTiles.Contains(hoveredHex))
                return;
            foreach (var hex in _hexGrid.GetHexesInRadius(hoveredHex.col, hoveredHex.row, _pendingMove.IsReveal ? _pendingMove.RevealRadius : 0))
            {
                if (!_hexGrid.IsInBounds(hex.col, hex.row))
                    continue;
                bool center = hex == hoveredHex;
                DrawHexFilled(_hexGrid.HexToWorld(hex.col, hex.row),
                    center ? new Color(255, 235, 150, 170) : new Color(255, 225, 120, 70),
                    center ? Color.White : new Color(255, 215, 100));
            }
        }
    }
}
