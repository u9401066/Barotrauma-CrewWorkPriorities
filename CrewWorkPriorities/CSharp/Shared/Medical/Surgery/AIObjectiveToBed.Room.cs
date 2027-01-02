// 2.22.6 K3 (SPEC-2.22.6 P3, §3.3 "Carry"). The stretcher's room mode of AIObjectiveToBed: AIObjectiveStretcher's steps moved
// here unchanged (grip, drag to a path node near the middle of the room, let go; at most MaxLostGrips 4 drops, 3 failed walks
// with 1.5 s between them, 6 s at the spot before a patient stuck in the doorway is left where they are if that is safe).
// The Identifier stays "cwp stretcher" in this mode (the crew list and the logs read it). No Surgery.Job: the bed mode's
// counters live there, the room mode's here, as the stretcher's did. One type for both modes: vanilla's AddObjective keeps one
// objective per type unless AllowMultipleInstances (AIObjectiveManager.cs :108-132, AIObjective.cs :34; Ref R78), one drag per bot.
// 2.22.10.2 K3 (CHALLENGE-2 E7): a carry that ends without bringing the patient (handed to a medic treating them where they
// lie, taken by someone else, the patient up) says so (NotBrought) and gives its Carry lease back as handed over, so neither
// the board nor Teamwork's settle calls it done; a patient on a clock goes above vanilla's rescue and, in the room mode, to a
// ventilated table in the room when it has one, and the medic's arrival ends it only when the medic has something to treat
// them with there.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The room mode of the drag (2.22.6 P3): a downed patient dragged into a room where they get treated sooner, then let go.</summary>
    internal sealed partial class AIObjectiveToBed
    {
        /// <summary>What the drag ends at.</summary>
        internal enum Modes
        {
            /// <summary>Next to a treatment bed (Surgery's transfer, the medic's rescue or a stretcher helper).</summary>
            Bed,
            /// <summary>Inside a room (the stretcher: to a busy medic, the medbay, or out of a room that is killing them).</summary>
            Room,
        }

        /// <summary>At the spot this long with the patient not through (stuck in a doorway): left there when it is safe.</summary>
        private const double ArrivedLimit = 6.0;

        /// <summary>Bed (the default) or Room.</summary>
        internal Modes Mode { get; } = Modes.Bed;
        /// <summary>The room mode's destination (null in bed mode).</summary>
        internal Hull Room { get; }
        /// <summary>A path node near the middle of the room: dragged there, the patient ends up inside, not in the doorway.</summary>
        private readonly ISpatialEntity deepPoint;
        /// <summary>The room mode's drops and failed walks (the bed mode keeps its own in the Surgery.Job).</summary>
        private int roomLostGrips, roomGoToFailures;
        /// <summary>When the room mode reached its spot holding the patient (NaN: not yet).</summary>
        private double arrivedAt = double.NaN;
        /// <summary>The room mode's ventilated table in the room, for a patient on a clock (null: none, or not looked for: the deep point).</summary>
        private Surgery.Station table;
        /// <summary>The table has been looked for (once, when the patient is first seen on a clock).</summary>
        private bool tableLooked;
        /// <summary>The patient is down on a clock (<see cref="Critical"/>, read once a second), and the carrier stands somewhere safe.</summary>
        private bool onClock, carrierSafe;
        /// <summary>2.22.10.2 review (medical-1): the patient needs CPR now (Resuscitation.NeedsCpr, read with <see cref="onClock"/>).</summary>
        private bool needsCpr;
        /// <summary>When <see cref="Critical"/> reads the patient again; the medic whose kit was looked at, when again, and what it found.</summary>
        private double nextCritical, nextKitLook;
        private Character medicSeen;
        private bool medicEquipped;

        /// <summary>
        /// 2.22.10.2 K3: why the carry ended without bringing the patient (handed to a medic treating them where they lie, taken
        /// by someone else, the patient up or gone); null: brought, failed, or still going. Teamwork's settle reports it, not done.
        /// </summary>
        internal string NotBrought { get; private set; }

        /// <summary>Keep the patient's original movement permission even while crossing a doorway.</summary>
        private readonly bool stationResident;

        /// <summary>The patient lies where the carry found them (same room, within 1 m): the settle's self-check of a "done" carry.</summary>
        internal bool NeverMoved => Patient != null && startHull != null && Patient.CurrentHull == startHull && Vector2.Distance(Patient.WorldPosition, startAt) < 100f;

        /// <summary>
        /// The room mode (the stretcher, 2.22.6 P3): drags <paramref name="patient"/> into <paramref name="room"/> at
        /// <paramref name="priority"/>, then lets go.
        /// </summary>
        public AIObjectiveToBed(Character character, AIObjectiveManager objectiveManager, Character patient, Hull room, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.priority = priority;
            keepHold = false;
            Mode = Modes.Room;
            Room = room;
            stationResident = Patients.StaysInPlace(patient);
            Identifier = "cwp stretcher".ToIdentifier();
            deepPoint = DeepPoint(room);
            startHull = patient?.CurrentHull;
            startAt = patient?.WorldPosition ?? Vector2.Zero;
        }

        /// <summary>
        /// The patient is down on a clock (Triage's deadline, a downed player's round clock included), read once a second. The
        /// stretcher's priority rises above vanilla's rescue only while the carrier also stands somewhere safe (it never outranks
        /// leaving a hazard). The room mode's ventilated table is looked for the first time it is true. 2.22.10.2 review (medical-1):
        /// never while the patient needs CPR (a cardiac arrest, or a respiratory one without air): CPR needs no item and no table, so
        /// the carry falls back to its own priority and the carrier's, or a medic's, vanilla rescue does CPR where they lie (Ref R167:
        /// a rescuer waits while someone else holds the patient, so a held patient in arrest got no CPR).
        /// </summary>
        private bool Critical()
        {
            // A protected room-mode carrier must get the patient through the doorway before bedside care.
            if (Mode == Modes.Room && Teamwork.PressureEmergency(Patient)) { return Teamwork.PressureReady(character); }
            double now = GameClock.Now;
            if (now >= nextCritical)
            {
                nextCritical = now + 1.0;
                onClock = Patient != null && !Patient.Removed && !Patient.IsDead && Patient.IsIncapacitated && !double.IsInfinity(Triage.Deadline(Patient));
                carrierSafe = Teamwork.Safe(character.CurrentHull);
                needsCpr = onClock && Resuscitation.NeedsCpr(Patient);
                if (onClock && Mode == Modes.Room && !tableLooked)
                {
                    tableLooked = true;
                    table = VentilatedTable();
                }
            }
            return onClock && carrierSafe && !needsCpr;
        }

        /// <summary>A usable station in the room that ventilates (Neurotrauma's operating table), nearest the room's middle (null: none).</summary>
        private Surgery.Station VentilatedTable()
        {
            if (Room == null) { return null; }
            var ai = character.AIController as HumanAIController;
            var middle = deepPoint?.WorldPosition ?? Room.WorldPosition;
            Surgery.Station best = null;
            float bestD = float.MaxValue;
            foreach (var s in Surgery.Stations)
            {
                if (!s.Ventilates || !Surgery.SameRoom(Room, s) || !Surgery.StationUsable(s, Patient, ai, out _, capacity: false)) { continue; }
                float d = Vector2.DistanceSquared(s.Item.WorldPosition, middle);
                if (d < bestD) { (best, bestD) = (s, d); }
            }
            return best;
        }

        /// <summary>
        /// The words of a hand-over to the medic treating the patient where they lie (null: none, or the carry goes on): a bot
        /// within 300 px whose rescue is this patient, unless the patient is on a clock and the medic carries nothing vanilla's
        /// rescuer would give them now (Surgery.AtHand, looked at once a second): then the carry goes on to the bed or the room,
        /// where the cabinets and the table are, and vanilla's rescuer waits while someone else holds the patient (Ref R167).
        /// 2.22.10.2 review (medical-1): a patient who needs CPR is handed to that medic whatever it carries (CPR needs no item).
        /// </summary>
        private string HandOver()
        {
            var medic = Teamwork.Treater(Patient, character, 300f);
            if (medic == null) { return null; }
            if (onClock || Critical())
            {
                double now = GameClock.Now;
                if (medic != medicSeen || now >= nextKitLook)
                {
                    (medicSeen, nextKitLook) = (medic, now + 1.0);
                    medicEquipped = Surgery.AtHand(Patient, medic);
                }
                if (!medicEquipped && !needsCpr) { return null; }
            }
            return needsCpr ? $"交給 {medic.Name} 就地做 CPR" : $"交給 {medic.Name} 就地治療";
        }

        /// <summary>
        /// The carry ends without bringing the patient: the words kept for the settle, and the carrier's Carry lease given back as
        /// handed over (EndCause Handed), not done; safe from GetPriority (a lease's end only queues its callbacks).
        /// </summary>
        private void MarkHanded(string words)
        {
            if (NotBrought != null || Patient == null) { return; }
            NotBrought = words;
            if (Leases.Holder(new WorkKey(WorkKind.Carry, Patient.ID)) is BoardLease lease && lease.Bot == character) { Leases.Release(lease, LeaseEnd.Released, words); }
        }

        /// <summary>The path node nearest the middle of the room (the room itself when it has none). Once, at construction.</summary>
        private static ISpatialEntity DeepPoint(Hull room)
        {
            if (room == null) { return null; }
            WayPoint best = null;
            float bestD = float.MaxValue;
            foreach (var w in WayPoint.WayPointList)
            {
                if (w.CurrentHull != room || w.SpawnType != SpawnType.Path) { continue; }
                float d = Vector2.DistanceSquared(w.WorldPosition, room.WorldPosition);
                if (d < bestD) { (best, bestD) = (w, d); }
            }
            return best ?? (ISpatialEntity)room;
        }

        /// <summary>
        /// The stretcher's finish checks, from GetPriority (it is polled as a top-level objective). Back on their feet, someone
        /// else (the medic) took hold of them, or the medic treats them here (vanilla first aid won't touch a patient someone is
        /// holding): handed on, not brought (2.22.10.2 K3).
        /// </summary>
        private void RoomChecks()
        {
            if (finished) { return; }
            if (Patient == null || Patient.Removed || Patient.IsDead || Room == null) { RoomFinish(false); }
            else if (Room.Removed || (startHull != null && !Patients.TransferAllowed(stationResident, startHull, Room))) { RoomFinish(false); }
            else if (!Players.Helpless(Patient)) { RoomHanded("病人自己起來了"); }
            else if (Patient.SelectedBy != null && Patient.SelectedBy != character) { RoomHanded($"{Patient.SelectedBy.Name} 抓著病人"); }
            else if (Teamwork.PressureEmergency(Patient))
            {
                if (!Teamwork.CanEvacuate(character, Patient, Room)) { RoomFinish(false); }
            }
            else if (HandOver() is string handed) { RoomHanded(handed); }
            else if (!Teamwork.Safe(Room) && character.SelectedCharacter == Patient) { RoomFinish(false); }
        }

        /// <summary>The room mode ends handed on (<see cref="MarkHanded"/>): completed, so vanilla drops it, but not brought.</summary>
        private void RoomHanded(string words)
        {
            MarkHanded(words);
            RoomFinish(true);
        }

        /// <summary>The stretcher's step: grip, drag to the deep point, let go inside.</summary>
        private void RoomAct()
        {
            double now = GameClock.Now;
            bool holding = character.SelectedCharacter == Patient;
            if (wasHolding && !holding && ++roomLostGrips > MaxLostGrips)
            {
                RoomFinish(false);
                return;
            }
            wasHolding = holding;
            // With a ventilated table (a patient on a clock): by the table, or in the room when the table can't be reached in
            // ArrivedLimit (the 2.22.10.1 arrival); else in the room.
            bool overdue = holding && !double.IsNaN(arrivedAt) && now - arrivedAt > ArrivedLimit;
            if (holding && (table != null ? Surgery.Arrived(Patient, table) || (overdue && Patient.CurrentHull == Room) : Patient.CurrentHull == Room))
            {
                if (NotBrought == null && !NeverMoved) { MedBrief.Brought(character, Patient); }
                character.DeselectCharacter();
                Log.Line($"[CWP 協作] 傷患後送：{character.Name} 把 {Patient.Name} 拖到 {Room.DisplayName?.Value}{(table != null && Surgery.Arrived(Patient, table) ? $" 的 {table.Item.Name} 旁" : "")} 了", Color.LightGreen);
                RoomFinish(true);
                return;
            }
            if (overdue)
            {
                // At the spot but the patient won't come through (stuck in a doorway): where they are is fine if it's safe.
                RoomFinish(Teamwork.Safe(Patient.CurrentHull));
                return;
            }
            var target = !holding ? Patient : table == null ? deepPoint : double.IsNaN(arrivedAt) ? table.Spot : table.Item;
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            if (!holding && character.CanInteractWith(Patient))
            {
                RemoveSubObjective(ref goTo);
                character.SelectCharacter(Patient);
                wasHolding = true;
                return;
            }
            // R20 instance: this carry's next go-to
            if (now < nextGoTo) { return; }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                    minimumCloseEnoughDistance: !holding ? 90f : table == null ? 120f : double.IsNaN(arrivedAt) ? 40f : 20f)
                {
                    SpeakIfFails = false,
                    IsFollowOrder = !holding
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (character.SelectedCharacter == Patient && double.IsNaN(arrivedAt)) { arrivedAt = GameClock.Now; }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = GameClock.Now + RetryDelay;
                    if (++roomGoToFailures >= MaxGoToFailures) { RoomFinish(false); }
                });
        }

        /// <summary>The stretcher lets go whenever it stops (on a ladder too, as it always did).</summary>
        private void RoomLetGo()
        {
            if (character.SelectedCharacter == Patient) { character.DeselectCharacter(); }
        }

        /// <summary>Pulled away (an order, a fight, diving gear): never walk off still dragging the patient.</summary>
        private void RoomDeselected()
        {
            RoomLetGo();
            arrivedAt = double.NaN;
        }

        /// <summary>The stretcher's end: let go; done when it arrived (or the patient no longer needs it), else abandoned.</summary>
        private void RoomFinish(bool arrived)
        {
            if (finished) { return; }
            finished = true;
            success = arrived;
            RoomLetGo();
            if (arrived) { IsCompleted = true; }
            else { Abandon = true; }
        }
    }
}
