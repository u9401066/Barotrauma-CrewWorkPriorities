namespace CrewWorkPriorities
{
    /// <summary>
    /// What the lower layers need from the ones above them, without knowing them: connected here, once, before anything
    /// else runs. Everything else calls downwards (tools/structure.txt has the layers, check-all.ps1 checks them).
    /// </summary>
    internal static class Wiring
    {
        public static void Connect()
        {
            Modules.Use(ModuleList.Create());

            // New settings: the bots' work is planned again from the start, and the medical knowledge is built again on
            // its next use (derive="false" or a medical.xml change applies now, not a round later).
            Config.Loaded = () =>
            {
                TaskSpawner.Reset();
                MedicalKnowledge.Reset();
            };

            // Once a second, from the new situation; the seal guard goes by damage control's clocks (who may seal which
            // room), the fire teams by what damage control just worked out, and the damage-control jobs by all three (the
            // fire teams read last second's jobs).
            WorldState.Refreshed = () =>
            {
                DamageControl.Refresh();
                SealGuard.Refresh();
                FireFighting.Refresh();
                Dispatch.Refresh();
            };

            WorldState.StaysHostile = Husks.StaysHostile;
            // The sub can't spare hands for the station's ordinary work: damage control's crisis, intruders aboard, a fire
            // aboard (the sub-only flags), or the departure recall.
            HomeScope.SubNeedsHands = () => HomeScope.NeedsHands(DamageControl.Level, WorldState.Boarded, WorldState.Intruders.Count, FireFighting.Active, HomeScope.Recall);
            // CWP's own jobs that count among the station's workers (the cap): the carry-back trip, a swap at a station machine.
            HomeScope.CwpStationJob = c => (Ownership.OnTrip(c) && HomeScope.InStation(c)) || Refuel.OnStationJob(c) || Upkeep.OnStationJob(c) || Empties.OnStationJob(c);
            // A known sub repair that can't be worked on now (waiting for the pumps, shut in for a fire) doesn't hold the station's.
            HomeScope.RepairWorkable = i => !DamageControl.WaitsForPumps(i) && !FireSafety.ShutIn(i.CurrentHull);
            Awareness.CareThreshold = c => Patients.CareThreshold(null, null, c);
            // Neurotrauma's serious signs too: an organ failing at full vitality is a patient the crew should know about.
            Awareness.NeedsCare = c => MedicalKnowledge.NeedsCare(c) || Triage.Serious(c);
            // The passengers and our station's dwellers (<Passengers dwellers>) as patients the crew knows about (a dweller
            // unless "none"); with <Passengers dispatch="false"> the passengers as before 2.20.7 (only who sees them), and
            // people for the air unless "none".
            Awareness.CaredPatient = c => Patients.KindOf(c) == PatientKind.Dweller ? Passengers.Reported(c) : Passengers.Settings.Dispatch && Patients.KnownOutsider(c);
            Awareness.CountDwellers = () => Passengers.Settings.Dwellers != DwellerCare.None;
            Speech.Replaced = Kills.Replaces;
        }
    }
}
