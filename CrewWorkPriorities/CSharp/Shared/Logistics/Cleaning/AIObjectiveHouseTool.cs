// 2.23.0 K3 (SPEC-2.23.0 §3): the steps cleaning and burning a nest share: fetch that very tool, load it, walk into the room,
// aim and use it as a player would (the aim and fire inputs: vanilla then uses the tool itself, with its fuel), put it back.
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A household job done with one two-handed tool in one room: fetches the tool (and what goes into it) by name, walks in,
    /// works (<see cref="Work"/>) and brings the tool back to the cabinet it came from. A failure is kept in words
    /// (<see cref="Failure"/>) and abandons the objective; the lease's owner says it.
    /// </summary>
    internal abstract class AIObjectiveHouseTool : AIObjective
    {
        /// <summary>The load may cross the dock: our station is a friendly sub as far as vanilla's checks go.</summary>
        public override bool AllowInFriendlySubs => true;
        /// <summary>Vanilla mustn't put the tool away between the steps.</summary>
        public override bool AllowAutomaticItemUnequipping => false;
        /// <summary>The room is walked into at most this often before it counts as out of reach.</summary>
        private const int MaxWalks = 4;

        /// <summary>The room the work is in.</summary>
        public readonly Hull Room;
        /// <summary>The tool.</summary>
        public readonly Item Tool;
        /// <summary>What goes into the tool first (null: it is loaded).</summary>
        protected Item Load;
        /// <summary>A resident's own priority (0: the trip table's, the crew's jobs).</summary>
        public float OwnPriority;
        /// <summary>Why it gave up (null: it didn't).</summary>
        public string Failure { get; private set; }

        /// <summary>The cabinet the tool came from (null: it lay loose, or was in the bot's own pockets).</summary>
        private readonly ItemContainer home;
        private AIObjectiveGetItem getTool, getLoad;
        private AIObjectiveContainItem fill, stow;
        private AIObjectiveGoTo walk;
        private int walks;
        private bool returning;

        /// <summary>The job of <paramref name="character"/> in <paramref name="room"/> with <paramref name="tool"/>.</summary>
        protected AIObjectiveHouseTool(Character character, AIObjectiveManager objectiveManager, Hull room, Item tool, Item load)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Room = room;
            Tool = tool;
            Load = load;
            home = tool.Container?.GetComponent<ItemContainer>();
        }

        /// <summary>The priority the trip table gives it, or a resident's own; vanilla's disallow rule first.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            else if (OwnPriority > 0f) { Priority = OwnPriority; }
            return Priority;
        }

        /// <summary>Completed only by <see cref="Finish"/>.</summary>
        public override bool CheckObjectiveState() => IsCompleted;

        /// <summary>Runs inside vanilla's AI update: an error gives the job up instead of breaking the bot's update.</summary>
        public override void Act(float deltaTime)
        {
            try { Do(deltaTime); }
            catch (Exception e)
            {
                ModLog.Error(GetType().Name, e);
                Fail("程式出錯");
            }
        }

        /// <summary>One frame: returning the tool, or the tool, its load, the room, the work, in that order.</summary>
        private void Do(float deltaTime)
        {
            if (returning)
            {
                Return();
                return;
            }
            if (Tool.Removed)
            {
                Fail("工具不見了");
                return;
            }
            if (Needless())
            {
                Finish();
                return;
            }
            if (!Loaded() && !FetchLoad()) { return; }
            if (!FetchTool() || !Fill()) { return; }
            if (character.CurrentHull != Room)
            {
                WalkIn();
                return;
            }
            walks = 0;
            Work(deltaTime);
        }

        /// <summary>The tool has what it works with.</summary>
        protected abstract bool Loaded();

        /// <summary>One frame of work in the room, with the loaded tool in hand.</summary>
        protected abstract void Work(float deltaTime);

        /// <summary>The work is no longer needed, wherever the bot is with it (the tool then goes back at once).</summary>
        protected virtual bool Needless() => false;

        /// <summary>Nothing left to load (null from <see cref="NextLoad"/>): by default the job gives up.</summary>
        protected virtual void RanOut() => Fail("沒有能裝的了");

        /// <summary>What the bot is still fetching for the tool (null: nothing, or it is in the tool).</summary>
        internal Item Pending => Load == null || Load.Removed || Load.Container == Tool ? null : Load;

        /// <summary>What to load next when the tool is empty (null: nothing left).</summary>
        protected virtual Item NextLoad() => null;

        /// <summary>The load in the bot's pockets (true: there), fetched by name.</summary>
        private bool FetchLoad()
        {
            if (Load == null || Load.Removed || Load.Condition <= 0f || Load.Container == Tool) { Load = NextLoad(); }
            if (Load == null)
            {
                RanOut();
                return false;
            }
            if (Load.IsOwnedBy(character)) { return true; }
            TryAddSubObjective(ref getLoad, () => Get(Load, equip: false), onCompleted: () => RemoveSubObjective(ref getLoad),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref getLoad);
                    Fail("拿不到要裝的東西");
                });
            return false;
        }

        /// <summary>The tool in the bot's hands (true: there).</summary>
        private bool FetchTool()
        {
            if (character.HasEquippedItem(Tool)) { return true; }
            if (Tool.GetRootInventoryOwner() is Character other && other != character)
            {
                Fail($"{Tool.Name} 被 {other.Name} 拿走了");
                return false;
            }
            TryAddSubObjective(ref getTool, () => Get(Tool, equip: true), onCompleted: () => RemoveSubObjective(ref getTool),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref getTool);
                    Fail($"拿不到 {Tool.Name}");
                });
            return false;
        }

        /// <summary>The load put into the tool (true: loaded).</summary>
        private bool Fill()
        {
            if (Loaded()) { return true; }
            if (Load == null || Tool.GetComponent<ItemContainer>() is not ItemContainer slot)
            {
                Fail($"{Tool.Name} 裝不了");
                return false;
            }
            TryAddSubObjective(ref fill, () => new AIObjectiveContainItem(character, Load, slot, objectiveManager) { RemoveExisting = true },
                onCompleted: () => RemoveSubObjective(ref fill),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref fill);
                    Fail($"裝不進 {Tool.Name}");
                });
            return false;
        }

        /// <summary>That very item (vanilla's one-item search never switches to another copy).</summary>
        private AIObjectiveGetItem Get(Item item, bool equip) =>
            new AIObjectiveGetItem(character, item, objectiveManager, equip: equip) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };

        /// <summary>Into the room.</summary>
        private void WalkIn()
        {
            if (walk == null && ++walks > MaxWalks)
            {
                Fail($"走不進 {Storage.HullName(Room)}");
                return;
            }
            TryAddSubObjective(ref walk, () => new AIObjectiveGoTo(Room, character, objectiveManager) { SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref walk),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref walk);
                    Fail($"走不到 {Storage.HullName(Room)}");
                });
        }

        /// <summary>
        /// Along the floor toward a point of the room, never out of it (false: at the wall or right under it, no nearer).
        /// </summary>
        protected bool StepToward(Vector2 worldPoint, float deltaTime)
        {
            float x = worldPoint.X - character.WorldPosition.X;
            var rect = Room.WorldRect;
            float side = MathF.Sign(x);
            float room = side > 0f ? rect.Right - 50f - character.WorldPosition.X : character.WorldPosition.X - rect.X - 50f;
            if (MathF.Abs(x) < 25f || room <= 0f) { return false; }
            SteeringManager.SteeringManual(deltaTime, new Vector2(side, 0f));
            return true;
        }

        /// <summary>The tool pointed at a point of the world.</summary>
        protected void Aim(Vector2 worldPoint)
        {
            character.CursorPosition = worldPoint;
            if (character.Submarine != null) { character.CursorPosition -= character.Submarine.Position; }
            if (Tool.RequireAimToUse) { character.SetInput(InputType.Aim, hit: false, held: true); }
        }

        /// <summary>The trigger held this frame (vanilla uses the tool itself: Character.Control).</summary>
        protected void Trigger() => character.SetInput(Tool.IsShootable ? InputType.Shoot : InputType.Use, hit: false, held: true);

        /// <summary>No wall or shut door between the bot's shoulder and the point; what <paramref name="allowed"/> is hit doesn't count.</summary>
        protected bool Sees(Vector2 worldPoint, Item allowed = null)
        {
            var offset = character.Submarine?.SimPosition ?? Vector2.Zero;
            var from = ConvertUnits.ToSimUnits(character.AnimController.AimSourceWorldPos) - offset;
            var to = ConvertUnits.ToSimUnits(worldPoint) - offset;
            var hit = Submarine.PickBody(from, to, collisionCategory: Physics.CollisionWall, ignoreSensors: true);
            return hit == null || (allowed != null && hit.UserData == allowed);
        }

        /// <summary>The work is done: the tool goes back, then the objective completes.</summary>
        protected void Finish()
        {
            returning = true;
            SteeringManager.Reset();
        }

        /// <summary>Gives up, with why (the bot's tidying, or the resident's helper, puts the tool away).</summary>
        protected void Fail(string why)
        {
            Failure ??= why;
            Abandon = true;
        }

        /// <summary>The tool back into the cabinet it came from; no cabinet, or it doesn't fit any more: the bot's tidying puts it away.</summary>
        private void Return()
        {
            if (home?.Item == null || home.Item.Removed || Tool.Removed || !Tool.IsOwnedBy(character) || KeepsTool)
            {
                PutDown();
                IsCompleted = true;
                return;
            }
            TryAddSubObjective(ref stow, () => new AIObjectiveContainItem(character, Tool, home, objectiveManager),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref stow);
                    IsCompleted = true;
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref stow);
                    PutDown();
                    IsCompleted = true;
                });
        }

        /// <summary>The bot goes on with the same tool at once (the next room): it isn't carried back in between.</summary>
        protected virtual bool KeepsTool => false;

        /// <summary>A resident has no tidying of ours: what it still holds of the job is put down where it stands (the floor sweep stows it).</summary>
        internal void PutDown()
        {
            if (OwnPriority <= 0f) { return; }
            if (!Tool.Removed && Tool.IsOwnedBy(character)) { Tool.Drop(character); }
            if (Load != null && !Load.Removed && Load.IsOwnedBy(character)) { Load.Drop(character); }
        }

        /// <summary>Vanilla's reset (selected again): the steps start over, what is in hand stays.</summary>
        public override void Reset()
        {
            base.Reset();
            getTool = getLoad = null;
            fill = stow = null;
            walk = null;
        }
    }
}
