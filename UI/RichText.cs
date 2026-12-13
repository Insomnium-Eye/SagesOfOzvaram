using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Text;

namespace SagesOfOzvaram.UI
{
    /// <summary>A popup explaining something the player clicked: a colored title plus body lines.</summary>
    public sealed class Tooltip
    {
        public string Title;
        public Color TitleColor = Color.Gold;
        public List<RichLine> Lines = new List<RichLine>();

        public Tooltip(string title, Color? titleColor = null)
        {
            Title = title;
            if (titleColor.HasValue)
                TitleColor = titleColor.Value;
        }

        public Tooltip Line(string text, Color? color = null)
        {
            Lines.Add(new RichLine().Add(text, color));
            return this;
        }

        public Tooltip Line(RichLine line)
        {
            Lines.Add(line);
            return this;
        }

        /// <summary>A "+5 STR" style modifier line: green when it helps, red when it hurts, plain otherwise.</summary>
        public Tooltip Modifier(string text, bool? helps)
        {
            Color color = helps == true ? RichColors.Good : helps == false ? RichColors.Bad : Color.White;
            return Line("  " + text, color);
        }
    }

    /// <summary>A run of same-colored text. Clicking it shows Tooltip and/or runs OnClick.</summary>
    public sealed class RichSpan
    {
        public string Text;
        public Color Color;
        public Tooltip Tooltip;
        public Action OnClick;

        /// <summary>If set, this span draws as a small square icon (one line tall) instead of Text.</summary>
        public Texture2D Icon;

        public bool IsClickable => Tooltip != null || OnClick != null;
    }

    /// <summary>One logical line of spans. Long lines word-wrap when laid out.</summary>
    public sealed class RichLine
    {
        public List<RichSpan> Spans = new List<RichSpan>();

        public RichLine Add(string text, Color? color = null, Tooltip tooltip = null, Action onClick = null)
        {
            Spans.Add(new RichSpan { Text = text, Color = color ?? Color.White, Tooltip = tooltip, OnClick = onClick });
            return this;
        }

        /// <summary>A one-line-tall icon. Falls back to `fallbackText` when the texture isn't loaded.</summary>
        public RichLine AddIcon(Texture2D icon, string fallbackText, Color? color = null, Tooltip tooltip = null)
        {
            if (icon == null)
                return Add(fallbackText, color, tooltip);
            Spans.Add(new RichSpan { Text = "", Icon = icon, Color = Color.White, Tooltip = tooltip });
            return this;
        }
    }

    public static class RichColors
    {
        public static readonly Color Header = Color.Gold;
        public static readonly Color Muted = new Color(170, 170, 180);
        public static readonly Color Good = new Color(120, 220, 120);
        public static readonly Color Bad = new Color(240, 120, 110);
        /// <summary>Conditions (neither buff nor affliction - Wet, Muddy, ...). Same LightSkyBlue the affliction row uses for Neutral effects.</summary>
        public static readonly Color Condition = Color.LightSkyBlue;
        public static readonly Color Clickable = new Color(235, 225, 170);
    }

    /// <summary>A laid-out piece of a span: its text, position (relative to the visual line's left edge) and size.</summary>
    public struct PlacedSpan
    {
        public RichSpan Span;
        public string Text;
        public float X;
        public Vector2 Size;
    }

    public static class RichTextLayout
    {
        private const float ContinuationIndent = 16f;

        /// <summary>
        /// Word-wraps `lines` to `maxWidth`, returning one entry per visual line. A wrapped
        /// line's continuation is indented slightly. Characters the font can't draw are replaced
        /// with '?' so MeasureString/DrawString never throw.
        /// </summary>
        public static List<List<PlacedSpan>> Wrap(IEnumerable<RichLine> lines, SpriteFont font, float maxWidth)
        {
            var result = new List<List<PlacedSpan>>();
            foreach (var line in lines)
            {
                var current = new List<PlacedSpan>();
                float x = 0f;

                foreach (var span in line.Spans)
                {
                    if (span.Icon != null)
                    {
                        float size = font.LineSpacing;
                        if (x + size > maxWidth && current.Count > 0)
                        {
                            result.Add(current);
                            current = new List<PlacedSpan>();
                            x = ContinuationIndent;
                        }
                        current.Add(new PlacedSpan { Span = span, Text = "", X = x, Size = new Vector2(size, size) });
                        x += size;
                        continue;
                    }

                    var pending = new StringBuilder();
                    float pendingX = x;

                    foreach (var chunk in SplitKeepingSpaces(Sanitize(span.Text, font)))
                    {
                        float w = font.MeasureString(chunk).X;
                        bool startsLine = current.Count == 0 && pending.Length == 0;
                        if (x + w > maxWidth && !startsLine && chunk.Trim().Length > 0)
                        {
                            Flush(current, span, pending, pendingX, font);
                            result.Add(current);
                            current = new List<PlacedSpan>();
                            x = ContinuationIndent;
                            pendingX = x;
                            string trimmed = chunk.TrimStart();
                            pending.Append(trimmed);
                            x += font.MeasureString(trimmed).X;
                            continue;
                        }
                        pending.Append(chunk);
                        x += w;
                    }

                    Flush(current, span, pending, pendingX, font);
                }

                result.Add(current);
            }
            return result;
        }

        private static void Flush(List<PlacedSpan> line, RichSpan span, StringBuilder pending, float x, SpriteFont font)
        {
            if (pending.Length == 0)
                return;
            string text = pending.ToString();
            line.Add(new PlacedSpan { Span = span, Text = text, X = x, Size = font.MeasureString(text) });
            pending.Clear();
        }

        /// <summary>"a bc  d" -> "a ", "bc  ", "d" (leading spaces become their own chunk).</summary>
        private static IEnumerable<string> SplitKeepingSpaces(string text)
        {
            var sb = new StringBuilder();
            bool inSpaces = false;
            foreach (char c in text)
            {
                if (c == ' ')
                {
                    inSpaces = true;
                    sb.Append(c);
                }
                else
                {
                    if (inSpaces && sb.Length > 0)
                    {
                        yield return sb.ToString();
                        sb.Clear();
                    }
                    inSpaces = false;
                    sb.Append(c);
                }
            }
            if (sb.Length > 0)
                yield return sb.ToString();
        }

        private static SpriteFont _cachedFont;
        private static HashSet<char> _cachedChars;

        public static string Sanitize(string text, SpriteFont font)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            if (_cachedFont != font)
            {
                _cachedFont = font;
                _cachedChars = new HashSet<char>(font.Characters);
            }
            char fallback = font.DefaultCharacter ?? '?';
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
                sb.Append(_cachedChars.Contains(c) ? c : fallback);
            return sb.ToString();
        }

        /// <summary>Widest visual line, in pixels.</summary>
        public static float MeasureWidth(List<List<PlacedSpan>> visualLines)
        {
            float max = 0f;
            foreach (var line in visualLines)
                if (line.Count > 0)
                {
                    var last = line[line.Count - 1];
                    max = Math.Max(max, last.X + last.Size.X);
                }
            return max;
        }
    }
}
