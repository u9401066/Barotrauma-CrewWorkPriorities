// 2.23.0 K5 (SPEC-2.23.0 §5): which device may be wired to which box, and the parts a trip needs. Ref R253: Barotrauma
// v1.15.40.0 ConnectionPanel (Locked, TemporarilyLocked, CanRewire, the required skill and tool), Powered.ValidPowerConnection
// (a junction box takes an input or an output) and GridInfo (Load, Connections).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The wiring's tests (2.23.0).</summary>
    internal static partial class PowerWiring
    {
        /// <summary>A box farther than this from the device is too far for one straight wire (px).</summary>
        private const float MaxWire = 1500f;

        /// <summary>The item has a power connection on a panel (a box, relay or docking port is no device: it carries others' power).</summary>
        private static bool HasPlug(Item item) =>
            item.GetComponent<Powered>() != null && item.GetComponent<PowerTransfer>() == null && item.GetComponent<DockingPort>() == null && Plug(item, out _, out _) != null;

        /// <summary>
        /// The device's power connection, what it draws (0: it gives power) and whether how to wire it is the player's
        /// choice: power both in and out (a battery), or a source that is no fuelled generator (a reactor). Null: none.
        /// </summary>
        private static Connection Plug(Item item, out float need, out bool special)
        {
            need = 0f;
            special = false;
            var panel = item.GetComponent<ConnectionPanel>();
            if (panel == null) { return null; }
            Connection input = null, output = null;
            foreach (var c in panel.Connections)
            {
                if (!c.IsPower) { continue; }
                if (c.IsOutput) { output ??= c; } else { input ??= c; }
            }
            special = output != null && (input != null || item.GetComponent<PowerContainer>() == null);
            if (input != null) { foreach (var p in item.GetComponents<Powered>()) { need += System.Math.Max(0f, p.PowerConsumption); } }
            return input ?? output;
        }

        /// <summary>Any wire on its panel, or taken off and still hanging in it.</summary>
        private static bool Wired(Item item)
        {
            var panel = item.GetComponent<ConnectionPanel>();
            if (panel == null) { return false; }
            if (panel.DisconnectedWires.Count > 0) { return true; }
            foreach (var c in panel.Connections) { if (c.IsConnectedToSomething()) { return true; } }
            return false;
        }

        /// <summary>Whole and fixed in place (not in someone's hands, not lying loose).</summary>
        private static bool Fixed(Item item) =>
            item.Condition > 0f && item.ParentInventory == null && item.GetComponent<ConnectionPanel>()?.CanRewire() == true &&
            (item.GetComponent<Holdable>() is not Holdable { Attachable: true } holdable || holdable.Attached);

        /// <summary>The panel may be rewired by a player now (vanilla's own test on the server).</summary>
        private static bool Unlocked(ConnectionPanel panel) =>
            !panel.Locked && !panel.TemporarilyLocked && !panel.Item.NonInteractable && GameMain.NetworkMember?.ServerSettings?.AllowRewiring != false;

        /// <summary>May this device be wired now, with which of its connections, to which connection of the nearest box.</summary>
        internal static WireMiss Judge(Item device, out Connection plug, out Connection box)
        {
            plug = box = null;
            if (device == null || device.Removed) { return WireMiss.NotOurs; }
            plug = Plug(device, out float need, out bool special);
            bool ours = plug != null && HomeScope.Station != null && device.Submarine == HomeScope.Station && HasPlug(device);
            var why = WireRules.Judge(new WireFacts(ours, ours && Wired(device), ours && !Unlocked(plug.ConnectionPanel), ours && Fixed(device), special));
            if (why != WireMiss.None) { return why; }
            box = NearestBox(device);
            if (box == null) { return WireMiss.NoBox; }
            return Headroom(box, need, out _, out _);
        }

        /// <summary>The power connection of the nearest working junction box of the station with a free place on a grid.</summary>
        private static Connection NearestBox(Item device)
        {
            Connection best = null;
            float bestDistance = MaxWire;
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item == device || item.Removed || item.Submarine != device.Submarine || item.Condition <= 0f) { continue; }
                if (item.GetComponent<PowerTransfer>() is not PowerTransfer transfer || transfer is RelayComponent || !transfer.CanTransfer || item.GetComponent<DockingPort>() != null) { continue; }
                float d = Vector2.Distance(item.WorldPosition, device.WorldPosition);
                if (d >= bestDistance || item.GetComponent<ConnectionPanel>() is not ConnectionPanel panel || !Unlocked(panel)) { continue; }
                foreach (var c in panel.Connections)
                {
                    if (!c.IsPower || c.Grid == null || c.Wires.Count >= c.MaxPlayerConnectableWires || !c.WireSlotsAvailable()) { continue; }
                    (best, bestDistance) = (c, d);
                    break;
                }
            }
            return best;
        }

        /// <summary>The numbers behind a refusal ("（電源最多 400，現在用 320，它要 200 kW）").</summary>
        private static string Detail(Item device, WireMiss why)
        {
            if (why != WireMiss.Overload || Judge(device, out _, out var box) != why || box?.Grid == null) { return ""; }
            Plug(device, out float need, out _);
            Headroom(box, need, out float supply, out float load);
            return $"（電源最多 {supply:0}，現在用 {load:0}，它要 {need:0} kW）";
        }

        /// <summary>The bot has the skill both panels ask for (below it vanilla may shock it).</summary>
        private static bool Skilled(Character bot, Item device, Item box) =>
            device.GetComponent<ConnectionPanel>()?.HasRequiredSkills(bot) == true && box.GetComponent<ConnectionPanel>()?.HasRequiredSkills(bot) == true;

        /// <summary>The device's gates, then: someone of the crew has the skill, and a wire and the tool are there for them (None: yes).</summary>
        private static WireMiss Hands(Item device, out Item box)
        {
            var why = Judge(device, out _, out var at);
            box = at?.Item;
            if (why != WireMiss.None) { return why; }
            why = WireMiss.Skill;
            foreach (var bot in Character.CharacterList)
            {
                if (!Config.IsManagedBot(bot) || !WorldState.IsAvailable(bot) || !Skilled(bot, device, box)) { continue; }
                if (PickWire(bot, device) != null && (!MissingTool(bot, device, box, out var tool) || tool != null)) { return WireMiss.None; }
                why = WireMiss.NoParts;
            }
            return why;
        }

        /// <summary>A new wire: in someone's pocket or a cabinet, no end on anything, never laid.</summary>
        private static bool Unused(Item item) =>
            item.ParentInventory != null && item.GetComponent<Wire>() is Wire { Locked: false } wire &&
            wire.Connections[0] == null && wire.Connections[1] == null && wire.GetNodes().Count == 0;

        /// <summary>The wire for this trip: the bot's own, else one of the station's the supply rule lets it take (no player's); null: none.</summary>
        internal static Item PickWire(Character bot, Item device) =>
            bot.Inventory?.FindItem(Unused, recursive: true) ??
            SupplySource.Pick(i => Unused(i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free, SupplyAsk.Table(bot, device, false), out _);

        /// <summary>
        /// True: a panel asks for a tool the bot doesn't hold (vanilla: a screwdriver, equipped); <paramref name="tool"/> is the
        /// one to take, its own first (null: none to be had).
        /// </summary>
        internal static bool MissingTool(Character bot, Item device, Item box, out Item tool)
        {
            tool = null;
            return Missing(bot, device, device, ref tool) || Missing(bot, box, device, ref tool);
        }

        /// <summary>One panel's part of <see cref="MissingTool"/>.</summary>
        private static bool Missing(Character bot, Item at, Item site, ref Item tool)
        {
            var panel = at.GetComponent<ConnectionPanel>();
            if (panel == null || panel.HasRequiredItems(bot, addMessage: false)) { return false; }
            foreach (var list in panel.RequiredItems.Values)
            {
                foreach (var need in list)
                {
                    if (need.IsOptional) { continue; }
                    tool = bot.Inventory?.FindItem(i => need.MatchesItem(i) && i.Condition > 0f, recursive: true) ??
                        SupplySource.Pick(i => need.MatchesItem(i) && TakeGate.Judge(i) == PlayerFirstVerdict.Free, SupplyAsk.Table(bot, site, false), out _);
                    return true;
                }
            }
            return true;
        }
    }
}
