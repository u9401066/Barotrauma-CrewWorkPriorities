using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="MedicalKnowledge"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 114;
            public readonly Dictionary<Identifier, int> obtainRanks = new Dictionary<Identifier, int>();
            public double obtainAt = double.NegativeInfinity;
            public (Character User, CharacterHealth Health, Limb Limb, double At) asked;
            public int lookingUp;
            public readonly Dictionary<(CharacterHealth, int, Character), (double At, int Signature, List<Step> Steps)> stepCache = new Dictionary<(CharacterHealth, int, Character), (double, int, List<Step>)>();
            public readonly Dictionary<CharacterHealth, (double At, int Value)> signed = new Dictionary<CharacterHealth, (double, int)>();
            public readonly Dictionary<(Character, Identifier, Identifier), double> stepNoted = new Dictionary<(Character, Identifier, Identifier), double>();
            public readonly HashSet<(Character, Identifier)> stepped = new HashSet<(Character, Identifier)>();
            public readonly Dictionary<Character, double> leftoverSaid = new Dictionary<Character, double>();
            public readonly HashSet<(Character, Identifier)> added = new HashSet<(Character, Identifier)>();
            public readonly HashSet<(Character, Identifier)> dropped = new HashSet<(Character, Identifier)>();
            public readonly Dictionary<Character, (double At, bool Value)> cared = new Dictionary<Character, (double, bool)>();
        }
    }
}
