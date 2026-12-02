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
            if (!Settings.Relieve || !watch.Reactor.AutoTemp || rods.Count < 2 || !ShipFacts.IsOverheating(watch.Reactor))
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
    }
}
