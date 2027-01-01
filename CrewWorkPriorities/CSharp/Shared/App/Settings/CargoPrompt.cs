#if CLIENT
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>A single question on the HUD. The frame has no backdrop, modal input or keyboard shortcuts.</summary>
    internal sealed class CargoPrompt
    {
        /// <summary>Do not advertise support if this client could not attach the game screen patch.</summary>
        internal static bool Available { get; set; }
        private static CargoPrompt current;

        /// <summary>Keep the player's response buttons clear of item comparisons.</summary>
        internal static Rectangle? VisibleBounds => current?.shown == true && current.frame?.Visible == true
            ? current.frame.Rect : (Rectangle?)null;

        private readonly int ticket;
        private readonly Character player = Character.Controlled;
        private readonly GameSession session = GameMain.GameSession;
        private readonly GameClient connection = GameMain.Client;
        private double expires = GameClock.Now + 45.0;
        private bool shown;
        private GUIFrame frame;
        private GUITextBlock clock;
        private int seconds;

        private CargoPrompt(int ticket) { this.ticket = ticket; }

        /// <summary>Cancel or replace the old question. Single player can fall back to chat if the HUD is unavailable.</summary>
        internal static bool Show(int ticket, string speaker, string question)
        {
            Close();
            if (!Available || ticket <= 0 || string.IsNullOrWhiteSpace(question)) { return false; }
            try
            {
                var prompt = new CargoPrompt(ticket);
                if (!prompt.Valid() || GUI.Canvas == null) { return false; }
                current = prompt;
                prompt.Build(speaker, question);
                prompt.Countdown();
                return true;
            }
            catch (Exception e)
            {
                Close();
                SettingsMenu.Fail("顯示船員請示", e);
                return false;
            }
        }

        /// <summary>The ticket belongs to this character, connection and round. A disconnect cannot become a local reply.</summary>
        private bool Valid() =>
            GameClock.Now < expires && session != null && session.IsRunning && !session.RoundEnding &&
            ReferenceEquals(session, GameMain.GameSession) && ReferenceEquals(connection, GameMain.Client) &&
            (connection != null || GameMain.NetworkMember == null) && player != null && ReferenceEquals(player, Character.Controlled) &&
            !player.Removed && !player.IsDead && !player.IsIncapacitated;

        /// <summary>Also runs while the game screen is not selected, so a question cannot survive in the lobby.</summary>
        internal static void Tick()
        {
            if (current == null) { return; }
            if (!current.Valid()) { Close(); }
        }

        /// <summary>Only the question and its controls participate in the game's normal HUD update and drawing order.</summary>
        public static void ScreenPostfix()
        {
            if (current == null) { return; }
            try
            {
                Tick();
                if (current == null || GUI.PauseMenuOpen || GUI.DisableHUD || CharacterHUD.HideHUD) { return; }
                var prompt = current;
                if (!prompt.shown) { prompt.expires = GameClock.Now + 45.0; }
                prompt.Countdown();
                prompt.frame.AddToGUIUpdateList();
                if (!prompt.shown)
                {
                    prompt.shown = true;
                    if (!prompt.Notify(Compat.CargoShown)) { Close(); }
                }
            }
            catch (Exception e)
            {
                var prompt = current;
                Close();
                if (prompt?.Valid() == true) { prompt.Notify(Compat.CargoFailed); }
                SettingsMenu.Fail("更新船員請示", e);
            }
        }

        /// <summary>Detached buttons cannot answer a newer ticket.</summary>
        internal static void Close()
        {
            var old = current?.frame;
            current = null;
            if (old == null) { return; }
            try
            {
                old.Visible = false;
                old.RemoveFromGUIUpdateList(alsoChildren: true);
                old.RectTransform.Parent = null;
            }
            catch (Exception e) { SettingsMenu.Fail("關閉船員請示", e); }
        }

        private bool Notify(byte choice)
        {
            if (connection != null) { return SettingsClient.SendCargo(ticket, choice); }
            CrewDecisions.Reply(null, ticket, choice);
            return true;
        }

        private void Answer(byte choice)
        {
            if (!ReferenceEquals(this, current) || !shown || GUI.PauseMenuOpen) { return; }
            if (!Valid()) { Close(); return; }
            if (connection == null) { Close(); Notify(choice); }
            else if (Notify(choice)) { Close(); }
        }

        private void Countdown()
        {
            int left = Math.Max(0, (int)Math.Ceiling(expires - GameClock.Now));
            if (seconds == left) { return; }
            seconds = left;
            clock.Text = "0:" + left.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Leave the centre clear. Allow the question to wrap and shrink in longer translations.</summary>
        private void Build(string speaker, string question)
        {
            string title = SettingsWindow.Text("cwpmenu.cargo.title", "[name] 請示", ("name", speaker ?? ""));
            frame = new GUIFrame(new RectTransform(new Vector2(0.33f, 0.22f), GUI.Canvas, Anchor.TopRight,
                minSize: new Point(320, 154)) { RelativeOffset = new Vector2(0.015f, 0.16f) });
            var main = new GUILayoutGroup(new RectTransform(new Vector2(0.92f, 0.88f), frame.RectTransform, Anchor.Center))
                { Stretch = true, RelativeSpacing = 0.03f };
            var header = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.21f), main.RectTransform), isHorizontal: true)
                { Stretch = true, RelativeSpacing = 0.02f };
            new GUITextBlock(new RectTransform(new Vector2(0.83f, 1f), header.RectTransform), title, font: GUIStyle.SubHeadingFont)
                { AutoScaleHorizontal = true, AutoScaleVertical = true, CanBeFocused = false };
            clock = new GUITextBlock(new RectTransform(new Vector2(0.15f, 1f), header.RectTransform), "",
                textColor: GUIStyle.TextColorDim, font: GUIStyle.SmallFont, textAlignment: Alignment.CenterRight)
                { AutoScaleHorizontal = true, CanBeFocused = false };
            var body = new GUITextBlock(new RectTransform(new Vector2(1f, 0.47f), main.RectTransform), question, wrap: true)
                { CanBeFocused = false };
            // Taller questions can grow the panel to a third of the HUD. Beyond that, fit the wrapped text.
            int needed = (int)Math.Ceiling(body.TextSize.Y / (0.88f * 0.47f));
            var min = frame.RectTransform.MinSize;
            frame.RectTransform.MinSize = new Point(min.X, Math.Max(min.Y, Math.Min(needed, GUI.Canvas.Rect.Height / 3)));
            body.AutoScaleVertical = true;
            var row = new GUILayoutGroup(new RectTransform(new Vector2(1f, 0.26f), main.RectTransform), isHorizontal: true)
                { Stretch = true, RelativeSpacing = 0.025f };
            var yes = Option(row, 1, "cwpmenu.cargo.yes", "要");
            var no = Option(row, 2, "cwpmenu.cargo.no", "不要");
            var later = Option(row, 3, "cwpmenu.cargo.later", "略過");
            GUITextBlock.AutoScaleAndNormalize(new[] { yes.TextBlock, no.TextBlock, later.TextBlock });
        }

        private GUIButton Option(GUILayoutGroup row, byte choice, string tag, string fallback) =>
            new GUIButton(new RectTransform(new Vector2(0.316f, 1f), row.RectTransform), SettingsWindow.Text(tag, fallback), style: "GUIButtonSmall")
            {
                OnClicked = (button, value) => SettingsWindow.Guard("回覆船員請示", () => Answer(choice)),
            };
    }
}
#endif
