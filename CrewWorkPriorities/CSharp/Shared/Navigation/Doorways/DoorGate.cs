// 2.22.8 K2 (SPEC-2.22.8 §3.3, §3.4, D-8.7, D-8.28). The one door writer: every CWP press of a door or its button and every
// TrySetState outside Dev/ goes through here (lint A4: TrySetState only in DoorGate*.cs and Dev/; CWP120). With <BoardFixes
// doorboard> on (DoorIntents.BoardDecides) a Job write (a DoorJob lease's executor) is refused when it disagrees with the
// door's winning intent, when a player moved the door within DoorRules.TouchSeconds, or against a player's last move within
// DoorRules.PlayerHold unless the winner is Life; a Battle write (BattleDoors' remote close or open) passes only while its own
// intent is the winner. Reflex (someone caught in a hatch), Traversal (a bot passing) and Legacy writes always pass. Every
// passing write is recorded per door for the I7 monitor (Board/Domains/DeviceWrites) and tells DoorTouch it is CWP's own.
// The press itself (the 2.20.7 PressGap: not right after someone else pressed the same door) moved here from Doorways.Press.
// Ref R101: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb), Barotrauma/BarotraumaShared/SharedSource/Items/Components/Door.cs
// TrySetState :886 (the direct write the gate wraps) - API use.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (§3.3): who writes a door, which decides whether the gate lets it through and whether I7 counts it.</summary>
    internal enum DoorWriter
    {
        /// <summary>A DoorJob lease's executor (refused against the winner or a player's touch, K2).</summary>
        Job,
        /// <summary>Someone caught in a hatch (Doorways.Closing): always passes, it saves a life now.</summary>
        Reflex,
        /// <summary>A bot passing through (Escort's leave-sub, Travel, closing behind, courtesy): passes, not an I7 writer.</summary>
        Traversal,
        /// <summary>BattleDoors' remote close and open.</summary>
        Battle,
        /// <summary>A 2.22.7 path behind a switch that is off (DoorControl's ClaimBook jobs, BuddyAid's own objective).</summary>
        Legacy,
    }

    /// <summary>2.22.8 (K2): the only CWP code that changes a door.</summary>
    internal static partial class DoorGate
    {
        /// <summary>Two different bots' presses of one door at least this far apart (s): most buttons toggle (2.20.7).</summary>
        private const double PressGap = 1.5;
        /// <summary>The door.player line at most this often per door (s, SPEC §9: once per door per 10 min).</summary>
        private const double PlayerLineEvery = 600.0;
        /// <summary>A refusal's detail line at most this often per door (s).</summary>
        private const double RefuseNoteEvery = 10.0;

        /// <summary>The last press of each door (or button) and by whom.</summary>
        private static Dictionary<Item, (Character Who, double At)> lastPress => Mine.lastPress;
        /// <summary>When each door's door.player line was said.</summary>
        private static Dictionary<int, double> playerSaid => Mine.playerSaid;
        /// <summary>When each door's refusal was last a line.</summary>
        private static Dictionary<int, double> refuseNoted => Mine.refuseNoted;
        /// <summary>Each door's last write by a deciding writer (Job, Battle, Legacy): who, for whom, when (self-check 門 (a)).</summary>
        private static Dictionary<int, (DoorWriter Writer, Character Bot, double At)> lastWrite => Mine.lastWrite;
        /// <summary>Two deciding writers on one door within this many seconds fail self-check 門 (a) (SPEC §10.3).</summary>
        private const double TwoWritersWindow = 10.0;

        /// <summary>A CWP press is under way (Doorways' button rules: no second-guessing which door is meant).</summary>
        internal static bool Pressing { get => Mine.Pressing; private set => Mine.Pressing = value; }
        /// <summary>Job writes refused this round because a player moved the door (the round line's p).</summary>
        internal static int RefusedPlayer { get => Mine.RefusedPlayer; private set => Mine.RefusedPlayer = value; }
        /// <summary>Job and Battle writes refused this round because they disagree with the winner (the round line's q).</summary>
        internal static int RefusedWinner { get => Mine.RefusedWinner; private set => Mine.RefusedWinner = value; }
        /// <summary>
        /// Self-check 門 (a): a door written by two different deciding writers (writer or bot) within 10 s this round. Traversal
        /// presses are not writers (§3.3); a Reflex write (someone caught in a hatch) always passes and is left out too.
        /// </summary>
        internal static int TwoWriters { get => Mine.TwoWriters; private set => Mine.TwoWriters = value; }
        /// <summary>The last such clash in words (null: none).</summary>
        internal static string TwoWritersSample { get => Mine.TwoWritersSample; private set => Mine.TwoWritersSample = value; }

        /// <summary>Round start: no presses, no lines, no counts.</summary>
        internal static void Reset()
        {
            lastPress.Clear();
            playerSaid.Clear();
            refuseNoted.Clear();
            lastWrite.Clear();
            Pressing = false;
            RefusedPlayer = RefusedWinner = TwoWriters = 0;
            TwoWritersSample = null;
        }

        /// <summary>
        /// Presses <paramref name="button"/> (a door or a button that works one) for <paramref name="bot"/> as
        /// <paramref name="writer"/>; true when the press happened.
        /// </summary>
        internal static bool Press(Item button, Character bot, DoorWriter writer) => Press(button, bot, writer, out _);

        /// <summary>
        /// <see cref="Press(Item, Character, DoorWriter)"/> with the refusal's reason (<paramref name="refused"/>: null when the
        /// gate let it through; the press may still not happen: someone else just pressed it, or vanilla's own rules).
        /// </summary>
        internal static bool Press(Item button, Character bot, DoorWriter writer, out string refused)
        {
            refused = null;
            if (button == null || bot == null) { return false; }
            var door = Doorways.DoorFor(button);
            double now = GameClock.Now;
            if (door != null && writer == DoorWriter.Job)
            {
                refused = Refusal(door, bot, now);
                if (refused != null) { return false; }
            }
            var key = door?.Item ?? button;
            if (lastPress.TryGetValue(key, out var last) && last.Who != bot && now - last.At < PressGap) { return false; }
            if (lastPress.Count > 64) { lastPress.Clear(); }
            lastPress[key] = (bot, now);
            bool pressed;
            Pressing = true;
            DoorTouch.GateBegin(bot, writer);
            try { pressed = button.TryInteract(bot, ignoreRequiredItems: false, forceSelectKey: true, forceUseKey: false); }
            finally
            {
                Pressing = false;
                DoorTouch.GateEnd();
            }
            if (!pressed) { return false; }
            if (door?.Item != null) { Recorded(door, writer, bot, now); }
            return true;
        }

        /// <summary>
        /// Sets <paramref name="door"/> open or shut directly (no walker) as <paramref name="writer"/>, for <paramref name="why"/>.
        /// A write <see cref="Allows"/> refuses is dropped (counted).
        /// </summary>
        internal static void Set(Door door, bool open, DoorWriter writer, string why)
        {
            if (door?.Item == null) { return; }
            if (!Allows(door, open, writer))
            {
                RefusedWinner++;
                Note(door, $"{why}：和這扇門的決定不符（{DoorIntents.WinnerWords(door)}）", GameClock.Now);
                return;
            }
            DoorTouch.GateBegin(null, writer);
            try { door.TrySetState(open, false, true); }
            finally { DoorTouch.GateEnd(); }
            Recorded(door, writer, null, GameClock.Now);
        }

        /// <summary>
        /// A passing write: recorded for I7 (DeviceWrites; a traversal press does not count) and, for a deciding writer, against
        /// the door's last one for self-check 門 (a).
        /// </summary>
        private static void Recorded(Door door, DoorWriter writer, Character bot, double now)
        {
            DeviceWrites.Record(door.Item, ShipWrites.Doors, Words(writer), bot, writer != DoorWriter.Traversal, now);
            if (writer == DoorWriter.Traversal || writer == DoorWriter.Reflex) { return; }
            int id = door.Item.ID;
            if (lastWrite.TryGetValue(id, out var last) && now - last.At < TwoWritersWindow && (last.Writer != writer || last.Bot != bot))
            {
                TwoWriters++;
                TwoWritersSample = $"{Doorways.Label(door)}：{Words(last.Writer)}（{last.Bot?.Name ?? "遠端"}）{now - last.At:0} 秒後 {Words(writer)}（{bot?.Name ?? "遠端"}）";
            }
            if (lastWrite.Count > 256) { lastWrite.Clear(); }
            lastWrite[id] = (writer, bot, now);
        }

        /// <summary>
        /// A direct write (<see cref="Set"/>) of <paramref name="door"/> to <paramref name="open"/> by <paramref name="writer"/> passes
        /// now: always, except with doorboard on a Battle (or Job) write while its door's winning intent is not a battle intent
        /// that wants the same (D-8.7: BattleDoors publishes its intent first, then writes).
        /// </summary>
        internal static bool Allows(Door door, bool open, DoorWriter writer)
        {
            if (door?.Item == null || !DoorIntents.BoardDecides || (writer != DoorWriter.Battle && writer != DoorWriter.Job)) { return true; }
            var winner = DoorIntents.Winner(door);
            var want = open ? DoorWant.Open : DoorWant.Close;
            return winner.Want == want && (writer != DoorWriter.Battle || winner.Why == DoorWhy.Battle);
        }

        /// <summary>
        /// Why a Job press on <paramref name="door"/> by <paramref name="bot"/> is refused now (null: it passes). Only with doorboard
        /// on: the press must move the door the way its winner wants, and no player moved it within TouchSeconds, nor within
        /// PlayerHold unless the winner is Life (D-8.28). A refusal is counted, noted, said (door.player) and handed to DoorIntents.
        /// </summary>
        private static string Refusal(Door door, Character bot, double now)
        {
            if (!DoorIntents.BoardDecides) { return null; }
            var winner = DoorIntents.Winner(door);
            var want = door.IsOpen ? DoorWant.Close : DoorWant.Open;
            string why = null;
            bool player = false, said = false;
            if (winner.Want != want)
            {
                why = winner.IsEmpty ? "沒有人要動這扇門了" : $"和決定不符（{DoorIntents.WinnerWords(door)}）";
            }
            // Recheck 2 (r2b-1): an unknown source is the safe side, treated as a player's move (DoorRules.PlayerLike).
            else if (DoorTouch.Last(door, out var source, out double at) && DoorRules.PlayerLike(source))
            {
                double ago = now - at;
                var who = DoorTouch.LastUser(door);
                string by = source == DoorSource.Player ? $"玩家 {who?.Name ?? "?"}" : "不明來源（當作玩家）";
                if (ago < DoorRules.TouchSeconds) { why = $"{by} {ago:0} 秒前{(door.IsOpen ? "開" : "關")}的（未滿 {DoorRules.TouchSeconds:0} 秒）"; }
                else if (ago < DoorRules.PlayerHold && winner.Layer != Layer.Life) { why = $"{by} {ago:0} 秒前{(door.IsOpen ? "開" : "關")}的（未滿 {DoorRules.PlayerHold:0} 秒，不是人命）"; }
                player = why != null;
                // door.player says "you just opened it": only when a player is known to have moved it.
                said = source == DoorSource.Player;
            }
            if (why == null) { return null; }
            if (player) { RefusedPlayer++; }
            else { RefusedWinner++; }
            Note(door, why, now);
            if (player && said) { SayPlayer(door, bot, now); }
            return why;
        }

        /// <summary>The refusal's detail line ("[CWP 門] 門 D12 拒絕寫入：…"), at most every <see cref="RefuseNoteEvery"/> s per door.</summary>
        private static void Note(Door door, string why, double now)
        {
            int id = door.Item.ID;
            if (refuseNoted.TryGetValue(id, out double at) && now - at < RefuseNoteEvery) { return; }
            if (refuseNoted.Count > 256) { refuseNoted.Clear(); }
            refuseNoted[id] = now;
            Log.Detail(LogArea.Damage, $"[CWP 門] {Doorways.Label(door)} 拒絕寫入：{why}", Color.Orange);
        }

        /// <summary>door.player (chatter, once per door per 10 min): the bot leaves the door the player just opened.</summary>
        private static void SayPlayer(Door door, Character bot, double now)
        {
            if (bot == null || !door.IsOpen) { return; }
            int id = door.Item.ID;
            if (playerSaid.TryGetValue(id, out double at) && now - at < PlayerLineEvery) { return; }
            playerSaid[id] = now;
            string line = Lines.Get("door.player", "[door]是你剛開的，我先不關，要關再跟我說。", ("door", Doorways.Spoken(door)));
            Speech.Say(bot, Talk.Chatter, Topic.Doors, line, "cwpdoorplayer", $"door:{id}", default, 60f);
        }

        /// <summary>A writer in a word for the I7 line.</summary>
        private static string Words(DoorWriter writer) => writer switch
        {
            DoorWriter.Job => "門的工作",
            DoorWriter.Reflex => "脫身",
            DoorWriter.Traversal => "通過",
            DoorWriter.Battle => "戰鬥門",
            _ => "舊路",
        };
    }
}
