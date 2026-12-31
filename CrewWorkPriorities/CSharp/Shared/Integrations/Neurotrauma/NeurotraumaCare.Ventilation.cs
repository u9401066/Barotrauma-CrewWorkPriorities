using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Recognize an NT bag separately from ordinary consumables. The bag itself resets after each use.</summary>
    internal static partial class NeurotraumaCare
    {
        /// <summary>Empty bags and other gases do not count as oxygen. Natural recovery happens outside this same call.</summary>
        internal readonly struct Ventilation
        {
            internal readonly bool IsBag;
            private readonly Item bottle;
            private readonly float gas, oxygen;

            internal Ventilation(Item item, Character patient)
            {
                this = default;
                if (!Present || item.Prefab.Identifier != "bvm") { return; }
                IsBag = true;
                var tank = item.OwnInventory?.GetItemAt(0);
                if (tank?.Prefab == null || tank.Condition <= 0f ||
                    (tank.Prefab.Identifier != "oxygentank" && tank.Prefab.Identifier != "oxygenitetank")) { return; }
                bottle = tank;
                gas = tank.Condition;
                oxygen = patient.Oxygen;
            }

            internal bool Supplied(Character patient) =>
                bottle != null && (patient.Oxygen > oxygen || (!bottle.Removed && bottle.Condition < gas));
        }
    }
}
