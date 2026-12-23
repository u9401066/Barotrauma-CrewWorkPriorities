// 2.22.6.1 hotfix package B (FIXPLAN-1218 §1 H5-H7): the live checks of the combat fixes, on this round's real turrets,
// water covers and leases. Read-only; only failures print in a live run.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.6.1 combat hotfix's live checks (groups 近身協同, 開放水域, 工作板).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// H5 (muzzlefrom): on a real turret of ours (the lanes' last scan) whose round leaves more than 0.3 m ahead of its pivot, a crewmate
        /// (a 0.2 m capsule) 1 m behind the pivot is never in the lane, nor one 1.4 m beside the pivot (no blast), while one
        /// 0.5 m ahead of the muzzle is; halfway along the barrel only a blast reaches. Silent when muzzlefrom is off or no
        /// turret has a barrel that long.
        /// </summary>
        private static void MuzzleLaneCheck()
        {
            var lane = FiringLanes.CheckLane(30f);
            if (lane == null) { return; }
            const float r = 20f;
            var perp = new Vector2(-lane.Dir.Y, lane.Dir.X);
            bool At(Vector2 p, float blast)
            {
                lane.Blast = blast;
                // 2.26.1: the lane without the loaded round's length, as its shapes are placed here.
                lane.Tail = 0f;
                return lane.HoldsCapsule(p - lane.Dir * 5f, p + lane.Dir * 5f, r);
            }
            var wrong = new List<string>();
            if (At(lane.From - lane.Dir * 100f, 150f)) { wrong.Add("轉軸後 1 公尺被算進去"); }
            if (At(lane.From + perp * 140f, 0f)) { wrong.Add("轉軸旁 1.4 公尺被算進去"); }
            if (!At(lane.Muzzle + lane.Dir * 50f, 0f)) { wrong.Add("砲口前 0.5 公尺沒算到"); }
            if (lane.Lead > 60f && lane.Lead < 300f)
            {
                var mid = lane.From + lane.Dir * (lane.Lead / 2f);
                if (!At(mid, 150f)) { wrong.Add("砲管中段在爆炸範圍內卻沒算到"); }
                if (At(mid, 0f)) { wrong.Add("砲管中段（沒有爆炸）被算進去"); }
            }
            Check("砲口射線：砲口後、轉軸旁不算", wrong.Count == 0, $"{lane.Name}（砲口在轉軸前 {lane.Lead / 100f:0.0} 公尺）：{string.Join("、", wrong)}");
        }

        /// <summary>
        /// H6 (boardwater): while a stay-inside window holds, no water cover for a charge at an enemy vessel already contained
        /// (the boarding exception) is blocked as 不出艙的時段. Silent when no such cover exists.
        /// </summary>
        private static void BoardWaterCheck()
        {
            var wrong = new List<string>();
            Boarding.Water.StayWaivedWrong(wrong, out int looked);
            if (looked == 0) { return; }
            Check("登艦掩護：已壓制的敵船旁，不出艙不擋船外支援", wrong.Count == 0, $"{looked} 個被擋：{string.Join("、", wrong)}");
        }

        /// <summary>
        /// H7 (ownsortie): a live Boarding or Extract lease whose holder runs only the board's own cover sortie (an Auto escort
        /// out, no player order) is not parked as 玩家命令 for more than 5 s; and (H7 review) the holder is not "ordered" where
        /// the clearing asks: Roster.Ordered is false for it, its roster row (when this second's rows have it) is not
        /// MemberAvail.Ordered, and Roster.WhyNot with its lease's need does not say 玩家命令, so it still bids on its own key.
        /// Silent when no such lease exists.
        /// </summary>
        private static void OwnSortieCheck()
        {
            if (!Fixes.OwnSortie.On) { return; }
            double now = GameClock.Now;
            var wrong = new List<string>();
            int looked = 0;
            foreach (var lease in Leases.All())
            {
                var bot = lease.Bot;
                var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
                if (!lease.Live || !Leases.OwnSortie(lease.Kind) || manager == null) { continue; }
                if (Escort.AutoOf(bot) is not { OnStandby: false } || Escort.HasPlayerOrders(manager)) { continue; }
                looked++;
                if (lease.State == LeaseState.Parked && lease.Cause == Leases.ParkCause.Ordered && now - lease.ParkedAt > 5.0)
                {
                    wrong.Add($"{bot.Name}（{lease.Label}，停了 {now - lease.ParkedAt:0} 秒）");
                }
                // H7 review: the sweep alone let the next solve hand the key over (the holder's row dropped as Ordered, its bid
                // refused 玩家命令). Only 玩家命令 counts here: a holder may be refused for its own reasons (down, a tether…).
                if (Roster.Ordered(manager)) { wrong.Add($"{bot.Name}（{lease.Label}，名冊仍算玩家命令）"); }
                foreach (var row in now - Roster.RefreshedAt < 1.5 ? Roster.Rows : System.Array.Empty<MemberRow>())
                {
                    if (row.Id == bot.ID && !row.IsPlayer && row.Avail == MemberAvail.Ordered) { wrong.Add($"{bot.Name}（{lease.Label}，名冊列不可派）"); }
                }
                if (Roster.WhyNot(bot, lease.Need) == "玩家命令") { wrong.Add($"{bot.Name}（{lease.Label}，對自己的鍵出不了價：玩家命令）"); }
            }
            if (looked == 0) { return; }
            Check("工作板自己派的掩護不算玩家命令", wrong.Count == 0, string.Join("、", wrong));
        }
    }
}
