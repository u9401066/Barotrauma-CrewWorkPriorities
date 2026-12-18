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
        private const double FailCooldown = 30.0;
        private const double ReassignDelay = 2.0;
        private const double PreemptLimit = 15.0;
        private const double WaitNote = 60.0;
        private const double WaitRecheck = 2.0;
        private const double NoRescuerRecheck = 3.0;
        /// <summary>Tank level a suit must have for the trip.</summary>
        internal const float MinTank = 25f;
        /// <summary>A bot already outside this close to the patient goes first.</summary>
        private const float AlreadyThere = 1500f;

        private sealed class Job
        {
            public Character Rescuer;
            public Character Patient;
            public AIObjectiveOutsideRescue Objective;
            public double LastCurrent;
            /// <summary>2.22.6: granted by the work board (its lease's end forgets it; Prune leaves it alone).</summary>
            public bool Board;
        }

        private static readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, Job> rescuers = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, (string Reason, double Until)> cooldowns = new Dictionary<Character, (string, double)>();
        private static readonly Dictionary<Character, (string Reason, double Next)> waits = new Dictionary<Character, (string, double)>();
        private static readonly Dictionary<Character, double> waitNoted = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> noRescuerNoted = new Dictionary<Character, double>();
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
            noRescuerNoted.Clear();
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

        /// <summary>Called once per second from <see cref="DamageControl.Refresh"/>.</summary>
        public static void Update()
        {
            if (!Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + Interval;
            Prune(now);
            var mainSub = Submarine.MainSub;
            if (!Config.Enabled || !Settings.Enabled || mainSub == null)
            {
                waits.Clear();
                return;
            }
            foreach (var stale in waits.Keys.Where(p => !IsCandidate(p, out _)).ToList()) { waits.Remove(stale); }
            // 2.22.6 (rescueboard): the board's job source (Publish) picks the rescuer; this own pick is the 2.22.5 path.
            if (OnBoard) { return; }
            // 2.22.6 review (rescue-9): the board's runs end when it stops sending (its source isn't called with the jobs off),
            // so a stale run can't come back with a second rescuer.
            if (runList.Count > 0) { CancelRuns("出艙救援不經工作板了"); }
            foreach (var patient in Character.CharacterList)
            {
                if (!IsCandidate(patient, out _) || jobs.ContainsKey(patient)) { continue; }
                if (cooldowns.TryGetValue(patient, out var cooldown) && now < cooldown.Until) { continue; }
                if (waits.TryGetValue(patient, out var wait) && now < wait.Next) { continue; }
                // Only what the crew knows about; someone dragging the patient already has them.
                if (!(Awareness.Known(Awareness.Kind.Patient, patient) || OnRadio(patient)) || patient.SelectedBy != null) { continue; }
                // Escorts out there with the patient take care of it (treat in place or drag home).
                if (Escort.Handles(patient)) { continue; }
                // Bleeding out: waiting for the enemies to leave is waiting for the patient to die (seen in play: the
                // bandits stayed 6 m away until it was over). Only one right next to the patient holds the rescue back.
                bool bleeding = BleedingOut(patient);
                float hold = WaitHold(bleeding);
                if (NearestHostile(patient.WorldPosition, hold, out var enemy, out float gap))
                {
                    waits[patient] = ($"等待：附近還有 {enemy.DisplayName}", now + WaitRecheck);
                    if (!waitNoted.TryGetValue(patient, out double noted) || now - noted > WaitNote)
                    {
                        waitNoted[patient] = now;
                        Log.Line($"[CWP 出艙救援] 等待：{patient.Name} 附近還有 {enemy.DisplayName}（{gap / 100f:0} 公尺{(bleeding ? "，傷患在失血，只等貼身的敵人" : "")}）", Color.Orange);
                    }
                    continue;
                }
                waitNoted.Remove(patient);
                // 2.22.0.2 (lanerescue): lying in a turret's lane whose shots nothing holds: wait, the gunner is asked once.
                if (FiringLanes.RescueHold(patient) is string inLane)
                {
                    waits[patient] = (inLane, now + WaitRecheck);
                    if (!waitNoted.TryGetValue(patient, out double laneNoted) || now - laneNoted > WaitNote)
                    {
                        waitNoted[patient] = now;
                        Log.Line($"[CWP 出艙救援] {inLane}（lanerescue）", Color.Orange);
                    }
                    continue;
                }
                var rescuer = PickRescuer(patient);
                if (rescuer?.AIController is not HumanAIController ai)
                {
                    waits[patient] = ("沒有能出艙的人（缺潛水裝或都在忙）", now + NoRescuerRecheck);
                    if (!noRescuerNoted.TryGetValue(patient, out double noted) || now - noted > WaitNote)
                    {
                        noRescuerNoted[patient] = now;
                        Log.Line($"[CWP 出艙救援] {patient.Name} 倒在船外，但沒有能出艙的人（缺潛水裝或都在忙）", Color.Orange);
                    }
                    continue;
                }
                waits.Remove(patient);
                noRescuerNoted.Remove(patient);
                var objective = new AIObjectiveOutsideRescue(rescuer, ai.ObjectiveManager, patient);
                ai.ObjectiveManager.AddObjective(objective);
                var job = new Job { Rescuer = rescuer, Patient = patient, Objective = objective, LastCurrent = now };
                jobs[patient] = job;
                rescuers[rescuer] = job;
                // 2.21: an Errand lease, present while the rescue runs by its own test (current, or pulled away < 15 s).
                // R23 legacy rescueboard
                RosterSweep.Claim(rescuer, ErrandSource.OutsideRescue, patient.ID, $"出艙救援@{patient.Name}", "OutsideRescue", WorkClass.Life, null, objective,
                    held: () => jobs.TryGetValue(patient, out var j) && j == job, lapse: () => job.LastCurrent = double.NegativeInfinity,
                    working: () => Running(job, Timing.TotalTime));
                Speech.Say(rescuer, Talk.Report, Topic.Rescue, Lines.Get("outside.go", "我出去把[patient]帶回來！", ("patient", patient.DisplayName)),
                    $"cwpoutsiderescue{patient.ID}", 60f);
                FiringLanes.Announce(rescuer, patient);
                float meters = Vector2.Distance(rescuer.WorldPosition, patient.WorldPosition) / 100f;
                Log.Line($"[CWP 出艙救援] {rescuer.Name} → 出艙救 {patient.Name}（{meters:0} 公尺）", Color.LightGreen);
            }
        }

        private static bool HeadsHome(AIObjective current) => current is AIObjectiveFindSafety || current is AIObjectiveComeAboard || current is AIObjectiveIdle;

        /// <summary>A downed crew member in the water within range of the main sub.</summary>
        private static bool IsCandidate(Character c, out float distance)
        {
            distance = float.MaxValue;
            if (c == null || c.Removed || c.IsDead || !c.IsHuman || !Patients.IsCrew(c) || !c.IsIncapacitated) { return false; }
            if (c.Submarine != null || (c.CurrentHull ?? c.AnimController?.CurrentHull) != null || WorldState.Unplaced(c)) { return false; }
            distance = DistanceToMainSub(c.WorldPosition);
            return distance <= Settings.Range;
        }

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

        /// <summary>
        /// The rescuer for a crewmate down outside (null: nobody). 2.21: the common part through the roster (far work, life
        /// class); a warden goes only when nobody else passes this whole test (the life floor's second pass).
        /// </summary>
        private static Character PickRescuer(Character patient)
        {
            var need = FreeNeed.Legacy(float.NaN, FreeClaims.Rescuer | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.FireTeam,
                FreeFlags.Far | FreeFlags.MainSub, null, WorkClass.Life);
            return RosterSweep.PickWithFloor(need, "OutsideRescue.PickRescuer", n => PickRescuer(patient, n));
        }

        /// <summary>One pass of the rescuer's pick with this need.</summary>
        private static Character PickRescuer(Character patient, FreeNeed need)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == patient || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                bool legacy = WorldState.IsAvailable(c) && !IsRescuer(c) && !BuddyAid.IsHelping(c) && !SelfRescue.IsBreaching(c) && !FireFighting.IsAssigned(c) &&
                    !Escort.HasActiveOrders(manager);
                if (!RosterSweep.Free(c, need, "OutsideRescue.PickRescuer", legacy)) { continue; }
                var current = manager.CurrentObjective;
                bool outside = c.Submarine == null && c.CurrentHull == null;
                // Out there already and only on its way home (find safety, coming aboard): it takes the patient along
                // (2.20.4: two escorts whose order had just been dismissed swam home past their downed crewmate).
                bool homing = outside && HeadsHome(current);
                if (current != null && !homing && (current is AIObjectiveCombat || current.Priority >= Priority || manager.IsOrder(current))) { continue; }
                bool suited = HumanAIController.HasDivingSuit(c, MinTank, true, true);
                if (!suited && (outside || HumanAIController.HasDivingSuit(c, 0f, false, false) || !SuitObtainable(c))) { continue; }
                float distance = Vector2.Distance(c.WorldPosition, patient.WorldPosition);
                float score = distance;
                if (outside && distance < AlreadyThere) { score -= 10000f; }
                else if (suited) { score -= 800f; }
                if (Gunnery.HoldsPost(c)) { score += 2000f; }
                if (score < bestScore)
                {
                    best = c;
                    bestScore = score;
                }
            }
            return best;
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

        /// <summary>
        /// Still on it: not done, the rescuer able and its objective in place, and actually working on it (not pulled
        /// away by an order, or by something more urgent for longer than <see cref="PreemptLimit"/>).
        /// </summary>
        private static bool Running(Job job, double now)
        {
            var objective = job.Objective;
            if (objective.IsCompleted || objective.Finished || objective.Abandon || !job.Rescuer.IsBot || !WorldState.IsAvailable(job.Rescuer) ||
                job.Rescuer.AIController is not HumanAIController ai || !ai.ObjectiveManager.Objectives.Contains(objective)) { return false; }
            var current = ai.ObjectiveManager.CurrentObjective;
            if (current == objective)
            {
                job.LastCurrent = now;
                return true;
            }
            return !(current != null && ai.ObjectiveManager.IsOrder(current)) && now - job.LastCurrent < PreemptLimit;
        }

        private static void Prune(double now)
        {
            foreach (var pair in jobs.ToList())
            {
                var job = pair.Value;
                if (job.Board || Running(job, now)) { continue; }
                jobs.Remove(pair.Key);
                rescuers.Remove(job.Rescuer);
                var objective = job.Objective;
                bool failed = objective.Failed;
                bool succeeded = objective.Succeeded;
                bool pulled = !failed && !succeeded && !objective.Abandon;
                objective.Abandon = !succeeded;
                if (job.Rescuer.SelectedCharacter == job.Patient) { job.Rescuer.DeselectCharacter(); }
                if (succeeded) { continue; }
                // Only a real failure waits long; pulled away picks another rescuer right away.
                cooldowns[pair.Key] = (failed ? objective.FailReason : "被更急的事拉走", now + (failed ? FailCooldown : ReassignDelay));
                if (!failed) { Log.Line($"[CWP 出艙救援] {job.Rescuer.Name} 被更急的事拉走或無法行動 → 換人救 {pair.Key.Name}", Color.LightBlue); }
            }
        }
    }
}
