// 2.26.2 (play 12-24: the station's generators stood empty and its people beside them): a resident changes the tank or the fuel of
// a station machine as the crew's bot does: the same objective, the same record of the swap (TripOf), so the upkeep follows and
// ends it the same way. What differs: only the station's own spares lying in the station, and no lease.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.26.2: the station's swaps in a resident's hands.</summary>
    internal static partial class Refuel
    {
        /// <summary>One who knows machines goes first.</summary>
        private static readonly Identifier[] MachineSkills = { "mechanical".ToIdentifier(), "electrical".ToIdentifier() };
        /// <summary>The swap waits this long for the resident's own list to take it up (seconds).</summary>
        private const double HandStarts = 5.0;

        /// <summary>How a resident does this machine's swap.</summary>
        private static HandPart HandOf(Machine machine) => new HandPart
        {
            Skills = MachineSkills,
            // The best spare for anybody, looked for once a look: hundreds of tanks lie in a station, and each resident would go through them.
            Open = () => !machine.Item.Removed && TripOf(machine) == null && (machine.HandSpare = HandSpare(machine, null)) != null,
            Appraise = (who, offer) => AppraiseHand(machine, who, offer.Class),
            Make = (who, manager) => StartHand(machine, who, manager),
            Ended = (who, run, done, why) => EndedHand(machine, who, run as AIObjectiveRefuel, done, why),
        };

        /// <summary>He may use the machine and a station spare of it lies where he can take it: the walk to it and on, and its danger.</summary>
        private static Appraisal AppraiseHand(Machine machine, Character who, WorkClass cls)
        {
            if (!machine.Item.IsInteractable(who) || !machine.Item.HasAccess(who)) { return Appraisal.Blocked("用不了這台機器"); }
            var spare = machine.HandSpare;
            if (spare != null && (!MayTake(spare, who) || FailMemory.IsHeld(who, SpareKey(spare), GameClock.Now))) { spare = HandSpare(machine, who); }
            return spare == null ? Appraisal.Blocked("哨站沒有他拿得到的備品") : ChoreBoard.Trip(who, spare.CurrentHull, machine.Item.CurrentHull, cls, spare.ID);
        }

        /// <summary>The station spare a resident takes for this machine (null: none; <paramref name="who"/> null: anybody): the station's own, lying in the station, no player's.</summary>
        private static Item HandSpare(Machine machine, Character who)
        {
            double now = GameClock.Now;
            RefreshSpares(now);
            return Best(machine, who, machine.Due.Level, now, s => s.Place == HomePlace.Station && StationHands.MayUse(s.Item), machine.Due.TopUp, machine.Due.Critical);
        }

        /// <summary>The swap begins with a resident (null: it is off, or somebody has it).</summary>
        private static AIObjective StartHand(Machine machine, Character who, AIObjectiveManager manager)
        {
            if (!BoardOn || machine.Item.Removed || !machine.Offering || TripOf(machine) != null || HandSpare(machine, who) is not Item spare) { return null; }
            var d = machine.Due;
            double now = GameClock.Now;
            bool topUp = d.TopUp;
            var objective = new AIObjectiveRefuel(who, manager, machine.Item, machine.Container, spare, i => Fits(machine, i.Prefab), d.Priority, Settings.Priority, s => NotNeeded(machine, s, topUp))
            { Critical = d.Critical, Leaving = topUp };
            SetTrip(machine, new Job { Bot = who, Objective = objective, Started = now, LastCurrent = now, LookedAt = now, Hand = true });
            machine.Bound = objective;
            machine.BoundBot = who;
            d.Since = double.NaN;
            machine.Note = null;
            Log(machine.Place, $"{Label(machine.Item)} {d.What} → 居民 {who.Name} 去換上 {spare.Name}（{spare.ConditionPercentage:0}%，哨站的）{(d.Critical ? "｜維生，優先" : "")}", d.Critical ? Color.Orange : Color.LightBlue);
            return objective;
        }

        /// <summary>
        /// His run ended: before the swap it is put down and the machine offered again (the crew's turn, StationHands); one that gave
        /// up by itself counts as a failed swap (the machine waits longer each time, he passes that spare over). After the swap only the old unit was still on its way (he puts it away the vanilla way).
        /// </summary>
        private static void EndedHand(Machine machine, Character who, AIObjectiveRefuel run, bool done, string why)
        {
            if (machine.BoundBot == who) { (machine.Bound, machine.BoundBot) = (null, null); }
            if (run?.Old is Item old && !old.Removed && old.GetRootInventoryOwner() == who && who.AIController is HumanAIController ai) { ai.StoreItem(old); }
            if (done || TripOf(machine) is not Job job || job.Bot != who || job.Objective.Swapped) { return; }
            if (run?.Failure is string failure)
            {
                Failed(machine, job, failure, GameClock.Now);
                return;
            }
            Release(machine, job, why);
            machine.CooldownUntil = GameClock.Now + UpdateInterval;
        }
    }
}
