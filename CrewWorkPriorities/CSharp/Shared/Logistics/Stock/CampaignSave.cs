using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a round adds to the campaign's own records (the trip's line, the use per hour) is written when vanilla saves the
    /// campaign, not when the round ends (2.25.1): a round left without a save, or lost and played again, never happened in the
    /// campaign. Vanilla saves after the round's end (the way to the next level, Save &amp; Quit, the server's "save and end the
    /// round") and in no other case. The records are made at the round's end, before the map moves on and the sub is unloaded.
    /// </summary>
    internal static partial class CampaignSave
    {
        /// <summary>The ended round's writes, waiting for the save, and the session it was played in.</summary>
        private static List<Action> waiting => Lasting.waiting;
        private static ref GameSession session => ref Lasting.session;

        internal static Module Register() => new Module("戰役紀錄")
        {
            Patches = p => p.Patch(typeof(SaveUtil), nameof(SaveUtil.SaveGame), typeof(CampaignSave), postfix: nameof(SavedPostfix),
                args: new[] { typeof(CampaignDataPath), typeof(bool) }),
        };

        /// <summary>At the round's end: written with the next save.</summary>
        internal static void OnSave(Action write)
        {
            session = GameMain.GameSession;
            waiting.Add(write);
        }

        /// <summary>A new round is being made: the one before was not saved (the server saves once more while a round starts).</summary>
        internal static void Forget()
        {
            if (waiting.Count == 0) { return; }
            waiting.Clear();
            Log.Detail(LogArea.Logistics, "[CWP 庫存] 上一回合遊戲沒有存檔：那一趟的航程和用量不記");
        }

        /// <summary>Vanilla wrote the save. It writes one too when it loads or starts a campaign: another session, the round is gone.</summary>
        public static void SavedPostfix()
        {
            try
            {
                if (!ReferenceEquals(session, GameMain.GameSession)) { Forget(); }
                var writes = waiting.ToArray();
                waiting.Clear();
                foreach (var write in writes) { write(); }
            }
            catch (Exception e) { ModLog.Error("CampaignSave", e); }
            finally { session = null; }
        }
    }
}
