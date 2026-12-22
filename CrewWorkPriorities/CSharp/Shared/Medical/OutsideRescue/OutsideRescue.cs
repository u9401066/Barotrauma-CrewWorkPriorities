using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Rescue outside the sub. Vanilla bots inside never treat a patient in the water (and an outside bot only treats in
    /// place), so a crewmate knocked down next to the hatch drowns. Here a free bot suits up, goes out through the
    /// airlock, grabs the downed crewmate and drags them into a safe room of the main sub, where the normal first aid
    /// takes over. Never while an enemy is near the patient; one rescuer per patient, one patient per rescuer.
    /// </summary>
    internal static partial class OutsideRescue
    {
        internal static Module Register() => new Module("出艙救援")
        {
            Reset = Reset,
            Patches = p =>
            {
                p.Patch(typeof(HumanoidAnimController), "DragCharacter", typeof(OutsideRescue), postfix: nameof(DragPostfix), args: new[] { typeof(Character), typeof(float) });
                p.Patch(typeof(Ragdoll), "set_SimplePhysicsEnabled", typeof(OutsideRescue), prefix: nameof(SimplePhysicsPrefix), args: new[] { typeof(bool) });
            },
            Sections = new[] { new SettingsSection("OutsideRescue", Settings.Load) }
        };

        /// <summary>&lt;OutsideRescue&gt;: a bot suits up, goes out and drags a downed crewmate in the water back into the sub.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Range = 15000f;
            public static float HostileGap = 1500f;
            /// <summary>Under water the one towed is held by the torso as well, not just by one forearm.</summary>
            public static bool Grip = true;
            /// <summary>Dragging somebody unconscious keeps a bot out of vanilla's simple physics.</summary>
            public static bool FullPhysics = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Range = r.Float("range", 15000f, 500f, 30000f);
                HostileGap = r.Float("hostilegap", 1500f, 0f, 10000f);
                Grip = r.Bool("grip", true);
                FullPhysics = r.Bool("fullphysics", true);
            }
        }

        private const double Interval = 1.0;
        /// <summary>A failed rescue waits this long before the next (OutsideRescue.Ends.cs).</summary>
        private const double FailCooldown = 30.0;
        private const double WaitNote = 60.0;
        private const double WaitRecheck = 2.0;
        /// <summary>Tank level a suit must have for the trip.</summary>
        internal const float MinTank = 25f;

        private sealed class Job
        {
            public Character Rescuer;
            public Character Patient;
            public AIObjectiveOutsideRescue Objective;
            public double LastCurrent;
        }

        private static readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, Job> rescuers = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, (string Reason, double Until)> cooldowns = new Dictionary<Character, (string, double)>();
        private static readonly Dictionary<Character, (string Reason, double Next)> waits = new Dictionary<Character, (string, double)>();
        private static readonly Dictionary<Character, double> waitNoted = new Dictionary<Character, double>();
        private static double nextUpdate;

        /// <summary>Above dragging the downed inside (top + 0.75), below player orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.75f, AIObjectiveManager.LowestOrderPriority - 0.1f);

        public static void Reset()
        {
            jobs.Clear();
            rescuers.Clear();
            cooldowns.Clear();
            waits.Clear();
            waitNoted.Clear();
            nextUpdate = 0.0;
            ResetBoard();
        }

        /// <summary>The bot is on an outside rescue (suiting up, going out, dragging in).</summary>
        public static bool IsRescuer(Character bot) =>
            bot != null && rescuers.TryGetValue(bot, out var job) && !job.Objective.Abandon && !job.Objective.Finished;

        /// <summary>Who is rescuing the downed crewmate, or why nobody is; null if outside rescue has nothing to say.</summary>
        public static string Status(Character patient)
        {
            if (patient == null) { return null; }
            if (runs.TryGetValue(patient, out var run) && !run.Ended) { return RunStatus(run); }
            if (jobs.TryGetValue(patient, out var job) && !job.Objective.Abandon && !job.Objective.Finished) { return $"{job.Rescuer.Name} 出艙救援中"; }
            if (cooldowns.TryGetValue(patient, out var cooldown) && Timing.TotalTime < cooldown.Until) { return $"出艙救援失敗（{cooldown.Reason}），稍後重試"; }
            return waits.TryGetValue(patient, out var wait) ? wait.Reason : null;
        }

        /// <summary>Wearing a suit that holds the pressure and breathing from it: the way to keep a rescuer from fleeing in.</summary>
        public static bool KeepsOut(Character bot)
        {
            if (!IsRescuer(bot) || bot.IsLowInOxygen || !HumanAIController.HasDivingSuit(bot)) { return false; }
            var hull = bot.CurrentHull;
            return hull == null || (hull.FireSources.Count == 0 && (hull.IsWetRoom || hull.WaterPercentage > 10f));
        }

        /// <summary>
        /// Called once per second from <see cref="DamageControl.Refresh"/>: forgets the waits of patients who are no longer
        /// candidates. 2.22.9 (D1, &lt;CareFixes rescueboard&gt; retired): the rescuer comes only from the board's job source
        /// (Publish, OutsideRescue.Board.cs); with the board's jobs off or the Job kind isolated or handed to vanilla nobody is
        /// sent by CWP. Publish runs only while the board's jobs are on, so this always-called second ends the runs left over
        /// then (recheck 4, r4b-1: no stale wait, red late line or F3 status while vanilla is in charge; recheck 5, r5a-2: with
        /// the waits and pauses it wrote). The 2.22.5 own pick,
        /// its prune and its claim are deleted.
        /// </summary>
        public static void Update()
        {
            if (!Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (!Cadence.DueNow(ref nextUpdate, now, Interval)) { return; }
            if (!OnBoard)
            {
                if (runList.Count > 0) { CancelRuns("出艙救援交給原版"); }
                PruneQuiet(false);
                // Recheck 5 (r5a-2): the board-era waits and give-up pauses go too (nothing refreshes them while vanilla is in
                // charge, so F3 and the care plan would keep an old 等待 or 稍後重試 line).
                waits.Clear();
                waitNoted.Clear();
                cooldowns.Clear();
            }
            if (!Config.Enabled || !Settings.Enabled || Submarine.MainSub == null)
            {
                waits.Clear();
                return;
            }
            foreach (var stale in waits.Keys.Where(p => !IsCandidate(p, out _)).ToList()) { waits.Remove(stale); }
        }

        /// <summary>A downed crew member in the water within range of the main sub.</summary>
        private static bool IsCandidate(Character c, out float distance)
        {
            distance = float.MaxValue;
            if (c == null || c.Removed || c.IsDead || !c.IsHuman || !Patients.IsCrew(c) || !Players.Helpless(c)) { return false; }
            if (c.Submarine != null || (c.CurrentHull ?? c.AnimController?.CurrentHull) != null || WorldState.Unplaced(c)) { return false; }
            distance = DistanceToMainSub(c.WorldPosition);
            return distance <= Settings.Range;
        }

        /// <summary>The crew knows this one needs fetching: told or seen, or gone silent on the radio (2.25.1: the water party asks it too).</summary>
        internal static bool CrewKnows(Character patient) => Awareness.Known(Awareness.Kind.Patient, patient) || OnRadio(patient);

        /// <summary>Down with a working headset a conscious bot's radio receives: the crew hears them go silent.</summary>
        private static bool OnRadio(Character patient) =>
            ChatMessage.CanUseRadio(patient, out var radio) &&
            Character.CharacterList.Any(c => c != patient && Config.IsManagedBot(c) && !c.IsUnconscious && !c.IsDead && Awareness.Receives(c, radio));

        private static float DistanceToMainSub(Vector2 position)
        {
            float best = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine)) { continue; }
                var rect = hull.WorldRect;
                float x = MathHelper.Clamp(position.X, rect.X, rect.X + rect.Width);
                float y = MathHelper.Clamp(position.Y, rect.Y - rect.Height, rect.Y);
                best = Math.Min(best, Vector2.Distance(position, new Vector2(x, y)));
            }
            return best;
        }

        /// <summary>With the patient bleeding out, only a hostile this close holds a rescue back.</summary>
        private const float CriticalHostileGap = 500f;

        /// <summary>The distance within which a hostile holds the rescue back (the critical gap while the patient bleeds out).</summary>
        internal static float WaitHold(bool bleeding) => bleeding ? Math.Min(Settings.HostileGap, CriticalHostileGap) : Settings.HostileGap;

        /// <summary>Still bleeding, or already past zero vitality, or dying by the forecast: minutes, not more.</summary>
        internal static bool BleedingOut(Character patient) => patient.Bleeding > 5f || patient.Vitality < 0f || Triage.Urgent(patient);

        /// <summary>The nearest active hostile within <paramref name="range"/> of the position.</summary>
        internal static bool NearestHostile(Vector2 position, float range, out Character enemy, out float distance)
        {
            enemy = null;
            distance = range;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || !HomeScope.HostileHere(c)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, position);
                if (d >= distance) { continue; }
                enemy = c;
                distance = d;
            }
            return enemy != null;
        }

        private static bool HasTank(Item item) =>
            item.OwnInventory?.AllItems.Any(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= MinTank) == true;

        /// <summary>A pressure-proof suit with air the bot carries or can pick up aboard (a tank to put in counts too).</summary>
        internal static bool SuitObtainable(Character c)
        {
            bool Usable(Item i) => !i.Removed && i.Condition > 0f && i.HasTag(Tags.HeavyDivingGear) &&
                AIObjectiveFindDivingGear.IsSuitablePressureProtection(i, Tags.HeavyDivingGear, c);
            if (c.Inventory?.FindItem(i => Usable(i) && HasTank(i), recursive: true) != null) { return true; }
            bool tankAboard = Item.ItemList.Any(i => !i.Removed && i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= MinTank &&
                i.GetRootInventoryOwner() is not Character && Loadout.IsRestockSource(i, c));
            return Item.ItemList.Any(i => Usable(i) && i.GetRootInventoryOwner() is not Character && Loadout.IsRestockSource(i, c) && (tankAboard || HasTank(i)));
        }

        /// <summary>Dry, breathable, no fire, no lethal pressure, no enemy: a patient can be treated here.</summary>
        internal static bool Livable(Hull hull) =>
            hull != null && !hull.Removed && hull.WaterPercentage < 40f && hull.OxygenPercentage >= 30f && hull.LethalPressure <= 0f &&
            hull.FireSources.Count == 0 && !Character.CharacterList.Any(c => HomeScope.HostileHere(c) && (c.CurrentHull ?? c.AnimController?.CurrentHull) == hull);

        /// <summary>
        /// A proper room: the same as coming aboard's (<see cref="AIObjectiveComeAboard.Settled"/>: livable, dry, no wet room,
        /// not a way in). 2.20.7: not vanilla's Hull.IsAirlock any more, which is set for every room once any airlock-tagged
        /// item is somewhere else, so a rescuer could find no room to put the patient down in.
        /// </summary>
        internal static bool Settled(Hull hull) => AIObjectiveComeAboard.Settled(hull);
    }
}
