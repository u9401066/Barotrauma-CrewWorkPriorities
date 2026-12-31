using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 傷勢預測 (triage): how long until a patient passes out or dies if nobody treats them. Vanilla scores a patient by
    /// vitality, bleeding, oxygen, poison and the next ten seconds, but the score stops at 0: two people who are down
    /// look the same whether they have ten seconds or two minutes left, and the nearer one goes first.
    /// Two estimates, the earlier one counts:
    /// - vanilla's own rules run ahead second by second on the numbers alone: bleeding into blood loss, hypoxia (also
    ///   from passing out), every affliction's growth or recovery, what it causes in turn (a poison's hypoxia; not its
    ///   conditional effects) and the medicine still working;
    /// - the vitality really measured over the last seconds, for what those rules don't show (mods, scripted effects):
    ///   only while it falls three times in a row, so one hit isn't taken for a trend, and only the part of the fall
    ///   the rules don't explain is added to them (blood loss slows down by itself: carrying the fall on as it is
    ///   said "70 s" for someone who had 140). The idea of watching the
    ///   vitality comes from the HealthTimer mod (3842136273); none of its code is used.
    /// Passing out: vitality 0. Death: the character's minimum vitality (minus its maximum for anyone with a job).
    /// Someone paused in a stasis bag (medical.xml &lt;Hold&gt;) counts as stable: not urgent, not critical.
    /// </summary>
    internal static partial class Triage
    {
        internal static Module Register() => new Module("傷勢預測") { Tick = (m, c) => Update(), Sections = new[] { new SettingsSection("Triage", Settings.Load) } };

        /// <summary>Bleeding this hard is treated as badly hurt, whoever it is.</summary>
        internal const float HeavyBleeding = 10f;
        /// <summary>So hard that a bot stops its work to get care.</summary>
        internal const float SevereBleeding = 20f;

        private const double CacheTime = 1.0;
        private const double SampleInterval = 1.0;
        private const float TrendStart = 0.15f;
        private const float EarlySpan = 3f;
        private const double CallInterval = 60.0;
        /// <summary>Where an acute Neurotrauma sign ranks: as passing out in this many seconds.</summary>
        private const double AcuteRank = 30.0;

        internal sealed class Outlook
        {
            /// <summary>Seconds; infinite when not within the horizon.</summary>
            public double Unconscious = double.PositiveInfinity;
            public double Death = double.PositiveInfinity;
            /// <summary>What takes the most vitality until then.</summary>
            public string Cause = "";
            public bool Trend;
            internal double At;
            internal Observation Observed;
        }

        /// <summary>
        /// Emergency changes that cannot wait for the next one-second forecast. Keep references to the non-limb
        /// markers already visited in Sample. A hit reads a bounded set of fields, never the affliction list.
        /// Copies belong to a reading, so refreshing the signs first cannot make an old forecast look current.
        /// </summary>
        internal struct Observation
        {
            private CharacterHealth health;
            private Affliction heart, breathing, stasis, oxygen, ventilation;
            private int count, bands;

            /// <summary>Include even a dormant marker. NT can activate it in place without changing the count.</summary>
            public void See(Affliction a)
            {
                switch (a.Identifier.Value)
                {
                    case "cardiacarrest": heart = a; break;
                    case "respiratoryarrest": breathing = a; break;
                    case "stasis": stasis = a; break;
                    case "hypoxemia": oxygen = a; break;
                    case "artificialventilation": ventilation = a; break;
                }
            }

            /// <summary>Signs' boundaries, OnHold's stasis threshold and ArrestRates' airway and heart cutoffs.</summary>
            private int Bands(Character c) =>
                (c.IsIncapacitated ? 1 : 0) | (c.Oxygen < 0f ? 2 : 0) |
                (c.OxygenAvailable < CharacterHealth.InsufficientOxygenThreshold ? 4 : 0) |
                (heart?.Strength >= 0.5f ? 8 : 0) | (breathing?.Strength >= 0.5f ? 16 : 0) |
                (stasis?.Strength > 0.1f ? 32 : 0) | (ventilation?.Strength > 0.1f ? 64 : 0) |
                (oxygen?.Strength >= 10f ? 128 : 0) | (oxygen?.Strength >= 15f ? 256 : 0) |
                (oxygen?.Strength >= 50f ? 512 : 0) | (heart?.Strength > 1f ? 1024 : 0);

            /// <summary>A held patient skipped Sample. Locate the stasis marker once when taking that reading.</summary>
            public void Record(Character c, bool held)
            {
                health = c.CharacterHealth;
                if (held) { stasis = health.GetAffliction("stasis".ToIdentifier(), allowLimbAfflictions: false); }
                count = health.afflictions.Count;
                bands = Bands(c);
            }

            /// <summary>Also reject a removed marker replaced by another affliction in the same tick.</summary>
            public bool Current(Character c) => health == null ||
                (health == c.CharacterHealth && count == health.afflictions.Count && bands == Bands(c) &&
                 StillThere(heart) && StillThere(breathing) && StillThere(stasis) && StillThere(oxygen) && StillThere(ventilation));

            private bool StillThere(Affliction a) => a == null || health.afflictions.ContainsKey(a);
        }

        /// <summary>Drop this patient's short-lived readings after an intervention. Keep the history for trends.</summary>
        internal static void Treated(Character patient)
        {
            vitals.Remove(patient);
            outlooks.Remove(patient);
            exposures.Remove(patient);
        }

        private sealed class Track
        {
            public readonly Queue<float> Samples = new Queue<float>();
        }

        private struct Part
        {
            public Affliction Affliction;
            public float Strength;
            /// <summary>Vitality per point on this limb, relative to the whole body.</summary>
            public float Factor;
            /// <summary>Change each second from medicine (or poison) still working, and for how long.</summary>
            public List<(float Rate, float Left)> Doses;
            public bool Bleeds;
            public float Resist;
            public bool Oxygen;
            public bool Blood;
        }

        private static readonly Outlook Fine = new Outlook();
        private static Dictionary<Character, Outlook> outlooks => Mine.outlooks;
        private static Dictionary<Character, Track> tracks => Mine.tracks;
        private static Dictionary<Character, double> called => Mine.called;
        private static List<Part> parts => Mine.parts;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int urgentCalls => ref Mine.urgentCalls;

        // ---------------------------------------------------------------- asking

        /// <summary>
        /// The forecast, at most a second old. Someone paused (medical.xml &lt;Hold&gt;: Neurotrauma's stasis bag) is
        /// stable for now: in stasis Neurotrauma adds cardiac and respiratory arrest every update, so the numbers said
        /// "dying" and the medic kept rushing to a patient nothing can be done for until the bag comes off. A donor just
        /// drawn for the blood bank (<see cref="BloodBank.Exempt"/>: not bleeding, the heart beating normally) is forecast by
        /// the rules alone: the vitality Neurotrauma takes for the drawn blood while it comes back isn't a trend to act on.
        /// </summary>
        internal static Outlook Of(Character c)
        {
            if (!Settings.Enabled || c == null || c.Removed || c.IsDead || c.GodMode || c.CharacterHealth == null || c.CharacterHealth.Unkillable) { return Fine; }
            double now = GameClock.Now;
            if (outlooks.TryGetValue(c, out var known) && now >= known.At && now - known.At < CacheTime &&
                known.Observed.Current(c)) { return known; }
            if (outlooks.Count > 256) { outlooks.Clear(); }
            bool held = Held(c);
            var outlook = held ? new Outlook() : Forecast(c, trend: !BloodBank.Exempt(c));
            if (VitalsActive)
            {
                // Forecast asks VitalsOf through ArrestRates.For when arrest forecasting is enabled.
                if (!held && Settings.Arrest && vitals.TryGetValue(c, out var read)) { outlook.Observed = read.Observed; }
                else { outlook.Observed.Record(c, held); }
            }
            outlook.At = now;
            return outlooks[c] = outlook;
        }

        /// <summary>Paused (medical.xml &lt;Hold&gt;, a stasis bag): nothing to rush for, whatever the numbers say.</summary>
        internal static bool Held(Character c) => c != null && MedicalKnowledge.OnHold(c) != null;

        /// <summary>
        /// Passing out soon, or down and dying, or (Neurotrauma) a vital sign that is a threat right now (an arrest,
        /// rising hypoxemia: <see cref="VitalsOf"/>): goes before wounds that can wait.
        /// </summary>
        internal static bool Urgent(Character c)
        {
            var o = Of(c);
            // A seizure's ten seconds out cold (Neurotrauma) pass by themselves: not "passing out soon" (2.20.1).
            return o.Death < Settings.Horizon || (o.Unconscious < Settings.Soon && !Seizing(c)) || VitalsOf(c).Acute;
        }

        /// <summary>
        /// Down, badly hurt, bleeding hard, about to pass out, or critical by Neurotrauma's signs (not while paused in a
        /// stasis bag).
        /// </summary>
        internal static bool Critical(Character c) =>
            !Held(c) && (c.IsIncapacitated || c.Bleeding > HeavyBleeding || AIObjectiveRescueAll.GetVitalityFactor(c) < Patients.CriticalVitality || Urgent(c) || VitalsOf(c).Critical);

        /// <summary>
        /// 2.26.1: critical by nothing but bleeding hard: a dressing answers it (<see cref="SelfAid"/>: no painkiller). Not asked of vanilla's
        /// factor: it takes off twice the bleeding, so a bot at 95 % that bleeds 25 reads as badly hurt. The health it has left, less
        /// what the factor counts by its strength (a poison) and the breath it is short of, is still that of somebody well.
        /// </summary>
        internal static bool OnlyBleeds(Character c)
        {
            if (Held(c) || c.IsIncapacitated || c.Bleeding <= HeavyBleeding || Urgent(c) || VitalsOf(c).Critical) { return false; }
            float rest = c.HealthPercentage + Math.Min(c.Oxygen, 0f);
            foreach (var a in AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: true))
            {
                if (a.Prefab.AfflictionType != AfflictionPrefab.BleedingType && a.Strength > a.Prefab.TreatmentThreshold && !a.Prefab.VitalityLossRequiredForTreatment) { rest -= a.Strength; }
            }
            return rest >= Patients.CriticalVitality;
        }

        /// <summary>
        /// Who first: the smaller number. Dying: the seconds left. Then passing out, then the rest by their vitality now.
        /// </summary>
        internal static double Rank(Character c)
        {
            var o = Of(c);
            if (o.Death < Settings.Horizon) { return o.Death; }
            if (o.Unconscious < Settings.Horizon) { return Settings.Horizon + o.Unconscious; }
            // Neurotrauma's acute signs (an arrest, rising hypoxemia): as if passing out within half a minute.
            if (VitalsOf(c).Acute) { return Settings.Horizon + AcuteRank; }
            return Settings.Horizon * 2 + AIObjectiveRescueAll.GetVitalityFactor(c);
        }

        /// <summary>"約 35 秒後昏迷（失血）", or null when stable; 2.22.10.1 (roundclock): the round's end when it comes first.</summary>
        internal static string Describe(Character c)
        {
            var o = Of(c);
            string cause = o.Cause.Length > 0 ? $"（{o.Cause}）" : "";
            double round = RoundLeft(c);
            // 2.22.10.1 review round 2 (correct-r2-6, round-r2-2): the forecast is CWP's own (also without Neurotrauma): no source named.
            if (round < o.Death) { return $"約 {Time(round)}後回合結束（玩家全倒{(o.Death < Settings.Horizon ? $"；預估 {Time(o.Death)}後死亡" : "")}）"; }
            // Already down (vitality gone, paralysed, or out cold by Neurotrauma): nothing left to forecast about passing out.
            if (!c.IsIncapacitated && o.Unconscious < Settings.Horizon) { return $"約 {Time(o.Unconscious)}後昏迷{cause}"; }
            return o.Death < Settings.Horizon ? $"約 {Time(o.Death)}後死亡{cause}" : null;
        }

        private static string Time(double seconds) => seconds < 90.0 ? $"{Math.Max(Math.Round(seconds / 5.0) * 5.0, 5.0):0} 秒" : $"{seconds / 60.0:0.#} 分鐘";

        // ---------------------------------------------------------------- watching the crew

        /// <summary>From the per-bot tick; does its work once a second for the whole crew (players included), and the passengers and dwellers it looks after.</summary>
        public static void Update()
        {
            if (!Config.IsAuthority) { return; }
            double now = GameClock.Now;
            // 2.22.10.1 (<CareFixes holdround>): vanilla's round clock while every player is down (Triage.Round.cs), on its own
            // cadence and also with <Triage> off, so a hold ends ("off") instead of being left behind (review round-r1-3); review
            // round 3 (round-r3-3): also with CWP's master switch off, for the same reason.
            HoldRound(now);
            if (!Config.Enabled || !Settings.Enabled || !Cadence.DueNow(ref nextUpdate, now, SampleInterval)) { return; }
            foreach (var c in Character.CharacterList)
            {
                // The crew, and (2.20.7) the passengers and dwellers the crew looks after: their trends and rising signs too.
                if (c.Removed || c.IsDead || !c.IsHuman || !Patients.Sampled(c))
                {
                    tracks.Remove(c);
                    continue;
                }
                if (!tracks.TryGetValue(c, out var track)) { tracks[c] = track = new Track(); }
                track.Samples.Enqueue(c.CharacterHealth.VitalityDisregardingDeath);
                while (track.Samples.Count > 6) { track.Samples.Dequeue(); }
                SampleSigns(c, now);
                if (VitalsActive) { SayVitals(c); }
                CallOut(c, now);
            }
            foreach (var c in tracks.Keys.Where(c => c.Removed || c.IsDead).ToList()) { tracks.Remove(c); }
            foreach (var c in signHistory.Keys.Where(c => c.Removed || c.IsDead).ToList()) { signHistory.Remove(c); lastSaid.Remove(c); lastSaidAt.Remove(c); }
        }

        /// <summary>
        /// Someone about to pass out (or down and dying) whom the crew knows about: whoever treats them says how long
        /// there is, once a minute for each patient.
        /// </summary>
        private static void CallOut(Character patient, double now)
        {
            if (called.TryGetValue(patient, out double last) && now - last < CallInterval) { return; }
            if (!Urgent(patient) || Describe(patient) is not string text) { return; }
            var caregiver = Character.CharacterList.FirstOrDefault(m => m != patient && Config.IsManagedBot(m) && !m.IsIncapacitated &&
                m.AIController is HumanAIController ai && (MedicDuty.RescueTarget(ai) == patient || Escort.Of(m)?.Treating == patient));
            if (caregiver == null)
            {
                // 2.25.2: no bot treats them, a player does: he is told himself how long there is.
                if (Partners.Warn(patient, patient.IsIncapacitated ? Of(patient).Death : Math.Min(Of(patient).Death, Of(patient).Unconscious))) { called[patient] = now; urgentCalls++; }
                return;
            }
            called[patient] = now;
            urgentCalls++;
            Log.Line($"[CWP 傷勢] {patient.Name}：{text}{(Of(patient).Trend ? "，依最近的生命變化推算" : "")}｜{caregiver.Name} 正在處理", Color.Orange);
            Speech.Say(caregiver, Talk.Alert, Topic.Medic, $"{patient.DisplayName}撐不了多久，{text}，我先處理！", $"cwptriage{patient.ID}", 60f, fresh: true);
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "傷勢預測：關閉"; }
            var hurt = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && Patients.Sampled(c) && Describe(c) != null)
                .OrderBy(Rank).Select(c => $"{c.Name} {Describe(c)}").ToList();
            return $"傷勢預測：{(hurt.Count == 0 ? "都穩定" : string.Join("、", hurt))}（提醒 {urgentCalls} 次）｜{VitalsSummary()}";
        }
    }
}
