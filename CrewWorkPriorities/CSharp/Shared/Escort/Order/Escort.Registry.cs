using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who escorts whom, who is out, whom the team treats.</summary>
    internal static partial class Escort
    {
        /// <summary>The order identifiers <see cref="HasOrdersBesidesFight"/> lets through.</summary>
        private static readonly Identifier FightOrder = "fightintruders".ToIdentifier(), DismissOrder = "dismissed".ToIdentifier();

        /// <summary>The bot's escort order, if it has one.</summary>
        internal static AIObjectiveEscort Of(Character bot) =>
            bot?.AIController is HumanAIController ai ? Of(ai.ObjectiveManager) ?? AutoOf(bot) : null;

        /// <summary>Pulling its downed charge out from among hostiles: no fight is started or kept up meanwhile.</summary>
        internal static bool IsEvacuating(Character bot) => Of(bot) is { Evacuating: true };

        internal static AIObjectiveEscort Of(AIObjectiveManager manager)
        {
            if (manager == null) { return null; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjectiveEscort escort) { return escort; }
            }
            return null;
        }

        /// <summary>Out with its charge (or gathering at the airlock): not available for crew-wide jobs.</summary>
        internal static bool IsOut(Character bot) => Of(bot) is { IsOut: true };

        /// <summary>
        /// Orders that take the bot away from its normal work right now. An escort waiting aboard for its charge to go
        /// out keeps working like anyone else (battle stations, ammo runs, rescues).
        /// </summary>
        internal static bool HasActiveOrders(AIObjectiveManager manager) => HasActiveOrders(manager, fightOk: false);

        /// <summary>
        /// 2.21.3 review: <see cref="HasActiveOrders(AIObjectiveManager)"/> less a fight-intruders order (or a dismissal): the
        /// combat loadout arms the bots told to fight and changes them back while that order stands (it stays until dismissed).
        /// </summary>
        internal static bool HasOrdersBesidesFight(AIObjectiveManager manager) => HasActiveOrders(manager, fightOk: true);

        /// <summary>
        /// 2.22.2 review (combat-5): a player's own order only (a forced order or a current order), not the crew's own sortie:
        /// StayInside holds a board sortie before its vessel is contained, but not a bot a player sent out.
        /// </summary>
        internal static bool HasPlayerOrders(AIObjectiveManager manager) => HasActiveOrders(manager, fightOk: false, sortie: false);

        /// <summary>The orders that take the bot away; <paramref name="fightOk"/>: a fight-intruders order or a dismissal doesn't.</summary>
        private static bool HasActiveOrders(AIObjectiveManager manager, bool fightOk, bool sortie = true)
        {
            if (manager == null) { return false; }
            if (manager.ForcedOrder != null) { return true; }
            // Sent out as reinforcement: as busy as with an order until it is back aboard.
            if (sortie && AutoOf(manager.character) is { OnStandby: false }) { return true; }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjectiveEscort escort && escort.OnStandby) { continue; }
                if (order?.Objective is AIObjectiveHaul { Resting: true }) { continue; }
                if (fightOk && (order?.Objective is AIObjectiveFightIntruders || order?.Identifier == FightOrder || order?.Identifier == DismissOrder)) { continue; }
                return true;
            }
            return false;
        }

        /// <summary>The escorts out with this charge (able to act).</summary>
        internal static List<AIObjectiveEscort> TeamOf(Character charge)
        {
            var team = new List<AIObjectiveEscort>();
            if (charge == null) { return team; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.IsIncapacitated || !c.IsBot) { continue; }
                var escort = Of(c);
                if (escort != null && escort.Charge == charge && escort.IsOut) { team.Add(escort); }
            }
            return team;
        }

        /// <summary>Everyone of ours out there with the charge (not the charge): escorts, other players; the downed too.</summary>
        internal static List<Character> MatesOf(Character charge)
        {
            var mates = new List<Character>();
            if (charge == null) { return mates; }
            var station = MissionStation(charge, automatic: false);
            foreach (var c in Character.CharacterList)
            {
                if (c == charge || c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c) ||
                    (!IsAway(c) && (station == null || RoomSub(c) != station))) { continue; }
                if (Of(c)?.Charge == charge || Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < AIObjectiveEscort.TeamRange * AIObjectiveEscort.TeamRange) { mates.Add(c); }
            }
            return mates;
        }

        /// <summary>Whoever escorts are out with right now.</summary>
        internal static List<Character> Charges() =>
            Character.CharacterList.Where(c => c.IsBot && !c.Removed && !c.IsDead).Select(Of).Where(e => e != null && e.IsOut && e.Charge != null && !e.Charge.Removed && !e.Charge.IsDead)
                .Select(e => e.Charge).Distinct().ToList();

        /// <summary>
        /// An escort actually out there (in the water or in the other sub, not still aboard looking for a suit) is close
        /// enough to take care of the downed charge: no one needs to come from the sub.
        /// </summary>
        internal static bool Handles(Character patient) =>
            TeamOf(patient).Any(e => e.InField && !(e.character.CurrentHull != null && HomeScope.IsHome(e.character.Submarine)) &&
                Vector2.Distance(e.character.WorldPosition, patient.WorldPosition) < AIObjectiveEscort.TeamRange);

        /// <summary>Gear the escort keeps while it has the order (Tidy leaves it alone).</summary>
        internal static bool IsKit(Item item, Character bot) => item != null && Of(bot)?.IsKit(item) == true;

        /// <summary>Put away to make room for a trip outside: not restocked until that order is over.</summary>
        internal static bool LeftBehind(Character bot, CarryEntry entry) =>
            Of(bot)?.LeftBehind(entry) == true || Haul.Of(bot)?.LeftBehind(entry) == true;

        /// <summary>Picked up out there and not stowed yet (Tidy leaves it to the escort, even if the player handed it over).</summary>
        internal static bool IsHaul(Item item, Character bot) => item != null && Of(bot)?.IsHaul(item) == true;

        /// <summary>Out in the field, suited, breathing: find safety shouldn't pull it back into the sub (vanilla follow does the same).</summary>
        internal static bool KeepsOut(Character bot, AIObjectiveFindSafety findSafety)
        {
            var escort = Of(bot);
            bool escorting = escort != null && (escort.IsOut || (escort.Returning && !escort.Idle));
            // Hauling or mining on its own too: vanilla only lets go-to and return orders stay out there.
            if (!escorting && Haul.Of(bot)?.InField != true && SiteWork.Of(bot)?.Working != true) { return false; }
            var hull = bot.CurrentHull;
            // Gathering aboard (or in our station joined to the sub): home's dangers are handled as usual.
            if (hull != null && HomeScope.IsHome(bot.Submarine)) { return false; }
            // A hauler in a fire or gas: find safety gets it out (an escort has its own way out, EscortObjective.ActAvoid).
            if (!escorting && Hazards.Any && Hazards.At(bot) != null) { return false; }
            if (hull == null) { return HumanAIController.HasDivingSuit(bot) || (bot.IsImmuneToPressure && !bot.IsLowInOxygen); }
            if (bot.IsLowInOxygen && (bot.AnimController.HeadInWater ? !HumanAIController.HasDivingGear(bot) : HumanAIController.HasDivingSuit(bot, 0f, requireOxygenTank: false)))
            {
                return false;
            }
            return findSafety == null || !findSafety.NeedMoreDivingGear(hull, AIObjectiveFindDivingGear.GetMinOxygen(bot));
        }

        internal static double DownedFor(Character charge, double now) =>
            downedSince.TryGetValue(charge, out double since) ? now - since : 0.0;

        internal static void NoteTreating(Character patient, Character hand)
        {
            if (treatedAt.Count > 64) { treatedAt.Clear(); }
            treatedAt[patient] = (hand, GameClock.Now);
        }

        /// <summary>Somebody out there was at it within the last seconds.</summary>
        internal static bool TreatedLately(Character patient, double now) => treatedAt.TryGetValue(patient, out var entry) && now - entry.At < TreatMemory;

        /// <summary>Only a candidate. The caller must verify the current objective and contact at the patient's side.</summary>
        internal static Character LastHelper(Character patient) =>
            treatedAt.TryGetValue(patient, out var entry) && GameClock.Now - entry.At < TreatMemory ? entry.Hand : null;

        internal static void GaveUpTreating(Character charge) => treatGaveUp[charge] = GameClock.Now;

        internal static bool TreatGaveUp(Character charge, double now) =>
            treatGaveUp.TryGetValue(charge, out double when) && now - when < GaveUpMemory;
    }
}
