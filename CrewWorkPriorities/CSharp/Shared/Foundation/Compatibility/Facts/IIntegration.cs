// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1 (the adapters and the registries). The interface
// is frozen after C0 (members may be added with a default only by K1).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One adapter for one other mod (2.22.2 §24): how it is detected, the facts it declares about that mod's content, and its
    /// in-memory fixes. Core and feature code never name another mod; they ask the registries (lint R26).
    /// </summary>
    internal interface IIntegration
    {
        /// <summary>The switch name under &lt;Integrations&gt; and the folder's key ("haloweapons").</summary>
        string Key { get; }

        /// <summary>Whether the mod is enabled, by package name, Steam workshop id or DLC app id, with its version.</summary>
        Detection Detect();

        /// <summary>Declares the mod's facts (only when detected and its switch is on).</summary>
        void Declare(Facts facts);

        /// <summary>Its in-memory fixes, each with an id, a reason and a switch.</summary>
        IEnumerable<ContentFix> Fixes();
    }
}
