using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 潛水裝怎麼挑 (which diving gear). Vanilla multiplies a per-item "bot priority" (a combat suit counts double, some
    /// modded ones four times) by a distance factor that only reaches zero at 100 m, and never looks at the oxygen: bots
    /// ran past the suit next to them to one at the other end of the sub, then back for a tank. Here the suit still has
    /// to stand the pressure at this depth first (vanilla's own rule); among those it's the walk that counts, with an
    /// empty tank or a flooded room costing extra steps. Items vanilla wants bots to avoid stay a last resort.
    /// Escorts pick theirs by the same cost (<see cref="Cost"/>).
    /// </summary>
    internal static partial class SuitChoice
    {
        internal static Module Register() => new Module("潛水裝選擇")
        {
            Tick = Tick,
            Reset = Reset,
            Sections = new[] { new SettingsSection("SuitChoice", Settings.Load) },
            Patches = p => p.Patch(typeof(AIObjectiveGetItem), "FindTargetItem", typeof(SuitChoice), prefix: nameof(FindTargetPrefix))
        };

        /// <summary>&lt;SuitChoice&gt;: nearest suitable diving gear with air in it.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The suit picked stays the choice unless another one costs less than this share of it (1 = no hold, as before 2.20.7).</summary>
            public static float Keep = 0.6f;

            /// <summary>Reads &lt;SuitChoice&gt;.</summary>
            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Keep = r.Float("keep", 0.6f, 0.1f, 1f);
            }
        }

        /// <summary>Ladders and stairs: up or down counts this much more than along a deck.</summary>
        private const float Vertical = 2.5f;
        private const float DeckHeight = 100f;
        private const float NoAir = 1500f;
        private const float LittleAir = 500f;
        private const float Flooded = 3000f;
        private const float Reserved = 4000f;
        /// <summary>Twice as far away from this on counts as half as good.</summary>
        private const float HalfWay = 300f;
        private const float WorthNoting = 300f;

        private static readonly ConditionalWeakTable<AIObjectiveGetItem, object> wrapped = new ConditionalWeakTable<AIObjectiveGetItem, object>();
        private static readonly Dictionary<Character, Item> noted = new Dictionary<Character, Item>();

        /// <summary>Forgets the round's choices.</summary>
        public static void Reset()
        {
            noted.Clear();
            commits.Clear();
        }

        internal static float Air(Item gear) =>
            gear.OwnInventory?.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).Select(i => i.ConditionPercentage).DefaultIfEmpty(0f).Max() ?? 0f;

        private static float Walk(Character bot, Item gear)
        {
            Vector2 d = (gear.GetRootInventoryOwner() ?? (Entity)gear).WorldPosition - bot.WorldPosition;
            float up = Math.Abs(d.Y);
            return Math.Abs(d.X) + (up > DeckHeight ? up * Vertical : up);
        }

        /// <summary>The walk to it, plus what makes it a poor choice, in the same units (lower is better). Not the depth rating.</summary>
        internal static float Cost(Character bot, Item gear)
        {
            float cost = Walk(bot, gear);
            var hull = (gear.RootContainer ?? gear).CurrentHull;
            if (hull != null) { cost += hull.WaterPercentage > 60f ? Flooded : hull.WaterPercentage * 10f; }
            float air = Air(gear);
            cost += air < 10f ? NoAir : air < 50f ? LittleAir : 0f;
            if (Outfit.IsReserved(gear, bot) || KeptForPlayers(gear)) { cost += Reserved; }
            return cost;
        }

        private static readonly HashSet<Item> keptForPlayers = new HashSet<Item>();
        private static double keptAt = double.NegativeInfinity;

        /// <summary>
        /// The best suits aboard (by price: a combat or abyss suit over a plain one, modded ones too), one per player aboard
        /// without a suit on: bots take the others first, so the player finds a good one. Only a cost, never a ban.
        /// </summary>
        internal static bool KeptForPlayers(Item gear)
        {
            double now = Timing.TotalTime;
            if (now - keptAt > 5.0)
            {
                keptAt = now;
                keptForPlayers.Clear();
                int players = Character.CharacterList.Count(c => !c.IsBot && c.IsHuman && c.IsOnPlayerTeam && !c.IsDead && c.Submarine != null &&
                    HomeScope.IsHome(c.Submarine) && !HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false));
                if (players > 0)
                {
                    foreach (var suit in Item.ItemList.Where(i => !i.Removed && i.HasTag("deepdiving".ToIdentifier()) && WorldState.IsCrewSub(i.Submarine) &&
                            i.GetRootInventoryOwner() is not Character && i.ConditionPercentage > 20f)
                        .OrderByDescending(i => i.Prefab.DefaultPrice?.Price ?? 0).Take(players))
                    {
                        keptForPlayers.Add(suit);
                    }
                }
            }
            return keptForPlayers.Contains(gear);
        }

        /// <summary>
        /// AIObjectiveGetItem.FindTargetItem prefix: for diving gear (<see cref="AIObjectiveFindDivingGear"/>) the cost is
        /// worked into vanilla's item priority, once per objective. Vanilla's depth rule stays (a factor of 1000). While
        /// the suit run decides for the bot (<see cref="SuitRun.Steer"/>), a suit search goes straight for its suit, or
        /// gives up at once with none in time (false: vanilla's search is skipped); suits it can't reach in time count 0.
        /// </summary>
        public static bool FindTargetPrefix(AIObjectiveGetItem __instance)
        {
            if (!__instance.IsFindDivingGearSubObjective || !Config.Enabled || !Config.IsAuthority) { return true; }
            try
            {
                var bot = __instance.character;
                if (!Config.IsManagedBot(bot)) { return true; }
                if (SuitRun.Steer(__instance)) { return false; }
                if (!Settings.Enabled && !SuitRun.On) { return true; }
                if (wrapped.TryGetValue(__instance, out _)) { return true; }
                wrapped.Add(__instance, null);
                var vanilla = __instance.GetItemPriority;
                __instance.GetItemPriority = item =>
                {
                    float value = vanilla?.Invoke(item) ?? 1f;
                    if (value <= 0f || SuitRun.Blocked(bot, item)) { return 0f; }
                    if (!Settings.Enabled) { return value; }
                    float preference = item.Prefab.BotPriority;
                    // Preferred items count like any other one, those to avoid (below 1) stay that way.
                    if (preference > 1f) { value /= preference; }
                    // The suit chosen a moment ago (this search or the last one, before something else pre-empted the
                    // trip) counts as nearer: a new one has to be clearly better, not a step nearer from where it stands now.
                    return value * HalfWay / (HalfWay + Cost(bot, item) * (Kept(bot, item) ? Settings.Keep : 1f));
                };
            }
            catch (Exception e) { ModLog.Error("SuitChoice.FindTarget", e); }
            return true;
        }

        /// <summary>What it goes for, and the nearer ones it passed by with the reason (once per choice).</summary>
        public static void Tick(AIObjectiveManager manager, Character bot)
        {
            if (!Settings.Enabled || manager?.CurrentObjective == null) { return; }
            var find = manager.CurrentObjective as AIObjectiveFindDivingGear ?? manager.CurrentObjective.GetSubObjectivesRecursive(includingSelf: false).OfType<AIObjectiveFindDivingGear>().FirstOrDefault();
            var target = find?.getDivingGear?.TargetItem;
            if (target == null || target.Removed || target.GetRootInventoryOwner() == bot)
            {
                if (find == null) { noted.Remove(bot); }
                return;
            }
            Hold(bot, target, find);
            if (noted.TryGetValue(bot, out var last) && last == target) { return; }
            noted[bot] = target;
            // The suit run logs its own choice (with the way there and how soon the rooms turn deadly).
            if (SuitRun.Committed(bot) == target) { return; }
            bool heavy = target.HasTag(Tags.HeavyDivingGear);
            float walk = Walk(bot, target);
            var nearer = Item.ItemList.Where(i => i != target && !i.Removed && i.Condition > 0f && i.HasTag(heavy ? Tags.HeavyDivingGear : Tags.LightDivingGear) &&
                    WorldState.IsCrewSub((i.RootContainer ?? i).Submarine) && i.GetRootInventoryOwner() is not Character && Walk(bot, i) < walk - WorthNoting)
                .OrderBy(i => Walk(bot, i)).Take(2).Select(i => $"{Where(i)}：{WhyNot(bot, i, target)}").ToList();
            // Why the last one was dropped (live run 128 showed the switches, not why): taken, or vanilla's go-to gave up.
            string dropped = last == null || last.Removed || last == target ? ""
                : last.GetRootInventoryOwner() is Character owner && owner != bot ? $"｜上一個 {Where(last)} 被 {owner.Name} 拿走"
                : find.getDivingGear?.ignoredItems.Contains(last) == true ? $"｜上一個 {Where(last)} 走不到（原版放棄：路上有不安全的房間或沒有路）"
                : $"｜換掉上一個 {Where(last)}（{CostText(bot, last)}；這件 {CostText(bot, target)}）";
            DebugConsole.NewMessage($"[CWP 潛水裝] {bot.Name}：拿 {target.Name}（{Where(target)}，直線約 {walk / 100f:0} 公尺，氧氣 {Air(target):0}%）{(nearer.Count == 0 ? "" : $"｜比較近但沒拿：{string.Join("；", nearer)}")}{dropped}", Color.LightBlue);
        }

        private static string Where(Item item) => $"{item.Name}@{Storage.HullName((item.RootContainer ?? item).CurrentHull)}";

        private static string WhyNot(Character bot, Item item, Item chosen)
        {
            if (item.HasTag(Tags.HeavyDivingGear) && !AIObjectiveFindDivingGear.IsSuitablePressureProtection(item, Tags.HeavyDivingGear, bot) &&
                AIObjectiveFindDivingGear.IsSuitablePressureProtection(chosen, Tags.HeavyDivingGear, bot)) { return "這個深度壓力撐不住"; }
            if (Armory.IsLocked(item, bot)) { return "櫃子打不開"; }
            if (Precious.IsPrecious(item)) { return "珍貴裝備，留給指定的人"; }
            if (bot.IsItemTakenBySomeoneElse(item) || Outfit.IsReserved(item, bot)) { return "別人要拿"; }
            if (item.Illegitimate) { return "不是我們的"; }
            float air = Air(item);
            if (air < 50f && Air(chosen) > air) { return air < 10f ? "沒有氧氣" : $"氧氣只剩 {air:0}%"; }
            if ((item.RootContainer ?? item).CurrentHull is Hull hull && hull.WaterPercentage > 20f) { return "那裡淹水"; }
            if (item.Prefab.BotPriority < 1f) { return "原版設定成盡量不用"; }
            // What was actually worked out (2.20.5 always said "the way there is longer or blocked", whatever it was).
            float mine = Cost(bot, item), theirs = Cost(bot, chosen);
            if (Kept(bot, chosen) && mine >= theirs * Settings.Keep) { return $"已經選定 {chosen.Name}，這件沒有近到值得換（{CostText(bot, item)}；選定的 {CostText(bot, chosen)}）"; }
            if (mine > theirs) { return $"算起來比較遠（{CostText(bot, item)}；選的 {CostText(bot, chosen)}）"; }
            return $"原版的評分較低（耐久、深度或物品設定；{CostText(bot, item)}）";
        }
    }
}
