// What the test harness reads and sets in Foundation's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class HomeFacts
    {
        /// <summary>
        /// The kind of a component type chain given by name (a type and its base types, most derived first): 2 a pen type, 1 a
        /// resident machine type, 0 neither. For the dev checks, which can't build Home &amp; Harbor's types.
        /// </summary>
        public static byte KindOfChain(IReadOnlyList<string> typeNames)
        {
            if (typeNames == null) { return 0; }
            byte kind = 0;
            for (int i = 0; i < typeNames.Count; i++)
            {
                if (penTypes.Contains(typeNames[i])) { return 2; }
                if (machineTypes.Contains(typeNames[i])) { kind = 1; }
            }
            return kind;
        }
    }
}
