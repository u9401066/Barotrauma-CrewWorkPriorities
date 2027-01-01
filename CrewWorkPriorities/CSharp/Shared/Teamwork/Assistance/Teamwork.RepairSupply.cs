using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Fuel for an active welder. A runner learns a job ended by hearing the welder or meeting them.</summary>
    internal static partial class Teamwork
    {
        private static bool FitsWelder(Item tool, Item tank, float minimum) =>
            tank != null && !tank.Removed && tank.ConditionPercentage >= minimum && ItemCatalog.Of(tank)?.WeldingFuel == true &&
            !Loadout.WrongTank(tool, tank) && tool?.GetComponent<ItemContainer>() is ItemContainer socket &&
            socket.CanBeContained(tank) && socket.ShouldBeContained(tank, out _);

        /// <summary>Do not drain another tool, a protected kit, sale stock or a player's open container.</summary>
        internal static bool SharedFuel(Item item) =>
            item != null && !item.Removed && item.GetRootInventoryOwner() is not Character &&
            !HomeScope.NotOurs(item) && (item.Container == null || Storage.MayTakeFrom(item.Container)) &&
            item.Container?.GetComponent<RepairTool>() == null && !DivingGear.IsDivingGear(item.Container) &&
            !Storage.InMovingCrate(item) && !Item.DeconstructItems.Contains(item) && !Storage.InSalePile(item) &&
            TakeGate.Judge(item) == PlayerFirstVerdict.Free;

        /// <summary>Until a grant claims a tank, another welder can already look for a different copy.</summary>
        private static bool FuelCandidate(string key, Item tank)
        {
            if (!HelpOnBoard) { return true; }
            foreach (var other in helpNeeds.Values)
            {
                if (other.Target == tank && other.Key != key) { return false; }
            }
            return true;
        }

        /// <summary>A vanished tank can end HandOver before its next Act. Shorten only this failed trip's own hold.</summary>
        private static void RetryLostFuel(Job trip, double now)
        {
            if (!trip.Key.StartsWith("supply:fuel:", StringComparison.Ordinal) ||
                !cooldown.TryGetValue(trip.Key, out double until) || until != trip.Started + SupplyCooldown ||
                until <= now || jobs.Any(j => j.Key == trip.Key || j.Target == trip.Target)) { return; }
            var tank = trip.Target;
            if (tank != null && !tank.Removed && tank.ConditionPercentage >= 50f)
            {
                var owner = tank.GetRootInventoryOwner();
                if (owner == trip.Client || owner == trip.Helper) { return; }
                if (SharedFuel(tank) && (trip.Helper == null || trip.Helper.Removed || tank.HasAccess(trip.Helper)) &&
                    SupplySource.Judge(tank, SupplyAsk.Delivery(trip.Client, DrawNeed.Critical, HomeScope.Settings.ReserveFuel,
                        new WorkKey(WorkKind.Job, tank.ID, (int)ErrandSource.Teamwork))) == SupplyMiss.None) { return; }
            }
            if (tank != null) { SupplySource.Unclaim(tank, new WorkKey(WorkKind.Job, tank.ID, (int)ErrandSource.Teamwork)); }
            // The next ordinary scan picks a new spare if the welder still needs one. Do not extend a shorter wait.
            cooldown[trip.Key] = Math.Min(until, now + UpdateInterval);
        }

        /// <summary>Use the same ownership as SupplySource.Facts, including stock kept in a nested kit.</summary>
        private static bool StationFuel(Item tank)
        {
            var origin = HomeScope.Origin(tank, quiet: true);
            return origin == HomePlace.Station || (origin == HomePlace.Away &&
                HomeScope.PlaceOf(tank.Submarine ?? tank.GetRootInventoryOwner()?.Submarine) == HomePlace.Station);
        }

        /// <summary>Judge alone cannot see the reserve or a new local spare. Pick counts only usable, unclaimed copies.
        /// A different nearest station tank need not displace the one already chosen.</summary>
        private static bool StationFuelAvailable(Item tank, Func<Item, bool> match, in SupplyAsk ask)
        {
            if (!match(tank)) { return false; }
            var chosen = SupplySource.Pick(match, ask, out _);
            return chosen != null && StationFuel(chosen);
        }

        /// <summary>Shared by the board and the older direct path. A claim concerns this particular tank.</summary>
        private static Func<bool> FuelDelivery(string key, Character helper, Character worker, Item tank, WorkKey claim)
        {
            if (!key.StartsWith("supply:fuel:", StringComparison.Ordinal)) { return null; }
            Item welder = null;
            bool Requested()
            {
                if (!SealGuard.Sealing(worker) || !WeldingFuelLow(worker, out _, out var tool) || !FitsWelder(tool, tank, 50f)) { return false; }
                welder ??= tool; // Keep the originally requested fit even if a distant worker later puts the tool away.
                return true;
            }
            bool Active() => jobs.Any(j => j.Key == key && j.Target == tank && j.Helper == helper && j.Client == worker &&
                !j.Lapsed && j.Objective is AIObjectiveHandOver { Done: false, Abandon: false } &&
                (helper.AIController as HumanAIController)?.ObjectiveManager?.Objectives.Contains(j.Objective) == true);
            var recall = new FuelRecall(worker, helper, Requested, Active);
            bool granted = false, station = false, atShelf = false;
            bool Eligible(Item i) => FitsWelder(welder, i, 50f) && SharedFuel(i) && FuelCandidate(key, i);
            double nextSourceCheck = 0d;
            return () =>
            {
                if (!Settings.Enabled || !Settings.Supply || !Config.IsManagedBot(helper) || !Config.IsManagedBot(worker) ||
                    worker.Inventory == null || tank.Removed || tank.ConditionPercentage < 50f) { return false; }
                var owner = tank.GetRootInventoryOwner();
                if (owner == worker) { return true; }
                if (!granted && (Facts.Unavailable(helper) || Facts.Reserved(worker) || !Requested())) { return false; }
                if (owner != helper)
                {
                    if (owner is Character || TakeGate.IsKept(tank)) { return false; }
                    // Recheck station stock just before claiming and on entering pickup range, even within the
                    // half-second access throttle. Never repeat a stock walk every frame or while travelling.
                    if (!granted || GameClock.Now >= nextSourceCheck ||
                        (station && !atShelf && helper.CanInteractWith(tank.RootContainer ?? tank)))
                    {
                        nextSourceCheck = GameClock.Now + 0.5;
                        var ask = SupplyAsk.Delivery(worker, DrawNeed.Critical, HomeScope.Settings.ReserveFuel, claim);
                        if (!SharedFuel(tank) || !tank.HasAccess(helper) || SupplySource.Judge(tank, ask) != SupplyMiss.None) { return false; }
                        station = StationFuel(tank);
                        atShelf = granted && station && helper.CanInteractWith(tank.RootContainer ?? tank);
                        if (station && (!granted || atShelf) && !StationFuelAvailable(tank, Eligible, ask))
                        {
                            if (granted && Active())
                            {
                                SupplySource.Unclaim(tank, claim);
                                cooldown.Remove(key);
                            }
                            return false;
                        }
                    }
                }
                if (!granted) { granted = true; return true; }
                if (recall.Continue()) { return true; }
                // Stopping the old run must not silence a new leak for the full delivery cooldown.
                if (Active()) { cooldown.Remove(key); }
                return false;
            };
        }

        /// <summary>The worker can withdraw a request remotely. A missed call must not stop a distant runner.</summary>
        internal sealed class FuelRecall
        {
            private readonly Character worker, runner;
            private readonly Func<bool> needed, active;
            private bool notified, heard;
            private double nextCheck;
            private double clearSince = double.NaN;

            internal FuelRecall(Character worker, Character runner, Func<bool> needed, Func<bool> active)
            {
                this.worker = worker;
                this.runner = runner;
                this.needed = needed;
                this.active = active;
            }

            internal bool Continue()
            {
                if (heard) { return false; }
                // Match the actual handover reach, including two people facing each other across an open door.
                bool met = Vector2.DistanceSquared(worker.WorldPosition, runner.WorldPosition) < AIObjectiveHandOver.HandRange * AIObjectiveHandOver.HandRange &&
                    runner.CanSeeTarget(worker);
                double now = GameClock.Now;
                if (!met && now < nextCheck) { return true; }
                nextCheck = now + 0.5;
                if (needed()) { clearSince = double.NaN; return true; }
                if (met)
                {
                    if (!notified && active() && Speech.HandoffNear(worker, runner))
                    {
                        Speech.Say(worker, Talk.Help, Topic.Teamwork,
                            Lines.Get("teamwork.fuel.stop", "[runner]，我這裡不用再送焊槍燃料了！", ("runner", runner.DisplayName)),
                            $"cwpfuelstop{worker.ID}", 15f, type: Barotrauma.Networking.ChatMessageType.Default, fresh: true);
                    }
                    return false;
                }
                // Briefly lowering a tool is normal. Never withdraw the delivery just for switching hands.
                if (double.IsNaN(clearSince)) { clearSince = now; }
                if (notified || now - clearSince < 1.5 || !active() || !Speech.CanSpeak(worker)) { return true; }
                notified = Speech.TryHandoff(worker, runner, Topic.Teamwork,
                    Lines.Get("teamwork.fuel.stop", "[runner]，我這裡不用再送焊槍燃料了！", ("runner", runner.DisplayName)),
                    $"cwpfuelstop{worker.ID}", StillClear, Received,
                    Lines.Get("teamwork.fuel.relay", "[runner]，[worker]說不用再送焊槍燃料了！",
                        ("runner", runner.DisplayName), ("worker", worker.DisplayName)));
                return !heard;
            }

            private bool StillClear() => !heard && active() && worker.Inventory != null && !needed();

            private void Received()
            {
                if (!StillClear()) { return; }
                heard = true;
                Speech.Say(runner, Talk.Report, Topic.Teamwork, Lines.Get("teamwork.fuel.ack",
                    "收到，[worker]，我不送燃料了。", ("worker", worker.DisplayName)), $"cwpfuelack{worker.ID}", 15f, fresh: true);
            }
        }
    }
}
