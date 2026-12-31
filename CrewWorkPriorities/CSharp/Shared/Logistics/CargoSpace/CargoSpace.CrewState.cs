namespace CrewWorkPriorities
{
    /// <summary>One crew's stop at a trading outpost.</summary>
    internal static partial class CargoSpace
    {
        /// <summary>The crew now served.</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>A new round and a new docking both require fresh consent.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 227;
            public double next;
            public Stay visit;
        }
    }
}
