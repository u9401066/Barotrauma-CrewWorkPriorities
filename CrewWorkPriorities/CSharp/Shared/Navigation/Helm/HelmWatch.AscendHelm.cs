// 2.22.0 P4 (A2): the ascend's reads and its one write to the helm. The helm is found through ItemScan (no walk of
// Item.ItemList); every write asks Actuate.May first and is reported to Actuate.Wrote.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The ascend's helm: which terminal, who is at it, what the ledger says about the dry rooms, the write, the radio.</summary>
    internal static partial class HelmWatch
    {
        /// <summary>How far above the sub the target is kept (display units): above 500 the autopilot asks for full speed up (Steering.GetSteeringVelocity).</summary>
        private const float AscendLift = 2000f;
        /// <summary>The target is written again only when the sub moved this far from it (display units): fewer network events.</summary>
        private const float AscendRewrite = 300f;
        /// <summary>The helm's position target differs from the ascend's last write by more than this (display units): someone else wrote it.</summary>
        private const float AscendForeign = 50f;
        private static readonly Identifier PrimaryNavTag = "primarynavterminal".ToIdentifier();

        /// <summary>Per helm item (entity id): its velocity_y_out reaches at least one pump (worked out once per round).</summary>
        private static readonly Dictionary<int, bool> wiredHelms = new Dictionary<int, bool>();

        /// <summary>
        /// The main sub's helm, as <see cref="FindHelm"/> picks it (a working terminal on the sub, the primary one first, not
        /// steering another sub), from the item scan's Steering bucket; <paramref name="broken"/>: the sub has a terminal, but
        /// none works.
        /// </summary>
        private static Steering AscendHelm(Submarine sub, out bool broken)
        {
            broken = false;
            Steering best = null;
            bool bestPrimary = false;
            foreach (var item in ItemScan.Of(ScanBucket.Steering))
            {
                if (item.Submarine != sub) { continue; }
                if (item.Condition <= 0f)
                {
                    broken = true;
                    continue;
                }
                if (item.GetComponent<Steering>() is not Steering s || (s.ControlledSub != null && s.ControlledSub != sub)) { continue; }
                bool primary = item.HasTag(PrimaryNavTag);
                if (best == null || (primary && !bestPrimary))
                {
                    best = s;
                    bestPrimary = primary;
                }
            }
            if (best != null) { broken = false; }
            return best;
        }

        /// <summary>A human player steering the main sub: at this helm, a terminal linked to it, or another nav terminal of the main sub (as <see cref="AtHelm"/>).</summary>
        private static Character PlayerSteering(Steering h, double now)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!Players.Present(c)) { continue; }
                if (Steers(c.SelectedItem, h) || Steers(c.SelectedSecondaryItem, h)) { return c; }
            }
            return PlayerTouch.Since(h.Item, now) <= PlayerTouch.Window ? PlayerTouch.Who(h.Item) : null;
        }

        /// <summary>This selected item steers the main sub through <paramref name="h"/>.</summary>
        private static bool Steers(Item selected, Steering h)
        {
            if (selected == null) { return false; }
            if (selected == h.Item || h.Item.linkedTo.Contains(selected)) { return true; }
            return selected.GetComponent<Steering>() is Steering other && (other.ControlledSub ?? other.Item.Submarine) == Submarine.MainSub;
        }

        /// <summary>
        /// A bot of our crew a player ordered to the helm (the order always wins; vanilla re-applies its mode every frame:
        /// Steering.CrewAIOperate). Not another crew's (a pirate crew always has vanilla's steer orders for its own sub).
        /// </summary>
        private static Character OrderedHelmsman() =>
            Character.CharacterList.FirstOrDefault(c => c.IsBot && c.OnOurTeam() && WorldState.IsAvailable(c) && c.AIController is HumanAIController ai &&
                ai.ObjectiveManager.CurrentOrders.Any(o => o?.Objective is AIObjectiveOperateItem op && op.Component is Steering));

        /// <summary>The share of the dry rooms' volume under water, from the ledger's whole-ship DryVolume stock (NaN: not written).</summary>
        private static float FloodShare()
        {
            if (!ShipLedger.TryStock(new StockId(StockKind.DryVolume), out var dry) || dry.Capacity <= 0f || float.IsNaN(dry.Amount)) { return float.NaN; }
            return Math.Max(0f, Math.Min(1f, 1f - dry.Amount / dry.Capacity));
        }

        /// <summary>Someone else changed the helm since the ascend's last write: the autopilot off, another mode, or another position.</summary>
        private static bool Changed(Steering h)
        {
            if (h != ascendHelm) { return false; }
            if (!h.AutoPilot || !h.MaintainPos || h.LevelStartSelected || h.LevelEndSelected) { return true; }
            return h.PosToMaintain is not Vector2 pos || Vector2.Distance(pos, ascendTarget) > AscendForeign;
        }

        /// <summary>
        /// The ascend's write: the autopilot keeps a position <see cref="AscendLift"/> above the sub (re-written as the sub
        /// moves), only when Actuate.May allows it, reported to Actuate.Wrote; unsentChanges (the field both builds have) sends it to the clients.
        /// </summary>
        private static void WriteAscend(Steering h, Submarine sub, double now)
        {
            bool may = Actuate.May(h.Item, now);
            lastAscendWrite = (now, may);
            if (!may) { return; }
            ascendHelm = h;
            var at = (h.ControlledSub ?? sub).WorldPosition;
            var target = new Vector2(at.X, at.Y + AscendLift);
            bool due = !h.AutoPilot || !h.MaintainPos || h.LevelStartSelected || h.LevelEndSelected ||
                h.PosToMaintain is not Vector2 pos || Vector2.Distance(pos, target) > AscendRewrite;
            if (!due) { return; }
            h.AutoPilot = true;
            h.MaintainPos = true;
            h.LevelStartSelected = false;
            h.LevelEndSelected = false;
            h.PosToMaintain = target;
            h.unsentChanges = true;
            ascendTarget = target;
            Actuate.Wrote(h.Item, "上浮", $"自動駕駛往上 {AscendLift / 100f:0} 公尺", startSaid, now);
        }

        /// <summary>
        /// For the self check: the helm's velocity_y_out reaches at least one pump through wires, relays and circuit boxes
        /// (Item.GetConnectedComponentsRecursive; a path through logic components isn't followed). Worked out once per helm per round.
        /// </summary>
        internal static bool WiredToPumps(Steering h)
        {
            if (h?.Item == null) { return false; }
            if (wiredHelms.TryGetValue(h.Item.ID, out bool known)) { return known; }
            var output = h.Item.Connections?.FirstOrDefault(c => c.Name == "velocity_y_out");
            bool wired = output != null && h.Item.GetConnectedComponentsRecursive<Pump>(output).Count > 0;
            wiredHelms[h.Item.ID] = wired;
            return wired;
        }

        /// <summary>For the self check: the main sub's helm as the ascend sees it (null: none works).</summary>
        internal static Steering MainHelm() => Submarine.MainSub is Submarine sub ? AscendHelm(sub, out _) : null;

        /// <summary>Says a sinking line on the radio: the helmsman, else anyone who can speak; nobody: the journal line was all.</summary>
        private static void Radio(string text, string id)
        {
            var speaker = helmsman != null && Speech.CanSpeak(helmsman) ? helmsman : Speech.Anyone();
            if (speaker == null) { return; }
            Speech.Say(speaker, Talk.Alert, Topic.Helm, text, id, 0f, crew: true);
        }
    }
}
