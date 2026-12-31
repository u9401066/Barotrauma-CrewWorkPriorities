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
        }

        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);
        internal static bool Busy => Mine.Open != null;
        internal static Func<int, string, string, bool> Show;
        internal static Module Register() => new Module("請示") { Tick = (m, c) => Tick() };

        /// <summary>Until the question is actually displayed, even its recipient cannot answer it.</summary>
        internal sealed class Ticket
        {
            internal readonly int Number = (Guid.NewGuid().GetHashCode() & 0x3fffffff) + 1;
            internal readonly Character Player;
            private double deadline;

            internal Ticket(Character player) { Player = player; }
            internal void Sent(double now) { deadline = now + 45.0; }
            internal bool Expired(double now) => deadline > 0 && now >= deadline;

            internal bool Take(Character player, int number, byte choice, double now)
            {
                if (Player == null || player != Player || Number != number || choice < 1 || choice > 3 || now >= deadline) { return false; }
                deadline = 0;
                return true;
            }
        }

        /// <summary>The callback belongs to the feature. No prompt writes a preference, accepts free text or invents an order.</summary>
        private sealed class Question
        {
            public string Key;
            public Ticket Ticket;
            public Client Client;
            public Character Speaker;
            public bool Urgent, Visible;
            public double DisplayAt;
            public Func<bool> Valid;
            public Func<string, string> Text;
            public Action<byte> Answer;
            public Func<bool> Fallback;
            public readonly double ArriveBy = GameClock.Now + 18.0;
            private readonly int version = Config.Version;

            public bool Current()
            {
                if (Mine.Open != this || version != Config.Version || !Config.IsAuthority || !Config.Enabled ||
                    GameMain.GameSession?.IsRunning != true || GameMain.GameSession.RoundEnding ||
                    (Visible ? Ticket.Expired(GameClock.Now) : GameClock.Now >= ArriveBy) ||
                    (!Urgent && Speech.Policy.InCrisis)) { return false; }
                var player = Ticket.Player;
                if (!Players.Able(player) || player.Submarine == null || !WorldState.IsAvailable(player) ||
                    (Client == null ? GameMain.NetworkMember != null || player != Character.Controlled : Compat.ClientOf(player) != Client) ||
                    (Speaker != null && (!Config.IsManagedBot(Speaker) || Speaker.IsIncapacitated))) { return false; }
                try { return Valid(); }
                catch (Exception e) { ModLog.Error(nameof(CrewDecisions), e); return false; }
            }

            private bool Send(int number, string name, string text) => Client == null
                ? Show?.Invoke(number, name, text) == true : Compat.CargoPrompt(Client, number, name, text);

            private string Words()
            {
                var language = Languages.OfClient?.Invoke(Client) ?? Languages.Here;
                return Text(Languages.IsOffered(language) ? language : "English");
            }

            /// <summary>A private teamwork line is immediate and never starts another walk. Urgent decisions never wait.</summary>
            public void Deliver()
            {
                if (!Current() || Visible || DisplayAt > 0) { return; }
                if (!Urgent && Speaker != null && (Client == null ? Show != null : Compat.CanPrompt(Client)) &&
                    Speech.Tell(Speaker, Ticket.Player, Word.Other, Topic.Teamwork, Words(), "cwpask" + Key, 0f))
                {
                    DisplayAt = GameClock.Now + 1.4;
                    return;
                }
                Display();
            }

            /// <summary>The ticket clock starts only after sending the panel, with all conditions rechecked.</summary>
            public void Display()
            {
                if (Visible || !Current()) { return; }
                if (!Send(Ticket.Number, Speaker?.Name ?? "CWP", Words()))
                {
                    Finish(3);
                    Fallback?.Invoke();
                    return;
                }
                Ticket.Sent(GameClock.Now);
                Visible = true;
                Journal.Note(Tag, $"{Speaker?.Name} 向 {Ticket.Player.Name} 請示 {Key}");
            }

            public void Finish(byte answer)
            {
                if (Mine.Open != this) { return; }
                Mine.Open = null;
                if (Visible && answer == 3) { Send(0, "", ""); }
                Journal.Note(Tag, $"{Ticket.Player.Name} 的請示 {Key} 結束，選項 {answer}");
                Answer(answer);
            }
        }

        /// <summary>Routine speakers may walk. A caregiver stays at the bedside. No player or another open question leaves work unapproved.</summary>
        internal static bool Ask(string key, Character speaker, Func<string, string> question, Func<bool> valid, Action<byte> decide,
            bool urgent = false, Character recipient = null, Func<bool> fallback = null)
        {
            if (!Config.IsAuthority || !Config.Enabled || Busy || (!urgent && Speech.Policy.InCrisis)) { return false; }
            var player = recipient ?? CargoSpace.PickPlayer(aboard: true);
            if (player == null) { return false; }
            var q = new Question
            {
                Key = key, Ticket = new Ticket(player), Client = Compat.ClientOf(player), Speaker = speaker ?? (urgent ? Speech.VoiceFor(player) : Conversation.SpeakerFor(player)),
                Urgent = urgent, Text = question, Valid = valid, Answer = decide, Fallback = fallback
            };
            Mine.Open = q;
            if (!q.Current()) { Mine.Open = null; return false; }
            if (urgent || !Speech.ApproachEnabled || q.Speaker == null || !Conversation.Approach(q.Speaker, player, q.Current, q.Deliver))
            {
                q.Deliver();
            }
            return true;
        }

        /// <summary>Authority resolves the real sender again, consumes once and rechecks the live subject before calling the feature.</summary>
        internal static void Reply(Client client, int ticket, byte choice)
        {
            var q = Mine.Open;
            if (q == null || !q.Visible || q.Client != client || (client == null) != (GameMain.NetworkMember == null)) { return; }
            var player = client == null ? Character.Controlled : client.Character;
            if (!q.Ticket.Take(player, ticket, choice, GameClock.Now)) { return; }
            q.Finish(q.Current() ? choice : (byte)3);
        }

        private static void Tick()
        {
            var state = Mine;
            var q = state.Open;
            double now = GameClock.Now;
            if (q == null || !Cadence.Due(ref state.Next, now, 0.5)) { return; }
            if (!q.Current()) { q.Finish(3); }
            else if (!q.Visible && q.DisplayAt > 0 && now >= q.DisplayAt) { q.Display(); }
        }
    }
}
