// 2.23.0 K5 (SPEC-2.23.0 §5): the switches of what the player decides. <Purchase> and <Consent> are sections of their own
// features; the wiring help is a Feature on <HomeFixes>, off by default (the owner's to turn on).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes wiring&gt; (2.23.0 K5).</summary>
    internal static partial class Fixes
    {
        /// <summary>wiring (Feature, default OFF; applies at once): a new device without any wire in our station is wired to the nearest junction box.</summary>
        public static readonly Switch HomeWiring = Add("HomeFixes", "wiring", false, "新裝置幫忙接電");
    }
}
