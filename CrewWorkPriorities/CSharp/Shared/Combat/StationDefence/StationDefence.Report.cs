// 2.23.0 K2 (SPEC-2.23.0 §2): what the defence says (once each, with the cause and what the player can do) and counts for the
// round report and [CWP RESULT] (App/Outcomes/Outcomes.StationDefence.cs prints them).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence: its lines, its household row and its counts.</summary>
    internal static partial class StationDefence
    {
        /// <summary>The household row's order (first in the list: the other rows start at 10).</summary>
        private const int HouseOrder = 5;

        /// <summary>When this alarm began, and when intruders were first known in it (NaN: not yet).</summary>
        private static ref double alarmSince => ref Mine.alarmSince;
        private static ref double defendingSince => ref Mine.defendingSince;
        /// <summary>A fighter with a weapon has been seen in this alarm.</summary>
        private static ref bool armedSeen => ref Mine.armedSeen;
        /// <summary>This alarm saw an intruder (its end is said).</summary>
        private static ref bool foughtInside => ref Mine.foughtInside;
        /// <summary>The station's people and the crew in it seen alive during this alarm.</summary>
        private static HashSet<Character> dwellersSeen => Mine.dwellersSeen;
        private static HashSet<Character> crewSeen => Mine.crewSeen;
        /// <summary>Scratch: those of a set who died.</summary>
        private static readonly List<Character> gone = new List<Character>();

        /// <summary>Alarms this round.</summary>
        internal static int Alerts { get => Mine.Alerts; private set => Mine.Alerts = value; }
        /// <summary>The longest wait of this round from the first known intruder to an armed fighter (s; negative: none measured).</summary>
        internal static double AlertToArmed { get => Mine.AlertToArmed; private set => Mine.AlertToArmed = value; }
        /// <summary>The station's people who died during an alarm.</summary>
        internal static int DwellersLost { get => Mine.DwellersLost; private set => Mine.DwellersLost = value; }
        /// <summary>Crew members who died in the station during an alarm.</summary>
        internal static int CrewLost { get => Mine.CrewLost; private set => Mine.CrewLost = value; }
        /// <summary>Withdrawals this round.</summary>
        private static ref int withdrawals => ref Mine.withdrawals;

        /// <summary>Seconds this alarm has been on (0: none).</summary>
        internal static double AlarmFor(double now) => double.IsNaN(alarmSince) ? 0.0 : now - alarmSince;

        /// <summary>The alarm is over: its own memory goes.</summary>
        private static void EndAlarm()
        {
            alarmSince = defendingSince = double.NaN;
            armedSeen = foughtInside = false;
            dwellersSeen.Clear();
            crewSeen.Clear();
            ForgetForce();
        }

        /// <summary>The state changed: the counts and one radio line per change that matters to a player.</summary>
        private static void Changed(StationDefenceState old, StationDefenceState now, double at)
        {
            if (old == StationDefenceState.Quiet)
            {
                Alerts++;
                alarmSince = at;
            }
            if (now == StationDefenceState.Clear) { IgnoreOutside(at); }
            switch (now)
            {
                case StationDefenceState.Alert when old == StationDefenceState.Quiet:
                    Say(Talk.Alert, Lines.Get("defence.alert", "有敵人往哨站過來！哨站的雜事先停，大家準備。"), "cwpdefencealert");
                    break;
                case StationDefenceState.Defend:
                    if (double.IsNaN(defendingSince)) { defendingSince = at; }
                    foughtInside = true;
                    Say(Talk.Alert, Lines.Get("defence.defend", "哨站裡有敵人：[who]！能打的集合過去，其他人放下手上的事、離遠一點。", ("who", Names())), "cwpdefence");
                    break;
                case StationDefenceState.Quiet:
                    if (foughtInside && old == StationDefenceState.Clear) { Say(Talk.Report, Lines.Get("defence.clear", "哨站守住了，可以回去做原本的事。"), "cwpdefenceclear"); }
                    EndAlarm();
                    raisedBy.Clear();
                    break;
            }
        }

        /// <summary>The withdrawal, said once with the cause and what only the player can decide.</summary>
        private static void SayWithdraw()
        {
            withdrawals++;
            Journal.Note(Tag, $"打不過：敵人約 {units:0.#} 人份，能打的 {fighters.Count} 人（帶著武器 {armedFighters}）→ 全部撤回船上，傷患一起帶走；船不會自己離港", always: true);
            Say(Talk.Alert, Lines.Get("defence.withdraw", "哨站守不住了：敵人比我們能打的多（能打的 [n] 人）！全部撤回船上，傷患一起帶走。要不要離港請你決定。", ("n", fighters.Count.ToString(CultureInfo.InvariantCulture))),
                "cwpdefencewithdraw");
        }

        /// <summary>One line over the radio, by the station's manager (2.26.2), else by someone in the station first.</summary>
        private static void Say(Talk kind, string text, string id)
        {
            var speaker = AtHome ? Speech.ForStation(HomeScope.InStation, HomeScope.Available)
                : Speech.Anyone(eligible: c => HomeScope.InStation(c) && HomeScope.Available(c) && Speech.OnRadio(c));
            if (speaker != null) { Speech.Say(speaker, kind, Topic.Contact, text, id, 60f, crew: true); }
        }

        /// <summary>Once a second during an alarm: the first armed fighter, and who died.</summary>
        private static void StepReport(double now)
        {
            if (State == StationDefenceState.Quiet) { return; }
            if (!armedSeen && armedFighters > 0 && !double.IsNaN(defendingSince))
            {
                armedSeen = true;
                AlertToArmed = Math.Max(AlertToArmed, now - defendingSince);
            }
            DwellersLost += Died(dwellersSeen);
            CrewLost += Died(crewSeen);
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman) { continue; }
                if (HomeScope.IsDweller(c)) { dwellersSeen.Add(c); }
                else if (Sides.IsCrew(c))
                {
                    if (HomeScope.InStation(c)) { crewSeen.Add(c); }
                    else { crewSeen.Remove(c); }
                }
            }
        }

        /// <summary>How many of the set died since the last look (they leave it).</summary>
        private static int Died(HashSet<Character> seen)
        {
            gone.Clear();
            foreach (var c in seen) { if (c.IsDead) { gone.Add(c); } }
            foreach (var c in gone) { seen.Remove(c); }
            return gone.Count;
        }

        /// <summary>The household row while the alarm is on: what it is, and that the crew is on it (withdrawing: the player decides).</summary>
        private static HouseRow? HouseLine()
        {
            if (State == StationDefenceState.Quiet) { return null; }
            if (Withdrawing) { return new HouseRow($"哨站守不住：敵人約 {units:0.#} 人份，能打的 {fighters.Count} 人；全部撤回船上，要不要離港由你決定", HouseBy.Player, HouseWeight.Alarm); }
            string what = State switch
            {
                StationDefenceState.Alert => "外面有敵人正要進來，雜事先停（發電機和氧氣照換）",
                StationDefenceState.Defend => $"哨站裡有 {Names()}，能打的 {fighters.Count} 人",
                _ => "敵人沒了，先救傷患、滅火、補洞，雜事最多再等 2 分鐘",
            };
            return new HouseRow($"哨站警報：{what}", HouseBy.Crew, HouseWeight.Alarm);
        }

        /// <summary>The round line ("" when no alarm rang): "警報 n 次（撤回 w 次）、第一個敵人到有人拿槍 x 秒、居民死 d、船員在哨站死 c".</summary>
        internal static string RoundLine() => Alerts == 0 ? "" :
            $"守站：警報 {Alerts} 次{(withdrawals > 0 ? $"（守不住撤回 {withdrawals} 次）" : "")}、從知道有敵人到有武裝的人 {(AlertToArmed < 0 ? "—" : $"{AlertToArmed:0} 秒")}、居民死亡 {DwellersLost}、船員在哨站死亡 {CrewLost}";
    }
}
