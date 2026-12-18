namespace CrewWorkPriorities
{
    /// <summary>
    /// Enhanced Armaments (workshop 2764968387, 1.46; 2.22.2 §24.3): its medical pack is data (Integrations/EnhancedArmaments/
    /// medical.xml); in code only its items' roles (armour, weapons, ammunition) from their definitions, for the boarding
    /// party and salvage (§20.1, §23).
    /// </summary>
    internal sealed class EnhancedArmaments : CodeAdapter
    {
        /// <summary>
        /// The package name as its content package reports it (integration.xml packages=); 2.22.7 (D-7.19, R26): the live
        /// check's outer-armour sweep reads it here instead of a literal outside Integrations/.
        /// </summary>
        internal const string PackageName = "Enhanced Armaments";

        /// <summary>Wraps the data adapter.</summary>
        public EnhancedArmaments(DataAdapter data) : base(data) { }

        /// <summary>The items' roles.</summary>
        public override void Declare(Facts facts) => DeclareRoles(facts, OwnItems());
    }
}
