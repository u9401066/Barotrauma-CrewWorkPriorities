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

            // New settings: the bots' work is planned again from the start.
            Config.Loaded = TaskSpawner.Reset;

            // Once a second, from the new situation; the fire teams go by what damage control just worked out, and the
            // damage-control jobs by both (the fire teams read last second's jobs).
            WorldState.Refreshed = () =>
            {
                DamageControl.Refresh();
                FireFighting.Refresh();
                Dispatch.Refresh();
            };

            WorldState.StaysHostile = Husks.StaysHostile;
            Awareness.CareThreshold = c => Patients.CareThreshold(null, null, c);
            Awareness.NeedsCare = MedicalKnowledge.NeedsCare;
            Speech.Replaced = Kills.Replaces;
        }
    }
}
