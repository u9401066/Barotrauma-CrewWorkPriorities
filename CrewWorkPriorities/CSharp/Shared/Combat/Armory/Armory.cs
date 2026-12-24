using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Boarding response: when hostiles get inside, hands the sub's spare weapons to bots with an
    /// &lt;Arm&gt; entry (lowest rank first, then highest weapons skill), tops up their ammo and,
    /// once it has been quiet for a while, puts issued weapons back where they were taken from.
    /// </summary>
    internal static partial class Armory
    {
        internal static Module Register() => new Module("被登艦配槍")
        {
            Tick = (m, c) => Update(),
            // The weapon rules go into the item catalog, which is rebuilt right after them.
            Sections = new[] { new SettingsSection("Armory", Settings.Load) { BeforeCatalog = true } },
            // Ammo-aware weapon choice in a fight (an empty gun with nothing to reload it is worth nothing) runs last inside
            // CloseCombat.WeaponChoicePostfix since 2.22.2 M3 (Armory.EmptyWeapon).
        };

        private const double PlanInterval = 1.0;
        private const double FailCooldown = 60.0;
        /// <summary>2.26.2: the same for a bot with nothing to fight with while enemies are inside.</summary>
        private const double FailUnarmed = 15.0;
        /// <summary>2.26.2: with everyone armed and nobody inside the draw is planned this often (s).</summary>
        private const double RestInterval = 5.0;
        private const double ReturnRetry = 30.0;
        private const int MaxReturnAttempts = 3;
        /// <summary>A held gun that is empty with nothing to reload it: anything usable beats it.</summary>
        private const float UselessScore = 0.5f;
        private const float AmmoPriorityOffset = 0.25f;

        private static readonly Identifier WeaponsSkill = "weapons".ToIdentifier();
        private static readonly Identifier DontTakeItems = "donttakeitems".ToIdentifier();
        private static readonly InvSlotType[] LimbSlots =
        {
            InvSlotType.Bag, InvSlotType.Head, InvSlotType.InnerClothes, InvSlotType.OuterClothes, InvSlotType.Headset, InvSlotType.Card
        };

        private sealed class Pending
        {
            public AIObjective Objective;
            public Item Weapon;
            public ItemContainer Origin;
            public bool Keep;
            /// <summary>2.25.0: a heavy weapon for a bot that can fight with what it has (called off when the enemy would be first).</summary>
            public bool Upgrade;
        }

        private sealed class Issue
        {
            public Character Bot;
            public ItemContainer Origin;
            /// <summary>Where the return trip takes it (its home by the storage plan, else where it came from).</summary>
            public ItemContainer Target;
            public AIObjective Objective;
            public int Attempts;
            public double NextTry;
        }

        private sealed class AmmoState
        {
            public AIObjective Objective;
            /// <summary>2.25.0: the weapon the rounds are for.</summary>
            public Item Gun;
            /// <summary>2.26.2: the rounds it went for.</summary>
            public Item Rounds;
            public float UnitsAtStart;
            /// <summary>2.26.2: when its last trip ended, and whether that brought any or was cut short (<see cref="GunRules.MayGoForRounds"/>).</summary>
            public double EndedAt = double.NegativeInfinity;
            public bool Gained;
            /// <summary>8C-12: the trip is a sortie's top-up (counted only once it brought rounds: review combat-8).</summary>
            public bool Sortie;
        }

        private static ref double nextPlan => ref Mine.nextPlan;
        private static ref double nextDeal => ref Mine.nextDeal;
        private static ref DrawCause planned => ref Mine.planned;
        private static ref bool wasBoarded => ref Mine.wasBoarded;
        private static Dictionary<Character, Pending> pending => Mine.pending;
        private static Dictionary<Item, Issue> issued => Mine.issued;

        internal static bool IsIssued(Item item) => issued.ContainsKey(item);

        /// <summary>2.21.3: the armory is still arming the bot (a weapon pending for it or a handover under way): weapons come before armour (CombatGear IB7).</summary>
        internal static bool Arming(Character bot) => bot != null && (pending.ContainsKey(bot) || handovers.ContainsKey(bot));

        /// <summary>2.21.3 review fix 2: the armory would issue to this bot (it is on, and the bot has no player order: Distribute skips those).</summary>
        internal static bool WouldIssueTo(Character bot) => Settings.Enabled && !Escort.HasActiveOrders(ManagerOf(bot));

        /// <summary>2.21.3 review fix 2: the weapon is already promised to a bot (pending or being handed over), other than <paramref name="but"/>.</summary>
        internal static bool Promised(Item weapon, Character but = null) => weapon != null &&
            (pending.Any(p => p.Key != but && p.Value.Weapon == weapon) || handovers.Any(h => h.Key != but && h.Value.Weapon == weapon));
        private static Dictionary<(Character, Item), double> failed => Mine.failed;
        private static Dictionary<Character, AmmoState> ammo => Mine.ammo;
        private static Dictionary<Character, string> shortfalls => Mine.shortfalls;
        private static HashSet<Character> reported => Mine.reported;

        public static int SpareWeapons { get => Mine.SpareWeapons; private set => Mine.SpareWeapons = value; }
        public static int LockedWeapons { get => Mine.LockedWeapons; private set => Mine.LockedWeapons = value; }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>Husks aboard: melee means infection, so getting a gun beats the bot's other work (the medic's included).</summary>
        internal static bool HuskBoarding => WorldState.Intruders.Any(Husks.IsHusk);

        private static float ArmPriority(ArmEntry arm) => HuskBoarding ? Math.Max(arm.Priority, Config.DefaultArmPriority) : arm.Priority;

        public static void Update()
        {
            if (!Config.Enabled || !Settings.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextPlan, now, PlanInterval)) { return; }

            WorldState.Refresh();
            CallOffLate(now);
            Settle(now);
            bool boarded = WorldState.Boarded;
            if (boarded != wasBoarded)
            {
                wasBoarded = boarded;
                if (boarded)
                {
                    string who = string.Join(", ", WorldState.Intruders.Take(5).Select(c => c.DisplayName));
                    Log.Key(LogArea.Combat, $"[CWP] 入侵警報：船內有 {WorldState.Intruders.Count} 個敵人（{who}），開始配發武器", Color.LightBlue);
                }
                else
                {
                    shortfalls.Clear();
                    reported.Clear();
                    lockedAnnounced = false;
                    Log.Line(Settings.ReturnAfter >= 0
                        ? $"[CWP] 入侵解除，{Settings.ReturnAfter:0} 秒內沒有新敵人就歸還配發的武器（{issued.Count} 把）"
                        : "[CWP] 入侵解除", Color.LightGreen);
                }
            }

            NoteCause(CauseNow(boarded), now);
            if (!Drawing || PlanDue(now))
            {
                // 2.22.7 (K4): the board's hand-over wants are found again by each plan (Armory.Board.cs).
                StaleWants();
                if (Drawing) { Distribute(now); }
            }
            // An order to fight arms the bot that has it; the others' weapons go back meanwhile.
            if ((!Drawing || cause == DrawCause.Order) && Settings.ReturnAfter >= 0 && now - Math.Max(WorldState.LastBoardedTime, Drawing ? lastAlarm : lastDraw) >= ReturnWait) { ReturnWeapons(now); }
        }

        /// <summary>
        /// 2.26.2: a plan each second while enemies are inside, somebody is on his way, or the cause is new; else every few seconds. (A
        /// quarter of an hour of alarm with everyone armed planned every second: 6.4 ms/s of the server's time.)
        /// </summary>
        private static bool PlanDue(double now)
        {
            bool busy = wasBoarded || planned != cause || pending.Count > 0 || handovers.Count > 0 || ammo.Any(a => UnderWay(a.Key, a.Value));
            planned = cause;
            return Cadence.Due(ref nextDeal, now, RestInterval) || busy;
        }

        // ---------- bookkeeping ----------

        private static void Settle(double now)
        {
            foreach (var pair in ammo)
            {
                if (UnderWay(pair.Key, pair.Value) && LeftBe(pair.Key) is string why) { Executor.Trips.Drop(ManagerOf(pair.Key), pair.Value.Objective, TripEnd.Preempted, why); }
            }
            foreach (var pair in pending.ToList())
            {
                var bot = pair.Key;
                var p = pair.Value;
                var manager = ManagerOf(bot);
                if (manager != null && !bot.IsDead && manager.Objectives.Contains(p.Objective))
                {
                    if (LeftBe(bot) is not string why) { continue; }
                    Executor.Trips.Drop(manager, p.Objective, TripEnd.Preempted, why);
                }
                pending.Remove(bot);
                if (bot.Removed || bot.IsDead || p.Weapon.Removed) { continue; }
                if (p.Weapon.GetRootInventoryOwner() == bot)
                {
                    if (!p.Keep) { NoteIssued(bot, p.Weapon, p.Origin); }
                    LeaveHere(bot, p.Origin, p.Weapon);
                }
                else if (p.Objective.Abandon && LeftBe(bot) == null)
                {
                    // 2.26.2: no way there is the cabinet's matter, not the gun's: the next one in the same cabinet was tried at once.
                    failed[(bot, p.Weapon.RootContainer ?? p.Weapon)] = now + (p.Upgrade || !wasBoarded ? FailCooldown : FailUnarmed);
                    Log.Line($"[CWP] {bot.Name} 沒拿到 {p.Weapon.Name}（路線不通或被上鎖？），改找其他武器", Color.Orange);
                }
                else if (Drawing && !Cleared)
                {
                    // Taken off the queue by something more urgent (suiting up for the flood): not the weapon's fault. Called off because
                    // the enemy is gone or the alarm is over: nothing is handed out later, and the trip's own end says why.
                    Log.Line($"[CWP] {bot.Name} 領 {p.Weapon.Name} 被更急的事打斷 → 稍後重新配發", Color.LightBlue);
                }
            }
            foreach (var key in failed.Where(f => f.Value <= now).Select(f => f.Key).ToList()) { failed.Remove(key); }
            SettleHandovers(now);
            foreach (var bot in ammo.Keys.Where(c => c.Removed || c.IsDead).ToList()) { ammo.Remove(bot); }
        }

        /// <summary>The bot has a weapon the armory gave it, out of a cabinet: its until the alarm is over (<see cref="ReturnWeapons"/>).</summary>
        private static void NoteIssued(Character bot, Item weapon, ItemContainer origin)
        {
            if (origin?.Item == null || (issued.TryGetValue(weapon, out var before) && before.Bot == bot)) { return; }
            issued[weapon] = new Issue { Bot = bot, Origin = origin };
            CarryLedger.Claim(bot, weapon, "登艦配槍", "登艦時配發（入侵結束後歸還）", () => IsIssued(weapon));
        }

        /// <summary>The bot didn't get this one, or anything out of its cabinet, a moment ago.</summary>
        private static bool FailedLately(Character bot, Item weapon) => failed.ContainsKey((bot, weapon)) || (weapon.RootContainer is Item place && failed.ContainsKey((bot, place)));

        /// <summary>2.26.2: an escort hands it back itself (AIObjectiveEscort.RetireReplaced): no longer the armory's.</summary>
        internal static void Unissue(Item weapon) => issued.Remove(weapon);

        // ---------- reporting ----------

        public static string Summary()
        {
            if (!Settings.Enabled) { return "防衛：已停用（<Armory enabled=\"false\">）"; }
            string state = WorldState.Boarded ? $"登艦中（入侵者 {WorldState.Intruders.Count}）" : "平時";
            // Outside boardings Distribute doesn't run, so count the loose weapons on demand.
            string spare = WorldState.Boarded
                ? $"{SpareWeapons}（上鎖 {LockedWeapons}）"
                : Item.ItemList.Count(IsLoose).ToString();
            return $"防衛：{state}｜可用備用武器 {spare}｜配發中 {pending.Count}｜待歸還 {issued.Count}{DrawSummary()}" + (SortieTopUps > 0 ? $"｜自行出艙只補彈藥 {SortieTopUps} 次（armoryammo）" : "");
        }

        public static string DescribeBot(Character bot, ArmEntry arm)
        {
            var held = BestHeld(bot, arm, out _);
            string text = held == null ? "無" : held.Name;
            if (held != null)
            {
                var info = Weapons.Get(held);
                if (info.Ammo.Length > 0) { text += $"（{(IsLoaded(held, bot, info) ? "已裝填" : "未裝填")}，備彈 {SpareAmmo(bot, info):0.#}/{arm.Ammo}）"; }
            }
            if (pending.TryGetValue(bot, out var p)) { text += $"｜正在領取 {p.Weapon.Name}"; }
            if (shortfalls.TryGetValue(bot, out var reason)) { text += $"｜{reason}"; }
            return $"武器（順位{arm.Rank}）：{text}";
        }
    }
}
