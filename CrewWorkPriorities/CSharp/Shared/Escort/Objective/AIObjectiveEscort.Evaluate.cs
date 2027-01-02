using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Its priority, and which phase it is in: getting ready, waiting aboard, out, coming home.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>Only an automatic escort already carrying a living casualty may finish after the switch is turned off.</summary>
        internal bool FinishingRescue => Auto && !Abandon && Dragging is { Removed: false, IsDead: false } patient &&
            character.SelectedCharacter == patient && Players.Helpless(patient);

        public override float GetPriority()
        {
            if (!Config.IsAuthority || !Config.Enabled || (!Escort.Settings.Enabled && !FinishingRescue) || character.IsDead)
            {
                Priority = 0f;
                return Priority;
            }
            double now = GameClock.Now;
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
            if (IsOut && now < noSuitUntil && character.CurrentHull != null && HomeScope.IsHome(character.Submarine)) { Priority = 0f; }
            return Priority;
        }

        private double noSuitUntil;
        private double holdSince = double.NaN;
        private double homeRetry;
        private bool noHome;

        private float OrderPriority => Auto ? Escort.ReinforcePriority : objectiveManager.IsOrder(this)
            ? Math.Max(objectiveManager.GetOrderPriority(this), AIObjectiveManager.LowestOrderPriority)
            : AIObjectiveManager.LowestOrderPriority;

        public override bool CheckObjectiveState() => false;

        // Only this order gets the mission exception. Ordinary visits, autonomous deployments and ownership keep IsAway.
        private Submarine missionStation;

        private bool InMissionStation(Character c) => missionStation != null && Escort.RoomSub(c) == missionStation;
        private bool InSortie(Character c) => InMissionStation(c) || Escort.IsAway(c);

        /// <summary>Allow the assigned follower to use the leader's recorded steps inside this station only.</summary>
        internal bool OnStationWalk(Character lead) =>
            InField && lead == Charge && InMissionStation(lead) && InMissionStation(character);

        internal static bool BackAboard(bool away, bool leaving, bool wasOut, double homeSeconds) =>
            !away && !leaving && (!wasOut || homeSeconds >= HomeDelay);

        /// <summary>The first packing pass shares the top-up deadline once the leader has gone out.
        /// Reinforcements keep their own clock. A stop for air is handled independently.</summary>
        internal static bool FirstKitWindow(bool auto, bool away, double orderAge, double departureAge) =>
            auto ? orderAge < RushPrepare : orderAge < PrepareLimit && (!away || departureAge < TopUpLimit);

        /// <summary>Do not turn back for a second kit when crossing a wet-room boundary on a dry docking trip.
        /// Suit selection and vanilla's checks on the path still run. Resupply for air and a broken connection take priority.</summary>
        internal static bool CrossingDock(bool following, bool dryKit, bool connected, bool airStopDue) =>
            following && dryKit && connected && !airStopDue;

        /// <summary>A close report requires both eyes on the leader and feet on the same station.</summary>
        internal static bool JoinedAtStation(bool sameSite, bool visible, float distanceSquared) =>
            sameSite && visible && distanceSquared <= 750f * 750f;

        internal bool WithStationLeader()
        {
            if (!OnStationWalk(Charge)) { return false; }
            float d = Vector2.DistanceSquared(character.WorldPosition, Charge.WorldPosition);
            return JoinedAtStation(true, d <= 750f * 750f && character.CanSeeTarget(Charge), d);
        }

        private void Evaluate(double now)
        {
            // R20 instance: this escort objective's evaluation
            if (FinishingRescue || now < nextEval) { return; }
            nextEval = now + EvalInterval;
            if (Charge == null && now >= resolveRetry)
            {
                resolveRetry = now + 5.0;
                ResolveCharge(now);
            }
            FollowTheSplit(now);
            var charge = Charge;
            if (!started)
            {
                started = true;
                if (character.Inventory != null) { carriedAtOrder.UnionWith(character.Inventory.FindAllItems(recursive: true)); }
                // 2.22.6.1 H7: the crew's own sortie (Auto: the board's cover, a reinforcement) is said as such, not as an order
                // (on 12-18 every board cover read 「接到（玩家）的陪同出艙指令」; nobody had given one).
                Escort.Log(character, charge == null
                    ? "有陪同出艙指令，但找不到下令的人（讀檔時還沒生成？）→ 稍後再找，找不到請重新下令"
                    : Auto ? $"自行出艙陪同 {charge.Name}（船員自己派的，不是玩家命令；{Escort.RoleName(Role)}）"
                    : $"接到 {charge.Name} 的陪同出艙指令（{Escort.RoleName(Role)}）", charge == null ? Color.Orange : Color.LightGreen);
            }
            if (charge != null && (charge.Removed || charge.IsDead) && now >= resolveRetry)
            {
                resolveRetry = now + 5.0;
                if (FollowRespawn()) { charge = Charge; }
            }
            if (lentFrom == null && Compat.ClientOf(charge) is { } client) { chargeClient = client.Name; }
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

            // At home: the sub, or our station joined to it (2.20.6); the kit still comes from the sub only (onOwnSub).
            bool onCrewSub = character.CurrentHull != null && HomeScope.IsHome(character.Submarine);
            bool onOwnSub = onCrewSub && Loadout.OnOwnSub(character);
            if (charge.CurrentHull != null && HomeScope.IsHome(charge.Submarine)) { lastChargeHull = charge.CurrentHull; }
            var station = Escort.MissionStation(charge, Auto);
            if (station != missionStation) { kitCheckUntil = 0.0; }
            if (station != missionStation && station != null)
            {
                Escort.Log(character, $"陪同 {charge.Name} 進入任務站 #{station.ID}（{charge.CurrentHull?.RoomName}）→ 繼續跟隨");
            }
            missionStation = station;
            bool away = InSortie(charge);
            if (!away || recallLeader != charge || !Supplies.Settings.Enabled || !Supplies.Settings.Leave) { recallLeader = null; }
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
            bool home = BackAboard(away, leaving, wasOut, now - homeSince);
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
            bool airStopDue = now - airStop < AirStopLimit;
            bool topUp = now - excursionStart < TopUpLimit || airStopDue;
            bool crossing = onOwnSub && missionStation != null && CrossingDock(InField, stationKit,
                character.Submarine.IsConnectedTo(missionStation), airStopDue);
            OfferReserve();
            var missing = onOwnSub && !crossing && !character.IsIncapacitated ? NextKit(now) : null;
            Phase next;
            // A team return lasts until the leader comes back too. Do not launch the first hand back out again.
            if (TeamRecalled && onOwnSub && !Players.Helpless(charge)) { next = Phase.Standby; }
            // Right after the order: get the kit first (as long as it takes, within reason).
            else if (!prepared && missing != null && FirstKitWindow(Auto, away, now - created, now - excursionStart))
            {
                next = Phase.Prepare;
            }
            else
            {
                // 2.26.2: not while the player still has hold of it (he gives the order over its open pockets): it has fetched nothing yet.
                if (!prepared && !(home && Armory.LeftBe(character, since: now) != null))
                {
                    prepared = true;
                    if (home) { Speech.Say(character, Talk.Report, Topic.Escort, $"{charge.DisplayName}，{Escort.RoleName(Role)}會在你出艙時跟上{KitShortfall()}。", $"cwpescortready{character.ID}", 20f); }
                }
                if (home) { next = onCrewSub ? Phase.Standby : Phase.Return; }
                else if (missing != null && onOwnSub && topUp) { next = Phase.Prepare; }
                else { next = away ? Phase.Follow : Phase.Gather; }
            }
            SetPhase(next, now);
            Recheck(now);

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
                    job = now >= followRetry && charge.CurrentHull != null && HomeScope.IsHome(charge.Submarine) ? Job.Follow
                        : noHome && now < homeRetry ? Job.None : Job.Home;
                    break;
                case Phase.Gather:
                case Phase.Follow:
                    TrackHaul();
                    if (withYouDue && (missionStation != null ? WithStationLeader() :
                        InSortie(character) && Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) < WithYouRange * WithYouRange))
                    {
                        withYouDue = false;
                        SayWithYou();
                    }
                    job = PickFieldJob(now, away);
                    break;
                default:
                    job = Job.None;
                    break;
            }
        }

        /// <summary>B10 (2.26.0): the crew's own escort has set out and hasn't said that it is with him: said once it is out there and this near (px). On 12-23 a bot said so from inside the boat.</summary>
        private bool withYouDue;
        private const float WithYouRange = 3000f;

        private void SayWithYou() =>
            Speech.Say(character, Talk.Report, Topic.Escort, $"{Charge?.DisplayName}，我跟著你（{Escort.RoleName(Role)}）。", $"cwpescortgo{character.ID}", 30f);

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
            // Gathering and following are both "out": the way out (or the follow) running stays. Cleared on every change, it
            // was started over and counted twice per exit ("第 2 次出艙" in the same second).
            if (!(previous is Phase.Gather or Phase.Follow && next is Phase.Gather or Phase.Follow)) { ClearJobs(); }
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
                        // On a station order, do not announce arrival while still on the boat.
                        withYouDue = Auto || missionStation != null;
                        if (!withYouDue) { SayWithYou(); }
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
                        // Only what was picked up out there: the strays it carried before the order (put away to make room) aren't.
                        var loot = Brought();
                        string brought = loot.Count > 0 ? $"，帶回 {loot.Count} 件：{string.Join("、", loot.Take(5).Select(i => i.Name))}{(loot.Count > 5 ? "…" : "")}" : "";
                        Escort.Log(character, $"回到船上待命{brought}");
                        if (loot.Count > 0) { Speech.Say(character, Talk.Report, Topic.Escort, $"回到船上了，我把帶回來的 {loot.Count} 件東西放好。", $"cwpescorthome{character.ID}", 30f); }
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
