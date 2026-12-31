// What the test harness reads and sets in Medical's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class MedBrief
    {
        /// <summary>Dev harness: reports and diagnoses so far, whether this patient was diagnosed, and the last report's state.</summary>
        internal static (int Reports, int Diagnoses, string LastKey) TestCounts => (reports, diagnoses, lastKey);

        internal static bool TestDiagnosed(Character patient) => diagnosed.ContainsKey(patient);
    }

    internal static partial class Casualty
    {
        /// <summary>Taken off duty (pure): badly hurt, bleeding hard, passing out soon, or unfit by Neurotrauma's signs.</summary>
        internal static bool Unfit(float vitality, float bleeding, bool fading, Triage.Vitals signs) => Unfit(vitality, bleeding, fading, signs, WoundedVitality);

        public static string Summary() =>
            (states.Count == 0 ? "傷兵後送：沒有" : $"傷兵後送：{string.Join("、", states.Keys.Select(c => $"{c.Name}（生命 {AIObjectiveRescueAll.GetVitalityFactor(c):0}%）"))}") +
            (lightDuty.Count > 0 ? $"｜沒藥可治、先做輕的工作：{string.Join("、", lightDuty.Select(c => c.Name))}" : "");
    }

    internal static partial class SelfCare
    {
        /// <summary>
        /// Its own wounds wait for its damage-control duty or the fire team: that job's objective ranks above the cap
        /// (<paramref name="duty"/>: its priority, 0 without one; a duty the bot doesn't act on is no reason to wait), not
        /// urgent, not a casualty, vitality at least <see cref="DutyVitality"/> and its selfcare threshold, no heavy bleeding.
        /// Checked by cwp:selftest.
        /// </summary>
        internal static bool DutyFirst(bool urgent, bool wounded, float vitality, float selfCare, float bleeding, float duty, float ceiling) =>
            DutyFirst(urgent, wounded, vitality, selfCare, bleeding, duty, ceiling, DutyVitality);

        /// <summary>For the test harness: its fire-team job or dispatch duty ranks above where its own care would be capped.</summary>
        internal static bool DutyAhead(AIObjectiveManager manager, Character c)
        {
            bool fire = DamageControl.Active && FireFighting.Burning && FireFighting.IsAssigned(c);
            float below = fire ? FireFighting.Priority - 0.1f : Dispatch.DutyPriority - 0.1f;
            return (fire || Dispatch.HasDuty(c)) && JobRank(manager, c, fire) > below;
        }

        /// <summary>Waiting right now for that reason ("suit", "fire", "duty"), for the test harness.</summary>
        internal static string Waiting(Character c) => c != null && waiting.TryGetValue(c, out string why) ? why : null;
    }

    internal static partial class BloodTypes
    {
        /// <summary>Neurotrauma's blood type afflictions ("a_negative"…).</summary>
        internal static bool IsBloodType(string id) => Parse(id) != null;

        /// <summary>The test harness: what the blood really is (known or not), to make it known for a scenario.</summary>
        internal static string ActualType(Character c) => Actual(c);

        /// <summary>
        /// The test harness: forget what this round learned about this person (the campaign record is never touched), and
        /// say what it was, to put back with <see cref="RestoreRound"/>.
        /// </summary>
        internal static (string Type, bool Stale) ForgetRound(Character c)
        {
            var was = (thisRound.TryGetValue(c, out var type) ? type : null, stale.Contains(c));
            thisRound.Remove(c);
            stale.Remove(c);
            return was;
        }

        /// <summary>The test harness: what this round knew about this person before a test, back as it was.</summary>
        internal static void RestoreRound(Character c, (string Type, bool Stale) was)
        {
            if (was.Type != null) { thisRound[c] = was.Type; } else { thisRound.Remove(c); }
            if (was.Stale) { stale.Add(c); } else { stale.Remove(c); }
        }
    }

    internal static partial class MedicalKnowledge
    {
        /// <summary>The bed rows' afflictions and their with/forbids ids (for the self-test's "ids exist" check).</summary>
        private static IEnumerable<Identifier> BedIds() =>
            bedRows.SelectMany(r => new[] { r.Affliction }.Concat(r.With.Select(w => w.Id)).Concat(r.Forbids.Select(f => f.Id)));

        /// <summary>medical.xml's &lt;Treat reusable&gt; for this item, or null when it says nothing (the XML decides).</summary>
        internal static bool? ReusableOverride(Identifier item)
        {
            Build();
            return reusableRows.TryGetValue(item, out bool row) ? row : null;
        }

        /// <summary>Where <see cref="IsReusable"/> comes from, for the smoke check and cwp_medical: "medical.xml", "自己回滿", "用電池" or null (used up).</summary>
        internal static string ReusableWhy(Identifier item)
        {
            Build();
            if (reusableRows.TryGetValue(item, out bool row)) { return row ? "medical.xml" : null; }
            if (IsDevice(item)) { return "自己回滿"; }
            return IsReusable(item) ? "用電池" : null;
        }

        /// <summary>For the test harness: the patient the next item score is for.</summary>
        internal static CharacterHealth AskedHealth => asked.At == GameClock.Now ? asked.Health : null;

        /// <summary>
        /// Every affliction an entry or a maker looks for (requires, forbids, given, ifany, orwith, eased, &lt;Hold&gt;): what
        /// the test harness shows.
        /// </summary>
        internal static HashSet<Identifier> ConditionAfflictions()
        {
            Build();
            var ids = new HashSet<Identifier>(holds.Select(h => h.Affliction).Concat(BedIds()));
            foreach (var r in conditions.Values.SelectMany(c => c.Remedies).Concat(producers.Values.SelectMany(p => p)))
            {
                ids.UnionWith(Split(r.Requires));
                ids.UnionWith(ForbidIds(r.Forbids));
                ids.UnionWith(Split(r.Given));
                ids.UnionWith(Split(r.IfAny));
                ids.UnionWith(Split(r.OrWith));
                ids.UnionWith(Split(r.Eased));
            }
            return ids;
        }

        /// <summary>medrules checks both orders of the same two wounds, before stock or other filters can hide the decision.</summary>
        internal static bool TestPermits(Identifier item, CharacterHealth health, Limb limb, Character user, params Affliction[] wounds) =>
            Blocked(item, health, wounds.ToList(), limb, user) == null;

        /// <summary>Ask again for this patient (the test harness changes afflictions, skills and items within the frame).</summary>
        private static void ForgetSteps(Character c)
        {
            var health = c?.CharacterHealth;
            if (health == null) { return; }
            foreach (var key in stepCache.Keys.Where(k => k.Item1 == health).ToList()) { stepCache.Remove(key); }
            signed.Remove(health);
            SupplySource.Forget();
        }

        /// <summary>Ask again next time (the test harness changes afflictions, skills and items within the second).</summary>
        internal static void Forget(Character c)
        {
            if (c == null) { return; }
            cared.Remove(c);
            ForgetSteps(c);
        }
    }

    internal static partial class Rounds
    {
        /// <summary>The test harness: whether a round is under way, by whom, to whom now, how many are left, the counts so far, and how the last one ended.</summary>
        internal static (Character Medic, Character Target, int Left, int Rounds, int Visits, int Found, string Busy, string LastClosing) TestState =>
            (round?.Medic, round?.Target, round?.Due.Count ?? 0, rounds, visits, found, busy, lastClosing);

        /// <summary>The test harness: the next round may start at once (the interval counts as over, nobody counts as visited).</summary>
        internal static void TestRestart()
        {
            Settings.Enabled = true;
            round = null;
            visited.Clear();
            retry.Clear();
            misses.Clear();
            lastStart = double.NegativeInfinity;
            nextStep = 0.0;
        }
    }

    internal static partial class BloodBank
    {
        /// <summary>The test harness: count this person as having just given blood (true), or as not having given (false).</summary>
        internal static void SetDrawn(Character c, bool now)
        {
            if (c == null) { return; }
            if (now) { drawn[c] = new Donation { At = GameClock.Now, Before = 0f, After = Level(c, BloodLossId) }; }
            else
            {
                drawn.Remove(c);
                passengerDrawn.Remove(c);
            }
            MedicalKnowledge.Forget(c);
            Triage.Forget(c);
        }

        /// <summary>The test harness: decide on the next tick, as if the last draw had started long ago (the other rules stay).</summary>
        internal static void DecideNow()
        {
            // 2.22.10 (§3.4): the update is a Cadence timer now, whose 0 means "first run, wait the offset": due now instead.
            nextUpdate = GameClock.Now;
            nextStart = 0;
            lastWhy = disabled = null;
        }

        /// <summary>The test harness: what the bank is doing ("" when nothing).</summary>
        internal static string Doing => job == null ? "" : $"{job.Medic.Name} {job.What}";
    }

    internal static partial class Surgery
    {
        /// <summary>The test harness: the medic began treating this patient in place at <paramref name="at"/> (NaN: not yet).</summary>
        internal static void SetTreatingFirst(Character p, double at)
        {
            if (p == null) { return; }
            if (double.IsNaN(at)) { treatingFirst.Remove(p); airwayFirst.Remove(p); }
            else { treatingFirst[p] = at; airwayFirst[p] = at; }
            decisions.Clear();
        }

        /// <summary>The test harness: count them as examined now.</summary>
        internal static void SetExamined(Character p) { if (p != null) { examined[p] = GameClock.Now; } }

        /// <summary>The test harness: whether this rescue counts as first aid's (the hooks that steer it apply).</summary>
        internal static bool Steers(AIObjectiveRescue rescue) => Ours(rescue);

        /// <summary>The test harness: forget refusals now.</summary>
        internal static void OperateNow()
        {
            opCooldowns.Clear();
            opNotes.Clear();
            nextOperate = 0;
        }

        /// <summary>Why this patient isn't operated on now (null: they may be), and whether it would be in place (no plan known).</summary>
        internal static string PatientGate(Character p, out bool inPlace) => PatientGate(p, null, out inPlace);

        /// <summary>The test harness: the stations aboard now.</summary>
        internal static IReadOnlyList<Station> RefreshNow()
        {
            RefreshStations();
            return stations;
        }

        /// <summary>The test harness: what this item's effects make it.</summary>
        internal static (bool Station, float Range, bool Ventilates, bool SameHullOnly, bool Conditional, bool TakesOthers, bool LieOn) Recognise(Item item) =>
            KindOf(item) is Kind k ? (true, k.Range, k.Ventilates, k.SameHullOnly, k.Conditional, k.TakesOthers, k.LieOn) : (false, 0f, false, false, false, false, false);

        /// <summary>The test harness: forget cooldowns and cached decisions now.</summary>
        internal static void DecideNow()
        {
            cooldowns.Clear();
            recalls.Clear();
            decisions.Clear();
            needs.Clear();
            routes.Clear();
            ForgetInPlace(null);
            notes.Clear();
            printed.Clear();
            nextTick = nextGuard = nextStations = 0;
        }

        /// <summary>The test harness: the last reason logged for not moving this patient (null: none).</summary>
        internal static string LastNote(Character p) => p != null && notes.TryGetValue(p, out var why) ? why : null;

        /// <summary>The test harness: patients let go by the guard so far this round.</summary>
        internal static int DropCount => dropped;

        /// <summary>The test harness: this patient's rescue was kept alive for the bed (said once per job).</summary>
        internal static bool WasHeld(Character p) => p != null && heldSaid.Contains(p);
    }

    internal static partial class Triage
    {
        /// <summary>Forget this patient's latched signs (Triage.Forget: the test harness sets afflictions within the frame).</summary>
        private static void ForgetLapse(Character c) => counted.Remove(c);

        /// <summary>Forecast again on the next ask (the test harness changes afflictions within the second).</summary>
        internal static void Forget(Character c)
        {
            outlooks.Remove(c);
            vitals.Remove(c);
            ForgetLapse(c);
        }
    }

    internal static partial class Watch
    {
        /// <summary>Watch it first, spend nothing (<see cref="Why"/> says so). Checked by cwp:selftest.</summary>
        internal static bool WatchFirst(float strength, float below, float rate, float minRise, double secondsLeft, double within, bool urgent) =>
            Why(strength, below, rate, minRise, secondsLeft, within, urgent) == Reason.Watch;
    }
}
