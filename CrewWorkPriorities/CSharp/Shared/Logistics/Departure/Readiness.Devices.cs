// 2.22.5 K4 (SPEC-2.22.5 §3.6 R7, design B12; contract C0): the departure check lists the sub's engines, ballast pumps and
// sonar below the upkeep overhaul threshold (<Upkeep overhaul>, 95 by default; the ones below vanilla's repair
// threshold are already on the 待修 line), in the readiness report and the departure notice, and a crewmate says the
// ready.devices line once per docking. Nothing new picks a bot: the overhaul repairs them while docked, and since 2.26.2 it takes a
// device named here for known, though nobody has been in its room this stay (the line promised it, and with everybody ashore
// the helm and the engine left port as worn as they were).
// The component types: Ref R56 (Engine.cs, Pump.cs, Sonar.cs @ v1.15.40.0). A ballast pump is a pump tagged "ballast" or in a
// room whose name has "ballast", as vanilla tells them apart (Ref R61 @ v1.15.40.0 0d8280eb13: Submarine.cs:1514 the
// neutral-ballast setup, Hull.cs:1406 CreateRoomName, AIObjectivePumpWater.cs:60 skips Tags.Ballast pumps). Only while
// <ShipFixes readydevices> is on.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The departure check's devices below the overhaul threshold (2.22.5 R7, design B12).</summary>
    internal static partial class Readiness
    {
        /// <summary>The checklist line of the worn devices starts with this (spoken on its own, by <see cref="SayDevices"/>).</summary>
        internal const string DevicesPrefix = "整修：";
        /// <summary>The ready.devices line was said this docking.</summary>
        private static ref bool devicesSaid => ref Lasting.devicesSaid;
        /// <summary>The devices found by the last checklist line (reused).</summary>
        private static readonly List<Item> lowDevices = new List<Item>();

        /// <summary>
        /// Adds the sub's engines, ballast pumps and sonar whose condition is below the overhaul threshold, and not below
        /// vanilla's repair threshold (those are 待修), to <paramref name="into"/>. Nothing with the switch off or the overhaul at 0.
        /// </summary>
        internal static void LowDevices(List<Item> into)
        {
            if (into == null || !Fixes.ShipReadyDevices.On || !Upkeep.Settings.Enabled || Upkeep.Settings.Overhaul <= 0f) { return; }
            foreach (var item in Item.RepairableItems)
            {
                if (item != null && Low(item)) { into.Add(item); }
            }
        }

        /// <summary>One of the sub's listed devices, worn but not below vanilla's repair threshold.</summary>
        private static bool Low(Item item) =>
            !item.Removed && !WorldState.IsDecor(item) && HomeScope.PlaceOf(item.Submarine) == HomePlace.Sub &&
            item.ConditionPercentage < Upkeep.Settings.Overhaul && Upkeep.OnlyOverhaul(item) && IsDevice(item);

        /// <summary>The crew has named this device as worn at this docking (<see cref="SayDevices"/>): the overhaul knows of it.</summary>
        internal static bool Named(Item item) => devicesSaid && Low(item);

        /// <summary>An engine, a sonar, or a ballast pump (tagged ballast or in a ballast room, as vanilla's own checks).</summary>
        private static bool IsDevice(Item item) =>
            item.GetComponent<Engine>() != null || item.GetComponent<Sonar>() != null ||
            (item.GetComponent<Pump>() != null && (item.HasTag(Tags.Ballast) || (item.CurrentHull?.RoomName?.Contains("ballast", StringComparison.OrdinalIgnoreCase) ?? false)));

        /// <summary>The checklist's line ("整修：引擎、壓艙泵×2（低於 95%）"; null: none), added to <paramref name="all"/> too.</summary>
        private static string DeviceLine(List<string> all)
        {
            lowDevices.Clear();
            LowDevices(lowDevices);
            if (lowDevices.Count == 0) { return null; }
            string line = $"{DevicesPrefix}{Names(lowDevices, "、")}（低於 {Upkeep.Settings.Overhaul:0}%）";
            all.Add(line);
            return line;
        }

        /// <summary>The devices' names, the same ones counted ("壓艙泵×2"), at most five.</summary>
        private static string Names(List<Item> items, string separator)
        {
            var names = items.GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).ToList();
            return string.Join(separator, names.Take(5)) + (names.Count > 5 ? $"{separator}…" : "");
        }

        /// <summary>
        /// After the docking's first checklist report: the ready.devices line by a crewmate (the captain first; Report), once
        /// per docking, and its Detail line. Nothing when no device is low.
        /// </summary>
        private static void SayDevices()
        {
            if (devicesSaid || !Fixes.ShipReadyDevices.On) { return; }
            devicesSaid = true;
            lowDevices.Clear();
            LowDevices(lowDevices);
            if (lowDevices.Count == 0) { return; }
            string pct = $"{Upkeep.Settings.Overhaul:0}";
            Log.Detail(LogArea.Logistics, $"[CWP 整備] 出港前要整修：{Names(lowDevices, "、")}（低於 {pct}%；停靠時的整修會修）");
            string separator = Lines.Language.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0 ? "、" : ", ";
            string text = Lines.Get("ready.devices", "出港前：[list]狀況偏低（低於[pct]%），要整修。", ("list", Names(lowDevices, separator)), ("pct", pct));
            Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain")), Talk.Report, Topic.Readiness, text, "cwpreadydevices", 60f, crew: true);
            lowDevices.Clear();
        }
    }
}
