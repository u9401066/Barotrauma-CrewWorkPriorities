using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who may give blood and who draws it (FINAL §2.5.2–2.5.3). A donor: blood type known (bots only act on what the
    /// crew knows), no blood loss at all, the draw Neurotrauma would really make no more than 31 (<see cref="EstimatedDraw"/>:
    /// 30, less with a resistance to blood loss somewhere), 90 % vitality or more and a blood pressure of 90 or more (both
    /// as for anyone who gives: recently hurt or weak, not now), none of &lt;BloodBank unfit&gt; (sepsis, acidosis,
    /// alkalosis: the pack would be tainted; the heart, bleeding, surgery, a stasis bag, a mission patient or trial
    /// subject), not bleeding, nothing a medic would treat, not drawn within &lt;BloodBank cooldown&gt;, in a dry room.
    /// Crew donors are CWP's own bots aboard and free (never a player); a passenger only in an emergency, once a round.
    /// The one who draws: a medic bot with medical 30 or more right now (the same value Neurotrauma's check reads; below it
    /// the draw can be 40), not hurt, who can get an empty pack; for the stock also not busy with anything as important.
    /// The vitality, pressure and skill limits are rules, not settings.
    /// </summary>
    internal static partial class BloodBank
    {
        /// <summary>Medical skill the one who draws must have right now (Neurotrauma draws 30 for sure from here, else maybe 40).</summary>
        internal const float DrawerSkill = 30f;
        /// <summary>The most a draw may take from a donor (Neurotrauma's model: 32 is fine, from 38 it ends in cardiac arrest).</summary>
        private const float MaxDraw = 31f;
        /// <summary>What Neurotrauma draws when the check succeeds.</summary>
        private const float DrawAmount = 30f;
        /// <summary>Anyone gives only this healthy (vitality %).</summary>
        private const float DonorVitality = 90f;
        /// <summary>Anyone gives only with at least this blood pressure (Neurotrauma's normal is 100; a draw takes it to about 70).</summary>
        private const float DonorPressure = 90f;
        private static readonly Identifier MedicalSkill = "medical".ToIdentifier();

        /// <summary>
        /// What Neurotrauma's draw really leaves on them. Its HF.SetAffliction multiplies the 30 by max vitality / 100 /
        /// (1 − the torso's resistance to blood loss), but vanilla's AddLimbAffliction then takes the strength times
        /// 100 / max vitality × (1 − the resistance where it lands: blood loss is on no limb, so every resistance to it
        /// counts): max vitality cancels out (a campaign's crew vitality, a job's or a talent's doesn't change the draw),
        /// and it is 30 × (1 − resistance anywhere) / (1 − resistance on the torso), 30 without any. Infinite: nothing
        /// can be drawn (a full resistance).
        /// </summary>
        internal static float EstimatedDraw(Character c)
        {
            var health = c?.CharacterHealth;
            if (health == null || !AfflictionPrefab.Prefabs.TryGet(BloodLossId, out var prefab)) { return float.PositiveInfinity; }
            float torso = health.GetResistance(prefab, LimbType.Torso);
            float anywhere = health.GetResistance(prefab, LimbType.None);
            if (torso >= 1f || anywhere >= 1f) { return float.PositiveInfinity; }
            return DrawAmount * (1f - anywhere) / (1f - torso);
        }

        /// <summary>Said when the type is all that is missing (checked last): a test first, then the draw.</summary>
        internal const string Untyped = "血型還沒驗";

        /// <summary>
        /// Why their body can't give now (null: it can): the conditions every donor has to meet, players' included. The
        /// type last, so <see cref="Untyped"/> means everything else is fine.
        /// </summary>
        internal static string WhyNotBody(Character d)
        {
            if (d?.CharacterHealth == null || d.Removed || d.IsDead || !d.IsHuman) { return "不在了"; }
            if (d.IsIncapacitated) { return "昏迷"; }
            if (d.CurrentHull == null || d.AnimController?.InWater == true) { return "在水裡"; }
            float loss = Level(d, BloodLossId);
            if (loss > 0.01f) { return $"失血 {loss:0.#}（要完全恢復）"; }
            float draw = EstimatedDraw(d);
            if (draw > MaxDraw) { return float.IsInfinity(draw) ? "抽不出血（失血抗性）" : $"會被抽 {draw:0}（失血抗性不平均，超過 {MaxDraw:0} 不安全）"; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(d);
            if (vitality < DonorVitality) { return $"生命 {vitality:0}%（要 {DonorVitality:0}% 以上）"; }
            // Neurotrauma keeps it on everyone (100 when well); a fresh character may not have it yet.
            if (Find(d, PressureId) is Affliction pressure && pressure.Strength < DonorPressure) { return $"血壓 {pressure.Strength:0}（要 {DonorPressure:0} 以上）"; }
            foreach (var id in Settings.Unfit)
            {
                if (Level(d, id) > 0f) { return $"有{(AfflictionPrefab.Prefabs.TryGet(id, out var a) ? a.Name.Value : id.Value)}"; }
            }
            if (d.Bleeding > 0f) { return "在流血"; }
            if (MedicalKnowledge.OnHold(d) != null) { return "在停滯袋裡"; }
            if (MedicalKnowledge.NeedsCare(d)) { return "需要治療"; }
            if (SinceDrawn(d) is double since && since < Settings.Cooldown) { return $"{since:0} 秒前才捐過"; }
            return BloodTypes.Known(d) == null ? Untyped : null;
        }

        /// <summary>Why this crewmate can't give now (null: can): one of CWP's own bots, aboard and free, and its body.</summary>
        internal static string WhyNotCrew(Character d)
        {
            if (d == null) { return "不在了"; }
            if (!d.IsBot) { return "是玩家（只能問，不能抽）"; }
            if (!Config.IsManagedBot(d) || !WorldState.IsAvailable(d) || !HomeScope.IsHome(d.Submarine)) { return "不在船上或不能動"; }
            return WhyNotBody(d);
        }

        /// <summary>
        /// Why this escort passenger can't give now (null: can): a passenger aboard (not a mission patient or trial subject:
        /// &lt;BloodBank unfit&gt;), not given this round, and its body.
        /// </summary>
        internal static string WhyNotPassenger(Character d)
        {
            if (!Passengers.IsPassenger(d) || Submarine.MainSub == null || !HomeScope.IsAtHome(d)) { return "不是船上的乘客"; }
            if (passengerDrawn.Contains(d)) { return "本回合捐過了"; }
            return WhyNotBody(d);
        }

        /// <summary>
        /// What is wrong with their body itself, of the reason <see cref="WhyNotCrew"/> or <see cref="WhyNotPassenger"/>
        /// gave (null: the reason is something else: where they are, who they are, the type not tested yet). Only that is
        /// said to the crew ("X現在不適合捐血").
        /// </summary>
        internal static string BodyReason(Character d, string why) =>
            why != null && why != Untyped && why != "不在了" && WhyNotBody(d) == why ? why : null;

        /// <summary>The strongest of this affliction on them (any limb), null when there is none.</summary>
        private static Affliction Find(Character c, Identifier id) =>
            c?.CharacterHealth?.GetAllAfflictions().Where(a => a.Identifier == id).OrderByDescending(a => a.Strength).FirstOrDefault();

        /// <summary>
        /// Who can draw: a medic bot with medical 30 or more right now, aboard (it fetches an empty pack by name, and vanilla
        /// looks only on its side of the dock: our station's packs are the station's) and not hurt itself (null: none).
        /// </summary>
        internal static string WhyNotDrawer(Character m)
        {
            if (m == null || !m.IsBot || !m.IsMedic) { return "不是醫官"; }
            if (!Config.IsManagedBot(m) || !WorldState.IsAvailable(m) || !Loadout.OnOwnSub(m)) { return "不在船上或不能動"; }
            if (!WorldState.HasHands(m, both: true)) { return "手不能用"; }
            float skill = m.GetSkillLevel(MedicalSkill);
            if (skill < DrawerSkill) { return $"醫療 {skill:0}（要 {DrawerSkill:0}，不到會抽 40）"; }
            if (Casualty.IsWounded(m) || MedicalKnowledge.NeedsCare(m)) { return "自己受傷"; }
            return null;
        }

        /// <summary>
        /// The medic to draw: able (<see cref="WhyNotDrawer"/>), able to get an empty pack for a draw (carried, or aboard
        /// where it may take one: else it told the donor and walked off for nothing every 90 s), and not busy with anything
        /// at least as important (in an emergency first aid doesn't count: the medic's own rescue of that patient waits for
        /// the blood, see <see cref="HoldsFirstAid"/>); in an emergency one not busy with first aid first, then the nearest
        /// to the donor. Why none, in <paramref name="why"/>.
        /// </summary>
        private static Character PickDrawer(Character donor, float priority, out string why, bool emergency = false, bool pack = true)
        {
            why = null;
            Character best = null;
            (bool Rescuing, float Distance) bestKey = (true, float.MaxValue);
            foreach (var m in Character.CharacterList)
            {
                if (m == donor || !m.IsMedic || !m.IsBot) { continue; }
                if (WhyNotDrawer(m) is string not)
                {
                    why ??= $"{m.Name} {not}";
                    continue;
                }
                if (m.AIController is not HumanAIController ai) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                bool rescuing = current is AIObjectiveRescueAll;
                // 2.22.6 (§3.5): on the board this only asks whether some medic could draw; who is free is the board's to say.
                if (!OnBoard)
                {
                    // 2.21: through the roster (what WhyNotDrawer asked of the common part passed; a tether may still say no).
                    var need = FreeNeed.Legacy(float.NaN, FreeClaims.None, FreeFlags.MainSub | FreeFlags.BothHands | FreeFlags.AllowOrdered, donor?.CurrentHull, WorkClass.Support);
                    if (!RosterSweep.Free(m, need, "BloodBank.PickDrawer", true))
                    {
                        why ??= $"{m.Name} {Roster.WhyNot(m, need) ?? "走不開"}";
                        continue;
                    }
                    if (current != null && current is not AIObjectiveIdle && current.Priority >= priority && !(emergency && rescuing))
                    {
                        why ??= $"{m.Name} 在忙（{Executor.Trips.Describe(current)}）";
                        continue;
                    }
                }
                if (pack && !RescueGate.Reachable(EmptyPack, m))
                {
                    why ??= $"{m.Name} 拿不到空血袋（船上沒有，或都鎖著、在別人身上）";
                    continue;
                }
                var key = (Rescuing: emergency && rescuing, Distance: donor != null ? Vector2.DistanceSquared(m.WorldPosition, donor.WorldPosition) : 0f);
                if (best == null || (!key.Rescuing && bestKey.Rescuing) || (key.Rescuing == bestKey.Rescuing && key.Distance < bestKey.Distance))
                {
                    best = m;
                    bestKey = key;
                }
            }
            if (best == null) { why ??= "船上沒有醫官"; }
            return best;
        }

        /// <summary>
        /// The medic can go to them now: not in the flames' reach, and their room isn't unsafe for this medic. Vanilla's
        /// go-to gives up on an unsafe room within 3 s for a bot without orders (fire, water, air, enemies): the test or the
        /// draw failed for nothing, a test wasn't tried again for 5 minutes, a draw for 90 s, and the nearest donor (the
        /// fire team in that room) was picked again (2.18.0 review). Another donor is tried meanwhile.
        /// </summary>
        internal static bool Approachable(Character medic, Character target) =>
            target?.CurrentHull != null && !FireSafety.Exposed(target) && !(medic?.AIController is HumanAIController ai && ai.UnsafeHulls.Contains(target.CurrentHull)) &&
            !(unreachable.TryGetValue(target, out double until) && Timing.TotalTime < until);

        /// <summary>Said when a donor or someone to test is where the medic can't go now (<see cref="Approachable"/>).</summary>
        private static string Unsafe(Character target) => $"{target.Name} 那裡現在過不去（房間或路上不安全）";

        /// <summary>How many of the crew are still getting their blood back (drawn within the cooldown, blood loss above 0).</summary>
        private static int Recovering(double now) =>
            drawn.Count(p => !p.Key.Removed && !p.Key.IsDead && Patients.IsCrew(p.Key) && now - p.Value.At < Settings.Cooldown && Level(p.Key, BloodLossId) > 0f);

        /// <summary>Another crewmate may give: fewer than max(1, ⌊N/3⌋) of the crew are still recovering from giving.</summary>
        private static bool CrewMayGive(int crew, double now) => Recovering(now) < Math.Max(1, crew / 3);

        /// <summary>
        /// The crewmates who could give for the bank, best first (FINAL §2.5.1, greedy: one pack at a time, worked out
        /// again after each): how many of the crew short of compatible blood could take theirs, N more for O- while O- is
        /// below its reserve, 1 more while the total is below T; ties: the more universal blood, the less important work
        /// now, the nearer to a medic. Only those whose blood closes some gap.
        /// </summary>
        private static List<(Character Donor, string Type, int Score)> Candidates(IEnumerable<Character> donors, Plan plan, Stock stock)
        {
            var shortOf = Short(plan, stock);
            bool oneg = stock.Of("o_negative") < plan.R;
            bool total = stock.Total < plan.T;
            var medic = Character.CharacterList.FirstOrDefault(c => c.IsMedic && c.IsBot && WorldState.IsAvailable(c));
            return donors
                .Select(d => (Donor: d, Type: BloodTypes.Known(d)))
                .Where(p => p.Type != null)
                .Select(p => (p.Donor, p.Type, Score: shortOf.Count(s => BloodTypes.FitFor(BloodTypes.PackFor(p.Type), s.Type) > 0f) +
                    (oneg && p.Type == "o_negative" ? plan.N : 0) + (total ? 1 : 0)))
                .Where(p => p.Score > 0)
                .OrderByDescending(p => p.Score)
                .ThenByDescending(p => BloodTypes.Universality(p.Type))
                .ThenBy(p => (p.Donor.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective?.Priority ?? 0f)
                .ThenBy(p => medic == null ? 0f : Vector2.DistanceSquared(p.Donor.WorldPosition, medic.WorldPosition))
                .ToList();
        }
    }
}
