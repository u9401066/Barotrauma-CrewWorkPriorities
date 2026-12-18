// contract 2.22.3 C0 (SPEC-2.22.3 §4.6, §8.3). Owner after C0: K4. Called by LiveCheck's group "電力" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print; no logic mirrored from the
// code under test: the loads are listed another way (each home sub's own items, not Powered.PoweredList), starving is read
// from vanilla's fields, and each cause is held against a direct read of its grid or its blocker (Ref R28: Powered.cs
// GridInfo Load/Power/Connections, RelayComponent.cs IsOn, PowerTransfer.cs CanTransfer @ v1.15.40.0).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "電力" (2.22.3, K4): the starved-load diagnosis against the round's real grids.</summary>
    internal static partial class DevTest
    {
        /// <summary>A cause is held against the grid only once it has stood this long (it may have just changed).</summary>
        private const double PowerSmokeSettled = 2.0;
        /// <summary>Below this many kW a grid has no power (the diagnosis' "source down" line, A18).</summary>
        private const float PowerSmokeDown = 1f;

        /// <summary>
        /// The group "電力" (§8.3): every important load of the home subs was looked at by the last tick; every one starved now
        /// and then has exactly one cause other than None, consistent with a direct read (Overload: load above power; SourceDown:
        /// under 1 kW; NoSource: no reactor or battery output in its grid; BrokenLink, RelayOpen: the named blocker is in that
        /// state); one not starved now and then has none. A load whose state changed since the tick is skipped. Nothing to
        /// check with &lt;ShipFixes starvedwhy&gt; off or the tick not running.
        /// </summary>
        private static void PowerSmoke()
        {
            FuelGeneratorChargeSmoke();
            if (!Fixes.StarvedWhy.On || !DamageControl.StarvedFresh) { return; }
            double now = Timing.TotalTime;
            var missing = new List<string>();
            var noCause = new List<string>();
            var wrong = new List<string>();
            var stale = new List<string>();
            int looked = 0, starved = 0;
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || !HomeScope.IsHome(sub)) { continue; }
                foreach (var item in sub.GetItems(false))
                {
                    if (item == null || item.Removed || WorldState.IsDecor(item) || PowerSmokeLoad(item) is not Powered powered) { continue; }
                    looked++;
                    bool starvedNow = powered.IsActive && powered.CurrPowerConsumption > 0.1f && powered.Voltage < powered.MinVoltage;
                    var atTick = DamageControl.StarvedAtTick(item);
                    if (atTick == null)
                    {
                        missing.Add(PowerSmokeName(item));
                        continue;
                    }
                    if (atTick.Value != starvedNow) { continue; }
                    var cause = DamageControl.CauseOf(item);
                    if (!starvedNow)
                    {
                        if (cause != StarvedCause.None) { stale.Add($"{PowerSmokeName(item)} {DamageControl.Words(cause)}"); }
                        continue;
                    }
                    starved++;
                    if (cause == StarvedCause.None || !Enum.IsDefined(typeof(StarvedCause), cause))
                    {
                        noCause.Add(PowerSmokeName(item));
                        continue;
                    }
                    var (since, blocker) = DamageControl.StarvedEvidence(item);
                    if (double.IsNaN(since) || now - since < PowerSmokeSettled) { continue; }
                    if (PowerSmokeMismatch(item, cause, blocker) is string why) { wrong.Add($"{PowerSmokeName(item)} {DamageControl.Words(cause)}：{why}"); }
                }
            }
            if (looked == 0) { return; }
            Check($"電力：{looked} 台重要負載都被缺電診斷看過", missing.Count == 0, PowerSmokeList(missing));
            Check("電力：沒缺電的負載沒有原因", stale.Count == 0, PowerSmokeList(stale));
            if (starved == 0) { return; }
            Check($"電力：{starved} 台缺電的重要負載各有一個原因", noCause.Count == 0, PowerSmokeList(noCause));
            Check("電力：原因和直接讀到的電網一致", wrong.Count == 0, PowerSmokeList(wrong));
        }

        /// <summary>
        /// 2.22.6.1 (power-6) "電力：不給燃料發電機充電": with &lt;ShipFixes fuelgens&gt; on, no bot's vanilla "charge batteries"
        /// targets a power container that holds fuel and charges at most 1 kW (read from the live component, not the
        /// definition the guard reads). No bot charging anything: nothing to check.
        /// </summary>
        private static void FuelGeneratorChargeSmoke()
        {
            if (!Fixes.FuelGens.On) { return; }
            var wrong = new List<string>();
            int targets = 0;
            foreach (var bot in Roster.Bots)
            {
                if (bot?.AIController is not HumanAIController ai) { continue; }
                foreach (var objective in ai.ObjectiveManager.Objectives)
                {
                    if (objective is not AIObjectiveChargeBatteries charge) { continue; }
                    foreach (var target in charge.Targets)
                    {
                        if (target?.Item == null || target.Item.Removed) { continue; }
                        targets++;
                        if (target.MaxRechargeSpeed <= 1f && target.Item.GetComponent<ItemContainer>() != null) { wrong.Add($"{bot.Name} → {PowerSmokeName(target.Item)}"); }
                    }
                }
            }
            if (targets == 0) { return; }
            Check($"電力：不給燃料發電機充電（{targets} 個充電目標）", wrong.Count == 0, PowerSmokeList(wrong));
        }

        /// <summary>The item's first powered component that makes it an important load (null: not one).</summary>
        private static Powered PowerSmokeLoad(Item item)
        {
            foreach (var component in item.Components)
            {
                if (component is Powered powered && DamageControl.IsImportantLoad(powered)) { return powered; }
            }
            return null;
        }

        /// <summary>Why the cause doesn't fit what the grid or the named blocker shows now (null: it fits, or Unknown).</summary>
        private static string PowerSmokeMismatch(Item item, StarvedCause cause, Item blocker)
        {
            GridInfo grid = null;
            foreach (var c in item.Connections ?? new List<Connection>())
            {
                if (c.IsPower && !c.IsOutput) { grid = c.Grid; break; }
            }
            switch (cause)
            {
                case StarvedCause.Overload:
                    return grid != null && grid.Load > grid.Power ? null : grid == null ? "沒有電網" : $"負載 {grid.Load:0} 不大於供電 {grid.Power:0} kW";
                case StarvedCause.SourceDown:
                    // 2.22.6.1 (power-3): a named fuel generator really gives nothing (its own charge, read directly).
                    if (blocker?.GetComponent<PowerContainer>() is PowerContainer generator && generator.Charge >= PowerSmokeDown) { return $"{blocker.Name} 還有 {generator.Charge:0} 電"; }
                    return grid == null || grid.Power < PowerSmokeDown ? null : $"電網還有 {grid.Power:0} kW";
                case StarvedCause.NoSource:
                    if (grid == null) { return null; }
                    foreach (var c in grid.Connections)
                    {
                        if (c?.Item != null && c.IsOutput && (c.Item.GetComponent<Reactor>() != null || c.Item.GetComponent<PowerContainer>() != null))
                        {
                            return $"電網裡有 {c.Item.Name}";
                        }
                    }
                    return null;
                case StarvedCause.BrokenLink:
                    if (blocker == null) { return "沒有指出哪一個壞了"; }
                    bool broken = blocker.Condition <= 0f || blocker.ConditionPercentage <= Math.Max(0f, Fixes.BrokenLink.Value) ||
                        blocker.GetComponent<PowerTransfer>() is PowerTransfer transfer && !transfer.CanTransfer;
                    return broken ? null : $"{blocker.Name} 狀態 {blocker.ConditionPercentage:0}%，也沒跳脫";
                case StarvedCause.RelayOpen:
                case StarvedCause.SwitchedOff:
                    return blocker?.GetComponent<RelayComponent>() is RelayComponent relay && !relay.IsOn ? null
                        : blocker == null ? "沒有指出哪一個繼電器" : $"{blocker.Name} 不是開著的繼電器";
                default:
                    return null;
            }
        }

        /// <summary>A load in the check's lines: its name and room.</summary>
        private static string PowerSmokeName(Item item) => $"{item.Name}（{Awareness.RoomName(item.CurrentHull)}）";

        /// <summary>The first five entries, and how many more.</summary>
        private static string PowerSmokeList(List<string> list) =>
            list.Count == 0 ? "" : string.Join("、", list.GetRange(0, Math.Min(5, list.Count))) + (list.Count > 5 ? $" 等 {list.Count} 台" : "");
    }
}
