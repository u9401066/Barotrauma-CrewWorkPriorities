// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.SweepSmoke.cs
// contract 2.21.0 (base commit; called from DevTest.Checks.cs). Owner after fan-out: WP4 roster-sweep.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of the phase-3 sweep: every site that now asks Roster.Free, its need, and what it answers for the live crew (a tethered bot refused far work, a player never free).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Lists the registered sites and probes them on the live crew, from what really happened this round (read-only):
        /// every site that asked is on the roster's list and on the sweep's plan; each site's last recorded verdict per live
        /// bot, the old test against the roster's, differs only where a tether or a lease explains it; no far site said
        /// "free" to a bot holding a tether (unless the life floor); with &lt;Board claims&gt; on, every live Errand lease has
        /// its owner's latch set and every registered latch its lease (or a stated refusal); no job is a player's.
        /// </summary>
        private static void SweepSmoke()
        {
            if (Submarine.MainSub == null || !Config.IsAuthority)
            {
                if (!liveRun) { Log("名冊判斷點：沒有回合，略過", Color.Orange); }
                return;
            }
            SweepSites();
            SweepVerdicts();
            SweepErrands();
        }

        /// <summary>Every site that asked is on Roster.Sites and on the plan; the planned ones not asked yet are listed (a rare site may not have run).</summary>
        private static void SweepSites()
        {
            var asked = RosterSweep.Asked;
            var planned = new HashSet<string>(RosterSweep.Planned.Select(p => p.Site));
            var notListed = asked.Where(s => !Roster.Sites.ContainsKey(s)).ToList();
            var unplanned = asked.Where(s => !planned.Contains(s)).ToList();
            Check($"名冊判斷點：問過的 {asked.Count} 處都在名冊的清單上（Roster.Sites）", notListed.Count == 0, Few(notListed));
            Check("名冊判斷點：問過的都是計畫裡的判斷點（沒有打錯名字或漏列的）", unplanned.Count == 0, Few(unplanned));
            if (!liveRun)
            {
                var idle = planned.Where(s => !asked.Contains(s)).OrderBy(s => s).ToList();
                Log($"  名冊判斷點：計畫 {planned.Count} 處、這回合問過 {asked.Count} 處{(idle.Count > 0 ? $"｜還沒用到：{string.Join("、", idle)}" : "")}");
            }
        }

        /// <summary>The recorded last verdicts (old test vs the roster's) on the live crew; nothing is recomputed.</summary>
        private static void SweepVerdicts()
        {
            var records = RosterSweep.Verdicts;
            if (records.Count == 0)
            {
                if (!liveRun) { Log($"  名冊判斷點：{(WorkBoard.Active ? "工作板開著，還沒有判斷紀錄" : "工作板沒開，判斷照 2.20.7（沒有新舊可比）")}"); }
                return;
            }
            var unexplained = new List<string>();
            var farFree = new List<string>();
            int compared = 0, tethered = 0;
            foreach (var pair in records)
            {
                var (site, id) = pair.Key;
                var v = pair.Value;
                if (Entity.FindEntityByID(id) is not Character bot || bot.Removed || bot.IsDead) { continue; }
                compared++;
                if (v.Tethered) { tethered++; }
                string who = $"{site}，{bot.Name}";
                // A player is never a pick: the sites ask managed bots only, so a record made for a player is itself a failure
                // (one taken over by a player after its records were made is not).
                if (!v.Managed)
                {
                    unexplained.Add($"{who}：不是受管理的 bot（玩家？）卻有判斷紀錄");
                    continue;
                }
                if (v.Old != v.New && !(v.Tethered && !v.New) && !v.Leased)
                {
                    string now = Roster.Sites.TryGetValue(site, out var need) ? Roster.WhyNot(bot, need) ?? "有空" : "?";
                    unexplained.Add($"{who}：舊 {(v.Old ? "有空" : "沒空")}，新 {(v.New ? "有空" : "沒空")}（{Timing.TotalTime - v.At:0} 秒前；現在：{now}）");
                }
                if (v.Tethered && v.New && (v.Flags & FreeFlags.Far) != 0 && !v.LifeFloor)
                {
                    farFree.Add($"{who}：顧反應爐中卻被當成有空接遠處的事（{Timing.TotalTime - v.At:0} 秒前）");
                }
            }
            Check($"名冊判斷點：新舊判斷只在栓繩或租約時不同（{compared} 筆，其中 {tethered} 筆在栓繩中）", unexplained.Count == 0, Few(unexplained));
            Check("名冊判斷點：顧反應爐的 bot 從沒被遠處的判斷點當成有空（救命而沒別人能去除外）", farFree.Count == 0, Few(farFree));
        }

        /// <summary>With &lt;Board claims&gt; on: the Errand leases against the owners' latches, both ways; no job a player's.</summary>
        private static void SweepErrands()
        {
            if (!WorkBoard.IsOn(WorkKind.Errand))
            {
                if (!liveRun) { Log("  差事租約：<Board claims> 沒開（或工作板沒開），各模組照 2.20.7 自己逾時"); }
                return;
            }
            double now = Timing.TotalTime;
            var rows = RosterSweep.Errands();
            var live = new HashSet<BoardLease>(Leases.All().Where(l => l.Kind == WorkKind.Errand));
            var noLease = new List<string>();
            var stale = new List<string>();
            var players = new List<string>();
            int refused = 0, ending = 0;
            foreach (var row in rows)
            {
                string who = $"{row.Label}（{row.Bot?.Name ?? "?"}，{row.Key}）";
                if (row.Bot == null || !Config.IsManagedBot(row.Bot)) { players.Add(who); }
                if (row.Refused != null) { refused++; }
                // A lease that ended (expired, or released by the board going off) queues the owner's end callback for the
                // holder's next sort (Leases.End → WorkBoard.Queue → RosterSweep.Ended, which forgets the job or marks it
                // refused). Until it runs the job still points at the ended lease: that is the end in progress, not a job
                // without a lease, for the same slack as a finished job's release below.
                if (row.Held && row.Refused == null && row.Lease != null && !row.Lease.Live && now - row.Lease.EndedAt <= 10.0)
                {
                    ending++;
                    continue;
                }
                if (row.Held && row.Refused == null && (row.Lease == null || !live.Contains(row.Lease)))
                {
                    noLease.Add(row.Lease != null && !row.Lease.Live
                        ? $"{who}：租約 {now - row.Lease.EndedAt:0} 秒前就結束了，差事的收尾一直沒跑"
                        : $"{who}：還在做卻沒有租約");
                }
                // The release of a finished job is queued to the next safe point: a few seconds of slack.
                if (!row.Held && row.Lease != null && live.Contains(row.Lease) && now - (double.IsNaN(row.Cleared) ? row.Since : row.Cleared) > 10.0)
                {
                    stale.Add($"{who}：差事結束了，租約還在");
                }
            }
            // Every row with a lease is accounted for above (a finished one within its slack included).
            var known = new HashSet<BoardLease>(rows.Where(r => r.Lease != null).Select(r => r.Lease));
            foreach (var lease in live)
            {
                if (lease.Bot == null || !Config.IsManagedBot(lease.Bot)) { players.Add($"差事租約 {lease.Key} 在 {lease.Bot?.Name ?? "?"} 身上"); }
                // Only this package's sources (the empties' and the reactor rods' errands are other packages').
                if (lease.Key.Sub >= (int)ErrandSource.TurretAmmo && (lease.Key.Sub <= (int)ErrandSource.WardRound || lease.Key.Sub == (int)ErrandSource.CombatGear) && !known.Contains(lease))
                {
                    stale.Add($"{lease.Key}（{lease.Bot?.Name}）：有租約，但沒有對應還在的差事");
                }
            }
            Check($"差事租約：每件還在做的差事都有租約（{rows.Count} 件，{refused} 件被拒並照 2.20.7，{ending} 件租約剛結束、收尾排隊中）", noLease.Count == 0, Few(noLease));
            Check($"差事租約：每個差事租約都對應一件還在做的差事（{live.Count} 個）", stale.Count == 0, Few(stale));
            Check("差事租約：沒有一件差事派給玩家", players.Count == 0, Few(players));
        }
    }
}
