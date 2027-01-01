using Barotrauma;
using Barotrauma.Networking;
using System;

namespace CrewWorkPriorities
{
    /// <summary>One question per crew. The server retains the action, the player sees only words and a one-use ticket.</summary>
    internal static class CrewDecisions
    {
        private const string Tag = "請示";

        /// <summary>Questions expire with their round. A queued walk has its own short deadline.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 229;
            public Question Open;
            public double Next;
            public Character Missed;
            public double RetryAfter;
        }

        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);
        internal static bool Busy => Mine.Open != null;
        internal static Func<int, string, string, bool> Show;
        internal static bool CanShow(Character player) => GameMain.NetworkMember == null ? Show != null : Compat.CanPrompt(Compat.ClientOf(player));
        internal static Module Register() => new Module("請示") { Tick = (m, c) => Tick() };

        /// <summary>Until the question is actually displayed, even its recipient cannot answer it.</summary>
        internal sealed class Ticket
        {
            internal readonly int Number = (Guid.NewGuid().GetHashCode() & 0x3fffffff) + 1;
            internal readonly Character Player;
            private double deadline;
            private byte? selected;
            private bool closed;
            internal bool Dispatched { get; private set; }
            internal bool Visible { get; private set; }

            internal Ticket(Character player) { Player = player; }
            internal void Sent(double now, bool receipt = false)
            {
                if (Dispatched || closed) { return; }
                Dispatched = true;
                Visible = !receipt;
                deadline = now + (receipt ? 8.0 : 45.0);
            }

            internal bool Displayed(Character player, int number, double now)
            {
                if (!Dispatched || Visible || Player == null || player != Player || number != Number || now >= deadline) { return false; }
                Visible = true;
                deadline = now + 45.0;
                return true;
            }

            internal bool Expired(double now) => deadline > 0 && now >= deadline;

            internal bool Take(Character player, int number, byte choice, double now)
            {
                if (!Visible || Player == null || player != Player || Number != number || choice < 1 || choice > 3 || now >= deadline) { return false; }
                deadline = 0;
                selected = choice;
                return true;
            }

            /// <summary>Only a valid, visible offer can be spent. Null returns the work to its owner for a fresh appraisal.</summary>
            internal byte? Close(bool current, double now)
            {
                closed = true;
                byte? answer = null;
                if (current && Visible)
                {
                    answer = selected;
                    if (Expired(now)) { answer = 3; }
                }
                Visible = false;
                deadline = 0;
                return answer;
            }
        }

        /// <summary>The callback belongs to the feature. No prompt writes a preference, accepts free text or invents an order.</summary>
        private sealed class Question
        {
            public string Key;
            public Ticket Ticket;
            public Client Client;
            public Character Speaker;
            public bool Urgent;
            public double DisplayAt;
            public Func<bool> Valid;
            public Func<string, string> Text;
            public Action<byte> Answer;
            public Action Interrupted;
            public Action Fallback;
            public readonly double ArriveBy = GameClock.Now + 18.0;
            private readonly int version = Config.Version;

            public bool Current() => Subject() && (Ticket.Dispatched ? !Ticket.Expired(GameClock.Now) : GameClock.Now < ArriveBy);

            public bool Subject()
            {
                if (Mine.Open != this || version != Config.Version || !Config.IsAuthority || !Config.Enabled ||
                    GameMain.GameSession?.IsRunning != true || GameMain.GameSession.RoundEnding ||
                    (!Urgent && Speech.Policy.InCrisis)) { return false; }
                var player = Ticket.Player;
                if (!Players.Able(player) || player.Submarine == null || !WorldState.IsAvailable(player) ||
                    (Client == null ? GameMain.NetworkMember != null || player != Character.Controlled : Compat.ClientOf(player) != Client) ||
                    (Speaker != null && (!Config.IsManagedBot(Speaker) || Speaker.IsIncapacitated))) { return false; }
                try { return Valid(); }
                catch (Exception e) { ModLog.Error(nameof(CrewDecisions), e); return false; }
            }

            private bool Send(int number, string name, string text, out bool receipt)
            {
                if (Client != null) { return Compat.CargoPrompt(Client, number, name, text, out receipt); }
                receipt = true;
                return Show?.Invoke(number, name, text) == true;
            }

            private string Words()
            {
                var language = Languages.OfClient?.Invoke(Client) ?? Languages.Here;
                return Text(Languages.IsOffered(language) ? language : "English");
            }

            /// <summary>A private teamwork line is immediate and never starts another walk. Urgent decisions never wait.</summary>
            public void Deliver()
            {
                if (!Current() || Ticket.Dispatched || DisplayAt > 0) { return; }
                if (!Urgent && Speaker != null && (Client == null ? Show != null : Compat.CanPrompt(Client)) &&
                    Speech.Tell(Speaker, Ticket.Player, Word.Other, Topic.Teamwork, Words(), "cwpask" + Key, 0f))
                {
                    DisplayAt = GameClock.Now + 1.4;
                    return;
                }
                Display();
            }

            /// <summary>Legacy peers start the clock on send. New clients and solo wait for the first HUD update.</summary>
            public void Display()
            {
                if (Ticket.Dispatched || !Current()) { return; }
                if (!Send(Ticket.Number, Speaker?.Name ?? "CWP", Words(), out bool receipt))
                {
                    Finish(unavailable: true);
                    return;
                }
                Ticket.Sent(GameClock.Now, receipt);
                if (Ticket.Visible) { NoteShown(); }
            }

            public void NoteShown()
            {
                if (Mine.Missed == Ticket.Player) { Mine.Missed = null; }
                Journal.Note(Tag, $"{Speaker?.Name} 向 {Ticket.Player.Name} 請示 {Key}");
            }

            /// <summary>Interruption never stands for consent or a player's skip. A bedside question still closes conservatively.</summary>
            public void Finish(bool current = false, bool unavailable = false)
            {
                if (Mine.Open != this) { return; }
                Mine.Open = null;
                byte? answer = Ticket.Close(current, GameClock.Now);
                if (Ticket.Dispatched && (!answer.HasValue || answer == 3)) { Send(0, "", "", out _); }
                if (!answer.HasValue && Interrupted != null)
                {
                    Journal.Note(Tag, $"{Ticket.Player.Name} 的請示 {Key} 已撤回，尚未決定");
                    Interrupted();
                    if (unavailable)
                    {
                        Mine.Missed = Ticket.Player;
                        Mine.RetryAfter = GameClock.Now + 30.0;
                        Fallback?.Invoke();
                    }
                    return;
                }
                byte choice = answer ?? 3;
                Journal.Note(Tag, $"{Ticket.Player.Name} 的請示 {Key} 結束，選項 {choice}");
                Answer(choice);
            }
        }

        /// <summary>Routine speakers may walk. A caregiver stays at the bedside. No player or another open question leaves work unapproved.</summary>
        internal static bool Ask(string key, Character speaker, Func<string, string> question, Func<bool> valid, Action<byte> decide,
            bool urgent = false, Character recipient = null, Action fallback = null, Action interrupted = null)
        {
            if (!Config.IsAuthority || !Config.Enabled || Busy || (!urgent && Speech.Policy.InCrisis)) { return false; }
            var player = recipient ?? CargoSpace.PickPlayer(aboard: true);
            if (player == null) { return false; }
            // Never keep sending a runner to a player with a hidden HUD. Retry the panel quietly.
            bool retry = !urgent && Mine.Missed == player && CanShow(player);
            if (retry && GameClock.Now < Mine.RetryAfter) { return false; }
            var q = new Question
            {
                Key = key, Ticket = new Ticket(player), Client = Compat.ClientOf(player), Speaker = speaker ?? (urgent ? Speech.VoiceFor(player) : Conversation.SpeakerFor(player)),
                Urgent = urgent, Text = question, Valid = valid, Answer = decide, Fallback = fallback, Interrupted = interrupted
            };
            Mine.Open = q;
            if (!q.Current()) { Mine.Open = null; return false; }
            if (retry) { q.Display(); }
            else if (urgent || !Speech.ApproachEnabled || q.Speaker == null || !Conversation.Approach(q.Speaker, player, q.Current, q.Deliver))
            {
                q.Deliver();
            }
            return true;
        }

        /// <summary>Authority resolves the real sender again, consumes once and rechecks the live subject before calling the feature.</summary>
        internal static void Reply(Client client, int ticket, byte choice)
        {
            var q = Mine.Open;
            if (q == null || !q.Ticket.Dispatched || q.Client != client || (client == null) != (GameMain.NetworkMember == null)) { return; }
            var player = client == null ? Character.Controlled : client.Character;
            if (player != q.Ticket.Player || ticket != q.Ticket.Number) { return; }
            if (choice == Compat.CargoShown)
            {
                if (q.Current() && q.Ticket.Displayed(player, ticket, GameClock.Now)) { q.NoteShown(); }
                return;
            }
            if (choice == Compat.CargoFailed)
            {
                q.Finish(unavailable: q.Subject());
                return;
            }
            if (!q.Ticket.Take(player, ticket, choice, GameClock.Now)) { return; }
            q.Finish(current: q.Subject());
        }

        private static void Tick()
        {
            var state = Mine;
            var q = state.Open;
            double now = GameClock.Now;
            if (q == null || !Cadence.Due(ref state.Next, now, 0.5)) { return; }
            if (!q.Subject()) { q.Finish(); }
            else if (q.Ticket.Dispatched)
            {
                if (q.Ticket.Expired(now)) { q.Finish(current: true, unavailable: !q.Ticket.Visible); }
            }
            else if (now >= q.ArriveBy) { q.Finish(); }
            else if (q.DisplayAt > 0 && now >= q.DisplayAt) { q.Display(); }
        }
    }
}
