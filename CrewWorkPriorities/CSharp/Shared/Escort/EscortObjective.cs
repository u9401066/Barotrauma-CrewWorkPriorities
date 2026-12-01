using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
namespace CrewWorkPriorities
{
    /// <summary>
    /// The escort order's objective. Phases: Prepare (fetch the kit right after the order), Standby (aboard, normal
    /// work; restock and stow at chore priority), Gather (the charge suited up or in the airlock: suit up and join),
    /// Follow (the charge is away: role work in the field), Return (the charge is home, the escort isn't), Idle (no charge).
    /// </summary>
    internal sealed partial class AIObjectiveEscort : AIObjective
    {
        public enum Phase { Idle, Prepare, Standby, Gather, Follow, Return }
        private enum Job { None, Follow, Kit, Treat, Drag, Hold, Pickup, Mine, GiveAir, Unload, Home, Suit, Avoid }

        internal const float TeamRange = 4000f;
        private const double EvalInterval = 0.5;
        private const double KitCheckInterval = 3.0;
        private const double AboardCacheTime = 10.0;
        /// <summary>The charge has to be back aboard this long before the escort stands down (not just passing the airlock).</summary>
        private const double HomeDelay = 8.0;
        private const double PrepareLimit = 90.0;
        private const double TopUpLimit = 30.0;
        /// <summary>Suited up aboard without going out for this long: no longer counts as leaving.</summary>
        private const double SuitedLimit = 120.0;
        private const double TreatBeforeDrag = 40.0;
        /// <summary>With an enemy at the downed charge and no guard to clear it, the others keep clear at most this long.</summary>
        private const double HoldLimit = 20.0;
        private const double TreatCooldown = 20.0;
        private const double ItemCooldown = 60.0;
        private const double NoteInterval = 60.0;
        private const double KitRetry = 30.0;
        private const float HandRange = 130f;
        private const float DangerGap = 800f;
        private const float OwnTankLow = 20f;
        private const float ChargeTankLow = 15f;
        private const float SpareTankMin = 50f;
        private const float ShelfTankMin = 80f;
        private const float SuitTankMin = 50f;
        private const float TeamCare = 60f;
        private const float HelpCare = 50f;
        private const float MineReach = 2500f;
        /// <summary>Minerals this close to the charge are left to the charge (likely the one being cut).</summary>
        private const float ChargeMineral = 200f;
        private const float GuardHysteresis = 1.25f;
        private const float AttackClose = 400f;

        private static readonly Identifier CuttingEquipment = "cuttingequipment".ToIdentifier();

        public override Identifier Identifier { get; set; } = Escort.OrderId;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        // One sub-objective at a time; Act runs every frame to switch as soon as something more urgent comes up.
        public override bool ConcurrentObjectives => true;
        // Also while topping up the kit on the way out: no taking the suit off between the locker and the airlock.
        public override bool KeepDivingGearOn => IsOut || phase == Phase.Return || (phase == Phase.Prepare && !double.IsNaN(excursionStart));
        public override bool KeepDivingGearOnAlsoWhenInactive => KeepDivingGearOn;
        public override bool IgnoreUnsafeHulls => IsOut && !WorldState.IsCrewSub(character.Submarine);

        /// <summary>Who gave the order (resolved later if a campaign save restored the order before its giver spawned).</summary>
        public Character Charge { get; private set; }
        public readonly EscortRole Role;
        /// <summary>Whom it is dragging home.</summary>
        public Character Dragging => IsDragging ? drag.Patient : null;
        /// <summary>Dragging the downed charge (or a crewmate) home right now.</summary>
        public bool IsDragging => job == Job.Drag && drag != null && subObjectives.Contains(drag) && !drag.Finished;
        public bool OnStandby => phase is Phase.Standby or Phase.Idle;
        public bool IsOut => phase is Phase.Gather or Phase.Follow;
        /// <summary>The charge is away (in the water, a wreck, a ruin…) and the escort with them.</summary>
        public bool InField => phase == Phase.Follow;
        /// <summary>The charge is back aboard and the escort still on its way in.</summary>
        public bool Returning => phase == Phase.Return;
        /// <summary>Getting out of a hazard: its go-to isn't stopped by the one it's in (or the next one).</summary>
        public bool Avoiding => job == Job.Avoid && avoid != null;
        /// <summary>Returning but with no way to steer (follow failed, no livable room): let find safety or the come-aboard logic work.</summary>
        public bool Idle => phase == Phase.Return && job == Job.None;

        private sealed class KitNeed
        {
            public string Key;
            public string Label;
            public float Count = 1f;
            public Func<float> Have;
            public Func<Item, bool> Has;
            public Identifier[] Ids = Array.Empty<Identifier>();
            public Func<Item, bool> Source;
            public Func<Item, float> Score;
            public bool WholeStack;
            public Item Specific;
            public ItemContainer Fill;
            public float FillCondition;
            /// <summary>Not in any cabinet: a crewmate may lend one.</summary>
            public Func<Item, bool> Borrow;
            public Func<Item, bool> RemoveOld;
            /// <summary>The weapon this one takes the place of: put back once it is in hand.</summary>
            public Item Replaces;
            /// <summary>A bag to put on (the bag slot was empty and the kit or the haul needs the room).</summary>
            public Item Wear;
            /// <summary>One of the items aboard that would do: to check there is room for it before going to get it.</summary>
            public Item Sample;
        }

        private Phase phase = Phase.Prepare;
        private Job job = Job.None;
        private readonly double created = Timing.TotalTime;
        private double nextEval;
        private double homeSince = double.NaN;
        private double excursionStart = double.NaN;
        private bool forAir;
        private double airStop = double.NegativeInfinity;
        private const double AirStopLimit = 90.0;
        private bool prepared;
        private bool wasOut;
        private bool wasSuited;
        private double suitedSince = double.NaN;
        private bool suitExpired;
        private bool started;

        private AIObjectiveGoTo follow;
        private AIObjective kitObjective;
        private AIObjectiveRescue treat;
        private AIObjectiveOutsideRescue drag;
        private AIObjectiveEscortReach reach;
        private AIObjectiveGather mine;
        private AIObjectiveCleanupItem stow;
        private AIObjectiveGoTo home;
        private AIObjectiveGoTo avoid;
        private WayPoint avoidTo;
        private AIObjectiveGetItem suitUp;
        private Item suitTarget;
        private double suitStarted;
        private double suitRetry;
        private readonly HashSet<Item> badSuits = new HashSet<Item>();
        /// <summary>Fetching a suit taking longer than this: stuck (another suit, or later).</summary>
        private const double SuitLimit = 60.0;

        /// <summary>Where the charge has been lately: mining waits until they stop (no cutting all the way there).</summary>
        private readonly Queue<(double Time, Vector2 Pos)> chargeTrack = new Queue<(double, Vector2)>();
        private const double SiteWindow = 4.0;
        private const float SiteRadius = 300f;

        private Vector2 stuckPos;
        private double stuckSince = double.NaN;
        private float stuckGap;
        private int stuckCount;
        /// <summary>Aboard, on the way out to the charge, getting nowhere this long: stuck.</summary>
        private const double StuckTime = 20.0;

        private KitNeed kitNeed;
        private Character treatTarget;
        private Character dragTarget;
        private Character airTarget;
        private Item pickTarget;
        private Item mineTarget;
        private Item stowTarget;
        private Hull homeHull;
        private double followRetry;
        private double dragRetry;
        private double giveAirUntil;
        private double kitCheckUntil;
        private KitNeed cachedNeed;
        private List<KitNeed> lastNeeds = new List<KitNeed>();

        private readonly Dictionary<string, (double NextTry, int Failures)> kitBackoff = new Dictionary<string, (double, int)>();
        private readonly Dictionary<string, (bool Found, double Until, Item Sample)> aboard = new Dictionary<string, (bool, double, Item)>();
        /// <summary>When each piece of kit was last got: the same thing got over and over means it keeps getting lost.</summary>
        private readonly Dictionary<string, List<double>> gotten = new Dictionary<string, List<double>>();
        private const int MaxRegets = 3;
        private const double RegetWindow = 90.0;
        private const double RegetBackoff = 300.0;
        private const double NoRoomBackoff = 90.0;
        private readonly HashSet<Item> departure = new HashSet<Item>();
        private bool departureTaken;
        private readonly HashSet<Item> haul = new HashSet<Item>();
        private readonly Dictionary<Character, double> treatCooldown = new Dictionary<Character, double>();
        private readonly Dictionary<Item, double> itemCooldown = new Dictionary<Item, double>();
        private readonly Dictionary<Character, double> calledOut = new Dictionary<Character, double>();
        private readonly HashSet<Hull> badHomes = new HashSet<Hull>();
        private readonly Dictionary<string, double> notes = new Dictionary<string, double>();
        private float kitStartMeasure;

        public AIObjectiveEscort(Character character, AIObjectiveManager objectiveManager, Character charge, Identifier option, float priorityModifier)
            : base(character, objectiveManager, priorityModifier, option)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Charge = charge;
            Role = Escort.RoleFor(character, option);
        }

        public string Status
        {
            get
            {
                string phaseName = phase switch
                {
                    Phase.Prepare => "準備裝備",
                    Phase.Standby => "船上待命",
                    Phase.Gather => "集合（準備出艙）",
                    Phase.Follow => "隨行中",
                    Phase.Return => "返回船上",
                    _ => "沒有陪同對象"
                };
                string jobName = job switch
                {
                    Job.Kit => $"拿{kitNeed?.Label}",
                    Job.Treat => $"治療{treatTarget?.Name}",
                    Job.Drag => $"拖{(drag?.Patient ?? dragTarget ?? Charge)?.Name}回船",
                    Job.Hold => "保持距離",
                    Job.Pickup => $"撿{pickTarget?.Name}",
                    Job.Mine => $"採{mineTarget?.Name}",
                    Job.GiveAir => "送氧氣瓶",
                    Job.Unload => $"收好{stowTarget?.Name}",
                    Job.Home => "回船",
                    Job.Suit => $"穿{suitTarget?.Name ?? "潛水衣"}",
                    Job.Avoid => "退出危險區",
                    _ => null
                };
                var missing = lastNeeds.Where(n => n.Have() < n.Count).Select(n => n.Label).ToList();
                return $"{Charge?.Name}（{Escort.RoleName(Role)}）{phaseName}{(jobName != null ? $"／{jobName}" : "")}" +
                    (missing.Count > 0 ? $"｜缺：{string.Join("、", missing)}" : "") + (haul.Count > 0 ? $"｜帶回 {haul.Count} 件" : "");
            }
        }

        public bool IsKit(Item item) => lastNeeds.Any(n => n.Has != null && n.Has(item));

        public bool IsHaul(Item item) => haul.Contains(item);

        /// <summary>A guard keeps fighting this enemy (instead of falling back to its charge).</summary>
        public bool WithinLeash(Character enemy) =>
            Charge != null && Vector2.Distance(enemy.WorldPosition, Charge.WorldPosition) < Leash && Vector2.Distance(character.WorldPosition, Charge.WorldPosition) < Leash;

        /// <summary>Shorter in the rooms of a wreck or ruin: 25 m there is several rooms away.</summary>
        private float Leash => character.CurrentHull != null && WorldState.IsSite(character.Submarine) ? Math.Min(Escort.Settings.Leash, SiteLeash) : Escort.Settings.Leash;

        private const float SiteLeash = 1500f;

        public AIObjectiveGoTo FollowForCombat() => Charge == null || Charge.Removed ? null : EnsureFollow();

        // ---------------------------------------------------------------- priority / state

        public override float GetPriority()
        {
            if (!Config.IsAuthority || !Config.Enabled || !Escort.Settings.Enabled || character.IsDead)
            {
                Priority = 0f;
                return Priority;
            }
            double now = Timing.TotalTime;
            Evaluate(now);
            Priority = phase switch
            {
                Phase.Idle => 0f,
                Phase.Standby => job == Job.None ? 0f : Escort.Settings.ChorePriority,
                // No livable room to head for: leave it to find safety.
                Phase.Return => job == Job.None ? 0f : OrderPriority,
                _ => OrderPriority
            };
            // No suit to be had: back to work aboard for a minute instead of standing at the locker.
            if (IsOut && now < noSuitUntil && character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine)) { Priority = 0f; }
            return Priority;
        }

        private double noSuitUntil;
        private double resolveRetry;
        private double holdSince = double.NaN;
        private double homeRetry;
        private bool noHome;

        /// <summary>
        /// A campaign save restores orders while characters spawn, so the giver may not exist yet. Single player: the
        /// controlled character; multiplayer: the only player on the bot's team (with several it can't be told apart).
        /// </summary>
        private void ResolveCharge()
        {
            Character found = null;
            if (GameMain.NetworkMember == null) { found = Character.Controlled; }
            else
            {
                var players = Character.CharacterList.Where(c => !c.IsBot && !c.IsDead && !c.Removed && c.TeamID == character.TeamID).ToList();
                if (players.Count == 1) { found = players[0]; }
            }
            if (found == null || found == character || found.TeamID != character.TeamID) { return; }
            Charge = found;
            Escort.Log(character, $"找回陪同對象：{found.Name}（{Escort.RoleName(Role)}）");
        }

        private float OrderPriority => objectiveManager.IsOrder(this)
            ? Math.Max(objectiveManager.GetOrderPriority(this), AIObjectiveManager.LowestOrderPriority)
            : AIObjectiveManager.LowestOrderPriority;

        public override bool CheckObjectiveState() => false;

        private void Evaluate(double now)
        {
            if (now < nextEval) { return; }
            nextEval = now + EvalInterval;
            if (Charge == null && now >= resolveRetry)
            {
                resolveRetry = now + 5.0;
                ResolveCharge();
            }
            var charge = Charge;
            if (!started)
            {
                started = true;
                Escort.Log(character, charge == null
                    ? "有陪同出艙指令，但找不到下令的人（讀檔時還沒生成？）→ 稍後再找，找不到請重新下令"
                    : $"接到 {charge.Name} 的陪同出艙指令（{Escort.RoleName(Role)}）", charge == null ? Color.Orange : Color.LightGreen);
            }
            if (charge == null || charge.Removed || charge.IsDead)
            {
                if (phase != Phase.Idle && charge != null) { Escort.Log(character, $"陪同對象 {charge.Name} 已經不在了 → 停止陪同，回去工作", Color.Orange); }
                SetPhase(Phase.Idle, now);
                job = Job.None;
                return;
            }
            // Dragging the charge home: keep at it whatever the room (an airlock on the way in is neither away nor home).
            if (IsDragging)
            {
                job = Job.Drag;
                return;
            }

            bool onCrewSub = character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine);
            bool onOwnSub = onCrewSub && TaskSpawner.OnOwnSub(character);
            if (charge.CurrentHull != null && WorldState.IsCrewSub(charge.Submarine)) { lastChargeHull = charge.CurrentHull; }
            bool away = Escort.IsAway(charge);
            bool leaving = !away && Leaving(charge, now);
            if (away || leaving)
            {
                homeSince = double.NaN;
                if (double.IsNaN(excursionStart)) { excursionStart = now; }
            }
            else if (double.IsNaN(homeSince))
            {
                homeSince = now;
            }
            bool home = !away && !leaving && (!wasOut || now - homeSince >= HomeDelay);
            if (home)
            {
                excursionStart = double.NaN;
                if (wasOut) { suitExpired = true; }
            }

            // Came home for air: time to get tanks (and whatever else is missing) again before going back out.
            if (Supplies.IsLeaving(character)) { forAir = true; }
            else if (forAir && onOwnSub)
            {
                forAir = false;
                airStop = now;
                kitCheckUntil = 0.0;
            }
            bool topUp = now - excursionStart < TopUpLimit || now - airStop < AirStopLimit;
            var missing = onOwnSub && !character.IsIncapacitated ? NextKit(now) : null;
            Phase next;
            // Right after the order: get the kit first (as long as it takes, within reason).
            if (!prepared && missing != null && now - created < PrepareLimit)
            {
                next = Phase.Prepare;
            }
            else
            {
                if (!prepared)
                {
                    prepared = true;
                    if (home) { Speech.Say(character, Talk.Report, Topic.Escort, $"{charge.DisplayName}，{Escort.RoleName(Role)}準備好了{KitShortfall()}，你出艙時我就跟上。", $"cwpescortready{character.ID}", 20f); }
                }
                if (home) { next = onCrewSub ? Phase.Standby : Phase.Return; }
                else if (missing != null && onOwnSub && topUp) { next = Phase.Prepare; }
                else { next = away ? Phase.Follow : Phase.Gather; }
            }
            SetPhase(next, now);

            switch (phase)
            {
                case Phase.Prepare:
                    // Topping up the kit while the charge is already on the way out: into a suit first.
                    if (!double.IsNaN(excursionStart) && NeedsSuit(now)) { job = Job.Suit; break; }
                    // A gun it swapped for a better one goes back first (not carried along as dead weight).
                    job = PickChore(now, missing);
                    break;
                case Phase.Standby:
                    job = PickChore(now, missing);
                    break;
                case Phase.Return:
                    // The charge went in somewhere: follow them in (through the same airlock); else the nearest room.
                    job = now >= followRetry && charge.CurrentHull != null && WorldState.IsCrewSub(charge.Submarine) ? Job.Follow
                        : noHome && now < homeRetry ? Job.None : Job.Home;
                    break;
                case Phase.Gather:
                case Phase.Follow:
                    TrackHaul();
                    job = PickFieldJob(now, away);
                    break;
                default:
                    job = Job.None;
                    break;
            }
        }

        /// <summary>Aboard but on the way out: in a room with a door to the sea, or just suited up (not during a flood).</summary>
        private bool Leaving(Character charge, double now)
        {
            bool suited = HumanAIController.HasDivingSuit(charge, 0f, requireOxygenTank: false);
            if (suited && !wasSuited)
            {
                suitedSince = now;
                suitExpired = false;
            }
            else if (!suited)
            {
                suitedSince = double.NaN;
                suitExpired = false;
            }
            wasSuited = suited;
            var hull = charge.CurrentHull;
            // Down in the airlock is not on the way out: the crew's first aid takes it from here.
            if (hull == null || charge.IsIncapacitated) { return false; }
            if (Escort.IsDeparture(hull, suited)) { return true; }
            if (!suited || suitExpired || DamageControl.Flooding || double.IsNaN(suitedSince)) { return false; }
            if (now - suitedSince > SuitedLimit)
            {
                suitExpired = true;
                return false;
            }
            return true;
        }

        private void SetPhase(Phase next, double now)
        {
            if (next == phase) { return; }
            var previous = phase;
            phase = next;
            ClearJobs();
            chargeTrack.Clear();
            stuckSince = double.NaN;
            if (next is Phase.Standby or Phase.Idle)
            {
                stuckCount = 0;
                badSuits.Clear();
            }
            switch (next)
            {
                case Phase.Prepare:
                    Escort.Log(character, $"準備陪同 {Charge?.Name}：先去拿 {string.Join("、", lastNeeds.Where(n => n.Have() < n.Count).Select(n => n.Label))}");
                    if (previous == Phase.Prepare || prepared) { break; }
                    Speech.Say(character, Talk.Report, Topic.Escort, $"收到！我當{Escort.RoleName(Role)}，先去拿裝備。", $"cwpescortprep{character.ID}", 20f);
                    break;
                case Phase.Gather:
                case Phase.Follow:
                    if (!wasOut)
                    {
                        departureTaken = false;
                        Speech.Say(character, Talk.Report, Topic.Escort, $"{Charge?.DisplayName}，我跟著你（{Escort.RoleName(Role)}）。", $"cwpescortgo{character.ID}", 30f);
                        Escort.Log(character, $"跟著 {Charge?.Name} 出去（{Escort.RoleName(Role)}{KitShortfall()}）");
                    }
                    wasOut = true;
                    break;
                case Phase.Return:
                    Escort.Log(character, $"{Charge?.Name} 已經回船，自己也回船");
                    break;
                case Phase.Standby:
                    if (wasOut)
                    {
                        string brought = haul.Count > 0 ? $"，帶回 {haul.Count} 件：{string.Join("、", haul.Take(5).Select(i => i.Name))}{(haul.Count > 5 ? "…" : "")}" : "";
                        Escort.Log(character, $"回到船上待命{brought}");
                        if (haul.Count > 0) { Speech.Say(character, Talk.Report, Topic.Escort, $"回到船上了，我把帶回來的 {haul.Count} 件東西放好。", $"cwpescorthome{character.ID}", 30f); }
                    }
                    wasOut = false;
                    break;
                case Phase.Idle:
                    wasOut = false;
                    break;
            }
        }

        private string KitShortfall()
        {
            var missing = lastNeeds.Where(n => n.Have() < n.Count).Select(n => n.Label).ToList();
            return missing.Count == 0 ? "" : $"（船上沒有或拿不到：{string.Join("、", missing)}）";
        }

        private bool Note(string key, double now, double interval = NoteInterval)
        {
            if (notes.TryGetValue(key, out double last) && now - last < interval) { return false; }
            notes[key] = now;
            return true;
        }
    }
}
