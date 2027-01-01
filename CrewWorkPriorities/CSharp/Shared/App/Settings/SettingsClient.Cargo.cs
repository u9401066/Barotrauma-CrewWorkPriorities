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

        /// <summary>A handled GUI event need not have sent a message. Only a completed send counts.</summary>
        internal static bool SendCargo(int ticket, byte choice)
        {
            bool sent = false;
            SettingsWindow.Guard("回覆船員請示", () =>
            {
                if (!Bind()) { return; }
                var message = Start(SettingsWire.Cargo);
                message.WriteInt32(ticket);
                message.WriteByte(choice);
                Send(message);
                sent = true;
            });
            return sent;
        }

        /// <summary>Zero cancels the outstanding question and has no other fields.</summary>
        private static void OnCargo(IReadMessage message) => SettingsWindow.Guard("讀取船員請示", () =>
        {
            if (boundFor == null || !ReferenceEquals(GameMain.Client, boundFor)) { return; }
            int ticket = message.ReadInt32();
            if (ticket == 0) { CargoPrompt.Close(); return; }
            if (ticket > 0 && !CargoPrompt.Show(ticket, message.ReadString(), message.ReadString()))
            {
                SendCargo(ticket, Compat.CargoFailed);
            }
        });
    }
}
#endif
