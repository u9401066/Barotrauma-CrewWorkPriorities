#if CLIENT
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>One crew question and its reply on the existing LuaCs settings connection.</summary>
    internal static partial class SettingsClient
    {
        /// <summary>LuaCs may drop receives between rounds on the same connection.</summary>
        internal static void RebindNextTime() => boundFor = null;

        /// <summary>Ticket zero with choice zero advertises this client after joining and on each new round.</summary>
        internal static void SendCargo(int ticket, byte choice) => SettingsWindow.Guard("回覆船員請示", () =>
        {
            if (!Bind()) { return; }
            var message = Start(SettingsWire.Cargo);
            message.WriteInt32(ticket);
            message.WriteByte(choice);
            Send(message);
        });

        /// <summary>Zero cancels the outstanding question and has no other fields.</summary>
        private static void OnCargo(IReadMessage message) => SettingsWindow.Guard("讀取船員請示", () =>
        {
            if (boundFor == null || !ReferenceEquals(GameMain.Client, boundFor)) { return; }
            int ticket = message.ReadInt32();
            if (ticket == 0) { CargoPrompt.Close(); return; }
            CargoPrompt.Show(ticket, message.ReadString(), message.ReadString());
        });
    }
}
#endif
