// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the ammo run as a wave-2 board job (ErrandSource.TurretAmmo, 1). Which turret needs a
// run is the old rule (TurretAmmo.Update every 2 s in combat: manned, running low, fresh ammo aboard, the gunner not off
// reloading, one run at a time, none in a damage crisis); who runs is the board's. Ship layer (a turret's ammunition in a
// fight; APPROX: the gunnery post's share of everyone aboard, Gunnery.PostStake's rule). The old pick's preferences
// (loaders in their profile, not the medic) become seconds on the appraisal (APPROX: 10 s and 20 s, the old score's
// weights in its own units). Wiring (C0): App/BoardKinds.Logistics calls Publish once a second.
// 2.22.9 (K4, SPEC-2.22.9 §3.11, D-7.2): the run table (2.21's Dictionary<Item, Run> runs) is folded into the turret's
// BoardJob.State: the run under way at a turret is its job's state, the old pick's (jobswave2, kept to 2.22.10) included.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the ammo run as a wave-2 board job.</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>The report's group of the run jobs.</summary>
        private const string BoardGroup = "砲彈"; // 2.22.7 merge: the round line 雜務's group word (NOTES-K2 §3; was "送彈")
        /// <summary>A bot whose profile lists loading is this much nearer on the appraisal (s; APPROX).</summary>
        private const float LoaderBias = 10f;
        /// <summary>A caregiver is this much farther on the appraisal (s; APPROX: the medic stays for the wounded).</summary>
        private const float CaregiverBias = 20f;

        /// <summary>An empty gun under fire: this share of everyone aboard hangs on its ammunition (APPROX A-25.22).</summary>
        private const float EmptyGunShare = 0.5f;

        /// <summary>The fight is on (read once per Update from the world state).</summary>
        private static ref bool combat => ref Mine.combat;
        /// <summary>The gun the last Update found needing a run (on the board; null: none).</summary>
        private static ref Gunnery.Gun pending => ref Mine.pending;
        /// <summary>One board job per turret, with its label (made once); the run under way at the turret is the job's State.</summary>
        private static Dictionary<Item, (BoardJob Job, string Label)> turretJobs => Mine.turretJobs;

        /// <summary>The run under way at <paramref name="turret"/> (null: none).</summary>
        private static Run RunOf(Item turret) => turret != null && turretJobs.TryGetValue(turret, out var e) ? e.Job.State as Run : null;

        /// <summary>A run is under way at any turret (the old "one run at a time").</summary>
        private static bool AnyRun()
        {
            foreach (var e in turretJobs.Values)
            {
                if (e.Job.State is Run) { return true; }
            }
            return false;
        }

        /// <summary>The runs under way.</summary>
        private static int Runs()
        {
            int n = 0;
            foreach (var e in turretJobs.Values) { if (e.Job.State is Run) { n++; } }
            return n;
        }

        /// <summary>A run to this turret would have to wait: one is on its way there, or another is under way and this is no player's empty gun (2.25.2).</summary>
        private static bool Waits(Item turret) => RunOf(turret) != null || (AnyRun() && (Runs() >= 2 || !EmptyForPlayer(turret)));

        /// <summary>The turret's board job and label, made once (the label names <paramref name="gunName"/>).</summary>
        private static (BoardJob Job, string Label) EntryFor(Item turret, string gunName)
        {
            if (turretJobs.TryGetValue(turret, out var entry)) { return entry; }
            var t = turret;
            entry = (new BoardJob
            {
                Appraise = (bot, offer) => Appraise(t, bot),
                Act = lease => Act(t, lease),
                Wanted = () => Wanted(t),
                Ended = (lease, end, why) => Ended(t, lease),
                Group = BoardGroup,
                Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
            }, $"送彈：{gunName}");
            turretJobs[turret] = entry;
            return entry;
        }

        /// <summary>Once a second (BoardJobs.Sources): the pending run, while no run is under way and the fight is on.</summary>
        internal static void Publish(double now)
        {
            var gun = pending;
            if (!ChoreBoard.On || !Config.Enabled || !Config.IsAuthority || gun == null || !Dispatching || Waits(gun.Item) || !Needs(gun)) { return; }
            var turret = gun.Item;
            var entry = EntryFor(turret, gun.Name);
            var s = states[turret];
            var key = new WorkKey(WorkKind.Job, turret.ID, (int)ErrandSource.TurretAmmo);
            entry.Job.Offer = new WorkOffer(key, entry.Label, "TurretAmmo", LeaseRules.ClassValue(WorkClass.Ship), siteHull: s.Loader.Item.CurrentHull?.ID ?? 0,
                cls: WorkClass.Ship, ttl: 3f, stake: StakeOf(turret));
            BoardJobs.Publish(entry.Job);
        }

        /// <summary>
        /// What the run protects: a post's share of everyone aboard (ChoreBoard.Ship); 2.25.2: under fire the whole ship's when the
        /// gun is empty (it is manned to end the damage and can't).
        /// </summary>
        private static Stake StakeOf(Item turret) => Gunnery.Balanced && IsEmpty(turret)
            ? new Stake(Layer.Ship, System.Math.Max(1, HazardMap.Aboard()) * EmptyGunShare, Weights.Default.LifeQ, Weights.Default.DefaultWork)
            : ChoreBoard.Ship();

        /// <summary>The turret still needs the run Update chose: a loader slot to fill, fresh ammo aboard, not cooling after a failed run.</summary>
        private static bool Needs(Gunnery.Gun gun)
        {
            var turret = gun.Item;
            if (turret.Removed || !states.TryGetValue(turret, out var s) || !s.Refill || s.Loader == null ||
                s.Spare <= 0 || GameClock.Now < s.NoRunnerUntil || RunningTo(s.Loader.Item) || AmmoStock.Servicing(s.Loader.Item)) { return false; }
            if (combat) { return gun.Gunner != null || gun.Busy; }
            return Mine.preparing && Gunnery.SupplyPost(gun) && turret.Condition > 0f;
        }

        /// <summary>Preparing a post never puts the ship into combat or releases special ammunition.</summary>
        internal static bool RunnerEnabled(bool enabled, bool fighting, bool preparing, bool board, bool crisis) =>
            enabled && (fighting || (preparing && board && !crisis));

        private static bool Dispatching => RunnerEnabled(Gunnery.Settings.AmmoRunner, combat, Mine.preparing, ChoreBoard.On,
            DamageControl.Level >= 2 && !Gunnery.Balanced);

        /// <summary>
        /// The old runner test as an appraisal: able, not a gunner, aboard, can reach the loader, not fighting, not changing
        /// into a diving suit or fetching medicine or anything ranked above the run. Seconds: the walk to the loader's room
        /// (the box is vanilla's search), with the old pick's preferences (<see cref="LoaderBias"/>, <see cref="CaregiverBias"/>).
        /// </summary>
        private static Appraisal Appraise(Item turret, Character bot)
        {
            if (!states.TryGetValue(turret, out var s) || s.Loader == null) { return Appraisal.Blocked("砲塔沒有要補的"); }
            if (RunOf(turret) is Run run && run.Bot != bot) { return Appraisal.Blocked("別人在送"); }
            if (!ChoreBoard.Able(bot) || Gunnery.IsGunner(bot) || !WorldState.IsAboard(bot, Submarine.MainSub)) { return Appraisal.Blocked("不能去"); }
            if (!s.Loader.Item.IsInteractable(bot)) { return Appraisal.Blocked("碰不到裝填口"); }
            var manager = ManagerOf(bot);
            if (Escort.HasActiveOrders(manager) || (WorldState.IsCaregiver(bot) && Gunnery.SeriousPatient())) { return Appraisal.Blocked("有指令或傷患要照顧"); }
            if (manager?.CurrentObjective is AIObjectiveCombat) { return Appraisal.Blocked("在戰鬥"); }
            if (Executor.Trips.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || busy.Medical || Executor.Trips.PriorityFor(busy) >= RunPriority))
            {
                return Appraisal.Blocked("在做更要緊的事");
            }
            var a = ChoreBoard.Trip(bot, null, s.Loader.Item.CurrentHull, WorkClass.Ship);
            if (!a.Feasible) { return a; }
            float bias = (WorldState.IsCaregiver(bot) ? CaregiverBias : 0f) - (LoadsItems(bot) ? LoaderBias : 0f);
            return new Appraisal(System.Math.Max(0f, a.Seconds + bias), a.ExactPath, a.Risk, a.Parts, 0f, 0f);
        }

        /// <summary>The bot's profile lists loading (the old pick's +15).</summary>
        private static bool LoadsItems(Character bot)
        {
            var profile = Config.GetProfile(bot);
            if (profile == null) { return false; }
            foreach (var t in profile.Tasks)
            {
                if (t.Order == LoadItems) { return true; }
            }
            return false;
        }

        /// <summary>The grant: the run Update chose, started with the lease (Begin). No longer needed or a run under way: no actuation.</summary>
        private static Actuation Act(Item turret, BoardLease lease)
        {
            var gun = pending;
            if (!ChoreBoard.On || !Dispatching || lease.Bot == null || gun == null || gun.Item != turret || Waits(turret) || !Needs(gun)) { return null; }
            if (!Begin(lease.Bot, turret, gun.Name, gun.Gunner, states[turret], lease) || RunOf(turret) is not Run run || run.Lease != lease) { return null; }
            pending = null;
            return ChoreBoard.Bound(run.Objective, (float)RunnerWait);
        }

        /// <summary>Still wanted: the fight is on, and the run under way at this turret is the lease's, or the turret is the one Update chose.</summary>
        private static bool Wanted(Item turret)
        {
            if (!ChoreBoard.On || !Dispatching || turret.Removed) { return false; }
            if (RunOf(turret) is Run run) { return run.Lease != null; }
            return pending?.Item == turret && !Waits(turret) && Needs(pending);
        }

        /// <summary>
        /// A run's lease ended: the run is the 2 s check's to settle (its objective is out of the bot's list now: put in, or
        /// a failed run that keeps the turret without a runner for <see cref="RunCooldown"/> s).
        /// </summary>
        private static void Ended(Item turret, BoardLease lease)
        {
            if (RunOf(turret) is Run run && run.Lease == lease) { run.Lease = null; }
        }
    }
}
