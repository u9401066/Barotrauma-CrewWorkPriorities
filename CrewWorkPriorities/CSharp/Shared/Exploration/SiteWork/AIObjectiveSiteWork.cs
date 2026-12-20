using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The site orders (<see cref="SiteWork"/>): searching the rooms, or restoring a beacon station. One job after the
    /// other, with vanilla's own objectives; what couldn't be done is reported with the reason.
    /// </summary>
    internal sealed class AIObjectiveSiteWork : AIObjective
    {
        private const double JobLimit = 120.0;
        private const double EvalInterval = 1.0;

        public override Identifier Identifier { get; set; } = SiteWork.OrderId;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => Working;
        public override bool KeepDivingGearOnAlsoWhenInactive => Working;
        public override bool IgnoreUnsafeHulls => Working;

        /// <summary>At it, in the site (find safety leaves it there while it's suited and breathing).</summary>
        public bool Working => !finished && started && WorldState.IsSite(character.Submarine);

        private readonly Character giver;
        private readonly Hull room;
        private readonly HashSet<Hull> rooms;
        private readonly Submarine site;
        private readonly bool restore;
        private readonly HashSet<Entity> skipped = new HashSet<Entity>();
        /// <summary>Of those, the ones it has been to (the others are reported with the reason).</summary>
        private readonly HashSet<Entity> visited = new HashSet<Entity>();
        private readonly Dictionary<string, int> reasons = new Dictionary<string, int>();
        private readonly List<string> taken = new List<string>();
        private AIObjective job;
        private Entity target;
        private string what;
        private double jobStarted;
        private double nextEval;
        private float value;
        private int repaired, welded, fuelled;
        private readonly HashSet<Item> untakeable = new HashSet<Item>();
        private bool started;
        private bool finished;

        public AIObjectiveSiteWork(Character character, AIObjectiveManager objectiveManager, Character giver, Hull room, bool restore, float priorityModifier)
            : base(character, objectiveManager, priorityModifier, restore ? SiteWork.Restore : Identifier.Empty)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.giver = giver;
            this.room = room;
            rooms = SiteWork.RoomOf(room);
            this.restore = restore;
            site = room?.Submarine;
        }

        public string Status => $"{(restore ? $"修復 {site?.Info?.Name}" : $"搜索 {Storage.HullName(room)}")}{(what != null ? $"／{what}" : "")}";

        public override float GetPriority()
        {
            if (finished || !Config.Enabled || !Config.IsAuthority || !SiteWork.Settings.Enabled)
            {
                Priority = 0f;
                return Priority;
            }
            Priority = objectiveManager.IsOrder(this) ? Math.Max(objectiveManager.GetOrderPriority(this), AIObjectiveManager.LowestOrderPriority) : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            double now = Timing.TotalTime;
            if (!started)
            {
                if (site == null || !WorldState.IsSite(site)) { Finish("要站在沉船、遺跡、信標站或站點裡下這個指令"); return; }
                if (character.Submarine != site) { Finish("我還沒到那裡，先帶我過去再下指令"); return; }
                if (restore && site.Info?.IsBeacon != true) { Finish("這裡不是信標站，不用修"); return; }
                started = true;
                SiteWork.Log(character, restore
                    ? $"開始修復 {site.Info?.Name}（{string.Join("、", SiteWork.Missing(site).DefaultIfEmpty("都正常"))}）"
                    : $"開始搜索 {site.Info?.Name} 的 {Storage.HullName(room)}");
            }
            if (character.Submarine != site && character.CurrentHull != null) { Finish("我離開那裡了"); return; }
            if (job != null && !subObjectives.Contains(job)) { EndJob(false); }
            if (job != null)
            {
                if (now - jobStarted > JobLimit) { Skip("太久做不完"); EndJob(false); }
                // Something broke out there meanwhile: leave it for now.
                else if (target != null && Hazards.At(character, target.WorldPosition, (target as Item)?.CurrentHull) is Hazards.Hazard danger) { Skip($"那裡{danger.Reason}"); EndJob(false); }
                return;
            }
            // R20 instance: this objective's evaluation
            if (now < nextEval) { return; }
            nextEval = now + EvalInterval;
            if (restore ? !NextRepair(now) : !NextPlace(now)) { Finish(null); }
        }

        private void Skip(string why)
        {
            if (target != null) { skipped.Add(target); }
            reasons.TryGetValue(why, out int count);
            reasons[why] = count + 1;
        }

        private void EndJob(bool remove = true)
        {
            if (remove && job != null) { subObjectives.Remove(job); }
            else if (job != null && subObjectives.Contains(job)) { subObjectives.Remove(job); }
            job = null;
            target = null;
            what = null;
            SteeringManager?.Reset();
        }

        private void Begin(AIObjective objective, Entity entity, string text, Action done)
        {
            target = entity;
            what = text;
            job = objective;
            jobStarted = Timing.TotalTime;
            SiteWork.Log(character, text);
            objective.Completed += () =>
            {
                if (job != objective) { return; }
                skipped.Add(entity);
                visited.Add(entity);
                done();
                EndJob();
            };
            objective.Abandoned += () =>
            {
                if (job != objective) { return; }
                Skip("走不到或做不到");
                EndJob();
            };
            AddSubObjective(objective);
        }

        private bool Reachable(Entity entity, Vector2 at, Hull hull)
        {
            if (skipped.Contains(entity)) { return false; }
            if (Hazards.At(character, at, hull) is Hazards.Hazard hazard)
            {
                target = entity;
                Skip($"那裡{hazard.Reason}");
                target = null;
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- restoring

        private bool NextRepair(double now)
        {
            Vector2 here = character.WorldPosition;
            // A rod it carries first: nothing else needs the hands.
            var rod = character.Inventory?.FindItem(i => i.HasTag(ReactorFuel.FuelTag) && i.Condition > 0f, recursive: true);
            if (rod != null && SiteWork.EmptyReactor(site) is Item reactor && Reachable(reactor, reactor.WorldPosition, reactor.CurrentHull))
            {
                Begin(new AIObjectiveEscortReach(character, objectiveManager, reactor, () => character.CanInteractWith(reactor, checkLinked: false),
                        () => reactor.OwnInventory.TryPutItem(rod, character), 60f), reactor, $"把 {rod.Name} 放進 {reactor.Name}（不啟動）", () => fuelled++);
                return true;
            }
            foreach (var item in SiteWork.Broken(site).OrderBy(Rank).ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, here)))
            {
                if (!Reachable(item, item.WorldPosition, item.CurrentHull)) { continue; }
                string why = item.Repairables.Where(r => r.IsBelowRepairThreshold).Select(WhyNot).FirstOrDefault(w => w != null);
                if (why != null)
                {
                    target = item;
                    Skip(why);
                    target = null;
                    continue;
                }
                Begin(new AIObjectiveSiteRepair(character, item, objectiveManager), item, $"修 {item.Name}（{Storage.HullName(item.CurrentHull)}，{item.ConditionPercentage:0}%）", () => repaired++);
                return true;
            }
            var leaks = SiteWork.Leaks(site).Where(g => !skipped.Contains(g)).ToList();
            if (leaks.Count == 0) { return false; }
            if (character.Inventory?.FindItem(i => i.HasTag(Welding) && i.OwnInventory?.AllItems.Any(f => f.Condition > 0f) == true, recursive: true) == null)
            {
                reasons["沒有能用的焊接工具（或燃料）"] = leaks.Count;
                return false;
            }
            foreach (var gap in leaks.OrderBy(g => Vector2.DistanceSquared(g.WorldPosition, here)))
            {
                if (!Reachable(gap, gap.WorldPosition, gap.linkedTo.OfType<Hull>().FirstOrDefault())) { continue; }
                Begin(new AIObjectiveFixLeak(gap, character, objectiveManager, isPriority: true), gap, $"焊 {Storage.HullName(gap.linkedTo.OfType<Hull>().FirstOrDefault())} 的破洞", () => welded++);
                return true;
            }
            return false;
        }

        private static readonly Identifier Welding = "weldingequipment".ToIdentifier();

        /// <summary>Power first: without it nothing else works.</summary>
        private static int Rank(Item item) => item.GetComponent<Reactor>() != null ? 0 : item.GetComponent<PowerTransfer>() != null ? 1 : item.GetComponent<Sonar>() != null ? 2 :
            item.GetComponent<Pump>() != null || item.GetComponent<OxygenGenerator>() != null ? 3 : 4;

        /// <summary>Null when it has the tool in its inventory and knows how.</summary>
        private string WhyNot(Repairable repairable)
        {
            foreach (var related in repairable.RequiredItems.Values.SelectMany(l => l))
            {
                if (character.Inventory?.FindItem(i => related.MatchesItem(i) && i.Condition > 0f, recursive: true) == null)
                {
                    return $"沒有工具（{string.Join("/", related.Identifiers.Take(2).Select(id => ItemPrefab.Prefabs.TryGet(id, out ItemPrefab p) ? p.Name.Value : id.Value))}）";
                }
            }
            return repairable.DegreeOfSuccess(character) < SiteWork.Settings.Skill ? "技能不夠（修壞了會觸電）" : null;
        }

        // ---------------------------------------------------------------- searching

        /// <summary>What lies about in these rooms or is in something it can open there, by place.</summary>
        private IEnumerable<(Item Place, List<Item> Things)> Places()
        {
            foreach (var item in Item.ItemList)
            {
                if (!rooms.Contains(item.CurrentHull) || item.Submarine != site || item.ParentInventory != null) { continue; }
                if (Haul.Loose(item)) { yield return (item, new List<Item> { item }); }
                else if (SiteWork.Openable(item, character)) { yield return (item, item.OwnInventory.AllItems.ToList()); }
            }
        }

        /// <summary>
        /// Worth taking, and there's somewhere to put it. Each thing by itself: a diving suit never fits a pocket (worn or
        /// in both hands only), which used to end the whole search with the batteries next door left behind.
        /// </summary>
        private bool Takes(Item item) => !untakeable.Contains(item) && SiteWork.Wanted(item, character) && Pockets.HasRoomFor(character, item);

        private bool NextPlace(double now)
        {
            Vector2 here = character.WorldPosition;
            Item best = null;
            float bestScore = float.MinValue;
            foreach (var (item, things) in Places())
            {
                if (skipped.Contains(item)) { continue; }
                float worth = things.Where(Takes).Sum(i => Math.Max(SiteWork.Worth(i), 1f));
                if (worth <= 0f) { continue; }
                // The most valuable place, less the way there.
                float score = worth - Vector2.Distance(item.WorldPosition, here) / 10f;
                if (score <= bestScore || !Reachable(item, item.WorldPosition, item.CurrentHull)) { continue; }
                best = item;
                bestScore = score;
            }
            if (best == null) { return false; }
            var place = best;
            bool loose = Haul.Loose(place);
            Begin(new AIObjectiveEscortReach(character, objectiveManager, place, () => character.CanInteractWith(place, checkLinked: false),
                () =>
                {
                    if (!loose) { SiteWork.Log(character, $"{place.Name} 裡有：{string.Join("、", place.OwnInventory.AllItems.GroupBy(i => i.Name).Take(8).Select(g => $"{g.Key}×{g.Count()}{(g.Any(i => SiteWork.Wanted(i, character)) ? $"（拿，{SiteWork.Worth(g.First()):0}）" : "")}"))}"); }
                    if (loose) { Take(place); }
                    else { foreach (var item in place.OwnInventory.AllItems.Where(Takes).OrderByDescending(SiteWork.Worth).ToList()) { Take(item); } }
                    return true;
                }, 45f), place, loose ? $"撿 {place.Name}" : $"搜 {place.Name}", () => { });
            return true;
        }

        private void Take(Item item)
        {
            if (character.AIController is not HumanAIController ai || character.Inventory == null) { return; }
            // Taken along with the one before (a stack moves as one).
            if (item.GetRootInventoryOwner() == character)
            {
                taken.Add(item.Name);
                value += SiteWork.Worth(item);
                return;
            }
            float worth = SiteWork.Worth(item);
            string name = item.Name;
            bool got = Pockets.HasRoomFor(character, item) && (ai.TakeItem(item, character.Inventory, equip: false, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true) ||
                Pockets.TryPack(character, item));
            if (got && item.GetRootInventoryOwner() == character)
            {
                taken.Add(name);
                value += worth;
                return;
            }
            SiteWork.Log(character, $"拿不了 {name}（值 {worth:0}{(Pockets.HasRoomFor(character, item) ? "" : "，沒有空位")}）", Color.Orange);
            untakeable.Add(item);
        }

        // ---------------------------------------------------------------- done

        private void Finish(string problem)
        {
            if (finished) { return; }
            finished = true;
            EndJob();
            IsCompleted = true;
            string name = giver != null ? giver.DisplayName + "，" : "";
            string left = string.Join("、", reasons.Select(p => p.Value > 1 ? $"{p.Key} ×{p.Value}" : p.Key));
            string text;
            if (problem != null) { text = problem; }
            else if (restore)
            {
                var missing = SiteWork.Missing(site);
                text = $"修好 {repaired} 個設備、補了 {welded} 個洞{(fuelled > 0 ? $"、放了 {fuelled} 支燃料棒" : "")}。" + (missing.Count > 0 ? $"還差：{string.Join("、", missing)}。" : "都正常了！");
            }
            else
            {
                var behind = Places().Where(p => !skipped.Contains(p.Place) || visited.Contains(p.Place)).SelectMany(p => p.Things).Where(i => SiteWork.Wanted(i, character)).Select(i => i.Name).ToList();
                text = $"{Storage.HullName(room)}搜完了，{(taken.Count == 0 ? "沒有值得拿的東西" : $"拿了 {taken.Count} 件（{string.Join("、", taken.Take(4))}{(taken.Count > 4 ? "…" : "")}，約值 {value:0}）")}{(behind.Count > 0 ? $"，{behind.Count} 件帶不走（{string.Join("、", behind.Distinct().Take(3))}）" : "")}。";
            }
            SiteWork.Log(character, text + (left.Length > 0 ? $"｜沒做的：{left}" : ""), problem != null ? Color.Orange : Color.LightGreen);
            Speech.Say(character, problem != null ? Talk.Help : Talk.Report, Topic.Escort, name + text, $"cwpsitedone{character.ID}", 5f);
            // Done: back to the order it had before (an escort carries on escorting).
            var order = objectiveManager.CurrentOrders.FirstOrDefault(o => o?.Objective == this);
            if (order != null) { objectiveManager.DismissSelf(order); }
        }

        public override void Reset()
        {
            base.Reset();
            job = null;
            target = null;
            what = null;
        }
    }
}
