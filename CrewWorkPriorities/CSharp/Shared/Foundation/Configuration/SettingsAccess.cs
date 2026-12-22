// contract 2.22.3 C0 (SPEC-2.22.3 §3.6), frozen; owner after C0: K2. Neutral file: the client part is under #if CLIENT, the
// server's owner test under #if SERVER (GameMain.Server exists only in the DedicatedServer build). K2: the listen server's
// owner rule. Ref R25: GameClient.cs IsServerOwner; GameServer.cs OwnerConnection (null on a dedicated server started without
// an owner key); Client.cs Connection.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who may change the settings (2.22.3 §3.6): single player, the listen server's owner, and (2.25.1) a player the owner gave
    /// every permission, as for the cwp_ console commands (crewworkpriorities.lua, canManage): a dedicated server has no owner.
    /// </summary>
    internal static class SettingsAccess
    {
        /// <summary>
        /// Single player: true. Server: the sender is the owner or has every permission. A client never asks (false there: the
        /// client process never writes the file in multiplayer, R4).
        /// </summary>
        public static bool MayEdit(Client sender)
        {
            if (GameMain.NetworkMember == null) { return true; }
#if SERVER
            return sender != null && (IsOwner(sender) || sender.HasPermission(ClientPermissions.All));
#else
            return false;
#endif
        }

        /// <summary>The player whose computer runs this server (a listen server's owner; a dedicated server has none).</summary>
        public static bool IsOwner(Client client) =>
#if SERVER
            client?.Connection != null && client.Connection == GameMain.Server?.OwnerConnection;
#else
            false;
#endif

#if CLIENT
        /// <summary>What the window shows before the server answers (it then waits for mayEdit in the state header).</summary>
        public static bool LocalMayEdit => GameMain.Client == null || GameMain.Client.IsServerOwner || GameMain.Client.HasPermission(ClientPermissions.All);
#endif

        /// <summary>
        /// "ok" | "noowner" | "notowner" for the state header: "ok" when <see cref="MayEdit"/>; "noowner" on a server started
        /// without an owner (a dedicated server); "notowner" otherwise.
        /// </summary>
        public static string Reason(Client sender)
        {
            if (MayEdit(sender)) { return "ok"; }
#if SERVER
            if (GameMain.Server != null && GameMain.Server.OwnerConnection == null) { return "noowner"; }
#endif
            return "notowner";
        }
    }
}
