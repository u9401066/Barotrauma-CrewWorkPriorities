using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 燃料管理 (reactor fuel). Vanilla only loads a fuel rod while a bot sits at the reactor, and then only when the rods
    /// are about to run dry; under automatic control nobody sits there, so the rod burns to zero, the sub goes dark and
    /// drifts into the rocks.
    ///
    /// How a reactor works (Reactor.cs): every rod with anything left adds a fixed amount of fuel F (uranium 80, thorium
    /// 100, fulgurium 150; how worn it is doesn't matter), heat = fission x F / 100 x 2, and fission can't exceed F. So a
    /// fresh rod NEXT TO the worn one doubles the heat at once: 2.11.0 did that, and four of six refuels set the reactor
    /// room on fire. Therefore:
    /// - one out, one in, in the same frame: a worn rod is swapped for one that gives the same heat if there is one;
    /// - if the total changes anyway, whoever changed it (a player adding a rod too), automatic control scales the fission
    ///   rate by old/new in that very frame (<see cref="BalancePrefix"/>), so the heat doesn't jump; on its own it moves
    ///   by 2 a second while the temperature rises by 10;
    /// - a worn rod isn't replaced at all when the others cover the load (<see cref="NeededFuel"/>);
    /// - still overheating on automatic control with more rods than the load needs: a bot takes the surplus out;
    /// - hands off while a player is at the controls; on manual control only like for like.
    /// </summary>
    internal static class ReactorFuel
    {
        /// <summary>&lt;ReactorFuel&gt;: swap a worn fuel rod before it runs out, take out what's too much.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The weakest rod is swapped at this much left (%). At 10 % and below it can still be recycled.</summary>
            public static float Low = 10f;
            /// <summary>Or when, at the current burn rate, it would run out within this many seconds.</summary>
            public static float Lead = 75f;
            /// <summary>A rod aboard with at least this much left (%) is worth loading.</summary>
            public static float Fresh = 50f;
            /// <summary>Overheating with more fuel than the load needs: take the surplus rods out.</summary>
            public static bool Relieve = true;
            /// <summary>Automatic control keeps the heat steady when rods are added, taken out or burn out.</summary>
            public static bool Balance = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Low = r.Float("low", 10f, 1f, 50f);
                Lead = r.Float("lead", 75f, 0f, 600f);
                Fresh = r.Float("fresh", 50f, 10f, 100f);
                Relieve = r.Bool("relieve", true);
                Balance = r.Bool("balance", true);
            }
        }

        internal static readonly Identifier FuelTag = "reactorfuel".ToIdentifier();
        private static readonly Identifier AvailableFuelProperty = "availablefuel".ToIdentifier();
        private const double UpdateInterval = 1.0;
        private const double ScanInterval = 10.0;
        /// <summary>The burn rate is measured over at least this long.</summary>
        private const double SampleTime = 20.0;
        private const double JobTimeout = 120.0;
        private const double FailCooldown = 5.0;
        /// <summary>A spare a bot couldn't get hold of (someone else took it) is passed over this long.</summary>
        private const double BadSpareTime = 30.0;
        /// <summary>Share of a rod per second no reactor burns (a rod lasts minutes): it was changed by hand.</summary>
        private const float MaxRate = 1f;
        /// <summary>Fuel a rod adds when the reactor's own data doesn't say (a custom rod).</summary>
        private const float DefaultHeat = 100f;
        /// <summary>Load (% of the reactor's output) kept in hand when working out how much fuel is enough.</summary>
        private const float LoadMargin = 10f;
        /// <summary>The highest load seen lately counts, not just this second's.</summary>
        private const double PeakMemory = 180.0;
        /// <summary>Overheating this long before a rod is taken out (automatic control gets a moment to settle).</summary>
        private const double HotTime = 1.0;
        /// <summary>Fuel changes smaller than this aren't a rod.</summary>
        private const float RodStep = 5f;
        /// <summary>Above this temperature less fuel may cool the reactor: the fission rate isn't raised to make up for it.</summary>
        private const float CoolAbove = 60f;
        /// <summary>On manual control only rods this close in heat are swapped (share).</summary>
        private const float LikeForLike = 0.05f;

        private sealed class Watch
        {
            public Item Item;
            public Reactor Reactor;
            public ItemContainer Container;
            /// <summary>The weakest live rod being timed.</summary>
            public Item Rod;
            public double SampleAt = double.NaN;
            public float SampleLevel;
            /// <summary>Percent of the rod per second (0 = not measured yet).</summary>
            public float Rate;
            public float Peak;
            public double PeakAt;
            public double HotSince = double.NaN;
            public double CooldownUntil;
            public string Note;
        }

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveSwapRod Objective;
            public double Started;
        }

        private static readonly Dictionary<Item, Watch> watches = new Dictionary<Item, Watch>();
        private static readonly Dictionary<Item, Job> jobs = new Dictionary<Item, Job>();
        private static readonly Dictionary<Item, double> badSpares = new Dictionary<Item, double>();
        private static readonly Dictionary<(ItemPrefab, ItemPrefab), float> heats = new Dictionary<(ItemPrefab, ItemPrefab), float>();
        private static double nextUpdate, nextScan;
        private static int swapped, relieved, failedSwaps, balanced;
        private static double balanceNote;

        /// <summary>Above the battle stations and the ammo runs (a blackout stops the turrets too), below suiting up in a flood.</summary>
        internal static float Priority => Math.Min(Config.TopPriority + 0.4f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public static void Reset()
        {
            watches.Clear();
            jobs.Clear();
            badSpares.Clear();
            heats.Clear();
            nextUpdate = nextScan = 0;
            swapped = relieved = failedSwaps = balanced = 0;
            balanceNote = 0;
        }

        /// <summary>The bot is on its way with a fuel rod (or to take one out).</summary>
        internal static bool IsRefueling(Character c) => c != null && jobs.Values.Any(j => j.Bot == c);

        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                Scan();
            }
            foreach (var watch in watches.Values.ToList())
            {
                if (watch.Item.Removed || !WorldState.IsCrewSub(watch.Item.Submarine))
                {
                    watches.Remove(watch.Item);
                    jobs.Remove(watch.Item);
                    continue;
                }
                Check(mainSub, watch, now);
            }
        }

        private static void Scan()
        {
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || watches.ContainsKey(item) || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                if (item.GetComponent<Reactor>() is not Reactor reactor || item.GetComponent<ItemContainer>() is not ItemContainer container) { continue; }
                watches[item] = new Watch { Item = item, Reactor = reactor, Container = container };
            }
        }

        // ---------------------------------------------------------------- how much fuel

        internal static IEnumerable<Item> Rods(ItemContainer container) => container.Inventory.AllItems.Where(i => i.HasTag(FuelTag));

        /// <summary>Rods that still burn (a spent one adds nothing).</summary>
        internal static IEnumerable<Item> LiveRods(ItemContainer container) => Rods(container).Where(i => i.Condition > 0f);

        /// <summary>The fuel all live rods add together (what the reactor shows as available fuel).</summary>
        internal static float Total(ItemContainer container) => LiveRods(container).Sum(i => Heat(container, i));

        /// <summary>
        /// The fuel this rod adds in this reactor: what the reactor's container sets for it ("AvailableFuel" of the matching
        /// Containable), plus what a custom rod sets itself. Read from the loaded data, so modded rods and reactors count.
        /// </summary>
        internal static float Heat(ItemContainer container, Item rod)
        {
            var key = (container.Item.Prefab as ItemPrefab, rod.Prefab as ItemPrefab);
            if (heats.TryGetValue(key, out float known)) { return known; }
            float heat = 0f;
            try
            {
                var rules = new List<RelatedItem>();
                if (container.ContainableItems != null) { rules.AddRange(container.ContainableItems); }
                if (container.AllSubContainableItems != null) { rules.AddRange(container.AllSubContainableItems); }
                foreach (var rule in rules.Distinct().Where(x => x != null && x.MatchesItem(rod)))
                {
                    heat += rule.StatusEffects.Sum(FuelOf);
                }
                if (rod.statusEffectLists != null && rod.statusEffectLists.TryGetValue(ActionType.OnContained, out var own))
                {
                    heat += own.Sum(FuelOf);
                }
            }
            catch (Exception e) { Patches.Log("ReactorFuel.Heat", e); }
            if (heat <= 0f) { heat = DefaultHeat; }
            heats[key] = heat;
            return heat;
        }

        private static float FuelOf(StatusEffect effect)
        {
            if (effect == null) { return 0f; }
            float sum = 0f;
            foreach (var (name, value) in effect.PropertyEffects)
            {
                if (name != AvailableFuelProperty || value == null) { continue; }
                try { sum += Convert.ToSingle(value, CultureInfo.InvariantCulture); }
                catch (Exception) { }
            }
            return sum;
        }

        /// <summary>
        /// The least fuel that carries this load (% of the reactor's full output): the heat has to cover the turbine plus a
        /// working temperature of 50, and fission stops at the fuel level, so F x F / 50 >= load + 50. One uranium rod (80)
        /// carries about 78 %, a thorium rod (100) everything.
        /// </summary>
        internal static float NeededFuel(float load) => MathF.Sqrt(50f * (MathHelper.Clamp(load, 0f, 100f) + 50f));

        private static float Needed(Watch watch) => NeededFuel(watch.Peak + LoadMargin);

        // ---------------------------------------------------------------- watching

        private static void Check(Submarine mainSub, Watch watch, double now)
        {
            var reactor = watch.Reactor;
            var container = watch.Container;
            float load = MathHelper.Clamp(reactor.CorrectTurbineOutput, 0f, 100f);
            if (load >= watch.Peak || now - watch.PeakAt > PeakMemory)
            {
                watch.Peak = load;
                watch.PeakAt = now;
            }
            var rods = LiveRods(container).ToList();
            var weakest = rods.OrderBy(i => i.ConditionPercentage).FirstOrDefault();
            Measure(watch, weakest, now);
            if (jobs.TryGetValue(watch.Item, out var job))
            {
                Follow(watch, job, now);
                return;
            }
            // A spare reactor nobody fuelled or switched on isn't ours to run; a broken one is a repair job first.
            if ((!reactor.PowerOn && rods.Count == 0) || watch.Item.Condition <= 0f) { return; }
            if (now < watch.CooldownUntil || PlayerAt(watch.Item)) { return; }
            if (Relieve(mainSub, watch, rods, now)) { return; }

            float total = rods.Sum(i => Heat(container, i));
            float needed = Needed(watch);
            float eta = weakest != null && watch.Rate > 0f ? weakest.ConditionPercentage / watch.Rate : float.PositiveInfinity;
            bool due = weakest == null || weakest.ConditionPercentage <= Settings.Low || eta <= Settings.Lead;
            if (!due)
            {
                watch.Note = null;
                return;
            }
            float rest = weakest == null ? 0f : total - Heat(container, weakest);
            string left = weakest == null ? "沒有燃料了"
                : $"{weakest.Name} 剩 {weakest.ConditionPercentage:0}%" + (float.IsInfinity(eta) ? "" : $"（約 {Math.Max(eta, 0f):0} 秒燒完）");
            string level = $"燃料量 {total:0}、目前負載需要 {needed:0}";
            if (weakest != null && rest >= needed)
            {
                // The other rods carry the load: another one would only overheat it.
                Once(watch, "enough", $"[CWP 燃料] {Label(watch.Item)} {left}，其餘燃料棒（{rest:0}）就夠 → 不補，讓它燒完（{level}）", Color.LightGray);
                return;
            }
            var bot = PickBot(mainSub, watch, weakest);
            var spare = bot == null ? null : PickSpare(watch, bot, weakest, rest, total, needed);
            if (bot == null || spare == null)
            {
                bool none = !AnySpare();
                Once(watch, none ? "nospare" : "nobody", none
                    ? $"[CWP 燃料] {Label(watch.Item)} {left}，船上沒有能用的備用燃料棒（{Settings.Fresh:0}% 以上）→ 燒完就會停電，請補貨"
                    : $"[CWP 燃料] {Label(watch.Item)} {left}，{(bot == null ? "沒人有空去換" : reactor.AutoTemp ? "拿不到備用燃料棒" : "手動控制時只換熱量相同的，船上沒有")}（稍後再試）", Color.Orange);
                if (none)
                {
                    var speaker = Speech.Anyone(c => Speech.IsJob(c, "engineer"));
                    if (speaker != null) { Speech.Say(speaker, Talk.Help, Topic.Damage, $"{watch.Item.Name}快沒燃料了，船上沒有備用燃料棒！", $"cwpnofuel{watch.Item.ID}", 300f, crew: true); }
                }
                watch.CooldownUntil = now + 5.0;
                return;
            }
            float after = rest + Heat(container, spare);
            Start(watch, bot, spare, weakest, now,
                $"{left} → {bot.Name} 去換上 {spare.Name}（{spare.ConditionPercentage:0}%）：一根換一根，燃料量 {total:0} → {after:0}（{level}）");
            Speech.Say(bot, Talk.Report, Topic.Damage, $"{watch.Item.Name}的燃料棒快燒完了，我去換一根。", $"cwpfuel{watch.Item.ID}", 60f, fresh: true);
        }

        /// <summary>
        /// Too hot for more than a moment on automatic control, with more rods than the load needs (someone put one in next
        /// to the others): the rod that can be spared best comes out before the room catches fire.
        /// </summary>
        private static bool Relieve(Submarine mainSub, Watch watch, List<Item> rods, double now)
        {
            if (!Settings.Relieve || !watch.Reactor.AutoTemp || rods.Count < 2 || !DamageControl.IsOverheating(watch.Reactor))
            {
                watch.HotSince = double.NaN;
                return false;
            }
            if (double.IsNaN(watch.HotSince)) { watch.HotSince = now; }
            if (now - watch.HotSince < HotTime) { return false; }
            float total = rods.Sum(i => Heat(watch.Container, i));
            float needed = NeededFuel(watch.Reactor.CorrectTurbineOutput + LoadMargin);
            var extra = Surplus(watch.Container, needed).FirstOrDefault();
            if (extra == null) { return false; }
            var bot = PickBot(mainSub, watch, extra);
            if (bot == null) { return false; }
            Start(watch, bot, null, extra, now,
                $"過熱（溫度 {watch.Reactor.Temperature:0}），燃料太多：{total:0}，負載只要 {needed:0} → {bot.Name} 去拿出多的燃料棒");
            Speech.Say(bot, Talk.Alert, Topic.Damage, $"{watch.Item.Name}燃料棒太多，過熱了，我去拿掉！", $"cwpfuelhot{watch.Item.ID}", 30f);
            return true;
        }

        /// <summary>The rods that can come out with the rest still carrying the load: the one leaving the least too much first, the most worn among equals.</summary>
        internal static List<Item> Surplus(ItemContainer container, float needed)
        {
            var rods = LiveRods(container).ToList();
            var surplus = new List<Item>();
            while (rods.Count > 1)
            {
                float total = rods.Sum(i => Heat(container, i));
                var extra = rods.Where(i => total - Heat(container, i) >= needed)
                    .OrderBy(i => total - Heat(container, i)).ThenBy(i => i.ConditionPercentage).FirstOrDefault();
                if (extra == null) { break; }
                surplus.Add(extra);
                rods.Remove(extra);
            }
            return surplus;
        }

        /// <summary>The fuel this reactor needs right now (for the bot taking the surplus out).</summary>
        internal static float NeededNow(Reactor reactor) => NeededFuel(reactor.CorrectTurbineOutput + LoadMargin);

        private static void Measure(Watch watch, Item rod, double now)
        {
            if (rod == null || rod != watch.Rod || rod.ConditionPercentage > watch.SampleLevel + 0.5f)
            {
                // Another rod is the weakest now: start over (the burn rate itself carries on).
                watch.Rod = rod;
                watch.SampleAt = now;
                watch.SampleLevel = rod?.ConditionPercentage ?? 0f;
                return;
            }
            double dt = now - watch.SampleAt;
            if (dt < SampleTime) { return; }
            float rate = (float)((watch.SampleLevel - rod.ConditionPercentage) / dt);
            if (rate >= 0f && rate <= MaxRate) { watch.Rate = watch.Rate <= 0f ? rate : 0.5f * watch.Rate + 0.5f * rate; }
            watch.SampleAt = now;
            watch.SampleLevel = rod.ConditionPercentage;
        }

        private static bool PlayerAt(Item reactor) =>
            Character.CharacterList.Any(c => c.IsPlayer && !c.IsDead && c.SelectedItem == reactor);

        private static void Once(Watch watch, string key, string text, Color color)
        {
            if (watch.Note == key) { return; }
            watch.Note = key;
            Log(text, color);
        }

        // ---------------------------------------------------------------- picking

        private static bool IsSpare(Item i) =>
            !i.Removed && !i.Illegitimate && i.HasTag(FuelTag) && i.ConditionPercentage >= Settings.Fresh &&
            WorldState.IsCrewSub(i.Submarine) && i.Container?.GetComponent<Reactor>() == null && i.GetRootInventoryOwner() is not Character;

        private static bool AnySpare() => Item.ItemList.Any(IsSpare);

        /// <summary>
        /// The spare to load: the total afterwards as close as possible to what it was (or to what the load needs, if that's
        /// more). Too little counts three times as much as too much; among equals the nearest to the reactor.
        /// </summary>
        private static Item PickSpare(Watch watch, Character bot, Item worn, float rest, float total, float needed)
        {
            // Overfuelled before: back to what the load needs. Otherwise the balance stays as it is.
            float target = total > 0f && total <= needed * 1.25f ? Math.Max(total, needed) : needed;
            float wornHeat = worn == null ? 0f : Heat(watch.Container, worn);
            Item best = null;
            float bestScore = float.MaxValue;
            foreach (var item in Item.ItemList)
            {
                if (badSpares.TryGetValue(item, out double until) && Timing.TotalTime < until) { continue; }
                if (!IsSpare(item) || !item.IsInteractable(bot) || Armory.IsLocked(item, bot) || !watch.Container.CanBeContained(item)) { continue; }
                float heat = Heat(watch.Container, item);
                // Manual control: nobody readjusts the sliders, so only like for like (an empty reactor takes anything).
                if (!watch.Reactor.AutoTemp && wornHeat > 0f && Math.Abs(heat - wornHeat) > wornHeat * LikeForLike) { continue; }
                float after = rest + heat;
                float score = after < target ? 3f * (target - after) : after - target;
                score += Vector2.Distance(item.WorldPosition, watch.Item.WorldPosition) / 10000f;
                if (score >= bestScore) { continue; }
                bestScore = score;
                best = item;
            }
            return best;
        }

        /// <summary>
        /// A free hand: the reactor's designated hand, else an engineer, else whoever is close and not busy with
        /// something ranked above the refuel (fire, the downed, suiting up), not at a battle station or the ammo run.
        /// </summary>
        private static Character PickBot(Submarine mainSub, Watch watch, Item rod)
        {
            var item = watch.Item;
            Character best = null;
            float bestScore = float.MinValue;
            var hand = DamageControl.ReactorHand(item);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsInside(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai || c.LockHands) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager) || Casualty.IsWounded(c) || FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) ||
                    SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c)) { continue; }
                if (!item.IsInteractable(c) || !watch.Container.HasRequiredItems(c, addMessage: false)) { continue; }
                if (item.CurrentHull != null && ai.UnsafeHulls.Contains(item.CurrentHull)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current.Priority >= Priority) { continue; }
                if (Managed.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || Managed.PriorityFor(busy) >= Priority)) { continue; }
                float score = (c == hand ? 30f : 0f)
                    + (Speech.IsJob(c, "engineer") ? 10f : 0f)
                    + 10f * Math.Min(watch.Reactor.DegreeOfSuccess(c), 1f)
                    - Math.Min(Vector2.Distance(c.WorldPosition, item.WorldPosition) / 100f, 25f)
                    - (Gunnery.HoldsPost(c) || Gunnery.IsGunner(c) ? 25f : 0f)
                    - (WorldState.IsCaregiver(c) ? 15f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        // ---------------------------------------------------------------- the job

        private static void Start(Watch watch, Character bot, Item spare, Item worn, double now, string text)
        {
            var manager = ManagerOf(bot);
            // One errand at a time: a lower one (restocking) waits.
            var current = Managed.Active(manager, out _);
            if (current != null)
            {
                manager.Objectives.Remove(current);
                TaskSpawner.Forget(bot, current);
            }
            var objective = new AIObjectiveSwapRod(bot, manager, watch.Item, watch.Reactor, watch.Container, spare, worn);
            Managed.Add(manager, objective, new ManagedInfo(GearKind.Fuel, spare != null ? $"換燃料棒→{watch.Item.Name}" : $"拿出多的燃料棒←{watch.Item.Name}", Priority, Cond.None));
            if (!manager.Objectives.Contains(objective)) { return; }
            jobs[watch.Item] = new Job { Bot = bot, Objective = objective, Started = now };
            watch.Note = null;
            Log($"[CWP 燃料] {Label(watch.Item)} {text}", Color.LightBlue);
        }

        private static void Follow(Watch watch, Job job, double now)
        {
            var manager = ManagerOf(job.Bot);
            if (job.Objective.Done)
            {
                jobs.Remove(watch.Item);
                manager?.Objectives.Remove(job.Objective);
                watch.HotSince = double.NaN;
                if (job.Objective.Spare != null) { swapped++; } else { relieved++; }
                Log($"[CWP 燃料] {Label(watch.Item)}：{job.Bot.Name} {job.Objective.Result}（花了 {now - job.Started:0} 秒，溫度 {watch.Reactor.Temperature:0}）", Color.LightGreen);
                return;
            }
            string why = job.Bot.Removed || job.Bot.IsDead || !WorldState.IsAvailable(job.Bot) ? "無法行動"
                : job.Objective.Failure != null ? job.Objective.Failure
                : manager == null || !manager.Objectives.Contains(job.Objective) ? "改做更急的事"
                : job.Objective.Abandon ? "做不到"
                : PlayerAt(watch.Item) ? "玩家在操作反應爐"
                : now - job.Started > JobTimeout ? $"超過 {JobTimeout:0} 秒" : null;
            if (why == null) { return; }
            jobs.Remove(watch.Item);
            manager?.Objectives.Remove(job.Objective);
            failedSwaps++;
            watch.CooldownUntil = now + FailCooldown;
            // The rod it had already fetched goes back into a cabinet.
            var spare = job.Objective.Spare;
            if (spare != null && !spare.IsOwnedBy(job.Bot)) { badSpares[spare] = now + BadSpareTime; }
            if (spare != null && !spare.Removed && spare.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(spare); }
            Log($"[CWP 燃料] {Label(watch.Item)}：{job.Bot.Name} 沒換成（{why}）→ {FailCooldown:0} 秒後再看", Color.Orange);
        }

        /// <summary>
        /// Reactor.Update prefix (every frame, so cheap first): the fuel isn't what it was a frame ago, i.e. a rod went in,
        /// came out or burned out. On automatic control the fission rate and its target follow in this frame, so the
        /// heat stays what it was: no overheating when a rod is added, no brownout when one burns out next to another.
        /// Not while something already controls it by signals, and never more heat for a reactor that's too hot.
        /// </summary>
        public static void BalancePrefix(Reactor __instance)
        {
            float before = __instance.prevAvailableFuel;
            float after = __instance.AvailableFuel;
            if (before <= 0f || after <= 0f || Math.Abs(after - before) < RodStep) { return; }
            try
            {
                if (!Settings.Enabled || !Settings.Balance || !Config.Enabled || !Config.IsAuthority) { return; }
                if (!__instance.PowerOn || !__instance.AutoTemp || __instance.CurrentlyControlledBySignals || !WorldState.IsCrewSub(__instance.Item.Submarine)) { return; }
                if (after < before && __instance.Temperature > CoolAbove) { return; }
                float factor = before / after;
                float old = __instance.FissionRate;
                __instance.FissionRate = MathHelper.Clamp(old * factor, 0f, Math.Min(after, 100f));
                __instance.TargetFissionRate = MathHelper.Clamp(__instance.TargetFissionRate * factor, 0f, 100f);
                __instance.unsentChanges = true;
                balanced++;
                if (Timing.TotalTime < balanceNote) { return; }
                balanceNote = Timing.TotalTime + 1.0;
                Log($"[CWP 燃料] {Label(__instance.Item)} 燃料量 {before:0} → {after:0}：自動控制把分裂率 {old:0} 調成 {__instance.FissionRate:0}（發熱不變，溫度 {__instance.Temperature:0}）", Color.LightBlue);
            }
            catch (Exception e) { Patches.Log("ReactorFuel.Balance", e); }
        }

        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static string Label(Item item) => $"{item.Name}（{item.CurrentHull?.DisplayName.Value ?? "?"}）";

        private static void Log(string text, Color color) => DebugConsole.NewMessage(text, color);

        public static string Summary()
        {
            if (!Settings.Enabled) { return "燃料管理：關閉"; }
            var parts = new List<string>();
            foreach (var watch in watches.Values)
            {
                if (watch.Item.Removed) { continue; }
                var rods = Rods(watch.Container).ToList();
                if (rods.Count == 0 && !watch.Reactor.PowerOn) { continue; }
                var weakest = LiveRods(watch.Container).OrderBy(i => i.ConditionPercentage).FirstOrDefault();
                string eta = weakest != null && watch.Rate > 0f ? $"，最少的一根約 {weakest.ConditionPercentage / watch.Rate / 60f:0.#} 分鐘燒完" : "";
                string job = jobs.TryGetValue(watch.Item, out var j) ? $"，{j.Bot.Name} {(j.Objective.Spare != null ? "正在換燃料棒" : "正在拿出多的燃料棒")}" : "";
                parts.Add($"{watch.Item.Name} 燃料量 {Total(watch.Container):0}（負載 {watch.Reactor.CorrectTurbineOutput:0}%，需要 {Needed(watch):0}）" +
                    $"，燃料棒 {string.Join("、", rods.Select(i => $"{i.Name} {i.ConditionPercentage:0}%"))}{eta}，溫度 {watch.Reactor.Temperature:0}{job}");
            }
            string totals = swapped + relieved + failedSwaps + balanced > 0 ? $"｜換棒 {swapped} 次、拿掉多的 {relieved} 次、沒換成 {failedSwaps} 次、調整分裂率 {balanced} 次" : "";
            return parts.Count == 0 ? "燃料管理：沒有在用的反應爐" : $"燃料管理：{string.Join("；", parts)}｜備用 {Item.ItemList.Count(IsSpare)} 根{totals}";
        }
    }

    /// <summary>
    /// Takes the spare rod to the reactor and, standing at it, swaps it for the worn one in a single frame (without a spare:
    /// just takes the rod out). Everything is checked again right before the swap; if the new rod doesn't go in, the old
    /// one goes back. Spent rods are cleared out on the same visit; what comes out is put away.
    /// </summary>
    internal sealed class AIObjectiveSwapRod : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp swap rod".ToIdentifier();
        public override bool AllowInAnySub => true;

        public readonly Item Spare;
        public readonly Item Worn;
        /// <summary>Swapped (or taken out); <see cref="Result"/> says how.</summary>
        public bool Done { get; private set; }
        public string Result { get; private set; }
        public string Failure { get; private set; }

        private readonly Item reactorItem;
        private readonly Reactor reactor;
        private readonly ItemContainer container;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;

        public AIObjectiveSwapRod(Character character, AIObjectiveManager manager, Item reactorItem, Reactor reactor, ItemContainer container, Item spare, Item worn)
            : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.reactorItem = reactorItem;
            this.reactor = reactor;
            this.container = container;
            Spare = spare;
            Worn = worn;
        }

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason)
        {
            Failure = reason;
            Abandon = true;
        }

        public override void Act(float deltaTime)
        {
            if (Done || Failure != null) { return; }
            if (reactorItem.Removed || reactorItem.Condition <= 0f) { Fail("反應爐壞了"); return; }
            if (Spare != null)
            {
                if (Spare.Removed) { Fail("備用燃料棒不見了"); return; }
                if (container.Inventory.Contains(Spare)) { Fail("燃料棒已經有人放進去了"); return; }
                if (!Spare.IsOwnedBy(character))
                {
                    if (Spare.GetRootInventoryOwner() is Character) { Fail("備用燃料棒被別人拿走了"); return; }
                    TryAddSubObjective(ref getItem,
                        () => new AIObjectiveGetItem(character, Spare, objectiveManager, equip: false)
                        {
                            MustBeSpecificItem = true,
                            AllowStealing = false,
                            SpeakIfFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref getItem),
                        onAbandon: () => Fail("拿不到備用燃料棒"));
                    return;
                }
            }
            // Someone else changed the rods meanwhile: start over with a fresh look.
            if (Worn != null && !container.Inventory.Contains(Worn)) { Fail("燃料棒已經有人換過了"); return; }
            if (Worn == null && ReactorFuel.LiveRods(container).Any()) { Fail("已經有人放燃料棒了"); return; }
            if (!character.CanInteractWith(reactorItem, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(reactorItem, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail("走不到反應爐"));
                return;
            }
            RemoveSubObjective(ref goTo);
            Swap();
        }

        private void Swap()
        {
            var inventory = container.Inventory;
            float before = ReactorFuel.Total(container);
            float temperature = reactor.Temperature;
            var spent = ReactorFuel.Rods(container).Where(i => i.Condition <= 0f && i != Worn).ToList();
            foreach (var rod in spent) { TakeOut(rod); }
            if (Spare == null)
            {
                // Overheating: everything that isn't needed for the load, in one go.
                var surplus = ReactorFuel.Surplus(container, ReactorFuel.NeededNow(reactor));
                if (surplus.Count == 0)
                {
                    Fail("已經沒有多的燃料棒");
                    return;
                }
                foreach (var rod in surplus) { TakeOut(rod); }
                Finish(before, temperature, $"拿出多的燃料棒 {string.Join("、", surplus.Select(r => $"{r.Name}（{r.ConditionPercentage:0}%）"))}", surplus.Concat(spent));
                return;
            }
            if (Worn != null && !TakeOut(Worn))
            {
                Fail($"{Worn.Name} 拿不出來");
                return;
            }
            if (!inventory.TryPutItem(Spare, character))
            {
                // Never leave the reactor without the rod it had.
                if (Worn != null) { inventory.TryPutItem(Worn, character); }
                Fail($"{Spare.Name} 放不進去");
                return;
            }
            Finish(before, temperature, $"換上 {Spare.Name}（{Spare.ConditionPercentage:0}%）" +
                (Worn != null ? $"，拿出 {Worn.Name}（{Worn.ConditionPercentage:0}%）" : "") + (spent.Count > 0 ? $"，清掉 {spent.Count} 根用完的" : ""),
                Worn != null ? spent.Append(Worn) : spent);
        }

        private void Finish(float before, float temperature, string what, IEnumerable<Item> takenOut)
        {
            if (character.AIController is HumanAIController ai)
            {
                foreach (var rod in takenOut.Where(r => !r.Removed).ToList()) { ai.StoreItem(rod); }
            }
            Result = $"{what}：燃料量 {before:0} → {ReactorFuel.Total(container):0}，換的時候溫度 {temperature:0}";
            Done = true;
            IsCompleted = true;
        }

        /// <summary>Into a pocket, else onto the floor (put away afterwards either way).</summary>
        private bool TakeOut(Item rod)
        {
            if (!character.Inventory.TryPutItem(rod, character, CharacterInventory.AnySlot)) { rod.Drop(character); }
            return !container.Inventory.Contains(rod);
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
