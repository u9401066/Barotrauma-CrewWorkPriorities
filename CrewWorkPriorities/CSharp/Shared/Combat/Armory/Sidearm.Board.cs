// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the sidearm trips as wave-2 board jobs (ErrandSource.Sidearm, 20). A bot's own trip
// (fetch its weapon, top up its spare ammo) is pinned to it (BoardJobs.Pinned: the board decides when, no other bot takes
// it); a weapon behind a lock the bot can't open is a shared hand-over job for any crewmate who can open it (the old
// Keyholder pick becomes the appraisal). What is needed and the rank order when weapons are short (Ahead) are the old
// rules, looked at every LookEvery seconds in the calm (no fight, no damage control, nobody boarding). Rest layer, the
// sidearm priority as points. Wiring (C0): App/BoardKinds.Logistics calls Publish once a second.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the sidearm trips as wave-2 board jobs.</summary>
    internal static partial class Sidearm
    {
        /// <summary>The report's group of the sidearm jobs.</summary>
        private const string BoardGroup = "配槍"; // 2.22.7 merge: the round line 雜務's group word (NOTES-K2 §3; was "常備武器")
        /// <summary>The crew's sidearms are looked at this often (s).</summary>
        private const double LookEvery = 5.0;

        /// <summary>One wanted trip: a bot's own (pinned) or a hand-over to it (shared).</summary>
        private sealed class Want
        {
            /// <summary>The bot the weapon or ammo is for.</summary>
            public Character Bot;
            /// <summary>Its own trip is the ammo top-up (false: fetch <see cref="Gun"/>).</summary>
            public bool Ammo;
            /// <summary>The weapon: to fetch, to top up, or (a hand-over) the locked one to bring.</summary>
            public Item Gun;
            /// <summary>A crewmate brings the locked weapon (shared).</summary>
            public bool Handover;
            /// <summary>Found at the last look.</summary>
            public bool Live;
            /// <summary>The offer's label (made when the weapon changes).</summary>
            public string Label;
            /// <summary>Its board job (made once).</summary>
            public BoardJob Job;
        }

        /// <summary>The board grant's lease while its trip starts (Claim takes it as the job's lease).</summary>
        private static ref BoardLease grantLease => ref Mine.grantLease;
        /// <summary>The bots' own trips by bot.</summary>
        private static Dictionary<Character, Want> ownWants => Mine.ownWants;
        /// <summary>The hand-overs by recipient.</summary>
        private static Dictionary<Character, Want> handWants => Mine.handWants;
        /// <summary>The bots with a trip under way (reused for settling them).</summary>
        private static List<Character> settling => Mine.settling;
        /// <summary>The next look.</summary>
        private static ref double nextLook => ref Mine.nextLook;

        /// <summary>
        /// Once a second (BoardJobs.Sources): the trips under way are settled; in the calm the last look's wants are
        /// published (the own trips pinned), at most <see cref="ChoreBoard.Cap"/>.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!ChoreBoard.On || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            SettleAll(now);
            if (!Open) { return; }
            if (Cadence.Due(ref nextLook, now, LookEvery)) { Look(now); }
            int n = 0;
            n = PublishWants(ownWants, n);
            PublishWants(handWants, n);
        }

        /// <summary>Publishes the live wants of one table from <paramref name="n"/> up to the cap; returns the new count.</summary>
        private static int PublishWants(Dictionary<Character, Want> table, int n)
        {
            foreach (var w in table.Values)
            {
                if (!w.Live || w.Bot.Removed || HasTrip(w.Bot) || (!w.Handover && MedBrief.StandbyPlace(w.Bot) != null)) { continue; }
                if (n >= ChoreBoard.Cap) { break; }
                var job = w.Job ??= Made(w);
                job.About = w.Bot; // 2.25.0: a hand-over's key is the weapon; for whom changes
                var key = new WorkKey(WorkKind.Job, w.Handover ? w.Gun.ID : w.Bot.ID, (int)ErrandSource.Sidearm);
                int site = (w.Gun.RootContainer ?? w.Gun).CurrentHull?.ID ?? 0;
                job.Offer = new WorkOffer(key, w.Label, "Sidearm", LeaseRules.ClassValue(WorkClass.Support), siteHull: w.Ammo ? 0 : site, cls: WorkClass.Support, ttl: 3f,
                    stake: ChoreBoard.Rest(Settings.Priority));
                if (!w.Handover) { BoardJobs.Pinned(job, w.Bot); }
                if (BoardJobs.Publish(job)) { n++; }
            }
            return n;
        }

        /// <summary>The want's board job (its delegates capture the want).</summary>
        private static BoardJob Made(Want w) => new BoardJob
        {
            Appraise = (bot, offer) => w.Handover ? AppraiseHandover(w, bot) : AppraiseOwn(w, bot),
            Can = bot => (bot == w.Bot) != w.Handover && !Armory.IsLocked(w.Gun, bot),
            Act = lease => w.Handover ? ActHandover(w, lease) : ActOwn(w, lease),
            Wanted = () => Wanted(w),
            Ended = (lease, end, why) => Ended(w.Bot, lease),
            Group = BoardGroup,
            Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
        };

        /// <summary>
        /// The look: each armed bot on our sub with no trip under way: its sidearm's ammo to top up, or the best weapon it may
        /// fetch (when nobody ahead of it wants the last ones), or a locked one a crewmate must bring; none at all is said once.
        /// 2.25.0: one with only a heavier weapon looks for a pistol the same way (<see cref="Seek"/>).
        /// </summary>
        private static void Look(double now)
        {
            foreach (var w in ownWants.Values) { w.Live = false; }
            foreach (var w in handWants.Values) { w.Live = false; }
            foreach (var c in Character.CharacterList)
            {
                var arm = ArmOf(c);
                if (arm == null || !ChoreBoard.Able(c) || HasTrip(c) || !Loadout.OnOwnSub(c) || c.Inventory is not CharacterInventory inv || Armory.LeftBe(c) != null) { continue; }
                var held = Held(c, arm);
                if (held != null && Wears(c, arm, held))
                {
                    noPistol.Remove(c);
                    if (TopUpWanted(c, held, now, out _, out _)) { Mark(ownWants, c, held, ammo: true, handover: false); }
                    continue;
                }
                var best = Seek(c, arm, inv, held, now, out bool pistol, out int pool, out int locked);
                if (best != null && Ahead(c, arm) < pool)
                {
                    short_.Remove(c);
                    Mark(ownWants, c, best, ammo: false, handover: false);
                    continue;
                }
                if (best == null && pool == 0 && locked > 0 && Pockets.FreeAnySlots(inv) > 0 && Ahead(c, arm) == 0 && LockedBest(c, arm, now, pistol) is Item weapon)
                {
                    Mark(handWants, c, weapon, ammo: false, handover: true);
                    continue;
                }
                // 2.25.0: no pistol to be had: what it has is its sidearm.
                if (held != null)
                {
                    if (pool == 0) { NoteNoPistol(c, held, locked); }
                    if (TopUpWanted(c, held, now, out _, out _)) { Mark(ownWants, c, held, ammo: true, handover: false); }
                    continue;
                }
                if (best == null && short_.Add(c))
                {
                    string why = pool > 0 ? "背包沒有空位" : locked > 0 ? $"剩下的 {locked} 把都在打不開的櫃子裡（保安/艦長 ID）" : "船上沒有空著的武器";
                    Log.Line($"[CWP 常備] {c.Name} 沒有常備武器：{why}", Color.Orange);
                }
            }
        }

        /// <summary>Marks one want as found this look (its label made again when the weapon changed).</summary>
        private static void Mark(Dictionary<Character, Want> table, Character bot, Item gun, bool ammo, bool handover)
        {
            if (!table.TryGetValue(bot, out var w))
            {
                w = new Want { Bot = bot, Handover = handover };
                table[bot] = w;
            }
            if (w.Gun != gun || w.Ammo != ammo || w.Label == null)
            {
                w.Label = handover ? $"拿武器給 {bot.Name}：{gun.Name}" : ammo ? $"常備彈藥：{bot.Name}" : $"常備武器：{bot.Name} 拿 {gun.Name}";
            }
            w.Gun = gun;
            w.Ammo = ammo;
            w.Live = true;
        }

        /// <summary>The best weapon behind a lock this bot can't open (the old hand-over's choice, before its keyholder).</summary>
        private static Item LockedBest(Character bot, ArmEntry arm, double now, bool pistol)
        {
            Item weapon = null;
            float bestScore = Useless;
            bool armed = pistol && HasLoaded(bot, arm);
            foreach (var item in Armory.LooseWeapons(now))
            {
                if (!Armory.IsLoose(item) || Armory.IsIssued(item) || Reserved(item) || Precious.IsPrecious(item)) { continue; }
                if (!item.AllowedSlots.Contains(InvSlotType.Any) || !Armory.IsLocked(item, bot) || !Sought(bot, arm, item, pistol, armed)) { continue; }
                if (Failed(bot, item, now)) { continue; }
                if (Armory.Rated(arm, item, bot, Settings.Ammo, canFetch: true) is not float score || score <= bestScore) { continue; }
                weapon = item;
                bestScore = score;
            }
            return weapon;
        }

        /// <summary>A bot's own trip: the walk to the weapon's room (the ammo's place is vanilla's search: no walk counted, APPROX).</summary>
        private static Appraisal AppraiseOwn(Want w, Character bot)
        {
            if (bot != w.Bot || MedBrief.StandbyPlace(bot) != null || !ChoreBoard.Able(bot) || !Loadout.OnOwnSub(bot)) { return Appraisal.Blocked("不能去"); }
            // Not once it is on its way: this very trip would count as the one in hand, and the holder of the lease lose its bid on it.
            // The offer can outlive the last free slot (for example after a surgeon has picked up a kit).
            if (!w.Ammo && !HasTrip(bot) && (w.Gun == null || w.Gun.Removed || !Armory.IsLoose(w.Gun) ||
                bot.Inventory is not CharacterInventory inv || !inv.IsAnySlotAvailable(w.Gun))) { return Appraisal.Blocked("不能去"); }
            if (!HasTrip(bot) && Executor.Trips.Kept<AIObjectiveGetItem>(ManagerOf(bot), Settings.Priority)) { return Appraisal.Blocked("手上那趟先拿完"); }
            var hull = w.Ammo ? bot.CurrentHull : (w.Gun.RootContainer ?? w.Gun).CurrentHull;
            return ChoreBoard.Trip(bot, null, hull, WorkClass.Support);
        }

        /// <summary>
        /// The old keyholder pick as an appraisal: a managed crewmate at home, not the recipient, on no other sidearm trip, who
        /// can open the weapon's cabinet. Seconds: the walk to the weapon, then to the recipient.
        /// </summary>
        private static Appraisal AppraiseHandover(Want w, Character bot)
        {
            if (bot == w.Bot || !ChoreBoard.Able(bot) || !Loadout.AtHome(bot) || HasTrip(bot) || Bringing(bot)) { return Appraisal.Blocked("不能去"); }
            if (Armory.IsLocked(w.Gun, bot)) { return Appraisal.Blocked("打不開那個櫃子"); }
            return ChoreBoard.Trip(bot, (w.Gun.RootContainer ?? w.Gun).CurrentHull, w.Bot.CurrentHull, WorkClass.Support, w.Gun.ID);
        }

        /// <summary>The grant of a bot's own trip: the old TopUp or Fetch with the lease as the claim.</summary>
        private static Actuation ActOwn(Want w, BoardLease lease)
        {
            var bot = lease.Bot;
            double now = GameClock.Now;
            var arm = ArmOf(bot);
            if (bot != w.Bot || MedBrief.StandbyPlace(bot) != null || arm == null || HasTrip(bot) || !Open || Armory.LeftBe(bot) != null || ManagerOf(bot) is not AIObjectiveManager manager || bot.Inventory is not CharacterInventory inv) { return null; }
            grantLease = lease;
            try
            {
                var held = Held(bot, arm);
                if (held != null && (w.Ammo || Wears(bot, arm, held))) { TopUp(manager, bot, held, now); }
                else { Fetch(manager, bot, arm, inv, held, now); }
            }
            finally { grantLease = null; }
            return TripOf(bot) is Job job && job.Lease == lease ? ChoreBoard.Bound(job.Objective, (float)JobTimeout) : null;
        }

        /// <summary>The grant of a hand-over: the granted crewmate brings the locked weapon (the old hand-over's start).</summary>
        private static Actuation ActHandover(Want w, BoardLease lease)
        {
            var keyholder = lease.Bot;
            double now = GameClock.Now;
            var arm = ArmOf(w.Bot);
            if (keyholder == null || arm == null || HasTrip(w.Bot) || HasTrip(keyholder) || !Open || Worn(w.Bot, arm) != null || Armory.IsLocked(w.Gun, keyholder)) { return null; }
            grantLease = lease;
            try { BeginHandover(w.Bot, w.Gun, keyholder, now); }
            finally { grantLease = null; }
            return TripOf(w.Bot) is Job job && job.Lease == lease ? ChoreBoard.Bound(job.Objective, (float)JobTimeout) : null;
        }

        /// <summary>Still wanted: the trip under way for this bot is this lease's, or none is under way, the calm holds and the look found it.</summary>
        private static bool Wanted(Want w)
        {
            if (!ChoreBoard.On || !Settings.Enabled || w.Bot.Removed) { return false; }
            if (TripOf(w.Bot) is Job job) { return job.Lease != null && (job.Keyholder != null) == w.Handover; }
            return w.Live && Open;
        }

        /// <summary>
        /// A trip's lease ended: settled now (its objective is out of the doer's list: done, failed or interrupted). 2.22.7
        /// recheck 2 (r2b-1): an end for something else (BoardJobs.Interrupted) passes the weapon over for nothing.
        /// </summary>
        private static void Ended(Character bot, BoardLease lease)
        {
            if (TripOf(bot) is not Job job || job.Lease != lease) { return; }
            job.Lease = null;
            if (ManagerOf(bot) is AIObjectiveManager manager) { Settle(manager, bot, GameClock.Now, BoardJobs.Interrupted(lease.EndCause)); }
            else { ClearTrip(bot); }
        }

        /// <summary>Every trip under way settled (the old restock pass settled each bot's own; on the board this does).</summary>
        private static void SettleAll(double now)
        {
            TripBots(settling);
            if (settling.Count == 0) { return; }
            foreach (var bot in settling)
            {
                if (ManagerOf(bot) is AIObjectiveManager manager) { Settle(manager, bot, now); }
                else if (TripOf(bot) is Job job)
                {
                    ClearTrip(bot);
                    LetGo(job, "人不在了", done: false);
                }
            }
            settling.Clear();
        }

        /// <summary>A trip's board lease, if still live, is let go (out of the table first, so its Ended finds nothing); <paramref name="done"/>: it brought what it went for, so the round line counts it as done and not as snatched away.</summary>
        private static void LetGo(Job job, string why, bool done)
        {
            var lease = job?.Lease;
            if (lease == null || !lease.Live) { return; }
            job.Lease = null;
            Leases.Release(lease, done ? LeaseEnd.Done : LeaseEnd.Released, why);
        }

        /// <summary>A bot's objective manager (null: not a human AI).</summary>
        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;
    }
}
