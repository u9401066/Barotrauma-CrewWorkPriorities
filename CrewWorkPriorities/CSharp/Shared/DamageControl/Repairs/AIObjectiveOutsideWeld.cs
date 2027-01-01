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
    /// Welds a hull breach from outside (<see cref="WeldReach"/>): takes a welding tool and a diving suit that holds the
    /// depth, leaves through an airlock, swims to the spot outside the breach (round the hull, <see cref="WeldReach.RouteOutside"/>), holds the beam on it until it is closed, and comes back in. Vanilla's leak fixing can't do this: its go-to
    /// needs the bot in the gap's room, and the tool's AI stops when the bot isn't in the gap's sub
    /// (AIObjectiveFixLeak.Act, RepairTool.CrewAIOperate). It turns back for a hostile close by, little air, a wound, the
    /// sub getting under way, or when it can't get there or the weld makes no progress.
    /// </summary>
    internal sealed partial class AIObjectiveOutsideWeld : AIObjective
    {
        private const double Timeout = 300.0;
        private const double CheckInterval = 0.5;
        private const float AbortGap = 800f;
        private const float LowTank = 15f;
        private const double LowAirLimit = 4.0;
        private const float ApproachLimit = 90f;
        private const float WeldStall = 12f;
        private const double RoutePlanInterval = 3.0;
        private const int MaxGearTries = 2;
        private const int MaxHomeTries = 4;
        private static readonly Identifier WeldingTag = "weldingequipment".ToIdentifier();

        public override Identifier Identifier { get; set; } = "cwp outside weld".ToIdentifier();
        public override bool ForceRun => true;
        // Act every frame: it steers and holds the beam itself.
        public override bool ConcurrentObjectives => true;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;

        public readonly Gap Leak;
        public Character Welder => character;
        public bool Finished { get; private set; }
        public bool Succeeded { get; private set; }
        public bool GoingHome { get; private set; }
        public string FailReason { get; private set; }
        /// <summary>Broken off for something that passes (the ship under way, a hostile near): the breach may be tried again after the cooldown.</summary>
        public bool Interrupted { get; private set; }
        /// <summary>For cwp_status.</summary>
        public string State => GoingHome ? "回船中" : !tripStarted ? "準備中" : character.CurrentHull != null ? "出艙中" : welding ? "焊補中" : "游過去";

        private readonly double started = GameClock.Now;
        private readonly HashSet<Hull> badHulls = new HashSet<Hull>();
        private AIObjectiveGetItem getTool;
        private AIObjectiveContainItem refuel;
        private AIObjectiveFindDivingGear findGear;
        private AIObjectiveLeaveSub leave;
        private AIObjectiveGoTo home;
        private Hull exit, destination;
        private bool tripStarted, welding;
        private double nextCheck, lowAir;
        private float approach, sinceProgress, best;
        private int gearTries, homeTries, routeIndex, noRoute;
        // Relative to the gap's sub: it may drift while the bot swims.
        private List<Vector2> route;
        private double routeNext;
        private bool routeSaid;

        public AIObjectiveOutsideWeld(Character character, Gap leak, AIObjectiveManager objectiveManager)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Leak = leak;
            best = leak.Open;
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
            else if (!WeldReach.On || !WeldReach.Settings.Outside)
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Evaluate(GameClock.Now);
                Priority = Finished || Abandon ? 0f : WeldReach.OutsidePriority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Finished && !Abandon;

        private bool Sealed => Leak.Removed || Leak.Open <= 0f;
        /// <summary>Back inside home: the sub, or our joined station (2.20.6).</summary>
        private bool Aboard => HomeScope.IsAtHome(character);

        private void Evaluate(double now)
        {
            if (now < nextCheck) { return; } // R20 instance: this objective's own check timer
            nextCheck = now + CheckInterval;
            if (character.IsIncapacitated || !WorldState.HasHands(character, both: true)) { End(false, "去的人無法行動"); return; }
            if (GoingHome) { return; }
            if (Sealed) { TurnBack(true, tripStarted && !Aboard ? null : "已經封好了"); return; }
            if (now - started > Timeout) { TurnBack(false, $"超時（{Timeout:0} 秒）"); return; }
            if (!tripStarted) { return; }
            if (DivingGear.WornDivingGear(character, out float tank) == null || !HumanAIController.HasDivingSuit(character, 0f, false, false)) { TurnBack(false, "潛水衣不在身上"); return; }
            if (tank < LowTank) { TurnBack(false, $"氧氣瓶快沒了（{tank:0}%）"); return; }
            lowAir = character.IsLowInOxygen ? lowAir + CheckInterval : 0.0;
            if (lowAir > LowAirLimit) { TurnBack(false, "缺氧"); return; }
            if (character.Vitality < character.MaxVitality * 0.6f) { TurnBack(false, $"受傷了（生命 {character.Vitality:0}）"); return; }
            float speed = Leak.Submarine?.Velocity.Length() ?? 0f;
            if (speed > WeldReach.Settings.MaxSpeed * 2f) { Interrupt($"船開動了（每秒 {speed:0.0} 公尺）"); return; }
            if (character.CurrentHull == null && OutsideRescue.NearestHostile(character.WorldPosition, AbortGap, out var enemy, out float gap))
            {
                Interrupt($"{enemy.DisplayName} 靠近了（{gap / 100f:0} 公尺）");
                return;
            }
            if (WeldReach.HostileNear(WeldReach.OutsideSpot(Leak, out _), character) is string hostile) { Interrupt(hostile); }
        }

        public override void Act(float deltaTime)
        {
            if (Finished) { return; }
            if (GoingHome)
            {
                ComeHome();
                return;
            }
            if (character.Inventory == null) { End(false, "沒有物品欄"); return; }
            var item = Precious.FindLeakTool(character.Inventory, WeldingTag, true);
            var tool = item?.GetComponent<RepairTool>();
            if (tool == null)
            {
                if (!Aboard) { TurnBack(false, "焊槍不在身上"); return; }
                TryAddSubObjective(ref getTool,
                    () => new AIObjectiveGetItem(character, WeldingTag, objectiveManager, equip: false, checkInventory: true) { SpeakIfFails = false, ItemFilter = i => !Loadout.UnsafeLoad(i) },
                    onCompleted: () => RemoveSubObjective(ref getTool),
                    onAbandon: () => End(false, "拿不到焊槍"));
                return;
            }
            RemoveSubObjective(ref getTool);
            bool fueled = item.OwnInventory?.AllItems.Any(i => i.HasTag(Tags.WeldingFuel) && i.Condition > 0f) == true;
            // A multi-slot tool with both gases would make vanilla report the fuel fetch complete on every tick.
            if (fueled && Loadout.UnsafeLoad(item)) { TurnBack(false, "拿不到焊槍"); return; }
            if (item.OwnInventory != null && !fueled)
            {
                if (!Aboard) { TurnBack(false, "焊槍沒燃料了"); return; }
                TryAddSubObjective(ref refuel,
                    () => new AIObjectiveContainItem(character, Tags.WeldingFuel, item.GetComponent<ItemContainer>(), objectiveManager)
                    {
                        RemoveExisting = true,
                        RemoveExistingPredicate = i => i.HasTag(Tags.WeldingFuel) || Loadout.WrongTank(item, i),
                        checkInventory = false,
                        GetItemFetchPriority = i => !Loadout.WrongTank(item, i) && Loadout.RefillSource(character, i) ? 1f : 0f
                    },
                    onCompleted: () => RemoveSubObjective(ref refuel),
                    onAbandon: () => End(false, "焊槍沒燃料，也拿不到"));
                return;
            }
            RemoveSubObjective(ref refuel);
            if (!tripStarted && !Prepare()) { return; }
            // Clear of the hatch first, or the way to the hole leads back in through it.
            if (leave != null && subObjectives.Contains(leave) && leave.Clearing) { return; }
            if (character.CurrentHull != null)
            {
                welding = false;
                TryAddSubObjective(ref leave,
                    () => new AIObjectiveLeaveSub(character, objectiveManager, () => WeldReach.OutsideSpot(Leak, out _), null, $"到船外焊 {FoamGrenades.Name(Leak)} 的破洞"),
                    onCompleted: () =>
                    {
                        exit = leave?.Exit ?? exit;
                        RemoveSubObjective(ref leave);
                    },
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref leave);
                        End(false, "出不了艙");
                    });
                if (leave?.Exit != null) { exit = leave.Exit; }
                return;
            }
            RemoveSubObjective(ref leave);
            Work(deltaTime, item, tool);
        }

        /// <summary>The suit, and whether it holds the depth out there. True: ready to go.</summary>
        private bool Prepare()
        {
            if (!HumanAIController.HasDivingSuit(character, AIObjectiveFindDivingGear.GetMinOxygen(character), true, true))
            {
                if (gearTries >= MaxGearTries) { End(false, "拿不到潛水衣"); return false; }
                TryAddSubObjective(ref findGear,
                    () => new AIObjectiveFindDivingGear(character, needsDivingSuit: true, objectiveManager, 1f),
                    onCompleted: () =>
                    {
                        RemoveSubObjective(ref findGear);
                        gearTries++;
                    },
                    onAbandon: () => End(false, "拿不到潛水衣"));
                return false;
            }
            RemoveSubObjective(ref findGear);
            if (Level.Loaded != null && !character.IsImmuneToPressure)
            {
                float depth = Level.Loaded.GetRealWorldDepth(Leak.WorldPosition.Y);
                if (character.PressureProtection < depth + Hazards.Settings.DepthMargin)
                {
                    End(false, $"潛水衣撐不到這個深度（{depth:0} 公尺，潛水衣 {character.PressureProtection:0}）");
                    return false;
                }
            }
            if (WeldReach.HostileNear(WeldReach.OutsideSpot(Leak, out _), character) is string hostile)
            {
                Interrupted = true;
                End(false, hostile);
                return false;
            }
            tripStarted = true;
            return true;
        }

        /// <summary>Out in the water: to the spot outside the breach, then the beam on it.</summary>
        private void Work(float deltaTime, Item item, RepairTool tool)
        {
            Vector2 gap = Leak.WorldPosition, spot = WeldReach.OutsideSpot(Leak, out Vector2 outward);
            Vector2 aim = character.AnimController.AimSourceWorldPos;
            float d = Vector2.Distance(gap, aim), limit = WeldReach.LimitFor(tool, character, Leak);
            // On the outer side of the wall, within the beam, and nothing of the hull between here and the spot off the gap.
            bool outerSide = Vector2.Dot(aim - gap, outward) > WeldReach.Depth(Leak) + 20f;
            if (!(outerSide && d < limit * 0.9f && (Vector2.DistanceSquared(aim, spot) < 60f * 60f || Clear(aim, spot))))
            {
                welding = false;
                if ((approach += deltaTime) > ApproachLimit) { TurnBack(false, $"游不到破洞外側（還差 {Vector2.Distance(character.WorldPosition, spot) / 100f:0.0} 公尺、{(route == null ? "沒有路線" : $"路線第 {routeIndex + 1}/{route.Count} 段")}）"); return; }
                Vector2 from = character.WorldPosition, goal = spot;
                if (Vector2.DistanceSquared(from, spot) < 50f * 50f) { goal = gap + outward * 60f; }
                else if (!NextOnRoute(from, spot, out goal)) { return; }
                Vector2 way = goal - from;
                SteeringManager.Reset();
                if (way.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(way)); }
                return;
            }
            welding = true;
            if (!character.HeldItems.Contains(item) &&
                (!(HumanAIController?.TakeItem(item, character.Inventory, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: true) ?? false) || !character.HeldItems.Contains(item)))
            {
                TurnBack(false, $"沒辦法拿出 {item.Name}");
                return;
            }
            SteeringManager.Reset();
            if (d > limit * 0.75f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(gap - aim)); }
            else if (d < limit * 0.35f) { SteeringManager.SteeringManual(deltaTime, outward); }
            character.CursorPosition = gap;
            if (character.Submarine != null) { character.CursorPosition -= character.Submarine.Position; }
            if (character.AnimController.GetLimb(LimbType.Torso) is Limb torso)
            {
                Vector2 local = (ConvertUnits.ToSimUnits(character.CursorPosition) - torso.SimPosition) * character.AnimController.Dir;
                character.AnimController.Collider.SmoothRotate(MathUtils.VectorToAngle(local), 5f);
            }
            if (item.RequireAimToUse) { character.SetInput(InputType.Aim, hit: false, held: true); }
            Vector2 barrel = item.WorldPosition + tool.TransformedBarrelPos;
            Vector2 forward = item.body == null ? Vector2.Normalize(gap - aim) : new Vector2(MathF.Cos(item.body.TransformedRotation), MathF.Sin(item.body.TransformedRotation));
            bool aimed = Vector2.Dot(forward, Vector2.Normalize(gap - barrel)) > 0.7f;
            if (aimed && !FriendlyInBeam(barrel, barrel + forward * (tool.Range + 50f)))
            {
                character.SetInput(InputType.Shoot, hit: false, held: true);
                tool.Use(deltaTime, character);
            }
            if (WeldWatch.Progressed(best, Leak.Open))
            {
                best = Leak.Open;
                sinceProgress = 0f;
            }
            else if ((sinceProgress += deltaTime) > WeldStall) { TurnBack(false, $"焊不動（光束開著 {WeldStall:0} 秒沒有進展，距離 {d:0}px／可及 {limit:0}px）"); }
        }

        /// <summary>Back into the sub: through the exit it left by, else the nearest livable room; vanilla's find safety helps (it isn't held off any more).</summary>
        private void ComeHome()
        {
            if (Aboard && character.CurrentHull.WaterPercentage < 50f)
            {
                End(Succeeded, null);
                return;
            }
            if (destination == null)
            {
                destination = exit != null && !badHulls.Contains(exit) ? exit : Hull.HullList
                    .Where(h => !h.Removed && HomeScope.IsHome(h.Submarine) && !badHulls.Contains(h) && OutsideRescue.Livable(h))
                    .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, character.WorldPosition)).FirstOrDefault();
                if (destination == null) { End(Succeeded, Succeeded ? null : FailReason); return; }
            }
            if (home != null && home.Target != destination) { RemoveSubObjective(ref home); }
            TryAddSubObjective(ref home,
                () => new AIObjectiveGoTo(destination, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 250f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    requiredCondition = () => Aboard
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref home);
                    End(Succeeded, null);
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref home);
                    if (destination != null) { badHulls.Add(destination); }
                    destination = null;
                    // Vanilla's find safety takes it from here.
                    if (++homeTries >= MaxHomeTries) { End(Succeeded, null); }
                });
        }

        /// <summary>Turns back for something that passes (<see cref="Interrupted"/>).</summary>
        private void Interrupt(string note)
        {
            Interrupted = true;
            TurnBack(false, note);
        }

        /// <summary>Done out there (sealed, or given up): the way home starts; aboard already, it ends here.</summary>
        private void TurnBack(bool success, string note)
        {
            if (Finished || GoingHome) { return; }
            Succeeded = success;
            if (!success) { FailReason = note; }
            welding = false;
            RemoveSubObjective(ref leave);
            RemoveSubObjective(ref findGear);
            RemoveSubObjective(ref getTool);
            RemoveSubObjective(ref refuel);
            string room = FoamGrenades.Name(Leak);
            if (success)
            {
                if (note == null)
                {
                    Log.Line($"[CWP 船外焊補] {character.Name} 從船外把 {room} 的破洞焊好了（{GameClock.Now - started:0} 秒），回船", Color.LightGreen);
                    Speech.Say(character, Talk.Report, Topic.Damage, $"{room}的破洞從船外焊好了，我回來了。", $"cwpoutsidewelddone{character.ID}", 30f, crew: true);
                }
                else { Log.Line($"[CWP 船外焊補] {character.Name}：{room} 的破洞{note}，不用去了", Color.LightGreen); }
            }
            else
            {
                Log.Line($"[CWP 船外焊補] {character.Name} 放棄從船外焊 {room} 的破洞：{note}{(Aboard ? "" : " → 回船")}", Color.Orange);
                Speech.Say(character, Talk.Help, Topic.Damage, $"{room}的破洞從船外也沒焊成：{note}。", $"cwpoutsideweldfail{character.ID}", 60f, crew: true);
            }
            if (Aboard) { End(success, null); }
            else { GoingHome = true; }
        }

        private void End(bool success, string reason)
        {
            if (Finished) { return; }
            Finished = true;
            Succeeded = success;
            if (success) { IsCompleted = true; }
            else
            {
                FailReason ??= reason;
                Abandon = true;
                if (!GoingHome && reason != null) { Log.Line($"[CWP 船外焊補] {character.Name} 沒去成（{FoamGrenades.Name(Leak)} 的破洞）：{reason}", Color.Orange); }
            }
        }

        public override void Reset()
        {
            base.Reset();
            getTool = null;
            refuel = null;
            findGear = null;
            leave = null;
            home = null;
        }
    }
}
