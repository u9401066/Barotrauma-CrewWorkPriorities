using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Exercise the real offer and cooldown guards synchronously without publishing an artificial job.</summary>
    internal static partial class Teamwork
    {
        /// <summary>Only the disposable test tanks participate. Exercise the real store of origins, claims and delivery reserve.</summary>
        internal static (bool Surplus, bool Protected, bool Local) FuelReserveProbe(Character worker, Item target, Item other)
        {
            var ours = new WorkKey(WorkKind.Job, target.ID, (int)ErrandSource.Teamwork);
            var theirs = new WorkKey(WorkKind.Job, other.ID, (int)ErrandSource.Teamwork);
            var ask = SupplyAsk.Delivery(worker, DrawNeed.Critical, 1, ours);
            bool Matches(Item i) => (i == target || i == other) && SharedFuel(i);
            if (SupplySource.Claimed(target, out _) || SupplySource.Claimed(other, out _)) { return default; }
            try
            {
                HomeScope.Record(target, HomePlace.Station);
                HomeScope.Record(other, HomePlace.Station);
                bool surplus = StationFuelAvailable(target, Matches, ask) && SupplySource.Claim(target, ours) &&
                    StationFuelAvailable(target, Matches, ask);
                bool kept = SupplySource.Claim(other, theirs) && SupplySource.Judge(target, ask) == SupplyMiss.None &&
                    !StationFuelAvailable(target, Matches, ask);
                SupplySource.Unclaim(other, theirs);
                HomeScope.Record(other, HomePlace.Sub);
                var noFloor = SupplyAsk.Delivery(worker, DrawNeed.Critical, 0, ours);
                bool local = SupplySource.Pick(Matches, noFloor, out _) == other && !StationFuelAvailable(target, Matches, noFloor);
                return (surplus, kept, local);
            }
            finally
            {
                SupplySource.Unclaim(target, ours);
                SupplySource.Unclaim(other, theirs);
                HomeScope.Forget(target);
                HomeScope.Forget(other);
            }
        }

        /// <summary>Exercise the real offer and cooldown guards synchronously without publishing an artificial job.</summary>
        internal static (bool Separate, bool Retry, bool Retained) FuelGuardProbe(Character worker, Item taken, Item spare)
        {
            string key = $"supply:fuel:probe:{taken.ID}";
            if (helpNeeds.ContainsKey(key) || cooldown.ContainsKey(key)) { return default; }
            double now = GameClock.Now;
            try
            {
                helpNeeds[key] = new HelpNeed { Key = key, Target = taken, Client = worker, Seen = now, Kind = Kind.Supply };
                bool separate = spare != null && FuelCandidate(key, taken) && !FuelCandidate(key + "other", taken) &&
                    FuelCandidate(key + "other", spare);
                // The spawned tank is held by a third party. Its simulated delivery ended before the next Act.
                var trip = new Job { Kind = Kind.Supply, Key = key, Client = worker, Target = taken, Started = now };
                cooldown[key] = now + SupplyCooldown;
                RetryLostFuel(trip, now);
                bool retry = cooldown[key] > now && cooldown[key] <= now + UpdateInterval;
                double newer = now + 1d + SupplyCooldown;
                cooldown[key] = newer;
                RetryLostFuel(trip, now);
                return (separate, retry, cooldown[key] == newer);
            }
            finally
            {
                helpNeeds.Remove(key);
                cooldown.Remove(key);
            }
        }
    }

    /// <summary>Exercise the withdrawal gate with live crew and a real carried tank. No damage to the hull is required.</summary>
    internal static partial class DevTest
    {
        private static void FuelRelayScenario(string[] parts)
        {
            if (!EmptyProductionRound() || !Prefab("weldingfueltank", out var fuel))
            {
                Log("情境 fuelrelay：限無真人沙盒，需有焊槍燃料");
                return;
            }
            bool remote = parts.Contains("remote");
            var crew = Roster.Bots.Where(c => Speech.HandoffBot(c) && Speech.CanSpeak(c) && c.Inventory != null &&
                c.CurrentHull != null && c.Submarine == Submarine.MainSub && (!remote || ChatMessage.CanUseRadio(c, out _))).ToList();
            var worker = crew.FirstOrDefault();
            if (parts.Contains("reserve"))
            {
                if (worker == null) { Check("焊料保留：有可用船員", false); return; }
                var samples = new Item[2];
                int attempt = 0;
                void Verify()
                {
                    if (samples.Any(i => i == null) && ++attempt < 12)
                    {
                        After(0.5, "fuelrelay", Verify);
                        return;
                    }
                    try
                    {
                        if (!EmptyProductionRound()) { return; }
                        if (worker.Removed || samples.Any(i => i == null || i.Removed || !Teamwork.SharedFuel(i)))
                        {
                            Check("焊料保留：兩罐測試焊料均可用", false);
                            return;
                        }
                        var result = Teamwork.FuelReserveProbe(worker, samples[0], samples[1]);
                        Check("焊料保留：兩罐留一罐，自己的認領仍可取", result.Surplus);
                        Check("焊料保留：另一罐被別人認領，取件前留下保底", result.Protected);
                        Check("焊料保留：船上有可用同類品時不再跨站取件", result.Local);
                    }
                    finally
                    {
                        foreach (var sample in samples)
                        {
                            if (sample != null && !sample.Removed) { Entity.Spawner.AddItemToRemoveQueue(sample); }
                        }
                    }
                }
                Entity.Spawner.AddItemToSpawnQueue(fuel, worker.WorldPosition, onSpawned: i => samples[0] = i);
                Entity.Spawner.AddItemToSpawnQueue(fuel, worker.WorldPosition, onSpawned: i => samples[1] = i);
                After(0.5, "fuelrelay", Verify);
                return;
            }
            var runner = crew.Skip(1).FirstOrDefault(c => !remote || Speech.HandoffHears(worker, c, ChatMessageType.Radio));
            var far = worker == null ? null : Hull.HullList.Where(h => h.Submarine == Submarine.MainSub &&
                h != worker.CurrentHull && DamageControl.MeantDry(h) && h.FireSources.Count == 0)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, worker.WorldPosition)).FirstOrDefault();
            if (far == null || runner?.AIController is not HumanAIController ai)
            {
                Check("焊料交接：有合適的兩人、空艙與所需通訊", false);
                return;
            }
            Entity.Spawner.AddItemToSpawnQueue(fuel, runner.Inventory, onSpawned: tank =>
            {
                if (!EmptyProductionRound() || !tank.IsOwnedBy(runner) || Teamwork.SharedFuel(tank))
                {
                    Check("焊料交接：身上備品不列公共庫存", false);
                    return;
                }
                var spare = ItemScan.World.FirstOrDefault(i => i != tank && !i.Removed && i.Prefab == fuel && Teamwork.SharedFuel(i));
                var guards = Teamwork.FuelGuardProbe(worker, tank, spare);
                Check("焊料交接：另一焊工避開待派的同一罐，仍可選第二罐", guards.Separate, $"待派 #{tank.ID}，另一罐 #{spare?.ID}");
                Check("焊料交接：被第三人拿走後縮短等待，不改動更新的送貨單", guards.Retry && guards.Retained);
                bool active = true, needed = true;
                var receipt = new Teamwork.FuelRecall(worker, runner, () => needed, () => active && EmptyProductionRound());
                var trip = new AIObjectiveHandOver(runner, ai.ObjectiveManager, tank, worker, Teamwork.SupplyPriority,
                    stillWanted: receipt.Continue);
                double started = GameClock.Now;
                runner.TeleportTo(far.WorldPosition);
                bool originally = receipt.Continue();
                needed = false;
                bool before = receipt.Continue();
                Log($"情境 fuelrelay：{worker.Name} 已不缺焊料，{runner.Name} 帶著 #{tank.ID}，尚未聽見仍送 {before}，測試{(remote ? "無線電" : "碰面")}");
                After(0.3, "fuelrelay", Sample);

                void Sample()
                {
                    if (!EmptyProductionRound() || worker.Removed || runner.Removed || tank.Removed)
                    {
                        active = false;
                        Check("焊料交接：人員與燃料仍在同回合", false);
                        return;
                    }
                    if (!remote) { runner.TeleportTo(worker.WorldPosition); }
                    else if (runner.CurrentHull == worker.CurrentHull ||
                        Vector2.DistanceSquared(worker.WorldPosition, runner.WorldPosition) < 350f * 350f)
                    {
                        runner.TeleportTo(far.WorldPosition);
                    }
                    bool apart = runner.CurrentHull != worker.CurrentHull && Vector2.DistanceSquared(worker.WorldPosition, runner.WorldPosition) > 300f * 300f;
                    bool proceeding = receipt.Continue();
                    if (proceeding && GameClock.Now - started < (remote ? 10d : 1.2d))
                    {
                        After(0.2, "fuelrelay", Sample);
                        return;
                    }
                    if (!proceeding) { trip.Act(0f); }
                    active = false;
                    Check(remote ? "焊料交接：遠端聽到才停，燃料留在原跑腿" : "焊料交接：未收到遠端消息，碰面重查才停，燃料未消失",
                        originally && before && remote == apart && !proceeding && trip.Abandon && !trip.HandedOver &&
                        tank.IsOwnedBy(runner) && !Teamwork.SharedFuel(tank),
                        $"相隔 {apart}，繼續 {proceeding}，原跑腿持有 #{tank.ID} {tank.IsOwnedBy(runner)}");
                }
            });
        }
    }
}
