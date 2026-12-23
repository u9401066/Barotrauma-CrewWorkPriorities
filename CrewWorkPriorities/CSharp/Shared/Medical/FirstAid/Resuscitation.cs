using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 搶救 (2.20.7, &lt;Resuscitation&gt;): someone in cardiac or respiratory arrest gets CPR and the life-savers at once,
    /// and when that doesn't happen the crew says why. Play 12-08: a rescued survivor was brought aboard in cardiac and
    /// respiratory arrest. Vanilla only does CPR while its own oxygen is below zero, and the bed's ventilation held it at
    /// 100, so nobody did CPR for 58 s; vanilla also gives whatever usable item the rescuer carries before it fetches
    /// anything, so the medic gave bandages and blood while the only adrenaline stayed in its cabinet; the manual
    /// defibrillator on her belt wasn't known to treat an arrest at all; and nothing in the log or on the radio said so.
    /// Here (in FirstAidRules' module): CPR the vanilla way whatever vanilla's oxygen says (Resuscitation.Cpr.cs), the
    /// life-savers first and fetched when not carried (Resuscitation.LifeFirst.cs), a watch that says why a patient down
    /// or in arrest gets neither (Resuscitation.Watch.cs), the care given to each patient for the death report, and, while
    /// a rescue mission is on, what to take along and the medic's stock (Resuscitation.Mission.cs).
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>&lt;Resuscitation&gt;: CPR, life-savers first, the watch, the mission brief, the medic kept from the guns.</summary>
        internal static class Settings
        {
            /// <summary>CPR for a cardiac arrest (a respiratory one without ventilation) whatever vanilla's oxygen says; false: vanilla's own rule.</summary>
            public static bool Cpr = true;
            /// <summary>In arrest, only what saves the life is given (and fetched), the steps for other wounds wait; false: vanilla's order.</summary>
            public static bool LifeFirst = true;
            /// <summary>Seconds without CPR, a life-saver given or one being fetched before the crew says why (0: no watch).</summary>
            public static float Watch = 10f;
            /// <summary>A rescue mission is announced with what to take along and the medic's stock.</summary>
            public static bool Mission = true;
            /// <summary>A medic saving an urgent patient isn't sent to a gun (unless under attack with nobody else to man one).</summary>
            public static bool HoldGuns = true;
            /// <summary>2.21.0 g2: a lone rescuer stays at CPR while a crewmate brings the life-saver (and a delivered one beats CPR's score); false: 2.20.7 (the rescuer walks for it).</summary>
            public static bool Runner = true;
            /// <summary>Seconds of its own walk to the life-saver and back under which the rescuer goes itself when nobody can run.</summary>
            public static float FetchWithin = 15f;
            /// <summary>Seconds the rescuer waits at CPR for an answer to its call before it goes itself.</summary>
            public static float CallWait = 20f;

            public static void Load(SectionReader r)
            {
                Cpr = r.Bool("cpr", true);
                LifeFirst = r.Bool("lifefirst", true);
                Watch = r.Float("watch", 10f, 0f, 120f);
                Mission = r.Bool("mission", true);
                HoldGuns = r.Bool("holdguns", true);
                Runner = r.Bool("runner", true);
                FetchWithin = r.Float("fetchwithin", 15f, 0f, 60f);
                CallWait = r.Float("callwait", 20f, 0f, 60f);
            }
        }

        /// <summary>FirstAidRules' module reads it (one module for first aid, its patches and this watch).</summary>
        internal static readonly SettingsSection Section = new SettingsSection("Resuscitation", Settings.Load);

        private static readonly Identifier CardiacArrestId = "cardiacarrest".ToIdentifier(), RespiratoryArrestId = "respiratoryarrest".ToIdentifier(),
            AutoCprId = "cpr_buff_auto".ToIdentifier(), VentilationId = "artificialventilation".ToIdentifier();
        /// <summary>The literal of the cardiac-arrest test (2.22.6 K2: with the adapters' "arrest" aliases, <see cref="CardiacIds"/>).</summary>
        private static readonly Identifier[] CardiacLiteral = { "cardiacarrest".ToIdentifier() };
        /// <summary>"arrest" aliases CWP's own rules take otherwise: the respiratory arrest (its own test) and fibrillation (a life-saver's case, not CPR's).</summary>
        private static readonly Identifier[] ArrestHandledElsewhere = { "respiratoryarrest".ToIdentifier(), "fibrillation".ToIdentifier() };
        /// <summary>
        /// 2.22.6 K2 (SPEC-2.22.6 §3.13): the afflictions that are a cardiac arrest: cardiacarrest, and any other affliction an
        /// adapter declared as "arrest" (a stopped heart is the reading that never withholds CPR). Neurotrauma's declarations add
        /// nothing here (cardiacarrest itself, and the two above), so the test is the literal's today. Built once per round.
        /// </summary>
        private static Identifier[] CardiacIds => MedicalKnowledge.ConceptSet("resuscitation.cardiac", "arrest", CardiacLiteral, ArrestHandledElsewhere);
        /// <summary>An arrest from this strength on (Neurotrauma's own signs: <see cref="Triage.Signs"/>).</summary>
        private const float ArrestFrom = 0.5f;
        private const double Step = 1.0;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int cprStarted => ref Mine.cprStarted;
        private static ref int watchSaid => ref Mine.watchSaid;

        internal static void Reset()
        {
            nextUpdate = 0.0;
            cprStarted = watchSaid = 0;
            MedicalKnowledge.ResetConcepts();
            ResetCare();
            ResetWatch();
            ResetMission();
            ResetRunner();
            lifeCuts.Clear();
            Patients.ResetBoard();
            MedicDuty.Reset();
        }

        /// <summary>From the per-bot tick: once a second the care log, the watch and the mission brief.</summary>
        internal static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextUpdate, now, Step)) { return; }
            SampleCare(now);
            if (Settings.Watch > 0f) { WatchPatients(now); }
            if (Settings.Mission) { MissionBrief(now); }
            // 2.21.0: the medical kinds on the work board (Patients.Board) and the CPR runner's requests (Resuscitation.Runner).
            Patients.PublishCare(now);
            RunnerTick(now);
        }

        /// <summary>In cardiac arrest (Neurotrauma), not paused in a stasis bag (which adds an arrest every update).</summary>
        internal static bool CardiacArrest(Character p) =>
            p != null && !p.Removed && !p.IsDead && !Triage.Held(p) && MedicalKnowledge.StrongestOf(p, CardiacIds) > ArrestFrom;

        /// <summary>In respiratory arrest (Neurotrauma), not in a stasis bag.</summary>
        internal static bool RespiratoryArrest(Character p) =>
            p != null && !p.Removed && !p.IsDead && !Triage.Held(p) && MedicalKnowledge.Strongest(p, RespiratoryArrestId) > ArrestFrom;

        /// <summary>"心跳停止", "呼吸停止" (the heart first), or null.</summary>
        internal static string ArrestOf(Character p) => CardiacArrest(p) ? "心跳停止" : RespiratoryArrest(p) ? "呼吸停止" : null;

        /// <summary>
        /// The arrest nothing covers now: a cardiac arrest, or a respiratory one that no ventilation keeps up
        /// (<see cref="Ventilated"/>); null otherwise. A respiratory arrest by a ventilating bed is treated there, so the
        /// operation on what holds it (an internal bleed keeps the hypoxemia high) need not wait for it.
        /// </summary>
        internal static string UncoveredArrest(Character p) => CardiacArrest(p) ? "心跳停止" : RespiratoryArrest(p) && !Ventilated(p) ? "呼吸停止" : null;

        /// <summary>Something breathes for them (a bed's artificial ventilation) and keeps the oxygen from <see cref="Surgery.AirwayBelow"/>.</summary>
        internal static bool Ventilated(Character p) =>
            p != null && p.CharacterHealth != null && MedicalKnowledge.Strongest(p, VentilationId) > 0.1f && p.Oxygen >= Surgery.AirwayBelow;

        /// <summary>
        /// Needs CPR now: down, and the heart stopped (Neurotrauma: no oxygen reaches the blood whatever the lungs get, so the
        /// bed's ventilation doesn't help), or the breathing stopped while the oxygen is low (by a ventilating bed it isn't:
        /// Neurotrauma's CPR only restarts a heart, and a low-skilled one only bruises). Not with an AutoPulse doing it.
        /// </summary>
        internal static bool NeedsCpr(Character p) =>
            p != null && p.IsIncapacitated && p.CharacterHealth != null && MedicalKnowledge.Strongest(p, AutoCprId) <= 0f &&
            (CardiacArrest(p) || (RespiratoryArrest(p) && p.Oxygen < Surgery.AirwayBelow));

        /// <summary>For cwp_status.</summary>
        internal static string Summary() =>
            $"搶救：CPR {(Settings.Cpr ? "開" : "關")}、救命品優先 {(Settings.LifeFirst ? "開" : "關")}｜本回合替人 CPR {cprStarted} 次、說明為何沒救 {watchSaid} 次{MissionSummary()}｜{RunnerSummary()}";

        private static string ItemName(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value;
    }
}
