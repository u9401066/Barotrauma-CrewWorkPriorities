#if CLIENT
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Draw on the side with space, away from the pointer and the game's own tooltip.</summary>
    internal static partial class GearCompare
    {
        /// <summary>Laid out once per comparison. No GUI components are added to a store or a fabricator.</summary>
        private sealed class Card
        {
            private readonly GUIFont font = GUIStyle.SmallFont;
            private readonly int pad, line, width, height;
            private readonly List<(int X, int Y, string Text, Color Tint)> cells = new();
            private readonly Color ink = new Color(235, 242, 247);
            private readonly Color quiet = new Color(178, 198, 209);
            private readonly Color accent = new Color(125, 222, 231);

            private int Measure(string text) => (int)Math.Ceiling(font.MeasureString(text).X);
            private string Fit(string text, int limit)
            {
                if (Measure(text) <= limit) { return text; }
                int lo = 0, hi = text.Length;
                while (lo + 1 < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (Measure(text.Substring(0, mid) + "…") <= limit) { lo = mid; } else { hi = mid; }
                }
                if (lo > 0 && char.IsHighSurrogate(text[lo - 1])) { lo--; }
                return text.Substring(0, lo) + "…";
            }

            private void Left(int x, int y, string text, Color color, int limit) =>
                cells.Add((x, y, Fit(text, limit), color));

            private void Right(int x, int y, string text, Color color, int limit)
            {
                string value = Fit(text, limit);
                cells.Add((x - Measure(value), y, value, color));
            }

            internal Card(Preview view, string title, string reference, List<Row> rows)
            {
                pad = Math.Max(7, (int)(11 * view.Scale));
                line = (int)Math.Ceiling(font.MeasureString("Ag 09").Y) + Math.Max(3, pad / 2);
                bool compare = view.Worn != null;
                int column = Math.Max(Measure("−100.00%"), Measure(Label("worn"))) + pad;
                int maxWidth = Math.Min(view.Width - 4 * pad, (int)(view.Width * 0.52f));
                width = Math.Min(maxWidth, Math.Max(30 * pad, Measure(Label("laceration")) + 4 * pad + 3 * column));
                int space = width - 2 * pad;
                column = Math.Min(column, space * 22 / 100);
                int end = width - pad;
                int offered = compare ? end - 2 * column : end;
                int labels = offered - column - pad;
                int y = pad;
                Left(pad, y, Label(view.Craft ? "craft" : "buy") + "  ·  " + Label("base"), accent, space);
                Left(pad, y += line, title, ink, space);
                Left(pad, y += line, compare ? Label("worn") + "  ·  " + reference : reference, quiet, space);
                y += line + pad;
                Left(pad, y, Label("attribute"), quiet, labels);
                Right(offered, y, Label("new"), accent, column - 2);
                if (compare)
                {
                    Right(end - column, y, Label("worn"), quiet, column - 2);
                    Right(end, y, "Δ", quiet, column - 2);
                }
                bool hasArmour = false;
                int remaining = rows.Count;
                foreach (Row row in rows)
                {
                    if (y + 4 * line + 3 * pad > view.Height) { break; }
                    y += line;
                    hasArmour |= ArmourStat(row.Key);
                    Left(pad, y, Label(row.Key), ink, labels);
                    Right(offered, y, row.New, accent, column - 2);
                    if (compare)
                    {
                        Right(end - column, y, row.Worn, quiet, column - 2);
                        var tint = row.Benefit > 0 ? new Color(137, 230, 167) :
                            row.Benefit < 0 ? new Color(255, 164, 136) : quiet;
                        Right(end, y, row.Delta, tint, column - 2);
                    }
                    remaining--;
                }
                y += line + pad / 2;
                if (remaining > 0) { Left(pad, y, "+" + remaining, quiet, space); y += line; }
                if (hasArmour) { Left(pad, y, Label("protection"), quiet, space); y += line; }
                if (view.Quality == null && rows.Exists(r => r.Key == "quality" && r.New == "?"))
                {
                    Left(pad, y, Label("uncertain"), quiet, space);
                    y += line;
                }
                height = y + pad;
            }

            internal void Draw(SpriteBatch batch, int screenWidth, int screenHeight)
            {
                var mouse = PlayerInput.MousePosition;
                int far = mouse.X < screenWidth / 2f ? screenWidth - width - pad : pad;
                int y = Math.Max(pad, (screenHeight - height) / 2);
                var bounds = new Rectangle(far, y, width, height);
                var tip = GUIComponent.toolTipBlock?.Rect ?? Rectangle.Empty;
                if (bounds.Intersects(tip))
                {
                    if (tip.Bottom + height + 2 * pad <= screenHeight) { bounds.Y = tip.Bottom + pad; }
                    else if (tip.Top >= height + 2 * pad) { bounds.Y = tip.Top - height - pad; }
                }
                if (CargoPrompt.VisibleBounds is Rectangle request && bounds.Intersects(request))
                {
                    bounds.Y = BelowRequest(request.Bottom, height, pad, screenHeight);
                    if (bounds.Y < 0 || bounds.Intersects(tip)) { return; }
                }
                if (bounds.Contains((int)mouse.X, (int)mouse.Y) || height > screenHeight - pad || width < 150) { return; }
                GUI.DrawRectangle(batch, bounds, new Color(12, 23, 31, 248), true);
                GUI.DrawRectangle(batch, bounds, new Color(74, 112, 128));
                GUI.DrawRectangle(batch, new Rectangle(bounds.X + 1, bounds.Y + 1, 3, line * 3 + pad), accent, true);
                GUI.DrawRectangle(batch, new Rectangle(bounds.X + pad, bounds.Y + line * 3 + pad + pad / 2, width - 2 * pad, 1),
                    new Color(60, 89, 107), true);
                foreach (var cell in cells)
                {
                    GUI.DrawString(batch, new Vector2(bounds.X + cell.X, bounds.Y + cell.Y), cell.Text, cell.Tint, font: font);
                }
            }
        }
    }
}
#endif
