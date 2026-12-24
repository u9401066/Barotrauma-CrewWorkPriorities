// What the test harness reads and sets in Work's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Fabrication
    {
        /// <summary>
        /// Another planner's batch or salvage run has this item on its list (2.20.7: the empties' recycling reserves its
        /// materials the same way): a bot's live <see cref="AIObjectiveFabricate"/> with it among its ingredients, or an
        /// <see cref="AIObjectiveSalvage"/> taking it to the deconstructor.
        /// </summary>
        internal static bool Claimed(Item item) => item != null && ClaimedItems().Contains(item);
    }
}
