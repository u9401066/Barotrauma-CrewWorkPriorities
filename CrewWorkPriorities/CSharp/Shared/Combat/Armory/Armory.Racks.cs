// 2.25.0 (W1): the heavy weapons in the cabinets are kept loaded in the calm, so that one drawn in an alarm shoots at once (the
// spare rounds are a second trip). One shared board job at a time (ErrandSource.RackLoad): the best unloaded weapon that has
// rounds aboard; at most one loaded weapon per armed crew member. Rest layer, the sidearm trips' priority. Wiring: published
// from Armory.Publish (App/BoardKinds.Logistics), no App edit.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The armory's readiness: loaded heavy weapons in the cabinets.</summary>
    internal static partial class Armory
    {
        /// <summary>The cabinets are looked over this often, and a weapon nobody could load is left alone this long (s).</summary>
        private const double RackEvery = 15.0, RackRetry = 300.0;
        /// <summary>A loading job's own limit (s).</summary>
        private const float RackLimit = 90f;

        private static ref double nextRack => ref Mine.nextRack;
        private static ref Item rackWeapon => ref Mine.rackWeapon;
        private static ref Item rackRounds => ref Mine.rackRounds;
        private static ref BoardJob rackJob => ref Mine.rackJob;
        private static ref AIObjectiveLoadRack rackTrip => ref Mine.rackTrip;
        private static Dictionary<Item, double> rackFailed => Mine.rackFailed;
        /// <summary>Heavy weapons in the cabinets, those loaded, and those loaded by this job this round.</summary>
        private static ref int racked => ref Mine.racked;
        private static ref int rackLoaded => ref Mine.rackLoaded;
        private static ref int rackDone => ref Mine.rackDone;

        private static string RackText() => $"重火力 {racked} 把（上膛 {rackLoaded}）";

        /// <summary>Counts the heavy weapons in the cabinets and picks the best one to load.</summary>
        private static void LookOverRacks(double now)
        {
            racked = rackLoaded = 0;
            rackWeapon = rackRounds = null;
            int crew = Character.CharacterList.Count(c => Sidearm.ArmOf(c) != null && !c.IsDead);
            var empty = new List<(Item Weapon, WeaponInfo Info)>();
            foreach (var weapon in LooseWeapons(now))
            {
                if (!IsLoose(weapon) || Promised(weapon) || Sidearm.Reserved(weapon) || Weapons.Get(weapon) is not { Tier: WeaponTier.Heavy } info) { continue; }
                racked++;
                if (info.Ammo.Length == 0 || LoadedAmmo(weapon, info) > 0f) { rackLoaded++; }
                else if (weapon.Container != null && weapon.OwnInventory != null && !(rackFailed.TryGetValue(weapon, out double until) && now < until)) { empty.Add((weapon, info)); }
            }
            if (rackLoaded >= crew) { return; }
            foreach (var (weapon, info) in empty.OrderByDescending(e => e.Info.Score))
            {
                Item best = null;
                foreach (var ammo in AmmoAboard(info, now))
                {
                    if (best != null && ammo.ConditionPercentage <= best.ConditionPercentage) { continue; }
                    if (!RackRounds(ammo, info) || !weapon.OwnInventory.CanBePut(ammo)) { continue; }
                    // A full magazine behind a lock must not hide the next one a volunteer can actually fetch.
                    if (Character.CharacterList.Any(c => Config.IsManagedBot(c) && MayRack(weapon, ammo, c))) { best = ammo; }
                }
                if (best == null) { continue; }
                rackWeapon = weapon;
                rackRounds = best;
                return;
            }
        }

        /// <summary>
        /// 2.25.0: rounds this job may use at all: aboard our own sub (the list has every item there is: the station's, a foreign
        /// outpost's, a wreck's), and nothing a player has just made or put there.
        /// </summary>
        private static bool RackRounds(Item ammo, WeaponInfo info) =>
            Weapons.IsUsableAmmoFor(ammo, info) && ammo.GetRootInventoryOwner() is not Character && WorldState.IsCrewSub(ammo.Submarine) &&
            !InsideWeapon(ammo) && FreeOfTrip(ammo) && PlayersLeaveIt(ammo, laidDown: false);

        /// <summary>The bot can open both cabinets, and the rounds are the sub's own to take (not stolen, not the station's).</summary>
        private static bool MayRack(Item weapon, Item ammo, Character bot) => !IsLocked(weapon, bot) && !IsLocked(ammo, bot) && Loadout.IsRestockSource(ammo, bot);

        /// <summary>
        /// The calm: the armory is closed, or open only for a bot under an order to fight (2.25.0: one standing order kept the
        /// racks empty all round).
        /// </summary>
        private static bool RackTime => Sidearm.Tiers && cause is DrawCause.None or DrawCause.Order && ShipMode.Gate(ShipGate.Sidearm);

        /// <summary>Once a second (from <see cref="Publish"/>): the loading job, in the calm.</summary>
        private static void PublishRacks(double now)
        {
            if (!RackTime) { return; }
            bool running = rackTrip != null && !rackTrip.IsCompleted && !rackTrip.Abandon;
            if (!running && Cadence.Due(ref nextRack, now, RackEvery)) { LookOverRacks(now); }
            if (rackWeapon == null) { return; }
            var job = rackJob ??= new BoardJob
            {
                Appraise = (bot, offer) => AppraiseRack(bot),
                Can = bot => rackWeapon != null && !IsLocked(rackWeapon, bot),
                Act = ActRack,
                Wanted = () => RackTime && rackWeapon != null,
                Ended = (lease, end, why) => EndRack(lease.Bot, why),
                Group = BoardGroup,
                Closed = ChoreBoard.Counted,
            };
            var key = new WorkKey(WorkKind.Job, rackWeapon.ID, (int)ErrandSource.RackLoad);
            job.Offer = new WorkOffer(key, $"上膛：{rackWeapon.Name}", "Armory", LeaseRules.ClassValue(WorkClass.Support), siteHull: (rackWeapon.RootContainer ?? rackWeapon).CurrentHull?.ID ?? 0,
                cls: WorkClass.Support, ttl: 3f, stake: ChoreBoard.Rest(Sidearm.Settings.Priority));
            job.About = rackRounds; // 2.25.0: other rounds are another try
            BoardJobs.Publish(job);
        }

        /// <summary>A bot on our sub that can open both cabinets: the walk to the rounds, then to the weapon.</summary>
        private static Appraisal AppraiseRack(Character bot)
        {
            if (rackWeapon == null || !ChoreBoard.Able(bot) || !Loadout.OnOwnSub(bot)) { return Appraisal.Blocked("不能去"); }
            if (rackTrip == null && !RackRounds(rackRounds, Weapons.Get(rackWeapon))) { return Appraisal.Blocked("彈藥已經有人用了"); }
            if (IsLocked(rackWeapon, bot) || (!rackRounds.IsOwnedBy(bot) && !MayRack(rackWeapon, rackRounds, bot))) { return Appraisal.Blocked("打不開那個櫃子，或彈藥不是船上的"); }
            if (bot.Inventory is not CharacterInventory inv || !inv.IsAnySlotAvailable(rackRounds)) { return Appraisal.Blocked("背包沒有空位"); }
            return ChoreBoard.Trip(bot, (rackRounds.RootContainer ?? rackRounds).CurrentHull, (rackWeapon.RootContainer ?? rackWeapon).CurrentHull, WorkClass.Support, rackRounds.ID);
        }

        private static Actuation ActRack(BoardLease lease)
        {
            var bot = lease.Bot;
            if (rackWeapon == null || !IsLoose(rackWeapon) || Promised(rackWeapon) || Sidearm.Reserved(rackWeapon) ||
                !RackRounds(rackRounds, Weapons.Get(rackWeapon)) || rackWeapon.OwnInventory?.CanBePut(rackRounds) != true ||
                !MayRack(rackWeapon, rackRounds, bot) || ManagerOf(bot) is not AIObjectiveManager manager) { return null; }
            var trip = new AIObjectiveLoadRack(bot, manager, rackWeapon, rackRounds);
            if (!Executor.Trips.Add(manager, trip, new TripInfo(GearKind.Stock, $"上膛{rackWeapon.Name}", Sidearm.Settings.Priority, Cond.Peace))) { return null; }
            rackTrip = trip;
            supplyCache.Clear();
            Log.Detail(LogArea.Combat, $"[CWP 軍械] {bot.Name} 去把 {rackWeapon.Name} 上膛（{rackRounds.Name}；{RackText()}）", Color.LightBlue);
            return ChoreBoard.Bound(trip, RackLimit);
        }

        private static void EndRack(Character bot, string why)
        {
            var trip = rackTrip;
            rackTrip = null;
            if (trip == null || rackWeapon == null) { return; }
            if (trip.IsCompleted)
            {
                rackDone++;
                Log.Detail(LogArea.Combat, $"[CWP 軍械] {bot?.Name}：{rackWeapon.Name} 上膛了", Color.LightGreen);
            }
            else if (trip.Failure != null)
            {
                rackFailed[rackWeapon] = GameClock.Now + RackRetry;
                Log.Detail(LogArea.Combat, $"[CWP 軍械] {bot?.Name}：{rackWeapon.Name} 沒能上膛（{trip.Failure}）", Color.Orange);
            }
            rackWeapon = null;
            nextRack = 0;
        }
    }
}
