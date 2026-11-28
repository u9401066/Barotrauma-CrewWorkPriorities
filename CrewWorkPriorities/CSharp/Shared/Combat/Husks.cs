using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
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
    internal static class Husks
    {
        /// <summary>
        /// &lt;Husks&gt;: no melee, finish the downed from range, radio warnings, infection reports, calyxanide crafting
        /// (the antibiotics attributes of the same element: <see cref="HuskMeds.Settings"/>).
        /// </summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool MeleeGuard = true;
            public static bool Finish = true;
            public static bool Announce = true;
            public static bool Craft = true;
            public static int Stock = 1;
            public static float StockPriority = 40f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                MeleeGuard = r.Bool("meleeguard", true);
                Finish = r.Bool("finish", true);
                Announce = r.Bool("announce", true);
                Craft = r.Bool("craft", true);
                Stock = r.Int("stock", 1, 0, 10);
                StockPriority = r.Priority("stockpriority", 40f);
                HuskMeds.Settings.Load(r);
            }
        }

        private static readonly Identifier HuskGroup = "husk".ToIdentifier();
        private static readonly Identifier HuskInfection = "huskinfection".ToIdentifier();
        private static readonly Identifier FallbackCure = "calyxanide".ToIdentifier();
        private static List<ItemPrefab> cures;
        private static int curesVersion = -1;

        /// <summary>
        /// The husk cure(s): whatever treats the husk infection about as well as the best treatment (item catalog,
        /// vanilla's calyxanide and modded equivalents), best first; antibiotics only hold it off and aren't one.
        /// </summary>
        internal static List<ItemPrefab> Cures
        {
            get
            {
                if (cures != null && curesVersion == ItemCatalog.Version) { return cures; }
                cures = ItemCatalog.BestTreatments(HuskInfection);
                curesVersion = ItemCatalog.Version;
                relevant = null;
                if (cures.Count == 0 && ItemPrefab.Prefabs.TryGet(FallbackCure, out ItemPrefab fallback)) { cures.Add(fallback); }
                return cures;
            }
        }

        internal static bool IsCure(ItemPrefab prefab) => prefab != null && Cures.Any(c => c.Identifier == prefab.Identifier);

        /// <summary>What to call the cure in radio lines (the best one's name).</summary>
        private static string CureName => Cures.FirstOrDefault()?.Name.Value ?? "Calyxanide";
        private static readonly Identifier DontTakeItems = "donttakeitems".ToIdentifier();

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
            public List<string> Missing = new List<string>();
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjectiveFabricate Objective;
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
        }

        private static double nextUpdate, nextStock, nextCraft;
        private static double lastThreat = double.NegativeInfinity, lastMissing = double.NegativeInfinity;
        private static bool briefed;
        private static readonly Dictionary<Character, DownState> down = new Dictionary<Character, DownState>();
        private static readonly Dictionary<Character, double> lastDownCall = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, InfectionState> infected = new Dictionary<Character, InfectionState>();
        private static readonly HashSet<Character> needsCure = new HashSet<Character>();
        private static readonly Dictionary<Character, (double Time, bool Value)> guns = new Dictionary<Character, (double, bool)>();
        private static List<AfflictionPrefabHusk> huskAfflictions;
        private static HashSet<ItemPrefab> relevant;
        private static int cureAboard, cureReachable, antibiotics;
        private static Job job;
        private static Running running;
        private static Fetch fetch;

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
            cures = null;
            cureAboard = cureReachable = antibiotics = 0;
            job = null;
            running = null;
            fetch = null;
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

        private static bool StaleDown(Character c) => down.TryGetValue(c, out var s) && Timing.TotalTime - s.Since > DownAlertLimit;

        /// <summary>An unconscious husk aboard is still an intruder: no standing down until it is dead.</summary>
        internal static bool StaysHostile(Character c) =>
            Config.Enabled && Settings.Enabled && IsHusk(c) && !StaleDown(c) &&
            Submarine.MainSub is Submarine mainSub && WorldState.IsInside(c, mainSub);

        /// <summary>Infected crewmate while calyxanide is within a bot's reach: treat now, whatever the vitality.</summary>
        /// <summary>Calyxanide aboard within a bot's reach (or carried).</summary>
        internal static bool CureAtHand => cureReachable > 0;

        internal static bool NeedsCure(Character c) =>
            Config.Enabled && Settings.Enabled && c != null && !c.Removed && !c.IsDead && cureReachable > 0 && needsCure.Contains(c);

        /// <summary>A gun that is loaded or has spare ammo on the bot (cached for a second).</summary>
        internal static bool HasGun(Character bot)
        {
            if (bot?.Inventory == null) { return false; }
            double now = Timing.TotalTime;
            if (guns.TryGetValue(bot, out var cached) && now - cached.Time < 1.0) { return cached.Value; }
            bool value = bot.Inventory.FindAllItems(i =>
                i.Condition > 0f && Weapons.Get(i) is WeaponInfo info && info.IsWeapon && info.Ranged &&
                (Armory.IsLoaded(i, bot, info) || Armory.SpareAmmo(bot, info) > 0f), recursive: true).Count > 0;
            guns[bot] = (now, value);
            return value;
        }

        // ---------- patches ----------

        /// <summary>A downed husk regenerates: bots with a gun keep shooting until it is dead.</summary>
        public static void TargetEliminatedPostfix(AIObjectiveCombat __instance, ref bool __result)
        {
            try
            {
                if (!__result || !Active || !Settings.Finish) { return; }
                var enemy = __instance.Enemy;
                var bot = __instance.character;
                if (!IsDown(enemy) || __instance.Mode is not (AIObjectiveCombat.CombatMode.Offensive or AIObjectiveCombat.CombatMode.Defensive)) { return; }
                if (!Config.IsManagedBot(bot) || StaleDown(enemy) || Submarine.MainSub is not Submarine mainSub || !WorldState.IsInside(enemy, mainSub)) { return; }
                if (!HasGun(bot)) { return; }
                __result = false;
            }
            catch (Exception e) { Patches.Log("Combat.TargetEliminated", e); }
        }

        /// <summary>Vanilla drops unconscious intruders as targets; a downed husk aboard stays one for bots with a gun.</summary>
        public static void FightIntrudersValidPostfix(Character target, Character character, ref bool __result)
        {
            try
            {
                if (__result || !Active || !Settings.Finish || target == null || character == null) { return; }
                if (!IsDown(target) || target.InDetectable || target.IsHandcuffed || StaleDown(target)) { return; }
                if (Submarine.MainSub is not Submarine mainSub || !WorldState.IsInside(target, mainSub) || !WorldState.IsCrewSub(character.Submarine)) { return; }
                if (!Config.IsManagedBot(character) || HumanAIController.IsFriendly(character, target) || !HasGun(character)) { return; }
                __result = true;
            }
            catch (Exception e) { Patches.Log("FightIntruders.IsValidTarget", e); }
        }

        /// <summary>
        /// Weapon choice: an empty gun with ammo in the pocket beats a screwdriver (vanilla scores it 0 up close), and
        /// against husks melee only counts in self-defence: no gun and the husk right on top of the bot.
        /// </summary>
        public static void WeaponPriorityPostfix(AIObjectiveCombat __instance, ItemComponent weapon, ref float __result)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || weapon?.Item == null) { return; }
                var bot = __instance.character;
                if (!Config.IsManagedBot(bot)) { return; }
                if (weapon is RangedWeapon)
                {
                    if (__result > 0f) { return; }
                    var info = Weapons.Get(weapon.Item);
                    if (info != null && info.Ranged && !Armory.IsLoaded(weapon.Item, bot, info) && Armory.SpareAmmo(bot, info) > 0f)
                    {
                        __result = weapon.CombatPriority * 0.75f;
                    }
                    return;
                }
                if (__result <= 0f || weapon is not MeleeWeapon || !Settings.Enabled || !Settings.MeleeGuard) { return; }
                var enemy = __instance.Enemy;
                if (!IsHusk(enemy)) { return; }
                bool latched = EnemyAIController.IsLatchedTo(enemy, bot);
                if (IsDown(enemy) || HasGun(bot) || (!latched && !__instance.IsEnemyClose(SelfDefenceRange))) { __result = 0f; }
            }
            catch (Exception e) { Patches.Log("Combat.GetWeaponPriority", e); }
        }

        /// <summary>Vanilla shouts "target down" at an unconscious husk; say it isn't dead instead (same id, so vanilla's is dropped).</summary>
        public static void CombatCompletedPrefix(AIObjectiveCombat __instance)
        {
            try
            {
                if (!Active || !Settings.Announce) { return; }
                var enemy = __instance.Enemy;
                var bot = __instance.character;
                if (!IsDown(enemy) || !Speaks(bot) || Submarine.MainSub is not Submarine mainSub || !WorldState.IsInside(enemy, mainSub)) { return; }
                double now = Timing.TotalTime;
                bot.DisableLine("targetdown");
                if (lastDownCall.TryGetValue(enemy, out double last) && now - last < DownRepeat)
                {
                    // Vanilla's own id: its "target down" line for this kill stays quiet too.
                    Say(bot, Talk.Alert, $"{enemy.DisplayName}還沒死，別靠近！", "targetdown", 30f);
                    return;
                }
                AnnounceDown(enemy, bot, now, "targetdown");
            }
            catch (Exception e) { Patches.Log("Combat.OnCompleted", e); }
        }

        // ---------- update ----------

        internal static void Update()
        {
            if (!Active) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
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
                if (c.Removed || c.IsOnPlayerTeam || !IsHusk(c)) { continue; }
                if (c.IsDead)
                {
                    down.Remove(c);
                    if (lastDownCall.Remove(c) && Settings.Announce && WorldState.IsInside(c, mainSub))
                    {
                        Say(Witness(c) ?? Reporter(null), Talk.Report, $"{c.DisplayName}確認死亡，可以靠近了。", $"cwphuskdead{c.ID}", 60f);
                        DebugConsole.NewMessage($"[CWP] 畫皮：{c.DisplayName} 確認死亡（{Room(c)}）", Color.LightGreen);
                    }
                    continue;
                }
                // Husks anywhere in the level (wrecks, missions) are reason enough to keep a cure in stock.
                lastThreat = now;
                if (!WorldState.IsInside(c, mainSub)) { down.Remove(c); continue; }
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
            DebugConsole.NewMessage($"[CWP] 畫皮登艦（{husk.DisplayName}）：已廣播應對方式；{stock}", Color.Orange);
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
            DebugConsole.NewMessage($"[CWP] 畫皮：{husk.DisplayName} {how}（{Room(husk)}），{speaker.Name} 已警告勿靠近", Color.Orange);
        }

        // ---------- infections ----------

        private static List<AfflictionPrefabHusk> HuskAfflictions() =>
            huskAfflictions ??= AfflictionPrefab.Prefabs.OfType<AfflictionPrefabHusk>().ToList();

        internal static float Strength(Character c, out AfflictionPrefabHusk prefab)
        {
            prefab = null;
            float max = 0f;
            foreach (var p in HuskAfflictions())
            {
                // Symbiosis is a buff, not the parasite eating someone.
                if (p.IsBuff) { continue; }
                float s = c.CharacterHealth.GetAfflictionStrengthByIdentifier(p.Identifier, true);
                if (s > max) { max = s; prefab = p; }
            }
            return max;
        }

        private static void TrackInfections(double now)
        {
            needsCure.Clear();
            if (HuskAfflictions().Count == 0) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || !c.IsHuman || !c.IsOnPlayerTeam) { continue; }
                infected.TryGetValue(c, out var s);
                if (c.IsDead)
                {
                    if (s != null)
                    {
                        infected.Remove(c);
                        OnDeath(c, s);
                    }
                    continue;
                }
                float strength = Strength(c, out var prefab);
                float treat = Math.Max(1f, prefab?.TreatmentThreshold ?? 5f);
                if (s == null)
                {
                    if (strength < treat) { continue; }
                    s = new InfectionState { RateStrength = strength, RateTime = now };
                    infected[c] = s;
                }
                if (prefab != null)
                {
                    s.Active = prefab.ActiveThreshold;
                    s.Transform = prefab.TransformThresholdOnDeath;
                }
                if (now - s.RateTime >= RateWindow)
                {
                    s.Rate = (strength - s.RateStrength) / (float)(now - s.RateTime);
                    s.RateStrength = strength;
                    s.RateTime = now;
                }
                s.Strength = strength;
                if (strength < 1f)
                {
                    infected.Remove(c);
                    if (s.Band >= 0)
                    {
                        if (Settings.Announce) { Say(Reporter(c), Talk.Report, $"{c.Name} 的寄生蟲已經清除了。", $"cwpinfectclear{c.ID}", 30f); }
                        DebugConsole.NewMessage($"[CWP] 寄生蟲：{c.Name} 已清除", Color.LightGreen);
                    }
                    continue;
                }
                lastThreat = now;
                if (strength < treat) { continue; }
                needsCure.Add(c);
                int band = strength >= s.Active ? 3 : strength >= 50f ? 2 : strength >= 25f ? 1 : 0;
                if (band <= s.Band) { continue; }
                s.Band = band;
                Report(c, s);
            }
        }

        private static void Report(Character patient, InfectionState s)
        {
            var reporter = Reporter(patient);
            string who = reporter == patient ? "我" : patient.Name;
            string eta = "";
            if (s.Rate > 0.02f && s.Strength < s.Active) { eta = $"，約 {Duration((s.Active - s.Strength) / s.Rate)} 後進入末期"; }
            string text = s.Band switch
            {
                0 when reporter == patient => $"我被畫皮抓傷，感染了寄生蟲（{s.Strength:0}%）{eta}！",
                0 => $"{patient.Name} 感染了畫皮寄生蟲（{s.Strength:0}%）{eta}！",
                3 => $"{who}的寄生蟲已到末期（{s.Strength:0}%）！這時死掉會屍變成畫皮，{CureName} 要馬上打！",
                _ => $"{who}的寄生蟲升到 {s.Strength:0}%{eta}！"
            };
            if (Patches.IsPlayerPatient(patient))
            {
                text += WorldState.IsCaregiver(reporter) ? " 先退出戰鬥、別再近戰，到我這裡治療。" : " 先退出戰鬥、別再近戰，快找醫生。";
            }
            string cure = CureLine(patient, reporter, s);
            DebugConsole.NewMessage($"[CWP] 寄生蟲：{patient.Name} {s.Strength:0}%（每秒 +{Math.Max(0f, s.Rate):0.0}）→ {cure}", Color.Orange);
            if (!Settings.Announce || reporter == null) { return; }
            Say(reporter, Talk.Alert, text, $"cwpinfect{patient.ID}", 10f);
            Say(reporter, Talk.Alert, cure, $"cwpinfectcure{patient.ID}", 10f, 2f);
        }

        private static string CureLine(Character patient, Character reporter, InfectionState s)
        {
            if (Patches.IsPlayerPatient(patient) && patient.Inventory?.FindAllItems(i => IsCure(i.Prefab) && i.Condition > 0f, recursive: true).Count > 0)
            {
                return $"你身上就有 {CureName}，馬上自己打一針！";
            }
            if (cureAboard > 0)
            {
                return $"船上有 {cureAboard} 支 {CureName}，" + (reporter != patient && WorldState.IsCaregiver(reporter) ? "我拿去幫你打。" : "快找醫生打一針。");
            }
            string line = $"船上沒有 {CureName}！" + PlanText(MakePlan(Crafter() ?? reporter));
            if (antibiotics > 0 && s.Strength < s.Active)
            {
                line += HuskMeds.Settings.Enabled ? " 先用抗生素壓住（75% 前有效，每分鐘一劑，會有人幫忙打）。" : " 先打抗生素拖時間（75% 前有效）。";
            }
            return line;
        }

        private static void OnDeath(Character c, InfectionState s)
        {
            if (s.Strength < 50f && s.Strength < s.Transform) { return; }
            string text = s.Strength >= s.Transform
                ? $"{c.Name} 死了，寄生蟲 {s.Strength:0}%，遺體會屍變成畫皮！大家離遠一點，用槍處理，別去搜屍。"
                : $"{c.Name} 死了，體內有畫皮寄生蟲（{s.Strength:0}%），遺體可能屍變，先別靠近。";
            DebugConsole.NewMessage($"[CWP] 寄生蟲：{text}", Color.OrangeRed);
            if (Settings.Announce) { Say(Reporter(null), Talk.Alert, text, $"cwpinfectdead{c.ID}", 60f); }
        }

        // ---------- cure stock and crafting ----------

        private static void Count()
        {
            cureAboard = cureReachable = antibiotics = 0;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f || item.Illegitimate) { continue; }
                bool cure = IsCure(item.Prefab);
                if (!cure && !HuskMeds.IsAntibiotic(item)) { continue; }
                var root = item.GetRootInventoryOwner();
                var holder = root as Character;
                if (holder != null ? holder.IsDead || !holder.IsOnPlayerTeam : !WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                if (!cure) { antibiotics++; continue; }
                cureAboard++;
                // Vanilla never takes from a fabricator ("don't take" tag); a finished one is collected first.
                if (holder == null ? !InFabricator(item) : holder.IsBot) { cureReachable++; }
            }
        }

        private static string PlanText(Plan plan)
        {
            if (plan.Fabricator == null) { return "船上沒有能合成它的製造機。"; }
            if (plan.Step == null) { return $"合成還缺：{string.Join("、", plan.Missing)}。"; }
            string target = plan.Step.Recipe.TargetItem.Name.Value;
            return plan.Intermediate
                ? $"可以先在{plan.Step.Fab.Item.Name}做{target}，再合成 {CureName}。"
                : $"材料齊全，可以在{plan.Step.Fab.Item.Name}合成。";
        }

        /// <summary>Best medic bot available (the acting medic when there is none).</summary>
        private static Character Crafter()
        {
            Character best = null;
            foreach (var c in WorldState.AvailableMedics)
            {
                if (!Config.IsManagedBot(c)) { continue; }
                if (best == null || c.GetSkillLevel(Tags.MedicalSkill) > best.GetSkillLevel(Tags.MedicalSkill)) { best = c; }
            }
            if (best != null) { return best; }
            var acting = WorldState.ActingMedic;
            return Config.IsManagedBot(acting) && WorldState.IsAvailable(acting) ? acting : null;
        }

        private static void Craft(double now)
        {
            if (!Settings.Craft) { return; }
            SettleJob(now);
            WatchRunning(now);
            SettleFetch(now);
            if (job != null || running != null || fetch != null || now < nextCraft) { return; }
            bool threat = now - lastThreat < ThreatMemory;
            if (!threat && needsCure.Count == 0) { return; }
            int want = Math.Max(needsCure.Count, Settings.Stock);
            var crafter = Crafter();
            if (crafter?.AIController is not HumanAIController ai) { return; }
            var manager = ai.ObjectiveManager;
            float priority = needsCure.Count > 0 ? Managed.MedicalTripPriority : Settings.StockPriority;
            if (Managed.Active(manager, out var busy) != null && Managed.PriorityFor(busy) >= priority) { return; }
            if (Collect(crafter, manager, priority)) { return; }
            if (cureAboard >= want) { return; }
            var plan = MakePlan(crafter);
            if (plan.Step == null)
            {
                nextCraft = now + 30.0;
                if (now - lastMissing >= MissingRepeat)
                {
                    lastMissing = now;
                    string text = $"沒辦法合成 {CureName}：" + PlanText(plan);
                    DebugConsole.NewMessage($"[CWP] {crafter.Name}：{text}", Color.Orange);
                    if (needsCure.Count > 0 && Settings.Announce) { Say(crafter, Talk.Help, text, "cwpcuremissing", 60f); }
                }
                return;
            }
            Managed.Prune(manager, below: priority);
            var step = plan.Step;
            string target = step.Recipe.TargetItem.Name.Value;
            var objective = new AIObjectiveFabricate(crafter, manager, step.Fab, step.Recipe, step.Items);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, target, priority, Cond.None) { Medical = true });
            job = new Job { Bot = crafter, Manager = manager, Objective = objective };
            string reason = needsCure.Count > 0 ? $"{needsCure.Count} 人感染" : $"備用庫存 {cureAboard}/{Settings.Stock}";
            DebugConsole.NewMessage(
                $"[CWP] {crafter.Name}：去{step.Fab.Item.Name}合成 {target}（{reason}，材料：{string.Join("、", step.Items.Select(i => i.Name))}，優先 {priority:0.#}）",
                Color.LightGreen);
        }

        private static void SettleJob(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            if (alive && !o.Started && !o.Abandon && job.Manager.Objectives.Contains(o)) { return; }
            if (o.Started)
            {
                running = new Running { Fab = o.Fabricator, Recipe = o.Recipe, Bot = job.Bot, Since = now };
                string target = o.Recipe.TargetItem.Name.Value;
                float seconds = o.Fabricator.GetRequiredTime(o.Recipe, job.Bot);
                DebugConsole.NewMessage($"[CWP] {job.Bot.Name}：開始在{o.Fabricator.Item.Name}合成 {target}（約 {seconds:0} 秒）", Color.LightGreen);
                if (Settings.Announce && IsCure(o.Recipe.TargetItem))
                {
                    Say(job.Bot, Talk.Report, $"開始在{o.Fabricator.Item.Name}合成 {CureName}，大約 {seconds:0} 秒。", "cwpcurestart", 30f);
                }
            }
            else
            {
                nextCraft = now + (o.Failure == null ? ShortRetry : CraftRetry);
                DebugConsole.NewMessage($"[CWP] {job.Bot.Name}：合成 {o.Recipe.TargetItem.Name.Value} 沒完成（{o.Failure ?? "被更重要的事打斷"}）", Color.Orange);
            }
            job = null;
        }

        private static void WatchRunning(double now)
        {
            if (running == null) { return; }
            var fab = running.Fab;
            if (!fab.Item.Removed && fab.fabricatedItem == running.Recipe && now - running.Since < RunningLimit) { return; }
            var target = running.Recipe.TargetItem;
            bool made = !fab.Item.Removed && fab.OutputContainer?.Inventory.AllItems.Any(i => i.Prefab == target) == true;
            if (made)
            {
                DebugConsole.NewMessage($"[CWP] {fab.Item.Name} 合成完成：{target.Name.Value}", Color.LightGreen);
                if (Settings.Announce && IsCure(target))
                {
                    var speaker = Speaks(running.Bot) ? running.Bot : Reporter(null);
                    Say(speaker, Talk.Report, $"{CureName} 合成好了，在{fab.Item.Name}。", "cwpcuredone", 30f);
                }
            }
            else
            {
                DebugConsole.NewMessage($"[CWP] {fab.Item.Name} 合成 {target.Name.Value} 中斷", Color.Orange);
                nextCraft = now + ShortRetry;
            }
            running = null;
        }

        internal static bool InFabricator(Item item) => item.Container?.GetComponent<Fabricator>() != null;

        /// <summary>A finished cure waiting in a fabricator: the crafter takes it so vanilla treatment can use it.</summary>
        private static bool Collect(Character bot, AIObjectiveManager manager, float priority)
        {
            var item = Item.ItemList.FirstOrDefault(i =>
                !i.Removed && IsCure(i.Prefab) && i.Condition > 0f && InFabricator(i) && i.ParentInventory?.Locked == false &&
                WorldState.IsCrewSub(i.Submarine) && !bot.IsItemTakenBySomeoneElse(i));
            if (item == null) { return false; }
            Managed.Prune(manager, below: priority);
            var objective = new AIObjectiveGetItem(bot, item, manager, equip: false)
            {
                MustBeSpecificItem = true,
                AllowStealing = false,
                SpeakIfFails = false
            };
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Craft, $"取出{item.Name}", priority, Cond.None) { Medical = true });
            fetch = new Fetch { Bot = bot, Manager = manager, Objective = objective, Item = item };
            DebugConsole.NewMessage($"[CWP] {bot.Name}：去{item.Container.Name}取出 {item.Name}", Color.LightGreen);
            return true;
        }

        private static void SettleFetch(double now)
        {
            if (fetch == null) { return; }
            var o = fetch.Objective;
            bool alive = !fetch.Bot.Removed && !fetch.Bot.IsDead;
            if (alive && !o.IsCompleted && !o.Abandon && fetch.Manager.Objectives.Contains(o)) { return; }
            if (!fetch.Item.Removed && fetch.Item.GetRootInventoryOwner() == fetch.Bot)
            {
                DebugConsole.NewMessage($"[CWP] {fetch.Bot.Name}：{fetch.Item.Name} 帶在身上了", Color.LightGreen);
            }
            else
            {
                nextCraft = now + ShortRetry;
                DebugConsole.NewMessage($"[CWP] {fetch.Bot.Name}：沒拿到 {fetch.Item.Name}", Color.Orange);
            }
            fetch = null;
        }

        private static HashSet<ItemPrefab> Relevant()
        {
            var cureList = Cures;
            if (relevant != null) { return relevant; }
            relevant = new HashSet<ItemPrefab>();
            foreach (var recipe in cureList.SelectMany(c => c.FabricationRecipes.Values))
            {
                foreach (var req in recipe.RequiredItems)
                {
                    foreach (var prefab in req.ItemPrefabs)
                    {
                        relevant.Add(prefab);
                        foreach (var sub in prefab.FabricationRecipes.Values)
                        {
                            foreach (var subReq in sub.RequiredItems) { relevant.UnionWith(subReq.ItemPrefabs); }
                        }
                    }
                }
            }
            return relevant;
        }

        internal static List<Fabricator> Fabricators()
        {
            var list = new List<Fabricator>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                if (item.GetComponent<Fabricator>() is Fabricator fab && fab.InputContainer != null && fab.OutputContainer != null) { list.Add(fab); }
            }
            return list;
        }

        internal static Fabricator FabricatorFor(List<Fabricator> fabs, FabricationRecipe recipe, Character bot)
        {
            if (recipe.RequiredMoney > 0 || recipe.HideForNonTraitors) { return null; }
            return fabs
                .Where(f => f.fabricationRecipes.ContainsKey(recipe.RecipeHash) && !f.MissingRequiredRecipe(recipe, bot) && f.Item.IsInteractable(bot) &&
                    !(f.fabricationLimits.TryGetValue(recipe.RecipeHash, out int left) && left <= 0))
                .OrderBy(f => f.fabricatedItem != null ? 1 : 0)
                .ThenBy(f => Vector2.DistanceSquared(f.Item.WorldPosition, bot.WorldPosition))
                .FirstOrDefault();
        }

        /// <summary>Ingredients the bot may use: its own, or loose/stored on our sub and not locked away. Own and nearest first.</summary>
        private static List<Item> Pool(Character bot) => Pool(bot, Relevant());

        internal static List<Item> Pool(Character bot, HashSet<ItemPrefab> wanted)
        {
            var list = new List<Item>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !wanted.Contains(item.Prefab) || item.ParentInventory?.Locked == true) { continue; }
                if (item.GetRootInventoryOwner() != bot)
                {
                    if (!TaskSpawner.IsRestockSource(item, bot) || Armory.IsLocked(item, bot) || NoTake(item)) { continue; }
                    var root = item.GetRootInventoryOwner();
                    if (!WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { continue; }
                }
                list.Add(item);
            }
            return list
                .OrderBy(i => i.GetRootInventoryOwner() == bot ? 0 : 1)
                .ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, bot.WorldPosition))
                .ToList();
        }

        private static bool NoTake(Item item)
        {
            // Fabricator slots are tagged "don't take", but leftovers and finished batches are fair game here.
            if (InFabricator(item)) { return false; }
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.HasTag(DontTakeItems)) { return true; }
            }
            return false;
        }

        /// <summary>Picks ingredients for one batch; on success they are reserved. Returns the requirements that can't be met.</summary>
        internal static List<FabricationRecipe.RequiredItem> Gather(FabricationRecipe recipe, List<Item> pool, HashSet<Item> reserved, out List<Item> items)
        {
            items = new List<Item>();
            var missing = new List<FabricationRecipe.RequiredItem>();
            var taken = new HashSet<Item>(reserved);
            foreach (var req in recipe.RequiredItems)
            {
                for (int n = 0; n < req.Amount; n++)
                {
                    var item = pool.FirstOrDefault(i => !taken.Contains(i) && req.MatchesItem(i) && req.IsConditionSuitable(i.ConditionPercentage));
                    if (item == null)
                    {
                        missing.Add(req);
                        break;
                    }
                    taken.Add(item);
                    items.Add(item);
                }
            }
            if (missing.Count == 0) { reserved.UnionWith(items); }
            return missing;
        }

        /// <summary>The cure if everything is aboard, otherwise a missing ingredient one recipe down; else what's missing.</summary>
        private static Plan MakePlan(Character bot)
        {
            var plan = new Plan();
            if (bot == null || Cures.Count == 0) { return plan; }
            var fabs = Fabricators();
            var pool = Pool(bot);
            foreach (var recipe in Cures.SelectMany(c => c.FabricationRecipes.Values))
            {
                var fab = FabricatorFor(fabs, recipe, bot);
                if (fab == null) { continue; }
                plan.Fabricator ??= fab.Item.Name;
                var reserved = new HashSet<Item>();
                var missing = Gather(recipe, pool, reserved, out var items);
                if (missing.Count == 0)
                {
                    plan.Step = new Step { Fab = fab, Recipe = recipe, Items = items };
                    plan.Intermediate = false;
                    return plan;
                }
                Step first = null;
                var still = new List<string>();
                foreach (var req in missing)
                {
                    Step sub = null;
                    List<string> subMissing = null;
                    foreach (var prefab in req.ItemPrefabs)
                    {
                        foreach (var subRecipe in prefab.FabricationRecipes.Values)
                        {
                            var subFab = FabricatorFor(fabs, subRecipe, bot);
                            if (subFab == null) { continue; }
                            var m = Gather(subRecipe, pool, reserved, out var subItems);
                            if (m.Count == 0)
                            {
                                sub = new Step { Fab = subFab, Recipe = subRecipe, Items = subItems };
                                break;
                            }
                            subMissing ??= m.Select(Describe).ToList();
                        }
                        if (sub != null) { break; }
                    }
                    if (sub != null) { first ??= sub; }
                    else { still.Add(subMissing == null ? Describe(req) : $"{Describe(req)}（可合成，缺 {string.Join("+", subMissing)}）"); }
                }
                if (still.Count == 0 && first != null && plan.Step == null)
                {
                    plan.Step = first;
                    plan.Intermediate = true;
                }
                if (plan.Missing.Count == 0 || (still.Count > 0 && still.Count < plan.Missing.Count)) { plan.Missing = still; }
            }
            return plan;
        }

        /// <summary>Ingredient name, plus who has one the bots can't take (a player, a husk corpse).</summary>
        private static string Describe(FabricationRecipe.RequiredItem req)
        {
            string name = req.FirstMatchingPrefab?.Name.Value ?? req.ItemPrefabs.FirstOrDefault()?.Name.Value ?? "?";
            if (req.Amount > 1) { name += $"×{req.Amount}"; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.Inventory == null) { continue; }
                bool player = c.IsOnPlayerTeam && !c.IsBot && !c.IsDead;
                bool corpse = c.IsDead && IsHusk(c);
                if (!player && !corpse) { continue; }
                if (c.Inventory.FindAllItems(i => req.MatchesItem(i), recursive: true).Count == 0) { continue; }
                return player ? $"{name}（{c.Name}身上有）" : $"{name}（{c.DisplayName}屍體上有）";
            }
            return name;
        }

        // ---------- speech ----------

        private static bool Speaks(Character c) =>
            c != null && !c.Removed && !c.IsDead && !c.IsIncapacitated && c.IsBot && c.IsOnPlayerTeam && c.CanSpeak;

        private static void Say(Character speaker, Talk kind, string text, string id, float cooldown, float delay = 0f)
        {
            if (!Speaks(speaker)) { return; }
            Speech.Say(speaker, kind, Topic.Husk, text, id, cooldown, delay);
        }

        /// <summary>The nearest crew bot that can see the husk.</summary>
        private static Character Witness(Character husk)
        {
            Character best = null;
            float bestDist = WitnessRange * WitnessRange;
            foreach (var c in Character.CharacterList)
            {
                if (!Speaks(c)) { continue; }
                float dist = Vector2.DistanceSquared(c.WorldPosition, husk.WorldPosition);
                if (dist >= bestDist || !Awareness.SeesThroughWindows(c, husk)) { continue; }
                best = c;
                bestDist = dist;
            }
            return best;
        }

        /// <summary>A medic bot, else the acting medic, else the patient itself (a bot), else any crew bot.</summary>
        private static Character Reporter(Character patient)
        {
            var medic = WorldState.AvailableMedics.FirstOrDefault(Speaks);
            if (medic != null) { return medic; }
            if (Speaks(WorldState.ActingMedic)) { return WorldState.ActingMedic; }
            if (Speaks(patient)) { return patient; }
            return Character.CharacterList.FirstOrDefault(Speaks);
        }

        private static string Room(Character c) => (c.CurrentHull ?? c.AnimController?.CurrentHull)?.DisplayName?.Value ?? "船上";

        private static string Duration(float seconds) =>
            seconds < 90f ? $"{seconds:0} 秒" : $"{seconds / 60f:0.#} 分鐘";
    }

    /// <summary>Brings the ingredients to a fabricator and starts one batch (the fabricator finishes it on its own).</summary>
    internal sealed class AIObjectiveFabricate : AIObjective
    {
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp fabricate".ToIdentifier();
        public override bool ConcurrentObjectives => true;

        public readonly Fabricator Fabricator;
        public readonly FabricationRecipe Recipe;
        private readonly List<Item> ingredients;
        public string Failure;
        public bool Started;
        private AIObjectiveGetItem getItem;
        private Item fetching;
        private AIObjectiveGoTo goTo;
        private int approaches;

        public AIObjectiveFabricate(Character character, AIObjectiveManager objectiveManager, Fabricator fabricator, FabricationRecipe recipe, List<Item> ingredients)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Fabricator = fabricator;
            Recipe = recipe;
            this.ingredients = ingredients;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Started;

        private void Fail(string reason)
        {
            Failure = reason;
            Abandon = true;
        }

        public override void Act(float deltaTime)
        {
            var station = Fabricator.Item;
            if (station.Removed || station.Condition <= 0f) { Fail("製造機壞了"); return; }
            if (Fabricator.fabricatedItem != null) { Fail("製造機正在做別的東西"); return; }
            var input = Fabricator.InputContainer.Inventory;
            foreach (var item in ingredients)
            {
                var root = item.GetRootInventoryOwner();
                if (item.Removed || (root is Character holder && holder != character)) { Fail($"{item.Name} 不見了"); return; }
            }
            var next = ingredients.FirstOrDefault(i => i.ParentInventory != input && i.GetRootInventoryOwner() != character);
            if (next != null)
            {
                if (fetching != next)
                {
                    RemoveSubObjective(ref getItem);
                    fetching = next;
                }
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, next, objectiveManager, equip: false, priorityModifier: 1f)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到{next.Name}"));
                return;
            }
            RemoveSubObjective(ref getItem);
            if (!character.CanInteractWith(station, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () =>
                    {
                        approaches++;
                        return new AIObjectiveGoTo(station, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                        {
                            SpeakIfFails = false
                        };
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail("走不到製造機"));
                if (approaches > MaxApproaches) { Fail("搆不到製造機"); }
                return;
            }
            RemoveSubObjective(ref goTo);

            bool allIn = true;
            foreach (var item in ingredients)
            {
                if (item.ParentInventory == input) { continue; }
                if (!input.TryPutItem(item, character)) { allIn = false; }
            }
            // Ingredients that didn't fit are taken from the bot's inventory while it has the fabricator selected.
            bool selected = !allIn && character.SelectedItem != station;
            if (selected) { character.SelectedItem = station; }
            Fabricator.user = character;
            Fabricator.RefreshAvailableIngredients();
            if (!Fabricator.CanBeFabricated(Recipe, Fabricator.availableIngredients, character))
            {
                if (selected) { character.SelectedItem = null; }
                Fabricator.user = null;
                Fail("材料不符");
                return;
            }
            Fabricator.amountRemaining = 1;
            Fabricator.StartFabricating(Recipe, character);
            if (selected) { character.SelectedItem = null; }
            if (Fabricator.fabricatedItem != Recipe)
            {
                Fabricator.user = null;
                Fail("無法開始（輸出槽滿了？）");
                return;
            }
            Started = true;
            IsCompleted = true;
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            fetching = null;
            goTo = null;
        }
    }
}
