// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.4). Owner after fan-out: K2 (turns it on). Called by Analyzers.Check.
using Microsoft.CodeAnalysis;
using System.Collections.Generic;

namespace CwpInspect
{
    /// <summary>
    /// CWP103 (2.22.4): every <c>new Tracked&lt;…&gt;</c> passes a spec built by a MachineCatalog factory (no ad-hoc spec
    /// escapes the machine checker). C0: off (registered, checks nothing).
    /// </summary>
    internal static class Cwp103
    {
        /// <summary>The rule runs (K2 sets it true with the rule's body).</summary>
        public const bool On = false;

        /// <summary>Adds one problem per ad-hoc spec to <paramref name="problems"/>; returns the Tracked creations looked at. C0: 0.</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems) => 0;
    }
}
