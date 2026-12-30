using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using SagesOfOzvaram.Combat;
using SagesOfOzvaram.Units;

namespace SagesOfOzvaram
{
    /// <summary>
    /// Whose-turn banner, on request: shown top-center for the whole of a unit's turn, from its
    /// start to its end. Big line "Team 1 - Hunter", smaller line "[Team Name]", with " - Player"
    /// appended when it's the player's own team.
    ///   - Team numbers are handed out in order of first appearance (in _units order) and never
    ///     reassigned during a match, so a unit dying doesn't renumber everyone else. The cache
    ///     resets whenever a new TurnSystem (a new match) is created.
    ///   - A hero shows its class ("Hunter"); anything else (summons, beasts) shows its Name.
    ///   - A neutral creature (no owner, no team leader, no class - e.g. a dev-summoned wild beast)
    ///     reads "Neutral - &lt;Name&gt;" / "Wild" instead of getting a team number.
    /// </summary>
    public partial class Game1
    {
        private readonly Dictionary<BaseUnit, int> _teamNumbers = new Dictionary<BaseUnit, int>();
        private TurnSystem _teamNumbersFor;

        private static bool IsNeutralUnit(BaseUnit unit) =>
            unit.Owner == null && unit.TeamLeader == null && unit.Class == HeroClass.None;

        private int GetTeamNumber(BaseUnit unit)
        {
            if (_teamNumbersFor != _turnSystem)
            {
                _teamNumbers.Clear();
                _teamNumbersFor = _turnSystem;
            }

            // Assign every team present right now in _units order, so numbering doesn't depend
            // on whose turn happens to come first.
            foreach (var u in _units)
            {
                if (u.IsRelic || IsNeutralUnit(u))
                    continue;
                var r = u.TeamRoot;
                if (!_teamNumbers.ContainsKey(r))
                    _teamNumbers[r] = _teamNumbers.Count + 1;
            }

            var root = unit.TeamRoot;
            if (!_teamNumbers.TryGetValue(root, out int number))
                _teamNumbers[root] = number = _teamNumbers.Count + 1;
            return number;
        }

        private static string GetTeamDisplayName(BaseUnit root) =>
            !string.IsNullOrWhiteSpace(root.TeamName) ? root.TeamName : $"{root.Name}'s Team";

        private void DrawTurnBanner(Vector2 viewportSize)
        {
            var unit = _turnSystem?.CurrentUnit;
            if (unit == null || _font == null)
                return;

            bool neutral = IsNeutralUnit(unit);
            bool isPlayerTeam = !neutral && _playerHero != null && unit.TeamRoot == _playerHero.TeamRoot;
            string unitLabel = unit.Class != HeroClass.None ? unit.Class.ToString() : unit.Name;

            string title = neutral ? $"Neutral - {unitLabel}" : $"Team {GetTeamNumber(unit)} - {unitLabel}";
            string subtitle = neutral ? "Wild" : GetTeamDisplayName(unit.TeamRoot) + (isPlayerTeam ? " - Player" : "");

            Color accent = neutral ? new Color(150, 200, 140) : isPlayerTeam ? new Color(255, 210, 90) : new Color(255, 120, 110);

            const float TitleScale = 1.0f;
            const float SubtitleScale = 0.6f;
            Vector2 titleSize = _font.MeasureString(title) * TitleScale;
            Vector2 subtitleSize = _font.MeasureString(subtitle) * SubtitleScale;

            float width = System.Math.Max(titleSize.X, subtitleSize.X) + 40f;
            float height = titleSize.Y + subtitleSize.Y + 14f;
            float x = (viewportSize.X - width) / 2f;
            const float y = 8f;

            _spriteBatch.Draw(_whitePixel, new Rectangle((int)x, (int)y, (int)width, (int)height), new Color(0, 0, 0, 190));
            _spriteBatch.Draw(_whitePixel, new Rectangle((int)x, (int)(y + height - 3), (int)width, 3), accent);

            _spriteBatch.DrawString(_font, title, new Vector2((viewportSize.X - titleSize.X) / 2f, y + 5f),
                accent, 0f, Vector2.Zero, TitleScale, Microsoft.Xna.Framework.Graphics.SpriteEffects.None, 0f);
            _spriteBatch.DrawString(_font, subtitle, new Vector2((viewportSize.X - subtitleSize.X) / 2f, y + 5f + titleSize.Y + 2f),
                Color.White * 0.85f, 0f, Vector2.Zero, SubtitleScale, Microsoft.Xna.Framework.Graphics.SpriteEffects.None, 0f);
        }
    }
}
