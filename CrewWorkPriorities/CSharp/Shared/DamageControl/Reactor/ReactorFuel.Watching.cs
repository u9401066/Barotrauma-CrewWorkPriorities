using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Watching the rods: worn out, too many, too few.</summary>
    internal static partial class ReactorFuel
    {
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
            Measure(watch, weakest, rods.Count, now);
            NoteContents(watch, now);
            if (jobs.TryGetValue(watch.Item, out var job))
            {
                // 2.21.0: a rod job (2.20.7's swap, a chore) and a warden never hold one reactor at once.
                if (watch.View.Published || WardenAt(watch.Item) != null) { StandDown(watch, $"{job.Bot.Name} 正在{job.Objective.What}（照 2.20.7）"); }
                Follow(watch, job, now);
                return;
            }
            // A spare reactor nobody fuelled or switched on isn't ours to run; a broken one is a repair job first.
            if ((!reactor.PowerOn && rods.Count == 0) || watch.Item.Condition <= 0f)
            {
                if (watch.View.Published || WardenAt(watch.Item) != null) { StandDown(watch, "反應爐關著或壞了"); }
                return;
            }
            // 2.21.0: the reactor warden (the board's Fuel kind); while it holds the reactor 2.20.7's swap stays out. Too hot
            // with a rod to spare comes first: the warden stands down so Relieve takes the surplus out (else a long leftover
            // stretch would keep the overheating reactor from its relief).
            FuelPlan made = null;
            if ((watch.View.Published || WardenAt(watch.Item) != null) && RelieveDue(watch, rods, now)) { StandDown(watch, "過熱，先拿掉多的燃料棒（照 2.20.7）"); }
            else if (WardenStep(mainSub, watch, now, out made)) { return; }
            if (now < watch.CooldownUntil || PlayerHere(watch.Item)) { return; }
            if (Relieve(mainSub, watch, rods, now)) { return; }

            var plan = made ?? MakePlan(watch);
            // 2.20.7's measured percent; with the warden's fixes vanilla's burn in condition points (RodBurn).
            float eta = weakest != null ? plan.Burn.SecondsOf(weakest) : float.PositiveInfinity;
            string left = weakest == null ? "沒有燃料了"
                : $"{weakest.Name} 剩 {weakest.ConditionPercentage:0}%" + (float.IsInfinity(eta) ? "" : $"（約 {Math.Max(eta, 0f):0} 秒燒完）");
            string level = $"燃料量 {plan.Total:0}、目前負載需要 {plan.Needed:0}";
            // The other rods carry the load: the weakest burns to 0 where it is (2.20.7: burn down; another would only overheat it).
            bool enough = weakest != null && (Settings.BurnDown ? !plan.Due && !Lasts(weakest, plan.Burn) : plan.Due && plan.Rest >= plan.Needed);
            if (enough)
            {
                Once(watch, "enough", $"[CWP 燃料] {Label(watch.Item)} {left}，其餘燃料棒（{plan.Rest:0}）就夠 → 不補，讓它燒到 0（{level}）", Color.LightGray);
                if (!plan.Due) { TryChores(mainSub, watch, now); }
                return;
            }
            if (!plan.Due)
            {
                watch.Note = null;
                // Nothing to swap: a leftover rod aboard may be burnt up in here, a burnt-out one cleared (2.20.7).
                TryChores(mainSub, watch, now);
                return;
            }
            // 2.22.8 (K3): with the reactor's owner the swap is the owner's Swap mode (errand 28's rules, its own PickBot gone):
            // the ask is noted and the owner goes once its lease is in Swap mode; until then nobody else is sent.
            // No rod aboard at all: the 2.20.7 "none" line and radio below (no swap asked of the owner).
            bool owner = OwnerOn;
            bool noRod = owner && !AnySpare();
            var bot = !owner ? PickBot(mainSub, watch, weakest) : noRod ? null : TakeSwap(watch, now);
            if (owner && bot == null && !noRod)
            {
                Once(watch, "owner", $"[CWP 燃料] {Label(watch.Item)} {left} → 等反應爐主人來換（{level}）", Color.LightGray);
                return;
            }
            var spare = bot == null ? null : ChooseRod(watch, bot, plan);
            if (bot == null || spare == null)
            {
                bool none = !AnySpare();
                string have = Settings.Leftovers ? $"船上沒有還能燒的燃料棒（剩 {Settings.MinLeft:0.#}% 以上）" : $"船上沒有能用的備用燃料棒（{Settings.Fresh:0}% 以上）";
                Once(watch, none ? "nospare" : "nobody", none
                    ? $"[CWP 燃料] {Label(watch.Item)} {left}，{have} → 燒完就會停電，請補貨"
                    : $"[CWP 燃料] {Label(watch.Item)} {left}，{(bot == null ? "沒人有空去換" : reactor.AutoTemp ? "拿不到備用燃料棒" : "手動控制時只換熱量相同的，船上沒有")}（稍後再試）", Color.Orange);
                if (none)
                {
                    var speaker = Speech.Anyone(c => Speech.IsJob(c, "engineer"));
                    if (speaker != null) { Speech.Say(speaker, Talk.Help, Topic.Damage, $"{watch.Item.Name}快沒燃料了，船上沒有備用燃料棒！", $"cwpnofuel{watch.Item.ID}", 300f, crew: true); }
                }
                else if (bot == null && Fixes && !float.IsInfinity(eta))
                {
                    // 2.21.0 (ladder step 4): nobody at all can go: said on the radio with the seconds left.
                    var speaker = Speech.Anyone(c => Speech.IsJob(c, "engineer")) ?? Speech.Anyone(c => true);
                    if (speaker != null)
                    {
                        Speech.Say(speaker, Talk.Help, Topic.Damage, Lines.Get("fuel.nobody", "反應爐燃料棒約 [n] 秒後燒完，沒人能去換！", ("n", $"{Math.Max(0f, eta):0}")),
                            $"cwpfuelnobody{watch.Item.ID}", 60f, crew: true);
                    }
                }
                watch.CooldownUntil = now + 5.0;
                return;
            }
            float heat = Heat(container, spare);
            if (plan.Add)
            {
                // 2.20.7: in beside the weakest, which burns to 0 there (the balance keeps the heat when the fuel doubles).
                string which = plan.Live.Count == 1 ? "加入第二根" : "再加一根";
                Start(watch, bot, RodJob.Beside, spare, null, weakest, now,
                    $"{left} → {bot.Name} 去{which}讓舊的燒完（舊 {weakest.ConditionPercentage:0}%）：放上 {ChoiceText(plan)}，燃料量 {plan.Total:0} → {plan.Total + heat:0}（自動控制會調低分裂率，發熱不變；{level}）");
                Speech.Say(bot, Talk.Report, Topic.Damage, $"{watch.Item.Name}的燃料棒快燒完了，我去再放一根。", $"cwpfuel{watch.Item.ID}", 60f, fresh: true);
                return;
            }
            float after = plan.Total - (plan.Worn == null ? 0f : Heat(container, plan.Worn)) + heat;
            // The bot waits at the reactor until the worn rod is down to the recycle line (HoldReason).
            string wait = Settings.Wait && weakest != null && weakest.ConditionPercentage > PullAt(weakest.Prefab) ? $"，到了等它燒到 {PullAt(weakest.Prefab):0}% 再換" : "";
            string why = Settings.BurnDown && weakest != null ? $"（不能多放一根：{plan.AddWhyNot}）" : "";
            Start(watch, bot, RodJob.Swap, spare, plan.Worn, null, now,
                $"{left} → {bot.Name} 去換上 {ChoiceText(plan)}：一根換一根{why}，燃料量 {plan.Total:0} → {after:0}（{level}）{wait}");
            Speech.Say(bot, Talk.Report, Topic.Damage, $"{watch.Item.Name}的燃料棒快燒完了，我去換一根。", $"cwpfuel{watch.Item.ID}", 60f, fresh: true);
        }

        /// <summary>
        /// 2.20.7's Relieve test (kept in one place): on automatic control, too hot for <see cref="HotTime"/> s with a rod the
        /// load can spare; keeps the hot timer.
        /// </summary>
        private static bool RelieveDue(Watch watch, List<Item> rods, double now)
        {
            if (!Settings.Relieve || !watch.Reactor.AutoTemp || rods.Count < 2 || !ShipFacts.IsOverheating(watch.Reactor))
            {
                watch.HotSince = double.NaN;
                return false;
            }
            if (double.IsNaN(watch.HotSince)) { watch.HotSince = now; }
            return now - watch.HotSince >= HotTime && Surplus(watch.Container, NeededFuel(watch.Reactor.CorrectTurbineOutput + LoadMargin)).Count > 0;
        }

        /// <summary>
        /// Too hot for more than a moment on automatic control, with more rods than the load needs (someone put one in next
        /// to the others): the rod that can be spared best comes out before the room catches fire.
        /// </summary>
        private static bool Relieve(Submarine mainSub, Watch watch, List<Item> rods, double now)
        {
            if (!RelieveDue(watch, rods, now)) { return false; }
            float total = rods.Sum(i => Heat(watch.Container, i));
            float needed = NeededFuel(watch.Reactor.CorrectTurbineOutput + LoadMargin);
            var extra = Surplus(watch.Container, needed).FirstOrDefault();
            if (extra == null) { return false; }
            var bot = PickBot(mainSub, watch, extra);
            if (bot == null) { return false; }
            NoteRelieved(watch.Item, now);
            Start(watch, bot, RodJob.Relieve, null, null, null, now,
                $"過熱（溫度 {watch.Reactor.Temperature:0}），燃料太多：{total:0}，負載只要 {needed:0} → {bot.Name} 去拿出多的燃料棒");
            Speech.Say(bot, Talk.Alert, Topic.Damage, $"{watch.Item.Name}燃料棒太多，過熱了，我去拿掉！", $"cwpfuelhot{watch.Item.ID}", 30f);
            return true;
        }

        /// <summary>
        /// The rods that can come out with the rest still carrying the load: the one leaving the least too much first. Among
        /// equals 2.20.7 (burndown) keeps a set that lasts the lead time and takes the fullest out (the worn one burns down
        /// here; the full one goes home and comes back later); otherwise, or when no such set is left, the most worn.
        /// </summary>
        internal static List<Item> Surplus(ItemContainer container, float needed)
        {
            var rods = LiveRods(container).ToList();
            var burn = watches.TryGetValue(container.Item, out var watch) ? BurnOf(watch, Math.Max(rods.Count, 1)) : new RodBurn(0f, 0f, false);
            var surplus = new List<Item>();
            while (rods.Count > 1)
            {
                float total = rods.Sum(i => Heat(container, i));
                var fits = rods.Where(i => total - Heat(container, i) >= needed).ToList();
                if (fits.Count == 0) { break; }
                Item extra = null;
                if (Settings.BurnDown)
                {
                    extra = fits.Where(i => LastingHeat(container, rods.Where(r => r != i), burn) >= needed)
                        .OrderBy(i => total - Heat(container, i)).ThenByDescending(i => i.ConditionPercentage).FirstOrDefault();
                }
                extra ??= fits.OrderBy(i => total - Heat(container, i)).ThenBy(i => i.ConditionPercentage).First();
                surplus.Add(extra);
                rods.Remove(extra);
            }
            return surplus;
        }

        /// <summary>The fuel this reactor needs right now (for the bot taking the surplus out).</summary>
        internal static float NeededNow(Reactor reactor) => NeededFuel(reactor.CorrectTurbineOutput + LoadMargin);

        private static void Measure(Watch watch, Item rod, int rods, double now)
        {
            if (rod == null || rod != watch.Rod || rod.ConditionPercentage > watch.SampleLevel + 0.5f)
            {
                // Another rod is the weakest now: start over (the burn rate itself carries on).
                watch.Rod = rod;
                watch.SampleAt = now;
                watch.SampleLevel = rod?.ConditionPercentage ?? 0f;
                SamplePrediction(watch, restart: true);
                return;
            }
            // 2.21.0 smoke S1: vanilla's formula over the same seconds (read-only, nothing decides on it).
            SamplePrediction(watch, restart: false);
            double dt = now - watch.SampleAt;
            if (dt < SampleTime) { return; }
            float rate = (float)((watch.SampleLevel - rod.ConditionPercentage) / dt);
            SampleDone(watch, rod, rate);
            if (rate >= 0f && rate <= MaxRate)
            {
                // Kept per rod at the count it was measured with (two rods burn half as fast each): RateFor rescales it.
                float before = watch.Rate <= 0f ? rate : watch.Rate * Math.Max(watch.RateRods, 1) / Math.Max(rods, 1);
                watch.Rate = watch.Rate <= 0f ? rate : 0.5f * before + 0.5f * rate;
                watch.RateRods = Math.Max(rods, 1);
            }
            watch.SampleAt = now;
            watch.SampleLevel = rod.ConditionPercentage;
        }

        /// <summary>2.20.7's test for a player at the reactor's controls (the roster's PlayerWatch.AtItem replaces it with the warden's fixes; kept for the roster smoke's comparison).</summary>
        internal static bool PlayerAt(Item reactor) =>
            Character.CharacterList.Any(c => c.IsPlayer && !c.IsDead && c.SelectedItem == reactor);

        private static void Once(Watch watch, string key, string text, Color color)
        {
            if (watch.Note == key) { return; }
            watch.Note = key;
            Log(text, color);
        }
    }
}
