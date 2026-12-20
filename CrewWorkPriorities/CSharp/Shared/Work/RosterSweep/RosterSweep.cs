using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21 phase 3, the roster sweep: the features' own "is this bot free" tests asked through the roster
    /// (<see cref="Free(Character, in FreeNeed, string)"/>: since 2.22.9 the roster alone decides, D1; a tethered bot, the
    /// reactor warden, is refused far work and work beyond its leash), and their one-bot jobs ("latches") registered as
    /// Errand leases (<see cref="Claim"/>, kept for the Tier B paths: a job whose bot stopped doing it for its class's limit
    /// ends early). Keeps the last verdict per site and bot (free, tethered) and every registered job, for
    /// DevTest.SweepSmoke and cwp_board check. Each site keeps its own threshold and extras; only the common part moved.
    /// </summary>
    internal static partial class RosterSweep
    {
        /// <summary>One site's last verdict for one bot while the board was active (the roster's).</summary>
        internal struct Verdict
        {
            /// <summary>The roster's verdict (free).</summary>
            public bool New;
            /// <summary>The bot held a tether (the reactor warden) then.</summary>
            public bool Tethered;
            /// <summary>The bot held an exclusive lease then.</summary>
            public bool Leased;
            /// <summary>Free although tethered and the work far: life work nobody untethered could take (the life floor).</summary>
            public bool LifeFloor;
            /// <summary>The character was a managed bot when asked (a player taking one over later doesn't make its old records a player's).</summary>
            public bool Managed;
            /// <summary>The need the site asked with.</summary>
            public FreeFlags Flags;
            /// <summary>Game seconds.</summary>
            public double At;
        }

        /// <summary>
        /// Every converted site (its name as passed to the roster, "Type.Member") and what it hands out, in Traditional
        /// Chinese for the tether line ("Brady 在顧反應爐…，不接：出艙增援"). The smoke check compares this list with
        /// what was asked.
        /// </summary>
        internal static readonly (string Site, string Work)[] Planned =
        {
            ("Escort.PickReinforcement", "出艙增援"), ("OutsideRescue.PickRescuer", "出艙救援"), ("WeldReach.PickOutside", "船外焊補"),
            ("Upkeep.MayWalk", "保養巡檢"), ("Upkeep.PickCarrier", "哨站補貨"), ("Upkeep.PickOverhauler", "停靠整修"),
            ("Refuel.PickBot", "換燃料或氧氣"), ("Ownership.TryCarryBack", "帶回原處"), ("Teamwork.PickHelper", "協作"),
            ("Investigation.PickBot", "去查看"), ("Doorways.PickBot", "關艙門"), ("Rounds.TryStart", "巡房"),
            ("AmmoStock.PickBot", "整理彈藥"), ("Sidearm.TryStart", "拿常備武器"), ("Sidearm.Keyholder", "幫人拿武器"),
            ("Armory.Quartermaster", "代領武器"), ("Armory.Distribute", "配發武器"), ("TurretAmmo.PickRunner", "送彈"),
            ("Husks.Crafter", "合成解藥"), ("Extinguishers.PickBot", "補滅火器"), ("FoamGrenades.PickBot", "丟泡沫手榴彈"),
            ("Recharge.TryStart", "換電池或氧氣瓶"), ("FloorSweep.TryStart", "收地上的東西"), ("Storage.TryReshelve", "歸位"),
            ("Tidy.TryStart", "收身上的東西"), ("BuddyAid.PickHelper", "幫隊友"), ("BloodTypes.Testing", "驗血型"),
            ("BloodBank.PickDrawer", "抽血"), ("HealthScanner.TryStart", "拿掃描器"), ("MedicalCrafting.DutyOf", "做醫療用品"),
            ("Fabrication.TryClear", "清製造機"),
            // 2.21.1 (7a, 7b: <CareFixes surgeryroster lendroster huskroster>).
            ("Surgery.PickSurgeon", "開刀"), ("Surgery.PickCloser", "縫合"), ("Surgery.Examine", "檢查病人"), ("Surgery.BedReady", "通報可以開刀"),
            ("Lending.FindLender", "借東西"), ("HuskMeds.Giver", "打抗生素"),
        };

        private static readonly Dictionary<(string Site, ushort Bot), Verdict> verdicts = new Dictionary<(string, ushort), Verdict>();
        private static readonly HashSet<string> asked = new HashSet<string>();
        /// <summary>The tether each site and bot was last told about: one line per tether, however often the old test flips.</summary>
        private static readonly Dictionary<(string Site, ushort Bot), BoardLease> told = new Dictionary<(string, ushort), BoardLease>();
        /// <summary>The level the records belong to: a new round starts them over (this helper has no module reset of its own).</summary>
        private static Level recordsOf;

        /// <summary>The last verdicts of this round, per site and bot id (the smoke check reads them).</summary>
        internal static IReadOnlyDictionary<(string Site, ushort Bot), Verdict> Verdicts
        {
            get
            {
                Fresh();
                return verdicts;
            }
        }

        /// <summary>Every site that asked this round (board on or off).</summary>
        internal static IReadOnlyCollection<string> Asked
        {
            get
            {
                Fresh();
                return asked;
            }
        }

        /// <summary>
        /// Transitional (2.22.9 K1, D1): the old form; <paramref name="legacyFree"/> (the site's 2.20.7 expression) is no longer
        /// read. Called by K2-K4 owners until their merges move to <see cref="Free(Character, in FreeNeed, string)"/>; deleted at
        /// the K1 merge once LINT R36 shows no caller (NOTES-K1).
        /// </summary>
        public static bool Free(Character bot, in FreeNeed need, string site, bool legacyFree) => Free(bot, need, site);

        /// <summary>
        /// A swept site's free test (2.22.9: the roster decides, Roster.Refused; the site's own extras stay at the site). While
        /// the board is active the verdict is kept per site and bot, and a bot refused by its tether alone gets one line per
        /// tether lease ("[CWP 燃料] … 不接：…").
        /// </summary>
        public static bool Free(Character bot, in FreeNeed need, string site)
        {
            string refused = Roster.Refused(bot, need, site);
            bool free = refused == null;
            Fresh();
            asked.Add(site);
            ReleaseCleared();
            if (bot == null || !WorkBoard.Active) { return free; }
            var tether = Leases.TetherOf(bot);
            var key = (site, bot.ID);
            var v = new Verdict
            {
                New = free,
                Tethered = tether != null,
                Leased = Leases.Of(bot) != null,
                Managed = Config.IsManagedBot(bot),
                Flags = need.Flags,
                At = Timing.TotalTime,
            };
            if (tether != null && free && (need.Flags & FreeFlags.Far) != 0)
            {
                // Far work for a warden: only the life floor may let it through (nobody untethered could take it).
                v.LifeFloor = need.Class == WorkClass.Life && ((need.Flags & FreeFlags.LifeFloor) != 0 || Roster.Alternatives(need, bot) == 0);
            }
            verdicts[key] = v;
            // Refused by the tether: once per tether lease, not each time the site asks.
            if (tether != null && !free && refused == Roster.TetherWhyNot(bot, need) && !(told.TryGetValue(key, out var said) && said == tether))
            {
                string why = refused;
                told[key] = tether;
                Journal.Note(Journal.Fuel, $"{bot.Name} {why}，不接：{WorkOf(site)}");
            }
            return free;
        }

        /// <summary>
        /// Transitional (2.22.9 K1): a site's own pick with the life floor (IMPL 3.4 rule 3): <paramref name="pick"/> runs the
        /// site's whole loop with a need; when it finds nobody for Life work while a tether is out, it runs once more with
        /// <see cref="FreeFlags.LifeFloor"/> (a tethered bot refused only by its tether may go), and a tethered bot picked
        /// then hands its tether back (<see cref="LifeFloor"/>; not when only <paramref name="looking"/>: an estimate that
        /// starts nothing). Board off: no tether, one pass. The K2 owners' picks move onto the board (D-6.16); deleted at the
        /// K1 merge once LINT R36 shows no caller (NOTES-K1).
        /// </summary>
        public static Character PickWithFloor(in FreeNeed need, string site, Func<FreeNeed, Character> pick, bool looking = false)
        {
            var best = pick(need);
            if (best != null || need.Class != WorkClass.Life || Leases.TetherCount == 0 || !WorkBoard.Active) { return best; }
            best = pick(need.With(FreeFlags.LifeFloor));
            if (best != null && !looking) { LifeFloor(best, site); }
            return best;
        }

        /// <summary>
        /// The life floor picked <paramref name="bot"/> (nobody else by the site's whole test): its tether, if any, is handed
        /// back (Fallback: the tether's owner takes over as in 2.20.7), so the leash doesn't hold the life work back.
        /// </summary>
        public static void LifeFloor(Character bot, string site)
        {
            if (bot == null || Leases.TetherOf(bot) is not BoardLease tether) { return; }
            Journal.Note(Journal.Fuel, $"{bot.Name}：沒有別人能去，先去救人（{WorkOf(site)}），{tether.Label}交出去");
            Leases.Release(tether, LeaseEnd.Fallback, $"去救人（{WorkOf(site)}）");
        }

        /// <summary>What a site hands out, in words (the site's name when it isn't in <see cref="Planned"/>).</summary>
        internal static string WorkOf(string site)
        {
            foreach (var (name, work) in Planned)
            {
                if (name == site) { return work; }
            }
            return site;
        }

        /// <summary>A new round (another level loaded) starts the records over.</summary>
        private static void Fresh()
        {
            var level = Level.Loaded;
            if (ReferenceEquals(level, recordsOf)) { return; }
            recordsOf = level;
            verdicts.Clear();
            asked.Clear();
            told.Clear();
            errands.Clear();
            nextScan = 0.0;
        }
    }
}
