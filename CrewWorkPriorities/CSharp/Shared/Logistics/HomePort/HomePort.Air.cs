using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The outpost's air: every 2 s who is in which room and how much oxygen it has, whether the air is failing where people
    /// are (the swap becomes life-critical), one radio line for the outpost when a room with people goes airless (open
    /// doors keep the rooms within a few percent, so they cross together), the arrival report and the readiness line.
    /// </summary>
    internal static partial class HomePort
    {
        /// <summary>A room warned about is warned about again only after its air came back this much (%) above the line.</summary>
        private const float ReArm = 10f;

        private static readonly HashSet<Hull> warned = new HashSet<Hull>();
        private static readonly Dictionary<Hull, int> occupied = new Dictionary<Hull, int>();
        /// <summary>Someone of the crew (a bot or a player) is in one of the outpost's rooms.</summary>
        private static bool peopleInside;
        /// <summary>A room with people in it, or next to one, is below the critical air (<see cref="Settings.Critical"/>).</summary>
        private static bool airFailing;
        /// <summary>The room with people and the least oxygen (any room when nobody is inside), for the reports.</summary>
        private static Hull lowest;
        private static int lowestPeople;

        private static void ResetAir()
        {
            warned.Clear();
            occupied.Clear();
            peopleInside = airFailing = false;
            lowest = null;
            lowestPeople = 0;
        }

        private static void WatchAir(double now)
        {
            occupied.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.Removed || !c.IsHuman || !c.IsOnPlayerTeam || !c.NeedsAir || c.CurrentHull is not Hull hull || hull.Submarine != outpost) { continue; }
                occupied[hull] = occupied.TryGetValue(hull, out int n) ? n + 1 : 1;
            }
            peopleInside = occupied.Count > 0;
            airFailing = false;
            lowest = null;
            lowestPeople = 0;
            Hull worst = null;
            int worstPeople = 0, airlessRooms = 0;
            bool fresh = false;
            foreach (var hull in hulls)
            {
                if (hull.Removed) { continue; }
                float oxygen = hull.OxygenPercentage;
                occupied.TryGetValue(hull, out int people);
                if (lowest == null || (people > 0 && lowestPeople == 0) || ((people > 0) == (lowestPeople > 0) && oxygen < lowest.OxygenPercentage))
                {
                    lowest = hull;
                    lowestPeople = people;
                }
                if (oxygen >= Settings.Air + ReArm) { warned.Remove(hull); }
                if (oxygen >= Settings.Critical) { continue; }
                bool nextTo = people == 0 && hull.GetConnectedHulls(includingThis: false, searchDepth: 1).Any(occupied.ContainsKey);
                if (AirFailing(oxygen, people > 0, nextTo, Settings.Critical)) { airFailing = true; }
                if (people <= 0 || oxygen >= Settings.Air) { continue; }
                airlessRooms++;
                fresh |= warned.Add(hull);
                if (worst == null || oxygen < worst.OxygenPercentage) { (worst, worstPeople) = (hull, people); }
            }
            if (fresh) { Warn(worst, worstPeople, airlessRooms, now); }
        }

        /// <summary>
        /// A room with people in it went below <see cref="Settings.Air"/>: said once on the radio for the outpost (the worst
        /// room, and how many are that low), with what is being done (the bot on its way says it itself), why nobody is
        /// going (no spare, nobody free), or that the machine can't keep up; everyone should get to the sub or put on a mask.
        /// </summary>
        private static void Warn(Hull hull, int people, int rooms, double now)
        {
            string room = Storage.HullName(hull) + (rooms > 1 ? $"等 {rooms} 個房間" : "");
            float oxygen = hull.OxygenPercentage;
            Machine machine = null;
            float level = float.MaxValue;
            foreach (var m in machines.Where(m => m.Oxygen))
            {
                float l = FuelLevel(m, out _);
                if (l < level)
                {
                    level = l;
                    machine = m;
                }
            }
            Character speaker;
            string text;
            if (machine == null)
            {
                speaker = Speech.Anyone(c => c.Submarine == outpost);
                text = $"哨站{room}氧氣只剩 {oxygen:0}%，這裡沒有供氧的機器，大家回船上或戴面罩！";
            }
            else
            {
                float left = SecondsLeft(level, machine.Rate);
                string state = level <= 0f ? "空了" : float.IsPositiveInfinity(left) ? $"剩 {level:0}%" : $"剩 {left:0} 秒";
                if (jobs.TryGetValue(machine.Item, out var job))
                {
                    speaker = job.Bot;
                    text = $"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，我去換氧氣瓶！";
                }
                else
                {
                    speaker = Speech.Anyone(c => c.Submarine == outpost);
                    text = !AnySpare(machine, level, now) ? $"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，沒有氧氣瓶了，大家回船上或戴面罩！"
                        : machine.Note == NoHandNote ? $"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，沒有人有空去換氧氣瓶，請派人去換或解除命令，大家先回船上或戴面罩！"
                        : $"哨站{room}氧氣只剩 {oxygen:0}%，{machine.Item.Name}{state}，供氧跟不上，大家先回船上或戴面罩！";
                }
            }
            Log($"{room} 氧氣 {oxygen:0}%（{people} 人在最差的那間）：{text}", Color.Orange);
            Speech.Say(speaker, Talk.Alert, Topic.Damage, text, $"cwphomeair{outpost.ID}", 60f, crew: true);
        }

        /// <summary>
        /// Once, <see cref="ArrivalDelay"/> seconds after the outpost was found: the machines, their fuel and minutes left,
        /// the spares there and the worst room in one console line; on the radio too when something is low.
        /// </summary>
        private static void Arrival()
        {
            double now = Timing.TotalTime;
            var (oxygen, fuel, oxygenName, fuelName) = CountSpares(now);
            int oxygenMachines = machines.Count(m => m.Oxygen), fuelMachines = machines.Count - oxygenMachines;
            string list = machines.Count == 0 ? "沒有要補燃料的機器" : string.Join("、", machines.Select(MachineText));
            string spareText = SpareText("哨站備用", oxygenMachines, oxygen, oxygenName, fuelMachines, fuel, fuelName);
            string air = lowest == null ? "" : $"｜房間氧氣最低 {Storage.HullName(lowest)} {lowest.OxygenPercentage:0}%{(lowestPeople > 0 ? $"（{lowestPeople} 人）" : "")}";
            bool low = machines.Any(m => FuelLevel(m, out _) < Threshold(m)) || SparesShort(oxygenMachines, oxygen, Settings.SpareOxygen) ||
                SparesShort(fuelMachines, fuel, Settings.SpareFuel) || (lowest != null && lowestPeople > 0 && lowest.OxygenPercentage < Settings.Air);
            Log($"抵達自家哨站 {OutpostName(outpost)}：{list}{(spareText.Length > 0 ? $"｜{spareText}" : "")}{air}", low ? Color.Orange : Color.LightGreen);
            if (!low) { return; }
            Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain")), Talk.Report, Topic.Readiness,
                $"哨站{OutpostName(outpost)}：{list}{(spareText.Length > 0 ? $"；{spareText}" : "")}。", "cwphomearrive", 600f, crew: true);
        }

        /// <summary>"哨站備用：氧氣罐 31 個、乙醇 16 個" (after <paramref name="prefix"/>), only for the kinds of machine the outpost has.</summary>
        private static string SpareText(string prefix, int oxygenMachines, int oxygen, string oxygenName, int fuelMachines, int fuel, string fuelName)
        {
            var parts = new List<string>();
            if (oxygenMachines > 0) { parts.Add($"{oxygenName} {oxygen} 個{(SparesShort(oxygenMachines, oxygen, Settings.SpareOxygen) ? $"（要 {Settings.SpareOxygen}）" : "")}"); }
            if (fuelMachines > 0) { parts.Add($"{fuelName} {fuel} 個{(SparesShort(fuelMachines, fuel, Settings.SpareFuel) ? $"（要 {Settings.SpareFuel}）" : "")}"); }
            return parts.Count == 0 ? "" : $"{prefix}：{string.Join("、", parts)}";
        }

        /// <summary>
        /// The readiness list's line before leaving (null when not at our outpost or it has no machines): the spares left
        /// there; <paramref name="shortage"/> when they won't last until the next visit (fewer than
        /// <see cref="Settings.SpareOxygen"/> oxygen sources or <see cref="Settings.SpareFuel"/> fuel bottles). Nothing is moved.
        /// </summary>
        internal static string ReadinessLine(out bool shortage)
        {
            shortage = false;
            if (!Settings.Enabled || !Config.Enabled || !Here() || machines.Count == 0) { return null; }
            var (oxygen, fuel, oxygenName, fuelName) = CountSpares(Timing.TotalTime);
            int oxygenMachines = machines.Count(m => m.Oxygen), fuelMachines = machines.Count - oxygenMachines;
            shortage = SparesShort(oxygenMachines, oxygen, Settings.SpareOxygen) || SparesShort(fuelMachines, fuel, Settings.SpareFuel);
            return SpareText($"自家哨站{OutpostName(outpost)}的備品", oxygenMachines, oxygen, oxygenName, fuelMachines, fuel, fuelName) +
                (shortage ? "，撐不到下次回來，出港前從船上搬一些過去" : "");
        }
    }
}
