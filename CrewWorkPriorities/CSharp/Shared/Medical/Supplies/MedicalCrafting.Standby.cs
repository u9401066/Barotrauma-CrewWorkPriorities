using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Only a currently missing remedy can bring the attending medic off standby, for one direct trip.</summary>
    internal static partial class MedicalCrafting
    {
        internal sealed class DirectOrder
        {
            public int Medic;
            public Identifier Item;
            public bool Collect;
        }

        /// <summary>Still Support. Allow for the incumbent standby's stickiness without bidding as a Life job.</summary>
        internal static WorkOffer NormalOffer(WorkKey key, int site, DirectOrder direct)
        {
            float value = LeaseRules.ClassValue(WorkClass.Support);
            string label = "醫療用品：補做或取出";
            if (direct != null)
            {
                value += MedBrief.StandbyPriority;
                label = $"病患備藥：{(direct.Collect ? "取出" : "直接做一批")} {Name(direct.Item)}";
            }
            return new WorkOffer(key, label, "MedicalCrafting", value, siteHull: site, cls: WorkClass.Support, ttl: 3f,
                needs: direct == null ? WorkNeeds.None : WorkNeeds.PatientMedicine, pinnedTo: direct?.Medic ?? 0,
                stake: new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: value));
        }

        private static bool Attending(Character c) =>
            c != null && c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && HomeScope.IsHome(c.Submarine) &&
            MedBrief.StandbyPlace(c) != null && c.AIController is HumanAIController ai && !ai.ObjectiveManager.HasOrders() &&
            MedicDuty.RescueTarget(ai) == null && !Casualty.IsWounded(c) && !MedicalKnowledge.NeedsCare(c) &&
            (carrier == null || carrier == c || GameClock.Now >= carrierUntil);

        /// <summary>During appraisal the medic is on standby. At actuation that lease has yielded to this exact job.</summary>
        internal static bool DirectDuty(BoardLease current, int medic, WorkKey? taking = null) =>
            current != null && current.Live && current.State != LeaseState.Parked &&
            ((current.Key.Kind == WorkKind.Standby && current.Key.Sub == 0 && current.Key.Target == medic) ||
             (taking is WorkKey key && current.Key.Equals(key) && current.Offer.Needs == WorkNeeds.PatientMedicine &&
              current.Offer.PinnedTo == medic));

        private static bool ReadyForDirect(Character c, in WorkOffer offer) =>
            Mine.direct is DirectOrder order && c.ID == order.Medic && offer.PinnedTo == c.ID && Attending(c) &&
            DirectDuty(Leases.CurrentOf(c), c.ID, offer.Key) && MedBrief.MissingNow.Contains(order.Item);

        /// <summary>Kit floors are not a patient's shortage. The same rule applies on survey and again at grant.</summary>
        internal static bool DirectTarget(Target t, IReadOnlyCollection<Identifier> missing) =>
            t.Patient && t.Have == 0 && t.Need > 0 && missing.Contains(t.Item);

        private static bool CanBatch(Target t, double now) =>
            DirectTarget(t, MedBrief.MissingNow) && (!skip.TryGetValue(t.Item, out double until) || now >= until) &&
            MayStart(started.GetValueOrDefault(t.Item), t.Need, MedicalKnowledge.IsReusable(t.Item));

        /// <summary>One plan pass per ten-second survey at most, shared across all candidates and never inside bidding.</summary>
        private static void SurveyDirect(List<Target> targets, double now)
        {
            if (!WorkBoard.IsOn(WorkKind.Standby) || MedBrief.MissingNow.Count == 0) { return; }
            var medic = Character.CharacterList.FirstOrDefault(c => Attending(c) && DirectDuty(Leases.CurrentOf(c), c.ID));
            if (medic == null) { return; }
            foreach (var f in boardFabs)
            {
                if (f.fabricatedItem != null || !expected.TryGetValue(f.Item, out var left) || !left.Patient ||
                    left.Prefab == null || now >= left.Until || !MedBrief.MissingNow.Contains(left.Prefab.Identifier)) { continue; }
                var output = f.OutputContainer.Inventory;
                if (output == null || output.Locked || Fabrication.Selected(f) || !output.AllItems.Any(i =>
                    i.Prefab == left.Prefab && !i.Removed && i.Condition > 0f && Fabrication.Ours(i) &&
                    (!leftAlone.TryGetValue(i, out double until) || now >= until))) { continue; }
                Mine.direct = new DirectOrder { Medic = medic.ID, Item = left.Prefab.Identifier, Collect = true };
                normalRecipe = null;
                return;
            }
            Pass pass = null;
            string reason = null;
            foreach (var t in targets)
            {
                if (!CanBatch(t, now)) { continue; }
                pass ??= new Pass(medic, boardFabs, boardDecons, targets, now);
                var plan = pass.Plan(t);
                if (OneBatch(plan, t.Item) is string why)
                {
                    reason ??= $"{t.Name}：{why}";
                    continue;
                }
                normalRecipe = (FabricationRecipe)plan.Steps[0].Recipe.Tag;
                Mine.direct = new DirectOrder { Medic = medic.ID, Item = t.Item };
                break;
            }
            if (Mine.direct != null) { reason = null; }
            if (reason != null && reason != Mine.directNote)
            {
                Log.Detail(LogArea.Medical, $"[CWP 醫藥] 維持醫療待命，不能直接備藥：{reason}", Color.LightBlue);
            }
            Mine.directNote = reason;
        }

        /// <summary>Recheck the exact patient remedy, never fall through to the normal stock or salvage loop.</summary>
        private static Actuation StartDirect(BoardLease lease, HumanAIController ai, double now)
        {
            var medic = lease.Bot;
            var order = Mine.direct;
            string why = "醫官已有任務或病患需求已改變";
            if (ReadyForDirect(medic, lease.Offer))
            {
                if (order.Collect)
                {
                    if (TryCollect(medic, ai, Duty.Standby, boardFabs, boardDecons, now, order.Item)) { return Bind(lease, job); }
                    why = "指定藥品已取走或現在拿不到";
                }
                else if (ingredient == null)
                {
                    var targets = Targets(boardFabs);
                    var t = targets.Find(candidate => candidate.Item == order.Item);
                    if (t != null && CanBatch(t, now))
                    {
                        var pass = new Pass(medic, boardFabs, boardDecons, targets, now);
                        var plan = pass.Plan(t);
                        why = OneBatch(plan, t.Item) ?? StartBatch(t, plan, plan.Steps[0], pass, ai, now, out _);
                        if (why == null && job != null) { return Bind(lease, job); }
                    }
                }
            }
            normalWanted = false;
            Log.Detail(LogArea.Medical, $"[CWP 醫藥] {medic.Name} 取消「{lease.Offer.Label}」：{why}，不改做補庫或拆解", Color.LightBlue);
            return null;
        }
    }
}
