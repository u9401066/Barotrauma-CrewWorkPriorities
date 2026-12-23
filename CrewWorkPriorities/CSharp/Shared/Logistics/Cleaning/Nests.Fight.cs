// 2.23.0 review (nests-3): whose fight it is. A grown nest lets a pest out every 45 s, and the guard kills it within seconds; the
// ship stays in combat for 30 s after the last known intruder (WorldState) and 5 s more until the ship mode settles, so a test
// that needs a living pest let the flame work for about 10 of every 45 s, and the nest grew back in between. So the fight is
// remembered from its start: the pests' only, or somebody else's too.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The fight under way, and whether the crew has known nothing but vent pests since it began.</summary>
    internal static partial class Nests
    {
        /// <summary>A fight is over this long after its last sign: an intruder, the station's alarm, the ship in combat (s).</summary>
        private const double FightOver = 3.0;
        /// <summary>
        /// The ship's combat lasts at most this long after the last known pest (s: 30 held, 5 to settle, and the ticks); still on
        /// after that, something else holds it.
        /// </summary>
        private const double PestTail = 40.0;
        /// <summary>A creature outside this many seconds from the hull is somebody else's fight.</summary>
        private const float ArrivesWithin = 60f;

        /// <summary>A pest was known in this fight, and somebody or something else was.</summary>
        private static ref bool pestsFight => ref Mine.pestsFight;
        private static ref bool othersFight => ref Mine.othersFight;
        /// <summary>When the fight last gave a sign, and when a pest was last known.</summary>
        private static ref double fightAt => ref Mine.fightAt;
        private static ref double pestAt => ref Mine.pestAt;

        /// <summary>Round start: no fight.</summary>
        private static void ResetFight()
        {
            pestsFight = othersFight = false;
            fightAt = pestAt = double.NegativeInfinity;
        }

        /// <summary>
        /// The fight under way is the vent pests' alone: burning the nest is the answer to it, so the combat it holds up stops
        /// neither the burner nor its cover.
        /// </summary>
        internal static bool PestsOnly() => pestsFight && !othersFight;

        /// <summary>
        /// Once a second (<see cref="Publish"/>, after the second's situation), nest or not: the known intruders, the alarm, the
        /// enemies outside and the ship's mode. A combat that was on before any pest was known counts as somebody else's.
        /// </summary>
        private static void StepFight(double now)
        {
            bool pests = false;
            bool others = StationAlarm.On || ShipMode.EnemyOpen || (Gunnery.MonsterLead(out float arrival) && arrival <= ArrivesWithin);
            Look(WorldState.Intruders, ref pests, ref others);
            Look(HomeScope.StationIntruders, ref pests, ref others);
            bool combat = ShipMode.Mode == ShipModeState.Combat;
            if (pests || others || combat) { fightAt = now; }
            else if (now - fightAt > FightOver)
            {
                pestsFight = othersFight = false;
                return;
            }
            if (pests) { pestAt = now; }
            pestsFight |= pests;
            othersFight |= others || (combat && now - pestAt > PestTail);
        }

        /// <summary>Whether pests, and whether anybody else, are among these.</summary>
        private static void Look(IReadOnlyList<Character> intruders, ref bool pests, ref bool others)
        {
            for (int i = 0; i < intruders.Count; i++)
            {
                if (HomeFacts.IsPest(intruders[i])) { pests = true; }
                else { others = true; }
            }
        }
    }
}
