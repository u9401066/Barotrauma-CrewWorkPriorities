using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Its own air, and tanks for the others.</summary>
    internal sealed partial class AIObjectiveEscort
    {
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

        private bool ChargeAirLow(Character charge, double now, out float level)
        {
            if (DivingGear.WornDivingGear(charge, out level) == null) { lowAirSince = double.NaN; return false; }
            if (level >= (Players.Helpless(charge) ? 5f : ChargeTankLow)) { lowAirSince = double.NaN; return false; }
            if (double.IsNaN(lowAirSince)) { lowAirSince = now; }
            return now - lowAirSince >= LowAirConfirm;
        }

        /// <summary>The charge's tank (in the water) is nearly empty and they carry no full one; or they're down with an empty one.</summary>
        private bool CanGiveAir(Character charge, double now)
        {
            if (charge.Inventory == null) { return false; }
            // Sampled even while waiting: the reading has to stay low for a few seconds before anyone acts on it.
            bool low = ChargeAirLow(charge, now, out _);
            if (now < giveAirUntil || !low) { return false; }
            bool downed = Players.Helpless(charge);
            if (!downed && Escort.SpareTank(charge, SpareTankMin) != null) { return false; }
            if (charge.CurrentHull != null && !charge.AnimController.HeadInWater && charge.CurrentHull.OxygenPercentage > 30f) { return false; }
            if (Escort.SpareTank(character, SpareTankMin) == null) { return false; }
            // The nearest escort with a spare goes.
            float mine = Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition);
            return !Escort.TeamOf(charge).Any(e => e != this && Escort.SpareTank(e.character, SpareTankMin) != null &&
                Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition) < mine);
        }

        /// <summary>
        /// Who needs a tank: the charge first; then a crewmate nearly out with no spare, from someone who has enough
        /// left for itself.
        /// </summary>
        private Character PickAir(Character charge, double now)
        {
            if (CanGiveAir(charge, now)) { return charge; }
            if (now < giveAirUntil || Escort.SpareTank(character, SpareTankMin) == null) { return null; }
            if (job == Job.GiveAir && airTarget != null && airTarget != charge && reach != null && AirLow(airTarget)) { return airTarget; }
            if (DivingGear.WornDivingGear(character, out float own) == null || own < 40f) { return null; }
            foreach (var mate in Escort.MatesOf(charge))
            {
                if (mate == character || !AirLow(mate) || Vector2.Distance(mate.WorldPosition, character.WorldPosition) > Leash) { continue; }
                float mine = Vector2.DistanceSquared(character.WorldPosition, mate.WorldPosition);
                if (Escort.TeamOf(charge).Any(e => e != this && e.character != mate && Escort.SpareTank(e.character, SpareTankMin) != null &&
                    Vector2.DistanceSquared(e.character.WorldPosition, mate.WorldPosition) < mine)) { continue; }
                return mate;
            }
            return null;
        }

        private static bool AirLow(Character c)
        {
            if (c.Removed || c.IsDead || !c.NeedsAir || DivingGear.WornDivingGear(c, out float level) == null || level >= (Players.Helpless(c) ? 5f : ChargeTankLow)) { return false; }
            if (c.CurrentHull != null && !c.AnimController.HeadInWater && c.CurrentHull.OxygenPercentage > 30f) { return false; }
            return Players.Helpless(c) || Escort.SpareTank(c, SpareTankMin) == null;
        }

        private bool GiveAir()
        {
            var tank = Escort.SpareTank(character, SpareTankMin);
            var charge = airTarget ?? Charge;
            if (tank == null || charge == null) { return false; }
            giveAirUntil = Timing.TotalTime + 30.0;
            // Read again right at the swap: they may have put a full tank in themselves on the way.
            if (DivingGear.WornDivingGear(charge, out float before) == null || before >= (Players.Helpless(charge) ? 5f : ChargeTankLow))
            {
                Escort.Log(character, $"{charge.Name} 的氧氣其實還有 {Math.Max(before, 0f):0}%，不用換");
                return true;
            }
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
