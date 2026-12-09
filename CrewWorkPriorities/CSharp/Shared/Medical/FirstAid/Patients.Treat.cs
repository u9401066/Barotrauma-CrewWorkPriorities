using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The Treat kind's owner (2.21.0, with &lt;Board kinds&gt; treat on): once a second, for each Treat task (lives first),
    /// the caregiver order (<see cref="CareOrder"/>) on this second's rows; the first who may take it is asked through the
    /// board (Leases.Request: its mind, then its leases), the next on a refusal, and when every one of them declined, the
    /// least unwilling is drafted (Leases.Draft: a life is never left for a mood). The holder keeps it while it is at it
    /// (stickiness); one taken off it (hurt, an order) lets it go. A player treating a patient who isn't urgent holds the
    /// task (no bot is sent); an urgent one or one in arrest the bots keep treating whoever holds them. Nobody can: the task
    /// says why (blocked). A bot whose lease ran out without it showing up is passed over for <see cref="BackOff"/> seconds.
    /// In the first-aid target check (FirstAidRules) a managed bot then takes only its leased patient, itself, a life
    /// nobody holds (the safety net) and a life in its own room (the proximity net: an assist).
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>Seconds a bot whose Treat lease expired without it showing up isn't asked again for that patient.</summary>
        internal const double BackOff = 20.0;
        /// <summary>A player within this distance (px, about 2 m) of a patient they are treating holds the task.</summary>
        private const float PlayerReach = 200f;
        /// <summary>The best medical skill below which caregivers="skill" says once that only basic first aid can be given.</summary>
        private const float BasicSkill = 40f;

        private static readonly Dictionary<(int Bot, int Patient), double> backOff = new Dictionary<(int, int), double>();
        /// <summary>This second's answers of the members ranked before the holder, per patient (the smoke check reads them).</summary>
        private static readonly Dictionary<int, Dictionary<int, string>> passedOver = new Dictionary<int, Dictionary<int, string>>();
        private static readonly Dictionary<(int Bot, int Hull), double> coverSaid = new Dictionary<(int, int), double>();
        private static bool basicSaid;

        private static void ResetTreat()
        {
            backOff.Clear();
            passedOver.Clear();
            coverSaid.Clear();
            basicSaid = false;
        }

        /// <summary>The bot's rescue loop (the order's when it has one, else its own).</summary>
        internal static AIObjectiveRescueAll RescueAllOf(HumanAIController ai) =>
            ai?.ObjectiveManager.CurrentOrders.Select(o => o.Objective).OfType<AIObjectiveRescueAll>().FirstOrDefault() ?? ai?.ObjectiveManager.GetObjective<AIObjectiveRescueAll>();

        /// <summary>
        /// Why this bot can't take this patient's Treat task now (null: it can): the roster's free test (managed, at home,
        /// hands, no player order, not escaping, a tether), hurt or off duty itself, no rescue loop, doesn't know of them,
        /// passed over after a lease it didn't show up for, nothing it could give (the rescue gate), the home scope's gate.
        /// <paramref name="floor"/>: the life floor's pass (nobody passed this whole test: a tether doesn't refuse a life).
        /// </summary>
        internal static string WhyNotTreat(Character bot, Character p, HumanAIController ai, bool floor = false)
        {
            if (bot == null || p == null || bot == p) { return "自己"; }
            if (ai == null || bot.IsIncapacitated) { return "不能行動"; }
            var need = new FreeNeed(WorkKind.Treat, LifeAtStake(p) ? WorkClass.Life : WorkClass.Support, float.NaN, p.CurrentHull,
                FreeFlags.Aboard | FreeFlags.BothHands | (floor ? FreeFlags.LifeFloor : FreeFlags.None), FreeClaims.Escape);
            if (Roster.WhyNot(bot, need) is string why) { return why; }
            if (Casualty.IsWounded(bot)) { return "自己受重傷"; }
            if (Triage.OffDuty(bot)) { return "身體不適合值勤"; }
            if (RescueAllOf(ai) == null) { return "沒有急救的工作"; }
            if (!Awareness.Knows(bot, Awareness.Kind.Patient, p)) { return "不知道有人受傷"; }
            // 2.21.1 (T, <CareFixes treatbackoff>): the back-off never holds the life floor's round back.
            if (!(floor && Fixes.TreatBackoff.On) && backOff.TryGetValue((bot.ID, p.ID), out double until) && Timing.TotalTime < until) { return "剛才拿了沒去"; }
            if (!RescueGate.Allows(bot, p)) { return "身上和拿得到的地方沒有能用的"; }
            if (HomeScope.Station != null && p.CurrentHull?.Submarine is Submarine where && where == HomeScope.Station &&
                !HomeScope.MayWorkAt(bot, where, HomeWork.Rescue, FirstAidRules.LifeCritical(p)))
            {
                return "哨站的規則不讓去";
            }
            return null;
        }

        /// <summary>
        /// This second's caregiver rows for one patient (every managed bot; plain values for <see cref="CareOrder"/>);
        /// <paramref name="floor"/>: the life floor's pass.
        /// </summary>
        private static List<CareMember> CareRows(Character p, in WorkOffer offer, Dictionary<int, Character> byId, bool floor = false)
        {
            var rows = new List<CareMember>();
            bool life = offer.Class == WorkClass.Life;
            bool outsider = Outsider(p);
            foreach (var c in Character.CharacterList)
            {
                if (c == p || c.Removed || c.IsDead || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                byId[c.ID] = c;
                float seconds = HullChart.Seconds(c, p.CurrentHull);
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { seconds = Vector2.Distance(c.WorldPosition, p.WorldPosition) / HullGraph.DefaultSpeed; }
                // The mind's term only for a patient who can wait (a life is never a matter of mood).
                float term = life ? 0f : Minds.Term(c, offer, seconds);
                if (float.IsNaN(term) || float.IsInfinity(term)) { term = 0f; }
                bool caregiver = WorldState.IsCaregiver(c);
                bool firstAid = Config.GetProfile(c)?.FirstAid == true;
                // Only who the order could pick is looked at closely (the rescue gate's look-up is the costly part).
                bool relevant = caregiver || firstAid || (CaregiversBySkill && life);
                float distance = MedicDuty.RescueDistance(c, p);
                // At it is at the patient (holding them, or within the handoff range); on the way or fetching something isn't.
                var target = MedicDuty.RescueTarget(ai);
                int treating = target == null ? 0 : target != p ? target.ID : c.SelectedCharacter == p || distance <= HandoffRange ? p.ID : 0;
                rows.Add(new CareMember(c.ID, caregiver, c == WorldState.ActingMedic, firstAid, c.GetSkillLevel(Tags.MedicalSkill),
                    distance, seconds + term, treating, caregiver && MedicDuty.FreeFor(c, p),
                    relevant && WhyNotTreat(c, p, ai, floor) == null, !outsider || Passengers.MayTreat(c, p)));
            }
            return rows;
        }

        /// <summary>The Treat owner's second (inside WorkBoard.Guard: an exception here leaves 2.20.7's self-selection as it is).</summary>
        private static void AssignCaregivers(double now)
        {
            passedOver.Clear();
            var byId = new Dictionary<int, Character>();
            foreach (var (p, offer) in CareQueue())
            {
                var key = offer.Key;
                var holder = Leases.Holder(key);
                if (PlayerHolds(p, out var player))
                {
                    if (holder != null) { Leases.Release(holder, LeaseEnd.Player, $"玩家 {player.Name} 在處理"); }
                    WorkFeed.Block(key, null);
                    continue;
                }
                var need = FreeNeed.For(offer);
                var rows = CareRows(p, offer, byId);
                var care = new CarePatient(p.ID, offer.Class == WorkClass.Life, IsVipPatient(p) || IsUrgent(p), Outsider(p));
                var order = CareOrder(care, rows, CaregiversBySkill);
                // The life floor: nobody passes the whole test (the roster's "someone else could" counted the patient, the hurt
                // or the unaware): a tethered bot refused only by its tether may go, and Admit drops its tether. 2.21.1 (T): also
                // when back-offs are out (with treatbackoff on, the floor's pass doesn't hold a back-off against anyone).
                if (order.Count == 0 && care.Life && (Leases.TetherCount > 0 || (Fixes.TreatBackoff.On && backOff.Count > 0)))
                {
                    rows = CareRows(p, offer, byId, floor: true);
                    order = CareOrder(care, rows, CaregiversBySkill);
                    need = need.With(FreeFlags.LifeFloor);
                }
                if (holder?.Bot is Character held && !held.Removed)
                {
                    // The holder keeps it while it may and nobody of a better step is there (2.20.7: a first-aider gives way to
                    // a free caregiver); one already at the patient only to a caregiver who has come close (a free medic
                    // elsewhere may be at a gun and never come: the patient isn't taken from the one treating them for that).
                    // A better one or a holder that can't any more lets it go to the order below.
                    int at = order.FindIndex(o => o.Id == held.ID);
                    string why = at < 0 ? WhyNotTreat(held, p, held.AIController as HumanAIController) ?? "照順序排不上" : null;
                    if (at >= 0 && !Displaces(order[0], order[at], rows))
                    {
                        Ask(held, p, offer, need, StepText(order[at].Step), out _);
                        AskCover(held, p, offer, now);
                        continue;
                    }
                    Leases.Release(holder, Casualty.IsWounded(held) || Triage.OffDuty(held) || held.IsIncapacitated ? LeaseEnd.Unfit : LeaseEnd.Released,
                        why ?? $"交給 {byId[order[0].Id].Name}（{StepText(order[0].Step)}）");
                }
                if (CaregiversBySkill) { SayBasicOnly(rows, byId); }
                if (order.Count == 0)
                {
                    WorkFeed.Block(key, $"沒有能處理的人（{NobodyWhy(p, rows, byId)}）");
                    continue;
                }
                var refused = new Dictionary<int, string>();
                passedOver[p.ID] = refused;
                Character granted = null;
                var declined = new List<(Character Bot, CareStep Step)>();
                foreach (var (id, step) in order)
                {
                    var bot = byId[id];
                    if (Ask(bot, p, offer, need, StepText(step), out string no))
                    {
                        granted = bot;
                        break;
                    }
                    refused[id] = no;
                    if (Minds.Declined(bot, key)) { declined.Add((bot, step)); }
                }
                // Every feasible one declined: the least unwilling goes anyway (the owner's draft floor).
                if (granted == null && declined.Count > 0 && declined.Count == refused.Count)
                {
                    var (bot, step) = declined[0];
                    if (Leases.Draft(bot, offer, need, $"{StepText(step)}；大家都不想去", RescueAllOf(bot.AIController as HumanAIController),
                        () => TreatPresent(bot, p), out _, out string no, Ended) != AdmitVerdict.Refuse)
                    {
                        granted = bot;
                        refused.Remove(bot.ID);
                    }
                    else { refused[bot.ID] = no; }
                }
                WorkFeed.Block(key, granted != null ? null : $"沒人接：{string.Join("；", refused.Take(3).Select(r => $"{byId[r.Key].Name} {r.Value}"))}");
                if (granted != null) { AskCover(granted, p, offer, now); }
            }
        }

        /// <summary>
        /// The order's first takes the task from its holder: a better step, and the holder isn't at the patient yet or the
        /// first is a caregiver within the handoff range of them ("a medic arriving takes over").
        /// </summary>
        private static bool Displaces((int Id, CareStep Step) first, (int Id, CareStep Step) holder, List<CareMember> rows)
        {
            if (first.Id == holder.Id || first.Step >= holder.Step) { return false; }
            if (holder.Step != CareStep.Sticky && holder.Step != CareStep.StickyHelper) { return true; }
            var row = rows.FirstOrDefault(r => r.Id == first.Id);
            return row.Caregiver && row.Distance <= HandoffRange;
        }

        /// <summary>Asks the board for this bot to treat this patient (again: a heartbeat); false with the refusal's words.</summary>
        private static bool Ask(Character bot, Character p, in WorkOffer offer, in FreeNeed need, string reason, out string why)
        {
            // The reason is the care step: the board's grant line reads "[CWP 交班] 救治 Carlton：Jina 拿到｜最會醫的有空的人".
            var verdict = Leases.Request(bot, offer, need, reason, RescueAllOf(bot.AIController as HumanAIController),
                () => TreatPresent(bot, p), out _, out why, Ended);
            return verdict != AdmitVerdict.Refuse;
        }

        /// <summary>
        /// The owner's end callback: a lease that ran out without the bot showing up passes it over for <see cref="BackOff"/>
        /// seconds. 2.21.1 (T, &lt;CareFixes treatbackoff&gt;): only when it really didn't come (RosterSweep.Penalised): a
        /// reflex (fleeing a fire), a player order or more urgent work isn't held against it.
        /// </summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (end != LeaseEnd.Expired || lease?.Bot == null) { return; }
            if (Fixes.TreatBackoff.On && !RosterSweep.Penalised(lease, out string cause))
            {
                Audit.Count(Audit.Mechanism.Treat, $"不退避：{cause}");
                return;
            }
            Audit.Count(Audit.Mechanism.Treat, "退避 20 秒");
            if (backOff.Count > 128) { foreach (var k in backOff.Where(b => Timing.TotalTime >= b.Value).Select(b => b.Key).ToList()) { backOff.Remove(k); } }
            backOff[(lease.Bot.ID, lease.Key.Target)] = Timing.TotalTime + BackOff;
        }

        /// <summary>Why nobody can take the patient (the first reasons, for the blocked task).</summary>
        private static string NobodyWhy(Character p, List<CareMember> rows, Dictionary<int, Character> byId)
        {
            if (rows.Count == 0) { return "沒有能行動的船員"; }
            var reasons = rows.Take(3).Select(r => byId.TryGetValue(r.Id, out var c) ? $"{c.Name} {WhyNotTreat(c, p, c.AIController as HumanAIController) ?? (Outsider(p) ? "乘客規則" : "排不上")}" : "?");
            return string.Join("；", reasons);
        }

        /// <summary>caregivers="skill" without a medic and the best skill aboard below <see cref="BasicSkill"/>: said once a round.</summary>
        private static void SayBasicOnly(List<CareMember> rows, Dictionary<int, Character> byId)
        {
            if (basicSaid || rows.Count == 0 || rows.Any(r => byId[r.Id].IsMedic)) { return; }
            var best = rows.OrderByDescending(r => r.Medical).ThenBy(r => r.Id).First();
            if (best.Medical >= BasicSkill) { return; }
            basicSaid = true;
            Journal.Note(Journal.Hands, $"沒有醫官：{byId[best.Id].Name}（醫療 {best.Medical:0}）只能做基本急救，重傷請玩家處理");
        }

        /// <summary>
        /// A player holds the task: treating a patient who isn't urgent and isn't in need of CPR, within reach. An urgent
        /// patient or one in arrest is never left to a player alone (the bots treat alongside: FirstAidRules.Held.cs).
        /// </summary>
        internal static bool PlayerHolds(Character p, out Character player)
        {
            player = PlayerWatch.Treating(p);
            if (player == null || player == p || IsUrgent(p) || Resuscitation.NeedsCpr(p)) { return false; }
            return Vector2.Distance(player.WorldPosition, p.WorldPosition) <= PlayerReach;
        }

        /// <summary>
        /// Treat's presence: the bot treats the patient (its current first aid is them), drags or holds them, or has them on
        /// its first-aid list and goes for something for them (its rescue of them has a step under way) or is treating itself
        /// or another life right now (so a caregiver busy with a dying stranger doesn't lose its lease in 3 s). When this
        /// patient's own life is at stake, only another life in their room counts (it is there for both); one elsewhere
        /// or itself doesn't hold the task, so the lease parks, the safety net opens and the order goes on. A patient its
        /// own first-aid check refuses (not on its list) is no presence: the lease parks and expires and goes to the next.
        /// </summary>
        internal static bool TreatPresent(Character bot, Character p)
        {
            if (bot == null || p == null || bot.Removed || bot.IsDead || p.Removed || bot.AIController is not HumanAIController ai) { return false; }
            var target = MedicDuty.RescueTarget(ai);
            if (target == p || bot.SelectedCharacter == p || Surgery.Dragging(bot, p)) { return true; }
            // Not even on its list (its own first-aid check refuses them): not present, the lease parks and goes to someone else.
            var all = RescueAllOf(ai);
            if (all == null || !all.Targets.Contains(p)) { return false; }
            if (all.Objectives.TryGetValue(p, out var rescue) && rescue != null && !rescue.Abandon && !rescue.IsCompleted && rescue.SubObjectives.Any()) { return true; }
            // Treating itself or another life right now, the patient next on its list (not an ordinary patient it picked instead).
            if (target == null) { return false; }
            if (!LifeAtStake(p)) { return target == bot || LifeAtStake(target); }
            return target != bot && LifeAtStake(target) && target.CurrentHull != null && target.CurrentHull == p.CurrentHull;
        }

        /// <summary>
        /// Granted (at the bot's Apply): the patient comes off its rescue loop's ignore list and onto its reports, the rescue
        /// gate's pause for the pair ends, and for a life the bot sorts again at once (never SortObjectives here).
        /// </summary>
        private static void TreatGranted(BoardLease lease)
        {
            var bot = lease?.Bot;
            var p = PatientOf(lease);
            if (bot?.AIController is not HumanAIController ai || p == null) { return; }
            if (RescueAllOf(ai) is AIObjectiveRescueAll all)
            {
                TaskSpawner.IgnoreList(all)?.Remove(p);
                all.ReportedTargets.Add(p);
            }
            RescueGate.ClearWait(bot, p);
            if (lease.Class == WorkClass.Life) { ai.SortTimer = 0f; }
        }

        /// <summary>
        /// The first-aid target check's board rule (Treat on): a managed bot may take this patient when it holds their Treat
        /// lease, nobody holds it (and no player treating a patient who isn't urgent holds them, <see cref="PlayerHolds"/>), it
        /// is itself, it is under a player's first-aid order, or the patient's life is at stake and the holder is parked
        /// (safety net) or the bot is near them (proximity net: an assist; their room, or within twice the handoff range so a
        /// patient on a doorway counts), or the bot has hold of them for this life (CPR, the drag to air) while the holder
        /// isn't there yet, or holds their Carry lease. Off: always.
        /// </summary>
        internal static bool TreatAllows(Character bot, Character p)
        {
            if (!WorkBoard.IsOn(WorkKind.Treat) || bot == null || p == null || bot == p || !Config.IsManagedBot(bot)) { return true; }
            if (bot.AIController is not HumanAIController ai || ai.ObjectiveManager.HasOrder<AIObjectiveRescueAll>()) { return true; }
            var lease = Leases.Holder(TreatKey(p));
            if (lease?.Bot == bot && bot != null) { return true; }
            // A player treating a patient who isn't urgent holds the task (AssignCaregivers sends nobody): no bot takes them over.
            if (PlayerHolds(p, out _)) { return false; }
            if (lease?.Bot == null || lease.Bot.Removed || lease.Bot.IsDead) { return true; }
            if (Leases.Holder(new WorkKey(WorkKind.Carry, p.ID))?.Bot == bot) { return true; }
            if (LifeAtStake(p))
            {
                if (lease.State == LeaseState.Parked || Near(bot, p)) { return true; }
                // Crossing a doorway while dragging them to air, or at CPR from the next room: not dropped while the holder is away.
                if (bot.SelectedCharacter == p && MedicDuty.RescueTarget(ai) == p && !Near(lease.Bot, p)) { return true; }
            }
            // Lets go of a patient it held for first aid (vanilla makes the holder wait while someone else has hold of them); never
            // one it carries for a stretcher or a bed (Teamwork, Surgery).
            if (bot.SelectedCharacter == p && MedicDuty.RescueTarget(ai) == p && !Surgery.Dragging(bot, p)) { bot.DeselectCharacter(); }
            return false;
        }

        /// <summary>The proximity net's "near": the patient's room, or within twice the handoff range (a patient on a doorway).</summary>
        private static bool Near(Character bot, Character p) =>
            bot != null && ((bot.CurrentHull != null && bot.CurrentHull == p.CurrentHull) || Vector2.Distance(bot.WorldPosition, p.WorldPosition) <= HandoffRange * 2f);

        /// <summary>The bot holds this patient's Treat lease (Treat on): the first-aid check lets it through its "leave it to the medic" rule.</summary>
        internal static bool LeasedTo(Character bot, Character p) =>
            bot != null && p != null && WorkBoard.IsOn(WorkKind.Treat) && Leases.Holder(TreatKey(p))?.Bot == bot;

        /// <summary>For the smoke check: who was asked before the holder of this patient's task this second and why each didn't get it.</summary>
        internal static IReadOnlyDictionary<int, string> PassedOver(Character p) => p != null && passedOver.TryGetValue(p.ID, out var d) ? d : null;

        /// <summary>For the smoke check: the caregiver order for this patient on the rows of now (empty without a published task).</summary>
        internal static List<(int Id, CareStep Step)> LiveOrder(Character p, Dictionary<int, Character> byId)
        {
            if (!CareOffer(p, out var offer)) { return new List<(int, CareStep)>(); }
            var rows = CareRows(p, offer, byId);
            return CareOrder(new CarePatient(p.ID, offer.Class == WorkClass.Life, IsVipPatient(p) || IsUrgent(p), Outsider(p)), rows, CaregiversBySkill);
        }

        /// <summary>The Treat task's offer published this second (false: none).</summary>
        internal static bool CareOffer(Character p, out WorkOffer offer)
        {
            offer = default;
            if (p == null || !careOffers.TryGetValue(p.ID, out var v)) { return false; }
            offer = v.Offer;
            return true;
        }

        /// <summary>
        /// The minds' ask-cover (Minds strength above 0, the Cover kind on): a caregiver going to a patient in a room with a
        /// hostile it knows of asks for someone to come along, every second while it holds the patient there (one nobody
        /// armed could take is tried again the next second; a standing one follows its patient of now), and says so at most
        /// once a minute per room. The request itself is the minds' (Minds.KeepCover and Minds.AskCover through Voice, on
        /// the Treat task: one publisher); with nobody free the line says it goes alone.
        /// </summary>
        private static void AskCover(Character bot, Character p, in WorkOffer treat, double now)
        {
            if (Minds.Strength <= 0f || !WorkBoard.IsOn(WorkKind.Cover) || p.CurrentHull is not Hull hull) { return; }
            if (!WorldState.Intruders.Any(x => (x.CurrentHull ?? x.AnimController?.CurrentHull) == hull && Awareness.Knows(bot, Awareness.Kind.Intruder, x))) { return; }
            Minds.KeepCover(bot, treat, now);
            if (coverSaid.TryGetValue((bot.ID, hull.ID), out double said) && now - said < 60.0) { return; }
            if (coverSaid.Count > 64) { coverSaid.Clear(); }
            coverSaid[(bot.ID, hull.ID)] = now;
            Minds.Voice(bot, new MindVerdict(MindAct.AskCover, DeclineReason.Danger, "mind.askcover"), treat);
        }
    }
}
