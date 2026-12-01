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
    internal static class OutsideRescue
    {
        /// <summary>&lt;OutsideRescue&gt;: a bot suits up, goes out and drags a downed crewmate in the water back into the sub.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Range = 5000f;
            public static float HostileGap = 1500f;
            /// <summary>Under water the one towed is held by the torso as well, not just by one forearm.</summary>
            public static bool Grip = true;
            /// <summary>Dragging somebody unconscious keeps a bot out of vanilla's simple physics.</summary>
            public static bool FullPhysics = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Range = r.Float("range", 5000f, 500f, 30000f);
                HostileGap = r.Float("hostilegap", 1500f, 0f, 10000f);
                Grip = r.Bool("grip", true);
                FullPhysics = r.Bool("fullphysics", true);
            }
        }

        /// <summary>
        /// Prefix of Ragdoll.SimplePhysicsEnabled's setter. Far from every player (20 m indoors, 100 m outside) vanilla
        /// puts a bot into simple physics, and there its animation ends before DragCharacter: whoever it drags isn't
        /// pulled at all and sinks. A bot of ours with somebody unconscious in tow stays out of it.
        /// </summary>
        public static void SimplePhysicsPrefix(Ragdoll __instance, ref bool value)
        {
            if (!value || !Settings.Enabled || !Settings.FullPhysics || !Config.Enabled || !Config.IsAuthority) { return; }
            var bot = __instance.character;
            if (bot?.SelectedCharacter is Character body && body.IsHuman && body.IsIncapacitated && bot.IsBot && Config.IsManagedBot(bot)) { value = false; }
        }

        /// <summary>Behind the one towing, in the direction they swim (m).</summary>
        private const float GripBehind = 0.4f;
        private const float GripForce = 5000f;

        /// <summary>
        /// Postfix of HumanoidAnimController.DragCharacter: swimming, vanilla pulls one forearm only and slows down whoever
        /// drags by how far off the body is (half speed at 1 m, none at 1.5 m). On a ladder it also pulls the torso next
        /// to them; under water the same is done here, just behind them (out of a wreck and home: 55-72 s, with vanilla's
        /// hold 82-108 s). Bots of ours with somebody unconscious only.
        /// </summary>
        public static void DragPostfix(HumanoidAnimController __instance, Character target)
        {
            try
            {
                var bot = __instance.character;
                if (!Settings.Enabled || !Settings.Grip || !Config.Enabled || !Config.IsAuthority || target == null || bot == null || !bot.IsBot || bot.SelectedCharacter != target ||
                    !target.IsHuman || !target.IsIncapacitated || !__instance.InWater || bot.IsClimbing || !Config.IsManagedBot(bot)) { return; }
                var mine = __instance.GetLimb(LimbType.Torso);
                var torso = target.AnimController.GetLimb(LimbType.Torso) ?? target.AnimController.MainLimb;
                if (mine == null || torso == null || torso.IsSevered) { return; }
                Vector2 velocity = __instance.Collider.LinearVelocity;
                Vector2 behind = velocity.LengthSquared() > 0.09f ? -Vector2.Normalize(velocity) : new Vector2(-__instance.Dir, 0f);
                torso.PullJointEnabled = true;
                torso.PullJointWorldAnchorB = Submarine.GetRelativeSimPosition(mine.SimPosition + behind * GripBehind, target.Submarine, bot.Submarine);
                torso.PullJointMaxForce = GripForce;
            }
            catch (Exception e) { Patches.Log("OutsideRescue.Drag", e); }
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
        }

        /// <summary>The bot is on an outside rescue (suiting up, going out, dragging in).</summary>
        public static bool IsRescuer(Character bot) =>
            bot != null && rescuers.TryGetValue(bot, out var job) && !job.Objective.Abandon && !job.Objective.Finished;

        /// <summary>Who is rescuing the downed crewmate, or why nobody is; null if outside rescue has nothing to say.</summary>
        public static string Status(Character patient)
        {
            if (patient == null) { return null; }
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
                float hold = bleeding ? Math.Min(Settings.HostileGap, CriticalHostileGap) : Settings.HostileGap;
                if (NearestHostile(patient.WorldPosition, hold, out var enemy, out float gap))
                {
                    waits[patient] = ($"等待：附近還有 {enemy.DisplayName}", now + WaitRecheck);
                    if (!waitNoted.TryGetValue(patient, out double noted) || now - noted > WaitNote)
                    {
                        waitNoted[patient] = now;
                        DebugConsole.NewMessage($"[CWP 出艙救援] 等待：{patient.Name} 附近還有 {enemy.DisplayName}（{gap / 100f:0} 公尺{(bleeding ? "，傷患在失血，只等貼身的敵人" : "")}）", Color.Orange);
                    }
                    continue;
                }
                waitNoted.Remove(patient);
                var rescuer = PickRescuer(patient);
                if (rescuer?.AIController is not HumanAIController ai)
                {
                    waits[patient] = ("沒有能出艙的人（缺潛水裝或都在忙）", now + NoRescuerRecheck);
                    if (!noRescuerNoted.TryGetValue(patient, out double noted) || now - noted > WaitNote)
                    {
                        noRescuerNoted[patient] = now;
                        DebugConsole.NewMessage($"[CWP 出艙救援] {patient.Name} 倒在船外，但沒有能出艙的人（缺潛水裝或都在忙）", Color.Orange);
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
                Speech.Say(rescuer, Talk.Report, Topic.Rescue, $"我出去把 {patient.DisplayName} 帶回來！", $"cwpoutsiderescue{patient.ID}", 60f);
                float meters = Vector2.Distance(rescuer.WorldPosition, patient.WorldPosition) / 100f;
                DebugConsole.NewMessage($"[CWP 出艙救援] {rescuer.Name} → 出艙救 {patient.Name}（{meters:0} 公尺）", Color.LightGreen);
            }
        }

        /// <summary>A downed crew member in the water within range of the main sub.</summary>
        private static bool IsCandidate(Character c, out float distance)
        {
            distance = float.MaxValue;
            if (c == null || c.Removed || c.IsDead || !c.IsHuman || !c.IsOnPlayerTeam || !c.IsIncapacitated) { return false; }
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

        /// <summary>The nearest active hostile within <paramref name="range"/> of the position.</summary>
        /// <summary>With the patient bleeding out, only a hostile this close holds a rescue back.</summary>
        private const float CriticalHostileGap = 500f;

        /// <summary>Still bleeding, or already past zero vitality, or dying by the forecast: minutes, not more.</summary>
        internal static bool BleedingOut(Character patient) => patient.Bleeding > 5f || patient.Vitality < 0f || Triage.Urgent(patient);

        internal static bool NearestHostile(Vector2 position, float range, out Character enemy, out float distance)
        {
            enemy = null;
            distance = range;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || !WorldState.IsHostile(c)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, position);
                if (d >= distance) { continue; }
                enemy = c;
                distance = d;
            }
            return enemy != null;
        }

        private static Character PickRescuer(Character patient)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == patient || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                if (IsRescuer(c) || BuddyAid.IsHelping(c) || SelfRescue.IsBreaching(c) || FireFighting.IsAssigned(c)) { continue; }
                var manager = ai.ObjectiveManager;
                if (Escort.HasActiveOrders(manager)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && (current is AIObjectiveCombat || current.Priority >= Priority || manager.IsOrder(current))) { continue; }
                bool outside = c.Submarine == null && c.CurrentHull == null;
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
        private static bool SuitObtainable(Character c)
        {
            bool Usable(Item i) => !i.Removed && i.Condition > 0f && i.HasTag(Tags.HeavyDivingGear) &&
                AIObjectiveFindDivingGear.IsSuitablePressureProtection(i, Tags.HeavyDivingGear, c);
            if (c.Inventory?.FindItem(i => Usable(i) && HasTank(i), recursive: true) != null) { return true; }
            bool tankAboard = Item.ItemList.Any(i => !i.Removed && i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= MinTank &&
                i.GetRootInventoryOwner() is not Character && TaskSpawner.IsRestockSource(i, c));
            return Item.ItemList.Any(i => Usable(i) && i.GetRootInventoryOwner() is not Character && TaskSpawner.IsRestockSource(i, c) && (tankAboard || HasTank(i)));
        }

        /// <summary>Dry, breathable, no fire, no lethal pressure, no enemy: a patient can be treated here.</summary>
        internal static bool Livable(Hull hull) =>
            hull != null && !hull.Removed && hull.WaterPercentage < 40f && hull.OxygenPercentage >= 30f && hull.LethalPressure <= 0f &&
            hull.FireSources.Count == 0 && !Character.CharacterList.Any(c => WorldState.IsHostile(c) && (c.CurrentHull ?? c.AnimController?.CurrentHull) == hull);

        /// <summary>A proper room: livable and no airlock or wet room.</summary>
        internal static bool Settled(Hull hull) => Livable(hull) && !hull.IsWetRoom && !hull.IsAirlock && hull.WaterPercentage < 10f;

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
                if (Running(job, now)) { continue; }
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
                if (!failed) { DebugConsole.NewMessage($"[CWP 出艙救援] {job.Rescuer.Name} 被更急的事拉走或無法行動 → 換人救 {pair.Key.Name}", Color.LightBlue); }
            }
        }
    }

    /// <summary>
    /// Gets a diving suit, swims out to the downed crewmate, grabs them and drags them into a livable room of the main
    /// sub (the nearest one to where they were, not the airlock), then lets go.
    /// </summary>
    internal sealed class AIObjectiveOutsideRescue : AIObjective
    {
        private const double Timeout = 180.0;
        private const double EscortTimeout = 480.0;
        private const double CheckInterval = 0.5;
        private const float AbortGap = 800f;
        private const float LowTank = 10f;
        private const double LowAirLimit = 4.0;
        private const double RetryDelay = 2.0;
        private const double ArrivedLimit = 8.0;
        private const int MaxGearTries = 2;
        private const int MaxGoToFailures = 3;
        private const int MaxDestinations = 4;
        private const int MaxLostGrips = 4;

        public override Identifier Identifier { get; set; } = "cwp outside rescue".ToIdentifier();
        public override bool ForceRun => true;
        // Grab as soon as the patient is within reach, not only when the walk ends.
        public override bool ConcurrentObjectives => true;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;

        public readonly Character Patient;
        /// <summary>Run by an escort out with the patient (as its sub-objective), not dispatched from the sub.</summary>
        public bool ByEscort { get; set; }
        public bool Finished { get; private set; }
        public bool Succeeded { get; private set; }
        public bool Failed { get; private set; }
        public string FailReason { get; private set; }
        private readonly double started = Timing.TotalTime;
        private readonly HashSet<Hull> badHulls = new HashSet<Hull>();
        private AIObjectiveFindDivingGear findGear;
        private AIObjectiveGoTo goTo;
        private Hull destination;
        private bool tripStarted;
        private bool wasHolding;
        private bool arrived;
        private double arrivedAt;
        private double nextCheck;
        private double nextGoTo;
        private double nextDestinationCheck;
        private double lowAir;
        private int gearTries;
        private int goToFailures;
        private int destinations;
        private int lostGrips;

        public AIObjectiveOutsideRescue(Character character, AIObjectiveManager objectiveManager, Character patient)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Finished)
            {
                if (!Abandon) { IsCompleted = true; }
                Priority = 0f;
            }
            else if (!Config.Enabled || (ByEscort ? !Escort.Settings.Enabled : !OutsideRescue.Settings.Enabled))
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Evaluate(Timing.TotalTime);
                Priority = Finished || Abandon ? 0f : OutsideRescue.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Finished && !Abandon;

        private bool SuitReady() =>
            HumanAIController.HasDivingSuit(character, AIObjectiveFindDivingGear.GetMinOxygen(character), true, true);

        private void Evaluate(double now)
        {
            if (now < nextCheck) { return; }
            nextCheck = now + CheckInterval;
            if (Patient == null || Patient.Removed || Patient.IsDead) { Fail("傷患已死亡或消失"); return; }
            if (!Patient.IsIncapacitated) { Succeed("已經恢復行動，不用拖了"); return; }
            // An escort may start inside a wreck or ruin (not "available" to the crew there, but able).
            if ((!ByEscort && !WorldState.IsAvailable(character)) || character.IsIncapacitated || !WorldState.HasHands(character, both: true)) { Fail("救援者無法行動"); return; }
            // Out of a ruin and home from there takes an escort longer than fetching someone next to the sub.
            double limit = ByEscort ? EscortTimeout : Timeout;
            if (now - started > limit) { Fail($"超時（{limit:0} 秒）"); return; }
            if (tripStarted)
            {
                if (DivingGear.WornDivingGear(character, out float tank) == null || !HumanAIController.HasDivingSuit(character, 0f, false, false))
                {
                    Fail("潛水衣不在身上");
                    return;
                }
                if (tank < LowTank) { Fail($"氧氣瓶快沒了（{tank:0}%）"); return; }
                lowAir = character.IsLowInOxygen ? lowAir + CheckInterval : 0.0;
                if (lowAir > LowAirLimit) { Fail("救援者缺氧"); return; }
            }
            // Boarders inside are the combat logic's business; out in the water the rescue stops.
            if (character.CurrentHull == null || Patient.CurrentHull == null)
            {
                if (OutsideRescue.NearestHostile(Patient.WorldPosition, AbortGap, out var enemy, out float gap) ||
                    OutsideRescue.NearestHostile(character.WorldPosition, AbortGap, out enemy, out gap))
                {
                    Fail($"{enemy.DisplayName} 靠近了（{gap / 100f:0} 公尺）");
                }
            }
        }

        public override void Act(float deltaTime)
        {
            if (Finished) { return; }
            double now = Timing.TotalTime;
            if (!tripStarted)
            {
                if (!SuitReady())
                {
                    RemoveSubObjective(ref goTo);
                    if (gearTries >= MaxGearTries)
                    {
                        Fail("拿不到潛水衣");
                        return;
                    }
                    TryAddSubObjective(ref findGear,
                        () => new AIObjectiveFindDivingGear(character, needsDivingSuit: true, objectiveManager, 1f),
                        onCompleted: () =>
                        {
                            RemoveSubObjective(ref findGear);
                            gearTries++;
                        },
                        onAbandon: () => Fail("拿不到潛水衣"));
                    return;
                }
                RemoveSubObjective(ref findGear);
                tripStarted = true;
            }

            var patientHull = Patient.CurrentHull;
            if (patientHull != null && character.CurrentHull != null && WorldState.IsCrewSub(Patient.Submarine) && Accepts(patientHull))
            {
                Succeed(null);
                return;
            }

            bool holding = character.SelectedCharacter == Patient;
            if (wasHolding && !holding)
            {
                Vector2 apart = Patient.WorldPosition - character.WorldPosition;
                var node = HumanAIController?.PathSteering?.CurrentPath?.CurrentNode;
                DebugConsole.NewMessage($"[CWP 出艙救援] {character.Name} 抓不住 {Patient.Name}（第 {lostGrips + 1} 次，差 ({apart.X / 100f:0.0}, {apart.Y / 100f:0.0}) 公尺，" +
                    $"在 {Storage.HullName(character.CurrentHull)}，{(character.IsClimbing ? "爬梯子" : character.AnimController.InWater ? "游泳" : "走路")}{(LocalPath.Active(character) ? "、正在繞過邊緣" : "")}" +
                    $"{(node == null ? "" : $"，下一點 #{node.ID}{(node.Ladders != null ? "（梯子）" : "")}{(node.ConnectedDoor != null ? "（門）" : "")}")}）", Color.Gray);
            }
            // Out of a site there are more narrow spots than next to the sub (a beacon's airlock: 12 lost grips, home all the same).
            if (wasHolding && !holding && ++lostGrips > (ByEscort ? MaxLostGrips * 4 : MaxLostGrips))
            {
                Fail("一直抓不住傷患");
                return;
            }
            wasHolding = holding;
            if (!holding)
            {
                if (!character.CanInteractWith(Patient))
                {
                    arrived = false;
                    Approach(now);
                    return;
                }
                RemoveSubObjective(ref goTo);
                character.SelectCharacter(Patient);
                wasHolding = true;
                if (destination == null) { DebugConsole.NewMessage($"[CWP 出艙救援] {character.Name} 抓住了 {Patient.Name}，往船內拖", Color.LightGreen); }
            }
            BringIn(now);
        }

        /// <summary>For the log of someone stuck with a body in tow: where it is and whether vanilla pulls it at all. Empty otherwise.</summary>
        internal static string TowState(Character bot)
        {
            var body = bot.SelectedCharacter;
            if (body == null || !body.IsIncapacitated) { return ""; }
            Vector2 apart = body.WorldPosition - bot.WorldPosition;
            return $"｜拖著 {body.Name}（差 ({apart.X / 100f:0.0}, {apart.Y / 100f:0.0}) 公尺，{(bot.AnimController.SimplePhysicsEnabled ? "簡化物理：拉不動" : "完整物理")}）";
        }

        private void Approach(double now)
        {
            if (goTo != null && goTo.Target != Patient) { RemoveSubObjective(ref goTo); }
            if (now < nextGoTo) { return; }
            // Follow-style go-to: leaves through an airlock to a target in the water, steers through open gaps, and
            // doesn't give up on a flooded room (the rescuer wears a suit).
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(Patient, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 90f)
                {
                    AllowGoingOutside = true,
                    IsFollowOrder = true,
                    SpeakIfFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++goToFailures >= MaxGoToFailures) { Fail($"走不到 {Patient.Name} 身邊"); }
                });
        }

        private void BringIn(double now)
        {
            if (destination != null && now >= nextDestinationCheck)
            {
                nextDestinationCheck = now + RetryDelay;
                if (!OutsideRescue.Livable(destination)) { DropDestination(); }
            }
            if (destination == null)
            {
                destination = PickDestination();
                if (destination == null)
                {
                    Fail("船內沒有安全的房間可以安置");
                    return;
                }
                arrived = false;
                arrivedAt = 0.0;
                DebugConsole.NewMessage($"[CWP 出艙救援] {character.Name} 帶 {Patient.Name} 去 {destination.DisplayName.Value}", Color.LightGreen);
            }
            if (goTo != null && goTo.Target != destination) { RemoveSubObjective(ref goTo); }
            if (arrived)
            {
                // At the room but the patient isn't in it (stuck in the door).
                if (arrivedAt <= 0.0) { arrivedAt = now; }
                if (now - arrivedAt > ArrivedLimit) { Fail("拖不進房間"); }
                return;
            }
            if (now < nextGoTo) { return; }
            // Like find safety: from outside the way in may lead through an airlock.
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(destination, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 250f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    // From just outside a small hatch room it's close enough to the centre: that isn't in yet.
                    requiredCondition = () => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine)
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    arrived = true;
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    DropDestination();
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++destinations >= MaxDestinations) { Fail("進不了船內（路線不通）"); }
                });
        }

        private void DropDestination()
        {
            if (destination != null) { badHulls.Add(destination); }
            destination = null;
            RemoveSubObjective(ref goTo);
        }

        /// <summary>Patient is in a proper room, or in the room it was dragged to as long as that is livable.</summary>
        private bool Accepts(Hull hull) => OutsideRescue.Settled(hull) || (arrived && OutsideRescue.Livable(hull));

        /// <summary>The proper room (no airlock, dry) nearest to the patient; any livable room if there is none.</summary>
        private Hull PickDestination()
        {
            var ai = HumanAIController;
            Hull best = null;
            float bestScore = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || badHulls.Contains(hull) || ai.UnreachableHulls.Contains(hull)) { continue; }
                if (!OutsideRescue.Livable(hull)) { continue; }
                float score = Vector2.Distance(hull.WorldPosition, Patient.WorldPosition);
                if (!OutsideRescue.Settled(hull)) { score += 100000f; }
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            return best;
        }

        private void Release()
        {
            if (character.SelectedCharacter == Patient) { character.DeselectCharacter(); }
        }

        private void Succeed(string note)
        {
            if (Finished) { return; }
            Finished = true;
            Succeeded = true;
            IsCompleted = true;
            Release();
            string room = Patient.CurrentHull?.DisplayName.Value;
            if (note == null && room != null)
            {
                Speech.Say(character, Talk.Help, Topic.Rescue, $"{Patient.DisplayName} 已帶回船內（{room}），需要治療！", $"cwpoutsiderescuedone{Patient.ID}", 60f);
                DebugConsole.NewMessage($"[CWP 出艙救援] {character.Name} 把 {Patient.Name} 帶回船內（{room}），交給急救", Color.LightGreen);
            }
            else
            {
                DebugConsole.NewMessage($"[CWP 出艙救援] {character.Name} 與 {Patient.Name}：{note ?? "完成"}", Color.LightGreen);
            }
        }

        private void Fail(string reason)
        {
            if (Finished) { return; }
            Finished = true;
            Failed = true;
            FailReason = reason;
            Abandon = true;
            Release();
            DebugConsole.NewMessage($"[CWP 出艙救援] {character.Name} 放棄救 {Patient?.Name}：{reason}", Color.Orange);
        }

        public override void Reset()
        {
            base.Reset();
            findGear = null;
            goTo = null;
        }
    }
}
