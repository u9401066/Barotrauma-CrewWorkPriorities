using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 門口禮讓與巡艙口 (doorways).
    ///
    /// Buttons: to open a door, a vanilla bot presses the nearest button connected to it in any way, through logic
    /// gates and backwards too. On a sub whose inner and outer hatches are wired together (an interlock) that's the
    /// INNER hatch's lever: wanting the outer one open, the bot opened and closed the inner one every second, shut it
    /// on itself and hung on the ladder for minutes, with everyone else behind it. A bot's press on a button that works
    /// another door than the one in its way is skipped. Nor does a bot open a door to the sea on the way to something
    /// aboard (repairing the outer hatch itself, a hatch marked "bots keep open").
    ///
    /// Out of reach: a closed door ahead whose button isn't within arm's reach at that moment makes vanilla give up the
    /// whole path ("can't get there!"). On a ladder the path jumps ahead to the hatch as soon as the bot grabs it, two
    /// metres below the lever, so it hung there for good. If the bot can work the door and is merely too far away, the
    /// path stays and it presses the lever once it's there (or the stuck detection takes over).
    ///
    /// Courtesy: a vanilla bot closes doors behind itself, and in airlocks and docking hatches ("wet rooms") it doesn't
    /// look whether anyone else is coming: escorts shut the hatch in the player's face. At hatches, doors to the sea
    /// and airlock doors a bot doesn't close what it isn't through yet, nor on someone in the doorway, nor (for a few
    /// seconds) while someone else is about to come through. A door holding water back only waits for whoever is in
    /// the doorway. Not more than that: a hatch is the floor of the room above, whoever just came up through it falls
    /// back down while it stays open.
    ///
    /// Closing behind: whether a bot has gone through a hatch, a door to the sea or an airlock door is seen from where it
    /// is, not from its path (that's planned anew on the way in, and no longer knew the hatch just passed: miners left
    /// the outer hatch open). The last one through closes it: coming in from inside, going out with the lever outside,
    /// if there is one.
    ///
    /// Patrol: leaving through one way out and coming back through another leaves the first one open. A door or hatch to
    /// the sea (or an airlock's inner door) open with nobody using it gets closed by a free crewmate; not while someone
    /// out there may still come back through it, nor one that can't be opened again from outside, nor (with people out)
    /// the outer door of a flooded airlock whose inner door is shut: to get there it would have to let the water in.
    /// </summary>
    internal static partial class Doorways
    {
        internal static Module Register() => new Module("門口禮讓與巡艙口")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Doorways", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(Door), "SetState", typeof(Doorways), prefix: nameof(SetStatePrefix), postfix: nameof(SetStatePostfix),
                    args: new[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
                p.Patch(typeof(Item), nameof(Item.TryInteract), typeof(Doorways), prefix: nameof(InteractPrefix),
                    args: new[] { typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
                p.Patch(typeof(IndoorsSteeringManager), "CheckDoorsInPath", typeof(Doorways),
                    prefix: nameof(CheckDoorsPrefix), postfix: nameof(CheckDoorsPostfix), args: Type.EmptyTypes);
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.Update), typeof(Doorways), postfix: nameof(BotUpdatePostfix), args: new[] { typeof(float) });
            }
        };

        /// <summary>A bot that opened it and is still on the same side doesn't close it again for this long.</summary>
        private const double ThroughTime = 5.0;
        /// <summary>Waiting for someone who is coming, at most this long per opening (a hatch: see the class comment).</summary>
        private const double MaxWait = 6.0;
        private const double MaxWaitHatch = 3.0;
        /// <summary>A body crossing the opening: along the passage (swimming bodies lie flat) and across it.</summary>
        private const float HatchHalf = 50f;
        /// <summary>The closer's own body (vanilla closes behind itself only farther off than this; a wrong button doesn't).</summary>
        private const float OwnHatchHalf = 90f;
        private const float SwimHalf = 90f;
        private const float DoorHalf = 45f;
        private const float AcrossHalf = 110f;
        private const float PlayerNear = 220f;
        private const float PlayerComing = 450f;
        private const float BotComing = 600f;
        private const int NodesAhead = 3;

        /// <summary>Who opened it when, and on which side of it they were.</summary>
        private static readonly Dictionary<Door, (Character By, int Side, double At)> opened = new Dictionary<Door, (Character, int, double)>();
        private static readonly Dictionary<Door, double> waitSince = new Dictionary<Door, double>();
        private static readonly Dictionary<Item, Door> buttonDoors = new Dictionary<Item, Door>();
        private static readonly Dictionary<Door, double> notes = new Dictionary<Door, double>();
        private static int held, wrongButton, seaDoor, tooFar, redirected, wedged;
        private static readonly Dictionary<Door, List<Item>> doorButtons = new Dictionary<Door, List<Item>>();
        /// <summary>Farther than this from the door, its button may well be out of reach yet.</summary>
        private const float NotThereYet = 130f;
        /// <summary>CWP's own errand presses the button: it means this very door.</summary>
        private static bool direct;
        /// <summary>A button farther than this from a door it's wired to (a bridge panel) doesn't count as that door's.</summary>
        private const float ButtonRange = 500f;

        /// <summary>Every opening or closing of a door of our subs this round (for the tests).</summary>
        internal static int Changes { get; private set; }
        /// <summary>Tests: every change goes to the console.</summary>
        internal static bool Trace;

        // ---------- patrol ----------

        private const double UpdateInterval = 2.0;
        private const double FailCooldown = 60.0;
        private const float PatrolRange = 4000f;
        /// <summary>Someone out in the water this close may come back through it.</summary>
        private const float ReturnRange = 1500f;
        /// <summary>A hostile outside this close to an open way out: it's closed at once (unless someone is right there).</summary>
        private const float ThreatRange = 3000f;
        private const float RightThere = 500f;
        private const double UrgentDelay = 4.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveCloseDoor Objective;
            public bool Urgent;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): given up like an interrupted one.</summary>
            public bool Lapsed;
        }

        private static readonly Dictionary<Door, double> unusedSince = new Dictionary<Door, double>();
        private static readonly Dictionary<Door, Job> jobs = new Dictionary<Door, Job>();
        private static readonly Dictionary<Door, double> cooldown = new Dictionary<Door, double>();
        private static double nextUpdate;
        private static int closed, failed;

        public static void Reset()
        {
            opened.Clear();
            Trace = false;
            waitSince.Clear();
            buttonDoors.Clear();
            lastPress.Clear();
            doorButtons.Clear();
            notes.Clear();
            unusedSince.Clear();
            jobs.Clear();
            cooldown.Clear();
            sides.Clear();
            passed.Clear();
            behind.Clear();
            nextLook.Clear();
            narrow.Clear();
            caught.Clear();
            sensorWait.Clear();
            nextUpdate = closeNowUntil = nextNarrow = 0;
            closedBehind = wedged = 0;
            held = wrongButton = seaDoor = tooFar = redirected = closed = failed = Changes = 0;
        }

        private const double PressGap = 1.5;
        private static readonly Dictionary<Item, (Character Who, double At)> lastPress = new Dictionary<Item, (Character, double)>();

        /// <summary>
        /// Presses a door (or its button) on purpose: no second-guessing which door is meant. Not right after someone
        /// else did: most buttons toggle, and two bots "shutting" the same airlock behind them left it open.
        /// </summary>
        internal static bool Press(Item button, Character character)
        {
            var key = DoorOf(button)?.Item ?? button;
            double now = Timing.TotalTime;
            if (lastPress.TryGetValue(key, out var last) && last.Who != character && now - last.At < PressGap) { return false; }
            if (lastPress.Count > 64) { lastPress.Clear(); }
            lastPress[key] = (character, now);
            direct = true;
            try { return button.TryInteract(character, ignoreRequiredItems: false, forceSelectKey: true, forceUseKey: false); }
            finally { direct = false; }
        }

        /// <summary>The door itself, or the one this button works (the nearest if it works several).</summary>
        private static Door DoorOf(Item item)
        {
            if (item.GetComponent<Door>() is Door own) { return own; }
            if (item.GetComponent<Controller>() == null) { return null; }
            if (buttonDoors.TryGetValue(item, out var known)) { return known; }
            var doors = item.GetConnectedComponents<Door>(recursive: true);
            foreach (var linked in item.linkedTo)
            {
                if (linked is Item other && other.GetComponent<Door>() is Door door && !doors.Contains(door)) { doors.Add(door); }
            }
            var nearest = doors.Where(d => d?.Item != null && !d.Item.Removed && Vector2.DistanceSquared(d.Item.WorldPosition, item.WorldPosition) < ButtonRange * ButtonRange)
                .OrderBy(d => Vector2.DistanceSquared(d.Item.WorldPosition, item.WorldPosition)).FirstOrDefault();
            buttonDoors[item] = nearest;
            return nearest;
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "艙門：關閉"; }
            var open = OpenWaysOut();
            string now = open.Count == 0 ? "對外的門都關著" : $"對外開著：{string.Join("、", open.Take(4).Select(Label))}";
            string running = jobs.Count == 0 ? "" : $"｜{string.Join("、", jobs.Select(j => $"{j.Value.Bot.Name} 去關 {Label(j.Key)}"))}";
            return $"艙門：{now}{running}｜先不關 {held} 次、擋下按錯門 {wrongButton} 次、改按對的 {redirected} 次、擋下亂開通海門 {seaDoor} 次、夾在艙口裡開門脫身 {wedged} 次、還太遠先別放棄 {tooFar} 次、隨手關上 {closedBehind} 次、派人關好 {closed} 扇、沒關成 {failed} 次";
        }
    }
}
