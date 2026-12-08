using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Which rod, which bot, and the swap itself.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>
        /// Partly used rods are spares too, down to this much (or "fresh", if lower): otherwise every rod taken out at
        /// half sat in a cabinet for good, and they piled up.
        /// </summary>
        private const float UseUpFrom = 20f;

        private static bool IsSpare(Item i) =>
            !i.Removed && !i.Illegitimate && i.HasTag(FuelTag) && i.ConditionPercentage >= Math.Min(Settings.Fresh, UseUpFrom) &&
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
                // Same heat either way (a rod's heat doesn't depend on its wear): the most used one first, leftovers burn up.
                score += item.ConditionPercentage / 200f;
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
                if (!Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsAboard(c, mainSub)) { continue; }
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
            catch (Exception e) { ModLog.Error("ReactorFuel.Balance", e); }
        }
    }
}
