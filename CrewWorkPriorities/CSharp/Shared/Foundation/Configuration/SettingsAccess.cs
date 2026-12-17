// contract 2.22.3 C0 (SPEC-2.22.3 §3.6), frozen; owner after C0: K2 (stub here: single player may edit, nobody else yet).
// Neutral file: the client part is under #if CLIENT. Ref R25: GameClient.cs IsServerOwner; GameServer.cs OwnerConnection;
// Client.cs HasPermission, Connection.
using Barotrauma;
using Barotrauma.Networking;

namespace CrewWorkPriorities
{
    /// <summary>Who may change the settings (2.22.3 §3.6): single player, or the listen server's owner; never another client.</summary>
    internal static class SettingsAccess
    {
        /// <summary>Single player: true. Server: the sender is the owner (OwnerConnection set and equal). A client never asks (C0 stub: single player only).</summary>
        public static bool MayEdit(Client sender) => GameMain.NetworkMember == null;

#if CLIENT
        /// <summary>What the window shows before the server answers (it then waits for mayEdit in the state header).</summary>
        public static bool LocalMayEdit => GameMain.Client == null || GameMain.Client.IsServerOwner;
#endif

        /// <summary>"ok" | "noowner" | "notowner" for the state header (C0 stub: "ok" in single player, else "notowner").</summary>
        public static string Reason(Client sender) => GameMain.NetworkMember == null ? "ok" : "notowner";
    }
}
