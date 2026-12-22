// 2.23.0 K5 (SPEC-2.23.0 §5): wiring help, <HomeFixes wiring>, off by default. A device a player put up in our own station that
// has no wire at all gets one new wire to the nearest junction box; no existing wire is ever touched. On request ("!接線" at
// the device), or by itself once a device put up this round has stood without a wire for a minute.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 接線幫手 (2.23.0): the station's new devices without any wire as jobs of the home loop (kind Restock, HomeTask.Wire).
    /// What may be wired and to which box is PowerWiring.Judge.cs; one bot with the panels' skill fetches a wire and the tool from
    /// the station, looks at the device, then at the box, and connects both ends at once
    /// (<see cref="AIObjectiveWireUp"/>), so a trip cut short leaves nothing half wired.
    /// </summary>
    internal static partial class PowerWiring
    {
        /// <summary>The module: a look every 5 s, round reset.</summary>
        internal static Module Register() => new Module("接線幫手")
        {
            Tick = (m, c) => Tick(),
            Reset = Reset,
        };

        /// <summary>Seconds between two looks at the station's devices.</summary>
        private const double LookEvery = 5.0;
        /// <summary>A new device is left to the player this long before the crew offers by itself (s).</summary>
        private const double LeaveFor = 60.0;
        /// <summary>A device is "at" the player within this distance (px).</summary>
        private const float AtDevice = 250f;
        /// <summary>At most this many devices are offered by itself at a time (the rest wait their turn).</summary>
        private const int AtOnce = 2;
        /// <summary>The household list's place of the devices waiting for power.</summary>
        private const int HouseOrder = 520;

        /// <summary>One device on its way to being wired.</summary>
        internal sealed class WireJob
        {
            /// <summary>The device.</summary>
            public Item Device;
            /// <summary>The player who asked (null: by itself).</summary>
            public Character Asker;
            /// <summary>The junction box it goes to (found when offered; asked again at the grant and at the connecting).</summary>
            public Item Box;
            /// <summary>The board's key.</summary>
            public WorkKey Key;
            /// <summary>It is wired: the job is done.</summary>
            public bool Done;
        }

        /// <summary>The jobs by device.</summary>
        private static readonly Dictionary<Item, WireJob> jobs = new Dictionary<Item, WireJob>();
        /// <summary>The devices without a wire that were put up this round, and when they were first seen.</summary>
        private static readonly Dictionary<Item, double> fresh = new Dictionary<Item, double>();
        /// <summary>Why a device isn't wired (said once in the console per reason; the household row).</summary>
        private static readonly Dictionary<Item, string> refused = new Dictionary<Item, string>();
        /// <summary>The devices that stood in the station at the first look: not new, never wired without being asked.</summary>
        private static readonly HashSet<ushort> known = new HashSet<ushort>();
        /// <summary>Scratch: devices to forget or offer.</summary>
        private static readonly List<Item> scratch = new List<Item>();
        /// <summary>The station the known devices are of.</summary>
        private static Submarine station;
        /// <summary>Game seconds of the next look (Cadence).</summary>
        private static double nextLook;

        /// <summary>The crew may wire now: the switch, docked at home, no alarm, nobody called aboard.</summary>
        private static bool Open => Fixes.HomeWiring.On && Config.IsAuthority && HomeScope.Joined && HomeScope.Station != null && !HomeScope.Recall && !StationAlarm.On;

        /// <summary>The look: the jobs still wanted are kept, new devices noticed, those left alone long enough offered.</summary>
        private static void Tick()
        {
            double now = Timing.TotalTime;
            if (!Cadence.Due(ref nextLook, now, LookEvery)) { return; }
            if (!Open)
            {
                Drop("現在不接線（關著、離港、警報或召回）");
                return;
            }
            Prune();
            Look(now);
            // With the loop busy or the board off nothing is offered (and nothing is called refused).
            if (!HomeJobs.Takes(WorkKind.Restock)) { return; }
            scratch.Clear();
            foreach (var pair in fresh) { if (now - pair.Value >= LeaveFor && !jobs.ContainsKey(pair.Key) && !PlayerBusyAt(pair.Key)) { scratch.Add(pair.Key); } }
            foreach (var device in scratch)
            {
                if (jobs.Count >= AtOnce) { break; }
                var why = Offer(device, null);
                if (why != WireMiss.None) { Refuse(device, why); }
            }
            scratch.Clear();
        }

        /// <summary>The devices of the station with a power connection and no wire: those seen for the first time after the first look are new.</summary>
        private static void Look(double now)
        {
            bool first = station != HomeScope.Station;
            if (first)
            {
                station = HomeScope.Station;
                known.Clear();
                fresh.Clear();
                refused.Clear();
            }
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item.Removed || item.Submarine != station || known.Contains(item.ID) || fresh.ContainsKey(item) || !HasPlug(item)) { continue; }
                if (first || Wired(item)) { known.Add(item.ID); }
                else if (Fixed(item)) { fresh[item] = now; }
            }
        }

        /// <summary>Forgets devices that are gone or wired, and jobs nobody holds that the home loop gave up.</summary>
        private static void Prune()
        {
            scratch.Clear();
            foreach (var device in fresh.Keys) { if (device.Removed || Wired(device)) { scratch.Add(device); } }
            foreach (var device in refused.Keys) { if (device.Removed || Wired(device)) { scratch.Add(device); } }
            foreach (var device in scratch)
            {
                fresh.Remove(device);
                refused.Remove(device);
                if (!device.Removed) { known.Add(device.ID); }
            }
            scratch.Clear();
            foreach (var job in jobs.Values) { if (HomeJobs.Of(job.Key) == null && Leases.Holder(job.Key) == null) { scratch.Add(job.Device); } }
            foreach (var device in scratch)
            {
                jobs.Remove(device);
                if (device.Removed || Wired(device)) { continue; }
                fresh.Remove(device);
                known.Add(device.ID);
                if (!refused.ContainsKey(device)) { Refuse(device, "試了幾次都沒接成"); }
            }
            scratch.Clear();
        }

        /// <summary>Offers the device on the board; the reason when it may not be wired (None: offered).</summary>
        private static WireMiss Offer(Item device, Character asker)
        {
            var why = Hands(device, out var box);
            if (why != WireMiss.None) { return why; }
            var job = new WireJob { Device = device, Box = box, Asker = asker, Key = new WorkKey(WorkKind.Restock, device.ID, (int)HomeTask.Wire) };
            var offer = new WorkOffer(job.Key, $"幫 {device.Name} 接電", Audit.Mechanism.Harbor, HomeValue.OfChore(HomeTask.Wire, asker != null ? 3f : 1f),
                siteHull: device.CurrentHull?.ID ?? 0, cls: HomeTasks.ClassOf(HomeTask.Wire), needs: WorkNeeds.Far);
            bool taken = HomeJobs.Publish(new HomeJob
            {
                Offer = offer,
                Owner = Audit.Mechanism.Harbor,
                Place = HomePlace.Station,
                Cost = bot => Cost(bot, job),
                Start = bot => Start(job, bot),
                Wanted = () => Open && !job.Done && !device.Removed && !Wired(device),
                Ended = (lease, end, reason) => Ended(job, lease),
            });
            if (!taken) { return WireMiss.NotReady; }
            jobs[device] = job;
            refused.Remove(device);
            return WireMiss.None;
        }

        /// <summary>A bot's seconds: the walk; without the panels' skill never, and an engineer first.</summary>
        private static float Cost(Character bot, WireJob job)
        {
            if (job.Device.Removed || job.Box.Removed || !Skilled(bot, job.Device, job.Box)) { return float.PositiveInfinity; }
            return HullChart.Seconds(bot, job.Device.CurrentHull) + (Speech.IsJob(bot, "engineer") ? 0f : 60f);
        }

        /// <summary>The grant: the trip with this device (null: it can't be wired any more).</summary>
        private static AIObjective Start(WireJob job, Character bot)
        {
            if (bot?.AIController is not HumanAIController ai || Judge(job.Device, out _, out var box) != WireMiss.None) { return null; }
            var objective = new AIObjectiveWireUp(bot, ai.ObjectiveManager, job, box.Item);
            Executor.Trips.Add(ai.ObjectiveManager, objective, new TripInfo(GearKind.Stock, $"接線→{job.Device.Name}", Fixes.HomeJobPriority.Value, Cond.None) { Word = TripInfo.HarborWord });
            Journal.Note(Tag, $"{bot.Name} 去幫 {job.Device.Name} 接電（{(job.Asker != null ? $"{job.Asker.Name} 要的" : "新裝的，一直沒接")}）→ {box.Item.Name}");
            return objective;
        }

        /// <summary>The lease ended: what the trip fetched and didn't use is put away; a trip that gave up for a reason ends the job.</summary>
        private static void Ended(WireJob job, BoardLease lease)
        {
            var objective = lease?.Objective as AIObjectiveWireUp;
            if (lease?.Bot?.AIController is HumanAIController ai && objective != null)
            {
                foreach (var item in objective.Fetched) { if (!item.Removed && item.IsOwnedBy(lease.Bot)) { ai.StoreItem(item); } }
            }
            if (job.Done || Wired(job.Device))
            {
                jobs.Remove(job.Device);
                return;
            }
            if (string.IsNullOrEmpty(objective?.Why)) { return; }
            jobs.Remove(job.Device);
            // Not tried again by itself: the player may ask once the reason is gone.
            fresh.Remove(job.Device);
            known.Add(job.Device.ID);
            if (HomeJobs.Of(job.Key) != null) { HomeJobs.Withdraw(job.Key, objective.Why); }
            Refuse(job.Device, objective.Why);
            if (job.Asker != null) { Compat.DirectMessage(Compat.ClientOf(job.Asker), Lines.Get("wiring.gaveup", "[device] 沒接成，要請你自己接。", ("device", job.Device.Name))); }
        }

        /// <summary>
        /// "!接線": the device the player has open or stands nearest to. The answer says who comes, or exactly why not; a
        /// request may name a device that isn't new, as long as it has no wire at all.
        /// </summary>
        internal static string Request(Character player)
        {
            if (!Fixes.HomeWiring.On) { return Lines.Get("wiring.off", "幫忙接線關著（設定選單「你決定」分頁可以打開）。"); }
            if (!HomeScope.Joined || HomeScope.Station == null) { return Lines.Get("wiring.nothome", "只在停靠自己的哨站時幫忙接線。"); }
            if (!Open || !HomeJobs.Takes(WorkKind.Restock)) { return Lines.Get("wiring.busy", "現在有更急的事，等一下再打一次 !接線。"); }
            var device = At(player);
            if (device == null) { return Lines.Get("wiring.nothing", "旁邊沒有要接電的裝置，請站近一點。"); }
            if (jobs.TryGetValue(device, out var job))
            {
                job.Asker = player;
                return Lines.Get("wiring.already", "[device] 已經排進去了，有空的人就來接。", ("device", device.Name));
            }
            var why = Offer(device, player);
            if (why != WireMiss.None)
            {
                if (!Wired(device)) { Refuse(device, why); }
                return Answer(why, device);
            }
            Log.Key(LogArea.Home, $"[CWP 接線] {player.Name} 要幫 {device.Name} 接電：排進去了");
            return Lines.Get("wiring.ok", "收到，有電氣技能的人會來幫 [device] 接電。", ("device", device.Name));
        }

        /// <summary>The device the player means: the one he has open, else the nearest without a wire, else the nearest with one.</summary>
        private static Item At(Character player)
        {
            if (player.SelectedItem is Item open && open.Submarine == HomeScope.Station && HasPlug(open)) { return open; }
            Item best = null;
            float bestScore = float.MaxValue;
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item.Removed || item.Submarine != HomeScope.Station) { continue; }
                float d = Vector2.Distance(item.WorldPosition, player.WorldPosition);
                if (d > AtDevice || !HasPlug(item)) { continue; }
                float score = d + (Wired(item) ? 10f * AtDevice : 0f);
                if (score < bestScore) { (best, bestScore) = (item, score); }
            }
            return best;
        }

        /// <summary>A player works on it or stands in the station with a wire in hand: he is doing it himself.</summary>
        private static bool PlayerBusyAt(Item device)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsPlayer || c.IsDead || c.Submarine != device.Submarine) { continue; }
                if (c.SelectedItem == device || c.HeldItems.Any(i => i.GetComponent<Wire>() != null)) { return true; }
            }
            return false;
        }

        /// <summary>Remembers why a device isn't wired; a new reason is said once in the console.</summary>
        private static void Refuse(Item device, WireMiss why) => Refuse(device, WireRules.Words(why) + Detail(device, why));

        /// <summary>The same with the words given.</summary>
        private static void Refuse(Item device, string why)
        {
            if (refused.TryGetValue(device, out var last) && Gist(last) == Gist(why)) { return; }
            refused[device] = why;
            Log.Key(LogArea.Home, $"[CWP 接線] 不幫 {device.Name}（{device.CurrentHull?.DisplayName.Value ?? "?"}）接電：{why}", Color.Orange);
        }

        /// <summary>The reason without its numbers (a load that moves a little is no new reason).</summary>
        private static string Gist(string why)
        {
            int cut = why.IndexOf('（');
            return cut < 0 ? why : why.Substring(0, cut);
        }

        /// <summary>The household row: the devices waiting for a bot, or for the player with the reason.</summary>
        private static HouseRow? Row()
        {
            if (!Open) { return null; }
            foreach (var job in jobs.Values)
            {
                bool held = Leases.Holder(job.Key) != null;
                return new HouseRow($"{job.Device.Name} 還沒接電：{(held ? "有人去接了" : "等有空的人接")}", held ? HouseBy.Crew : HouseBy.Queued, HouseWeight.Wiring);
            }
            foreach (var pair in refused)
            {
                if (!pair.Key.Removed && !Wired(pair.Key)) { return new HouseRow($"{pair.Key.Name} 沒接電：{pair.Value}，請自己接", HouseBy.Player, HouseWeight.Wiring); }
            }
            return null;
        }

        /// <summary>Withdraws every job (nothing is half wired: both ends go on at once).</summary>
        private static void Drop(string why)
        {
            if (jobs.Count == 0) { return; }
            foreach (var job in jobs.Values.ToList()) { HomeJobs.Withdraw(job.Key, why); }
            jobs.Clear();
        }

        /// <summary>The journal's tag.</summary>
        private const string Tag = "接線";

        /// <summary>Round start: nothing known, the household row registered.</summary>
        private static void Reset()
        {
            jobs.Clear();
            fresh.Clear();
            refused.Clear();
            known.Clear();
            station = null;
            nextLook = 0;
            Household.Register("接線", HouseOrder, Row);
        }
    }
}
