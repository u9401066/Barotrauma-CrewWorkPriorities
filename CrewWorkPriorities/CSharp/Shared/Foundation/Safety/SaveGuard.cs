// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §11.2). Owner after fan-out: K1 (Ref R2 at the use site).
namespace CrewWorkPriorities
{
    /// <summary>
    /// Unknown items in the save and a backup before vanilla drops them (2.22.2 §11.2): at the first round start after a
    /// campaign load, items whose prefab is not loaded are counted by owner and the save is copied once. C0 stub: nothing.
    /// </summary>
    internal static class SaveGuard
    {
        /// <summary>The first round start after a load: scans and backs up. C0 stub: nothing.</summary>
        public static void RoundStarted() { }
    }
}
