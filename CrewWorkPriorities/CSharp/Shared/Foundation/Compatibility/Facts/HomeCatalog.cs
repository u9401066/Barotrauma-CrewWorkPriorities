// 2.23.0 K1 (SPEC-2.23.0 §1): what can be bought and placed at our station, as an adapter reads it from the content. The home
// code asks here; no adapter: nothing is offered (Integrations/HomeAndHarbor reads the DLC's device catalog).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One thing a station catalog sells: what it costs, what research it needs and how many may be placed.</summary>
    internal sealed class HomeOffer
    {
        /// <summary>What is placed.</summary>
        public ItemPrefab Item;
        /// <summary>Marks.</summary>
        public int Cost;
        /// <summary>Materials taken from the buyer (an item's identifier or a tag, and how many).</summary>
        public readonly List<(Identifier What, int Amount)> Materials = new List<(Identifier, int)>();
        /// <summary>The research it needs (empty: none).</summary>
        public Identifier Research;
        /// <summary>The most a station may have (-1: no limit).</summary>
        public int MaxPerOutpost = -1;
        /// <summary>The most one module may have (-1: no limit).</summary>
        public int MaxPerModule = -1;
    }

    /// <summary>The station catalogs' offers, declared by an adapter; empty without one.</summary>
    internal static class HomeCatalog
    {
        /// <summary>The adapter's reader of every offer (null: no catalog in this content).</summary>
        private static Func<List<HomeOffer>> read;
        /// <summary>The adapter's answer whether a research is finished (null: unknown, taken as finished).</summary>
        private static Func<Identifier, bool> finished;
        /// <summary>A research's name in the server's language (null: its identifier).</summary>
        private static Func<Identifier, string> nameOf;
        /// <summary>The offers once read (the content doesn't change while the game runs).</summary>
        private static List<HomeOffer> offers;

        /// <summary>Declares the reader, the research question and the research names (the adapter, once per load).</summary>
        internal static void Declare(Func<List<HomeOffer>> reader, Func<Identifier, bool> researched, Func<Identifier, string> name)
        {
            read = reader;
            finished = researched;
            nameOf = name;
            offers = null;
        }

        /// <summary>There is a catalog.</summary>
        internal static bool Any => Offers.Count > 0;

        /// <summary>Every offer (read on first use; a reader that fails is asked no more).</summary>
        internal static IReadOnlyList<HomeOffer> Offers
        {
            get
            {
                if (offers != null) { return offers; }
                if (read == null) { return Array.Empty<HomeOffer>(); }
                try { offers = read() ?? new List<HomeOffer>(); }
                catch (Exception e)
                {
                    ModLog.Error("HomeCatalog.Offers", e);
                    offers = new List<HomeOffer>();
                }
                return offers;
            }
        }

        /// <summary>The research is finished, or none is needed, or nobody can tell.</summary>
        internal static bool Researched(Identifier research)
        {
            if (research.IsEmpty || finished == null) { return true; }
            try { return finished(research); }
            catch (Exception e)
            {
                ModLog.Error("HomeCatalog.Researched", e);
                return true;
            }
        }

        /// <summary>The research's name.</summary>
        internal static string ResearchName(Identifier research)
        {
            string name = null;
            try { name = nameOf?.Invoke(research); }
            catch (Exception e) { ModLog.Error("HomeCatalog.ResearchName", e); }
            return string.IsNullOrEmpty(name) ? research.Value : name;
        }

        /// <summary>Forgets the adapter's declaration and the offers.</summary>
        internal static void Clear()
        {
            read = null;
            finished = null;
            nameOf = null;
            offers = null;
        }
    }
}
