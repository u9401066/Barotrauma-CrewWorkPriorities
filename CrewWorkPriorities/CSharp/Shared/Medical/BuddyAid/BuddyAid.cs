using Barotrauma;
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
    internal static partial class BuddyAid
    {
        internal static Module Register() => new Module("同伴互助")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("BuddyAid", Settings.Load) },
            // After the treatment bed's prefix: a patient on the way to a bed already goes where there is air.
            Patches = p => p.Patch(typeof(AIObjectiveRescue), "Act", typeof(BuddyAid), prefix: nameof(ToAirPrefix), args: new[] { typeof(float) }, priority: Patcher.Last)
        };

        /// <summary>&lt;BuddyAid&gt;: crewmates bring air to the downed (and to players), and open or cut doors for a bot radioing for help.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Players = true;
            public static bool Doors = true;
            /// <summary>The downed in a room without air are dragged where they can breathe before first aid (2.20.5).</summary>
            public static bool ToAir = true;
            /// <summary>A room with at least this much oxygen (%) is one to take them to.</summary>
            public static float Breathe = 60f;
            /// <summary>Farther than this (m, straight line) a mask is brought instead of dragging.</summary>
            public static float Far = 30f;
            /// <summary>
            /// 2.20.7: a passenger or dweller still on their feet but out of breath gets a mask put on before they collapse
            /// (their own AI doesn't fetch one); false: only once they are down, as before.
            /// </summary>
            public static bool Awake = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Players = r.Bool("players", true);
                Doors = r.Bool("doors", true);
                ToAir = r.Bool("toair", true);
                Breathe = r.Float("breathe", 60f, 31f, 100f);
                Far = r.Float("far", 30f, 1f, 200f);
                Awake = r.Bool("awake", true);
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
        /// <summary>Helper pulled away this long (something more urgent): someone else goes.</summary>
        private const double PreemptLimit = 20.0;
        /// <summary>Wait before picking another helper after one was pulled away (or the need changed).</summary>
        private const double ReassignDelay = 2.0;

        private sealed class Job
        {
            public Character Helper;
            public AIObjective Objective;
            public double LastCurrent;
            /// <summary>2.22.6: granted by the work board (its lease's end forgets it; the prunes leave it alone).</summary>
            public bool Board;
        }

        private static readonly Dictionary<Character, Job> airJobs = new Dictionary<Character, Job>();
        private static readonly Dictionary<Character, double> airCooldown = new Dictionary<Character, double>();

        /// <summary>Above dragging the downed (top + 0.75): without air nothing else helps. Below player orders.</summary>
        public static float Priority => Math.Min(Config.TopPriority + 0.8f, AIObjectiveManager.LowestOrderPriority - 0.1f);

        public static void Reset()
        {
            airJobs.Clear();
            doorJobs.Clear();
            requests.Clear();
            airCooldown.Clear();
            doorCooldown.Clear();
            ResetAir();
            ResetBoard();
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
            // 2.22.6 (rescueboard): the board's job source (Publish) picks the helpers; this own pick is the 2.22.5 path.
            if (OnBoard)
            {
                if (Settings.ToAir) { TellPlayers(now); }
                return;
            }

            foreach (var patient in Character.CharacterList)
            {
                if (airJobs.ContainsKey(patient) || (airCooldown.TryGetValue(patient, out double until) && now < until)) { continue; }
                var need = NeedOf(patient);
                if (need == Need.None) { continue; }
                // Only what the crew knows about: a downed crewmate must have been noticed (a player is seen by whoever is near);
                // an awake passenger or dweller too (2.20.7: heard calling out, seen hurt, told on the radio).
                if ((patient.IsIncapacitated || AwakeOutsider(patient)) && !Awareness.Known(Awareness.Kind.Patient, patient)) { continue; }
                // A carrier wearing its own gear can go straight in; one without would put the carried one on itself.
                Func<Character, float> bonus = c => Carried(c, need) == null ? 0f : HumanAIController.HasDivingGear(c, 0f, true) ? -1000f : -150f;
                // Only a helper that carries one or can fetch one on its side of the dock (vanilla's search doesn't look
                // past it): the nearest bot in a station without masks mustn't leave a player choking while the sub has them.
                var consumer = HomeScope.PlaceOf(patient.Submarine);
                var sideHas = new Dictionary<HomePlace, bool>();
                // 2.22.0.1 (playersuit): for a player a suit without a tank does, with a tank to put in it.
                bool body = BodyOk(patient, need);
                bool CanBring(Character c)
                {
                    if (Carried(c, need) != null) { return true; }
                    var side = HomeScope.PlaceOf(c.Submarine);
                    if (!sideHas.TryGetValue(side, out bool has))
                    {
                        sideHas[side] = has = SideHas(c, need, consumer, body);
                    }
                    return has;
                }
                // Air is a clock on a life: Life class, and the life floor lets a warden go when nobody else can.
                var helper = PickHelper(patient, patient.WorldPosition, Priority, bonus, CanBring, WorkClass.Life, floor: true);
                if (helper == null && PickHelper(patient, patient.WorldPosition, Priority, bonus, cls: WorkClass.Life) is Character nearest)
                {
                    airCooldown[patient] = now + NoneAboardCooldown;
                    // With our station: on no helper's side of the dock.
                    string where = HomeScope.Station == null ? "船上" : $"能去的人那邊（{string.Join("、", sideHas.Keys.Select(HomeScope.PlaceName))}）都";
                    Log.Problem(LogArea.Medical, $"[CWP 互助] {patient.Name} 需要{NeedName(need)}，但{where}沒有可用的（要有氧氣瓶；最近的是 {nearest.Name}）", Color.Orange);
                    continue;
                }
                if (helper?.AIController is not HumanAIController ai) { continue; }
                var objective = new AIObjectiveBuddyAir(helper, ai.ObjectiveManager, patient, need);
                ai.ObjectiveManager.AddObjective(objective);
                airJobs[patient] = new Job { Helper = helper, Objective = objective, LastCurrent = now };
                Claim(airJobs, patient, $"送{NeedName(need)}@{patient.Name}");
                bool early = !patient.IsIncapacitated && need == Need.Suit && EarlySuit(patient, patient.CurrentHull);
                string state = patient.IsIncapacitated ? "倒地沒有空氣" :
                    early ? $"沒有潛水衣，在 {Storage.HullName(patient.CurrentHull)}（{DeadlyText(patient.CurrentHull)}）" : "沒有潛水裝快沒氣了";
                Log.Line($"[CWP 互助] {patient.Name} {state} → {helper.Name} 帶{NeedName(need)}過去{(early ? "（playersuit）" : "")}", Color.LightBlue);
                if (early)
                {
                    Speech.Say(helper, Talk.Report, Topic.Buddy, Lines.Get("ship.playersuit.fetch", "[player]，你沒有潛水衣，我去拿一件給你！", ("player", patient.Name)),
                        $"cwpplayersuit{patient.ID}", 60f);
                }
            }
            if (Settings.ToAir) { TellPlayers(now); }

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
                // At home: the sub, and our station while it is home (2.20.6).
                if (side == null || !HomeScope.IsHome(side.Submarine))
                {
                    requests.Remove(stuck);
                    continue;
                }
                // Same water rule as cutting: never let the sea or a flooded room into a drier one.
                if (!SelfRescue.SafeToOpen(door, SelfRescue.OutOfAir(stuck)))
                {
                    requests.Remove(stuck);
                    Log.Problem(LogArea.Medical, $"[CWP 互助] {stuck.Name} 卡在 {SelfRescue.Name(door)}，但打開會讓水灌進較乾的艙房 → 不幫開", Color.Orange);
                    continue;
                }
                float priority = DoorPriority(stuck);
                var helper = PickHelper(stuck, door.Item.WorldPosition, priority, c => c.CurrentHull == side ? -300f : 0f);
                if (helper?.AIController is not HumanAIController ai) { continue; }
                requests.Remove(stuck);
                var objective = new AIObjectiveOpenDoor(helper, ai.ObjectiveManager, door, stuck, side, priority);
                ai.ObjectiveManager.AddObjective(objective);
                doorJobs[stuck] = new Job { Helper = helper, Objective = objective, LastCurrent = now };
                Claim(doorJobs, stuck, $"幫開門@{stuck.Name}");
                Speech.Say(helper, Talk.Report, Topic.Buddy, $"{stuck.Name}，等一下，我去另一邊幫你開{door.Item.Name}！", "cwpbuddydoor", 60f);
                Log.Detail(LogArea.Medical, $"[CWP 互助] {stuck.Name} 卡在 {SelfRescue.Name(door)} → {helper.Name} 去另一側（{side.DisplayName.Value}）按開關", Color.LightBlue);
            }
        }

        /// <summary>
        /// Still on it: not done, the helper able and its objective in place, and actually working on it (not pulled
        /// away by an order, or by something more urgent for longer than <see cref="PreemptLimit"/>).
        /// </summary>
        private static bool Running(Job job, double now)
        {
            if (job.Objective.IsCompleted || job.Objective.Abandon || !job.Helper.IsBot || !CanHelp(job.Helper) ||
                job.Helper.AIController is not HumanAIController ai || !ai.ObjectiveManager.Objectives.Contains(job.Objective)) { return false; }
            var current = ai.ObjectiveManager.CurrentObjective;
            if (current == job.Objective)
            {
                job.LastCurrent = now;
                return true;
            }
            return !(current != null && ai.ObjectiveManager.IsOrder(current)) && now - job.LastCurrent < PreemptLimit;
        }

        /// <summary>
        /// 2.21: the job just set for <paramref name="key"/> as the helper's Errand lease (one job per helper: its id is the
        /// key), present by the job's own test (at it, or pulled away less than <see cref="PreemptLimit"/>).
        /// </summary>
        private static void Claim(Dictionary<Character, Job> table, Character key, string label)
        {
            var job = table[key];
            // R23 legacy rescueboard
            RosterSweep.Claim(job.Helper, ErrandSource.BuddyAid, job.Helper.ID, label, "BuddyAid", WorkClass.Support, key.CurrentHull, job.Objective,
                held: () => table.TryGetValue(key, out var j) && j == job, lapse: () => job.LastCurrent = double.NegativeInfinity,
                working: () => Running(job, Timing.TotalTime));
        }

        private static void PruneAir(double now)
        {
            foreach (var pair in airJobs.ToList())
            {
                var job = pair.Value;
                if (job.Board || Running(job, now)) { continue; }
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
                if (pulled) { Log.Detail(LogArea.Medical, $"[CWP 互助] {job.Helper.Name} 被更急的事拉走或無法行動 → 換人幫 {pair.Key.Name}", Color.LightBlue); }
            }
        }

        /// <summary>
        /// The nearest managed bot at home's life tier (<see cref="CanHelp"/>, <see cref="HomeScope.IsLifeHome"/>), where it
        /// can walk to the one in need (its sub is theirs or docked to it), with nothing more urgent (or an order) on its
        /// hands, and that <paramref name="accept"/> allows. Life-critical: no sub-first order, the nearest wins.
        /// <paramref name="cls"/>: the work's class for the roster (Life: air); <paramref name="floor"/>: with the life floor's
        /// second pass (a tethered bot goes when nobody else passes this whole test, and hands its tether back).
        /// </summary>
        private static Character PickHelper(Character target, Vector2 pos, float priority, Func<Character, float> bonus, Func<Character, bool> accept = null,
            WorkClass cls = WorkClass.Support, bool floor = false)
        {
            var need = FreeNeed.Legacy(priority, FreeClaims.Buddy | FreeClaims.Rescuer, FreeFlags.AllowOrdered, Hull.FindHull(pos, null, useWorldCoordinates: true), cls);
            return floor ? RosterSweep.PickWithFloor(need, "BuddyAid.PickHelper", n => PickHelper(target, pos, priority, bonus, accept, n))
                : PickHelper(target, pos, priority, bonus, accept, need);
        }

        /// <summary>One pass of <see cref="PickHelper(Character, Vector2, float, Func{Character, float}, Func{Character, bool}, WorkClass, bool)"/> with this need.</summary>
        private static Character PickHelper(Character target, Vector2 pos, float priority, Func<Character, float> bonus, Func<Character, bool> accept, FreeNeed need)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == target || !c.IsBot || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                // 2.21: the common part through the roster (orders: the current one is asked below), the room in need as the site.
                bool legacy = WorldState.IsAble(c) && !IsHelping(c) && !OutsideRescue.IsRescuer(c) && !(current != null && current.Priority >= priority);
                if (!RosterSweep.Free(c, need, "BuddyAid.PickHelper", legacy) || !CanHelp(c)) { continue; }
                if (c.CurrentHull == null || !HomeScope.IsLifeHome(c.Submarine)) { continue; }
                if (target.Submarine != null && !c.Submarine.IsConnectedTo(target.Submarine)) { continue; }
                if (current != null && ai.ObjectiveManager.IsOrder(current)) { continue; }
                float score = Vector2.Distance(c.WorldPosition, pos);
                if (score > MaxDistance || (accept != null && !accept(c))) { continue; }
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
    }
}
