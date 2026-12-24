using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Clearing the room for a rescue. Vanilla sends no first aid into a room with an enemy in it, so a crewmate (or the
    /// player) down next to an intruder is left to die. Armed crew who know about both go for that intruder before
    /// anything else they'd do on their own; gunners at a turret post stay there while another armed crewmate can go.
    /// First aid follows once the room is clear.
    /// </summary>
    internal static partial class RescueFight
    {
        private static HashSet<(Character, Character)> noted => Mine.noted;

        public static bool Urgent(AIObjectiveFightIntruders fight, Character bot)
        {
            // 2.23.0 recheck: whoever carries someone out of a lost station carries; the others cover (StationDefence).
            if (!Armed(bot) || StationDefence.Carries(bot)) { return false; }
            foreach (var enemy in fight.Targets)
            {
                var patient = Victim(enemy, bot);
                if (patient == null) { continue; }
                if (Gunnery.HoldsPost(bot) && OtherCanGo(bot, enemy)) { continue; }
                if (!noted.Contains((bot, enemy))) { Note(bot, enemy, patient); }
                return true;
            }
            return false;
        }

        /// <summary>
        /// The bot goes for this intruder: the first one per intruder is a key line, the others detail. B11 (2.26.0): "rescue" is only said of
        /// somebody who needs one; on 12-23 the radio called for the rescue of a guest who was standing there unhurt, and nine
        /// alarm lines named one crawler.
        /// </summary>
        private static void Note(Character bot, Character enemy, Character patient)
        {
            bool first = !noted.Any(n => n.Item2 == enemy), rescue = Defenceless(patient);
            noted.Add((bot, enemy));
            string room = RoomOf(enemy)?.DisplayName?.Value ?? "?";
            string line = rescue ? $"[CWP 救援戰] {bot.Name}：{enemy.DisplayName} 在 {patient.Name} 身邊（{room}）→ 先清除入侵者，再讓人進去救"
                : $"[CWP 救援戰] {bot.Name}：{enemy.DisplayName} 進了{room}，{patient.Name} 在裡面 → 先清除入侵者";
            if (first) { Log.Key(LogArea.Combat, line, Color.LightBlue); }
            else { Log.Detail(LogArea.Combat, line); }
            string id = $"cwprescuefight{enemy.ID}";
            if (rescue) { Speech.Say(bot, Talk.Alert, Topic.Rescue, $"{enemy.DisplayName}在{patient.DisplayName}旁邊（{room}），先把它清掉再進去救人！", id, 60f, crew: true); }
            else
            {
                Speech.Say(bot, Talk.Alert, Topic.Rescue, Lines.Get("combat.guard", "[enemy]進了[room]，[who]在裡面，先清掉敵人！",
                    ("enemy", enemy.DisplayName), ("room", room), ("who", patient.DisplayName)), id, 60f, crew: true);
            }
        }

        /// <summary>
        /// A downed or badly hurt crewmate in the intruder's room the bot knows about, or any escort-mission passenger in
        /// that room (protecting them is the job; the bot already knows the intruder). 2.23.0 (&lt;HomeFixes stationdefence&gt;):
        /// one of our station's own people too (not for the ship's watch: it stays aboard), unless they are armed themselves or the
        /// crew is giving the station up (then only the crew's own downed hold anyone back): their lives count.
        /// </summary>
        private static Character Victim(Character enemy, Character bot)
        {
            var hull = RoomOf(enemy);
            if (hull == null) { return null; }
            return Character.CharacterList.FirstOrDefault(c =>
                c != bot && !c.Removed && !c.IsDead && c.IsHuman && c.CurrentHull == hull &&
                ((c.OnOurTeam() && Defenceless(c) && Awareness.Knows(bot, Awareness.Kind.Patient, c)) ||
                 (Passengers.Settings.Guard && Passengers.IsPassenger(c)) ||
                 (Fixes.HomeStationDefence.On && !StationDefence.Withdrawing && !ShipWatch.IsWatch(bot) && HomeScope.IsDweller(c) && !Armed(c))));
        }

        /// <summary>
        /// Can't get away from an intruder: down, or an urgent patient. Down counts on its own: someone paused in a stasis
        /// bag isn't an urgent patient (first aid can do nothing then), but is out cold and an intruder still hurts them.
        /// </summary>
        internal static bool Defenceless(Character c) => c.IsIncapacitated || Patients.IsUrgentPatient(c);

        private static bool OtherCanGo(Character bot, Character enemy) => Character.CharacterList.Any(c =>
            c != bot && c.IsBot && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && !Gunnery.HoldsPost(c) && Armed(c) &&
            Awareness.Knows(c, Awareness.Kind.Intruder, enemy) &&
            c.AIController is HumanAIController ai && ai.ObjectiveManager.GetObjective<AIObjectiveFightIntruders>() != null);

        /// <summary>Carries a weapon (<see cref="Weapons"/>: what the armoury hands out, not a tool).</summary>
        internal static bool Armed(Character c) => c?.Inventory?.FindItem(Weapons.IsWeapon, recursive: true) != null;

        private static Hull RoomOf(Character c) => c.CurrentHull ?? c.AnimController?.CurrentHull;
    }
}
