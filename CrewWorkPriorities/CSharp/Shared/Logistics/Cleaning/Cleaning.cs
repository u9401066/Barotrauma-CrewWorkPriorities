// 2.23.0 K3 (SPEC-2.23.0 §3): the rooms' dirt. The module, its scan and what it says; the tools and the liquid are
// Cleaning.Supply.cs, the jobs Cleaning.Jobs.cs, the work itself AIObjectiveCleanRoom.cs, the nests Nests*.cs.
// Vanilla facts (Ref R232): a bot's sprayer cleans nothing (the server's Sprayer.Use only returns true; the client
// paints, and only for the character it controls), so CWP cleans the wall sections itself through Hull.CleanSection, which
// also wears down the stains (decals) on them and sends both to the clients (at most every 0.5 s, 16 sections an event). A
// stain worn to 0 leaves the list at the room's next update, so Hull.DecalCount falls. Cleaning a painted section would take
// the players' paint off: only unpainted sections are cleaned.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 打掃 (2.23.0, &lt;HomeFixes cleaning&gt;): docked at our own station, the rooms whose dirt lets a nest grow in their vents
    /// are cleaned with a sprayer, the dirtiest against its threshold first: from half the threshold on, from a quarter where
    /// it comes back between visits (pets, a flood this stay), and a room without such a vent only when it is plainly dirty.
    /// Only rooms the crew has seen, only while nothing is wrong. Without content that declares an infestation rule
    /// (<see cref="VentFacts"/>) nothing runs.
    /// </summary>
    internal static partial class Cleaning
    {
        /// <summary>The module: its step, the household row, and the stock row it takes back (the switch is &lt;HomeFixes cleaning&gt;).</summary>
        internal static Module Register()
        {
            Audit.Report("清潔", RoundLine);
            Household.Register("髒污", HouseOrder, HouseRowNow);
            return new Module("打掃")
            {
                Tick = (m, c) => Update(),
                // The row it put into the stock settings goes out of them again: they outlive the round, the list it stands in doesn't.
                Release = () => WantSprayer(false),
            };
        }

        /// <summary>The console tag ("[CWP 清潔]").</summary>
        internal const string Tag = "清潔";
        /// <summary>The household list's place of the dirt (SPEC §1's order: power, oxygen, fuel, water, dirt, nests, …).</summary>
        private const int HouseOrder = 50;
        /// <summary>The rooms are weighed this often (game seconds).</summary>
        private const double ScanEvery = 5.0;
        /// <summary>Which rooms have vents and furniture is looked up again this often (nobody moves them).</summary>
        private const double LayoutEvery = 60.0;
        /// <summary>A room with this much water (percent) counts as flooded this stay, and is not cleaned while it holds it.</summary>
        internal const float FloodWater = 15f;

        /// <summary>A room cleaned as far as it goes is looked at again once it is this much dirtier (less than one stain counts).</summary>
        private const float Rise = 0.01f;

        /// <summary>A room as the last scan weighed it.</summary>
        internal sealed class Room
        {
            /// <summary>The room.</summary>
            public Hull Hull;
            /// <summary>A vent in it can be infested.</summary>
            public bool Vent;
            /// <summary>It has furniture or a workstation (the higher threshold).</summary>
            public bool Furnished;
            /// <summary>It gets dirty again between visits: a pet in it, or flooded this stay.</summary>
            public bool Recurring;
            /// <summary>The dirt the infestation counts, and the threshold it is held against.</summary>
            public float Value, Threshold;
            /// <summary>The dirt against the threshold.</summary>
            public float Ratio => DirtRules.Ratio(Value, Threshold);
            /// <summary>Dirty enough to be cleaned.</summary>
            public bool Dirty => Ratio >= DirtRules.DueAt(Vent, Recurring);
            /// <summary>What was left when nothing more could be cleaned (out of reach, or on the players' paint); NaN: never.</summary>
            public float LeftAt = float.NaN;
            /// <summary>No dirtier than what was left: there is nothing for a bot to do.</summary>
            public bool Left => Value <= LeftAt + Rise;
            /// <summary>To be cleaned: dirty, and dirtier than what was left the last time.</summary>
            public bool Due => Dirty && !Left;
            /// <summary>Set aside until then (the last try failed).</summary>
            public double SkipUntil;
            /// <summary>The scan that last weighed it.</summary>
            public int Seen;
        }

        /// <summary>Every room weighed so far, by hull.</summary>
        private static Dictionary<Hull, Room> rooms => Mine.rooms;
        /// <summary>The rooms due now, the most pressing first.</summary>
        private static List<Room> due => Mine.due;
        /// <summary>The dirty rooms where only what a bot can't clean is left.</summary>
        private static List<Room> left => Mine.left;
        /// <summary>The rooms with a vent that can be infested, and the furnished ones (every <see cref="LayoutEvery"/> s).</summary>
        private static HashSet<Hull> ventRooms => Mine.ventRooms;
        private static HashSet<Hull> furnished => Mine.furnished;
        /// <summary>The rooms a pet was in at the last scan.</summary>
        private static readonly HashSet<Hull> petRooms = new HashSet<Hull>();
        /// <summary>The rooms seen flooded this stay.</summary>
        private static HashSet<Hull> flooded => Mine.flooded;
        /// <summary>Scratch: rooms to forget.</summary>
        private static readonly List<Hull> gone = new List<Hull>();
        private static ref double nextStep => ref Mine.nextStep;
        private static ref double nextScan => ref Mine.nextScan;
        private static ref double nextLayout => ref Mine.nextLayout;
        private static ref int scans => ref Mine.scans;
        /// <summary>Rooms cleaned this round, the liquid it took (percent of a bottle) and the seconds of work.</summary>
        private static ref int cleaned => ref Mine.cleaned;
        private static ref float liquidUsed => ref Mine.liquidUsed;
        private static ref float workSeconds => ref Mine.workSeconds;
        /// <summary>What the last scan said, so a line is written only when it changes.</summary>
        private static ref string said => ref Mine.said;

        /// <summary>The cleaning runs: the switch, and content that knows dirt.</summary>
        private static bool On => Fixes.HomeCleaning.On && VentFacts.Rule != null;

        /// <summary>Once a second: the jobs under way; every <see cref="ScanEvery"/> s the rooms, the tools and new jobs while docked at home.</summary>
        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, 1.0)) { return; }
            try
            {
                bool home = On && HomeScope.Joined && HomeLoop.Stay != HomeMode.Away;
                StepJobs(home, now);
                if (!Cadence.Due(ref nextScan, now, ScanEvery)) { return; }
                if (!home)
                {
                    if (rooms.Count > 0) { Forget(); }
                    WantSprayer(false);
                    return;
                }
                if (Cadence.Due(ref nextLayout, now, LayoutEvery)) { ReadLayout(); }
                Weigh();
                StepSupply(now);
                Offer(now);
                Tell();
            }
            catch (Exception e) { ModLog.Error("Cleaning.Update", e); }
        }

        /// <summary>Not at home any more (or switched off): the rooms are forgotten.</summary>
        private static void Forget()
        {
            rooms.Clear();
            due.Clear();
            left.Clear();
            ventRooms.Clear();
            furnished.Clear();
            fuelMachines.Clear();
            petRooms.Clear();
            flooded.Clear();
            nextLayout = 0;
            said = "";
        }

        /// <summary>
        /// Which rooms at home have a vent that can be infested, which are furnished, and the station's refuelable devices (one walk
        /// of the item list a minute).
        /// </summary>
        private static void ReadLayout()
        {
            ventRooms.Clear();
            furnished.Clear();
            fuelMachines.Clear();
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item.Removed || item.CurrentHull == null || !HomeScope.IsHome(item.Submarine)) { continue; }
                if (item.Submarine == HomeScope.Station && Refuel.Refuelable(item)) { fuelMachines.Add(item); }
                if (VentFacts.Furnishes(item)) { furnished.Add(item.CurrentHull); }
                if (VentFacts.Read(item) is VentState vent && (vent.CanBe || vent.Infested)) { ventRooms.Add(item.CurrentHull); }
            }
        }

        /// <summary>
        /// The rooms at home the crew has seen, weighed against the infestation rule; the due ones sorted, the most pressing first. A
        /// room nobody has looked into for a while keeps its last value, and what was left in it stays known.
        /// </summary>
        private static void Weigh()
        {
            var rule = VentFacts.Rule.Value;
            scans++;
            petRooms.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c.IsPet && !c.IsDead && !c.Removed && c.CurrentHull != null) { petRooms.Add(c.CurrentHull); }
            }
            due.Clear();
            left.Clear();
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine)) { continue; }
                if (hull.IsWetRoom) { continue; }
                bool known = rooms.TryGetValue(hull, out var room);
                if (!Awareness.Seen(hull))
                {
                    if (!known) { continue; }
                    room.Seen = scans;
                    List(room);
                    continue;
                }
                if (hull.WaterPercentage >= FloodWater) { flooded.Add(hull); }
                if (!known) { rooms[hull] = room = new Room { Hull = hull }; }
                room.Seen = scans;
                room.Vent = ventRooms.Contains(hull) && HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station;
                room.Furnished = furnished.Contains(hull);
                room.Recurring = petRooms.Contains(hull) || flooded.Contains(hull);
                room.Threshold = room.Furnished ? rule.Furnished : rule.Open;
                room.Value = DirtRules.Value(hull.AverageDirtiness, hull.DecalCount, rule.PerStain);
                // A stain that faded by itself: what is left is less now, and new dirt counts from there.
                if (room.Value < room.LeftAt) { room.LeftAt = room.Value; }
                List(room);
            }
            gone.Clear();
            foreach (var pair in rooms) { if (pair.Value.Seen != scans) { gone.Add(pair.Key); } }
            foreach (var hull in gone) { rooms.Remove(hull); }
            due.Sort(Compare);
        }

        /// <summary>The room on the list it belongs to: due, or dirty with nothing more for a bot to do.</summary>
        private static void List(Room room)
        {
            if (room.Due) { due.Add(room); }
            else if (room.Dirty) { left.Add(room); }
        }

        /// <summary>Rooms whose vent may be infested before the others, then the higher ratio.</summary>
        private static int Compare(Room a, Room b) => a.Vent != b.Vent ? (a.Vent ? -1 : 1) : b.Ratio.CompareTo(a.Ratio);

        /// <summary>
        /// Why nobody cleans this room now (null: somebody may): the station's alarm, a fire or water in it, a hostile in it,
        /// the crew called aboard (nothing to a <paramref name="resident"/>). Asked before a job is offered and once a second while it is carried out.
        /// </summary>
        internal static string StopWhy(Hull hull, bool resident = false)
        {
            if (!On) { return "打掃關著"; }
            if (hull == null || hull.Removed) { return "房間不在了"; }
            if (StationAlarm.On) { return "哨站警戒中"; }
            if (HomeScope.Recall) { return "要開船了"; }
            if (!resident && HomeScope.SubNeedsHands()) { return "船上需要人手"; }
            if (hull.FireSources.Count > 0) { return "房間失火"; }
            if (hull.WaterPercentage >= FloodWater) { return "房間淹水"; }
            return HostileIn(hull) ? "房間裡有敵人" : null;
        }

        /// <summary>Someone hostile (the home rule: not pets, not penned stock) is in the room.</summary>
        private static bool HostileIn(Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsDead && !c.Removed && c.CurrentHull == hull && HomeScope.HostileHere(c)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A bot is done with a room. Nothing sprayed: the room isn't counted as cleaned. Everything within reach done
        /// (<paramref name="all"/>) and the room still dirty: what is left is out of reach or on the players' paint, and the room
        /// is left alone until it gets dirtier than that. Stopped before (<paramref name="all"/> false: no liquid above the keep, or
        /// too long): offered again, unless a long try made it no cleaner (<paramref name="dry"/> false).
        /// </summary>
        internal static void Worked(Character bot, Hull hull, float before, float seconds, float liquid, int sections, bool all, bool dry = false)
        {
            float after = VentFacts.Rule is DirtRule rule ? DirtRules.Value(hull.AverageDirtiness, hull.DecalCount, rule.PerStain) : 0f;
            bool known = rooms.TryGetValue(hull, out var room);
            if (known) { room.Value = after; }
            liquidUsed += liquid;
            if (sections > 0)
            {
                cleaned++;
                workSeconds += seconds;
                string against = known ? $"（{(room.Vent ? "長蟲巢" : "看得出髒")}的門檻 {room.Threshold:0.0}）" : "";
                Journal.Note(Tag, $"{bot.Name} 打掃 {Storage.HullName(hull)}：髒度 {before:0.00} → {after:0.00}{against}，{seconds:0} 秒、清潔劑 {liquid:0.#}%{(all ? "" : dry ? "，剩下的清潔劑要留給別人，先停" : "，沒掃完先停")}", always: true);
            }
            if (!known || !room.Dirty || dry || (!all && after < before - Rise)) { return; }
            room.LeftAt = after;
            Journal.Note(Tag, $"{Storage.HullName(hull)} {(sections > 0 ? "剩下的" : "髒的地方")}夠不到，或在玩家的油漆上（髒度 {after:0.00}），變得更髒才再去", always: true);
        }

        /// <summary>Another room is due that may be cleaned now (the sprayer isn't carried back in between).</summary>
        internal static bool MoreToDo(Hull after)
        {
            double now = GameClock.Now;
            foreach (var room in due)
            {
                if (room.Hull != after && now >= room.SkipUntil && room.Due && StopWhy(room.Hull) == null) { return true; }
            }
            return false;
        }

        /// <summary>One line when the picture changes: how many rooms are due, the dirtiest, and what stops the work.</summary>
        private static void Tell()
        {
            string now = due.Count == 0 ? "" : $"{due.Count}|{due[0].Hull.ID}|{Lack}";
            if (now == said) { return; }
            bool was = said.Length > 0;
            said = now;
            if (due.Count == 0)
            {
                if (was) { Journal.Note(Tag, "沒有要打掃的房間了"); }
                return;
            }
            Journal.Note(Tag, $"要打掃 {due.Count} 間，最髒 {Words(due[0])}{(Lack.Length > 0 ? $"；{Lack}" : "")}");
        }

        /// <summary>"中央通道 0.31（門檻 0.2，通風口會長蟲巢）".</summary>
        private static string Words(Room room) =>
            $"{Storage.HullName(room.Hull)} {room.Value:0.00}（門檻 {room.Threshold:0.0}{(room.Vent ? "，通風口會長蟲巢" : "")}{(room.Recurring ? "，會再髒" : "")}）";

        /// <summary>The household list's row: how many rooms, the dirtiest, who is on it or what the player has to get.</summary>
        private static HouseRow? HouseRowNow()
        {
            if (!On || (due.Count == 0 && left.Count == 0)) { return null; }
            if (due.Count == 0) { return new HouseRow($"髒的房間 {left.Count} 間（{Words(left[0])}）：bot 夠得到的都掃了，剩的夠不到或在油漆上，要的話請自己清", HouseBy.Player, HouseWeight.Dirt, ask: ""); }
            string text = $"髒的房間 {due.Count} 間，最髒 {Words(due[0])}";
            const float weight = HouseWeight.Dirt;
            // The manager's words (2.26.2): how many rooms and who is on it, or what is lacking.
            string Plain(Worded then) => Worded.Join("，", ", ", new[] { Worded.Line("house.brief.dirt", "有 [n] 間房間髒了", ("n", $"{due.Count}")), then }).Said;
            if (Working is string who) { return new HouseRow($"{text}：{who} 在打掃", HouseBy.Crew, weight, brief: Plain(Worded.Line("house.brief.cleaning", "[name] 在打掃", ("name", who)))); }
            string soon = Plain(Household.Soon());
            if (Lack.Length > 0)
            {
                if (LackIsQueued) { return new HouseRow($"{text}：{Lack}", HouseBy.Queued, weight, brief: soon); }
                string lack = Lack.Split('（')[0];
                return new HouseRow($"{text}：{Lack}", HouseBy.Player, weight, ask: Plain(new Worded(lack, Lines.Free(lack, "house.brief.nocleaner", "缺打掃用的東西"))));
            }
            double now = GameClock.Now;
            if (due.TrueForAll(r => now < r.SkipUntil)) { return new HouseRow($"{text}：剛試過沒成，{SkipFor / 60:0} 分鐘內再試，急的話請自己掃", HouseBy.Player, weight, brief: soon, ask: ""); }
            return new HouseRow($"{text}：有空的人會去", HouseBy.Queued, weight, brief: soon);
        }

        /// <summary>The round's closing line ("" when nobody cleaned).</summary>
        private static string RoundLine() => cleaned == 0 && helped == 0 ? ""
            : $"清潔：打掃 {cleaned} 間（{workSeconds:0} 秒，清潔劑 {liquidUsed / 100f:0.0#} 瓶）{(helped > 0 ? $"，哨站居民幫忙 {helped} 次" : "")}；還髒 {due.Count} 間";
    }
}
