// 2.22.8 (K1, SPEC-2.22.8 §10.2, §10.3): the fire team's round line, the RESULT fields and the 火場 self-checks (a)-(c),
// read by the integrator's Outcomes and Dev live check (ARCHITECTURE 2.22.8 FireTeam). Read-only; prints nothing itself.
using Barotrauma;
using System;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): the board-granted fire team's report and self-checks.</summary>
    internal static partial class FireFighting
    {
        /// <summary>The RESULT line's fire_leases: FireTeam grants the board made this round.</summary>
        internal static int RoundLeases => granted;

        /// <summary>The RESULT line's fire_unstaffed: published hands without a holder for 15 s (dead letters) this round.</summary>
        internal static int RoundUnstaffed => unstaffed;

        /// <summary>
        /// The round line (§10.2): 「火場：火災 n，滅火隊租約 a（第 2 手 b、第 3 手 c、泡沫 0）；沒人能去 d（原因…）；隊員離開火場 e；
        /// 拿不到滅火器 g；不是工作板授予的租約 x」. Null with the board not granting the team this round and nothing counted.
        /// Foam is always 0: vanilla's foam grenade puts out no fire (FoamGrenades.Method).
        /// </summary>
        internal static string RoundLine()
        {
            if (!FireBoardRound && granted == 0 && fires == 0) { return null; }
            var sb = new StringBuilder();
            sb.Append("火場：火災 ").Append(fires).Append("，滅火隊租約 ").Append(granted).Append("（第 2 手 ").Append(secondHands).Append("、第 3 手 ")
                .Append(thirdHands).Append("、泡沫 0）；沒人能去 ").Append(unstaffed);
            if (deadReasons.Count > 0)
            {
                sb.Append("（");
                int n = 0;
                foreach (var pair in deadReasons)
                {
                    if (n++ > 0) { sb.Append("、"); }
                    sb.Append(pair.Key).Append(' ').Append(pair.Value);
                }
                sb.Append("）");
            }
            sb.Append("；隊員離開火場 ").Append(leftFire).Append("；拿不到滅火器 ").Append(noGearEnds).Append("；不是工作板授予的租約 ").Append(claimsWhileBoard);
            if (!FireBoardRound) { sb.Append("（本局 fireboard 關，用舊的挑選）"); }
            return sb.ToString();
        }

        /// <summary>
        /// The 火場 self-checks (§10.3; Dev's live check and cwp_check call this through Group("火場"); each line prints only when
        /// it fails). With the board granting the team: (a) every bot running AIObjectiveFireTeam holds a live FireTeam lease, and
        /// the 2.20.7 ClaimBook holds none (nor did this round); (b) a burning known room whose hand has been published and
        /// unheld for more than 15 s has a declared reason (the fire team's or the incident's); (c) no FireTeam lease holder's
        /// vanilla fire-fighting loop ranks above 0 (a player's order aside). 2.22.9 recheck 2 (r2a-1): with the team handed to
        /// vanilla (fireboard on, the FireTeam kind not on), no room is contained as "nobody can get there" while a bot could go.
        /// </summary>
        internal static void SelfCheck(Action<string, bool, string> check)
        {
            if (check == null || !Config.IsAuthority) { return; }
            if (FireBoardRound && !BoardDecides)
            {
                // 2.22.9 recheck 2 (r2a-1): handed to vanilla, no fire is contained as "nobody can get there" while a bot could go
                // (more than 5 s: FireSafety's 3 s steadiness and a second of refresh).
                double at = Timing.TotalTime;
                foreach (var pair in noHandsSince)
                {
                    if (at - pair.Value <= 5.0) { continue; }
                    check($"交給原版的火場不會被判成沒人能去：{Awareness.RoomName(pair.Key)}", false, $"有人能去，卻已經圍堵 {at - pair.Value:0} 秒");
                }
                return;
            }
            if (!BoardDecides) { return; }
            int stray = 0;
            string strayWho = "";
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.AIController is not HumanAIController ai) { continue; }
                foreach (var o in ai.ObjectiveManager.Objectives)
                {
                    if (o is not AIObjectiveFireTeam || HoldsFireLease(c)) { continue; }
                    stray++;
                    strayWho = c.Name;
                }
            }
            check("每個 FireTeam 租約都由工作板授予（滅火隊目標都有租約）", stray == 0, stray == 0 ? "" : $"{stray} 個沒有租約，例如 {strayWho}");
            int held = TeamClaims.Count;
            check("滅火隊的舊登記簿沒有租約", held == 0 && claimsWhileBoard == 0, $"現在 {held}、本局 {claimsWhileBoard}");
            double now = Timing.TotalTime;
            foreach (var pair in unheldSince)
            {
                if (now - pair.Value <= DeadLetterAfter + 2.0) { continue; }
                var hull = HullOfSlot(pair.Key);
                if (hull == null || hull.FireSources.Count == 0) { continue; }
                bool reason = WhyUnstaffed(hull.ID) != null || IncidentBook.Deferred(IncidentKind.Fire, hull.ID) != null;
                check($"火場有人或有原因：{Awareness.RoomName(hull)}", reason, $"第 {pair.Key % MaxKeys + 1} 個人 {now - pair.Value:0} 秒沒人、沒有原因");
            }
            foreach (var l in Leases.Table)
            {
                if (l.Kind != WorkKind.FireTeam || !l.Live || l.Bot?.AIController is not HumanAIController hai) { continue; }
                var loop = hai.ObjectiveManager.GetObjective<AIObjectiveExtinguishFires>();
                bool quiet = loop == null || loop.Priority <= 0f || hai.ObjectiveManager.IsOrder(loop);
                check($"滅火隊員的原版滅火迴圈歸 0：{l.Bot.Name}", quiet, quiet ? "" : $"優先度 {loop.Priority:0.0}");
            }
        }

        /// <summary>The bot holds a live FireTeam lease.</summary>
        private static bool HoldsFireLease(Character c)
        {
            foreach (var l in Leases.Table)
            {
                if (l.Kind == WorkKind.FireTeam && l.Live && l.Bot == c) { return true; }
            }
            return false;
        }

        /// <summary>The burning hull of a (hull, slot) id (null: not burning now).</summary>
        private static Hull HullOfSlot(int id)
        {
            int hullId = id / MaxKeys;
            foreach (var h in burning)
            {
                if (h.ID == hullId) { return h; }
            }
            return null;
        }
    }
}
