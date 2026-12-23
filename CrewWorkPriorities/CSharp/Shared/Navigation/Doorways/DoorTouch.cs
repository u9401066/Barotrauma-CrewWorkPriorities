// 2.22.8 K2 (SPEC-2.22.8 §3.4, D-8.5, D-8.6, APPROX A-8.4). Who really moved a door. The existing Item.TryInteract prefix
// records real presses (a key hit or a forced press: vanilla calls TryInteract every frame for a player's focused item, the
// keys are checked inside); the existing Door.SetState prefix/postfix pair sees a change and classifies its source, in order:
// a DoorGate write in progress (CWP's own: Bot); the door itself pressed within DoorTouchTrace (ToggleState from Pick or
// Select: that user); the freshest signal on the door's "toggle"/"set_state" inputs (its sender, else its source item pressed,
// else the inputs upstream through wires, depth 6 and 32 items, a reused array, no allocation: a pressed item gives its user,
// a motion sensor, oscillator or water detector with no press gives Automation); the door's last user if it pressed something
// just now; else Unknown (the safe side: a player's 45 s). The reopen rule and the player-touch rule read Last.
// Ref R53: Door.cs lastUser :67, ToggleState :368-394 (lastUser = user), ReceiveSignal :856-884 ("toggle" sets lastUser =
// signal.sender, "set_state" doesn't) @ v1.15.40.0. Ref R108: Connection.cs LastReceivedSignal :67 (set before the
// components' ReceiveSignal, SendSignalIntoConnection :372-374), Recipients :77, IsOutput :54; Signal.cs sender :7, source
// :8, CreationTime :11 (Timing.TotalTimeUnpaused) @ v1.15.40.0 (API use). Ref R109: Item.TryInteract (key hits checked
// per component) and Character.Update's focused-item call (ds 46326, ds 6870); Controller.cs Update :343-353 (a toggle sends
// its state every frame, no sender), Use :614-626 and Pick :726-744 (sender = the user) @ v1.15.40.0 (idea only).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): the last state change of each door and its real source.</summary>
    internal static partial class DoorTouch
    {
        /// <summary>Presses kept (a ring: a press older than <see cref="Hysteresis.DoorTouchTrace"/> is never read).</summary>
        private const int Ring = 32;
        /// <summary>APPROX A-8.4: the upstream walk's depth cap.</summary>
        private const int MaxDepth = 6;
        /// <summary>APPROX A-8.4: the upstream walk's item cap.</summary>
        private const int MaxItems = 32;
        /// <summary>A traced set_state change is a detail line at most this often per door (s).</summary>
        private const double NoteEvery = 10.0;

        /// <summary>One door's last change.</summary>
        private sealed class Mark
        {
            /// <summary>Who moved it.</summary>
            public DoorSource Source;
            /// <summary>The character found (null: none).</summary>
            public Character Who;
            /// <summary>Game seconds.</summary>
            public double At = double.NaN;
            /// <summary>It opened (false: it shut).</summary>
            public bool Opened;
            /// <summary>A crew bot opened it while a flood or fire incident ran (Doorways.Patrol's "the crew opened and left").</summary>
            public bool InIncident;
            /// <summary>When its traced line was last said.</summary>
            public double NotedAt = double.NegativeInfinity;
        }

        /// <summary>The ring's items.</summary>
        private static Item[] pressItem => Mine.pressItem;
        /// <summary>The ring's users.</summary>
        private static Character[] pressUser => Mine.pressUser;
        /// <summary>The ring's times.</summary>
        private static double[] pressAt => Mine.pressAt;
        /// <summary>The ring's next slot.</summary>
        private static ref int pressNext => ref Mine.pressNext;
        /// <summary>Each door's last change.</summary>
        private static Dictionary<Door, Mark> marks => Mine.marks;
        /// <summary>The walk's queue and visited list.</summary>
        private static Item[] walkItem => Mine.walkItem;
        /// <summary>The walk's depths.</summary>
        private static int[] walkDepth => Mine.walkDepth;
        /// <summary>DoorGate's write in progress: its bot (null: a remote write).</summary>
        private static ref Character gateBot => ref Mine.gateBot;
        /// <summary>DoorGate's write in progress: its writer.</summary>
        private static ref DoorWriter gateWriter => ref Mine.gateWriter;
        /// <summary>DoorGate's writes in progress (a press may set off another through the wires).</summary>
        private static ref int gateDepth => ref Mine.gateDepth;

        /// <summary>Changes this round through a signal on the door's inputs, by a player (the round line's set_state part).</summary>
        internal static int SignalPlayer { get => Mine.SignalPlayer; private set => Mine.SignalPlayer = value; }
        /// <summary>The same, by a crew bot.</summary>
        internal static int SignalBot { get => Mine.SignalBot; private set => Mine.SignalBot = value; }
        /// <summary>The same, by an automation.</summary>
        internal static int SignalAuto { get => Mine.SignalAuto; private set => Mine.SignalAuto = value; }
        /// <summary>The same, source unknown.</summary>
        internal static int SignalUnknown { get => Mine.SignalUnknown; private set => Mine.SignalUnknown = value; }
        /// <summary>Changes this round with no cause found (no gate write, press, signal or last user): self-check 門 (d).</summary>
        internal static int Unexplained { get => Mine.Unexplained; private set => Mine.Unexplained = value; }
        /// <summary>The last unexplained door (its entity id; 0: none), for the self-check's sample.</summary>
        internal static int UnexplainedDoor { get => Mine.UnexplainedDoor; private set => Mine.UnexplainedDoor = value; }
        /// <summary>Job writes that moved a door a player had moved within DoorRules.TouchSeconds: self-check 門 (b), 0 expected.</summary>
        internal static int TouchViolations { get => Mine.TouchViolations; private set => Mine.TouchViolations = value; }

        /// <summary>Round start: no presses, no marks, no counts.</summary>
        internal static void Reset()
        {
            for (int i = 0; i < Ring; i++)
            {
                pressItem[i] = null;
                pressUser[i] = null;
            }
            for (int i = 0; i < MaxItems; i++) { walkItem[i] = null; }
            pressNext = 0;
            marks.Clear();
            gateBot = null;
            gateDepth = 0;
            SignalPlayer = SignalBot = SignalAuto = SignalUnknown = 0;
            Unexplained = UnexplainedDoor = TouchViolations = 0;
        }

        /// <summary>The last change of <paramref name="door"/>: its source and when (NaN: none seen this round). True: one was seen.</summary>
        internal static bool Last(Door door, out DoorSource source, out double at)
        {
            if (door != null && marks.TryGetValue(door, out var m))
            {
                source = m.Source;
                at = m.At;
                return true;
            }
            source = DoorSource.Unknown;
            at = double.NaN;
            return false;
        }

        /// <summary>The character behind the last change of <paramref name="door"/> (null: none known).</summary>
        internal static Character LastUser(Door door) => door != null && marks.TryGetValue(door, out var m) ? m.Who : null;

        /// <summary>
        /// The door's last change was a crew bot opening it during a flood or fire incident (Doorways.Patrol closes it again once
        /// the incident is over, SPEC-2.22.5 §1.2); <paramref name="at"/> when.
        /// </summary>
        internal static bool OpenedByCrewInIncident(Door door, out double at)
        {
            at = double.NaN;
            if (door == null || !marks.TryGetValue(door, out var m) || !m.Opened || !m.InIncident || m.Source != DoorSource.Bot) { return false; }
            at = m.At;
            return true;
        }

        /// <summary>
        /// The reopen rule by the real source (2.22.3 §3.9, D-8.6, DoorRules.Hold): true while the door's last move is to be left
        /// alone at <paramref name="now"/>. No change seen: false.
        /// </summary>
        internal static bool Holds(Door door, double now) => Last(door, out var source, out double at) && DoorRules.Hold(source, at, now);

        /// <summary>
        /// A press or interact on <paramref name="item"/> (a door or a button) by <paramref name="user"/> (the TryInteract prefix: a
        /// key hit or a forced press). The same user's press of the same item only refreshes its time (a bot at a panel presses
        /// every frame), so the ring isn't flooded. No allocation.
        /// </summary>
        internal static void Pressed(Item item, Character user, double now)
        {
            if (item == null || user == null) { return; }
            for (int i = 0; i < Ring; i++)
            {
                if (pressItem[i] != item || pressUser[i] != user) { continue; }
                pressAt[i] = now;
                return;
            }
            pressItem[pressNext] = item;
            pressUser[pressNext] = user;
            pressAt[pressNext] = now;
            pressNext = (pressNext + 1) % Ring;
        }

        /// <summary>DoorGate starts a write (its bot, null for a remote write; its writer): a change seen now is CWP's own.</summary>
        internal static void GateBegin(Character bot, DoorWriter writer)
        {
            gateDepth++;
            gateBot = bot;
            gateWriter = writer;
        }

        /// <summary>DoorGate's write is over.</summary>
        internal static void GateEnd()
        {
            if (gateDepth > 0) { gateDepth--; }
            if (gateDepth == 0) { gateBot = null; }
        }

        /// <summary>
        /// The SetState postfix saw <paramref name="door"/> (a home door) change to <paramref name="open"/>: the source is
        /// classified and kept (hot path: no allocation, no LINQ, no lambda; called only on a change).
        /// </summary>
        internal static void Saw(Door door, bool open, double now)
        {
            if (door?.Item == null) { return; }
            if (!marks.TryGetValue(door, out var m))
            {
                m = new Mark();
                marks[door] = m;
            }
            Character who = null;
            DoorSource source;
            bool viaSignal = false;
            if (gateDepth > 0)
            {
                source = DoorSource.Bot;
                who = gateBot;
                // Self-check 門 (b): a Job write moved a door a player moved within TouchSeconds (the gate should have refused it).
                if (gateWriter == DoorWriter.Job && DoorRules.PlayerLike(m.Source) && now - m.At < DoorRules.TouchSeconds) { TouchViolations++; }
            }
            else if (PressedNow(door.Item, now, out who)) { source = Of(who); }
            else if (FromSignal(door, now, out who, out source)) { viaSignal = true; }
            else if (door.lastUser is Character last && PressedBy(last, now))
            {
                who = last;
                source = Of(last);
            }
            else
            {
                source = DoorSource.Unknown;
                Unexplained++;
                UnexplainedDoor = door.Item.ID;
            }
            m.Source = source;
            m.Who = who;
            m.At = now;
            m.Opened = open;
            // 2.22.8 review (fire-doors-2): only a traversal opening counts as "opened during an incident". A Battle write (BattleDoors
            // reopening after a fight) or a Job write whose winning intent is Restore or Battle (Recovery's reopening) puts the
            // door back to its normal state, so the patrol must not shut it again afterwards.
            m.InIncident = open && source == DoorSource.Bot && IncidentOpen && !(gateDepth > 0 && Deliberate(door));
            if (!viaSignal) { return; }
            switch (source)
            {
                case DoorSource.Player: SignalPlayer++; break;
                case DoorSource.Bot: SignalBot++; break;
                case DoorSource.Automation: SignalAuto++; break;
                default: SignalUnknown++; break;
            }
            if (now - m.NotedAt < NoteEvery || !DoorIntents.Watched(door)) { return; }
            m.NotedAt = now;
            double hold = source is DoorSource.Bot or DoorSource.Automation ? DoorRules.BotHold : DoorRules.PlayerHold;
            Log.Detail(LogArea.Damage, $"[CWP 門] {Doorways.Label(door)} 被 set_state {(open ? "打開" : "關上")}：來源 {Words(source)}{(who != null ? " " + who.Name : "")} → {hold:0} 秒後可再動", Color.Gray);
        }

        /// <summary>The gate's current write is a deliberate reopening (Battle, or a Job write for a Restore or Battle winner).</summary>
        private static bool Deliberate(Door door)
        {
            if (gateWriter == DoorWriter.Battle) { return true; }
            if (gateWriter != DoorWriter.Job) { return false; }
            var why = DoorIntents.Winner(door).Why;
            return why == DoorWhy.Restore || why == DoorWhy.Battle;
        }

        /// <summary>A fire or breach incident is open now (IncidentBook: Detected, Unstaffed, Assigned or Working; no allocation).</summary>
        internal static bool IncidentOpen => IncidentBook.Open(IncidentKind.Fire) || IncidentBook.Open(IncidentKind.Breach);

        /// <summary>A source in words for the lines.</summary>
        internal static string Words(DoorSource source) => source switch
        {
            DoorSource.Player => "玩家",
            DoorSource.Bot => "船員",
            DoorSource.Automation => "自動（感應器、計時）",
            _ => "不明",
        };

        /// <summary>A character's source: a bot (CWP's or vanilla's) or a player.</summary>
        private static DoorSource Of(Character c) => c == null ? DoorSource.Unknown : c.IsBot ? DoorSource.Bot : DoorSource.Player;

        /// <summary><paramref name="item"/> was pressed within the trace window; <paramref name="who"/> by whom (the latest).</summary>
        private static bool PressedNow(Item item, double now, out Character who)
        {
            who = null;
            double best = double.NegativeInfinity;
            for (int i = 0; i < Ring; i++)
            {
                if (pressItem[i] != item || now - pressAt[i] > Hysteresis.DoorTouchTrace || pressAt[i] <= best) { continue; }
                best = pressAt[i];
                who = pressUser[i];
            }
            return who != null;
        }

        /// <summary><paramref name="user"/> pressed anything within the trace window.</summary>
        private static bool PressedBy(Character user, double now)
        {
            for (int i = 0; i < Ring; i++)
            {
                if (pressUser[i] == user && now - pressAt[i] <= Hysteresis.DoorTouchTrace) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The freshest signal on the door's "toggle"/"set_state" inputs within the trace window caused the change: its sender,
        /// else its source item's press, else the walk upstream (from the source item, or from the door when the signal names
        /// none). False: no fresh signal (the change came another way).
        /// </summary>
        private static bool FromSignal(Door door, double now, out Character who, out DoorSource source)
        {
            who = null;
            source = DoorSource.Unknown;
            var connections = door.Item.Connections;
            if (connections == null) { return false; }
            double unpaused = GameClock.Now, freshest = double.NegativeInfinity;
            Signal signal = default;
            bool found = false;
            foreach (var c in connections)
            {
                if (c == null || c.IsOutput || (c.Name != "toggle" && c.Name != "set_state")) { continue; }
                var s = c.LastReceivedSignal;
                double age = unpaused - s.CreationTime;
                if (s.value == null || age < 0.0 || age > Hysteresis.DoorTouchTrace || s.CreationTime <= freshest) { continue; }
                freshest = s.CreationTime;
                signal = s;
                found = true;
            }
            if (!found) { return false; }
            if (signal.sender != null)
            {
                who = signal.sender;
                source = Of(who);
                return true;
            }
            source = Walk(signal.source ?? door.Item, now, out who);
            return true;
        }

        /// <summary>
        /// Breadth-first through the inputs upstream of <paramref name="start"/> (APPROX A-8.4: depth ≤ 6, ≤ 32 items, the
        /// reused array as queue and visited list): a pressed item gives its user; else an automation item found gives
        /// Automation; else Unknown.
        /// </summary>
        private static DoorSource Walk(Item start, double now, out Character who)
        {
            who = null;
            int n = 0;
            walkItem[n] = start;
            walkDepth[n++] = 0;
            bool automation = false;
            for (int i = 0; i < n; i++)
            {
                var item = walkItem[i];
                if (PressedNow(item, now, out who)) { return Clear(n, Of(who)); }
                automation |= Automation(item);
                if (walkDepth[i] >= MaxDepth) { continue; }
                var connections = item.Connections;
                if (connections == null) { continue; }
                foreach (var c in connections)
                {
                    if (c == null || c.IsOutput || c.IsPower) { continue; }
                    foreach (var r in c.Recipients)
                    {
                        var up = r?.Item;
                        if (up == null || up.Removed || n >= MaxItems || Seen(up, n)) { continue; }
                        walkItem[n] = up;
                        walkDepth[n++] = walkDepth[i] + 1;
                    }
                }
            }
            who = null;
            return Clear(n, automation ? DoorSource.Automation : DoorSource.Unknown);
        }

        /// <summary>Forgets the walk's items (no reference kept past the walk); returns <paramref name="result"/>.</summary>
        private static DoorSource Clear(int n, DoorSource result)
        {
            for (int i = 0; i < n; i++) { walkItem[i] = null; }
            return result;
        }

        /// <summary>The item is already in the walk.</summary>
        private static bool Seen(Item item, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (walkItem[i] == item) { return true; }
            }
            return false;
        }

        /// <summary>An item that changes signals with nobody pressing it: a motion sensor, an oscillator, a water detector.</summary>
        private static bool Automation(Item item) =>
            item.GetComponent<MotionSensor>() != null || item.GetComponent<OscillatorComponent>() != null || item.GetComponent<WaterDetector>() != null;
    }
}
