// 2.23.0 K1 (SPEC-2.23.0 §1, <HomeFixes powersense>): is our station's power enough, why not, and what fixes it. From play 12-21:
// the generator stood empty, then "負載 509 > 供電 86" was answered with "只回報（不是反應爐供電）" only, while the player rewired the
// station by trial. The reading is StationPower.Read.cs, the words StationPower.Advice.cs, the rules Domain/Home/PowerBook.cs.
// Never writes a device, buys or wires anything.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站用電 (2.23.0): every 5 s while docked at home the station's power systems are read and judged; a settled change of the
    /// verdict is one console line and one sentence, a player who opens a power device of the station hears it at most once a
    /// minute, and the household list and the starved loads' answers (Dispatch.PowerFeed) read the last verdict.
    /// </summary>
    internal static partial class StationPower
    {
        /// <summary>A new verdict is said once it has held this long (a pump starting, a battery filling up).</summary>
        private const double Settle = 10.0;
        /// <summary>A player at a power device is told at most this often (s).</summary>
        private const double PanelEvery = 60.0;
        /// <summary>A report older than this isn't answered with (s).</summary>
        private const double Stale = 15.0;
        /// <summary>A starved load's answer reads the grids again when the last reading is older than this (s).</summary>
        private const double Reread = 1.0;

        /// <summary>The last reading, the worst system first (empty: away, switched off, or no power device at all).</summary>
        private static ref List<PowerSystem> last => ref Mine.last;
        /// <summary>When it was made.</summary>
        private static ref double readAt => ref Mine.readAt;
        /// <summary>The verdict seen, since when, and the one last said this stay (null: none).</summary>
        private static ref PowerVerdict seen => ref Mine.seen;
        private static ref double seenSince => ref Mine.seenSince;
        private static ref PowerVerdict? said => ref Mine.said;
        /// <summary>Something wrong was said aloud and nothing since that it is over.</summary>
        private static ref bool aloud => ref Mine.aloud;
        /// <summary>2.26.2: the manager (or the report on docking) has said that the lights go out soon, and there hasn't been enough since.</summary>
        private static ref bool warned => ref Mine.warned;
        /// <summary>The batteries carry the shortage no longer than this (min): the lights go out soon.</summary>
        private const float SoonMinutes = 15f;
        /// <summary>The stay the memory belongs to.</summary>
        private static ref int stay => ref Mine.stay;
        /// <summary>When each player was last told at a panel.</summary>
        private static Dictionary<Character, double> toldAt => Mine.toldAt;

        /// <summary>Docked at home with &lt;HomeFixes powersense&gt;.</summary>
        private static bool On => Fixes.PowerSense.On && Config.Enabled && HomeScope.Joined && HomeScope.Station != null;

        /// <summary>The worst system of the last reading (null: none, or too old).</summary>
        private static PowerSystem Worst => On && last.Count > 0 && GameClock.Now - readAt <= Stale ? last[0] : null;

        /// <summary>Every 5 s (Household's step): read, judge, and say what changed.</summary>
        internal static void Step(double now)
        {
            if (!On)
            {
                if (last.Count > 0) { last = new List<PowerSystem>(); }
                readAt = double.NegativeInfinity;
                return;
            }
            if (stay != HomeLoop.StayNumber)
            {
                stay = HomeLoop.StayNumber;
                (seen, seenSince, said, aloud, warned) = (PowerVerdict.Fine, now, null, false, false);
                toldAt.Clear();
            }
            last = Read(HomeScope.Station);
            readAt = now;
            if (last.Count == 0) { return; }
            var worst = last[0];
            if (worst.Verdict != seen) { (seen, seenSince) = (worst.Verdict, now); }
            // 2.26.2: the manager calls it, also in a fight; at the start of a stay it is part of his report.
            if (!PowerBook.Short(worst.Facts)) { warned = false; }
            else if (!warned && EndsSoon(worst) && now - seenSince >= Settle && (said != null || HomeLoop.Stay == HomeMode.Busy) && Row(now) is HouseRow row &&
                Household.ManagerSays(Talk.Alert, Topic.Damage, Household.Bulletin(new[] { row }), "cwpstationdark", (float)PanelEvery)) { Told(now); }
            if (HomeLoop.Mode != HomeMode.Docked || !Household.MayTalk) { return; }
            // Never "enough" while a part without power waits for its broken box, open relay or switch.
            if (now - seenSince >= Settle && said != seen && !(seen == PowerVerdict.Fine && last.Any(s => s.Others))) { Changed(worst, now); }
            if (worst.Verdict != PowerVerdict.Fine) { AtPanels(worst, now); }
        }

        /// <summary>
        /// A settled new verdict: the console line, and one sentence on the radio. The first one of a stay is left to the
        /// household's docking line when that is on (<see cref="Told"/>); all well is said only after something was wrong.
        /// </summary>
        private static void Changed(PowerSystem worst, double now)
        {
            var before = said;
            said = worst.Verdict;
            bool fine = worst.Verdict == PowerVerdict.Fine;
            var words = fine ? Trouble(worst) : Full(worst, now);
            if (!fine || before != null)
            {
                Log.Key(LogArea.Damage, $"[CWP 電力] 哨站{(before == null ? "" : $"（{Words(before.Value)} → {Words(worst.Verdict)}）")}{words.Zh}", fine ? Color.LightGreen : Color.Orange);
            }
            if (fine ? !aloud : before == null && Fixes.HouseholdList.On) { return; }
            // Batteries charging slowly while every device runs is for the list and the console, not for the radio.
            if (worst.Verdict == PowerVerdict.RechargeHeavy && DamageControl.StarvedNow == 0) { return; }
            aloud = !fine;
            var speaker = Speech.ForStation(c => Speech.IsJob(c, "engineer") || Speech.IsJob(c, "mechanic"), HomeScope.Available);
            if (!HomeScope.IsManager(speaker)) { Say(speaker, words, "cwpstationpower"); return; }
            string text = Household.Bulletin(new[] { Row(now) ?? new HouseRow(words.Zh, HouseBy.Queued, HouseWeight.Power, words.Said, Plain(worst).Said) });
            // Held back by the radio's limits: the lights going out are still to be called.
            if (Speech.Say(speaker, Talk.Report, Topic.Damage, text, "cwpstationpower", (float)PanelEvery, crew: true)) { warned = EndsSoon(worst); }
        }

        /// <summary>Short now, and what the batteries hold is nearly gone.</summary>
        private static bool EndsSoon(PowerSystem s) => PowerBook.Short(s.Facts) && s.TightMinutes < SoonMinutes;

        /// <summary>The household's docking line said the power row: no second sentence for the same verdict.</summary>
        internal static void Told(double now)
        {
            said = seen;
            aloud = true;
            warned = last.Count > 0 && EndsSoon(last[0]);
            foreach (var c in Character.CharacterList)
            {
                if (IsPlayer(c)) { toldAt[c] = now; }
            }
        }

        /// <summary>A player with a power device of our station open hears what is the matter from the nearest crewmate.</summary>
        private static void AtPanels(PowerSystem worst, double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!IsPlayer(c) || !(IsPowerDevice(c.SelectedItem) || IsPowerDevice(c.SelectedSecondaryItem))) { continue; }
                if (toldAt.TryGetValue(c, out double at) && now - at < PanelEvery) { continue; }
                var near = Character.CharacterList.Where(b => Config.IsManagedBot(b) && Speech.CanSpeak(b) && HomeScope.IsAtHome(b))
                    .OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, c.WorldPosition)).FirstOrDefault();
                if (near == null) { return; }
                toldAt[c] = now;
                Say(near, Full(worst, now), $"cwpstationpanel{c.ID}");
            }
        }

        /// <summary>One sentence on the radio.</summary>
        private static void Say(Character speaker, Worded words, string id)
        {
            if (speaker == null) { return; }
            Speech.Say(speaker, Talk.Report, Topic.Damage, Lines.Get("house.power", "哨站[status]。", ("status", words.Said)), id, (float)PanelEvery, crew: true);
        }

        /// <summary>The household list's power row (null: all well, or not read).</summary>
        internal static HouseRow? Row(double now)
        {
            var worst = Worst;
            if (worst == null || worst.Verdict == PowerVerdict.Fine) { return null; }
            var words = Full(worst, now);
            // Without power now it outranks everything of its kind; what isn't needed now is a note.
            float extra = PowerBook.Short(worst.Facts) || worst.Starving != null ? 4f : worst.Verdict == PowerVerdict.RechargeHeavy ? 0f : -8f;
            // The manager puts the lights going out before an oxygen tank to be changed in good time (12-24: 8 minutes against 170).
            if (EndsSoon(worst) && HomeScope.Manager != null) { extra = 8f; }
            // The manager: enough for now and nobody at it is no news, only what a player can do about it.
            string brief = !PowerBook.Short(worst.Facts) && worst.Fix.IsEmpty ? null : Worded.Join("，", ", ", new[] { Plain(worst), worst.Fix }).Said;
            return new HouseRow(words.Zh, worst.By, HouseWeight.Power + extra, words.Said, brief, worst.Ask.Said);
        }

        /// <summary>The power row already says that the generators have no fuel.</summary>
        internal static bool SaysFuel => Fixes.HouseholdList.On && Worst is PowerSystem s && s.Dry.Count > 0 && (s.Verdict == PowerVerdict.NoFuel || PowerBook.Short(s.Facts));

        /// <summary>
        /// The starved loads' answer (Dispatch.PowerFeed), for the console: for a load of our station always something (its
        /// system's verdict and what fixes it; read again when the last reading is older than the shortage); null: no load of
        /// our station, or switched off (then the feed's own words stand).
        /// </summary>
        internal static string AnswerFor(Item load)
        {
            if (!On || load == null || load.Submarine != HomeScope.Station) { return null; }
            double now = GameClock.Now;
            var system = SystemWith(load);
            // The feed asks once per shortage: never answered from a reading before the wire was moved.
            if (now - readAt > Reread)
            {
                last = Read(HomeScope.Station);
                readAt = now;
                system = SystemWith(load);
            }
            return system == null || system.Verdict == PowerVerdict.Fine ? "用電：這一路讀不出電源，看它的電線、接線盒和電池" : Full(system, now).Zh;
        }

        /// <summary>The system a load of the last reading is on (null: none).</summary>
        private static PowerSystem SystemWith(Item load)
        {
            foreach (var s in last)
            {
                if (s.Loads.Contains(load) || s.Loose.Contains(load)) { return s; }
            }
            return null;
        }

        /// <summary>
        /// Self-check 電力 (e): the devices' own draws added up agree with vanilla's grid load, for the grids no relay is on (a
        /// relay passes its other side's load on). A difference means a device this reading doesn't know. 25 % or 100 kW allowed.
        /// </summary>
        internal static void SelfCheck(List<string> problems)
        {
            if (!On) { return; }
            var sums = new Dictionary<GridInfo, (float Draw, bool Relay)>();
            foreach (var p in Powered.PoweredList)
            {
                if (p?.Item?.Connections == null || p.Item.Removed) { continue; }
                var input = Ports(p.Item).In;
                foreach (var c in p.Item.Connections)
                {
                    if (!c.IsPower || c.Grid == null) { continue; }
                    sums.TryGetValue(c.Grid, out var sum);
                    if (p is RelayComponent) { sum.Relay = true; }
                    else if (p is not PowerTransfer && c == input) { sum.Draw += Math.Max(0f, p.CurrPowerConsumption); }
                    sums[c.Grid] = sum;
                }
            }
            foreach (var pair in sums)
            {
                if (pair.Value.Relay || Math.Abs(pair.Key.Load - pair.Value.Draw) <= Math.Max(100f, 0.25f * pair.Key.Load)) { continue; }
                problems.Add($"電力 (e)：一個電網的負載是 {Kw(pair.Key.Load)} kW，逐台加起來是 {Kw(pair.Value.Draw)} kW（有哨站用電沒認出來的設備）");
            }
        }

        /// <summary>A verdict in a word or two.</summary>
        private static string Words(PowerVerdict verdict) => verdict switch
        {
            PowerVerdict.Undersized => "不夠",
            PowerVerdict.NoFuel => "沒燃料",
            PowerVerdict.Broken => "停著",
            PowerVerdict.Unwired => "沒接線",
            PowerVerdict.RechargeHeavy => "充電太快",
            PowerVerdict.Blocked => "電過不來",
            PowerVerdict.Unclear => "有設備缺電",
            _ => "夠",
        };

        /// <summary>A generator, reactor, battery, junction box or relay of our station.</summary>
        private static bool IsPowerDevice(Item item) =>
            item != null && !item.Removed && item.Submarine == HomeScope.Station &&
            (item.GetComponent<PowerContainer>() != null || item.GetComponent<Reactor>() != null || item.GetComponent<PowerTransfer>() != null);

        /// <summary>A living player of ours who is there.</summary>
        private static bool IsPlayer(Character c) => Players.Present(c) && Sides.IsCrew(c);
    }
}
