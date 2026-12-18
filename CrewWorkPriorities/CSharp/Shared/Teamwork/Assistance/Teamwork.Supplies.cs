using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Things brought to whoever needs them: tools, tanks, medicine, ammunition; what lies in the way moved. At home (2.20.6)
    /// the one in need may be in our station while it is home; the spare is the sub's, and only for a flagged need with none
    /// left aboard our station's (<see cref="StationSpare"/>).
    /// </summary>
    internal static partial class Teamwork
    {
        /// <summary>
        /// From <see cref="SelfRescue"/>: <paramref name="stuck"/> can't carry off <paramref name="item"/> lying in its way.
        /// The nearest free crewmate with both hands free comes and does it. Returns what was started, or null.
        /// </summary>
        internal static string RequestClear(Character stuck, Item item)
        {
            if (!Settings.Enabled || !Settings.ClearPath || item == null || !Config.IsAuthority) { return null; }
            double now = Timing.TotalTime;
            string key = $"clear:{item.ID}";
            if (Busy(key, now)) { return $"{item.Name} 擋路，已經請人來搬"; }
            // 2.22.8 (K4, helpboard): the board picks who carries it off (Teamwork.Help.cs).
            if (HelpOnBoard)
            {
                return OfferHelp(Kind.ClearPath, key, stuck, item, FloorSweep.Settings.Priority + 1f, ClearCooldown, item.Name, $"卡在 {Room(stuck)}，自己搬不動 {item.Name}",
                    c => WorldState.HasHands(c, both: true), now) ? $"自己搬不動 {item.Name}（手上有東西或放不下）→ 請人來搬開（工作板）" : null;
            }
            var helper = PickHelper(item.WorldPosition, FloorSweep.Settings.Priority + 1f, c => WorldState.HasHands(c, both: true), except: stuck);
            if (helper == null) { return null; }
            string started = FloorSweep.Clear(helper, item, now);
            if (started == null) { return null; }
            cooldown[key] = now + ClearCooldown;
            clearRequests++;
            Log.Line($"[CWP 協作] 清路：{stuck.Name} 卡在 {Room(stuck)}，自己搬不動 {item.Name} → {helper.Name} 來搬開", Color.LightBlue);
            Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{stuck.DisplayName}，擋路的{item.Name}我來搬。", $"cwpclear{item.ID}", 60f, fresh: true);
            return $"自己搬不動 {item.Name}（手上有東西或放不下）→ 請 {helper.Name} 來搬開";
        }

        private static readonly System.Collections.Generic.Dictionary<string, double> batteryAsked = new System.Collections.Generic.Dictionary<string, double>();
        private const double BatteryAskEvery = 5.0;

        /// <summary>
        /// From <see cref="HealthScanner"/> (2.21.1, before from Recharge): a scanner carried by a busy caregiver, or by a
        /// player, needs a charged cell. An idle crewmate (assistants first, nobody busy with anything at
        /// <paramref name="priority"/> or more) brings one, so the medic doesn't walk to the charging dock. True while one
        /// is on its way or just started.
        /// </summary>
        internal static bool RequestBattery(Character client, Item gear, Func<Item, bool> fresh, float priority)
        {
            if (!Settings.Enabled || !Settings.Supply || !Config.IsAuthority || client == null || gear == null) { return false; }
            string key = $"battery:{gear.ID}";
            if (jobs.Any(j => j.Key == key)) { return true; }
            // Asked from every restock pass: the search through the sub at most every few seconds.
            double now = Timing.TotalTime;
            if (batteryAsked.TryGetValue(key, out double next) && now < next) { return HelpOnBoard && HelpWanted(key); }
            if (batteryAsked.Count > 64) { batteryAsked.Clear(); }
            batteryAsked[key] = now + BatteryAskEvery;
            // 2.22.8 (K4, helpboard): the need goes to the board; "on its way" while it waits for a helper there.
            if (HelpOnBoard)
            {
                TrySupply(client, key, fresh, "充飽的電池", $"{gear.Name}沒電了", now, Kind.Supply, SupplyCooldown, priority, assistantsFirst: true);
                return HelpWanted(key);
            }
            return TrySupply(client, key, fresh, "充飽的電池", $"{gear.Name}沒電了", now, Kind.Supply, SupplyCooldown, priority, assistantsFirst: true);
        }

        /// <summary>Seconds since a crewmate set out with a cell for this gear (<see cref="RequestBattery"/>); negative: nobody is on the way.</summary>
        internal static double BatteryUnderway(Item gear)
        {
            if (gear == null) { return -1.0; }
            string key = $"battery:{gear.ID}";
            var job = jobs.FirstOrDefault(j => j.Key == key);
            return job == null ? -1.0 : Timing.TotalTime - job.Started;
        }

        // ---------------- 醫療補給 ----------------

        private static bool NeedsCare(Character p) =>
            !p.Removed && !p.IsDead && p.IsHuman && (p.Vitality < p.MaxVitality * PatientVitality || p.Bleeding > PatientBleeding);

        private static void ScanMedic(Submarine mainSub, double now)
        {
            // The crew and whoever the crew treats (2.20.7: the station's dwellers too, Passengers.TreatedNow).
            var patients = Character.CharacterList.Where(p => (Patients.IsCrew(p) || Passengers.TreatedNow(p)) && HomeScope.IsAtHome(p) && NeedsCare(p)).ToList();
            if (patients.Count == 0) { return; }
            foreach (var medic in Caregivers())
            {
                if (!Config.IsManagedBot(medic) || !HomeScope.IsAtHome(medic) || medic.Inventory == null || IsHelper(medic)) { continue; }
                // The medic hurt as well doesn't count itself; somebody else must need it.
                if (!patients.Any(p => p != medic)) { continue; }
                // A banned item (medical.xml <Ban>, 2.20.5) is no medicine: neither what the medic carries nor what is brought.
                if (Carries(medic, i => ItemCatalog.Of(i)?.IsMedicine == true && i.Condition > 0f && !ItemBans.Banned(i.Prefab))) { continue; }
                if (TrySupply(medic, $"medic:{medic.ID}", i => ItemCatalog.Of(i) is ItemFacts info && info.IsMedicine && i.Condition > 0f && Treating(info) && !ItemBans.Banned(i.Prefab),
                    "醫療用品", "身上沒有藥了，傷患還在等", now, Kind.MedicSupply, MedicCooldown, need: DrawNeed.Rescue)) { return; }
            }
        }

        /// <summary>Medicine for the usual wounds (bleeding, injuries, burns), not an antidote nobody needs.</summary>
        private static bool Treating(ItemFacts info) =>
            info.Treats.TryGetValue("bleeding".ToIdentifier(), out float b) && b > 0f ||
            info.Treats.TryGetValue("damage".ToIdentifier(), out float d) && d > 0f ||
            info.Treats.TryGetValue("burn".ToIdentifier(), out float u) && u > 0f;

        // ---------------- 送彈匣 ----------------

        private static void ScanAmmo(Submarine mainSub, double now)
        {
            foreach (var fighter in Character.CharacterList)
            {
                if (!fighter.IsBot || !Config.IsManagedBot(fighter) || !WorldState.IsAvailable(fighter) || !HomeScope.IsAtHome(fighter)) { continue; }
                if (fighter.AIController is not HumanAIController ai || ai.ObjectiveManager.CurrentObjective is not AIObjectiveCombat || IsHelper(fighter)) { continue; }
                var weapon = fighter.HeldItems.FirstOrDefault(Weapons.IsWeapon);
                var info = Weapons.Get(weapon);
                if (weapon == null || info == null || info.Ammo.Length == 0) { continue; }
                if (Armory.LoadedAmmo(weapon, info) > 0f || Armory.SpareAmmo(fighter, info) > 0f) { continue; }
                if (TrySupply(fighter, $"ammo:{fighter.ID}", i => Weapons.IsUsableAmmoFor(i, info) && !Armory.InsideWeapon(i),
                    $"{weapon.Name} 的彈藥", $"{weapon.Name}打空了", now, Kind.AmmoShare, AmmoCooldown, need: WorldState.Boarded ? DrawNeed.Critical : DrawNeed.Normal)) { return; }
            }
        }

        // ---------------- 送料 ----------------

        private static void ScanSupply(Submarine mainSub, double now)
        {
            foreach (var worker in Character.CharacterList)
            {
                if (!worker.IsBot || !Config.IsManagedBot(worker) || !WorldState.IsAvailable(worker) || !HomeScope.IsAtHome(worker)) { continue; }
                if (worker.AIController is not HumanAIController ai || worker.Inventory == null || IsHelper(worker)) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current is AIObjectiveFixLeaks && WeldingFuelLow(worker, out float fuel))
                {
                    if (TrySupply(worker, $"supply:fuel:{worker.ID}", i => ItemCatalog.Of(i)?.WeldingFuel == true && i.ConditionPercentage >= 50f,
                        $"焊槍燃料（剩 {fuel:0}%）", "焊槍快沒燃料了", now, need: DrawNeed.Critical, reserve: HomeScope.Settings.ReserveFuel)) { return; }
                }
                if (current != null && current is not AIObjectiveIdle && current is not AIObjectiveFindDivingGear && current is not AIObjectiveFindSafety &&
                    worker.AnimController.HeadInWater && DivingGear.WornDivingGear(worker, out float tank) != null && tank < LowTank && !Carries(worker, i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= 50f && !DivingGear.IsDivingGear(i.Container)))
                {
                    if (TrySupply(worker, $"supply:tank:{worker.ID}", i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= 80f && !DivingGear.IsDivingGear(i.Container),
                        $"氧氣瓶（剩 {tank:0}%）", "氧氣快沒了", now, need: DrawNeed.Critical, reserve: HomeScope.Settings.ReserveOxygen)) { return; }
                }
            }
        }

        private static bool WeldingFuelLow(Character worker, out float fuel)
        {
            fuel = 100f;
            var tool = worker.HeldItems.FirstOrDefault(i => i.HasTag("weldingequipment".ToIdentifier()));
            if (tool?.OwnInventory == null) { return false; }
            var tank = tool.OwnInventory.AllItems.FirstOrDefault(i => ItemCatalog.Of(i)?.WeldingFuel == true);
            fuel = tank?.ConditionPercentage ?? 0f;
            if (fuel > LowFuel) { return false; }
            return !Carries(worker, i => ItemCatalog.Of(i)?.WeldingFuel == true && i.Container != tool && i.ConditionPercentage > 10f);
        }

        private static bool Carries(Character c, Func<Item, bool> match) => c.Inventory.FindItem(i => match(i), recursive: true) != null;

        /// <summary>
        /// None aboard: our station's spare nearest to the worker, while the station is joined and only for a flagged need
        /// (<see cref="HomeScope.MayDraw"/>: a rescue even from its reserve, a critical need above <paramref name="reserve"/>).
        /// The helper fetches that very item, so it walks across the dock for it.
        /// </summary>
        private static Item StationSpare(Character worker, Func<Item, bool> match, DrawNeed need, int reserve)
        {
            if (need == DrawNeed.Normal || HomeScope.Station == null || !HomeScope.Joined) { return null; }
            // Stored or loose only: never the tank burning in the station's dispenser, nor one in someone's mask.
            var spares = Item.ItemList.Where(i => !i.Removed && !i.Illegitimate && i.Submarine == HomeScope.Station && i.CurrentHull != null &&
                i.GetRootInventoryOwner() is not Character && Storage.HoldsSpares(i.Container) && match(i)).ToList();
            int left = spares.Count(i => HomeScope.Origin(i, quiet: true) == HomePlace.Station);
            return spares.Where(i => Loadout.IsRestockSource(i, worker, need, HomePlace.Sub, left, reserve, false))
                .OrderBy(i => Distance(i.WorldPosition, worker.WorldPosition)).FirstOrDefault();
        }

        /// <summary>
        /// The spare nearest to <paramref name="worker"/> that nobody holds (not mission cargo); none aboard: our station's,
        /// only for a flagged need (<see cref="StationSpare"/>). Also the CPR runner's life-saver (Teamwork.LifeSaver).
        /// </summary>
        private static Item NearestSpare(Character worker, Func<Item, bool> match, DrawNeed need, int reserve)
        {
            Item spare = null;
            float best = float.MaxValue;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Illegitimate || !WorldState.IsCrewSub(item.Submarine) || item.CurrentHull == null || !match(item)) { continue; }
                if (item.GetRootInventoryOwner() is Character || !Loadout.IsRestockSource(item, worker)) { continue; }
                float d = Distance(item.WorldPosition, worker.WorldPosition);
                if (d < best)
                {
                    best = d;
                    spare = item;
                }
            }
            return spare ?? StationSpare(worker, match, need, reserve);
        }

        private static bool TrySupply(Character worker, string key, Func<Item, bool> match, string what, string because, double now,
            Kind kind = Kind.Supply, double hold = SupplyCooldown, float priority = float.NaN, bool assistantsFirst = false, DrawNeed need = DrawNeed.Normal, int reserve = 0)
        {
            float rank = float.IsNaN(priority) ? SupplyPriority : priority;
            if (Busy(key, now)) { return false; }
            var spare = NearestSpare(worker, match, need, reserve);
            if (spare == null) { return false; }
            // 2.22.8 (K4, helpboard): a non-medical delivery is a board job (Teamwork.Help.cs); the scan goes on (false).
            if (HelpOnBoard && kind != Kind.MedicSupply)
            {
                OfferHelp(kind, key, worker, spare, rank, hold, what, because, c => !Carries(c, i => i == spare) && spare.IsInteractable(c), now);
                return false;
            }
            // Assistants first (half the distance), for chores a medic shouldn't walk for (a scanner's battery).
            Func<Character, float> cost = assistantsFirst ? c => Distance(c.WorldPosition, spare.WorldPosition) * (Speech.IsJob(c, "assistant") ? 0.5f : 1f) : null;
            var helper = PickHelper(spare.WorldPosition, rank, c => !Carries(c, i => i == spare) && spare.IsInteractable(c), cost, except: worker);
            if (helper == null) { return false; }
            var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
            var objective = new AIObjectiveHandOver(helper, manager, spare, worker, rank);
            Start(kind, key, helper, worker, spare, objective, what, hold, now);
            Log.Line($"[CWP 協作] {KindNames[(int)kind]}：{worker.Name} {because}（{Room(worker)}）→ {helper.Name} 拿 {spare.Name} 送過去", Color.LightBlue);
            Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{worker.DisplayName}，{because}，我拿{spare.Name}過去給你，你繼續做。", $"cwpsupply{worker.ID}", 60f, fresh: true);
            return true;
        }
    }
}
