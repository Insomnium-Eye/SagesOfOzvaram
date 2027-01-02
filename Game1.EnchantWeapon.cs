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
    /// Enchant Weapon (Move.IsEnchantWeapon): two steps.
    ///   1. Pick a unit within range (the caster counts). One with no weapons shows a
    ///      "[Unit] has no weapons." tooltip and stays in this step.
    ///   2. Pick one of that unit's weapons from a list that previews the effect. Confirming pays
    ///      AP/MP and attaches ObjectModifier.CreateEnchantWeapon(caster) to that weapon instance.
    /// E cancels step 1 back to the Cards menu; "Back" in step 2 returns to step 1.
    /// </summary>
    public partial class Game1
    {
        private bool _enchantModeActive;
        private List<BaseUnit> _enchantCandidates = new List<BaseUnit>();
        /// <summary>Null while picking a unit; set once a unit with weapons is picked (step 2).</summary>
        private BaseUnit _enchantTargetUnit;
        private int _enchantWeaponIndex;

        // A short-lived tooltip pinned at a screen point (e.g. "Warrior has no weapons.").
        private Tooltip _floatingTooltip;
        private Point _floatingTooltipAnchor;
        private float _floatingTooltipTimer;
        private const float FloatingTooltipSeconds = 2.5f;

        private bool IsEnchantPickingUnit => _enchantModeActive && _enchantTargetUnit == null;
        private bool IsEnchantWeaponMenuOpen => _enchantModeActive && _enchantTargetUnit != null;

        private void ShowFloatingTooltip(Tooltip tooltip, Point anchor)
        {
            _floatingTooltip = tooltip;
            _floatingTooltipAnchor = anchor;
            _floatingTooltipTimer = FloatingTooltipSeconds;
        }

        private void CastEnchantWeapon(SpellCard card)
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
            _enchantCandidates = _units.Where(u => !ArenaWallBetween(HexOf(_playerUnit), HexOf(u)) && u.IsAlive && (u == _playerUnit
                    || _hexGrid.GetDistance(casterHex.col, casterHex.row, _hexGrid.WorldToHex(u.Position).col, _hexGrid.WorldToHex(u.Position).row) <= range))
                .ToList();

            _pendingMove = move;
            _pendingSpellCard = card;
            _cardMenuActive = false;
            _enchantModeActive = true;
            _enchantTargetUnit = null;
        }

        private void HandleEnchantInput(KeyboardState keyboardState, MouseState mouseState)
        {
            if (IsEnchantWeaponMenuOpen)
            {
                HandleEnchantWeaponMenuInput(keyboardState, mouseState);
                return;
            }

            if (keyboardState.IsKeyDown(Keys.E) && !_previousKeyboardState.IsKeyDown(Keys.E))
            {
                CancelEnchant(returnToCardMenu: true);
                return;
            }

            if (mouseState.LeftButton != ButtonState.Pressed || _previousMouseState.LeftButton != ButtonState.Released)
                return;

            var viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            var clickedHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
            var unit = _enchantCandidates.FirstOrDefault(u => _hexGrid.WorldToHex(u.Position) == clickedHex);
            if (unit == null)
                return;

            if (unit.Inventory.Count == 0)
            {
                ShowFloatingTooltip(new Tooltip($"{unit.Name} has no weapons.", RichColors.Bad), mouseState.Position);
                return;
            }

            _enchantTargetUnit = unit;
            _enchantWeaponIndex = 0;
        }

        /// <summary>The weapon list's options: each of the unit's weapons, then "Back" (index == weapons.Count).</summary>
        private IReadOnlyList<Weapon> EnchantWeaponOptions => _enchantTargetUnit?.Inventory ?? (IReadOnlyList<Weapon>)Array.Empty<Weapon>();

        private static bool HasPhysicalAttack(Weapon weapon) =>
            weapon.Attacks.Concat(weapon.SpecialistAttacks).Any(m => m.DamageType.IsPhysical());

        private void HandleEnchantWeaponMenuInput(KeyboardState keyboardState, MouseState mouseState)
        {
            int count = EnchantWeaponOptions.Count + 1;
            bool Pressed(Keys k) => keyboardState.IsKeyDown(k) && !_previousKeyboardState.IsKeyDown(k);

            if (Pressed(Keys.S))
                _enchantWeaponIndex = (_enchantWeaponIndex + 1) % count;
            if (Pressed(Keys.W))
                _enchantWeaponIndex = (_enchantWeaponIndex - 1 + count) % count;

            var viewportSize = new Vector2(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            var rects = GetEnchantWeaponMenuRects(viewportSize);
            for (int i = 0; i < rects.Count; i++)
            {
                if (!rects[i].Contains(mouseState.Position))
                    continue;
                _enchantWeaponIndex = i;
                if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
                {
                    ConfirmEnchantWeaponSelection();
                    return;
                }
            }

            if (Pressed(Keys.E))
                ConfirmEnchantWeaponSelection();
        }

        private void ConfirmEnchantWeaponSelection()
        {
            var weapons = EnchantWeaponOptions;
            if (_enchantWeaponIndex >= weapons.Count) // Back
            {
                _enchantTargetUnit = null;
                return;
            }

            var weapon = weapons[_enchantWeaponIndex];
            if (!HasPhysicalAttack(weapon))
            {
                ShowCombatMessage($"{weapon.Name} has no physical attacks - the enchantment would never trigger.");
                return;
            }

            _playerUnit.SpendAP(_playerUnit.GetEffectiveAPCost(_pendingMove, null));
            _playerUnit.CurrentMP = Math.Max(0, _playerUnit.CurrentMP - _pendingMove.MPCost);

            var modifier = ObjectModifier.CreateEnchantWeapon(_playerUnit);
            weapon.ApplyModifier(modifier);
            int preview = modifier.GetOnHitDamage(weapon.Attacks.Concat(weapon.SpecialistAttacks).First(m => m.DamageType.IsPhysical()));
            string owner = _enchantTargetUnit == _playerUnit ? "their own" : $"{_enchantTargetUnit.Name}'s";
            ShowCombatMessage($"{_playerUnit.Name} enchants {owner} {weapon.Name}: +{preview} arcane damage on physical hits.");

            if (_pendingSpellCard != null)
                RemoveCardFromHand(_pendingSpellCard);
            CancelEnchant(returnToCardMenu: false);
        }

        private void CancelEnchant(bool returnToCardMenu)
        {
            _enchantModeActive = false;
            _enchantTargetUnit = null;
            _enchantCandidates.Clear();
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

        /// <summary>World-space: every unit that can be picked, purple, brighter under the mouse. Call inside the camera-transformed batch.</summary>
        private void DrawEnchantTargetHighlights(Vector2 viewportSize, MouseState mouseState)
        {
            if (!IsEnchantPickingUnit)
                return;
            var hoveredHex = _renderer.GetHexAtScreenPos(mouseState.X, mouseState.Y, viewportSize);
            foreach (var candidate in _enchantCandidates)
            {
                bool hovered = _hexGrid.WorldToHex(candidate.Position) == hoveredHex;
                bool hasWeapons = candidate.Inventory.Count > 0;
                Color fill = !hasWeapons ? new Color(120, 120, 130, 110)
                    : hovered ? new Color(200, 160, 255, 190) : new Color(150, 110, 240, 120);
                DrawHexFilled(candidate.Position, fill, hovered ? Color.White : Color.MediumPurple);
            }
        }

        private const int EnchantMenuWidth = 440;

        /// <summary>One rect per option (each weapon is two lines tall: name, then effect preview), then Back.</summary>
        private List<Rectangle> GetEnchantWeaponMenuRects(Vector2 viewportSize)
        {
            var rects = new List<Rectangle>();
            int lineHeight = _font?.LineSpacing ?? 18;
            int x = (int)(viewportSize.X - EnchantMenuWidth) / 2;
            int y = 140 + lineHeight + 16;
            foreach (var _ in EnchantWeaponOptions)
            {
                int h = lineHeight * 2 + 12;
                rects.Add(new Rectangle(x, y, EnchantMenuWidth, h));
                y += h + 6;
            }
            rects.Add(new Rectangle(x, y, EnchantMenuWidth, lineHeight + 12));
            return rects;
        }

        /// <summary>Screen-space: the weapon picker (step 2) and the floating tooltip. Call inside a plain _spriteBatch.Begin().</summary>
        private void DrawEnchantScreenUI(Vector2 viewportSize, float deltaSeconds)
        {
            if (_font != null && IsEnchantWeaponMenuOpen)
            {
                var rects = GetEnchantWeaponMenuRects(viewportSize);
                int lineHeight = _font.LineSpacing;
                var panel = new Rectangle(rects[0].X - 12, 140 - 10, EnchantMenuWidth + 24, rects[^1].Bottom - 140 + 22);
                _spriteBatch.Draw(_whitePixel, panel, new Color(20, 20, 30, 235));
                string title = $"Enchant which of {_enchantTargetUnit.Name}'s weapons?";
                _spriteBatch.DrawString(_font, RichTextLayout.Sanitize(title, _font), new Vector2(rects[0].X, 140), RichColors.Header);

                var preview = ObjectModifier.CreateEnchantWeapon(_playerUnit);
                var weapons = EnchantWeaponOptions;
                for (int i = 0; i < rects.Count; i++)
                {
                    bool selected = i == _enchantWeaponIndex;
                    var r = rects[i];
                    _spriteBatch.Draw(_whitePixel, r, selected ? new Color(255, 200, 0, 220) : new Color(55, 55, 68, 230));
                    Color text = selected ? Color.Black : Color.White;
                    if (i == weapons.Count)
                    {
                        _spriteBatch.DrawString(_font, "Back", new Vector2(r.X + 10, r.Y + 6), text);
                        continue;
                    }

                    var weapon = weapons[i];
                    string name = weapon.Name + (weapon == _enchantTargetUnit.EquippedWeapon ? " (equipped)" : "");
                    if (weapon.HasModifier(preview.Name))
                        name += " - already enchanted, will refresh";
                    string effect = HasPhysicalAttack(weapon)
                        ? string.Join(", ", preview.DescribeEffects())
                        : "No physical attacks - the enchantment would never trigger";
                    Color effectColor = selected ? new Color(60, 30, 90) : HasPhysicalAttack(weapon) ? new Color(200, 160, 255) : RichColors.Muted;
                    _spriteBatch.DrawString(_font, RichTextLayout.Sanitize(name, _font), new Vector2(r.X + 10, r.Y + 6), text);
                    _spriteBatch.DrawString(_font, RichTextLayout.Sanitize(effect, _font), new Vector2(r.X + 18, r.Y + 6 + lineHeight), effectColor);
                }
            }

            if (_floatingTooltip != null && _font != null)
            {
                _floatingTooltipTimer -= deltaSeconds;
                if (_floatingTooltipTimer <= 0f)
                    _floatingTooltip = null;
                else
                    DrawTooltip(_floatingTooltip, _floatingTooltipAnchor, viewportSize);
            }
        }
    }
}
