using Barotrauma;
using Barotrauma.Items.Components;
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
        /// <summary>A guard clears what is at the downed charge at most this long (less if the charge is dying), then pulls them out.</summary>
        internal const double ClearLimit = 6.0;
        internal const double DyingClear = 2.0;
        /// <summary>Sent out as reinforcement: what it can't find in this time it goes without.</summary>
        private const double RushPrepare = 40.0;
        private bool evacuate;
        private const double TreatCooldown = 20.0;
        private const double ItemCooldown = 60.0;
        private const double NoteInterval = 60.0;
        private const double KitRetry = 30.0;
        private const float HandRange = 130f;
        private const float DangerGap = 800f;
        private const float OwnTankLow = 20f;
        private const float ChargeTankLow = 15f;
        internal const float SpareTankMin = 50f;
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
        public override bool IgnoreUnsafeHulls => IsOut && !HomeScope.IsHome(character.Submarine);

        /// <summary>Who gave the order (resolved later if a campaign save restored the order before its giver spawned).</summary>
        public Character Charge { get; private set; }
        public readonly EscortRole Role;
        /// <summary>Sent out by the crew itself (Escort.Reinforce): a plain objective with no order behind it.</summary>
        public bool Auto { get; set; }
        /// <summary>Still in force: the order stands (or, sent by the crew, the objective is still in the list).</summary>
        private bool Stands => Auto ? objectiveManager.Objectives.Contains(this) : objectiveManager.IsOrder(this);
        /// <summary>Pulling the downed charge out from among hostiles: nothing else, no fight (the others cover).</summary>
        public bool Evacuating => job == Job.Drag && evacuate;
        /// <summary>Whom it is dragging home.</summary>
        public Character Dragging => IsDragging ? drag.Patient : null;
        /// <summary>Dragging the downed charge (or a crewmate) home right now.</summary>
        public bool IsDragging => job == Job.Drag && drag != null && subObjectives.Contains(drag) && !drag.Finished;
        public bool OnStandby => phase is Phase.Standby or Phase.Idle || (!Escort.Settings.Enabled && !FinishingRescue);
        public bool IsOut => phase is Phase.Gather or Phase.Follow;
        /// <summary>The charge is away (in the water, a wreck, a ruin…) and the escort with them.</summary>
        public bool InField => phase == Phase.Follow;
        /// <summary>The charge is back aboard and the escort still on its way in.</summary>
        public bool Returning => phase == Phase.Return;
        /// <summary>Getting out of a hazard: its go-to isn't stopped by the one it's in (or the next one).</summary>
        public bool Avoiding => job == Job.Avoid && avoid != null;
        /// <summary>2.22.8 K5 (FIXPLAN-1218 8C-5): still getting its kit right after it was sent (a cover's holder keeps the cover meanwhile).</summary>
        public bool Preparing => phase == Phase.Prepare;
        /// <summary>2.22.8 K5 (8C-12): fetching a piece of its kit right now (the armory's ammo top-up stays out of its way).</summary>
        public bool FetchingKit => job == Job.Kit && kitObjective != null;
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
            /// <summary>One configured supply, also when it is carried as a second kit for a teammate.</summary>
            public CarryEntry Supply;
            public bool ForMedic;
        }

        private Phase phase = Phase.Prepare;
        private Job job = Job.None;
        private readonly double created = GameClock.Now;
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
        /// <summary>Putting one unload item away: vanilla's cleanup, or a move into a container chosen for air (<see cref="StowObjective"/>).</summary>
        private AIObjective stow;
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
        // A full inventory is not a failed trip. Recheck fit each kit pass, throttle only the expensive rearrangement.
        private readonly Dictionary<string, double> rearrangeAfter = new Dictionary<string, double>();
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
                int brought = Brought().Count, putAway = haul.Count - brought;
                return $"{Charge?.Name}（{Escort.RoleName(Role)}）{phaseName}{(jobName != null ? $"／{jobName}" : "")}" +
                    (missing.Count > 0 ? $"｜缺：{string.Join("、", missing)}" : "") + (brought > 0 ? $"｜帶回 {brought} 件" : "") + (putAway > 0 ? $"｜要收回櫃子 {putAway} 件" : "");
            }
        }

        public bool IsKit(Item item) => (item != null && item == reserveDose) || lastNeeds.Any(n => n.Has != null && n.Has(item));

        public bool IsHaul(Item item) => haul.Contains(item);

        private bool CloseToCharge => Charge != null && Vector2.Distance(character.WorldPosition, Charge.WorldPosition) < Leash;

        /// <summary>A guard keeps fighting this enemy (instead of falling back to its charge).</summary>
        public bool WithinLeash(Character enemy) => CloseToCharge && Vector2.Distance(enemy.WorldPosition, Charge.WorldPosition) < Leash;

        /// <summary>Shorter in the rooms of a wreck or ruin: 25 m there is several rooms away.</summary>
        private float Leash => character.CurrentHull != null && WorldState.IsSite(character.Submarine) ? Math.Min(Escort.Settings.Leash, SiteLeash) : Escort.Settings.Leash;

        private const float SiteLeash = 1500f;

        public AIObjectiveGoTo FollowForCombat() => Charge == null || Charge.Removed ? null : EnsureFollow();
    }
}
