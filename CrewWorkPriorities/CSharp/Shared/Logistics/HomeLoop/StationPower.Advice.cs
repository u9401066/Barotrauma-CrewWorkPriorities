// 2.23.0 K1 (SPEC-2.23.0 §1): what is the matter with the station's power and what puts it right, in the order it should be done:
// fuel, a repair or a switch, a wire, past the battery, and only then what is still missing with everything running
// (StationPower.Buy.cs). Every phrase is a Worded: Traditional Chinese for the console, the speech language for the radio and
// "!status". Advice only: nothing is bought, wired or switched here.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station power's words: what is the matter, and what fixes it.</summary>
    internal static partial class StationPower
    {
        /// <summary>The trouble and its remedy in one sentence (made once per reading: the starved loads ask every second).</summary>
        private static Worded Full(PowerSystem s, double now)
        {
            if (s.Text is Worded made) { return made; }
            var steps = new List<(Worded Words, HouseBy By)>();
            Steps(s, now, steps);
            s.By = steps.Any(x => x.By == HouseBy.Player) || steps.Count == 0 ? HouseBy.Player : steps.Any(x => x.By == HouseBy.Crew) ? HouseBy.Crew : HouseBy.Queued;
            var fix = Worded.Join("；", "; ", steps.Select(x => x.Words));
            var trouble = Trouble(s);
            var text = fix.IsEmpty ? trouble : Worded.Line("house.pw.full", "[trouble]：[fix]", ("trouble", trouble), ("fix", fix));
            s.Text = text;
            return text;
        }

        /// <summary>What is the matter, with the numbers.</summary>
        private static Worded Trouble(PowerSystem s)
        {
            var f = s.Facts;
            if (s.Cut) { return Worded.Line("house.pw.cut", "用電：[what]那一路沒有接到任何電源，要用電 [load] kW[minutes]", ("what", Names(Starved(s))), ("load", Kw(f.Load)), ("minutes", Minutes(s))); }
            // Nothing running in front of the battery: the trouble is that, the battery is a step.
            if (Behind(s) && f.Running > 0f)
            {
                return Worded.Line("house.pw.behind", "用電：電過不來，隔著[battery]（充電率 [set]%）只送得到 [through] kW，後面用電 [load] kW，發電的能給 [run][minutes]",
                    ("battery", Names(s.Batteries)), ("set", $"{s.SetPercent}"), ("through", Kw(f.TightSupply)), ("load", Kw(f.TightLoad)), ("run", Kw(f.Running)), ("minutes", Minutes(s)));
            }
            if (s.Verdict == PowerVerdict.Blocked)
            {
                return Worded.Line("house.pw.apart", "用電：[what]那一路不夠，只有 [through] kW、用電 [load] kW，別路的電過不來[minutes]",
                    ("what", Names(Starved(s))), ("through", Kw(f.TightSupply)), ("load", Kw(f.TightLoad)), ("minutes", Minutes(s)));
            }
            if (s.Verdict == PowerVerdict.RechargeHeavy)
            {
                return Worded.Line("house.pw.heavy", "用電：設備夠用，加上電池充電就不夠，[numbers]", ("numbers", Numbers(s.CrowdRunning, s.CrowdLoad, s.CrowdRecharge)));
            }
            var numbers = Numbers(f.Running, f.Load, f.Recharge);
            if (PowerBook.Short(f)) { return Worded.Line("house.pw.short", "用電：供電不夠，[numbers][minutes]", ("numbers", numbers), ("minutes", Minutes(s))); }
            return s.Verdict == PowerVerdict.Unclear
                ? Worded.Line("house.pw.unclear", "用電：算起來夠，[what]卻缺電，[numbers]", ("what", Names(new List<Item> { s.Starving })), ("numbers", numbers))
                : Worded.Line("house.pw.enough", "用電：夠了，[numbers]", ("numbers", numbers));
        }

        /// <summary>
        /// What to do, in order, each with who does it. While the devices are short: everything that keeps power back, then what
        /// is still missing with all of it running. Otherwise only what the verdict names.
        /// </summary>
        private static void Steps(PowerSystem s, double now, List<(Worded, HouseBy)> steps)
        {
            bool lack = PowerBook.Short(s.Facts);
            if (lack || s.Verdict == PowerVerdict.NoFuel) { Fuel(s, now, steps); }
            if (lack || s.Verdict == PowerVerdict.Broken) { Stopped(s, steps); }
            if (s.Cut) { steps.Add((Worded.Line("house.pw.join", "從那一路的接線盒接一條電線到發電的那一路"), HouseBy.Player)); }
            if (s.Loose.Count > 0 && (lack || s.Verdict == PowerVerdict.Unwired))
            {
                steps.Add((Worded.Line("house.pw.unplugged", "[what]沒有接電線，從它的電源接頭接一條到接線盒", ("what", Names(s.Loose))), HouseBy.Player));
            }
            if (Behind(s))
            {
                var rate = s.RatePercent > 0 ? Worded.Line("house.pw.rate", "，或把電池的充電率調到 [pct]% 以上", ("pct", $"{s.RatePercent}")) : default;
                steps.Add((Worded.Line("house.pw.direct", "把發電機直接接到後面的接線盒，不要只隔著電池[rate]", ("rate", rate)), HouseBy.Player));
            }
            else if (s.Verdict == PowerVerdict.Blocked) { steps.Add((Worded.Line("house.pw.bridge", "從有餘電的那一路接一條電線過去"), HouseBy.Player)); }
            if (s.Verdict == PowerVerdict.Undersized)
            {
                bool more = steps.Count > 0;
                var buy = Buy(s);
                steps.Add((more ? Worded.Line("house.pw.remain", "這樣也還差 [kw] kW，[buy]", ("kw", Kw(s.ShortKw)), ("buy", buy))
                    : Worded.Line("house.pw.missing", "差 [kw] kW，[buy]", ("kw", Kw(s.ShortKw)), ("buy", buy)), HouseBy.Player));
            }
            if (s.Verdict == PowerVerdict.RechargeHeavy)
            {
                var floor = s.CrowdFloor > 1f ? Worded.Line("house.pw.floor", "，但不要低於 [kw] kW，後面的設備靠它", ("kw", Kw(s.CrowdFloor))) : default;
                steps.Add((Worded.Line("house.pw.lower", "把那一路電池的充電率調到合計 [kw] kW 以下[floor]", ("kw", Kw(s.CrowdRoom)), ("floor", floor)), HouseBy.Player));
            }
            if (s.Verdict == PowerVerdict.Unclear)
            {
                steps.Add((s.PlayersReactors.Count > 0
                    ? Worded.Line("house.pw.reactorlow", "[what]給得不夠，把它改成自動或調高輸出（船員不管哨站的反應爐）", ("what", Names(s.PlayersReactors)))
                    : Worded.Line("house.pw.look", "看它到發電機中間的接線盒、電池和繼電器"), HouseBy.Player));
            }
        }

        /// <summary>The dry sources: the generators the crew refuels (who is on it, or what is missing), then the reactors.</summary>
        private static void Fuel(PowerSystem s, double now, List<(Worded, HouseBy)> steps)
        {
            var generators = s.Dry.Where(i => i.GetComponent<Reactor>() == null).ToList();
            if (generators.Count > 0)
            {
                var fuel = Refuel.Brief(oxygen: false, now);
                var (who, by) = fuel.Hand != null ? (Worded.Line("house.pw.fetch", "[name] 去換了", ("name", fuel.Hand.Name)), HouseBy.Crew)
                    : fuel.Machines > 0 && fuel.Spare ? (Worded.Line("house.pw.swap", "等著換，哨站備用[fuel] [n]", ("fuel", fuel.Name), ("n", $"{fuel.Spares}")), HouseBy.Queued)
                    : (Worded.Line("house.pw.nospare", "沒有能換的，買或做[fuel]放進哨站的櫃子", ("fuel", fuel.Name)), HouseBy.Player);
                steps.Add((Worded.Line("house.pw.fuel", "[what]沒有燃料，[who]", ("what", Names(generators)), ("who", who)), by));
            }
            foreach (var reactor in s.Dry.Where(i => i.GetComponent<Reactor>() != null))
            {
                var (who, by) = !CrewRuns(reactor) ? (Worded.Line("house.pw.rods.player", "燃料棒要你放，船員不管哨站的反應爐"), HouseBy.Player)
                    : DamageControl.FuelAboard ? (Worded.Line("house.pw.rods.crew", "管反應爐的人會放燃料棒"), HouseBy.Queued)
                    : (Worded.Line("house.pw.rods.none", "船上也沒有燃料棒"), HouseBy.Player);
                steps.Add((Worded.Line("house.pw.fuel", "[what]沒有燃料，[who]", ("what", Names(new List<Item> { reactor })), ("who", who)), by));
            }
        }

        /// <summary>The broken and stopped sources, one step each.</summary>
        private static void Stopped(PowerSystem s, List<(Worded, HouseBy)> steps)
        {
            foreach (var down in s.Down)
            {
                var what = ("what", Names(new List<Item> { down }));
                if (down.Condition <= 0f)
                {
                    var hand = Household.HandAt<AIObjectiveRepairItem>(o => o.Item == down);
                    steps.Add((Worded.Line("house.pw.broken", "[what]壞了，[who]", what, ("who", hand != null
                        ? Worded.Line("house.pw.repairing", "[name] 在修", ("name", hand.Name)) : Worded.Line("house.pw.waitrepair", "等著修"))), hand != null ? HouseBy.Crew : HouseBy.Queued));
                }
                else if (down.GetComponent<Reactor>() is Reactor reactor)
                {
                    bool crew = CrewRuns(down) && !reactor.LastUserWasPlayer;
                    steps.Add((crew ? Worded.Line("house.pw.off.crew", "[what]關著，管反應爐的人會打開", what) : Worded.Line("house.pw.off.player", "[what]關著，要你打開", what),
                        crew ? HouseBy.Queued : HouseBy.Player));
                }
                else
                {
                    steps.Add((Worded.Line("house.pw.stopped", "[what]有燃料但沒在發電，去看那個房間有沒有氧氣、有沒有泡水，或它是不是被關掉", what), HouseBy.Player));
                }
            }
        }

        /// <summary>The crew's reactor owner looks after this reactor (the crew's sub only, ReactorFuel.OwnerStep).</summary>
        private static bool CrewRuns(Item reactor) => ReactorOwner.On && WorldState.IsCrewSub(reactor.Submarine);

        /// <summary>The shortest part stays short with every source running, because its power comes through a battery.</summary>
        private static bool Behind(PowerSystem s) => s.Batteries.Count > 0 && PowerBook.Above(s.Facts.TightLoad, s.Facts.TightFull);

        /// <summary>A starving device of the system to name the part by, else any of its loads.</summary>
        private static List<Item> Starved(PowerSystem s)
        {
            var one = s.Loads.FirstOrDefault(i => DamageControl.CauseOf(i) != StarvedCause.None) ?? s.Loads.FirstOrDefault(i => i.Submarine == HomeScope.Station) ?? s.Loads.FirstOrDefault();
            return one == null ? new List<Item>() : new List<Item> { one };
        }

        /// <summary>"能供 400、用電 509 kW（電池充電另外要 300）".</summary>
        private static Worded Numbers(float running, float load, float recharge) => Worded.Line("house.pw.numbers", "能供 [run]、用電 [load] kW[charge]",
            ("run", Kw(running)), ("load", Kw(load)), ("charge", recharge > 1f ? Worded.Line("house.pw.charge", "（電池充電另外要 [kw]）", ("kw", Kw(recharge))) : default));

        /// <summary>"，電池還能撐約 12 分鐘" (empty: nothing stored worth saying).</summary>
        private static Worded Minutes(PowerSystem s) => float.IsInfinity(s.TightMinutes) || s.TightMinutes < 1f ? default
            : Worded.Line("house.pw.minutes", "，電池還能撐約 [n] 分鐘", ("n", $"{s.TightMinutes:0}"));

        /// <summary>The first item with its room, and of how many it is one.</summary>
        private static Worded Names(List<Item> items) => items.Count == 0 ? Worded.Line("house.pw.some", "有些設備")
            : Worded.Line("house.pw.device", "[item]（[room]）[more]", ("item", items[0].Name), ("room", Awareness.RoomName(items[0].CurrentHull)),
                ("more", items.Count > 1 ? Worded.Line("house.pw.more", "等 [n] 台", ("n", $"{items.Count}")) : default));

        /// <summary>Whole kW.</summary>
        private static string Kw(float kw) => kw.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
