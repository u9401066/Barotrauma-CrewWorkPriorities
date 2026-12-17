// contract 2.22.3 C0 (SPEC-2.22.3 §3.5), frozen; owner after C0: K2 (stub here). The server half of the settings sync
// through LuaCs's networking (reflection, the 2-parameter receive delegate): cwp.cfg.get and cwp.cfg.set bound at load and at
// every round start (idempotent, like ListenFabSel), state pages to the subscribers only, results to the sender. The server
// code goes under #if SERVER; the entry point is neutral so the plugin can call it on every side. Ref R31: LuaCs 1.0.125
// NetworkingService; Ref R32: Neurotrauma's NT.ConfigUpdate/NT.ConfigRequest (idea only).
namespace CrewWorkPriorities
{
    /// <summary>The settings sync's server side (2.22.3 §3.5): binds the receives, answers reads, takes the owner's writes.</summary>
    internal static partial class Compat
    {
        /// <summary>
        /// Binds cwp.cfg.get and cwp.cfg.set on the server (once a load and again every round start; nothing on a client or in
        /// single player). C0 stub: nothing yet (K2).
        /// </summary>
        internal static void BindSettings()
        {
#if SERVER
            // K2: reflection bind, subscribers, get/set handling, the Bindings entry and the [CWP 相容] line.
#endif
        }
    }
}
