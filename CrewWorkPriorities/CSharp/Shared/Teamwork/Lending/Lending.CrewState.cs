using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Lending"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Lending
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 106;
            public readonly Dictionary<(Character Bot, string Key), LoanJob> loanJobs = new Dictionary<(Character, string), LoanJob>();
            public readonly Dictionary<string, int> keyIds = new Dictionary<string, int>();
            public Character fitsLender;
            public LoanJob fitsJob;
            public readonly Dictionary<(Character Bot, string Key), Loan> loans = new Dictionary<(Character, string), Loan>();
            public readonly Dictionary<(Character Bot, string Key), double> refused = new Dictionary<(Character, string), double>();
            public readonly Dictionary<(Character Bot, string Key), double> asked = new Dictionary<(Character, string), double>();
            public readonly Dictionary<(Character Bot, string Key), double> nextRestock = new Dictionary<(Character, string), double>();
            public int lent;
            public int failed;
            public double nextUpdate;
            public WelderLoan welder;
            public double nextWelderAsk;
        }
    }
}
