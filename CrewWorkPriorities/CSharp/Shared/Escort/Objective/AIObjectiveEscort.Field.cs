using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Out in the field: suit, way out, threats, treating, air, picking up, mining, hauling home.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private Job PickFieldJob(double now, bool away)
        {
            var charge = Charge;
            CheckOwnAir(now);
            TrackCharge(now);
            // Keep the gathering roster for departure. Once outside, only hands out there can cover or take a casualty.
            var team = away && OutsideWithTeam ? Supplies.FieldTeam(charge) : Escort.TeamOf(charge);
            if (!team.Contains(this)) { team.Add(this); }
            float toCharge = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            // Threats first: a guard's fight runs as its own (higher priority) objective, the rest resumes after it.
            WatchThreats(now, team);

            Job wanted;
            // Still aboard without a suit (the charge suiting up, or gone out first): a suit is the first job, its own
            // trip to a locker, not left to the follow (that went for the way out and the locker in turns).
            if (NeedsSuit(now)) { wanted = Job.Suit; }
            // Out of a fire, gas, a turret's sight… first (for a charge down there, the rescue decides).
            else if (InDanger(away && Players.Helpless(charge))) { wanted = Job.Avoid; }
            else if (away && Players.Helpless(charge)) { wanted = DownedJob(now, team); }
            else if (PickAir(charge, team, now) is Character thirsty)
            {
                airTarget = thirsty;
                wanted = Job.GiveAir;
            }
            else if (MateToDrag(now, team) is Character downed)
            {
                dragTarget = downed;
                wanted = Job.Drag;
            }
            else if (PickPatient(now, team) is Character patient)
            {
                treatTarget = patient;
                wanted = Job.Treat;
            }
            // Its air only just gets it home and the leader stays: home for a fresh tank (and out again).
            else if (Supplies.IsLeaving(character) || TeamRecalled) { wanted = Job.Home; }
            else
            {
                wanted = Job.Follow;
                if (Role == EscortRole.Assist && away && Escort.IsAway(charge) && toCharge < Escort.Settings.Leash)
                {
                    // Mining only where the charge stops: the cutter's tank isn't spent on every vein along the way.
                    bool onSite = ChargeOnSite(now);
                    // Keep at the item being fetched rather than switching to another one.
                    if (job == Job.Pickup && pickTarget != null && Escort.IsLoose(pickTarget) && reach != null) { return Job.Pickup; }
                    if (job == Job.Mine && mineTarget != null && Escort.IsAttachedMineral(mineTarget) && mine != null && onSite) { return Job.Mine; }
                    if (PickLoot(now) is Item loot)
                    {
                        SetPick(loot);
                        wanted = Job.Pickup;
                    }
                    else if (onSite && PickMineral(now) is Item mineral)
                    {
                        SetMine(mineral);
                        wanted = Job.Mine;
                    }
                    else if (onSite) { ExplainNoMining(now); }
                    else if (job == Job.Mine && Note("mineon", now, 120.0))
                    {
                        Escort.Log(character, $"{charge.Name} 還在移動 → 先跟著，停下來再採（路上不浪費切割器）");
                    }
                }
            }
            if (wanted != Job.Pickup) { SetPick(null); }
            if (wanted != Job.Mine) { SetMine(null); }
            return wanted;
        }

        /// <summary>An active hostile near the position (a downed husk that only plays dead doesn't hold everyone off).</summary>
        private static bool Danger(Vector2 position, out Character enemy, out float distance)
        {
            enemy = null;
            distance = DangerGap;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || c.IsIncapacitated || !HomeScope.HostileHere(c)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, position);
                if (d >= distance) { continue; }
                enemy = c;
                distance = d;
            }
            return enemy != null;
        }

        /// <summary>In a hazard of a wreck, ruin… with a way out of it; for a downed charge only what kills at once counts.</summary>
        private bool InDanger(bool rescue)
        {
            if (!Hazards.Any || !WorldState.IsSite(character.Submarine)) { return false; }
            var hazard = Hazards.At(character);
            if (hazard == null || (rescue && !hazard.Lethal)) { return false; }
            double now = GameClock.Now;
            // R20 instance: this escort objective's no-avoid window
            if (now < noAvoidUntil) { return false; }
            // Getting nowhere (a way it can't take counts too): following the leader out of it is better than standing in it.
            if (double.IsNaN(avoidSince) || now - avoidSeen > 3.0 || Vector2.DistanceSquared(character.WorldPosition, avoidFrom) > 150f * 150f)
            {
                avoidFrom = character.WorldPosition;
                avoidSince = now;
            }
            avoidSeen = now;
            if (now - avoidSince >= AvoidStuck)
            {
                noAvoidUntil = now + 15.0;
                avoidSince = double.NaN;
                Escort.Log(character, $"退不出{hazard.Reason}（{AvoidStuck:0} 秒沒有移動）→ 先跟著 {Charge?.Name}", Color.Orange);
                return false;
            }
            if (job == Job.Avoid && avoid != null && avoidTo != null && Hazards.At(character, avoidTo.WorldPosition, avoidTo.CurrentHull) == null) { return true; }
            avoidTo = Hazards.SafeSpot(character);
            if (avoidTo == null) { return false; }
            if (Note("danger", GameClock.Now, 10.0)) { Hazards.Escaping(character, hazard, avoidTo); }
            return true;
        }

        /// <summary>A low reading of the charge's tank counts only after it held this long (not a suit just put on, a tank being swapped).</summary>
        private const double LowAirConfirm = 4.0;
        private double lowAirSince = double.NaN;

        private const double SwitchMargin = 30.0;
        private const double NoHelpBeforeDrag = 10.0;

        private const double AvoidStuck = 5.0;
        private Vector2 avoidFrom;
        private double avoidSince = double.NaN;
        private double avoidSeen;
        private double noAvoidUntil;

        private readonly Dictionary<Identifier, float> suitabilities = new Dictionary<Identifier, float>();

        /// <summary>Another guard is on it already: as if it were this much farther away.</summary>
        private const float SharedTarget = 600f;

        /// <summary>
        /// Aboard on the way out to the charge and getting nowhere (seen in play: opening and closing the same hatch for
        /// two minutes after the player went out first): say where it is stuck and on what, and start the way out over.
        /// </summary>
        private void WatchStuck(double now)
        {
            var charge = Charge;
            bool aboard = character.CurrentHull != null && HomeScope.IsHome(character.Submarine);
            if (!aboard || charge == null || !InSortie(charge) || job is not (Job.Follow or Job.Suit))
            {
                stuckSince = double.NaN;
                return;
            }
            float gap = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            if (double.IsNaN(stuckSince) || Vector2.DistanceSquared(character.WorldPosition, stuckPos) > 150f * 150f || gap < stuckGap - 150f)
            {
                stuckSince = now;
                stuckPos = character.WorldPosition;
                stuckGap = gap;
                return;
            }
            // R20 hold: stuck for StuckTime before it counts
            if (now - stuckSince < StuckTime) { return; }
            stuckSince = now;
            stuckCount++;
            var top = subObjectives.FirstOrDefault();
            string doing = top == null ? "沒有子工作" : string.Join(" > ", top.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value));
            string room = Storage.HullName(character.CurrentHull);
            Escort.Log(character, $"卡在 {room} {StuckTime:0} 秒沒有進展（{(job == Job.Suit ? "拿潛水衣" : "跟出去")}：{doing}）→ 重新找路（第 {stuckCount} 次）", Color.Orange);
            if (stuckCount == 1)
            {
                Speech.Say(character, Talk.Help, Topic.Escort, $"{charge.DisplayName}，我卡在{room}出不去，正在想辦法！", $"cwpescortstuck{character.ID}", 60f);
            }
            if (job == Job.Suit)
            {
                if (suitTarget != null) { badSuits.Add(suitTarget); }
                RemoveSubObjective(ref suitUp);
                suitTarget = null;
            }
            else
            {
                RemoveSubObjective(ref follow);
                followRetry = now + 2.0;
            }
            SteeringManager?.Reset();
            JobDone();
            if (stuckCount >= 3 && stuckCount % 3 == 0)
            {
                noSuitUntil = now + 30.0;
                Escort.Log(character, "一直出不去 → 先回去工作 30 秒再試", Color.Orange);
            }
        }
    }
}
