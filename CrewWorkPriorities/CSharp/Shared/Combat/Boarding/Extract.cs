// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §20.2): the extraction's publisher. One of ours (a player or a bot) down on an enemy
// vessel gets an Extract offer in the Life layer; vanilla's rescue doesn't go there (another team's sub, C23), so before
// 2.22.2 nobody did (log 12-17 10372–10530: the player lay at 0 % until the round ended).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Extraction from the enemy vessel (§20.2): one offer per downed crew member or player aboard an enemy vessel (still
    /// published while its holder drags him through the water), published once a second from EnemyVessel.Feed, blocked
    /// while the vessel fires, resolved when he is home (Done), dead (Lost) or up again (Gone). The callbacks are in
    /// Extract.Board.cs.
    /// </summary>
    internal static partial class Extract
    {
        /// <summary>The journal tag ("[CWP 救援]").</summary>
        internal const string Tag = "救援";
        /// <summary>The offers' time to live (s).</summary>
        private const float Ttl = 3f;
        /// <summary>APPROX (A13): the clock (s) of a patient the triage gives no death time.</summary>
        private const float NoClock = 60f;
        /// <summary>APPROX (A13): how fast a body is dragged (px/s, 1.5 m/s), for d (the drag to our sub).</summary>
        private const float DragSpeed = 150f;
        /// <summary>APPROX (A13): the drag's floor (s): getting hold of him and through the hatch.</summary>
        private const float MinDrag = 5f;

        /// <summary>One downed patient on a vessel.</summary>
        private sealed class Downed
        {
            /// <summary>The patient.</summary>
            public Character Patient;
            /// <summary>The vessel (sub id) he went down on.</summary>
            public int Vessel;
            /// <summary>The vessel's name.</summary>
            public string VesselName = "";
            /// <summary>Able hostiles in his room.</summary>
            public int Hostiles;
            /// <summary>d: seconds to drag him to our sub.</summary>
            public float Drag;
            /// <summary>The vessel's incident is Working (the offer is blocked).</summary>
            public bool Blocked;
            /// <summary>A lease was granted for him (a return home counts as a rescue).</summary>
            public bool Granted;
            /// <summary>Caregivers whose cell waits for cover (the line's "等房間清空或有人掩護").</summary>
            public readonly HashSet<Character> Waiting = new HashSet<Character>();
            /// <summary>Last seen this tick.</summary>
            public long Tick;
        }

        /// <summary>The downed on enemy vessels, by character id.</summary>
        private static Dictionary<int, Downed> downed => Mine.downed;
        /// <summary>Scratch: the patients to resolve this tick, with the outcome.</summary>
        private static readonly List<(int Id, WorkOutcome Outcome, string Why)> ending = new List<(int, WorkOutcome, string)>();
        /// <summary>The publish counter.</summary>
        private static ref long tick => ref Mine.tick;

        /// <summary>Extract leases granted this round (the round line).</summary>
        internal static int Grants { get => Mine.Grants; private set => Mine.Grants = value; }
        /// <summary>Patients brought home alive after a grant this round (the round line's 救回).</summary>
        internal static int Rescued { get => Mine.Rescued; private set => Mine.Rescued = value; }

        /// <summary>Round start (Escort.Reset).</summary>
        internal static void Reset()
        {
            downed.Clear();
            ending.Clear();
            tick = 0;
            Grants = 0;
            Rescued = 0;
        }

        /// <summary>The Extract key of a patient.</summary>
        internal static WorkKey KeyOf(Character patient) => new WorkKey(WorkKind.Extract, patient?.ID ?? 0);

        /// <summary>
        /// 2.22.5 recheck 5 (r5a-1): the Extract publisher answers <paramref name="patient"/> now: his offer is live on the
        /// feed (blocked while the vessel fires included) or a bot holds its lease (Escort.VesselGap leaves him to it).
        /// </summary>
        internal static bool Covers(Character patient)
        {
            if (patient == null) { return false; }
            var key = KeyOf(patient);
            return (WorkFeed.TryGet(key, out var entry) && entry.IsLive) || Leases.Holder(key) != null;
        }

        /// <summary>
        /// Once a second (EnemyVessel.Feed): every downed one of ours on an enemy vessel (or in the water while his holder drags
        /// him) gets the offer; the others' offers are resolved: home (Done, a rescue when granted), dead (Lost), up (Gone).
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Config.IsAuthority) { return; }
            tick++;
            bool on = WorkBoard.IsOn(WorkKind.Extract);
            if (on)
            {
                foreach (var c in Character.CharacterList)
                {
                    if (c.Removed || c.IsDead || !c.IsHuman || !c.IsIncapacitated || !Sides.IsCrew(c)) { continue; }
                    var place = Sides.PlaceOf(c);
                    bool dragged = place == Place.Water && downed.ContainsKey(c.ID) && Leases.Holder(KeyOf(c)) != null;
                    if (place != Place.EnemyVessel && !dragged) { continue; }
                    PublishFor(c, now);
                }
            }
            ending.Clear();
            foreach (var d in downed.Values)
            {
                if (d.Tick == tick) { continue; }
                var p = d.Patient;
                var place = Sides.PlaceOf(p);
                if (p.Removed || p.IsDead) { ending.Add((p.ID, WorkOutcome.Lost, "傷患死亡")); }
                else if (place is Place.Home or Place.Station) { ending.Add((p.ID, WorkOutcome.Done, "已經回到船上")); }
                else if (!p.IsIncapacitated) { ending.Add((p.ID, WorkOutcome.Gone, "傷患醒了")); }
                else { ending.Add((p.ID, WorkOutcome.Gone, on ? "不在敵船上了（船外救援接手）" : "拖出關閉")); }
            }
            foreach (var (id, outcome, why) in ending)
            {
                var d = downed[id];
                if (outcome == WorkOutcome.Done && d.Granted)
                {
                    Rescued++;
                    Journal.Note(Tag, $"{d.Patient.Name} 從敵船 {d.VesselName} 救回來了", always: true);
                }
                try { WorkFeed.Resolve(KeyOf(d.Patient), outcome, why); }
                catch (Exception e) { WorkBoard.Strike(WorkKind.Extract, e); }
                downed.Remove(id);
            }
            ending.Clear();
        }

        /// <summary>
        /// The patient's offer: S = 1, q = 1, the triage's death clock (else 60 s), d = the drag to our sub (APPROX A13);
        /// MaxHands 1 (never two rescuers in one hostile room without cover); blocked while the vessel is Working.
        /// </summary>
        private static void PublishFor(Character patient, double now)
        {
            var hull = patient.CurrentHull ?? patient.AnimController?.CurrentHull;
            var vessel = hull?.Submarine ?? Sides.VesselOf(patient);
            if (!downed.TryGetValue(patient.ID, out var d))
            {
                d = new Downed { Patient = patient };
                downed[patient.ID] = d;
            }
            if (vessel != null && Sides.IsEnemyVessel(vessel))
            {
                d.Vessel = vessel.ID;
                d.VesselName = vessel.Info?.Name ?? $"#{vessel.ID}";
            }
            d.Tick = tick;
            d.Hostiles = HostilesIn(hull, patient);
            d.Blocked = d.Vessel != 0 && IncidentBook.State(IncidentKind.EnemyVessel, d.Vessel) == IncidentState.Working && Sides.PlaceOf(patient) == Place.EnemyVessel;
            d.Drag = DragSeconds(patient);
            double death = Triage.Of(patient).Death;
            float clock = double.IsInfinity(death) || double.IsNaN(death) ? NoClock : (float)Math.Max(1.0, death);
            var needs = WorkNeeds.Far | WorkNeeds.BothHands | (patient.IsPlayer ? WorkNeeds.ForPlayer : WorkNeeds.None);
            var key = KeyOf(patient);
            var offer = new WorkOffer(key, $"拖出 {patient.Name}（敵船 {d.VesselName} {HullChart.RoomName(hull)}）", "敵船", Boarding.LifeValue, clock,
                hull?.ID ?? 0, WorkClass.Life, needs, Continuity.Discrete, maxHands: 1, ttl: Ttl, stake: new Stake(Layer.Life, 1f, 1f, d.Drag));
            try
            {
                WorkFeed.Publish(offer);
                WorkFeed.Block(key, d.Blocked ? Boarding.Firing : null, WhyId.Lane); // 2.22.10 (NOTES-K1 §2): the reason id
            }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Extract, e); }
        }

        /// <summary>APPROX: how near (px, 30 m) an able hostile counts for a patient out in the water, who has no room.</summary>
        private const float WaterHostileRange = 3000f;

        /// <summary>
        /// The able hostiles around the patient: in <paramref name="hull"/>, his room; with no room (dragged through the water)
        /// within <see cref="WaterHostileRange"/> of <paramref name="patient"/> (2.22.2 review, combat-9: it was 0 there, so an
        /// unarmed caregiver counted as covered with armed divers next to him).
        /// </summary>
        internal static int HostilesIn(Hull hull, Character patient = null)
        {
            if (hull == null && patient == null) { return 0; }
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!Sides.AbleHostile(c)) { continue; }
                if (hull != null ? (c.CurrentHull ?? c.AnimController?.CurrentHull) == hull
                    : Microsoft.Xna.Framework.Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition) <= WaterHostileRange * WaterHostileRange) { n++; }
            }
            return n;
        }

        /// <summary>APPROX (A13): seconds to drag the patient to our sub: the straight gap to its hull at a drag's pace, at least 5 s.</summary>
        private static float DragSeconds(Character patient)
        {
            var main = Submarine.MainSub;
            if (main == null) { return NoClock; }
            return Math.Max(MinDrag, Sides.HullDistance(main, patient.WorldPosition) / DragSpeed);
        }

        /// <summary>The downed record a key names (null: none now).</summary>
        private static Downed DownedOf(WorkKey key) => downed.TryGetValue(key.Target, out var d) ? d : null;
    }
}
