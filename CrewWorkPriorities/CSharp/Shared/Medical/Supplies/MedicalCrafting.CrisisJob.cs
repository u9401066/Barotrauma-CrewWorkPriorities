// 2.22.6 K4 (SPEC-2.22.6 §3.7, D4): the crisis craft's board job: the offer, the per-bot appraisal (blocks and τ), the grant
// (one batch, or taking the made remedy out), the Life line care.craft.crisis, and the self-check's re-read at the grant.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The crisis craft's board job (2.22.6 §3.7, D4).</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>
        /// One patient's crisis job (key Job, the patient, Sub 5): Life class, the craft stake and clock; sited at the machine
        /// holding the made remedy, else at the first fabricator.
        /// </summary>
        private static void Offer(Character p, Identifier remedy, Stake stake, float clock, FabricationRecipe recipe, Item output, Item machine)
        {
            var key = new WorkKey(WorkKind.Job, p.ID, (int)ErrandSource.Crafting);
            int site = (machine ?? (crisisFabs.Count > 0 ? crisisFabs[0].Item : null))?.CurrentHull?.ID ?? 0;
            string label = output != null ? $"取藥救命：{Name(remedy)} → {p.Name}" : $"做藥救命：{Name(remedy)} → {p.Name}";
            var offer = new WorkOffer(key, label, "MedicalCrafting", LeaseRules.ClassValue(WorkClass.Life), clock: clock, siteHull: site, cls: WorkClass.Life, ttl: 3f, stake: stake);
            BoardJobs.Publish(new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => AppraiseCrisis(bot, o, p, recipe, output, machine, stake),
                Act = lease => ActCrisis(lease, p, remedy, stake),
                Wanted = () => OnBoard && !p.IsDead && !p.Removed && (job == null || job.CrisisFor == p),
                Ended = Ended,
                Group = BoardGroup,
            });
        }

        /// <summary>
        /// Why <paramref name="bot"/> may not take a crisis craft (null: it may): not a managed bot able and at home, the patient
        /// itself, hurt, holding another Life or Ship lease, on a post (a Station lease or a tether), or in damage control.
        /// </summary>
        private static string CrisisBlock(Character bot, WorkKey key, Character p)
        {
            if (!bot.IsBot || !Config.IsManagedBot(bot) || !WorldState.IsAvailable(bot) || !HomeScope.IsHome(bot.Submarine)) { return "不在船上或不能動"; }
            if (bot == p) { return "就是病人"; }
            if (Casualty.IsWounded(bot) || MedicalKnowledge.NeedsCare(bot)) { return "自己受傷"; }
            var l = Leases.Of(bot);
            if (l != null && !l.Key.Equals(key))
            {
                if (l.Class is WorkClass.Life or WorkClass.Ship) { return "手上有救命或救船的工作"; }
                if (l.Class == WorkClass.Station || l.Kind is WorkKind.Gun or WorkKind.Watch or WorkKind.Helm or WorkKind.Fuel or WorkKind.Keep) { return "在崗位上"; }
                if (l.Kind is WorkKind.DamageDuty or WorkKind.FireTeam or WorkKind.DoorJob) { return "在損管"; }
            }
            return Leases.TetherOf(bot) != null ? "守著崗位" : null;
        }

        /// <summary>
        /// One bot's crisis cell: the blocks, then τ = the running walk to the machine + the batch at its skill (none when the
        /// remedy waits in the output) + the walk from there to the patient; the route's risk within the Life cap.
        /// </summary>
        private static Appraisal AppraiseCrisis(Character bot, WorkOffer offer, Character p, FabricationRecipe recipe, Item output, Item machine, Stake stake)
        {
            if (CrisisBlock(bot, offer.Key, p) is string block) { return Appraisal.Blocked(block); }
            double now = Timing.TotalTime;
            float craft = 0f;
            if (output == null)
            {
                Fabricator fab = null;
                foreach (var f in Fabrication.Makers(crisisFabs, recipe, bot))
                {
                    if (f.fabricatedItem == null && Actuate.May(f.Item, now)) { fab = f; break; }
                }
                if (fab == null) { return Appraisal.Blocked("製造機忙或玩家 10 秒內動過"); }
                machine = fab.Item;
                craft = CraftSeconds(recipe, fab, bot, now);
                if (float.IsNaN(craft) || !WorthStarting(craft)) { return Appraisal.Blocked("這人做太慢"); }
            }
            var hull = machine?.CurrentHull;
            if (hull == null || p.CurrentHull == null) { return Appraisal.Blocked("不在船艙裡"); }
            float there = HullChart.Seconds(bot, hull, running: true, out bool exact);
            float back = HullChart.Seconds(hull, p.CurrentHull);
            float tau = there + craft + back;
            if (float.IsInfinity(tau) || float.IsNaN(tau)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Route(bot, hull.ID, craft);
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Life, risk, stake.Lives, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(tau, exact, risk, parts, 0f, 0f);
        }

        /// <summary>
        /// The grant: the made remedy taken out (the second step), or one batch at a fabricator no player touched within 10 s.
        /// Nothing possible now: no actuation (the lease is let go; the look is made again). A started batch is counted, checked
        /// against the rules (<see cref="CrisisWrong"/>), logged and said once (care.craft.crisis, a Life line).
        /// </summary>
        private static Actuation ActCrisis(BoardLease lease, Character p, Identifier remedy, Stake stake)
        {
            var bot = lease.Bot;
            double now = Timing.TotalTime;
            if (!OnBoard || job != null || p.IsDead || p.Removed || bot?.AIController is not HumanAIController ai) { return null; }
            if (CrisisBlock(bot, lease.Key, p) is string block)
            {
                Log.Detail(LogArea.Medical, $"[CWP 醫藥] {bot.Name} 不去做 {Name(remedy)}：{block}", Color.LightBlue);
                return null;
            }
            crisisFabs ??= Fabrication.Machines().Fabs;
            var output = OutputOf(remedy, out var machine, now);
            if (output != null)
            {
                if (!machine.IsInteractable(bot) || bot.IsItemTakenBySomeoneElse(output) || !TakeGate.May(output, bot, Audit.Mechanism.Stock) || bot.Inventory?.CanBePut(output) != true) { return null; }
                if (!Collect(bot, ai, output, machine, now, crisis: true)) { return null; }
                job.CrisisFor = p;
                job.Patient = true;
                Log.Key(LogArea.Medical, $"[CWP 醫藥] {bot.Name} 去{machine.Name}取出 {output.Name}（{p.Name} 等著用）", Color.LightGreen);
                return Bind(lease, job);
            }
            var (fabs, decons) = Fabrication.Machines();
            var t = CrisisTarget(remedy, p.Name);
            var pass = new Pass(bot, Untouched(fabs, now), decons, new List<Target> { t }, now);
            var plan = pass.Plan(t);
            string why = OneBatch(plan, remedy) ?? StartBatch(t, plan, plan.Steps[0], pass, ai, now, out _, crisis: true);
            if (why != null || job == null)
            {
                looks.Remove(remedy);
                Log.Detail(LogArea.Medical, $"[CWP 醫藥] {bot.Name} 沒能開始做 {t.Name}：{why ?? "沒有工作"}", Color.LightBlue);
                return null;
            }
            job.CrisisFor = p;
            CrisisCrafts++;
            var fab = job.Batch?.Fabricator;
            CheckGrant(lease, bot, p, remedy, fab, now);
            float seconds = fab != null ? CraftSeconds(job.Batch.Recipe, fab, bot, now) : float.NaN;
            string crisis = Quiet() ? "救命做藥" : "戰鬥中做藥";
            Log.Key(LogArea.Medical, $"[CWP 醫藥] {crisis}：{bot.Name} 做 1 批 {t.Name}（擋住 {p.Name} 的救命治療；{(float.IsNaN(seconds) ? "時間不明" : $"約 {seconds:0} 秒")}；人命 {stake.Lives:0.##}）", Color.Orange);
            string line = Lines.Get("care.craft.crisis", "船上沒有[item]，[patient]等著用，我去做！", ("item", t.Name), ("patient", p.Name));
            Speech.Say(bot, Talk.Report, Topic.Medic, line, "cwpcraftcrisis", $"craftcrisis:{p.ID}:{remedy}", stake, 60f);
            return Bind(lease, job);
        }

        /// <summary>
        /// The self-check's re-read at the grant (§10.3 醫藥 (d)), by other means than the appraisal: the plan lists this very
        /// item as the patient's Life block (read again), it isn't blood, the holder has no other Life or Ship lease (any hold but
        /// its own pinned needs), and the fabricator the batch went to wasn't touched by a player within 10 s.
        /// </summary>
        private static void CheckGrant(BoardLease lease, Character bot, Character p, Identifier remedy, Fabricator fab, double now)
        {
            recheck.Clear();
            CarePlan.LifeBlocks(recheck);
            bool step = false;
            foreach (var (q, r) in recheck) { step |= q == p && r == remedy; }
            bool other = false;
            foreach (var l in Leases.All(bot))
            {
                other |= l != lease && l.Hold != LeaseHold.Pinned && l.Class is WorkClass.Life or WorkClass.Ship;
            }
            bool touched = fab != null && !Actuate.May(fab.Item, now);
            bool blood = MedicalKnowledge.IsBloodPackItem(remedy);
            if (step && !other && !touched && !blood) { return; }
            CrisisWrong++;
            string what = !step ? "計畫裡沒有這一樣擋住救命步驟" : blood ? "血袋" : other ? "做的人手上還有救命或救船的工作" : "製造機玩家 10 秒內動過";
            Log.Problem(LogArea.Medical, $"[CWP 醫藥] 危機做藥不合規則：{bot.Name} 做 {Name(remedy)} 給 {p.Name}（{what}）", Color.Red);
        }
    }
}
