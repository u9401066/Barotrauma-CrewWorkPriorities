// 2.22.8 K2 (SPEC-2.22.8 §3.2, §3.3): the one door executor (rename of AIObjectiveCloseDoor, identifier Labels.Door). Modes:
// Close (every 2.22.7 close caller), Open (recovery's restore, 2.22.5) and, merged in from BuddyAid's AIObjectiveOpenDoor, the
// stuck mode: open the door for a crewmate stuck behind it from the far side (ForStuck), done when the door can be passed.
// Every press goes through DoorGate.Press with the writer DoorIntents.WriterFor names (Job under a DoorJob lease, else
// Legacy); a press the gate refuses ends the run (Refused: the failure memory keeps the bot off for Cooldowns.DoorRefused);
// a button it can't walk to that sits only across the shut door ends it with OtherSide (Cooldowns.ButtonOtherSide).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Walks to the door's button (or the door itself) and presses it until the door is shut, or (<see cref="Opens"/>,
    /// recovery's restore; <see cref="Stuck"/>, a crewmate stuck behind it) open. 2.20.7: called away and picked again
    /// (vanilla resets an objective each time it is selected), a suit search under way on the way to the button is kept: in
    /// play a hatch's close job lost to repairs every few seconds, and each new search from where the bot then stood picked
    /// another suit (six picks in twenty seconds).
    /// </summary>
    internal sealed class AIObjectiveDoor : AIObjective
    {
        private const int MaxPresses = 3;
        private const float PressInterval = 1.5f;
        private const int MaxApproaches = 3;
        /// <summary>The stuck mode gives up after this long (BuddyAid's 2.22.5 limit; the priority drops at twice it).</summary>
        private const float StuckTimeLimit = 60f;

        public override Identifier Identifier { get; set; } = Labels.Door;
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

        /// <summary>The door.</summary>
        public readonly Door Door;
        /// <summary>Why it was given up (null: it wasn't, or it's no longer needed).</summary>
        public string Failure { get; private set; }
        /// <summary>2.22.3 recheck (r4a-2): since when it has stood at the button waiting for the doorway (NaN: not waiting), for the live check.</summary>
        public double WaitingSince { get; private set; } = double.NaN;
        /// <summary>What it waits for at the button (Doorways' reason), for the live check.</summary>
        public string WaitingFor { get; private set; } = "";
        /// <summary>The room the button is preferred on (the dry side; the far side in the stuck mode).</summary>
        private readonly Hull dry;
        /// <summary>For other reasons than a flood (<see cref="Doorways"/>): whether it's still wanted, and how much.</summary>
        private readonly Func<bool> stillNeeded;
        /// <summary>The job's priority (null: DoorControl.Priority).</summary>
        private readonly Func<float> priority;
        /// <summary>The button picked when the job was given (one clear of the flames, for a fire), pressed rather than another.</summary>
        private readonly Item preferred;
        /// <summary>The door shuts in a fire (DoorControl.Fire).</summary>
        private readonly bool fire;
        /// <summary>2.22.3 recheck (r5a-1): for a pressure close, someone in the opening the door's push can't harm (not waited for); null: everyone is.</summary>
        private readonly Func<Character, bool> pushHarmless;
        /// <summary>
        /// 2.22.5 (K2, SPEC-2.22.5 §3.3): the job opens the door (recovery's restore: done when the door is open, no doorway wait,
        /// DoorControl lets go of the door before the first press, no press while a player is at its controls); false: it shuts it.
        /// Ref R53: Door.cs (IsOpen :175, IsClosed :200 = !IsOpen) @ v1.15.40.0.
        /// </summary>
        public readonly bool Opens;
        /// <summary>The stuck mode: the crewmate stuck behind the door (null: not this mode).</summary>
        public readonly Character Stuck;
        /// <summary>The stuck mode: BuddyAid's priority for the help.</summary>
        public readonly float HelpPriority;
        /// <summary>The stuck mode: no reachable button, or pressing it left the door shut.</summary>
        public bool PressFailed { get; private set; }
        /// <summary>The stuck mode: no longer wanted (the crewmate moved on, or opening it now would flood a drier room).</summary>
        public bool Moot { get; private set; }
        /// <summary>2.22.8 (K2): the gate refused a press (a player's touch, or not the door's decision).</summary>
        public bool Refused { get; private set; }
        /// <summary>2.22.8 (K2, D5): the button sits only across the shut door and the bot can't get round to it.</summary>
        public bool OtherSide { get; private set; }
        /// <summary>2.22.5 (K2): the open mode let go of the door in DoorControl (once, before its first press).</summary>
        private bool released;
        /// <summary>2.22.5 review (recovery-5): game seconds of the open mode's last press (NaN: it never pressed), so a restore counts only the bot's own opening.</summary>
        public double PressedAt { get; private set; } = double.NaN;
        /// <summary>The stuck mode: when it was made.</summary>
        private readonly double started = GameClock.Now;
        /// <summary>The stuck mode: seconds acted.</summary>
        private float elapsed;
        private Item button;
        private AIObjectiveGoTo goTo;
        private int presses;
        private int approaches;
        private float pressTimer;
        /// <summary>The kept search was logged once for this job.</summary>
        private bool keptNoted;

        /// <summary>A close (or, <paramref name="open"/>, an open) of <paramref name="door"/>, the button preferred on <paramref name="dry"/>'s side.</summary>
        public AIObjectiveDoor(Character character, Door door, Hull dry, AIObjectiveManager objectiveManager,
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

        /// <summary>The stuck mode's constructor (BuddyAid's 2.22.5 AIObjectiveOpenDoor).</summary>
        private AIObjectiveDoor(Character character, AIObjectiveManager objectiveManager, Door door, Character stuck, Hull side, float helpPriority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Opens = true;
            Door = door;
            Stuck = stuck;
            dry = side;
            HelpPriority = helpPriority;
        }

        /// <summary>Opens <paramref name="door"/> for <paramref name="stuck"/> from <paramref name="side"/> (BuddyAid: its button on the far side).</summary>
        public static AIObjectiveDoor ForStuck(Character character, AIObjectiveManager objectiveManager, Door door, Character stuck, Hull side, float priority) =>
            new AIObjectiveDoor(character, objectiveManager, door, stuck, side, priority);

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Stuck != null) { return StuckPriority(); }
            if (Done)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !(stillNeeded?.Invoke() ?? (!Opens && (DamageControl.Active || DamageControl.StationWet) && DoorControl.NeedsClosing(Door, out _, out _))))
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

        /// <summary>The stuck mode's priority (2.22.5): done when passable; dropped when the crewmate moved on or the water rule says no.</summary>
        private float StuckPriority()
        {
            if (Door.CanBeTraversed)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !BuddyAid.Settings.Enabled || Stuck.Removed || Stuck.IsDead || Door.Item.Removed)
            {
                Priority = 0f;
                Abandon = true;
            }
            else if (Vector2.DistanceSquared(Stuck.WorldPosition, Door.Item.WorldPosition) > BuddyAid.StuckRange * BuddyAid.StuckRange ||
                !SelfRescue.SafeToOpen(Door, SelfRescue.OutOfAir(Stuck)))
            {
                Moot = true;
                Priority = 0f;
                Abandon = true;
            }
            else if (GameClock.Now - started > StuckTimeLimit * 2f)
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Priority = Abandon ? 0f : HelpPriority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Done;

        /// <summary>The door is where the job wants it: passable in the stuck mode, open in <see cref="Opens"/> mode, else closed.</summary>
        private bool Done => Stuck != null ? Door.CanBeTraversed : Opens ? Door.IsOpen : Door.IsClosed;

        /// <summary>Recheck recovery at the button. Water, fire or a conflicting close can appear after the last board tick.</summary>
        internal bool MayReopen() => Opens && Door.IsClosed && (stillNeeded?.Invoke() ?? true);

        public override void Act(float deltaTime)
        {
            if (Stuck != null)
            {
                ActStuck(deltaTime);
                return;
            }
            if (Door.Item.Removed || Door.IsBroken || Door.IsJammed || Door.IsStuck)
            {
                Fail("門壞了或卡死");
                return;
            }
            button ??= preferred is Item p && !p.Removed ? p : Opens ? DoorControl.WayButton(Door, character, dry) : DoorControl.FindButton(Door, character, dry);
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
                // Someone in the doorway (or about to come through): wait, without using up the tries. 2.22.5 (K2): opening
                // pushes nobody, so no doorway wait; a player at the controls is waited for instead (the job's abort ends it).
                string wait = Opens ? (DoorControl.PlayerAtControls(Door) is Character player ? $"玩家 {player.Name} 在門邊" : null)
                    : Doorways.HoldOpen(Door, character, onPurpose: true, harmless: pushHarmless);
                if (wait != null)
                {
                    if (double.IsNaN(WaitingSince)) { WaitingSince = GameClock.Now; }
                    WaitingFor = wait;
                    return;
                }
                WaitingSince = double.NaN;
                if (Opens && !MayReopen()) { return; }
                // A button wired to set_state may only open the door.
                if (presses++ >= MaxPresses)
                {
                    Fail(Opens ? $"按了 {MaxPresses} 次都沒打開" : $"按了 {MaxPresses} 次都沒關上");
                    return;
                }
                // 2.22.5 (K2, §3.3): DoorControl lets go of the door first, or its reopen rule would shut it again (F15).
                if (Opens && !released)
                {
                    released = true;
                    DoorControl.Release(Door, "收尾重開");
                }
                pressTimer = PressInterval;
                if (Opens) { PressedAt = GameClock.Now; }
                Press();
                return;
            }
            WaitingSince = double.NaN;
            // Still on the way and the flames' reach has got to the button: not walked into.
            if (fire && InFlames(button))
            {
                Fail("開關進了火焰範圍");
                return;
            }
            WalkToButton();
            // Arrived but still out of reach (behind a wall, wrong level...).
            if (approaches > MaxApproaches) { Fail("走到了還是按不到"); }
        }

        /// <summary>The stuck mode's act (2.22.5's AIObjectiveOpenDoor): the far side's button, pressed until the door opens, within the time limit.</summary>
        private void ActStuck(float deltaTime)
        {
            if (Door.Item.Removed || Door.CanBeTraversed) { return; }
            if ((elapsed += deltaTime) > StuckTimeLimit)
            {
                PressFailed = presses > 0;
                Abandon = true;
                return;
            }
            button ??= DoorControl.WayButton(Door, character, dry);
            if (button == null)
            {
                // No button the helper may use (an ID-locked door): cut only for a crewmate stuck outside.
                PressFailed = Stuck.CurrentHull == null;
                Abandon = true;
                return;
            }
            if (character.CanInteractWith(button, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                pressTimer -= deltaTime;
                // Still swinging open from the last press: pressing a toggle again would shut it.
                if (pressTimer > 0f || Door.IsOpen) { return; }
                if (presses++ >= MaxPresses)
                {
                    PressFailed = true;
                    Abandon = true;
                    return;
                }
                pressTimer = PressInterval;
                PressedAt = GameClock.Now;
                Press();
                return;
            }
            WalkToButton();
            if (approaches > MaxApproaches)
            {
                PressFailed = true;
                Abandon = true;
            }
        }

        /// <summary>One press through the door gate as the writer the bot is now (Job under a DoorJob lease); a refusal ends the run.</summary>
        private void Press()
        {
            DoorGate.Press(button, character, DoorIntents.WriterFor(character, Door), out string refused);
            if (refused == null) { return; }
            Refused = true;
            Fail($"門不讓寫：{refused}");
        }

        /// <summary>The walk to the button (with a suit if needed); not getting there ends the run (OtherSide when the button is only across the shut door).</summary>
        private void WalkToButton()
        {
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
                onAbandon: () =>
                {
                    OtherSide = Opens && Doorways.ButtonOnlyAcross(Door, character);
                    if (Stuck != null)
                    {
                        PressFailed = true;
                        Abandon = true;
                        return;
                    }
                    Fail($"走不到 {button.Name}#{button.ID}（{Storage.HullName(button.CurrentHull)}）");
                });
        }

        private void Fail(string why)
        {
            Failure = why;
            Abandon = true;
        }

        public override void Reset()
        {
            // The walk to the button with its suit search under way: kept across the reset, so the search goes on with the
            // suit it chose instead of starting over from wherever the bot now stands (not in the stuck mode, as in 2.22.5).
            var keep = Stuck == null && goTo != null && !goTo.IsCompleted && !goTo.Abandon && goTo.findDivingGear is AIObjectiveFindDivingGear search &&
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
                Log.Line($"[CWP 關門] {character.Name} 回來{(Opens ? "開" : "關")} {Door.Item.Name}#{Door.Item.ID}：繼續找剛才選的潛水裝（不重新選）", Color.LightBlue);
            }
        }
    }
}
