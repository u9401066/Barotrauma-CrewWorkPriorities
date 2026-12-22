// 2.23.0 K2 (SPEC-2.23.0 §2): the station defence's round line and [CWP RESULT] fields, and invariant I13 (the order of answers
// at home, HomeResponse, <HomeFixes responseorder>). Read-only.
using Barotrauma;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence in the round report, and the order of answers at home.</summary>
    internal static partial class Outcomes
    {
        /// <summary>The 2.23.0 K2 fields: " station_alerts=n alert_to_armed_s=x dwellers_lost=n crew_lost_station=n order_inversions=n" (alert_to_armed_s −1: none measured).</summary>
        internal static string StationDefenceResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " station_alerts={0} alert_to_armed_s={1:0} dwellers_lost={2} crew_lost_station={3} order_inversions={4}",
                StationDefence.Alerts, StationDefence.AlertToArmed, StationDefence.DwellersLost, StationDefence.CrewLost,
                violated.TryGetValue(ResponseOrderMonitor.Name, out var keys) ? keys.Count : 0);

        /// <summary>
        /// I13 應變順序 (2.23.0, the table HomeResponse): at home, work of a higher row open for more than 30 s while a bot that
        /// passes its free test works on a lower row, and the board's own last prices for that very bot say the waiting work is
        /// worth more than what it holds (else the board chose, by design). It decides nothing; each pair is one red line naming both. Its cases are the open tabled offers looked at.
        /// </summary>
        private sealed class ResponseOrderMonitor : InvariantMonitor
        {
            /// <summary>The invariant's id.</summary>
            internal const string Name = "I13";

            /// <summary>"I13".</summary>
            public override string Id => Name;

            /// <summary>"應變順序".</summary>
            public override string Words => "應變順序";

            /// <summary>Since when each offer has been open without a break (the feed's own age counts blocked and held time too).</summary>
            private readonly Dictionary<WorkKey, double> openSince = new Dictionary<WorkKey, double>();
            /// <summary>Scratch: the keys open at this look, and those to forget.</summary>
            private readonly HashSet<WorkKey> open = new HashSet<WorkKey>();
            private readonly List<WorkKey> stale = new List<WorkKey>();

            /// <summary>Round start: nothing has waited.</summary>
            public override void Reset() => openSince.Clear();

            /// <summary>Every open offer of the table against the leases of the bots who could take it.</summary>
            public override int Check(double now, List<Violation> into)
            {
                if (!Fixes.HomeResponseOrder.On || HomeLoop.Stay is not (HomeMode.Docked or HomeMode.Busy))
                {
                    openSince.Clear();
                    return 0;
                }
                open.Clear();
                foreach (var entry in WorkFeed.Live())
                {
                    if (entry.State != FeedState.Open || entry.Offer.Advisory || RowOf(entry.Offer) == HomeRow.None) { continue; }
                    open.Add(entry.Offer.Key);
                    openSince.TryAdd(entry.Offer.Key, now);
                }
                stale.Clear();
                foreach (var key in openSince.Keys) { if (!open.Contains(key)) { stale.Add(key); } }
                foreach (var key in stale) { openSince.Remove(key); }
                foreach (var key in open)
                {
                    double waited = now - openSince[key];
                    if (waited <= HomeResponse.StarveLimit || !WorkFeed.TryGet(key, out var entry)) { continue; }
                    Compare(entry.Offer, waited, into);
                }
                return open.Count;
            }

            /// <summary>The bots on a lower row who could do the waiting offer.</summary>
            private void Compare(in WorkOffer waiting, double waited, List<Violation> into)
            {
                var row = RowOf(waiting);
                var need = Executor.Spec(waiting.Key.Kind)?.NeedOf?.Invoke(waiting) ?? FreeNeed.For(waiting);
                foreach (var bot in Roster.Bots)
                {
                    var lease = Leases.Of(bot);
                    if (lease == null || lease.State == LeaseState.Parked || (waiting.PinnedTo != 0 && waiting.PinnedTo != bot.ID)) { continue; }
                    var worked = RowOf(lease.Offer);
                    if (!HomeResponse.Inverted(worked, row, waited) || Roster.WhyNot(bot, need) != null) { continue; }
                    if (!WorthMore(bot, waiting.Key, lease.Key)) { continue; }
                    into.Add(new Violation(Id, $"{Id}:{waiting.Key}:{bot.ID}",
                        $"應變順序：「{waiting.Label}」（{(int)row} {HomeResponse.Words(row)}）等了 {waited:0} 秒，{bot.Name} 卻在做「{lease.Offer.Label}」（{(int)worked} {HomeResponse.Words(worked)}）",
                        waiting.Class, Audit.Mechanism.Clearing));
                }
            }

            /// <summary>In the board's last solve the bot's cell for <paramref name="waiting"/> beat the one for what it holds: a higher layer, or more in the same one.</summary>
            private static bool WorthMore(Character bot, WorkKey waiting, WorkKey held)
            {
                if (!WorkBoard.LastCells.TryGetValue((bot.ID, waiting), out var w) || !WorkBoard.LastCells.TryGetValue((bot.ID, held), out var h)) { return false; }
                if (w.Block != null || h.Block != null) { return false; }
                return w.Layer != h.Layer ? w.Layer < h.Layer : w.Total > h.Total;
            }

            /// <summary>
            /// The row an offer belongs to (None: not in the table: a player's delivery, a watch, a gun with nothing to shoot, a
            /// suit, someone's own pockets). A Job goes by its source; one with no row of its own by its class.
            /// </summary>
            private static HomeRow RowOf(in WorkOffer o)
            {
                switch (o.Key.Kind)
                {
                    case WorkKind.Treat:
                    case WorkKind.Carry:
                    case WorkKind.Help:
                    case WorkKind.Extract:
                        return o.Class == WorkClass.Life ? HomeRow.LifeNow : HomeRow.WoundedWait;
                    case WorkKind.Boarding: return HomeRow.LifeNow;
                    case WorkKind.Cover: return HomeRow.Intruders;
                    case WorkKind.FireTeam: return HomeRow.Fire;
                    case WorkKind.DoorJob: return o.Class <= WorkClass.Ship ? HomeRow.Breach : HomeRow.None;
                    case WorkKind.Fuel: return o.Class <= WorkClass.Ship ? HomeRow.ReactorAir : HomeRow.None;
                    case WorkKind.DamageDuty: return DutyRow((Dispatch.Duty)WorkKey.Family(o.Key.Sub));
                    case WorkKind.Restock:
                        return HomeTasks.Of(o.Key) switch
                        {
                            HomeTask.Tidy or HomeTask.Decon => HomeRow.Tidying,
                            HomeTask.Clean => HomeRow.Dirt,
                            HomeTask.Wire => HomeRow.Power,
                            _ => HomeRow.Stock,
                        };
                    case WorkKind.Job: return JobRow((ErrandSource)o.Key.Sub, o.Class);
                    default: return HomeRow.None;
                }
            }

            /// <summary>A damage-control duty's row.</summary>
            private static HomeRow DutyRow(Dispatch.Duty duty) => duty switch
            {
                Dispatch.Duty.Seal or Dispatch.Duty.Pumps => HomeRow.Breach,
                Dispatch.Duty.Power or Dispatch.Duty.Air => HomeRow.ReactorAir,
                Dispatch.Duty.PowerFeed => HomeRow.Power,
                Dispatch.Duty.Device => HomeRow.Devices,
                _ => HomeRow.None,
            };

            /// <summary>A board job's row by its source.</summary>
            private static HomeRow JobRow(ErrandSource source, WorkClass cls)
            {
                switch (source)
                {
                    case ErrandSource.Refuel: return cls <= WorkClass.Ship ? HomeRow.ReactorAir : HomeRow.Stock;
                    case ErrandSource.PowerRepair:
                    case ErrandSource.BatteryCharge: return HomeRow.Power;
                    case ErrandSource.OutsideWeld: return HomeRow.Breach;
                    case ErrandSource.StationWounded:
                    case ErrandSource.OutsideRescue:
                    case ErrandSource.BuddyAid: return HomeRow.LifeNow;
                    case ErrandSource.CareFollowUp:
                    case ErrandSource.Surgery:
                    case ErrandSource.SurgeryClose: return cls == WorkClass.Life ? HomeRow.LifeNow : HomeRow.WoundedWait;
                    case ErrandSource.NestBurn:
                    case ErrandSource.NestGuard: return HomeRow.Nests;
                    case ErrandSource.Overhaul:
                    case ErrandSource.UpkeepRound: return HomeRow.Devices;
                    case ErrandSource.Restock:
                    case ErrandSource.StockMove:
                    case ErrandSource.StockCraft:
                    case ErrandSource.Clearing:
                    case ErrandSource.AmmoKeeper:
                    case ErrandSource.TurretAmmo: return HomeRow.Stock;
                    case ErrandSource.BulkHaul:
                    case ErrandSource.StorageMove:
                    case ErrandSource.CarryBack:
                    case ErrandSource.EmptiesTrip:
                    case ErrandSource.FloorSweep: return HomeRow.Tidying;
                }
                return HomeRow.None;
            }
        }
    }
}
