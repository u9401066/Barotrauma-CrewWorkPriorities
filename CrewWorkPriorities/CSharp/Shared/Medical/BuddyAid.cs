using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Crewmates looking out for each other. Vanilla rescue drags the downed to a safe room (often there is none in a
    /// flood) and only refills a worn suit's tank: nobody puts a mask on a drowning crewmate or hands one to a player.
    /// Here the nearest free bot brings a mask (a suit under lethal pressure, a fresh tank for empty gear) and puts it
    /// on the downed, or hands it to a player without one. A bot radioing that a door won't open gets a crewmate on
    /// the other side to press its button and, if that does nothing, to cut it open (never letting water into a drier
    /// room). A helper pulled away by something more urgent is replaced.
    /// </summary>
    internal static class BuddyAid
    {
        /// <summary>&lt;BuddyAid&gt;: crewmates bring air to the downed (and to players), and open or cut doors for a bot radioing for help.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Players = true;
            public static bool Doors = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Players = r.Bool("players", true);
                Doors = r.Bool("doors", true);
            }
        }

        public enum Need { None, Mask, Suit, Tank }

        private const float MaxDistance = 3000f;
        internal const float HandRange = 130f;
        private const float LowAir = 30f;
        private const float EmptyTank = 5f;
        private const float FullTank = 50f;
        /// <summary>A player only gets gear once they start running out of breath (not for a quick dip).</summary>
        private const float PlayerBreath = 80f;
        private const double FailCooldown = 30.0;
        private const double GivenCooldown = 60.0;
        private const double NoneAboardCooldown = 120.0;
        private const double RequestLife = 120.0;
        /// <summary>Helper pulled away this long (something more urgent): someone else goes.</summary>
        private const double PreemptLimit = 20.0;
        /// <summary>Wait before picking another helper after one was pulled away (or the need changed).</summary>
        private const double ReassignDelay = 2.0;
        /// <summary>A stuck crewmate this far from the door has found another way.</summary>
        internal const float StuckRange = 600f;

        private sealed class Job
        {
            public Character Helper;
            public AIObjective Objective;
            public double LastCurrent;
        }

        private static readonly Dictionary<Character, Job> airJobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, Job> doorJobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, (Door Door, double Time)> requests = new Dictionary<Character, (Door, double)>();
        private static readonly Dictionary<Character, double> airCooldown = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> doorCooldown = new Dictionary<Character, double>();

        /// <summary>Above dragging the downed (top + 0.75): without air nothing else helps. Below player orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.8f, AIObjectiveManager.LowestOrderPriority - 0.1f);

        /// <summary>Stuck outside the air runs out; stuck inside is an inconvenience.</summary>
        private static float DoorPriority(Character stuck) => stuck.CurrentHull == null ? Priority : Config.TopPriority - 0.5f;

        public static void Reset()
        {
            airJobs.Clear();
            doorJobs.Clear();
            requests.Clear();
            airCooldown.Clear();
            doorCooldown.Clear();
        }

        public static void RequestDoor(Character stuck, Door door)
        {
            if (!Settings.Enabled || !Settings.Doors || doorJobs.ContainsKey(stuck)) { return; }
            requests[stuck] = (door, Timing.TotalTime);
        }

        public static bool IsHelping(Character c) =>
            airJobs.Values.Any(j => j.Helper == c) || doorJobs.Values.Any(j => j.Helper == c);

        /// <summary>Called once per second from <see cref="DamageControl.Refresh"/>.</summary>
        public static void Update()
        {
            if (!Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            PruneAir(now);
            PruneDoors(now);
            if (!Config.Enabled || !Settings.Enabled) { return; }

            foreach (var patient in Character.CharacterList)
            {
                if (airJobs.ContainsKey(patient) || (airCooldown.TryGetValue(patient, out double until) && now < until)) { continue; }
                var need = NeedOf(patient);
                if (need == Need.None) { continue; }
                // Only what the crew knows about: a downed crewmate must have been noticed (a player is seen by whoever is near).
                if (patient.IsIncapacitated && !Awareness.Known(Awareness.Kind.Patient, patient)) { continue; }
                // A carrier wearing its own gear can go straight in; one without would put the carried one on itself.
                var helper = PickHelper(patient, patient.WorldPosition, Priority,
                    c => Carried(c, need) == null ? 0f : HumanAIController.HasDivingGear(c, 0f, true) ? -1000f : -150f);
                if (helper?.AIController is not HumanAIController ai) { continue; }
                if (Carried(helper, need) == null && !Item.ItemList.Any(i => Fetchable(i, helper, need)))
                {
                    airCooldown[patient] = now + NoneAboardCooldown;
                    DebugConsole.NewMessage($"[CWP 互助] {patient.Name} 需要{NeedName(need)}，但船上沒有可用的（要有氧氣瓶）", Color.Orange);
                    continue;
                }
                var objective = new AIObjectiveBuddyAir(helper, ai.ObjectiveManager, patient, need);
                ai.ObjectiveManager.AddObjective(objective);
                airJobs[patient] = new Job { Helper = helper, Objective = objective, LastCurrent = now };
                string state = patient.IsIncapacitated ? "倒地沒有空氣" : "沒有潛水裝快沒氣了";
                DebugConsole.NewMessage($"[CWP 互助] {patient.Name} {state} → {helper.Name} 帶{NeedName(need)}過去", Color.LightBlue);
            }

            foreach (var pair in requests.ToList())
            {
                var stuck = pair.Key;
                var door = pair.Value.Door;
                if (now - pair.Value.Time > RequestLife || stuck.Removed || stuck.IsDead || door.Item.Removed || door.CanBeTraversed || doorJobs.ContainsKey(stuck))
                {
                    requests.Remove(stuck);
                    continue;
                }
                if (doorCooldown.TryGetValue(stuck, out double until) && now < until) { continue; }
                var side = FarSide(door, stuck);
                if (side == null || !WorldState.IsCrewSub(side.Submarine))
                {
                    requests.Remove(stuck);
                    continue;
                }
                // Same water rule as cutting: never let the sea or a flooded room into a drier one.
                if (!SelfRescue.SafeToOpen(door, SelfRescue.OutOfAir(stuck)))
                {
                    requests.Remove(stuck);
                    DebugConsole.NewMessage($"[CWP 互助] {stuck.Name} 卡在 {SelfRescue.Name(door)}，但打開會讓水灌進較乾的艙房 → 不幫開", Color.Orange);
                    continue;
                }
                float priority = DoorPriority(stuck);
                var helper = PickHelper(stuck, door.Item.WorldPosition, priority, c => c.CurrentHull == side ? -300f : 0f);
                if (helper?.AIController is not HumanAIController ai) { continue; }
                requests.Remove(stuck);
                var objective = new AIObjectiveOpenDoor(helper, ai.ObjectiveManager, door, stuck, side, priority);
                ai.ObjectiveManager.AddObjective(objective);
                doorJobs[stuck] = new Job { Helper = helper, Objective = objective, LastCurrent = now };
                Speech.Say(helper, Talk.Report, Topic.Buddy, $"{stuck.Name}，等一下，我去另一邊幫你開{door.Item.Name}！", "cwpbuddydoor", 60f);
                DebugConsole.NewMessage($"[CWP 互助] {stuck.Name} 卡在 {SelfRescue.Name(door)} → {helper.Name} 去另一側（{side.DisplayName.Value}）按開關", Color.LightBlue);
            }
        }

        /// <summary>
        /// Still on it: not done, the helper able and its objective in place, and actually working on it (not pulled
        /// away by an order, or by something more urgent for longer than <see cref="PreemptLimit"/>).
        /// </summary>
        private static bool Running(Job job, double now)
        {
            if (job.Objective.IsCompleted || job.Objective.Abandon || !job.Helper.IsBot || !WorldState.IsAvailable(job.Helper) ||
                job.Helper.AIController is not HumanAIController ai || !ai.ObjectiveManager.Objectives.Contains(job.Objective)) { return false; }
            var current = ai.ObjectiveManager.CurrentObjective;
            if (current == job.Objective)
            {
                job.LastCurrent = now;
                return true;
            }
            return !(current != null && ai.ObjectiveManager.IsOrder(current)) && now - job.LastCurrent < PreemptLimit;
        }

        private static void PruneAir(double now)
        {
            foreach (var pair in airJobs.ToList())
            {
                var job = pair.Value;
                if (Running(job, now)) { continue; }
                airJobs.Remove(pair.Key);
                if (job.Objective.IsCompleted)
                {
                    airCooldown[pair.Key] = now + GivenCooldown;
                    continue;
                }
                bool failed = job.Objective is AIObjectiveBuddyAir air && air.Failed;
                bool pulled = !job.Objective.Abandon;
                job.Objective.Abandon = true;
                // Only a real failure waits; pulled away or a changed need picks again right away.
                airCooldown[pair.Key] = now + (failed ? FailCooldown : ReassignDelay);
                if (pulled) { DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 被更急的事拉走或無法行動 → 換人幫 {pair.Key.Name}", Color.LightBlue); }
            }
        }

        private static void PruneDoors(double now)
        {
            foreach (var pair in doorJobs.ToList())
            {
                var stuck = pair.Key;
                var job = pair.Value;
                if (Running(job, now)) { continue; }
                doorJobs.Remove(stuck);
                var open = job.Objective as AIObjectiveOpenDoor;
                var door = open?.Door ?? (job.Objective as AIObjectiveBreach)?.Door;
                bool ended = job.Objective.Abandon || job.Objective.IsCompleted;
                job.Objective.Abandon = true;
                if (door == null || stuck.Removed || stuck.IsDead) { continue; }
                if (door.CanBeTraversed)
                {
                    SelfRescue.Unblock(stuck);
                    if (open != null) { DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 幫 {stuck.Name} 打開了 {SelfRescue.Name(door)}", Color.LightGreen); }
                    continue;
                }
                if (!ended)
                {
                    // Pulled away (an order, something more urgent): another crewmate takes over.
                    requests[stuck] = (door, now);
                    doorCooldown[stuck] = now + ReassignDelay;
                    DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 被更急的事拉走或無法行動 → 換人幫 {stuck.Name} 開 {SelfRescue.Name(door)}", Color.LightBlue);
                    continue;
                }
                doorCooldown[stuck] = now + FailCooldown;
                if (open != null && open.Moot) { continue; }
                // The button did nothing (interlock, broken wiring): cut it open from this side.
                if (open != null && open.PressFailed && StartCut(job.Helper, stuck, door, open.HelpPriority)) { continue; }
                if (open != null) { DebugConsole.NewMessage($"[CWP 互助] {job.Helper.Name} 沒能幫 {stuck.Name} 打開 {SelfRescue.Name(door)}{(open.PressFailed ? "（按開關沒反應，也沒辦法切開）" : "")}", Color.Orange); }
            }
        }

        private static bool StartCut(Character helper, Character stuck, Door door, float priority)
        {
            if (!SelfRescue.Settings.CutDoors || !helper.IsBot || !WorldState.IsAvailable(helper) || helper.AIController is not HumanAIController ai) { return false; }
            // Same rule as cutting for oneself: no dry room flooded, unless the crewmate outside runs out of air.
            bool urgent = SelfRescue.OutOfAir(stuck);
            if (!SelfRescue.CanCut(door, helper, urgent)) { return false; }
            var cutter = SelfRescue.FindCutter(helper, fetch: true);
            if (cutter == null) { return false; }
            var breach = new AIObjectiveBreach(helper, ai.ObjectiveManager, cutter, door) { Helping = stuck, HelpPriority = priority, Urgent = urgent };
            ai.ObjectiveManager.AddObjective(breach);
            doorJobs[stuck] = new Job { Helper = helper, Objective = breach, LastCurrent = Timing.TotalTime };
            Speech.Say(helper, Talk.Report, Topic.Buddy, $"{door.Item.Name}按了沒反應，我用{cutter.Item.Name}切開它，之後要修！", "cwpbuddycut", 60f);
            DebugConsole.NewMessage($"[CWP 互助] {SelfRescue.Name(door)} 按開關沒反應 → {helper.Name} 用 {cutter.Item.Name} 幫 {stuck.Name} 切開", Color.LightBlue);
            return true;
        }

        internal static void BreachDone(Character helper, Character stuck, bool success, string text)
        {
            if (success) { SelfRescue.Unblock(stuck); }
            else { doorCooldown[stuck] = Timing.TotalTime + FailCooldown; }
            DebugConsole.NewMessage($"[CWP 互助] {helper.Name} 幫 {stuck.Name}：{text}", success ? Color.LightGreen : Color.Orange);
        }

        /// <summary>The room on the other side of the door from the stuck crewmate (outside: the room behind it).</summary>
        private static Hull FarSide(Door door, Character stuck)
        {
            var hulls = door.LinkedGap?.linkedTo.OfType<Hull>().ToList();
            if (hulls == null || hulls.Count == 0) { return null; }
            var side = hulls.Count == 1 ? hulls[0] : hulls
                .Where(h => h != stuck.CurrentHull)
                .OrderByDescending(h => Vector2.DistanceSquared(h.WorldPosition, stuck.WorldPosition))
                .FirstOrDefault();
            return side == stuck.CurrentHull ? null : side;
        }

        /// <summary>What the crewmate is missing to breathe; only the downed, and players (bots fetch their own).</summary>
        public static Need NeedOf(Character c)
        {
            if (c == null || c.Removed || c.IsDead || !c.NeedsAir || !(c.IsOnPlayerTeam || Passengers.IsPassenger(c)) || c.CurrentHull is not Hull hull) { return Need.None; }
            if (!WorldState.IsCrewSub(c.Submarine) || c.Inventory == null) { return Need.None; }
            bool downed = c.IsIncapacitated;
            if (!downed && (c.IsBot || !Settings.Players)) { return Need.None; }
            // A downed passenger gets air like a crewmate (their own AI can't fetch it).
            if (downed && c.IsBot && !Config.IsManagedBot(c) && !Passengers.IsPassenger(c)) { return Need.None; }
            bool noAir = c.AnimController.HeadInWater || hull.OxygenPercentage < LowAir;
            bool lethal = hull.LethalPressure > 0f;
            if (DivingGear.WornDivingGear(c, out float level) != null)
            {
                // A player still breathing fine, or with a full spare, swaps the tank himself.
                if (noAir && level <= EmptyTank && (downed || (c.Oxygen <= PlayerBreath &&
                    c.Inventory.FindItem(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= FullTank, recursive: true) == null))) { return Need.Tank; }
                // A mask doesn't hold the pressure.
                if (!lethal || HumanAIController.HasDivingSuit(c, 0f, false, true)) { return Need.None; }
                return downed || c.Inventory.FindItem(i => i.HasTag(Tags.HeavyDivingGear) && HasTank(i), recursive: true) == null ? Need.Suit : Need.None;
            }
            if (!noAir || (!downed && c.Oxygen > PlayerBreath) || (!downed && CarriesGear(c))) { return Need.None; }
            return lethal ? Need.Suit : Need.Mask;
        }

        private static bool CarriesGear(Character c) =>
            c.Inventory.FindItem(i => (i.HasTag(Tags.LightDivingGear) || i.HasTag(Tags.HeavyDivingGear)) && HasTank(i), recursive: true) != null;

        private static bool HasTank(Item item) =>
            item.OwnInventory?.AllItems.Any(i => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage > EmptyTank) == true;

        internal static Identifier TagOf(Need need) => need switch
        {
            Need.Suit => Tags.HeavyDivingGear,
            Need.Tank => Tags.OxygenSource,
            _ => Tags.LightDivingGear
        };

        internal static string NeedName(Need need) => need switch
        {
            Need.Suit => "潛水衣",
            Need.Tank => "氧氣瓶",
            _ => "潛水面罩"
        };

        internal static bool Suitable(Item i, Need need) => !i.Removed && i.Condition > 0f && need switch
        {
            Need.Mask => i.HasTag(Tags.LightDivingGear) && HasTank(i),
            Need.Suit => i.HasTag(Tags.HeavyDivingGear) && HasTank(i),
            // Loose or on a shelf, never out of someone's gear or tool.
            Need.Tank => i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= FullTank && (i.Container == null || i.Container.GetComponent<Pickable>() == null),
            _ => false
        };

        private static readonly InvSlotType[] WornSlots = { InvSlotType.Head, InvSlotType.OuterClothes, InvSlotType.InnerClothes };

        /// <summary>A suitable item the helper carries but doesn't wear itself.</summary>
        internal static Item Carried(Character c, Need need)
        {
            var inv = c.Inventory;
            return inv?.FindItem(i => Suitable(i, need) && !WornSlots.Any(s => inv.GetItemInLimbSlot(s) == i), recursive: true);
        }

        /// <summary>Something the helper may fetch for the crewmate: lying aboard our own sub, in nobody's hands.</summary>
        internal static bool Fetchable(Item i, Character helper, Need need) =>
            Suitable(i, need) && i.GetRootInventoryOwner() is not Character && TaskSpawner.IsRestockSource(i, helper);

        /// <summary>The nearest managed bot with nothing more urgent (or an order) on its hands.</summary>
        private static Character PickHelper(Character target, Vector2 pos, float priority, Func<Character, float> bonus)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == target || !c.IsBot || !WorldState.IsAvailable(c) || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                if (c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine) || IsHelping(c) || OutsideRescue.IsRescuer(c)) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current != null && (current.Priority >= priority || ai.ObjectiveManager.IsOrder(current))) { continue; }
                float score = Vector2.Distance(c.WorldPosition, pos);
                if (score > MaxDistance) { continue; }
                // Already suited up: can wade straight in. Battle stations go last.
                if (HumanAIController.HasDivingGear(c, 0f, true)) { score -= 300f; }
                if (Gunnery.HoldsPost(c)) { score += 500f; }
                score += bonus(c);
                if (score < bestScore)
                {
                    best = c;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>
        /// Puts the gear on the downed, or into a conscious player's backpack (at their feet if it's full: a player's
        /// worn items are never touched). Null if it didn't work.
        /// </summary>
        internal static string Give(Character helper, Character patient, Need need, Item item)
        {
            var inv = patient.Inventory;
            if (inv == null) { return null; }
            if (need == Need.Tank)
            {
                var gear = DivingGear.WornDivingGear(patient, out _);
                var container = gear?.GetComponent<ItemContainer>();
                if (container == null) { return null; }
                var old = container.Inventory.AllItems.Where(i => i.HasTag(Tags.OxygenSource)).ToList();
                foreach (var tank in old) { tank.Drop(helper); }
                if (container.Inventory.TryPutItem(item, helper)) { return $"幫 {patient.Name} 的 {gear.Name} 換上新的氧氣瓶"; }
                // Didn't fit: the old tanks go back in.
                foreach (var tank in old) { container.Inventory.TryPutItem(tank, helper); }
                return null;
            }
            if (!patient.IsIncapacitated)
            {
                if (inv.TryPutItem(item, helper, new[] { InvSlotType.Any })) { return $"把 {item.Name} 交給 {patient.Name}"; }
                item.Drop(helper);
                return $"{patient.Name} 背包滿了，把 {item.Name} 放在他腳邊";
            }
            var slots = item.AllowedSlots.Where(s => s != InvSlotType.Any).ToList();
            if (slots.Count == 0) { return null; }
            // Make room: whatever is in the way goes into the pockets, or on the floor.
            foreach (InvSlotType flag in Enum.GetValues(typeof(InvSlotType)))
            {
                if (flag == InvSlotType.None || flag == InvSlotType.Any || !slots[0].HasFlag(flag)) { continue; }
                var old = inv.GetItemInLimbSlot(flag);
                if (old == null || old == item) { continue; }
                if (!inv.TryPutItem(old, helper, new[] { InvSlotType.Any })) { old.Drop(helper); }
            }
            return inv.TryPutItem(item, helper, slots) ? $"幫 {patient.Name} 戴上 {item.Name}" : null;
        }
    }

    /// <summary>
    /// Gets its own diving gear if the crewmate's room needs it, fetches a mask/suit/tank (unless carrying one),
    /// walks to the crewmate and puts it on or hands it over.
    /// </summary>
    internal sealed class AIObjectiveBuddyAir : AIObjective
    {
        private const float TimeLimit = 90f;

        public override Identifier Identifier { get; set; } = "cwp buddy air".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame while walking: hand it over as soon as the crewmate is within reach.
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Character Patient;
        /// <summary>Gave up (not pulled away or no longer needed).</summary>
        public bool Failed { get; private set; }
        private readonly BuddyAid.Need need;
        private readonly double started = Timing.TotalTime;
        private AIObjectiveFindDivingGear ownGear;
        private bool ownGearChecked;
        private AIObjectiveGetItem getGear;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private bool finished;

        public AIObjectiveBuddyAir(Character character, AIObjectiveManager objectiveManager, Character patient, BuddyAid.Need need)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.need = need;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (finished && !Abandon)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || !BuddyAid.Settings.Enabled || BuddyAid.NeedOf(Patient) != need)
            {
                // No longer needed, or something else is (a suit instead of a mask): a new job takes over.
                Priority = 0f;
                Abandon = true;
            }
            else if (Timing.TotalTime - started > TimeLimit * 2f)
            {
                Fail("超時（一直被更急的事打斷）");
                Priority = 0f;
            }
            else
            {
                Priority = Abandon ? 0f : BuddyAid.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                Fail("超時");
                return;
            }
            // Own gear first: on the way vanilla would put on the very mask meant for the crewmate.
            if (!ownGearChecked)
            {
                bool needsSuit = false;
                if (ownGear == null && !NeedsOwnGear(out needsSuit))
                {
                    ownGearChecked = true;
                }
                else
                {
                    if (ownGear == null)
                    {
                        RemoveSubObjective(ref getGear);
                        RemoveSubObjective(ref goTo);
                    }
                    TryAddSubObjective(ref ownGear,
                        () => new AIObjectiveFindDivingGear(character, needsSuit, objectiveManager, 1f),
                        onCompleted: () =>
                        {
                            RemoveSubObjective(ref ownGear);
                            ownGearChecked = true;
                        },
                        onAbandon: () => Fail("自己拿不到潛水裝"));
                    return;
                }
            }
            var item = BuddyAid.Carried(character, need);
            if (item == null)
            {
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getGear,
                    () => new AIObjectiveGetItem(character, BuddyAid.TagOf(need), objectiveManager, equip: false, checkInventory: false)
                    {
                        AllowStealing = false,
                        SpeakIfFails = false,
                        ItemFilter = i => BuddyAid.Fetchable(i, character, need)
                    },
                    onCompleted: () => RemoveSubObjective(ref getGear),
                    onAbandon: () => Fail($"拿不到{BuddyAid.NeedName(need)}"));
                return;
            }
            RemoveSubObjective(ref getGear);
            // Within reach and in sight (not through a wall or a closed hatch).
            if (Vector2.DistanceSquared(character.WorldPosition, Patient.WorldPosition) < BuddyAid.HandRange * BuddyAid.HandRange &&
                character.CanSeeTarget(Patient))
            {
                RemoveSubObjective(ref goTo);
                string done = BuddyAid.Give(character, Patient, need, item);
                if (done == null) { Fail($"沒辦法把 {item.Name} 給 {Patient.Name}"); }
                else { Succeed(done); }
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(Patient, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: BuddyAid.HandRange * 0.6f)
                {
                    SpeakIfFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => Fail($"走不到 {Patient.Name} 身邊"));
        }

        /// <summary>The crewmate's room needs diving gear (a suit under pressure) the helper doesn't wear yet.</summary>
        private bool NeedsOwnGear(out bool needsSuit)
        {
            needsSuit = false;
            if (!character.NeedsAir || Patient.CurrentHull == null || HumanAIController == null) { return false; }
            if (!HumanAIController.NeedsDivingGear(Patient.CurrentHull, out needsSuit, objectiveManager)) { return false; }
            return needsSuit ? !HumanAIController.HasDivingSuit(character, 0f, true, true) : !HumanAIController.HasDivingGear(character, 0f, true);
        }

        private void Succeed(string text)
        {
            finished = true;
            IsCompleted = true;
            if (!Patient.IsIncapacitated) { Speech.Say(character, Talk.Help, Topic.Buddy, $"{Patient.Name}，{BuddyAid.NeedName(need)}給你，快戴上！", "cwpbuddyair", 60f); }
            DebugConsole.NewMessage($"[CWP 互助] {character.Name}：{text}", Color.LightGreen);
        }

        private void Fail(string reason)
        {
            if (finished) { return; }
            finished = true;
            Failed = true;
            Abandon = true;
            DebugConsole.NewMessage($"[CWP 互助] {character.Name} 沒能幫 {Patient.Name}：{reason}", Color.Orange);
        }

        public override void Reset()
        {
            base.Reset();
            ownGear = null;
            getGear = null;
            goTo = null;
        }
    }

    /// <summary>Walks to the door's button on the far side from a stuck crewmate and presses it until the door opens.</summary>
    internal sealed class AIObjectiveOpenDoor : AIObjective
    {
        private const int MaxPresses = 3;
        private const float PressInterval = 1.5f;
        private const int MaxApproaches = 3;
        private const float TimeLimit = 60f;

        public override Identifier Identifier { get; set; } = "cwp open door".ToIdentifier();
        public override bool ForceRun => true;
        public override bool ConcurrentObjectives => true;

        public readonly Door Door;
        public readonly Character Stuck;
        public readonly Hull Side;
        public readonly float HelpPriority;
        /// <summary>No reachable button, or pressing it left the door shut.</summary>
        public bool PressFailed { get; private set; }
        /// <summary>No longer wanted: the crewmate moved on, or opening it now would flood a drier room.</summary>
        public bool Moot { get; private set; }
        private readonly double started = Timing.TotalTime;
        private Item button;
        private AIObjectiveGoTo goTo;
        private int presses;
        private int approaches;
        private float pressTimer;
        private float elapsed;

        public AIObjectiveOpenDoor(Character character, AIObjectiveManager objectiveManager, Door door, Character stuck, Hull side, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Door = door;
            Stuck = stuck;
            Side = side;
            HelpPriority = priority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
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
            else if (Timing.TotalTime - started > TimeLimit * 2f)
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

        public override bool CheckObjectiveState() => Door.CanBeTraversed;

        public override void Act(float deltaTime)
        {
            if (Door.Item.Removed || Door.CanBeTraversed) { return; }
            if ((elapsed += deltaTime) > TimeLimit)
            {
                PressFailed = presses > 0;
                Abandon = true;
                return;
            }
            button ??= DoorControl.FindButton(Door, character, Side);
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
                button.TryInteract(character, ignoreRequiredItems: false, forceSelectKey: true, forceUseKey: false);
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
                onAbandon: () =>
                {
                    PressFailed = true;
                    Abandon = true;
                });
            if (approaches > MaxApproaches)
            {
                PressFailed = true;
                Abandon = true;
            }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            button = null;
        }
    }
}
