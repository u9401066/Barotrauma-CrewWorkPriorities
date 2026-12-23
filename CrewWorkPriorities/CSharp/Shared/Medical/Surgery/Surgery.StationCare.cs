// 2.22.8 K6 (FIXPLAN-1218 §3.1 8S-2, <HomeFixes stationpatient>): a player hurt at our station. The 12-18 outpost rounds left a
// player in Serious state in the station for minutes with neither a medic at a bed nor a word why. The policy: which medic and
// which bed stay the existing ones (the treat lease for the medic, BedFor's nearest usable bed of the ship or the station
// medbay, the same-place bonus favouring the station's own; surgery at a station bed under H1's player gates), the keep-watch
// tether yields for him (SubWatch.Keep.cs), and this watch makes sure that within 30 s he has a medic with him at a bed, an
// operation, a medic on its way (the treat lease, the walk job) or a stated reason on the console and the radio.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>8S-2: a hurt player at the station gets care or a stated reason within <see cref="StationReasonAfter"/> s.</summary>
    internal static partial class Surgery
    {
        /// <summary>Per hurt player at the station: since when he has waited without care, and whether the reason was given.</summary>
        private sealed class StationWait
        {
            public double Since;
            public bool Told;
            /// <summary>
            /// 2.22.10.2 K2 (the 2.22.10.1 leftover): the reason told (its <see cref="ReasonKey"/>: live numbers left out, review
            /// experience-4), when it was looked at again, when the radio said it; the spoken words' key last said.
            /// </summary>
            public string Reason, Spoken;
            public double CheckedAt, SaidAt = double.NegativeInfinity;
            /// <summary>How many reasons were told this episode (the radio line's key).</summary>
            public int Count;
        }

        private static Dictionary<Character, StationWait> stationWaits => Mine.stationWaits;
        /// <summary>The acceptance's 30 s: a hurt player at the station without care this long gets the reason.</summary>
        private const double StationReasonAfter = 30.0;
        /// <summary>2.22.10.2 K2: a told reason is looked at again this often (s); a changed one is told again.</summary>
        private const double StationRecheck = 10.0;
        /// <summary>2.22.10.2 K2: the radio says a changed reason at most this often (s; the console line every change).</summary>
        private const double StationRadioEvery = 60.0;
        /// <summary>Players whose wait ended this pass (reused, no allocation per pass).</summary>
        private static readonly List<Character> stationDone = new List<Character>();

        /// <summary>The self-check count: reasons given to hurt players at the station (F3 / round line).</summary>
        internal static int StationReasons { get => Mine.StationReasons; private set => Mine.StationReasons = value; }

        /// <summary>
        /// Once a second from <see cref="Update"/>: each player of ours in the station who is hurt (a surgical need the crew
        /// can see, Serious, Critical or down) and not cared for starts a 30 s clock; when it runs out the reason goes to the
        /// console and, once per episode, to the radio. Care ends the episode.
        /// </summary>
        private static void StationPatients(double now)
        {
            if (!Fixes.HomeStationPatient.On || HomeScope.Station is not Submarine station)
            {
                if (stationWaits.Count > 0) { stationWaits.Clear(); }
                return;
            }
            stationDone.Clear();
            foreach (var p in stationWaits.Keys) { stationDone.Add(p); }
            foreach (var p in Character.CharacterList)
            {
                if (!Patients.IsPlayerPatient(p) || !Patients.IsCrew(p) || p.IsDead || p.CurrentHull?.Submarine != station) { continue; }
                var need = NeedOf(p, null, Examined(p), Settings.SurgeryMode != "off");
                bool hurt = need?.Surgical == true || p.IsIncapacitated || Triage.Serious(p) || Triage.Critical(p);
                if (!hurt || StationCared(p)) { continue; }
                stationDone.Remove(p);
                if (!stationWaits.TryGetValue(p, out var wait))
                {
                    if (stationWaits.Count > 32) { stationWaits.Clear(); }
                    stationWaits[p] = new StationWait { Since = now };
                    continue;
                }
                if (now - wait.Since < StationReasonAfter) { continue; }
                if (wait.Told)
                {
                    // 2.22.10.2 K2 (the 2.22.10.1 leftover): the reminder again when its reason changed (looked at every 10 s).
                    if (now - wait.CheckedAt < StationRecheck) { continue; }
                    wait.CheckedAt = now;
                    if (ReasonKey(StationWhy(p, need)) == wait.Reason) { continue; }
                }
                wait.Told = true;
                wait.CheckedAt = now;
                TellStationReason(p, need, now - wait.Since, wait, now);
            }
            foreach (var p in stationDone) { stationWaits.Remove(p); }
        }

        /// <summary>
        /// Cared for: being operated on, on a walk or bed job, held by a treat lease (a medic is on the way), or by a bed
        /// with a caregiver of ours in the same room.
        /// </summary>
        private static bool StationCared(Character p)
        {
            if (Operating(p) || JobOf(p) != null || Leases.Holder(Patients.TreatKey(p)) != null) { return true; }
            if (!InZone(p)) { return false; }
            foreach (var m in Character.CharacterList)
            {
                if (m != p && Config.IsManagedBot(m) && WorldState.IsCaregiver(m) && !m.IsIncapacitated && m.CurrentHull == p.CurrentHull) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The stated reason, in this order: the surgery call is held back (a fight, 0 % life, no surgeon), no usable bed,
        /// the care plan's own reason, else all medics are on more urgent work.
        /// </summary>
        private static string StationWhy(Character p, Need need)
        {
            if (need?.Surgical == true && CallTooEarly(p) is string early) { return early; }
            if (BedFor(p, null, out string noBed, need) == null) { return string.IsNullOrEmpty(noBed) ? "沒有能用的病床" : noBed; }
            if (CarePlan.Of(p)?.Reason is string plan && plan.Length > 0) { return plan; }
            return "醫護都在做更急的事";
        }

        /// <summary>
        /// The console line (Key) and one radio line from the nearest caregiver who can speak (else anyone). 2.22.10.2 K2: a changed
        /// reason is told again (the console every change, the radio at most once a minute).
        /// </summary>
        private static void TellStationReason(Character p, Need need, double waited, StationWait wait, double now)
        {
            string why = StationWhy(p, need);
            bool again = wait.Reason != null;
            wait.Reason = ReasonKey(why);
            StationReasons++;
            Log.Key(LogArea.Home, $"[CWP 哨站] {p.Name} 在哨站受傷 {waited:0} 秒沒人照顧：{why}{(again ? "（原因變了）" : "")}", Color.Orange);
            // 2.22.8 review (experience-2): the fixed reasons are line ids; 2.22.10 (§3.7): another module's free text (the care
            // plan's reason, a bed's) is said as written in zh-TW, else by its WhyId (FreeWhy), else "the medics can't come yet".
            string spoken = why switch
            {
                "沒有能用的病床" => Lines.Get("care.station.nobed", why),
                "醫護都在做更急的事" => Lines.Get("care.station.busy", why),
                _ => FreeWhy.Words(WhyId.None, why, WhyId.None) ?? Lines.Get("care.station.other", "醫護還來不了"),
            };
            // R20 instance: one player's radio repeat. 2.22.10.2 review (experience-4): only when the spoken words changed.
            if (now - wait.SaidAt < StationRadioEvery || ReasonKey(spoken) == wait.Spoken) { return; }
            wait.SaidAt = now;
            wait.Spoken = ReasonKey(spoken);
            wait.Count++;
            Character speaker = null;
            float best = float.MaxValue;
            foreach (var m in Character.CharacterList)
            {
                if (!Config.IsManagedBot(m) || !WorldState.IsCaregiver(m) || !Speech.CanSpeak(m)) { continue; }
                float d = Vector2.DistanceSquared(m.WorldPosition, p.WorldPosition);
                if (d < best) { (speaker, best) = (m, d); }
            }
            speaker ??= Speech.Anyone();
            if (speaker == null) { return; }
            string text = Lines.Get("care.station.reason", "[player]，你在哨站受傷了：[why]。", ("player", p.DisplayName), ("why", spoken));
            Speech.Say(speaker, Talk.Help, Topic.Medic, text, $"cwpstationhurt{p.ID}.{wait.Count}", 120f);
        }

        /// <summary>
        /// 2.22.10.2 review (experience-4): a reason without its live numbers (an overdose count, a distance, seconds), so a reason
        /// that only ticks is not told again every 10 s; the console and the radio speak only when this changes.
        /// </summary>
        private static string ReasonKey(string why)
        {
            if (string.IsNullOrEmpty(why)) { return why; }
            var key = new System.Text.StringBuilder(why.Length);
            bool inNumber = false;
            foreach (char ch in why)
            {
                bool digit = char.IsDigit(ch) || (inNumber && (ch == '.' || ch == ','));
                if (digit) { if (!inNumber) { key.Append('#'); } }
                else { key.Append(ch); }
                inNumber = digit;
            }
            return key.ToString();
        }

        /// <summary>Round start: the station waits (with ResetOps).</summary>
        private static void ResetStationCare()
        {
            stationWaits.Clear();
            stationDone.Clear();
            StationReasons = 0;
        }
    }
}
