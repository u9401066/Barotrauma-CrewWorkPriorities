using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The station's air on the radio (2.20.5's outpost air watch; the data is home's, <see cref="Awareness.RefreshAir"/>):
    /// every 2 s while the station counts for life support, one radio line for the station when a room with people goes
    /// below &lt;Refuel airwarn&gt; (open doors keep the rooms within a few percent, so they cross together), once per room
    /// until it came back <see cref="ReArm"/> above the line, with what is being done about it; said by a bot that can speak
    /// there (<see cref="HomeScope.Available"/>). Station rooms only: the sub's rooms keep their own channels (the air
    /// rescue's warning to a player, damage control), with no new broadcast.
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>The station's air is looked at this often.</summary>
        private const double AirInterval = 2.0;

        private static HashSet<Hull> warned => Mine.warned;
        private static ref double nextAir => ref Mine.nextAir;
        /// <summary>The station room with people and the least oxygen (any room when nobody is inside), for the reports.</summary>
        private static ref Hull lowest => ref Mine.lowest;
        private static ref int lowestPeople => ref Mine.lowestPeople;

        /// <summary>Every <see cref="AirInterval"/> s while the station counts: its worst room, and the warning when a room with people goes airless.</summary>
        private static void WatchAir(Submarine station, double now)
        {
            if (!Cadence.DueNow(ref nextAir, now, AirInterval)) { return; }
            lowest = null;
            lowestPeople = 0;
            Hull worst = null;
            int worstPeople = 0, airlessRooms = 0;
            bool fresh = false;
            foreach (var hull in Awareness.AirRooms)
            {
                if (hull.Removed || hull.Submarine != station) { continue; }
                float oxygen = hull.OxygenPercentage;
                int people = Awareness.PeopleIn(hull);
                if (lowest == null || (people > 0 && lowestPeople == 0) || ((people > 0) == (lowestPeople > 0) && oxygen < lowest.OxygenPercentage))
                {
                    lowest = hull;
                    lowestPeople = people;
                }
                if (Rearmed(oxygen, Settings.AirWarn)) { warned.Remove(hull); }
                if (people <= 0 || oxygen >= Settings.AirWarn) { continue; }
                airlessRooms++;
                fresh |= warned.Add(hull);
                if (worst == null || oxygen < worst.OxygenPercentage) { (worst, worstPeople) = (hull, people); }
            }
            if (fresh) { Warn(station, worst, worstPeople, airlessRooms, now); }
        }

        /// <summary>
        /// A station room with people in it went below &lt;Refuel airwarn&gt;: said once on the radio for the station (the
        /// worst room, and how many are that low), with what is being done (the bot on its way says it itself), why nobody
        /// is going (no spare, nobody free), or that the machine can't keep up; everyone should get to the sub or put on a mask.
        /// </summary>
        private static void Warn(Submarine station, Hull hull, int people, int rooms, double now)
        {
            string room = Storage.HullName(hull) + (rooms > 1 ? $"等 {rooms} 個房間" : "");
            float oxygen = hull.OxygenPercentage;
            // The room's own oxygen machine (2.20.7: the line named the emptiest one anywhere in the station, in a room
            // that had none at all), the emptiest if it has several.
            var machine = RoomMachine(station, hull, out float level);
            bool stationHasOne = machines.Any(m => m.Oxygen && m.Sub == station);
            Character speaker;
            string text;
            if (machine == null)
            {
                speaker = Speech.ForStation(c => HomeScope.SpeaksFor(c, station), HomeScope.Available);
                text = stationHasOne
                    ? PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，這個房間沒有自己的供氧機器（只靠隔壁的空氣），大家回船上或戴面罩！")
                    : PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，哨站沒有供氧的機器，大家回船上或戴面罩！");
            }
            else
            {
                float left = SecondsLeft(level, machine.Rate);
                string state = level <= 0f ? "空了" : float.IsPositiveInfinity(left) ? $"剩 {level:0}%" : $"剩 {left:0} 秒";
                if (TripOf(machine) is Job job)
                {
                    // 2.26.2: a resident doesn't talk on the crew's radio: somebody says it for him.
                    speaker = job.Hand ? Speech.ForStation(c => HomeScope.SpeaksFor(c, station), HomeScope.Available) : job.Bot;
                    text = job.Hand ? PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，{job.Bot.Name} 去換氧氣瓶了！")
                        : PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，我去換氧氣瓶！");
                }
                else
                {
                    speaker = Speech.ForStation(c => HomeScope.SpeaksFor(c, station), HomeScope.Available);
                    text = !Settings.Station ? PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}（設定不管哨站的機器），大家回船上或戴面罩！")
                        : !AnySpare(machine, level, DrawNeed.Critical, now) ? PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，沒有氧氣瓶了，大家回船上或戴面罩！")
                        : machine.Note == NoHandNote ? PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，沒有人有空去換氧氣瓶，請派人去換或解除命令，大家先回船上或戴面罩！")
                        : PhraseBook.Text($"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，供氧跟不上，大家先回船上或戴面罩！");
                }
            }
            Log(HomePlace.Station, $"{room} 氧氣 {oxygen:0}%（{people} 人在最差的那間）：{text}", Color.Orange);
            Speech.Say(speaker, Talk.Alert, Topic.Damage, text, $"cwphomeair{station.ID}", 60f, crew: true);
        }

        /// <summary>The oxygen machine in this very room (the emptiest of several), or null when the room has none of its own (the smoke check asks).</summary>
        internal static Item RoomMachineItem(Hull hull, out float level) => RoomMachine(hull?.Submarine, hull, out level)?.Item;

        /// <summary>The oxygen machine in this very room of <paramref name="sub"/> (the emptiest of several), or null; <paramref name="level"/>: what is left in it.</summary>
        private static Machine RoomMachine(Submarine sub, Hull hull, out float level)
        {
            Machine machine = null;
            level = float.MaxValue;
            if (hull == null) { return null; }
            foreach (var m in machines.Where(m => m.Oxygen && m.Sub == sub && !m.Item.Removed && m.Item.CurrentHull == hull && m.Container.Inventory != null))
            {
                float l = FuelLevel(m, out _);
                if (l < level)
                {
                    level = l;
                    machine = m;
                }
            }
            return machine;
        }

        /// <summary>"｜哨站房間氧氣最低 X 45%（2 人）" for the reports (empty without a station that counts).</summary>
        private static string LowestText() =>
            lowest == null || lowest.Removed || !HomeScope.StationLife ? "" :
            $"｜哨站房間氧氣最低 {Storage.HullName(lowest)} {lowest.OxygenPercentage:0}%{(lowestPeople > 0 ? $"（{lowestPeople} 人）" : "")}";
    }
}
