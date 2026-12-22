using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Which feature's one-bot job an Errand lease is (WorkKey.Sub, IMPL WP4; 27 empties and 28 reactor rods are other packages'; 29 the combat loadout).</summary>
    internal enum ErrandSource
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>A turret ammo run (TurretAmmo).</summary>
        TurretAmmo = 1,
        /// <summary>The ammo keeper's job (AmmoStock).</summary>
        AmmoKeeper = 2,
        /// <summary>Making the husk cure (Husks).</summary>
        HuskCure = 3,
        /// <summary>A blood bank job (BloodBank).</summary>
        BloodBank = 4,
        /// <summary>A job for medicine (MedicalCrafting).</summary>
        Crafting = 5,
        /// <summary>Testing someone's blood type (BloodTypes).</summary>
        BloodTyping = 6,
        /// <summary>Clearing a blocked fabricator output (Fabrication).</summary>
        Clearing = 7,
        /// <summary>A storage move: reshelving, a refill, gathering (Storage).</summary>
        StorageMove = 8,
        /// <summary>Swapping a cell or a tank in gear (Recharge).</summary>
        Recharge = 9,
        /// <summary>Bringing an extinguisher to its bracket (Extinguishers).</summary>
        Extinguisher = 10,
        /// <summary>Throwing a foam grenade (FoamGrenades).</summary>
        Foam = 11,
        /// <summary>The carry-back between the sub and our station (Ownership).</summary>
        CarryBack = 12,
        /// <summary>The station's restock carry (Upkeep).</summary>
        Restock = 13,
        /// <summary>The upkeep round (Upkeep).</summary>
        UpkeepRound = 14,
        /// <summary>An overhaul while docked (Upkeep).</summary>
        Overhaul = 15,
        /// <summary>Refuelling a machine (Refuel).</summary>
        Refuel = 16,
        /// <summary>Welding a breach from outside (WeldReach).</summary>
        OutsideWeld = 17,
        /// <summary>A reinforcement sent out to a party (Escort).</summary>
        Sortie = 18,
        /// <summary>A teamwork job: taking over, supplies, a stretcher (Teamwork).</summary>
        Teamwork = 19,
        /// <summary>Fetching a sidearm or its ammo, or bringing one over (Sidearm).</summary>
        Sidearm = 20,
        /// <summary>Handing out a weapon from a locked cabinet in a boarding (Armory).</summary>
        Quartermaster = 21,
        /// <summary>Going to look at a clue (Investigation).</summary>
        Investigation = 22,
        /// <summary>Closing a door left open (Doorways).</summary>
        DoorPatrol = 23,
        /// <summary>A rescue outside (OutsideRescue).</summary>
        OutsideRescue = 24,
        /// <summary>Bringing air or opening a door for a crewmate (BuddyAid).</summary>
        BuddyAid = 25,
        /// <summary>The medic's ward round (Rounds).</summary>
        WardRound = 26,
        /// <summary>2.22.7 (C0, SPEC-2.22.7 §4.1): an empties trip (Empties; was its private const 27, value unchanged).</summary>
        EmptiesTrip = 27,
        /// <summary>2.22.7 (C0, §4.1): a reactor fuel rod errand (ReactorFuel; was its private const 28, value unchanged; 2.22.8 moves it).</summary>
        ReactorRod = 28,
        /// <summary>A fighter's armour trip or its change back (CombatGear, 2.21.3).</summary>
        CombatGear = 29,
        /// <summary>2.22.2 (C0; K4): bringing something back from a cleared enemy vessel (WreckSalvage).</summary>
        WreckSalvage = 30,
        /// <summary>
        /// 2.22.2 (C0; K4): a post-battle checklist job (PostBattle). Reserved since 2.22.10 (review spec-14): no publisher
        /// uses it today; the value stays so the numbers after it never move, and 2.23's post-incident merge decides it.
        /// </summary>
        PostBattle = 31,
        /// <summary>2.22.3 (C0; K3): closing a boundary door of an emptied flooding compartment (PressureDoors).</summary>
        PressureDoor = 32,
        /// <summary>2.22.5 (C0; K2, SPEC-2.22.5 §3.3): opening again a door the crew shut for water or fire, in recovery (Recovery.PublishJobs).</summary>
        DoorRestore = 33,
        /// <summary>
        /// 2.22.6 (C0; K1, SPEC-2.22.6 §3.1 B9, D-6.24): a deferred definitive treatment with no clock, done in the next calm (a
        /// Rest BoardJob of the care plan, CarePlan; its executor is the patient's Treat path).
        /// </summary>
        CareFollowUp = 34,
        /// <summary>2.22.7 (C0, §3.7; K2): putting a loose item on the floor away (FloorSweep).</summary>
        FloorSweep = 35,
        /// <summary>2.22.7 (C0, §3.7; K2): a bot's own pockets put away (Tidy; a pinned job).</summary>
        Tidy = 36,
        /// <summary>2.22.7 (C0, §3.7; K2): handing a player what they asked to borrow (Lending).</summary>
        Lending = 37,
        /// <summary>2.22.7 (C0, §3.2; K1): the stock ledger's move at sea (StockLedger).</summary>
        StockMove = 38,
        /// <summary>2.22.7 (C0, §3.2; K1): the stock ledger's craft at sea (StockLedger).</summary>
        StockCraft = 39,
        /// <summary>
        /// 2.22.8 (C0, SPEC-2.22.8 §3.8 P2, D-8.11; K3): a battery's charge job (PowerFeed.Batteries, Rest class, under
        /// &lt;ShipFixes powerfeed&gt;). The retired values 11, 17, 23, 28, 32, 33 keep their names and numbers.
        /// </summary>
        BatteryCharge = 40,
        /// <summary>2.22.8 (K3, D-8.35): PowerFeed's repair job on a broken link (WorkKind.Job's Sub; a BoardJob, never claimed).</summary>
        PowerRepair = 41,
        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.8, §4.2; the spec's 41 was taken by PowerRepair): the surgeon's operate job (WorkKind.Job's
        /// Sub; a BoardJob published by Surgery.Board, K2).
        /// </summary>
        Surgery = 42,
        /// <summary>2.22.9 (C0, §3.8): the closer's job after the operation (a BoardJob, K2).</summary>
        SurgeryClose = 43,
        /// <summary>2.22.10 (C0, §4.2): the departure recall — one bot sent back aboard before the sub leaves port (a BoardJob, K3).</summary>
        Recall = 44,
        NestBurn = 48, NestGuard = 49, // 2.23.0 (K3): burning out a vent nest, covering the burner (Nests; BoardJobs); 45-47: the other packages
    }

    /// <summary>The features' one-bot jobs (2.20 latches) as pinned Errand leases (only while &lt;Board claims&gt; is on).</summary>
    internal static partial class RosterSweep
    {
        /// <summary>One registered job: the lease and the owner's view of its latch.</summary>
        private sealed class Errand
        {
            public WorkKey Key;
            public Character Bot;
            public string Label, Module;
            public AIObjective Objective;
            public Func<bool> Held, Working;
            public Action Lapse;
            public BoardLease Lease;
            public string Refused;
            public double Since;
            /// <summary>The latch was cleared by its owner: the lease's release (Done) is queued.</summary>
            public bool Releasing;
            /// <summary>Game seconds the presence probe first saw the latch cleared (NaN: not yet).</summary>
            public double ClearedAt = double.NaN;
        }

        /// <summary>What the smoke check sees of a registered job.</summary>
        internal readonly struct ErrandRow
        {
            /// <summary>The key.</summary>
            public readonly WorkKey Key;
            /// <summary>Who does it.</summary>
            public readonly Character Bot;
            /// <summary>What it is ("送彈@砲塔下右").</summary>
            public readonly string Label;
            /// <summary>Its lease (null: refused or not granted).</summary>
            public readonly BoardLease Lease;
            /// <summary>Why the board refused the lease (null: it didn't).</summary>
            public readonly string Refused;
            /// <summary>The owner's latch still points at this job.</summary>
            public readonly bool Held;
            /// <summary>Game seconds it was registered.</summary>
            public readonly double Since;
            /// <summary>Game seconds the board's probe first saw the latch cleared (NaN: not yet).</summary>
            public readonly double Cleared;

            /// <summary>Builds a row.</summary>
            public ErrandRow(WorkKey key, Character bot, string label, BoardLease lease, string refused, bool held, double since, double cleared)
            {
                Cleared = cleared;
                Key = key;
                Bot = bot;
                Label = label;
                Lease = lease;
                Refused = refused;
                Held = held;
                Since = since;
            }
        }

        private static readonly Dictionary<WorkKey, Errand> errands = new Dictionary<WorkKey, Errand>();
        /// <summary>Game seconds of the next look for cleared latches (<see cref="ReleaseCleared"/>).</summary>
        private static double nextScan;

        /// <summary>
        /// Once a second (from the sites' free tests): a job whose owner cleared its latch lets its lease go, and one without
        /// a lease is forgotten. The presence probe alone isn't enough: a parked lease with an objective is only asked whether
        /// that objective is alive (an order, a reflex), so a latch cleared meanwhile would keep its lease until the park ran out.
        /// </summary>
        private static void ReleaseCleared()
        {
            double now = Timing.TotalTime;
            if (errands.Count == 0 || now < nextScan) { return; }
            nextScan = now + 1.0;
            try
            {
                List<WorkKey> forget = null;
                foreach (var e in errands.Values)
                {
                    if (e.Releasing || now - e.Since < 1.0 || SafeHeld(e)) { continue; }
                    if (e.Lease == null) { (forget ??= new List<WorkKey>()).Add(e.Key); }
                    else { MarkCleared(e, now); }
                }
                if (forget != null) { foreach (var key in forget) { errands.Remove(key); } }
            }
            catch (Exception ex) { ModLog.Error("RosterSweep.ReleaseCleared", ex); }
        }

        /// <summary>The owner cleared the latch: its lease is released (Done) at the next safe point, not from inside the board's sweep.</summary>
        private static void MarkCleared(Errand e, double now)
        {
            e.Releasing = true;
            e.ClearedAt = now;
            WorkBoard.Defer(null, () => { if (e.Releasing) { Done(e, "差事結束"); } });
        }

        /// <summary>The jobs registered this round that are still known (the smoke check).</summary>
        internal static List<ErrandRow> Errands()
        {
            Fresh();
            var rows = new List<ErrandRow>(errands.Count);
            foreach (var e in errands.Values) { rows.Add(new ErrandRow(e.Key, e.Bot, e.Label, e.Lease, e.Refused, SafeHeld(e), e.Since, e.ClearedAt)); }
            return rows;
        }

        /// <summary>
        /// A feature set its latch: <paramref name="bot"/> does this job. Registered as a pinned Errand lease while the board
        /// decides errands, inside WorkBoard.Guard; the owner keeps picking and keeps its latch and its own timeout whatever the
        /// board answers. 2.22.9 (D-9.2): kept only for the Tier B paths 2.22.10 decides (jobswave2's legacy picks and the
        /// weldboard, doorboard, helpboard and reactorowner legacy sites); this is R23's last Board-side request. Presence: <paramref name="held"/> (the latch is still this job)
        /// and <paramref name="working"/> (default: the job's objective is what the bot does now). With no presence for its
        /// class's limit the lease expires and <paramref name="lapse"/> runs: what the owner's own timeout does, now. A latch
        /// the owner cleared releases its lease (Done) at the next safe point.
        /// </summary>
        public static void Claim(Character bot, ErrandSource source, int target, string label, string module, WorkClass cls, Hull site,
            AIObjective objective, Func<bool> held, Action lapse, Func<bool> working = null)
        {
            if (bot == null || held == null) { return; }
            // 2.22.8 (K4, 認領 b): every call counted by source (RosterSweep.Counts.cs), whatever the board answers.
            CountClaim(source);
            if (!WorkBoard.IsOn(WorkKind.Errand)) { return; }
            WorkBoard.Guard(WorkKind.Errand, () => Register(bot, new WorkKey(WorkKind.Errand, target, (int)source), label, module, cls, site, objective, held, lapse, working));
        }

        /// <summary>The registration inside the guard: the entry (a heartbeat for the same bot and key), its pinned offer and lease.</summary>
        private static void Register(Character bot, WorkKey key, string label, string module, WorkClass cls, Hull site, AIObjective objective,
            Func<bool> held, Action lapse, Func<bool> working)
        {
            Fresh();
            if (errands.Count > 64) { Prune(); }
            // The same bot asked again for the same key: a heartbeat of the lease it has (its callbacks are this entry's).
            if (!errands.TryGetValue(key, out var e) || e.Bot != bot || e.Lease == null)
            {
                if (e != null) { Done(e, "換人"); }
                e = new Errand { Key = key, Bot = bot };
                errands[key] = e;
            }
            e.Label = label;
            e.Module = module;
            e.Objective = objective;
            e.Held = held;
            e.Working = working;
            e.Lapse = lapse;
            e.Releasing = false;
            e.ClearedAt = double.NaN;
            e.Since = Timing.TotalTime;
            var entry = e;
            var offer = new WorkOffer(key, label, module, LeaseRules.ClassValue(cls), siteHull: site?.ID ?? 0, cls: cls, pinnedTo: bot.ID, ttl: 1e6f);
            var need = new FreeNeed(WorkKind.Errand, cls, float.NaN, site, FreeFlags.AllowOrdered, FreeClaims.None);
            // R36 kept jobswave2 2.23 (R23: the registry's request, kept with the Tier B claim paths; D-9.2)
            var verdict = Leases.Request(bot, offer, need, $"{module} 派的", objective, () => Present(entry), out var lease, out string why,
                (l, end, w) => Ended(entry, l, end));
            if (verdict == AdmitVerdict.Refuse)
            {
                if (e.Refused == null) { Journal.Note(Journal.Board, $"差事（{label}）：{bot.Name} 沒拿到租約（{why}）→ {module} 自己照舊繼續"); }
                e.Refused = string.IsNullOrEmpty(why) ? "被拒絕" : why;
                e.Lease = null;
                return;
            }
            e.Refused = null;
            e.Lease = lease;
        }

        /// <summary>The lease's presence: the latch is still this job and the bot is at it. A cleared latch queues the release.</summary>
        private static bool Present(Errand e)
        {
            try
            {
                if (!e.Held())
                {
                    // A second's grace: an owner may register the job just before it sets its latch (MedicalCrafting.Assign).
                    // R20 instance: one errand's own registration grace (per job, not a module timer).
                    if (Timing.TotalTime - e.Since < 1.0) { return true; }
                    if (!e.Releasing) { MarkCleared(e, Timing.TotalTime); }
                    return false;
                }
                return e.Working?.Invoke() ?? Doing(e.Bot, e.Objective);
            }
            catch (Exception ex)
            {
                // Fail open: an owner's test that throws keeps its job (its own timeout still ends it).
                ModLog.Error("RosterSweep.Present", ex);
                return true;
            }
        }

        /// <summary>
        /// The lease ended: an expiry while the latch still holds and the bot isn't at the job is the owner's timeout, now.
        /// An expiry while the bot is at it after all (parked for something the owner counts as its own: an escort sortie
        /// is an order to the roster) keeps the job without a lease, said as a refusal; anything else only forgets it.
        /// 2.21.1 (T): only when the holder is to blame (<see cref="Penalised"/>); called away by a reflex, an order or more
        /// urgent work, the lease is only let go and the owner's own timeout runs on.
        /// </summary>
        private static void Ended(Errand e, BoardLease lease, LeaseEnd end)
        {
            bool mine = errands.TryGetValue(e.Key, out var current) && current == e;
            e.Lease = null;
            if (end == LeaseEnd.Expired && !e.Releasing && SafeHeld(e) && StillAt(e))
            {
                e.Refused = "租約到期時還在做：照舊繼續";
                return;
            }
            if (mine) { errands.Remove(e.Key); }
            if (end != LeaseEnd.Expired || e.Releasing || !SafeHeld(e)) { return; }
            if (!Penalised(lease, out string cause))
            {
                Audit.Count(Audit.Mechanism.Errand, $"不算逾時：{cause}");
                Journal.Note(Journal.Board, $"差事（{e.Label}）：{e.Bot?.Name ?? "?"} 被叫走（{cause}），租約放掉，{e.Module} 自己的逾時照舊");
                return;
            }
            try { e.Lapse?.Invoke(); }
            catch (Exception ex) { ModLog.Error("RosterSweep.Lapse", ex); }
        }

        /// <summary>
        /// 2.21.1 (T): the holder is to blame for its lease's end (a back-off or the owner's timeout applies). The lease core's
        /// cause when it has one (<see cref="EndCauses.Penalised"/>); while it is Unknown (the lease core not classifying),
        /// the park cause it expired from: a reflex, a player order or more urgent work never is. <paramref name="cause"/>:
        /// the cause in words, for the journal and the audit.
        /// </summary>
        internal static bool Penalised(BoardLease lease, out string cause)
        {
            cause = "沒到";
            if (lease == null) { return true; }
            if (lease.EndCause != EndCause.Unknown)
            {
                cause = EndCauses.Words(lease.EndCause);
                return EndCauses.Penalised(lease.EndCause);
            }
            switch (lease.Cause)
            {
                case Leases.ParkCause.Reflex: cause = EndCauses.Words(EndCause.Reflex); return false;
                case Leases.ParkCause.Ordered: cause = EndCauses.Words(EndCause.Ordered); return false;
                case Leases.ParkCause.Preempted: cause = "被叫去做更急的"; return false;
                default: return true;
            }
        }

        /// <summary>The bot is at the job right now (the owner's test, else the objective is its current one).</summary>
        private static bool StillAt(Errand e)
        {
            try { return e.Working?.Invoke() ?? Doing(e.Bot, e.Objective); }
            catch (Exception) { return false; }
        }

        /// <summary>The job is over (the owner cleared its latch, or another bot took the key): its lease is let go.</summary>
        private static void Done(Errand e, string why)
        {
            e.Releasing = true;
            if (errands.TryGetValue(e.Key, out var current) && current == e) { errands.Remove(e.Key); }
            if (e.Lease != null && Leases.Holder(e.Key) == e.Lease) { Leases.Release(e.Lease, LeaseEnd.Done, why); }
        }

        /// <summary>Forgets jobs whose latch is gone and that have no lease to release (refused ones).</summary>
        private static void Prune()
        {
            var gone = new List<WorkKey>();
            foreach (var e in errands.Values)
            {
                if (e.Lease == null && !SafeHeld(e)) { gone.Add(e.Key); }
            }
            foreach (var key in gone) { errands.Remove(key); }
        }

        private static bool SafeHeld(Errand e)
        {
            try { return e.Held(); }
            catch (Exception) { return false; }
        }

        /// <summary>The objective is the bot's current one, or under it: the bot is at this job right now.</summary>
        internal static bool Doing(Character bot, AIObjective objective)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (objective == null || !Executor.Alive(manager, objective)) { return false; }
            var current = manager.CurrentObjective;
            return current == objective || Within(current, objective, 0);
        }

        private static bool Within(AIObjective parent, AIObjective objective, int depth)
        {
            if (parent == null || depth > 6) { return false; }
            foreach (var sub in parent.SubObjectives)
            {
                if (sub == objective || Within(sub, objective, depth + 1)) { return true; }
            }
            return false;
        }
    }
}
