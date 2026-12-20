using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Out of the flames' reach, now (<see cref="FireSafety.EscapeSpot"/>): along the floor to the best spot that stays
    /// clear while the flames grow, through a flame if need be; when the floor will be ablaze by then (or from a ladder),
    /// into a room without fire, through doors and hatches. Then held there until it has been clear for
    /// <see cref="FireSafety.Settings.Reentry"/> seconds, so an order or a rescue doesn't take the bot straight back in. A
    /// bot under an order that leads back in stays out longer while going back in and out again would down it (design
    /// §3.3). Vanilla's finding safety stands down meanwhile (it would steer away from the fire's left edge only, or go
    /// for diving gear first, and leave the bot in the flames); it takes over when there is no way out or vanilla's
    /// go-to keeps giving up (or standing still in the flames). Leaving a contained compartment (FireSafety.Evacuate,
    /// <see cref="Evacuating"/>): out of it at <see cref="FireSafety.EvacuatePriority"/> (the escape's own once near the
    /// flames), done as soon as it is outside and clear, so that it can shut the door behind it. 2.22.5: one of the
    /// retreats on <see cref="CwpRetreat"/> (the go-to and the diving gear kept on are the base's).
    /// </summary>
    internal sealed class AIObjectiveLeaveFire : CwpRetreat
    {
        private const double PlanInterval = 0.5;
        private const float Arrived = 15f;
        /// <summary>Vanilla's go-to gave up this many times in a row on the way to a room: vanilla's finding safety takes over a while.</summary>
        private const int MaxAbandons = 2;
        private const double LostFor = 5.0;
        /// <summary>
        /// Standing still (within <see cref="StallDistance"/> px) in the flames this long on the way to a room counts as the
        /// go-to giving up: vanilla's waits 3 s before it does (a room it can't find a way to), 4 s took a bot from 79 % to
        /// 26 % (live run 127). A door opens in about a third of a second.
        /// </summary>
        private const double StallTime = 0.75;
        private const float StallDistance = 20f;
        /// <summary>A room the go-to gave up on isn't chosen again for this long (it was kept, and failed the same way again).</summary>
        private const double AvoidFor = 10.0;
        /// <summary>
        /// Held out for its life: above player orders (60-70), below vanilla's fleeing water (100) and, once out of the
        /// flames where it can't breathe, finding air (PriorityRules lets it through then). Vanilla's first aid on itself reaches 80 only with
        /// its vitality below about a fifth.
        /// </summary>
        private const float LifeHoldPriority = 80f;

        public override Identifier Identifier { get; set; } = "cwp leave fire".ToIdentifier();
        public override bool ForceRun => true;
        public override bool AllowInAnySub => true;
        public override bool AllowInFriendlySubs => true;
        /// <summary>
        /// The way out leads through the room the bot is in, which is unsafe (it burns). Vanilla's go-to refuses a path
        /// through an unsafe room for a bot without orders and stood it still in the flames for 3 s at a time (live run
        /// 127: 4 s, from 79 % to 26 %); vanilla's finding safety overrides it the same way.
        /// </summary>
        public override bool IgnoreUnsafeHulls => true;

        private double safeSince = double.NaN;
        private double nextPlan, lostUntil;
        private float spotX = float.NaN;
        private Hull room;
        private int abandons;
        private string lastRoute;
        private readonly Dictionary<Hull, double> avoid = new Dictionary<Hull, double>();
        private Vector2 stallFrom;
        private double stallSince, lastAct = double.NegativeInfinity;
        /// <summary>The seconds out from where it stood, and the room it left (for going back in).</summary>
        private readonly float secondsOut;
        private readonly Hull fled;
        /// <summary>The contained compartment it is leaving (null: an escape from the flames).</summary>
        private readonly HashSet<Hull> keepOut;
        private bool holding;

        /// <summary>Leaving a contained compartment rather than escaping the flames.</summary>
        internal bool Evacuating => keepOut != null;

        /// <summary>No clear spot on this floor and no room without fire near: vanilla's finding safety takes over meanwhile.</summary>
        public bool Lost { get; private set; }

        /// <summary>Where it is heading the bot can breathe without diving gear (short of air, vanilla's finding safety waits then: <see cref="FireSafety.AirFirst"/>).</summary>
        internal bool ToAir { get; private set; }

        /// <summary>Where it is heading, for the log and the test harness: the room (going to a room), or the spot's room.</summary>
        internal Hull Heading => room ?? (float.IsNaN(spotX) ? null : Hull.FindHull(new Vector2(spotX, character.WorldPosition.Y), character.CurrentHull));

        /// <summary>Heading for another room through a door or a hatch (vanilla's go-to), not along the floor.</summary>
        internal bool ToRoom => room != null;

        public AIObjectiveLeaveFire(Character character, AIObjectiveManager objectiveManager, float secondsOut, Hull fled, HashSet<Hull> keepOut = null) : base(character, objectiveManager, 1f)
        {
            this.secondsOut = secondsOut;
            this.fled = fled;
            this.keepOut = keepOut;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (!FireSafety.On)
            {
                Priority = 0f;
                Abandon = true;
                return Priority;
            }
            // The compartment is no longer shut in (or there is no way out of it): nothing to leave.
            if (Evacuating && !FireSafety.ContainedArea.Any(keepOut.Contains))
            {
                Priority = 0f;
                Abandon = true;
                return Priority;
            }
            Plan();
            if (Evacuating && Lost) { Abandon = true; }
            // Out of the flames and leaving a reactor's blast too: that goes on now (waiting out the re-entry time at the
            // fire's edge left the bot inside the blast).
            bool blast = !double.IsNaN(safeSince) && Meltdown.Evacuating(character);
            bool calm = Evacuating && !FireSafety.Exposed(character) && !FireSafety.InDanger(character.WorldPosition, FireSafety.Settings.Standoff / 2f, character.CurrentHull);
            Priority = Lost ? 0f : blast ? Meltdown.EscapePriority - 1f : holding ? LifeHoldPriority : calm ? FireSafety.EvacuatePriority : FireSafety.EscapePriority;
            return Priority;
        }

        private void Plan()
        {
            double now = Timing.TotalTime;
            if (now < nextPlan) { return; } // R20 instance: this objective's own replan timer
            nextPlan = now + PlanInterval;
            var previous = room;
            if (abandons >= MaxAbandons)
            {
                abandons = 0;
                lostUntil = now + LostFor;
                Retarget();
                Log.Line($"[CWP 火場] {character.Name} 去 {Storage.HullName(room)} 的路一直走不通 → 交給原版找安全處 {LostFor:0} 秒", Color.Orange);
            }
            if (now < lostUntil)
            {
                room = null;
                spotX = float.NaN;
                Lost = true;
                ToAir = false;
                return;
            }
            foreach (var gone in avoid.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { avoid.Remove(gone); }
            // On a ladder no floor spot can be steered to (it would hang there): into a room without fire, vanilla's go-to climbs.
            if (!FireSafety.EscapeSpot(character, out spotX, out room, floor: !character.IsClimbing, keep: previous, avoid: avoid.Keys, keepOut: keepOut)) { spotX = float.NaN; }
            Follow(previous);
            Lost = float.IsNaN(spotX) && room == null;
            ToAir = !Lost && FireSafety.Breathable(character.AIController as HumanAIController, room ?? Heading);
            string route = Lost ? "沒有出路，交給原版找安全處" : room != null ? $"去 {Storage.HullName(room)}（走門或艙口）" : $"沿地板到 {Storage.HullName(Heading)}";
            if (route == lastRoute) { return; }
            lastRoute = route;
            Log.Line($"[CWP 火場] {character.Name} {(Evacuating ? "離開隔間" : "撤離")}：{route}", Color.LightBlue);
        }

        /// <summary>Vanilla only completes the current objective: one held back (lost, or something more urgent ran) still ends once clear.</summary>
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (!IsCompleted && objectiveManager.CurrentObjective != this && CheckObjectiveState()) { IsCompleted = true; }
        }

        /// <summary>Clear of every flame's reach by half the standoff, for one second plus the time before going back in.</summary>
        public override bool CheckObjectiveState()
        {
            double now = Timing.TotalTime;
            if (character.IsIncapacitated || FireSafety.InDanger(character.WorldPosition, FireSafety.Settings.Standoff / 2f, character.CurrentHull) || FireSafety.Exposed(character))
            {
                // In the flames again: the full escape priority, the hold is weighed afresh once clear.
                safeSince = double.NaN;
                holding = false;
                return false;
            }
            if (double.IsNaN(safeSince)) { safeSince = now; }
            // Out of the compartment: done at once (it may be the one to shut the door).
            if (Evacuating) { return character.CurrentHull != null && !keepOut.Contains(character.CurrentHull); }
            if (now - safeSince < Math.Max(1.0, FireSafety.Settings.Reentry)) { return false; }
            Hold();
            return !holding;
        }

        /// <summary>
        /// Under an order that leads back in (CWP doesn't turn orders down otherwise), the bot stays out while going into
        /// the fire it left and out again would down it: T_down &lt; T_in + T_out + escape margin, with the burn of that
        /// fire as it is now (it was the burn when the bot left: a fire put out to a flicker kept it out). Following
        /// someone, waiting, and an escort on standby don't lead back in.
        /// </summary>
        private void Hold()
        {
            var order = objectiveManager.CurrentOrders.FirstOrDefault(o => o?.Objective != null && LeadsBack(o.Objective));
            float burn = fled == null ? 0f : fled.FireSources.Where(f => f != null && !f.Removed && f.Size.X > 0f).Sum(FireSafety.FlameBurn) * FireSafety.BurnFactor(character);
            float down = order != null && burn > 0f ? FireSafety.SecondsToDown(character, burn, measured: false) : float.PositiveInfinity;
            float need = 2f * secondsOut + FireSafety.Settings.EscapeMargin;
            bool hold = down < need;
            if (hold == holding) { return; }
            holding = hold;
            if (hold) { FireSafety.HeldForLife(); }
            string name = order?.Objective?.Identifier.Value ?? "";
            Log.Line(hold
                ? $"[CWP 火場] {character.Name} 再進 {Storage.HullName(fled)} 撐不住（約 {down:0} 秒昏迷，進出要 {need:0.0} 秒）→ 留在安全處，命令 {name} 先等"
                : $"[CWP 火場] {character.Name} 撐得住了或火滅了 → 回去執行命令 {name}", hold ? Color.Orange : Color.LightGreen);
        }

        /// <summary>The order would take the bot back into the fire (following someone, waiting, an escort on standby: not). Checked by cwp:selftest.</summary>
        internal static bool LeadsBack(AIObjective order) =>
            order is not AIObjectiveGoTo { IsFollowOrder: true } && order is not AIObjectiveGoTo { IsWaitOrder: true } && order is not AIObjectiveEscort { OnStandby: true };

        public override void Act(float deltaTime)
        {
            Plan();
            if (!float.IsNaN(spotX))
            {
                Retarget();
                float dx = spotX - character.WorldPosition.X;
                // Arrived only once out of the reach it has to leave (half the standoff): stopped short inside it, the
                // bot never got clear and the escape never ended (2.18.0 review).
                bool inReach = FireSafety.InDanger(character.WorldPosition, FireSafety.Settings.Standoff / 2f, character.CurrentHull);
                if (Math.Abs(dx) > Arrived || inReach) { SteeringManager.SteeringManual(deltaTime, new Vector2(Math.Sign(dx), 0f)); }
                else { SteeringManager.Reset(); }
                return;
            }
            if (room != null)
            {
                GoToward(room, onAbandon: GiveUp, onCompleted: Reached);
                WatchStall();
                return;
            }
            SteeringManager.Reset();
        }

        /// <summary>The room it heads for through doors and hatches (null: along the floor, or lost).</summary>
        protected override ISpatialEntity Destination() => room;

        /// <summary>The base's go-to (vanilla's settings, quiet), its path searched afresh first (<see cref="FreshPath"/>).</summary>
        protected override AIObjectiveGoTo NewGoTo(ISpatialEntity target)
        {
            FreshPath();
            return base.NewGoTo(target);
        }

        /// <summary>
        /// The way to the room is searched on the go-to's first step: vanilla searches a new path only once its path timer
        /// has run out (IndoorsSteeringManager: 1.0-1.2 s after the last search for a human, and a new go-to doesn't reset
        /// it), and inside a room it follows the old path or stands still meanwhile. Not when the current path already
        /// leads there.
        /// </summary>
        private void FreshPath()
        {
            if (HumanAIController?.PathSteering is not IndoorsSteeringManager steering || steering.CurrentPath?.Nodes.LastOrDefault()?.CurrentHull == room) { return; }
            steering.ResetPath();
            steering.findPathTimer = Math.Min(steering.findPathTimer, -0.01f);
        }

        /// <summary>In the room: the go-to dropped, the give-ups forgotten, the next plan at once.</summary>
        private void Reached()
        {
            Retarget();
            abandons = 0;
            nextPlan = 0;
        }

        /// <summary>The go-to gave up on the room (or stood still in the flames): another one for a while, after <see cref="MaxAbandons"/> vanilla's finding safety.</summary>
        private void GiveUp()
        {
            if (room != null) { avoid[room] = Timing.TotalTime + AvoidFor; }
            Retarget();
            abandons++;
            nextPlan = 0;
        }

        /// <summary>
        /// Vanilla's go-to stands still for 3 s before it gives up on a room (one finding safety found unreachable, one it
        /// finds no way to), and the escape's own checks wait for it meanwhile: in the flames that is given up on after
        /// <see cref="StallTime"/> instead.
        /// </summary>
        private void WatchStall()
        {
            double now = Timing.TotalTime;
            var at = character.WorldPosition;
            if (now - lastAct > 0.25 || !FireSafety.Exposed(character) || Vector2.DistanceSquared(at, stallFrom) > StallDistance * StallDistance)
            {
                stallFrom = at;
                stallSince = now;
            }
            lastAct = now;
            if (goTo == null || now - stallSince < StallTime) { return; }
            Log.Line($"[CWP 火場] {character.Name} 去 {Storage.HullName(room)} 的路在火裡停住 {StallTime:0.00} 秒（原版走路 3 秒才放棄）→ 換一間", Color.Orange);
            stallSince = now;
            GiveUp();
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            nextPlan = 0;
            safeSince = double.NaN;
            holding = false;
            abandons = 0;
            avoid.Clear();
            lastAct = double.NegativeInfinity;
        }
    }
}
