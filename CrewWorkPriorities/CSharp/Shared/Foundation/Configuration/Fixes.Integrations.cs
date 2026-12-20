// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24, §14). Frozen after C0 (integrator); K1 reads it (the adapters ask
// Fixes.AdapterOn(Key)). <Integrations> in priorities.xml (written by C0 with its note). An
// adapter's detection and its load line stay on.
namespace CrewWorkPriorities
{
    /// <summary>
    /// &lt;Integrations&gt; (2.22.2): one switch per mod adapter. Off: that adapter's new 2.22.2 facts and in-memory fixes are
    /// off; code moved into an adapter keeps its base behaviour under its existing switches.
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>neurotrauma: off = the adapter's extras only (affliction aliases); the core capabilities (surgery, blood types, fractures, organs, consciousness) are declared whenever Neurotrauma's assembly is loaded (2.22.10).</summary>
        public static readonly Switch IntegrationNeurotrauma = Add("Integrations", "neurotrauma", true, "Neurotrauma 轉接");
        /// <summary>enhancedarmaments: the Enhanced Armaments adapter's item roles (armour, weapons, ammunition).</summary>
        public static readonly Switch IntegrationEnhancedArmaments = Add("Integrations", "enhancedarmaments", true, "Enhanced Armaments 轉接");
        /// <summary>haloweapons: the HaloWeapons adapter (UNSC Hemostatic Foam used only on oneself; item roles).</summary>
        public static readonly Switch IntegrationHaloWeapons = Add("Integrations", "haloweapons", true, "HaloWeapons 轉接");
        /// <summary>deepseawarfare: the Deep sea Warfare adapter (its medical pack is moved data; nothing new yet).</summary>
        public static readonly Switch IntegrationDeepSeaWarfare = Add("Integrations", "deepseawarfare", true, "Deep sea Warfare 轉接");
        /// <summary>homeandharbor: the Home &amp; Harbor adapter (detection and report only in 2.22.2).</summary>
        public static readonly Switch IntegrationHomeAndHarbor = Add("Integrations", "homeandharbor", true, "Home & Harbor 轉接");
        /// <summary>enhancedimmersion: the Enhanced Immersion adapter (detection and report only in 2.22.2).</summary>
        public static readonly Switch IntegrationEnhancedImmersion = Add("Integrations", "enhancedimmersion", true, "Enhanced Immersion 轉接");
        /// <summary>globaldarkness: the Complete Global Darkness adapter (detection and report only in 2.22.2).</summary>
        public static readonly Switch IntegrationGlobalDarkness = Add("Integrations", "globaldarkness", true, "Global Darkness 轉接");

        /// <summary>The switch of an adapter by its key ("haloweapons") is on; true for a key that has no switch (a data-only adapter).</summary>
        public static bool AdapterOn(string key)
        {
            foreach (var s in All)
            {
                if (s.Section == "Integrations" && s.Attr == key) { return s.On; }
            }
            return true;
        }
    }
}
