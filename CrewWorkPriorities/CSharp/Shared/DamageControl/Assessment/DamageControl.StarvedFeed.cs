// 2.22.8 (K3, SPEC-2.22.8 §3.8): what PowerFeed and the reactor's owner read from the starved-load diagnosis (2.22.3): the
// settled causes of this tick's starved loads (a cause counts once it held StarvedSettleCause seconds, as its line does), and
// per reactor whether a load it feeds is starved because the source is down or overloaded. Read-only: the diagnosis and its
// classification are unchanged.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One starved important load as PowerFeed sees it (a copy of this tick's diagnosis).</summary>
    internal readonly struct StarvedFact
    {
        /// <summary>The starved load.</summary>
        public readonly Item Load;
        /// <summary>Its cause (settled).</summary>
        public readonly StarvedCause Cause;
        /// <summary>The blocker named (BrokenLink, RelayOpen, a fuel generator or a broken reactor; null otherwise).</summary>
        public readonly Item Blocker;
        /// <summary>The reactor among the sources, or the dead one at the walk's end (null: none).</summary>
        public readonly Item Source;
        /// <summary>When the starved episode began.</summary>
        public readonly double Since;
        /// <summary>When the current cause was first found.</summary>
        public readonly double CauseSince;
        /// <summary>The cause's details (the [CWP 電力] line's words).</summary>
        public readonly string Detail;

        /// <summary>Builds a fact.</summary>
        public StarvedFact(Item load, StarvedCause cause, Item blocker, Item source, double since, double causeSince, string detail)
        {
            Load = load;
            Cause = cause;
            Blocker = blocker;
            Source = source;
            Since = since;
            CauseSince = causeSince;
            Detail = detail ?? "";
        }
    }

    /// <summary>2.22.8 (K3): the starved diagnosis for PowerFeed and the reactor's owner.</summary>
    internal static partial class DamageControl
    {
        /// <summary>The cause held long enough to be acted on (its line has been said): fresh this tick and settled.</summary>
        private static bool Settled(StarvedLoad load, double now) =>
            load.LastSeen == starvedTickAt && load.Cause != StarvedCause.None && load.Cause != StarvedCause.SwitchedOff && now - load.CauseSince >= StarvedSettleCause;

        /// <summary>
        /// 2.26.0: that this load is starved may be said and declared (Dispatch.AirRespond): its cause, "none found" too, has held as
        /// long as its own [CWP 電力] line waits, and the round's first seconds are over. On 12-23 the air need said "沒電（過載）"
        /// three times after one second of low voltage, and none was one. A load the diagnosis isn't looking at (its switch off, a
        /// decoration) has nothing to wait for.
        /// </summary>
        internal static bool StarvedSettled(Item item)
        {
            if (item == null || GameClock.Now - WorldState.RoundStart < StarvedSettleRound) { return false; }
            if (!StarvedFresh || !starvedSeen.ContainsKey(item)) { return true; }
            return starvedLoads.TryGetValue(item, out var load) && load.LastSeen == starvedTickAt && starvedTickAt - load.CauseSince >= StarvedSettleCause;
        }

        /// <summary>A load <paramref name="reactor"/> feeds is starved because the source is down (settled, this tick).</summary>
        internal static bool SourceDownAt(Item reactor) => CauseAt(reactor, StarvedCause.SourceDown);

        /// <summary>A load <paramref name="reactor"/> feeds is starved by an overload (settled, this tick).</summary>
        internal static bool OverloadAt(Item reactor) => CauseAt(reactor, StarvedCause.Overload);

        /// <summary>Some settled starved load names <paramref name="reactor"/> as its source with <paramref name="cause"/>.</summary>
        private static bool CauseAt(Item reactor, StarvedCause cause)
        {
            if (reactor == null || !StarvedFresh) { return false; }
            double now = GameClock.Now;
            foreach (var load in starvedLoads.Values)
            {
                if (load.Source == reactor && load.Cause == cause && Settled(load, now)) { return true; }
            }
            return false;
        }

        /// <summary>An Overload cause is live on any load (settled, this tick): no battery is charged then (A-8.8).</summary>
        internal static bool AnyOverload
        {
            get
            {
                if (!StarvedFresh) { return false; }
                double now = GameClock.Now;
                foreach (var load in starvedLoads.Values)
                {
                    if (load.Cause == StarvedCause.Overload && Settled(load, now)) { return true; }
                }
                return false;
            }
        }

        /// <summary>This tick's settled starved loads into <paramref name="into"/> (cleared first; a reused list: no allocation).</summary>
        internal static void StarvedFacts(List<StarvedFact> into)
        {
            into.Clear();
            if (!StarvedFresh) { return; }
            double now = GameClock.Now;
            foreach (var pair in starvedLoads)
            {
                var load = pair.Value;
                if (!Settled(load, now) || pair.Key.Removed) { continue; }
                into.Add(new StarvedFact(pair.Key, load.Cause, load.Blocker, load.Source, load.Since, load.CauseSince, load.Detail));
            }
        }
    }
}
