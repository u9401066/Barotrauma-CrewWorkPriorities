using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>Private crew questions over the LuaCs transport bound in Compat.Settings. Chat remains available.</summary>
    internal static partial class Compat
    {
        // Keep the 40-bit envelope and choices 1..3. Old servers ignore these control messages.
        internal const byte CargoShown = 4, CargoFailed = 5;

#if SERVER
        /// <summary>Only a client that announced this protocol on this connection may receive a prompt.</summary>
        private sealed class CargoPeer
        {
            public int Ticket;
            public bool Receipts;
            public bool Waiting;
        }

        private static readonly ConditionalWeakTable<NetworkConnection, CargoPeer> cargoPeers = new ConditionalWeakTable<NetworkConnection, CargoPeer>();
        private static bool cargoBound;

        /// <summary>Wiring connects the sender and its one answer to the decision's permission checks.</summary>
        internal static Action<Client, int, byte> CargoReply;

        /// <summary>Failure of this optional receive must leave settings and language sync working.</summary>
        private static void BindCargo(MethodInfo receive, Type callback)
        {
            cargoBound = false;
            try
            {
                var handler = typeof(Compat).GetMethod(nameof(OnCargo), BindingFlags.Static | BindingFlags.NonPublic);
                receive.Invoke(networking, new object[] { SettingsWire.Cargo, Delegate.CreateDelegate(callback, handler) });
                cargoBound = true;
            }
            catch (Exception e) { ModLog.Error("Compat.BindCargo", e); }
        }

        /// <summary>The sender comes from LuaCs. Neither the old (0,0) nor the new (0,4) hello grants consent.</summary>
        private static void OnCargo(IReadMessage message, Client client)
        {
            try
            {
                if (message == null || message.LengthBits - message.BitPosition != 40 || client?.Connection is not NetworkConnection connection ||
                    GameMain.Server?.ConnectedClients.Contains(client) != true) { return; }
                int ticket = message.ReadInt32();
                byte choice = message.ReadByte();
                if (ticket == 0 && (choice == 0 || choice == CargoShown))
                {
                    var hello = cargoPeers.GetValue(connection, _ => new CargoPeer());
                    if (choice == CargoShown) { hello.Receipts = true; }
                    return;
                }
                if (ticket <= 0 || !cargoPeers.TryGetValue(connection, out var peer) || peer.Ticket != ticket) { return; }
                if (choice == CargoShown)
                {
                    if (!peer.Waiting) { return; }
                    peer.Waiting = false;
                }
                else
                {
                    if (choice == CargoFailed ? !peer.Receipts : peer.Waiting || choice < 1 || choice > 3) { return; }
                    peer.Ticket = 0;
                }
                CargoReply?.Invoke(client, ticket, choice);
            }
            catch (Exception e) { ModLog.Error("Compat.OnCargo", e); }
        }
#endif

        /// <summary>Do not announce a question twice to a client that can only use the chat fallback.</summary>
        internal static bool CanPrompt(Client client)
        {
#if SERVER
            return cargoBound && networking != null && client?.Connection is NetworkConnection connection &&
                GameMain.Server?.ConnectedClients.Contains(client) == true && cargoPeers.TryGetValue(connection, out _);
#else
            return false;
#endif
        }

        /// <summary>Ticket zero dismisses the window. A false return lets the caller use the chat question instead.</summary>
        internal static bool CargoPrompt(Client client, int ticket, string speaker, string question, out bool receipt)
        {
            receipt = false;
#if SERVER
            try
            {
                // LuaCs broadcasts when given a null connection. Keep the very connection that opted in.
                if (ticket < 0 || !cargoBound || networking == null || client?.Connection is not NetworkConnection connection ||
                    GameMain.Server?.ConnectedClients.Contains(client) != true || !cargoPeers.TryGetValue(connection, out var peer)) { return false; }
                peer.Ticket = 0;
                if (startMethod.Invoke(networking, new object[] { SettingsWire.Cargo }) is not IWriteMessage message) { return false; }
                message.WriteInt32(ticket);
                if (ticket != 0)
                {
                    message.WriteString(speaker ?? "");
                    message.WriteString(question ?? "");
                }
                sendMethod.Invoke(networking, new object[] { message, connection, DeliveryMethod.Reliable });
                peer.Ticket = ticket;
                peer.Waiting = receipt = ticket > 0 && peer.Receipts;
                return true;
            }
            catch (Exception e) { ModLog.Error("Compat.CargoPrompt", e); }
#endif
            return false;
        }
    }
}
