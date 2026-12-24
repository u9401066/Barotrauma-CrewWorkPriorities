// 2.23.0 K4 (SPEC-2.23.0 §4). Vanilla's AIObjectiveMoveItem and AIObjectiveContainItem carry one item (or one stack) per trip and
// drop it on a failed contain (Ref R96), so the walk between the pieces is this objective's own; the fetch of the crate is
// vanilla's AIObjectiveGetItem with Equip (both hands), the walks are its AIObjectiveGoTo. A character with a crate climbs and
// opens doors as with free hands: the ladder and the door buttons ask for working hands, not empty ones (Ref R243).
using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One run of a haul (<see cref="BulkHaul"/>): fetch the crate, fill it on one round (the nearest piece next), carry it to the
    /// exit, unload it piece by piece, go again while pieces are left, and take the crate back. It keeps nothing of its own but
    /// its walks: where the haul stands is in the haul, so another bot (or a resident) goes on from there.
    /// </summary>
    internal sealed class AIObjectiveBulkHaul : AIObjective
    {
        /// <summary>Walks to one place that end without reaching it.</summary>
        private const int MaxApproaches = 3;

        /// <summary>Vanilla's name for the objective type.</summary>
        public override Identifier Identifier { get; set; } = "cwp bulk haul".ToIdentifier();
        /// <summary>Our station is a friendly sub as far as vanilla's checks go.</summary>
        public override bool AllowInFriendlySubs => true;
        /// <summary>Vanilla mustn't take the crate out of its hands.</summary>
        public override bool AllowAutomaticItemUnequipping => false;
        /// <summary>The step is asked again on the way, so a walk ends as soon as the thing is within reach.</summary>
        public override bool ConcurrentObjectives => true;
        /// <summary>A crate takes both hands.</summary>
        public override bool RequireBothHandsAvailable => true;

        /// <summary>The haul it works on.</summary>
        internal readonly BulkHaul.Haul Haul;
        /// <summary>The haul is over with this run (the crate back in its place, or given up).</summary>
        public bool Finished { get; private set; }
        /// <summary>Why it failed (null: it didn't).</summary>
        public string Failure { get; private set; }
        /// <summary>Since when it hasn't been the bot's current work with the crate in hand (NaN: it is).</summary>
        public double AwaySince = double.NaN;

        /// <summary>The bot is on it now.</summary>
        public bool Working => objectiveManager.CurrentObjective == this;

        /// <summary>2.26.2: a resident's part: the crate filled and set down at the dock; somebody of the crew takes it over.</summary>
        private readonly bool toDock;
        private AIObjectiveGetItem getCrate;
        private AIObjectiveGoTo goTo;
        private ISpatialEntity goal;
        private int approaches;
        private double nextHandle, nextLook;
        private Item piece;

        /// <summary>A run of <paramref name="haul"/> for one bot; <paramref name="toDock"/>: only as far as the dock.</summary>
        public AIObjectiveBulkHaul(Character character, AIObjectiveManager objectiveManager, BulkHaul.Haul haul, bool toDock = false) : base(character, objectiveManager, 1f)
        {
            this.toDock = toDock;
            AbandonWhenCannotCompleteSubObjectives = false;
            Haul = haul;
        }

        /// <summary>The priority CWP's work rules give it (the trip table); vanilla's own disallow rule first.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        /// <summary>Done when this run is.</summary>
        public override bool CheckObjectiveState() => IsCompleted;

        /// <summary>The next step, read from where the haul stands.</summary>
        public override void Act(float deltaTime)
        {
            var h = Haul;
            if (h.Over || h.Crate == null || h.Crate.Removed) { Finish("箱子不見了"); return; }
            if (toDock)
            {
                ToDock();
                return;
            }
            if (!h.Returning && BulkHaul.NeedsStart(h))
            {
                if (Reach(h.Machine.Item, h.Machine.Item) && BulkHaul.StartWhole(h, character) is string wait) { AwaitMachine(wait); }
                return;
            }
            bool held = character.HeldItems.Contains(h.Crate);
            var next = Next();
            if (h.Returning ? BulkHaul.PutsBackInto(h) == null : next == null && h.Load.Count == 0 && !BulkHaul.More(h))
            {
                Back(held);
                return;
            }
            if (!held)
            {
                FetchCrate();
                return;
            }
            RemoveSubObjective(ref getCrate);
            if (next != null) { Gather(next); }
            else { Unload(); }
        }

        /// <summary>2.26.2: the station's part of a haul that goes aboard: the crate, the pieces, then down at the dock, clear of its doors.</summary>
        private void ToDock()
        {
            if (Haul.Returning || BulkHaul.DockRoom() is not Hull dock) { IsCompleted = true; return; }
            bool held = character.HeldItems.Contains(Haul.Crate);
            var next = Next();
            if (!held)
            {
                if (next == null && Haul.Load.Count == 0) { IsCompleted = true; return; }
                FetchCrate();
                return;
            }
            RemoveSubObjective(ref getCrate);
            if (next != null) { Gather(next); return; }
            goal ??= BulkHaul.SpotNear(dock, dock.WorldPosition);
            if ((character.CurrentHull != dock || Microsoft.Xna.Framework.Vector2.Distance(character.WorldPosition, goal.WorldPosition) > 150f) && !Reach(goal, null)) { return; }
            Haul.Delivering = Haul.Load.Count > 0;
            Haul.ProgressAt = GameClock.Now;
            BulkHaul.PutDown(Haul, character);
            IsCompleted = true;
        }

        /// <summary>The piece it goes for (asked again once a second and after each piece, not every frame); null while it delivers.</summary>
        private Item Next()
        {
            if (Haul.Delivering || Haul.Returning) { return null; }
            // R20 instance: this run's look at what is left
            if (GameClock.Now < nextLook && (piece == null || Haul.Left.Contains(piece))) { return piece; }
            nextLook = GameClock.Now + 1.0;
            return piece = BulkHaul.NextPiece(Haul, character);
        }

        /// <summary>Vanilla's fetch into both hands (what they held goes into the pockets; the haul's test asked for room).</summary>
        private void FetchCrate()
        {
            if (Haul.Crate.GetRootInventoryOwner() is Character other && other != character) { Finish($"{other.Name} 拿走了箱子"); return; }
            Stop();
            TryAddSubObjective(ref getCrate,
                () => new AIObjectiveGetItem(character, Haul.Crate, objectiveManager, equip: true) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false },
                onCompleted: () => { RemoveSubObjective(ref getCrate); Haul.ProgressAt = GameClock.Now; },
                onAbandon: () => { RemoveSubObjective(ref getCrate); Fail($"拿不到 {Haul.Crate.Name}", Haul.Crate); });
        }

        /// <summary>To the next piece (or the cabinet it is in), then into the crate.</summary>
        private void Gather(Item piece)
        {
            var at = piece.RootContainer ?? piece;
            if (!Reach(at, at)) { return; }
            if (!Pace()) { return; }
            // Reach alone doesn't ask for a cabinet's ID card.
            if (!piece.HasAccess(character)) { BulkHaul.Leave(Haul, piece, "櫃子打不開"); }
            else if (Haul.Box.Inventory.TryPutItem(piece, character)) { BulkHaul.Loaded(Haul, piece); }
            else { BulkHaul.Leave(Haul, piece, "放不進箱子"); }
            nextLook = 0;
        }

        /// <summary>To the exit, then piece by piece out of the crate.</summary>
        private void Unload()
        {
            nextLook = 0;
            if (Haul.Returning)
            {
                if (Reach(Haul.Source, Haul.Source) && Pace()) { BulkHaul.PutBackOne(Haul, character, BulkHaul.PutsBackInto(Haul)); }
                return;
            }
            Haul.Delivering = true;
            var to = Haul.To?.Item;
            if (to == null || to.Removed) { Fail("要放的地方不見了", null); return; }
            if (!BulkHaul.Holds(Haul))
            {
                // Emptied, or someone took the rest out: the next load (or the way back) from here.
                BulkHaul.Emptied(Haul);
                return;
            }
            if (!Reach(to, to)) { return; }
            if (!Pace()) { return; }
            if (Haul.Machine != null) { FeedMachine(); }
            else if (!BulkHaul.PutOne(Haul, character)) { BulkHaul.GiveUp(Haul, "剩下的沒有地方放", GameClock.Now); }
        }

        /// <summary>One step at the deconstructor; while it needs longer the crate is put down beside it and somebody comes back.</summary>
        private void FeedMachine()
        {
            switch (BulkHaul.Feed(Haul, character, out string why))
            {
                case BulkHaul.Fed.Done:
                    BulkHaul.Emptied(Haul);
                    break;
                case BulkHaul.Fed.Later:
                    AwaitMachine(why);
                    break;
                case BulkHaul.Fed.Stay:
                    Haul.ProgressAt = GameClock.Now;
                    break;
            }
        }

        /// <summary>The crate down beside the machine, this run over; the haul goes on once the machine can.</summary>
        private void AwaitMachine(string why)
        {
            Haul.AwaitsMachine = true;
            if (Haul.Crate.GetRootInventoryOwner() == character) { BulkHaul.PutDown(Haul, character); }
            Journal.Note("回收", $"{character.Name} 把箱子放在 {Haul.Machine.Item.Name} 旁邊（{why}；箱裡還有 {Haul.Load.Count} 件），可以放的時候再回來");
            IsCompleted = true;
        }

        /// <summary>
        /// Nothing left to carry (or given up): the crate back into what it stood in, else down where it lay; one that somebody put
        /// down on the way is fetched again first, unless it is back already.
        /// </summary>
        private void Back(bool held)
        {
            if (!held)
            {
                if (BulkHaul.CrateBack(Haul)) { Finish(Haul.GaveUp); }
                else { FetchCrate(); }
                return;
            }
            RemoveSubObjective(ref getCrate);
            if (BulkHaul.HomeShelf(Haul) is Item home)
            {
                if (!Reach(home, home)) { return; }
                if (!home.OwnInventory.TryPutItem(Haul.Crate, character)) { BulkHaul.PutDown(Haul, character); }
                Finish(Haul.GaveUp);
                return;
            }
            goal ??= BulkHaul.SpotNear(Haul.CrateRoom ?? character.CurrentHull, Haul.CrateAt);
            if (character.CurrentHull != Haul.CrateRoom || Microsoft.Xna.Framework.Vector2.Distance(character.WorldPosition, goal.WorldPosition) > 150f)
            {
                if (!Reach(goal, null)) { return; }
            }
            BulkHaul.PutDown(Haul, character);
            Finish(Haul.GaveUp);
        }

        /// <summary>
        /// True once <paramref name="thing"/> is within reach (null: a spot, true only when no way leads there); a walk is started otherwise. A place
        /// that can't be reached costs the piece, or ends the run when it is the exit.
        /// </summary>
        private bool Reach(ISpatialEntity target, Item thing)
        {
            if (thing != null && character.CanInteractWith(thing, checkLinked: false))
            {
                Stop();
                approaches = 0;
                SteeringManager.Reset();
                return true;
            }
            if (goTo != null && goTo.Target != target) { Stop(); approaches = 0; }
            if (approaches > MaxApproaches) { Unreached(thing); return thing == null; }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false,
                        DebugLogWhenFails = false,
                    };
                },
                onCompleted: () => { RemoveSubObjective(ref goTo); Haul.ProgressAt = GameClock.Now; },
                onAbandon: () => { RemoveSubObjective(ref goTo); approaches = MaxApproaches + 1; });
            return false;
        }

        /// <summary>The walk to a place gave up.</summary>
        private void Unreached(Item thing)
        {
            approaches = 0;
            if (thing == null) { return; }
            if (Haul.Returning && thing == Haul.Source && Haul.Delivering) { Haul.Delivering = false; return; }
            if (thing == Haul.To?.Item || thing == Haul.CrateHome)
            {
                if (thing == Haul.CrateHome) { Haul.CrateHome = null; return; }
                Fail($"走不到 {thing.Name}", thing);
                return;
            }
            foreach (var piece in Haul.Left.Where(i => i == thing || i.RootContainer == thing).ToList()) { BulkHaul.Leave(Haul, piece, "走不到"); }
        }

        /// <summary>One piece every <see cref="BulkRules.HandleBulk"/> seconds.</summary>
        private bool Pace()
        {
            // R20 instance: this bot's hands
            if (GameClock.Now < nextHandle) { return false; }
            nextHandle = GameClock.Now + BulkRules.HandleBulk;
            return true;
        }

        /// <summary>The walk under way ends.</summary>
        private void Stop() => RemoveSubObjective(ref goTo);

        /// <summary>The haul is over (<paramref name="failure"/> null: done).</summary>
        private void Finish(string failure)
        {
            if (IsCompleted) { return; }
            Finished = true;
            Failure = failure;
            IsCompleted = true;
        }

        /// <summary>This run failed; the haul waits for another bot.</summary>
        private void Fail(string why, Item at)
        {
            Failure = why;
            if (at != null) { Storage.MarkUnreachable(character, at); }
            Abandon = true;
        }

        /// <summary>Vanilla's reset (when it is selected again): the walks start over, the haul stays as it is.</summary>
        public override void Reset()
        {
            base.Reset();
            getCrate = null;
            goTo = null;
            goal = null;
            approaches = 0;
            nextLook = 0;
        }
    }
}
