using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Walks to the door's button (or the door itself) and presses it until the door is shut. 2.20.7: called away and
    /// picked again (vanilla resets an objective each time it is selected), a suit search under way on the way to the
    /// button is kept: in play a hatch's close job lost to repairs every few seconds, and each new search from where the
    /// bot then stood picked another suit (six picks in twenty seconds).
    /// </summary>
    internal sealed class AIObjectiveCloseDoor : AIObjective
    {
        private const int MaxPresses = 3;
        private const float PressInterval = 1.5f;
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp close door".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: press the button as soon as it's within reach, like a player.
        public override bool ConcurrentObjectives => true;
        /// <summary>
        /// A fire door's button in the compartment being shut in (a door with built-in buttons): that room is unsafe for
        /// managed bots (FireSafety.KeptOut), and vanilla's go-to would give up on it.
        /// </summary>
        public override bool IgnoreUnsafeHulls => button?.CurrentHull is Hull h && FireSafety.ShutIn(h);

        /// <summary>The button is in the flames' reach by now (with the margin DoorControl picks buttons by).</summary>
        private static bool InFlames(Item button) => FireSafety.InDanger(button.WorldPosition, FireSafety.Settings.Standoff / 2f, button.CurrentHull);

        public readonly Door Door;
        /// <summary>Why it was given up (null: it wasn't, or it's no longer needed).</summary>
        public string Failure { get; private set; }
        /// <summary>2.22.3 recheck (r4a-2): since when it has stood at the button waiting for the doorway (NaN: not waiting), for the live check.</summary>
        public double WaitingSince { get; private set; } = double.NaN;
        /// <summary>What it waits for at the button (Doorways' reason), for the live check.</summary>
        public string WaitingFor { get; private set; } = "";
        private readonly Hull dry;
        /// <summary>For other reasons than a flood (<see cref="Doorways"/>): whether it's still wanted, and how much.</summary>
        private readonly Func<bool> stillNeeded;
        private readonly Func<float> priority;
        /// <summary>The button picked when the job was given (one clear of the flames, for a fire), pressed rather than another.</summary>
        private readonly Item preferred;
        /// <summary>The door shuts in a fire (DoorControl.Fire).</summary>
        private readonly bool fire;
        /// <summary>2.22.3 recheck (r5a-1): for a pressure close, someone in the opening the door's push can't harm (not waited for); null: everyone is.</summary>
        private readonly Func<Character, bool> pushHarmless;
        /// <summary>
        /// 2.22.5 (C0; K2, SPEC-2.22.5 §3.3): the job opens the door (recovery's restore: identifier "cwp reopen door",
        /// done when the door is open, no doorway wait); false: it shuts it (every caller before 2.22.5). C0: stored only.
        /// </summary>
        public readonly bool Opens;
        private Item button;
        private AIObjectiveGoTo goTo;
        private int presses;
        private int approaches;
        private float pressTimer;

        public AIObjectiveCloseDoor(Character character, Door door, Hull dry, AIObjectiveManager objectiveManager,
            Func<bool> stillNeeded = null, Func<float> priority = null, Item button = null, bool fire = false, Func<Character, bool> pushHarmless = null,
            bool open = false)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Opens = open;
            Door = door;
            this.dry = dry;
            this.stillNeeded = stillNeeded;
            this.priority = priority;
            preferred = button;
            this.fire = fire;
            this.pushHarmless = pushHarmless;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Door.IsClosed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !(stillNeeded?.Invoke() ?? ((DamageControl.Active || DamageControl.StationWet) && DoorControl.NeedsClosing(Door, out _, out _))))
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = priority?.Invoke() ?? DoorControl.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Door.IsClosed;

        public override void Act(float deltaTime)
        {
            if (Door.Item.Removed || Door.IsBroken || Door.IsJammed || Door.IsStuck)
            {
                Fail("門壞了或卡死");
                return;
            }
            button ??= preferred is Item p && !p.Removed ? p : DoorControl.FindButton(Door, character, dry);
            if (button == null)
            {
                Fail("找不到按得到的開關");
                return;
            }
            if (character.CanInteractWith(button, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                pressTimer -= deltaTime;
                if (pressTimer > 0f) { return; }
                // Someone in the doorway (or about to come through): wait, without using up the tries.
                if (Doorways.HoldOpen(Door, character, onPurpose: true, harmless: pushHarmless) is string wait)
                {
                    if (double.IsNaN(WaitingSince)) { WaitingSince = Timing.TotalTime; }
                    WaitingFor = wait;
                    return;
                }
                WaitingSince = double.NaN;
                // A button wired to set_state may only open the door.
                if (presses++ >= MaxPresses)
                {
                    Fail($"按了 {MaxPresses} 次都沒關上");
                    return;
                }
                pressTimer = PressInterval;
                Doorways.Press(button, character);
                return;
            }
            WaitingSince = double.NaN;
            // Still on the way and the flames' reach has got to the button: not walked into.
            if (fire && InFlames(button))
            {
                Fail("開關進了火焰範圍");
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(button, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Fail($"走不到 {button.Name}#{button.ID}（{Storage.HullName(button.CurrentHull)}）"));
            // Arrived but still out of reach (behind a wall, wrong level...).
            if (approaches > MaxApproaches) { Fail("走到了還是按不到"); }
        }

        private void Fail(string why)
        {
            Failure = why;
            Abandon = true;
        }

        public override void Reset()
        {
            // The walk to the button with its suit search under way: kept across the reset, so the search goes on with the
            // suit it chose instead of starting over from wherever the bot now stands.
            var keep = goTo != null && !goTo.IsCompleted && !goTo.Abandon && goTo.findDivingGear is AIObjectiveFindDivingGear search &&
                !search.IsCompleted && !search.Abandon && goTo.SubObjectives.Contains(search) && button != null && !button.Removed ? goTo : null;
            var keepButton = button;
            base.Reset();
            WaitingSince = double.NaN;
            goTo = null;
            button = null;
            if (keep == null) { return; }
            goTo = keep;
            button = keepButton;
            AddSubObjective(keep);
            if (!keptNoted)
            {
                keptNoted = true;
                Log.Line($"[CWP 關門] {character.Name} 回來關 {Door.Item.Name}#{Door.Item.ID}：繼續找剛才選的潛水裝（不重新選）", Color.LightBlue);
            }
        }

        /// <summary>The kept search was logged once for this job.</summary>
        private bool keptNoted;
    }
}
