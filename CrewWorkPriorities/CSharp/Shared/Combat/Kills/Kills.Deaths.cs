using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 M4 (SPEC-2.22.2 §4 M4): deaths are heard through vanilla's Character.OnDeath delegate (ds_all.cs 2002, invoked
    /// in Kill at 8691 @ v1.15.40.0) instead of a Harmony patch on Character.Kill. Every character is subscribed once: those
    /// alive at the first tick of the round, then new ones found by a scan once a second. A character that spawns and dies
    /// inside the same second is not heard (approximate, accepted by the spec: such a death had no kill line worth saying).
    /// </summary>
    internal static partial class Kills
    {
        /// <summary>How often the character list is scanned for new characters (s).</summary>
        private const double SubscribeEvery = 1.0;
        private static readonly HashSet<Character> subscribed = new HashSet<Character>();
        private static readonly Character.OnDeathHandler OnDeath = Died;
        private static double nextSubscribe;

        /// <summary>Characters subscribed this round (the 敵我、補丁與敵船 group reads it).</summary>
        internal static int Subscribed => subscribed.Count;

        /// <summary>Subscribes every character not yet subscribed, at most once a second; drops the removed ones.</summary>
        private static void Subscribe(double now)
        {
            if (!Cadence.Due(ref nextSubscribe, now, SubscribeEvery)) { return; }
            if (subscribed.Count > 0) { subscribed.RemoveWhere(c => c.Removed); }
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || subscribed.Contains(c)) { continue; }
                c.OnDeath += OnDeath;
                subscribed.Add(c);
            }
        }

        /// <summary>Round start: every subscription is taken back.</summary>
        private static void ResetDeaths()
        {
            foreach (var c in subscribed) { if (c != null) { c.OnDeath -= OnDeath; } }
            subscribed.Clear();
            nextSubscribe = 0;
        }
    }
}
