using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Husks plant a parasite with every hit that kills within minutes and turns the body into another husk, and a
    /// downed husk gets back up. Crew keep their distance (guns only, melee just in self-defence), finish downed husks
    /// from range and call them out on the radio until confirmed dead. Infections are reported with the time left and
    /// the cure: the medic counts the calyxanide aboard and crafts more when the ingredients are there.
    /// </summary>
    internal static partial class Husks
    {
        internal static Module Register() => new Module("畫皮")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Husks", Settings.Load) },
            Patches = p =>
            {
                // Husks: finish the downed from range, no melee, warn before anyone walks up to one.
                p.Patch(typeof(AIObjectiveCombat), "get_TargetEliminated", typeof(Husks), postfix: nameof(TargetEliminatedPostfix));
                // 2.22.2 M3: the husk weapon rules run first inside CloseCombat.WeaponChoicePostfix (Husks.HuskWeapon).
                p.Patch(typeof(AIObjectiveCombat), "OnCompleted", typeof(Husks), prefix: nameof(CombatCompletedPrefix));
                p.Patch(typeof(AIObjectiveFightIntruders), nameof(AIObjectiveFightIntruders.IsValidTarget), typeof(Husks), postfix: nameof(FightIntrudersValidPostfix),
                    args: new[] { typeof(Character), typeof(Character), typeof(bool) });
            }
        };

        private static readonly Identifier HuskGroup = "husk".ToIdentifier();
        private static readonly Identifier HuskInfection = "huskinfection".ToIdentifier();
        private static readonly Identifier FallbackCure = "calyxanide".ToIdentifier();
        private static ref List<ItemPrefab> allCures => ref Mine.allCures;
        private static ref List<ItemPrefab> cures => ref Mine.cures;
        private static ref int curesVersion => ref Mine.curesVersion;
        /// <summary>Which of <see cref="allCures"/> were banned when <see cref="cures"/> was made (one bit each).</summary>
        private static ref long bannedCures => ref Mine.bannedCures;

        /// <summary>
        /// The husk cure(s): whatever treats the husk infection about as well as the best treatment (item catalog,
        /// vanilla's calyxanide and modded equivalents), best first; antibiotics only hold it off and aren't one. A banned
        /// one (medical.xml &lt;Ban&gt;, ItemBans) isn't: never counted aboard, crafted or fetched.
        /// </summary>
        internal static List<ItemPrefab> Cures
        {
            get
            {
                var allCures = AllCures;
                // The ban list is read again each round (and on a reload): asked every time, without allocating.
                long banned = 0;
                for (int i = 0; i < allCures.Count && i < 64; i++) { if (ItemBans.Banned(allCures[i])) { banned |= 1L << i; } }
                if (cures == null || banned != bannedCures)
                {
                    cures = allCures.Where(c => !ItemBans.Banned(c)).ToList();
                    bannedCures = banned;
                    relevant = null;
                }
                return cures;
            }
        }

        /// <summary>The cures, banned ones too (worked out again when the item catalog is rebuilt).</summary>
        private static List<ItemPrefab> AllCures
        {
            get
            {
                if (allCures == null || curesVersion != ItemCatalog.Version)
                {
                    allCures = ItemCatalog.BestTreatments(HuskInfection);
                    curesVersion = ItemCatalog.Version;
                    if (allCures.Count == 0 && ItemPrefab.Prefabs.TryGet(FallbackCure, out ItemPrefab fallback)) { allCures.Add(fallback); }
                    cures = null;
                }
                return allCures;
            }
        }

        internal static bool IsCure(ItemPrefab prefab) => prefab != null && Cures.Any(c => c.Identifier == prefab.Identifier);

        /// <summary>What to call the cure in radio lines (the best one's name).</summary>
        private static string CureName => Cures.FirstOrDefault()?.Name.Value ?? "Calyxanide";

        private const double UpdateInterval = 1.0;
        private const double StockInterval = 5.0;
        /// <summary>After the last husk seen in the level (or infection) the cure is kept stocked this long.</summary>
        private const double ThreatMemory = 600.0;
        /// <summary>A husk down longer than this no longer keeps the crew on alert (it isn't getting up).</summary>
        private const double DownAlertLimit = 300.0;
        private const double DownRepeat = 45.0;
        private const double RateWindow = 5.0;
        private const float SelfDefenceRange = 150f;
        private const float WitnessRange = 1500f;
        private const double CraftRetry = 60.0;
        private const double ShortRetry = 10.0;
        private const double MissingRepeat = 120.0;
        private const double RunningLimit = 600.0;

        private sealed class DownState { public double Since; public bool Announced; }

        private sealed class InfectionState
        {
            public float Strength, RateStrength, Rate, Active = 75f, Transform = 85f;
            public double RateTime;
            public int Band = -1;
        }

        private sealed class Step
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public List<Item> Items;
        }

        private sealed class Plan
        {
            public Step Step;
            /// <summary>The step makes an ingredient, not the cure itself.</summary>
            public bool Intermediate;
            public string Fabricator;
            /// <summary>Why the fabricator that could make it can't start now (busy, output full).</summary>
            public string Busy;
            public List<string> Missing = new List<string>();
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjectiveFabricate Objective;
            /// <summary>2.21: its Errand lease expired (the crafter hasn't been at it for the class's limit): settled like an interrupted one.</summary>
            public bool Lapsed;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        private sealed class Running
        {
            public Fabricator Fab;
            public FabricationRecipe Recipe;
            public Character Bot;
            public double Since;
        }

        private sealed class Fetch
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjectiveGetItem Objective;
            public Item Item;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick).</summary>
            public BoardLease Lease;
        }

        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double nextStock => ref Mine.nextStock;
        private static ref double nextCraft => ref Mine.nextCraft;
        private static ref double lastThreat => ref Mine.lastThreat;
        private static ref double lastMissing => ref Mine.lastMissing;
        private static ref bool briefed => ref Mine.briefed;
        private static Dictionary<Character, DownState> down => Mine.down;
        private static Dictionary<Character, double> lastDownCall => Mine.lastDownCall;
        private static Dictionary<Character, InfectionState> infected => Mine.infected;
        private static HashSet<Character> needsCure => Mine.needsCure;
        private static Dictionary<Character, (double Time, bool Value)> guns => Mine.guns;
        private static ref List<AfflictionPrefabHusk> huskAfflictions => ref Mine.huskAfflictions;
        private static ref HashSet<ItemPrefab> relevant => ref Mine.relevant;
        private static ref int cureAboard => ref Mine.cureAboard;
        private static ref int cureReachable => ref Mine.cureReachable;
        private static ref int antibiotics => ref Mine.antibiotics;
        private static ref Job job => ref Mine.job;
        private static ref Running running => ref Mine.running;
        private static ref Fetch fetch => ref Mine.fetch;

        public static void Reset()
        {
            nextUpdate = nextStock = nextCraft = 0;
            lastThreat = lastMissing = double.NegativeInfinity;
            briefed = false;
            down.Clear();
            lastDownCall.Clear();
            infected.Clear();
            needsCure.Clear();
            guns.Clear();
            huskAfflictions = null;
            relevant = null;
            allCures = cures = null;
            cureAboard = cureReachable = antibiotics = 0;
            job = null;
            running = null;
            fetch = null;
            ResetCureBoard();
            HuskMeds.Reset();
        }

        private static bool Active => Config.Enabled && Settings.Enabled && Config.IsAuthority;

        // ---------- detection ----------

        internal static bool IsHusk(Character c) =>
            c != null && !c.IsHuman &&
            (c.IsHusk || c.Group == HuskGroup || c.SpeciesName.Value.IndexOf("husk", StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool PlayingDead(Character c) => c.AIController is EnemyAIController ai && ai.State == AIState.PlayDead;

        /// <summary>A husk out cold or playing dead: not attacking now, but it gets back up.</summary>
        internal static bool IsDown(Character c) =>
            IsHusk(c) && !c.Removed && !c.IsDead && (c.IsIncapacitated || c.IsUnconscious || PlayingDead(c));

        private static bool StaleDown(Character c) => down.TryGetValue(c, out var s) && GameClock.Now - s.Since > DownAlertLimit;

        /// <summary>An unconscious husk aboard is still an intruder: no standing down until it is dead.</summary>
        internal static bool StaysHostile(Character c) =>
            Config.Enabled && Settings.Enabled && IsHusk(c) && !StaleDown(c) &&
            Submarine.MainSub != null && HomeScope.IsAtHome(c);

        /// <summary>Calyxanide aboard within a bot's reach (or carried).</summary>
        internal static bool CureAtHand => cureReachable > 0;

        /// <summary>Infected crewmate while calyxanide is within a bot's reach: treat now, whatever the vitality.</summary>
        internal static bool NeedsCure(Character c) =>
            Config.Enabled && Settings.Enabled && c != null && !c.Removed && !c.IsDead && cureReachable > 0 && needsCure.Contains(c);

        /// <summary>A gun that is loaded or has spare ammo on the bot (cached for a second).</summary>
        internal static bool HasGun(Character bot)
        {
            if (bot?.Inventory == null) { return false; }
            double now = GameClock.Now;
            if (guns.TryGetValue(bot, out var cached) && now - cached.Time < 1.0) { return cached.Value; }
            bool value = bot.Inventory.FindAllItems(i =>
                i.Condition > 0f && Weapons.Get(i) is WeaponInfo info && info.IsWeapon && info.Ranged &&
                (Armory.IsLoaded(i, bot, info) || Armory.SpareAmmo(bot, info) > 0f), recursive: true).Count > 0;
            guns[bot] = (now, value);
            return value;
        }

        // ---------- update ----------

        internal static void Update()
        {
            if (!Active) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            WorldState.Refresh();
            bool stock = now >= nextStock;
            if (stock)
            {
                nextStock = now + StockInterval;
                Count();
            }
            TrackHusks(mainSub, now);
            TrackInfections(now);
            HuskMeds.Update(mainSub);
            if (stock) { Craft(now); }
            Prune();
        }

        private static void Prune()
        {
            foreach (var c in down.Keys.Where(c => c.Removed).ToList()) { down.Remove(c); }
            foreach (var c in lastDownCall.Keys.Where(c => c.Removed).ToList()) { lastDownCall.Remove(c); }
            foreach (var c in infected.Keys.Where(c => c.Removed).ToList()) { infected.Remove(c); }
            foreach (var c in guns.Keys.Where(c => c.Removed).ToList()) { guns.Remove(c); }
        }

        private static void TrackHusks(Submarine mainSub, double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.OnOurTeam() || !IsHusk(c)) { continue; }
                if (c.IsDead)
                {
                    down.Remove(c);
                    if (lastDownCall.Remove(c) && Settings.Announce && HomeScope.IsAtHome(c))
                    {
                        Say(Witness(c) ?? Reporter(null), Talk.Report, $"{c.DisplayName}確認死亡，可以靠近了。", $"cwphuskdead{c.ID}", 60f);
                        Log.Line($"[CWP] 畫皮：{c.DisplayName} 確認死亡（{Room(c)}）", Color.LightGreen);
                    }
                    continue;
                }
                // Husks anywhere in the level (wrecks, missions) are reason enough to keep a cure in stock.
                lastThreat = now;
                if (!HomeScope.IsAtHome(c)) { down.Remove(c); continue; }
                if (!briefed && WorldState.Intruders.Contains(c)) { Brief(c); }
                if (!IsDown(c)) { down.Remove(c); continue; }
                if (!down.TryGetValue(c, out var state)) { down[c] = state = new DownState { Since = now }; }
                if (state.Announced || !Settings.Announce) { continue; }
                var witness = Witness(c);
                if (witness != null) { AnnounceDown(c, witness, now, $"cwphuskdown{c.ID}"); }
            }
        }

        private static void Brief(Character husk)
        {
            briefed = true;
            if (!Settings.Announce) { return; }
            var speaker = Witness(husk) ?? Reporter(null);
            Say(speaker, Talk.Alert, "注意，上船的是畫皮！被它打中會感染寄生蟲，幾分鐘內致命、死後還會屍變。別近戰，用槍保持距離；" +
                "倒地的畫皮會再爬起來，確認死亡前別靠近；被抓傷的人馬上找醫生。", "cwphuskbrief", 300f);
            var medic = Reporter(null);
            string stock = cureAboard > 0
                ? $"醫務報告：船上有 {cureAboard} 支 {CureName}（寄生蟲解藥），被抓傷就來找我。"
                : $"醫務報告：船上沒有 {CureName}！" + PlanText(MakePlan(Crafter() ?? medic));
            Say(medic, Talk.Report, stock, "cwphuskstock", 120f, medic == speaker ? 4f : 1f);
            Log.Line($"[CWP] 畫皮登艦（{husk.DisplayName}）：已廣播應對方式；{stock}", Color.Orange);
        }

        private static void AnnounceDown(Character husk, Character speaker, double now, string id)
        {
            if (!down.TryGetValue(husk, out var state)) { down[husk] = state = new DownState { Since = now }; }
            state.Announced = true;
            if (lastDownCall.TryGetValue(husk, out double last) && now - last < DownRepeat) { return; }
            lastDownCall[husk] = now;
            string how = PlayingDead(husk) ? "在裝死" : "倒下了";
            string finish = HasGun(speaker) ? "我用槍補到它死。" : $"有槍的從遠處補槍，或打一針 {CureName}。";
            Say(speaker, Talk.Alert, $"{husk.DisplayName}{how}（{Room(husk)}），還沒死，會再爬起來！別靠近、別搜屍，{finish}", id, 30f);
            Log.Line($"[CWP] 畫皮：{husk.DisplayName} {how}（{Room(husk)}），{speaker.Name} 已警告勿靠近", Color.Orange);
        }
    }
}
