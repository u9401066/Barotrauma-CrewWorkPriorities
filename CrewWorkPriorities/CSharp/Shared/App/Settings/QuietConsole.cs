#if CLIENT
// 2.27.0 (Q3, <RuntimeFixes quietf3>, published off): F3 shows each kind of line from the game and other mods once and counts the
// rest (the rule: Domain/Console/ConsoleFold.cs); everything is in the console_ file (ConsoleLog). Errors, what is urgent and the
// answers to typed commands are never held back. A prefix on the console's own AddMessage: it runs on the main thread, for each
// line, after the game's own file and every MessageHandler listener have had it, so a line held here is missing in the list only.
// NOTHING the prefix calls may write a console line: DebugConsole.Update empties the queue in a loop, a line per line never ends.
// Whole file client only (lint R28). Ref R15: client DebugConsole.cs (Update, AddMessage, ExecuteCommand, Command.RelayToServer),
// GUIListBox.cs (RemoveChild, ClearChildren).
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>F3 without the noise (2.27.0): what the player's own console shows, the one row that counts the rest, and cwp_log f3.</summary>
    internal static class QuietConsole
    {
        /// <summary>What comes within this many seconds of a typed command is taken for its answer (a server's or a mod's look like any line).</summary>
        private const double AnswerTime = 30;
        /// <summary>The most lines the game's list has.</summary>
        private const int Most = 300;
        /// <summary>The most warnings remembered as seen, over all sessions.</summary>
        private const int MostSeen = 1000;

        /// <summary>The fold (null: off, F3 is the game's).</summary>
        private static ConsoleFold fold;
        /// <summary>The warnings this computer has shown before, oldest first (logs/console_seen.txt).</summary>
        private static readonly List<string> seen = new List<string>();
        private static long seenWritten;

        /// <summary>When the last command was typed (by the lines' own times), and F3 was open then and has been since.</summary>
        private static double commandAt = double.NegativeInfinity;
        private static bool stayedOpen;
        /// <summary>Old lines are being gone through: only their own times count.</summary>
        private static bool tidying;
        /// <summary>F3 was open a frame ago.</summary>
        private static bool wasOpen;

        /// <summary>The row that counts the held lines, its text, and how many it says.</summary>
        private static GUIComponent row;
        private static string rowText;
        private static int rowSays;

        /// <summary>"(37 more times)", looked up beforehand: a text that can't be read is a console line.</summary>
        private static string againText = "";

        /// <summary>What went wrong in the prefix; said by the next <see cref="Tick"/>, once.</summary>
        private static Exception fault;
        private static bool faultSaid;

        private static string SeenPath => HostFiles.Path("logs", "console_seen.txt");

        internal static Module Register() => new Module("安靜主控台")
        {
            KeepWhenDisabled = true,
            Patches = p => p.Patch(typeof(DebugConsole), nameof(DebugConsole.AddMessage), typeof(QuietConsole), prefix: nameof(AddMessagePrefix),
                args: new[] { typeof(ColoredText) }),
        };

        /// <summary>At the end of the load: cwp_log f3 answers, and with the setting on the fold starts (a fault leaves F3 to the game).</summary>
        internal static void Start()
        {
            LogConsole.F3 = Command;
            if (!Fixes.QuietF3.On) { return; }
            try { Fold(); }
            catch (Exception e)
            {
                fold = null;
                ModLog.Error("安靜主控台", e);
            }
        }

        /// <summary>A line on its way into F3's list; false: it stays out and is counted.</summary>
        public static bool AddMessagePrefix(ref ColoredText msg)
        {
            if (fold == null || DebugConsole.listBox == null) { return true; }
            try
            {
                double at = Seconds(msg.Time);
                if (msg.IsCommand)
                {
                    commandAt = at;
                    if (!tidying) { stayedOpen = DebugConsole.IsOpen; }
                    return true;
                }
                if (at >= commandAt && at - commandAt <= AnswerTime) { return true; }
                if (!tidying && (stayedOpen || DebugConsole.activeQuestionText != null)) { return true; }
                if (ConsoleFold.IsOurs(msg.Text)) { return true; }
                // Without the Windows user's name: the shapes of warnings go into console_seen.txt.
                if (fold.Hold(ConsoleLog.Private(msg.Text), ConsoleFold.KindOf(msg.Text, msg.Color.R, msg.Color.G, msg.Color.B, msg.IsError), at, out int before))
                {
                    // The game's list of messages still gets it: the crash report, the network error report and dumptofile read that.
                    DebugConsole.Messages.Add(msg);
                    if (DebugConsole.Messages.Count > Most) { DebugConsole.Messages.RemoveRange(0, DebugConsole.Messages.Count - Most); }
                    return false;
                }
                if (before > 0)
                {
                    msg = new ColoredText($"{msg.Text} {againText.Replace("[n]", Number(before))}", msg.Color, false, msg.IsError);
                }
            }
            catch (Exception e) { fault ??= e; }
            return true;
        }

        /// <summary>Every frame, also in the lobby: F3 opening and closing, the row, and what was seen in it.</summary>
        internal static void Tick()
        {
            if (fault != null && !faultSaid)
            {
                faultSaid = true;
                ModLog.Error("安靜主控台", fault);
            }
            // A line is held only while it goes into the file: when that can't be written, F3 shows everything again.
            if (fold != null && !ConsoleLog.Running) { Unfold(); }
            bool open = DebugConsole.IsOpen;
            if (!open) { stayedOpen = false; }
            if (open && !wasOpen)
            {
                StayHere();
                CountRow();
            }
            wasOpen = open;
            if (open && Environment.TickCount64 - seenWritten >= 1000) { WriteSeen(); }
        }

        /// <summary>CWP is unloaded: the row goes, the console is the game's again. Held lines aren't put back.</summary>
        internal static void Stop()
        {
            // First: the rest of CWP's unloading comes after this, whatever the console's window does.
            LogConsole.F3 = null;
            try
            {
                if (DebugConsole.IsOpen) { WriteSeen(); }
                RemoveRow();
            }
            catch (Exception e) { ModLog.Error("安靜主控台", e); }
            fold = null;
        }

        /// <summary>cwp_log f3 [detail]: every line again, for this session; cwp_log f3 key: the fold, also with the setting off.</summary>
        private static string Command(string word)
        {
            if (word.Equals("key", StringComparison.OrdinalIgnoreCase))
            {
                Fold();
                return SettingsWindow.Text("cwpmenu.f3.fold", "[CWP] F3 現在收起重複的行和其他模組的一般訊息");
            }
            if (fold != null) { Unfold(); }
            return SettingsWindow.Text("cwpmenu.f3.all", "[CWP] F3 又顯示每一行，直到離開這場遊戲｜cwp_log f3 key 再收起來");
        }

        /// <summary>
        /// Starts the file and the fold, and goes once through what F3 shows already: the prefix sorts each line, their order and times
        /// stay. Red lines that had scrolled out come back that way. Not while the console waits for an answer (its question is in the list).
        /// </summary>
        private static void Fold()
        {
            ConsoleLog.Start();
            if (fold != null) { return; }
            ReadSeen();
            againText = SettingsWindow.Text("cwpmenu.f3.again", "（又 [n] 次）", ("n", "[n]"));
            fold = new ConsoleFold(seen);
            if (DebugConsole.activeQuestionText == null) { Refill(ConsoleLog.Before()); }
        }

        /// <summary>Every line again: the game's own list of messages has had the held ones too (its last 300).</summary>
        private static void Unfold()
        {
            fold = null;
            RemoveRow();
            Refill(new List<ColoredText>(DebugConsole.Messages));
        }

        /// <summary>F3's list made again from these lines.</summary>
        private static void Refill(List<ColoredText> lines)
        {
            if (DebugConsole.listBox == null) { return; }
            var (at, stayed) = (commandAt, stayedOpen);
            commandAt = double.NegativeInfinity;
            tidying = true;
            try
            {
                DebugConsole.listBox.ClearChildren();
                DebugConsole.Messages.Clear();
                foreach (var line in lines) { DebugConsole.AddMessage(line); }
            }
            finally
            {
                tidying = false;
                (commandAt, stayedOpen) = (Math.Max(at, commandAt), stayed);
            }
        }

        /// <summary>
        /// cwp_log is answered here, not by the server: vanilla relays a permitted command as it is, and a host is permitted all. The Lua
        /// file (which made the command, perhaps again since) sends its other words to the server itself, which takes them from the host and
        /// from who has every permission. Who was given only this command keeps vanilla's way, or he would lose its other words.
        /// </summary>
        private static void StayHere()
        {
            if (GameMain.Client != null && !GameMain.Client.HasPermission(ClientPermissions.All)) { return; }
            if (DebugConsole.Commands.Find(c => c.Names.Contains("cwp_log".ToIdentifier())) is DebugConsole.Command own) { own.RelayToServer = false; }
        }

        /// <summary>F3 was opened: the one row, last in the list, says how many lines were held and whose.</summary>
        private static void CountRow()
        {
            if (fold == null || fold.Total == 0 || DebugConsole.listBox == null) { return; }
            if (row != null && rowSays == fold.Total && DebugConsole.listBox.Content.Children.LastOrDefault() == row) { return; }
            RemoveRow();
            rowSays = fold.Total;
            rowText = SettingsWindow.Text("cwpmenu.f3.row", "[CWP] 這裡收起了 [n] 行（[who]），其中 [r] 行是重複的警告或錯誤｜cwp_log f3 全部放出來｜完整內容在 logs/[file]",
                ("n", Number(fold.Total)), ("who", Whose()), ("r", Number(fold.Repeats)), ("file", ConsoleLog.Name));
            DebugConsole.AddMessage(new ColoredText(rowText, Color.LightGray, false, false));
            row = DebugConsole.listBox.Content.Children.LastOrDefault();
        }

        private static void RemoveRow()
        {
            if (row != null) { DebugConsole.listBox?.RemoveChild(row); }
            if (rowText != null) { DebugConsole.Messages.RemoveAll(m => ReferenceEquals(m.Text, rowText)); }
            row = null;
            rowText = null;
        }

        /// <summary>The three with the most held lines by name, the others as a number.</summary>
        private static string Whose()
        {
            var all = fold.Held.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();
            var parts = all.Take(3).Select(p => p.Key.Length == 0 ? SettingsWindow.Text("cwpmenu.f3.game", "遊戲 [n]", ("n", Number(p.Value))) : $"{p.Key} {Number(p.Value)}").ToList();
            if (all.Count > 3)
            {
                parts.Add(SettingsWindow.Text("cwpmenu.f3.more", "其他 [k] 個模組 [n]", ("k", Number(all.Count - 3)), ("n", Number(all.Skip(3).Sum(p => p.Value)))));
            }
            return string.Join(Languages.IsCjk(Languages.Here) ? "、" : ", ", parts);
        }

        /// <summary>The warnings of earlier sessions (none when the file isn't there; deleting it shows all once more).</summary>
        private static void ReadSeen()
        {
            seen.Clear();
            try { if (File.Exists(SeenPath)) { seen.AddRange(File.ReadAllLines(SeenPath).Where(l => l.Length > 0)); } }
            catch (Exception e) { ModLog.Error("安靜主控台（看過的警告）", e); }
        }

        /// <summary>The warnings in the list while F3 is open: from the next session on they are held.</summary>
        private static void WriteSeen()
        {
            if (fold == null || fold.Fresh.Count == 0) { return; }
            seenWritten = Environment.TickCount64;
            seen.AddRange(fold.Fresh);
            fold.Fresh.Clear();
            if (seen.Count > MostSeen) { seen.RemoveRange(0, seen.Count - MostSeen); }
            try
            {
                UserSettingsFile.WriteText(SeenPath, string.Join("\n", seen) + "\n");
            }
            catch (Exception e) { ModLog.Error("安靜主控台（看過的警告）", e); }
        }

        /// <summary>A line's time in seconds (the game writes it in the invariant culture).</summary>
        private static double Seconds(string time) =>
            DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at.Ticks / (double)TimeSpan.TicksPerSecond : 0;

        private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
#endif
