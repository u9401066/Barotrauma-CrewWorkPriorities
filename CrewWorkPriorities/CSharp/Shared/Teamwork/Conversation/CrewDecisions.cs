using Barotrauma;
using Barotrauma.Networking;
using System;

namespace CrewWorkPriorities
{
    /// <summary>One visible question per crew and one bounded priority wait. The server retains the action, the player sees only words and a one-use ticket.</summary>
    internal static class CrewDecisions
    {
        private const string Tag = "請示";

        /// <summary>Questions expire with their round. A queued walk has its own short deadline.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 229;
            public Question Open, Waiting;
            public double Next;
            public Character Missed;
            public double RetryAfter;
        }

        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);
        internal static bool Busy => Mine.Open != null || Mine.Waiting != null;

        /// <summary>One priority request can wait behind an ordinary panel. Never replace a visible decision.</summary>
        internal static bool CanAskUrgent => Mine.Waiting == null && Mine.Open?.Urgent != true;
        internal static bool CanInterrupt(bool dispatched, bool canRetry) => !dispatched && canRetry;
        internal static bool FieldAllowed(bool field, bool urgent, bool addressed) => !field || (urgent && addressed);
        internal static bool NeedsIntroduction(bool urgent, bool hasSpeaker, bool hasPanel, bool reportOn) =>
            !urgent && hasSpeaker && hasPanel && reportOn;

        /// <summary>Only a successful private transport or vanilla's actual send starts the reading delay.</summary>
        internal static bool Spoke(bool direct, double queuedSendTime) => direct || queuedSendTime > 0d;

        /// <summary>Only an accepted line can extend the walk deadline, never an idle wait for the private channel.</summary>
        internal static double IntroductionDeadline(double arrival, bool queued, double display) =>
            display > 0d ? Math.Max(arrival, display + 1d) : queued ? arrival + 1d : arrival;

        /// <summary>Withdraw only this question's unsent line if the speaker was interrupted.</summary>
        internal static void Withdraw(Character speaker, AIChatMessage message)
        {
            if (message != null && !Spoke(false, message.SendTime)) { speaker?.aiChatMessageQueue?.Remove(message); }
        }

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
            public bool Urgent, Field;
            public double DisplayAt;
            public bool Introducing;
            private AIChatMessage queued;
            private bool direct;
            public Func<bool> Valid;
            public Func<string, string> Text;
            public Action<byte> Answer;
            public Action Interrupted;
            public Action Fallback;
            private readonly double arriveBy = GameClock.Now + 18.0;
            public double ArriveBy => IntroductionDeadline(arriveBy, queued != null, DisplayAt);
            private readonly int version = Config.Version;

            public bool Current() => Subject() && (Ticket.Dispatched ? !Ticket.Expired(GameClock.Now) : GameClock.Now < ArriveBy);

            public bool Subject()
            {
                if ((Mine.Open != this && Mine.Waiting != this) || version != Config.Version || !Config.IsAuthority || !Config.Enabled ||
                    GameMain.GameSession?.IsRunning != true || GameMain.GameSession.RoundEnding ||
                    (!Urgent && Speech.Policy.InCrisis)) { return false; }
                var player = Ticket.Player;
                if (!Players.Able(player) || (!Field && (player.Submarine == null || !WorldState.IsAvailable(player))) ||
                    (Urgent && (Speaker == null || !Speech.Hears(Speaker, player))) ||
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

            /// <summary>A private teamwork line is immediate and never starts another walk. Priority decisions skip the approach.</summary>
            public void Deliver()
            {
                if (!Current() || Ticket.Dispatched || DisplayAt > 0) { return; }
                if (!NeedsIntroduction(Urgent, Speaker != null, CanShow(Ticket.Player), Speech.PrivateReportOn(Topic.Teamwork)))
                {
                    Display();
                    return;
                }
                Introducing = true;
                Introduce();
            }

            /// <summary>The private gap may clear before ArriveBy. Never repeat a line already in vanilla's queue.</summary>
            public void Introduce()
            {
                if (!Introducing || Ticket.Dispatched || !Current()) { return; }
                if (!Speech.PrivateReportOn(Topic.Teamwork)) { Finish(); return; }
                if (!direct && queued == null)
                {
                    if (!Speech.MayTell(Ticket.Player, Word.Other, GameClock.Now)) { return; }
                    Speech.TellQuestion(Speaker, Ticket.Player, Words(), "cwpask" + Key, Submitted);
                }
                if (!Spoke(direct, queued?.SendTime ?? 0d))
                {
                    if (queued != null && !Speaker.aiChatMessageQueue.Contains(queued)) { Finish(); }
                    return;
                }
                if (!Speech.QuestionRoute(Speaker, Ticket.Player, queued?.MessageType)) { Finish(); return; }
                Introducing = false;
                DisplayAt = GameClock.Now + 1.4;
            }

            private void Submitted(AIChatMessage message)
            {
                direct = message == null;
                queued = message;
            }

            /// <summary>Legacy peers start the clock on send. New clients and solo wait for the first HUD update.</summary>
            public void Display()
            {
                if (Mine.Open != this || Ticket.Dispatched || Introducing || !Current()) { return; }
                if (Speaker != null && !(DisplayAt > 0 ? Speech.QuestionRoute(Speaker, Ticket.Player, queued?.MessageType)
                    : Speech.Hears(Speaker, Ticket.Player)))
                {
                    Finish();
                    return;
                }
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
                if (Mine.Open == this) { Mine.Open = null; }
                else if (Mine.Waiting == this) { Mine.Waiting = null; }
                else { return; }
                Withdraw(Speaker, queued);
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

        /// <summary>Routine speakers may walk. A caregiver stays at the bedside. An urgent request can briefly wait behind a visible panel.</summary>
        internal static bool Ask(string key, Character speaker, Func<string, string> question, Func<bool> valid, Action<byte> decide,
            bool urgent = false, Character recipient = null, Action fallback = null, Action interrupted = null, bool field = false)
        {
            if (!Config.IsAuthority || !Config.Enabled || !FieldAllowed(field, urgent, recipient != null) ||
                (urgent ? !CanAskUrgent : Busy || Speech.Policy.InCrisis)) { return false; }
            var player = recipient ?? CargoSpace.PickPlayer(aboard: true);
            if (player == null) { return false; }
            // Never keep sending a runner to a player with a hidden HUD. Retry the panel quietly.
            bool retry = !urgent && Mine.Missed == player && CanShow(player);
            if (retry && GameClock.Now < Mine.RetryAfter) { return false; }
            var q = new Question
            {
                Key = key, Ticket = new Ticket(player), Client = Compat.ClientOf(player), Speaker = speaker ?? (urgent ? Speech.VoiceFor(player) : Conversation.SpeakerFor(player)),
                Field = field, Urgent = urgent, Text = question, Valid = valid, Answer = decide, Fallback = fallback, Interrupted = interrupted
            };
            if (Mine.Open is Question prior)
            {
                Mine.Waiting = q;
                if (!q.Current()) { Mine.Waiting = null; return false; }
                Journal.Note(Tag, $"優先請示 {q.Key} 等候 {prior.Key}");
                if (CanInterrupt(prior.Ticket.Dispatched, prior.Interrupted != null)) { prior.Finish(); }
                return true;
            }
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
            // A verified no or skip remains a refusal even if the responder just went down.
            // Only yes can authorize a write. It always needs a fresh subject and item check.
            q.Finish(current: HonorAnswer(choice, q.Subject()));
        }

        internal static bool HonorAnswer(byte choice, bool current) => choice == 1 ? current : choice is 2 or 3;

        private static void Tick()
        {
            var state = Mine;
            double now = GameClock.Now;
            if (!Busy || !Cadence.Due(ref state.Next, now, 0.5)) { return; }
            if (state.Waiting is Question queued)
            {
                if (!queued.Current()) { queued.Finish(); }
                else if (state.Open == null)
                {
                    state.Waiting = null;
                    state.Open = queued;
                    queued.Deliver();
                    return;
                }
            }
            var q = state.Open;
            if (q == null) { return; }
            if (!q.Subject()) { q.Finish(); }
            else if (q.Ticket.Dispatched)
            {
                if (q.Ticket.Expired(now)) { q.Finish(current: true, unavailable: !q.Ticket.Visible); }
            }
            else if (now >= q.ArriveBy) { q.Finish(); }
            else if (q.Introducing) { q.Introduce(); }
            else if (q.DisplayAt > 0 && now >= q.DisplayAt) { q.Display(); }
        }
    }
}
