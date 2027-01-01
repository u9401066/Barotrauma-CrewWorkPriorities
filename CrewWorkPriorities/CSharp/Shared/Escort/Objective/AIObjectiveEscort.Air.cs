using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Its own air, and tanks for the others.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private Character recallLeader;
        internal bool TeamRecalled => recallLeader != null && recallLeader == Charge && !Abandon;

        /// <summary>Hold the accepted return on this order only. A replacement escort gets its own decision.</summary>
        internal bool RecallForAir(Character leader)
        {
            if (leader == null || Charge != leader || !Stands || !OutsideWithTeam || character.IsIncapacitated) { return false; }
            recallLeader = leader;
            nextEval = GameClock.Now;
            return true;
        }

        internal bool SeesLeaderAir(Character leader) => Charge == leader && SeesDiver(leader, knownLow: true);

        private void CheckOwnAir(double now)
        {
            if (DivingGear.WornDivingGear(character, out float level) == null || level >= OwnTankLow) { return; }
            var spare = Escort.SpareTank(character, SpareTankMin);
            if (spare != null)
            {
                string done = Escort.SwapTank(character, character, spare);
                if (done != null) { Escort.Log(character, $"自己的氧氣剩 {level:0}% → {done}"); }
                return;
            }
            if (Note("ownair", now))
            {
                Speech.Say(character, Talk.Help, Topic.Escort, $"我的氧氣只剩 {level:0}%，也沒有備用瓶了，撐不久！", $"cwpescortair{character.ID}", null, Speech.LifeWarning, 60f);
                Escort.Log(character, $"氧氣剩 {level:0}% 且沒有備用瓶（用完會自己回船換）", Color.Orange);
            }
        }

        private Character observedCharge;

        /// <summary>Only a nearby visible diving partner can be assessed. A change of leader starts a new sample.</summary>
        private bool SeesDiver(Character target, bool knownLow = false)
        {
            if (!OutsideWithTeam || target == null || target == character || target.Removed || target.IsDead ||
                !target.NeedsAir || !Sides.IsCrew(target) || !InSortie(target)) { return false; }
            return Vector2.DistanceSquared(character.WorldPosition, target.WorldPosition) <= Leash * Leash &&
                (knownLow || AirLow(target)) && character.CanSeeTarget(target);
        }

        private bool CanGiveAir(Character charge, List<AIObjectiveEscort> team, double now)
        {
            if (observedCharge != charge) { observedCharge = charge; lowAirSince = double.NaN; }
            if (!SeesDiver(charge)) { lowAirSince = double.NaN; return false; }
            if (double.IsNaN(lowAirSince)) { lowAirSince = now; }
            return now - lowAirSince >= LowAirConfirm && DeliversTo(charge, team, now);
        }

        /// <summary>Look at the current escort roster once. Keep the messenger until it stops being able to help.</summary>
        private bool DeliversTo(Character patient, List<AIObjectiveEscort> team, double now)
        {
            if (Donation(patient, now) == null) { return false; }
            float mine = Vector2.DistanceSquared(character.WorldPosition, patient.WorldPosition);
            foreach (var other in team)
            {
                if (other == this || other.character == patient || other.Charge != Charge) { continue; }
                float theirs = Vector2.DistanceSquared(other.character.WorldPosition, patient.WorldPosition);
                if (!AirBefore(other.SendingTo(patient), theirs, other.character.ID, SendingTo(patient), mine, character.ID)) { continue; }
                if (other.SeesDiver(patient, knownLow: true) && other.Donation(patient, now) != null) { return false; }
            }
            return true;
        }

        internal static bool AirBefore(bool active, float distance, int id, bool otherActive, float otherDistance, int otherId) =>
            active != otherActive ? active : distance != otherDistance ? distance < otherDistance : id < otherId;

        private bool SendingTo(Character c) => job == Job.GiveAir && airTarget == c && reach?.Target == c && !reach.Abandon;

        /// <summary>A closer guard cannot block delivery while dragging, retreating or short of its own air.</summary>
        private Item Donation(Character target, double now)
        {
            if (now < giveAirUntil || !WorldState.IsAble(character) || character.IsLowInOxygen || IsDragging ||
                Supplies.IsLeaving(character) || job is Job.Suit or Job.Avoid or Job.Drag or Job.Home ||
                (target != Charge && (job == Job.Treat || (job == Job.GiveAir && airTarget != target && reach != null)))) { return null; }
            if (character.NeedsAir && (DivingGear.WornDivingGear(character, out float own) == null ||
                own < (target == Charge ? OwnTankLow : 40f))) { return null; }
            var tank = Escort.SpareTank(character, SpareTankMin);
            return tank != null && Supplies.CanDonate(character, tank, Vector2.Distance(character.WorldPosition, target.WorldPosition))
                ? tank : null;
        }

        /// <summary>The charge first, then a nearby teammate. A new spare or a breathable room ends the request.</summary>
        private Character PickAir(Character charge, List<AIObjectiveEscort> team, double now)
        {
            if (CanGiveAir(charge, team, now)) { return charge; }
            if (!OutsideWithTeam || now < giveAirUntil || Escort.SpareTank(character, SpareTankMin) == null) { return null; }
            var mates = Escort.MatesOf(charge);
            if (airTarget != null && SendingTo(airTarget) && mates.Contains(airTarget) && SeesDiver(airTarget) &&
                DeliversTo(airTarget, team, now)) { return airTarget; }
            foreach (var mate in mates)
            {
                if (SeesDiver(mate) && DeliversTo(mate, team, now)) { return mate; }
            }
            return null;
        }

        private static bool AirLow(Character c)
        {
            if (DivingGear.WornDivingGear(c, out float level) == null || level >= (Players.Helpless(c) ? 5f : ChargeTankLow)) { return false; }
            if (c.CurrentHull != null && !c.AnimController.HeadInWater && c.CurrentHull.OxygenPercentage > 30f) { return false; }
            return Players.Helpless(c) || Escort.SpareTank(c, SpareTankMin) == null;
        }

        private bool GiveAir(Character charge)
        {
            // The reach objective can finish after a split or after the partner has changed tanks.
            if (!SendingTo(charge) || Charge == null || !SeesDiver(charge) ||
                Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) >= HandRange * HandRange ||
                (charge != Charge && !Escort.MatesOf(Charge).Contains(charge))) { return true; }
            var tank = Donation(charge, GameClock.Now);
            if (tank == null || DivingGear.WornDivingGear(charge, out float before) == null) { return true; }
            giveAirUntil = GameClock.Now + 30.0;
            string done = Escort.SwapTank(character, charge, tank);
            if (done == null)
            {
                Escort.Log(character, $"沒辦法幫 {charge.Name} 換氧氣瓶", Color.Orange);
                return false;
            }
            string was = Escort.TankText(before);
            Escort.Log(character, $"幫 {charge.Name} 的{done}（原本{was}）");
            if (!Players.Helpless(charge)) { Speech.Say(character, Talk.Report, Topic.Escort, $"{charge.DisplayName}，你的氧氣瓶{was}，幫你換了一瓶新的！", $"cwpescortgaveair{character.ID}", 20f); }
            return true;
        }
    }
}
