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
            Awareness.CareThreshold = c => Patients.CareThreshold(null, null, c);
            // Neurotrauma's serious signs too: an organ failing at full vitality is a patient the crew should know about.
            Awareness.NeedsCare = c => MedicalKnowledge.NeedsCare(c) || Triage.Serious(c);
            Speech.Replaced = Kills.Replaces;
        }
    }
}
