// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.4). Owner after fan-out: K2 (turns it on). Called by Analyzers.Check.
using Microsoft.CodeAnalysis;
using System.Collections.Generic;

namespace CwpInspect
{
    /// <summary>
    /// CWP101 (2.22.4): no literal dwell or timeout number in a MachineSpec Builder call outside Domain/Machines/Hysteresis.cs,
    /// CasualtyMachine.cs and named consts (the catalog's factories read named parameters). C0: off (registered, checks nothing).
    /// </summary>
    internal static class Cwp101
    {
        /// <summary>The rule runs (K2 sets it true with the rule's body).</summary>
        public const bool On = false;

        /// <summary>Adds one problem per literal found to <paramref name="problems"/>; returns the Builder calls looked at. C0: 0.</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems) => 0;
    }
}
