// 2.23.0 K5 (SPEC-2.23.0 §5): the connecting itself and the answers. Ref R253: Barotrauma v1.15.40.0
// ConnectionPanel.ServerEventRead (the server's own way to take a player's rewiring: CheckCharacterSuccess, then per end
// Wire.TryConnect with a network event and Connection.TryAddLink, and the panel's event); Wire.Connect (both ends on: the
// wire leaves the inventory by itself). API use only.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The wiring's act and its words (2.23.0).</summary>
    internal static partial class PowerWiring
    {
        /// <summary>
        /// Both ends at once, the way the server takes a player's rewiring. Every test is asked again first. Null: connected;
        /// else why not (nothing was changed: a second end that didn't take frees the first).
        /// </summary>
        internal static string Connect(WireJob job, Character bot, Item wireItem)
        {
            var why = Judge(job.Device, out var plug, out var box);
            if (why != WireMiss.None) { return WireRules.Words(why) + Detail(job.Device, why); }
            if (wireItem?.GetComponent<Wire>() is not Wire wire || !Unused(wireItem) || !wireItem.IsOwnedBy(bot)) { return "手上的電線不能用了"; }
            var device = plug.ConnectionPanel;
            var panel = box.ConnectionPanel;
            if (!bot.CanInteractWith(box.Item)) { return "接線盒換了一個，走不到"; }
            if (!Skilled(bot, job.Device, box.Item)) { return WireRules.Words(WireMiss.Skill); }
            if (!device.CheckCharacterSuccess(bot) || !panel.CheckCharacterSuccess(bot)) { return "手滑被電到，先停手"; }
            Plug(job.Device, out float need, out _);
            Headroom(box, need, out float supply, out float load);
            bool on = wire.TryConnect(plug, addNode: true, sendNetworkEvent: true) && plug.TryAddLink(wire) &&
                wire.TryConnect(box, addNode: true, sendNetworkEvent: true) && box.TryAddLink(wire);
            if (!on) { wire.ClearConnections(); }
#if SERVER
            job.Device.CreateServerEvent(device);
            box.Item.CreateServerEvent(panel);
            wire.CreateNetworkEvent();
            bot.Inventory?.CreateNetworkEvent();
#endif
            if (!on) { return "電線接不上去"; }
            job.Done = true;
            Log.Key(LogArea.Home, $"[CWP 接線] {bot.Name} 把 {job.Device.Name} 接到 {box.Item.Name}（{(need > 0f ? $"它要 {need:0} kW，接之前電源最多 {supply:0}、用 {load:0}" : "它供電")}）", Color.LightGreen);
            Speech.Say(bot, Talk.Report, Topic.Work, Lines.Get("wiring.done", "[device] 接好電了，接到 [box]。", ("device", job.Device.Name), ("box", box.Item.Name)), $"cwpwire{job.Device.ID}", 0f);
            return null;
        }

        /// <summary>The refusal in the player's language.</summary>
        private static string Answer(WireMiss why, Item device)
        {
            var name = ("device", device.Name);
            return why switch
            {
                WireMiss.HasWire => Lines.Get("wiring.no.haswire", "[device] 已經有電線了，我們不動接好的線。", name),
                WireMiss.Locked => Lines.Get("wiring.no.locked", "[device] 的面板鎖著，或伺服器不准改線。", name),
                WireMiss.NotReady => Lines.Get("wiring.no.notready", "[device] 壞了，或還沒固定好。", name),
                WireMiss.PlayersChoice => Lines.Get("wiring.no.choice", "[device] 是電池或反應爐，怎麼接要你決定，請自己接。", name),
                WireMiss.NoBox => Lines.Get("wiring.no.box", "[device] 附近沒有接著電、還有空位的接線盒。", name),
                WireMiss.Unknown => Lines.Get("wiring.no.unknown", "最近的接線盒電是從繼電器或電池來的，算不出夠不夠 [device] 用，請自己接。", name),
                WireMiss.Overload => Lines.Get("wiring.no.overload", "[device] 接上去會超載，先加發電機或關掉別的裝置。", name),
                WireMiss.Skill => Lines.Get("wiring.no.skill", "沒有人的電氣技能夠接 [device]。", name),
                WireMiss.NoParts => Lines.Get("wiring.no.parts", "哨站裡沒有可以拿的電線或螺絲起子，不能接 [device]。", name),
                _ => Lines.Get("wiring.nothing", "旁邊沒有要接電的裝置，請站近一點。"),
            };
        }
    }
}
