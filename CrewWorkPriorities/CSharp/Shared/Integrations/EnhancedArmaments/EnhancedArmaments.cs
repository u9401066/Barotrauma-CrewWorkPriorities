namespace CrewWorkPriorities
{
    /// <summary>
    /// Enhanced Armaments (workshop 2764968387, 1.46; 2.22.2 §24.3): its medical pack is data (Integrations/EnhancedArmaments/
    /// medical.xml); in code only its items' roles (armour, weapons, ammunition) from their definitions, for the boarding
    /// party and salvage (§20.1, §23).
    /// </summary>
    internal sealed class EnhancedArmaments : CodeAdapter
    {
        /// <summary>Wraps the data adapter.</summary>
        public EnhancedArmaments(DataAdapter data) : base(data) { }

        /// <summary>The items' roles.</summary>
        public override void Declare(Facts facts) => DeclareRoles(facts, OwnItems());
    }
}
