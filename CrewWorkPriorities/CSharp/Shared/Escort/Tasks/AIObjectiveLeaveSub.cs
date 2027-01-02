using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gets out of the sub the bot is in (ours, a wreck, a ruin) into the open water: walks to a way out (the one it is
    /// told to prefer, else the nearest to where it is heading), opens the door or hatch (the door itself or a switch
    /// next to it) and swims out through it. Vanilla only finds this way when the goal is within 5 m of the hull;
    /// farther out it plans a path it never finds and stands there ("沒法到那兒！"). An exit it can't use (no path in
    /// 90 s, not out 30 s after arriving, no access to the door) is dropped for the next. Completes once outside.
    /// </summary>
    internal sealed partial class AIObjectiveLeaveSub : AIObjective
    {
        private const double WalkLimit = 90.0;
        private const double OutLimit = 30.0;
        /// <summary>How long it waits for a linked airlock's inner door, and how often it looks for a way again.</summary>
        private const double InnerWait = 75.0;
        private const double InnerRetry = 3.0;
        /// <summary>With the outer door shut this long and the inner one still not open, it's cut (or help is called).</summary>
        private const double InnerCut = 20.0;
        private double innerSince = double.NaN;
        private double outerShutSince = double.NaN;
        private double outerOpenSince = double.NaN;
        /// <summary>The outer door still open this long with nobody shutting it: the leader is asked to.</summary>
        private const double OuterOpen = 30.0;
        private double innerNote;
        private double nextTry;

        public override Identifier Identifier { get; set; } = "cwp leave sub".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;
        public override bool ConcurrentObjectives => true;

        private const double LogInterval = 15.0;
        private static Dictionary<Character, (string Text, double At)> lastLog => Mine.lastLog;

        private static Dictionary<Character, double> heading => Mine.heading;

        /// <summary>On its way out of the sub it's in right now.</summary>
        internal static bool IsHeadingOut(Character c) => heading.TryGetValue(c, out double at) && GameClock.Now - at < 3.0;

        private readonly Func<Vector2> toward;
        private readonly Func<Hull> preferred;
        private readonly string purpose;
        private readonly HashSet<Hull> bad = new HashSet<Hull>();
        private Hull exitHull;
        private Gap exitGap;
        private double started;
        private double arrived = double.NaN;
        private ExitPress lastPress;
        /// <summary>
        /// Try another lever only after a successful press left the hatch shut for 1.5 s. An interlocked airlock wires every
        /// lever to both doors through its logic, and the nearest one opened the inner door and shut the outer one again
        /// (seven presses in a row on the K-01's upper hatch).
        /// </summary>
        private readonly HashSet<Item> wrongButtons = new HashSet<Item>();
        private AIObjectiveGoTo goTo;
        private bool finished;

        public Hull Exit => exitHull;

        private readonly Func<bool> needed;
        /// <summary>The same exits as in a try that just failed: which one it takes and drops is no news.</summary>
        private readonly bool again;

        /// <param name="needed">False once it has no reason to leave any more (the one it follows came back in).</param>
        public AIObjectiveLeaveSub(Character character, AIObjectiveManager objectiveManager, Func<Vector2> toward, Func<Hull> preferred, string purpose, Func<bool> needed = null, bool again = false)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.needed = needed;
            this.again = again;
            this.toward = toward;
            this.preferred = preferred;
            this.purpose = purpose;
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState()
        {
            if (!finished && IsOut() && !shutting && Travel.ShutBehind(character, exitHull, out _) == null) { Finish(true); }
            return finished && !Abandon;
        }

        private bool shutting;
        private double shutUntil;

        /// <summary>A teammate may have just used the same hatch. Retry a refused press without counting it against the lever.</summary>
        private void TryPress(Item button, double now) =>
            lastPress = new ExitPress(button.ID, now, DoorGate.Press(button, character, DoorWriter.Traversal));

        /// <summary>Someone's still in there and the outer door being open keeps the inner one shut: shuts it from outside.</summary>
        private bool ShutBehind(float deltaTime)
        {
            double now = GameClock.Now;
            if (shutting && now > shutUntil) { return false; }
            var button = Travel.ShutBehind(character, exitHull, out var outer);
            if (button == null || character.CurrentHull != null) { return false; }
            if (!shutting)
            {
                shutting = true;
                lastPress = default;
                shutUntil = now + 12.0;
                Escort.Log(character, $"裡面還有人 → 從外面關上 {outer.Item.Name}，讓裡面的門能打開", Color.LightBlue);
            }
            RemoveSubObjective(ref goTo);
            // Not on anyone coming out right now.
            if (Character.CharacterList.Any(c => c != character && !c.IsDead && Sides.IsCrew(c) && Vector2.DistanceSquared(c.WorldPosition, outer.Item.WorldPosition) < 200f * 200f))
            {
                SteeringManager.Reset();
                return true;
            }
            if (character.CanInteractWith(button, checkLinked: false))
            {
                SteeringManager.Reset();
                if (!lastPress.Waiting(now)) { TryPress(button, now); }
                return true;
            }
            Vector2 to = button.WorldPosition - character.WorldPosition;
            if (to.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to)); }
            return true;
        }

        /// <summary>
        /// Clear of the way out, not just halfway through it: there vanilla turns straight for its goal again and swims
        /// back in, over and over.
        /// </summary>
        private bool IsOut()
        {
            if (character.CurrentHull != null)
            {
                outSince = double.NaN;
                return false;
            }
            if (double.IsNaN(outSince)) { outSince = GameClock.Now; }
            // A ruin's porch is the ruin's but in no room, and turns a corner: out of the rooms for a while counts too.
            // Not "in no sub": vanilla sets that as soon as the head is through the hatch, and the bot swam straight back in.
            return exitGap == null || GameClock.Now - outSince > OutTime ||
                Vector2.DistanceSquared(character.WorldPosition, exitGap.WorldPosition) > ClearOf * ClearOf;
        }

        /// <summary>
        /// In the water but not clear of the way out yet (<see cref="IsOut"/>; at most <see cref="OutTime"/>), or shutting it for those still in
        /// there (<see cref="ShutBehind"/>, 12 s). Whoever sent the bot out waits for this before it steers for its goal: a miner swam for the ore
        /// as soon as it was through the hatch, vanilla's way led back in, and it went from the airlock to a hatch it can't open and back, every
        /// 30 s without an end (the Typhon, 12-24).
        /// </summary>
        internal bool Clearing => !finished && exitGap != null && character.CurrentHull == null;

        private const float ClearOf = 220f;
        private const double OutTime = 4.0;
        private double outSince = double.NaN;

        private void Drop(string why)
        {
            if (!again) { Escort.Log(character, why, Color.Orange); }
            if (exitHull != null) { bad.Add(exitHull); }
            RemoveSubObjective(ref goTo);
            exitHull = null;
            exitGap = null;
            lastPress = default;
            wrongButtons.Clear();
            nextTry = 0.0;
            innerSince = outerShutSince = outerOpenSince = double.NaN;
            shutting = false;
        }

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (IsOut())
            {
                if (!ShutBehind(deltaTime)) { Finish(true); }
                return;
            }
            double now = GameClock.Now;
            heading[character] = now;
            if (character.CurrentHull != null && needed?.Invoke() == false)
            {
                Finish(true);
                return;
            }
            if (exitHull == null || exitHull.Removed || exitGap == null)
            {
                if (character.CurrentHull == null || !PickExit())
                {
                    if (!again) { Escort.Log(character, $"{Storage.HullName(character.CurrentHull)} 這艘船找不到能出去的出口", Color.Orange); }
                    Finish(false);
                    return;
                }
                started = now;
                arrived = double.NaN;
                // Bobbing in and out of a hatch it starts over each time: said once.
                string text = $"{purpose} → 從 {Storage.HullName(exitHull)}（{Escort.ExitKind(exitHull)}）出去{(exitHull == preferred?.Invoke() ? "，走同一個出口" : "")}";
                if (!again && (!lastLog.TryGetValue(character, out var last) || last.Text != text || now - last.At > LogInterval)) { Escort.Log(character, text); }
                lastLog[character] = (text, now);
            }
            // Not in the exit room any more (the inner door opened, or the water pushed it out): that time starts again.
            if (!double.IsNaN(arrived) && character.CurrentHull != null && character.CurrentHull != exitHull &&
                Vector2.DistanceSquared(character.WorldPosition, exitGap.WorldPosition) >= 160f * 160f)
            {
                arrived = double.NaN;
                started = now;
            }
            bool hasArrived = !double.IsNaN(arrived);
            if (hasArrived ? now - arrived > OutLimit : now - started > WalkLimit)
            {
                Drop(hasArrived ? $"在 {Storage.HullName(exitHull)} {OutLimit:0} 秒還出不去 → 換一個出口" : $"{WalkLimit:0} 秒還走不到 {Storage.HullName(exitHull)} → 換一個出口");
                return;
            }
            var gap = exitGap;
            bool atGap = Vector2.DistanceSquared(character.WorldPosition, gap.WorldPosition) < 160f * 160f;
            if (character.CurrentHull != null && character.CurrentHull != exitHull && !atGap)
            {
                var hull = exitHull;
                if (now < nextTry)
                {
                    SteeringManager.Reset();
                    return;
                }
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 60f)
                    {
                        AllowGoingOutside = true,
                        SpeakIfFails = false,
                        DebugLogWhenFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () =>
                    {
                        if (AwaitInner(hull)) { RemoveSubObjective(ref goTo); }
                        else { Drop($"走不到 {Storage.HullName(hull)} → 換一個出口"); }
                    });
                return;
            }
            // In the exit room: open the way and swim out through it.
            if (!hasArrived) { arrived = now; }
            var door = gap.ConnectedDoor;
            bool shut = door != null && !door.IsOpen && !door.IsBroken;
            // Out already, and the door shut behind it (it does that itself a metre out): on, not back to the button.
            bool behind = shut && character.CurrentHull == null;
            lastPress = lastPress.WhileShut(shut && !behind);
            if (shut && !behind)
            {
                if (character.CurrentHull == exitHull && Travel.WaitForOthers(character, exitHull))
                {
                    arrived = now;
                    RemoveSubObjective(ref goTo);
                    SteeringManager.Reset();
                    return;
                }
                // Check the door and both exit deadlines even while waiting for the gate.
                if (lastPress.Waiting(now)) { return; }
                var button = ExitButton(door);
                if (button == null && wrongButtons.Count > 0)
                {
                    // Every one tried: round again (the door may have been held shut by someone else meanwhile).
                    wrongButtons.Clear();
                    button = ExitButton(door);
                }
                if (button == null)
                {
                    Drop($"{Storage.HullName(exitHull)} 的 {door.Item.Name} 打不開（沒權限或沒有開關）→ 換一個出口");
                    return;
                }
                if (!character.CanInteractWith(button, checkLinked: false))
                {
                    var target = button;
                    TryAddSubObjective(ref goTo,
                        () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 40f)
                        {
                            SpeakIfFails = false,
                            DebugLogWhenFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () => RemoveSubObjective(ref goTo));
                    return;
                }
                RemoveSubObjective(ref goTo);
                if (lastPress.Unanswered(button.ID, now) && wrongButtons.Add(button) && ExitButton(door) is Item other)
                {
                    Escort.Log(character, $"按了 {button.Name} 但 {door.Item.Name} 沒開（大概是另一扇門的開關）→ 改按 {other.Name}", Color.LightBlue);
                    lastPress = default;
                    return;
                }
                TryPress(button, now);
                return;
            }
            wrongButtons.Clear();
            RemoveSubObjective(ref goTo);
            Vector2 outside = gap.WorldPosition + Outward(gap, exitHull) * 250f;
            if (behind || !HumanAIController.SteerThroughGap(gap, outside, deltaTime, -1f, false))
            {
                Vector2 direction = outside - character.WorldPosition;
                if (direction.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(direction)); }
            }
        }

        /// <summary>
        /// No way to a linked airlock because its inner door is shut: those in there (or outside) have the outer one open,
        /// and it opens once that is shut again. Waits for it, still on its way out (so the others wait too). One bot
        /// dropped the only exit 17 times like this and was left behind in a beacon.
        /// </summary>
        private bool AwaitInner(Hull hull)
        {
            if (WorldState.IsCrewSub(hull.Submarine) || !Travel.Linked(hull, character, out var outer, out bool innerShut) || !innerShut) { return false; }
            double now = GameClock.Now;
            if (double.IsNaN(innerSince)) { innerSince = now; }
            if (now - innerSince > InnerWait) { return false; }
            nextTry = now + InnerRetry;
            if (outer.IsOpen)
            {
                outerShutSince = double.NaN;
                if (double.IsNaN(outerOpenSince)) { outerOpenSince = now; }
                if (now - outerOpenSince > OuterOpen)
                {
                    Speech.Say(character, Talk.Help, Topic.Escort, $"{Storage.HullName(hull)}外面的門開著，裡面的門就不會開，我出不去！請從外面把 {outer.Item.Name} 關上！",
                        $"cwpouteropen{character.ID}", 45f, crew: true);
                }
            }
            else
            {
                outerOpenSince = double.NaN;
                if (double.IsNaN(outerShutSince)) { outerShutSince = now; }
            }
            bool stuck = now - outerShutSince > InnerCut;
            string why = null;
            var inner = Travel.InnerDoor(hull, character);
            if (stuck && inner != null && SelfRescue.CutThrough(character, HumanAIController, inner, out why)) { why = "正在切開"; }
            if (now >= innerNote)
            {
                innerNote = now + 20.0;
                Escort.Log(character, $"{Storage.HullName(hull)}是連動的氣閘，裡面的門關著 → 等它打開（外面的門{(outer.IsOpen ? "開著" : $"關了 {(double.IsNaN(outerShutSince) ? 0.0 : now - outerShutSince):0} 秒")}、" +
                    $"氣閘積水 {hull.WaterPercentage:0}%、裡門耐久 {inner?.Item.ConditionPercentage ?? 0f:0}%{(why == null ? "" : $"，{why}")}）", Color.Orange);
                if (stuck && why != "正在切開") { Speech.Say(character, Talk.Help, Topic.Escort, $"{Storage.HullName(hull)}裡面的門打不開，{why ?? "需要有人幫忙"}，我還在{Storage.HullName(character.CurrentHull)}！", $"cwpinnerdoor{character.ID}", 60f); }
            }
            return true;
        }

        private void Finish(bool success)
        {
            if (finished) { return; }
            finished = true;
            RemoveSubObjective(ref goTo);
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
