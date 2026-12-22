// 2.22.8 (integrator, SPEC-2.22.8 §10.3, FIXPLAN-1218 §3.1-§3.3): the self-check groups of the one-owner damage work and the
// 12-18 additions, wired at the merges from the packages' accessors (TESTING 2.22.8 self-checks: 火場, 門, 反應爐 and
// 電力, 焊補 and 認領, 醫藥 (k)(l), K5's gunnergrace count). Read-only; only failures print. Each group
// checks only while its switch decides this round, so with the switch off it has nothing to check (沒對象).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.8 live-check groups: 火場, 門, 反應爐, 電力 (PowerFeed), 焊補, 認領, 戰鬥協助, and 醫藥's dose checks.</summary>
    internal static partial class DevTest
    {
        /// <summary>Group 火場 (§10.3): (a) leases granted by the board, (b) an unstaffed fire has a reason, (c) vanilla's loop at 0.</summary>
        private static void FireTeamSmoke() => FireFighting.SelfCheck(Check);

        /// <summary>
        /// Group 門 (§10.3, TESTING 2.22.8 門): with doorboard latched (a) one deciding writer per door within 10 s, (b) no Job write
        /// inside a player's touch, (c) every live DoorJob lease wants the winner; always (d) no home door changed by nobody.
        /// </summary>
        private static void DoorJobSmoke()
        {
            if (DoorIntents.SwitchOn)
            {
                Check("門 (a)：每扇門最多一個寫入者（DoorJob）", DoorGate.TwoWriters == 0, $"{DoorGate.TwoWriters} 次，例如 {DoorGate.TwoWritersSample}");
                Check("門 (b)：玩家剛動過的門，工作板的工作沒有寫", DoorTouch.TouchViolations == 0, $"{DoorTouch.TouchViolations} 次");
                int off = DoorIntents.Mismatched(Timing.TotalTime, out string sample);
                Check("門 (c)：每個門的租約都照門的決定", off == 0, $"{off} 個，例如 {sample}");
            }
            if (DoorTouch.Unexplained > 0)
            {
                Check("門 (d)：每次門的改變都找得到來源（沒有繞過 DoorGate 的寫入）", false,
                    $"{DoorTouch.Unexplained} 次，最後一扇 #{DoorTouch.UnexplainedDoor}（原版狀態效果或別的模組直接寫門也算在這裡）");
            }
        }

        /// <summary>Group 反應爐 (§10.3, TESTING 2.22.8 反應爐/電力): one owner per reactor, the owner's Override false, no spent rod left beside a live one.</summary>
        private static void ReactorOwnerSmoke()
        {
            if (!ReactorOwner.On) { return; }
            var problems = new List<string>();
            ReactorOwner.SelfCheck(problems);
            foreach (string problem in problems) { Check(problem, false); }
            if (problems.Count == 0) { Check("反應爐：只有一個主人、主人不蓋玩家的設定、換燃料棒不留燒完的", true); }
        }

        /// <summary>The 2.22.8 part of group 電力 (§10.3, TESTING 2.22.8 反應爐/電力): broken links answered, right causes, safe charging, relays asked only.</summary>
        private static void PowerFeedSmoke()
        {
            if (!PowerFeed.On) { return; }
            var problems = new List<string>();
            PowerFeed.SelfCheck(problems);
            StationPower.SelfCheck(problems);
            foreach (string problem in problems) { Check(problem, false); }
            if (problems.Count == 0) { Check("電力：斷線有修理工作、原因正確、過載不充電（繼電器只問不開由靜態規則 CWP120 檢查）", true); }
        }

        /// <summary>
        /// Group 焊補 (§10.3, TESTING 2.22.8 焊補/認領), while weldboard decides: (a) every open breach has a Seal offer, (b) no errand 11/17
        /// claim, (c) a Seal lease with no progress past the stall ended Stalled.
        /// </summary>
        private static void SealSmoke()
        {
            if (!WeldReach.OnBoard) { return; }
            Check("焊補 (a)：每個破洞都有封漏工作", Dispatch.SealUnoffered == 0, $"{Dispatch.SealUnoffered} 次，最後 {Dispatch.SealUnofferedLast}");
            int claims = RosterSweep.ClaimsOnBoard(ErrandSource.Foam) + RosterSweep.ClaimsOnBoard(ErrandSource.OutsideWeld);
            Check("焊補 (b)：weldboard 開著，沒有泡沫／船外焊的舊指派", claims == 0, $"{claims} 次");
            Check("焊補 (c)：沒進展的焊補租約都以「卡住」結束", Dispatch.SealStallMissed == 0, $"{Dispatch.SealStallMissed} 次，最後 {Dispatch.SealStallLast}");
        }

        /// <summary>
        /// Group 認領 (§10.3, TESTING 2.22.8 焊補/認領): (a) no ClaimBook hold of a kind the board solves (FireTeam, DoorJob; 2.22.9:
        /// DamageDuty has no ClaimBook since P2 is deleted), (b) no RosterSweep claim from a 2.22.8 area whose board path was on.
        /// </summary>
        private static void ClaimSmoke()
        {
            // R36 kept fireboard 2.22.10
            int fire = ClaimBook.HoldsWhileSolved(WorkKind.FireTeam), door = ClaimBook.HoldsWhileSolved(WorkKind.DoorJob);
            // R36 kept doorboard 2.22.10
            int allFire = ClaimBook.HoldsThisRound(WorkKind.FireTeam), allDoor = ClaimBook.HoldsThisRound(WorkKind.DoorJob);
            Check("認領 (a)：ClaimBook：FireTeam／DoorJob 認領 0（工作板決定時）", fire + door == 0,
                $"滅火隊 {fire}、門 {door}（本局全部：{allFire}、{allDoor}）");
            string line = RosterSweep.ClaimsOnBoardLine();
            Check("認領 (b)：2.22.8 的工作上板後沒有舊的直接指派", string.IsNullOrEmpty(line), line ?? "");
        }

        /// <summary>
        /// Group 戰鬥協助 (FIXPLAN-1218 §3.2; review combat-6): (a) with gunnergrace, no second gunner picked within 10 s of the
        /// previous pick after a soft end (each pick's real gap, not a round average); (b) with covertenure, no cover key got a
        /// third holder within a minute (8C-5's acceptance line). The other K5 switches are counted on the round line only.
        /// </summary>
        private static void CombatAssistSmoke()
        {
            if (Fixes.CombatGunnerGrace.On && Gunnery.MatePicks > 0)
            {
                string shortest = double.IsInfinity(Gunnery.MateShortest) ? "—" : $"{Gunnery.MateShortest:0.#}";
                Check("戰鬥協助 (a)：第二砲手每 10 秒最多換一次（gunnergrace）", Gunnery.MateTooSoon == 0,
                    $"太快 {Gunnery.MateTooSoon} 次；換上 {Gunnery.MatePicks} 次、最短間隔 {shortest} 秒、緩衝擋下 {Gunnery.MateHeld} 次");
            }
            if (Fixes.IncidentCoverTenure.On && Boarding.TenureKept + Boarding.CoverChurn > 0)
            {
                Check("戰鬥協助 (b)：同一個掩護一分鐘內最多兩人接手（covertenure）", Boarding.CoverChurn == 0,
                    $"{Boarding.CoverChurn} 次，最後 {Boarding.CoverChurnLast}；任期擋下 {Boarding.TenureKept} 人次、提早交還 {Boarding.TenureReleased}");
            }
            // 2.22.10 (K2 merge, NOTES-K2 §5): the 2.22.8 counters' own checks, each only when its feature did something this round.
            if (StayInside.SettledCloses + StayInside.ReopenedSoon > 0)
            {
                Check("戰鬥協助 (c)：判定敵船已壓制後 stayhold 內沒有又開窗（armedwindow）", StayInside.ReopenedSoon == 0, $"{StayInside.ReopenedSoon} 次");
            }
            if (AIObjectiveEscort.GapEntries + AIObjectiveEscort.GapGaveUp > 0)
            {
                Check("戰鬥協助 (d)：護衛游向破洞有進去過（escortgap）", !(AIObjectiveEscort.GapGaveUp > 0 && AIObjectiveEscort.GapEntries == 0),
                    $"放棄 {AIObjectiveEscort.GapGaveUp}、進去 {AIObjectiveEscort.GapEntries}");
            }
            if (AIObjectiveEscort.AmmoDrops > 0)
            {
                Check("戰鬥協助 (e)：丟雜物換彈藥後子彈有變多（escortammo）", AIObjectiveEscort.AmmoDropsUnfed == 0, $"{AIObjectiveEscort.AmmoDropsUnfed} 次");
            }
            if (SubAlert.StableHeld + SubAlert.HoldingBroken > 0)
            {
                Check("戰鬥協助 (f)：說了有人過去，60 秒內有人的工作指向倒下的玩家（stableline）", SubAlert.HoldingBroken == 0, $"{SubAlert.HoldingBroken} 次");
            }
        }

        /// <summary>
        /// The 2.22.8 part of group 醫藥 (FIXPLAN-1218 8M-2, TESTING 2.22.8 醫藥 (k)(l)): (k) no dose check found a violation, (l) no chest
        /// needle wore off while its condition was still there.
        /// </summary>
        private static void DoseSmoke()
        {
            if (DoseLog.Logged == 0 && DoseLog.Wrong == 0 && DoseLog.Warnings == 0) { return; }
            string last = DoseLog.LastWrong.Count > 0 ? DoseLog.LastWrong[DoseLog.LastWrong.Count - 1] : "";
            Check("醫藥 (k)：給藥檢查沒有違規（8M-2）", DoseLog.Wrong == 0,
                DoseLog.Wrong == 0 ? $"記了 {DoseLog.Logged} 次給藥" : $"{DoseLog.WrongText()}；最後：{last}");
            Check("醫藥 (l)：胸腔針沒有在病症還在時退掉（8M-5）", DoseLog.Warnings == 0, $"警告 {DoseLog.Warnings} 次");
        }
    }
}
