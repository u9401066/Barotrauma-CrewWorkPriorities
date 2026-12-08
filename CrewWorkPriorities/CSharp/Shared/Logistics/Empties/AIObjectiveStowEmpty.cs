using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Carries one empty (or the full one coming back) to the container its plan names: vanilla's move (fetch it, walk
    /// there, put it in), as a type of its own so that vanilla's one-objective-per-type rule never drops another feature's
    /// move for it (tidying, reshelving, the floor sweep), nor the reverse. What doesn't go in stays on the bot (judged
    /// when the trip ends), never dropped where it stands.
    /// </summary>
    internal sealed class AIObjectiveStowEmpty : AIObjectiveMoveItem
    {
        public override Identifier Identifier { get; set; } = "cwp stow empty".ToIdentifier();

        public AIObjectiveStowEmpty(Character character, Item item, AIObjectiveManager objectiveManager, ItemContainer to)
            : base(character, item, objectiveManager, null, to)
        {
            TakeWholeStack = true;
            DropIfFails = false;
            Equip = false;
        }
    }
}
