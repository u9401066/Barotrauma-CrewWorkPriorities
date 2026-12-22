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
                Wanted = () => OnBoard && Fixes.CareCraftInCrisis.On && !p.IsDead && !p.Removed && (job == null || job.CrisisFor == p),
                Ended = Ended,
                Group = BoardGroup,
            });
        }

        /// <summary>Scratch: a bot's leases for the crisis rule (no allocation in the appraisal).</summary>
        private static readonly List<BoardLease> crisisLeases = new List<BoardLease>();

        /// <summary>
        /// Why <paramref name="bot"/> may not take a crisis craft (null: it may): not a managed bot able and at home, the patient
        /// itself, hurt, holding another Life or Ship lease (any but a pinned one, parked too: the grant's self-check reads the
        /// same set, 2.22.6 review supplies-9), on a post (a Station lease or a tether), or in damage control.
        /// <paramref name="takeOut"/>: the made remedy's take-out, which the holder of the patient's own Treat lease may do
        /// (the same life, supplies-2).
        /// </summary>
        private static string CrisisBlock(Character bot, WorkKey key, Character p, bool takeOut = false)
        {
            if (!bot.IsBot || !Config.IsManagedBot(bot) || !WorldState.IsAvailable(bot) || !HomeScope.IsHome(bot.Submarine)) { return "不在船上或不能動"; }
            if (bot == p) { return "就是病人"; }
            if (Casualty.IsWounded(bot) || MedicalKnowledge.NeedsCare(bot)) { return "自己受傷"; }
            Leases.AllInto(bot, crisisLeases);
            string why = null;
            foreach (var l in crisisLeases)
            {
                if (l.Key.Equals(key) || l.Hold == LeaseHold.Pinned || (takeOut && l.Kind == WorkKind.Treat && l.Key.Target == p.ID)) { continue; }
                if (l.Class is WorkClass.Life or WorkClass.Ship) { why = "手上有救命或救船的工作"; break; }
                if (l.Class == WorkClass.Station || l.Kind is WorkKind.Gun or WorkKind.Watch or WorkKind.Helm or WorkKind.Fuel or WorkKind.Keep) { why = "在崗位上"; break; }
                if (l.Kind is WorkKind.DamageDuty or WorkKind.FireTeam or WorkKind.DoorJob) { why = "在損管"; break; }
            }
            crisisLeases.Clear();
            return why ?? (Leases.TetherOf(bot) != null ? "守著崗位" : null);
        }

        /// <summary>
        /// One bot's crisis cell: the blocks, then τ = the running walk to the machine + the batch at its skill (none when the
        /// remedy waits in the output) + the walk from there to the patient; the route's risk within the Life cap.
        /// </summary>
        private static Appraisal AppraiseCrisis(Character bot, WorkOffer offer, Character p, FabricationRecipe recipe, Item output, Item machine, Stake stake)
        {
            if (CrisisBlock(bot, offer.Key, p, takeOut: output != null) is string block) { return Appraisal.Blocked(block); }
            // 2.22.6 review (supplies-2): the made remedy goes into the pocket of the one who takes it out, and nothing hands it
            // on in a fight (lending waits for calm): only a bot that may treat the patient takes it out.
            if (output != null && !Patients.MayTreatAtAll(bot, true)) { return Appraisal.Blocked("取出的藥要由能治的人拿"); }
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
            crisisFabs ??= Fabrication.Machines().Fabs;
            var output = OutputOf(remedy, out var machine, now);
            if (CrisisBlock(bot, lease.Key, p, takeOut: output != null) is string block)
            {
                Log.Detail(LogArea.Medical, $"[CWP 醫藥] {bot.Name} 不去做 {Name(remedy)}：{block}", Color.LightBlue);
                return null;
            }
            if (output != null)
            {
                if (!Patients.MayTreatAtAll(bot, true) || !machine.IsInteractable(bot) || bot.IsItemTakenBySomeoneElse(output) || !TakeGate.May(output, bot, Audit.Mechanism.Stock) || bot.Inventory?.CanBePut(output) != true) { return null; }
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
            // Its take-out is offered from this record (supplies-1): the walk, the batch and the settle time of a normal batch.
            crisisBatches[remedy] = (p, now + (float.IsNaN(seconds) ? 0.0 : seconds * 1.5) + Settle);
            string crisis = ShipMode.Gate(ShipGate.MedicalCraft) ? "救命做藥" : "戰鬥中做藥";
            Log.Key(LogArea.Medical, $"[CWP 醫藥] {crisis}：{bot.Name} 做 1 批 {t.Name}（擋住 {p.Name} 的救命治療；{(float.IsNaN(seconds) ? "時間不明" : $"約 {seconds:0} 秒")}；人命 {stake.Lives:0.##}）", Color.Orange);
            string line = Lines.Get("care.craft.crisis", "船上沒有[item]，[patient]等著用，我去做！", ("item", t.Name), ("patient", p.Name));
            Speech.Say(bot, Talk.Report, Topic.Medic, line, "cwpcraftcrisis", $"craftcrisis:{p.ID}:{remedy}", stake, 60f);
            return Bind(lease, job);
        }

        /// <summary>
        /// The self-check's re-read at the grant (§10.3 醫藥 (d)), by other means than the appraisal: the plan lists this very
        /// item as the patient's Life block (read again; 2.22.10.2 K5 surgerycraft: or the operation's own last gate misses it,
        /// Surgery.MissingFor read again), it isn't blood, the holder has no other Life or Ship lease (any hold but
        /// its own pinned needs), and the fabricator the batch went to wasn't touched by a player within 10 s.
        /// </summary>
        private static void CheckGrant(BoardLease lease, Character bot, Character p, Identifier remedy, Fabricator fab, double now)
        {
            recheck.Clear();
            CarePlan.LifeBlocks(recheck);
            bool step = false;
            foreach (var (q, r) in recheck) { step |= q == p && r == remedy; }
            if (!step && Fixes.CareSurgeryCraft.On) { step = SurgeryMisses(p, remedy); }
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
