using System.Collections.Generic;

namespace CrewWorkPriorities
{
    internal static partial class DevTest
    {
        /// <summary>Observe the board's real reserve and its hand-off. Start no objective and grant no work here.</summary>
        private static void ObserveSurgeryStandby(OpRun run, int sec)
        {
            var reserve = Leases.Holder(new WorkKey(WorkKind.Standby, run.Medic.ID, 0));
            if (reserve == null || !reserve.Live || reserve.Bot != run.Medic) { return; }
            if (run.StandbyAt < 0)
            {
                if (reserve.State == LeaseState.Parked || reserve.Hold != LeaseHold.Reserve) { return; }
                run.StandbyAt = sec;
                Surgery.Settings.Operate = true;
                Surgery.DecideNow();
                Surgery.OperateNow();
                Log($"operate standby：第 {sec} 秒 {run.Medic.Name} 醫療待命，開放評估手術");
                return;
            }
            var lease = Leases.Holder(SurgeryJobs.OperateKey(run.Patient));
            if (lease == null || !lease.Live || lease.Class != WorkClass.Support || lease.Bot != run.Medic ||
                reserve.State != LeaseState.Parked || reserve.ParkedBy != lease || Surgery.OpOf(run.Patient)?.Surgeon != run.Medic) { return; }
            run.GrantedAt = sec;
            Log($"operate standby：第 {sec} 秒 {run.Medic.Name} 暫停醫療待命，接手 {run.Patient.Name} 的手術");
        }

        /// <summary>One qualified medic, already waiting for the same patient whose condition needs surgery.</summary>
        private static void SurgeryStandbyChecks()
        {
            Check("手術：止痛藥剛注射不重拿，等滿 40 秒仍需要才可再拿，兩劑後停止",
                Surgery.MayFetchPainkiller(0, double.NaN, 1.0) && !Surgery.MayFetchPainkiller(1, 10.0, 10.088) &&
                !Surgery.MayFetchPainkiller(1, 10.0, 49.99) && Surgery.MayFetchPainkiller(1, 10.0, 50.0) &&
                !Surgery.MayFetchPainkiller(2, 10.0, 90.0));
            var progress = new Surgery.OpProgress();
            Check("手術：醫師取物途中玩家接手或已另行開刀就讓出，CPR 協助與無人接手時繼續",
                Surgery.YieldBeforeCut(progress, true, false, false) && Surgery.YieldBeforeCut(progress, false, false, true) &&
                !Surgery.YieldBeforeCut(progress, true, true, false) && !Surgery.YieldBeforeCut(progress, false, false, false));
            progress.Opened.Add(Barotrauma.LimbType.Torso);
            Check("手術：已下刀或在收尾，玩家靠近不會使醫官棄置切口",
                !Surgery.YieldBeforeCut(progress, true, false, true) &&
                !Surgery.YieldBeforeCut(new Surgery.OpProgress { CloseOnly = true }, true, false, true) &&
                !Surgery.YieldBeforeCut(new Surgery.OpProgress { Aborting = "中止" }, true, false, true));

            const int medic = 7, patient = 12;
            var member = new MemberRow(medic, false, 1, 0, 0, MemberFitness.Fit, MemberAvail.Free, 70, 0, 0, 0, true, false, false);
            var key = new WorkKey(WorkKind.Job, patient, SurgeryJobs.OperateSource);
            var operation = SurgeryJobs.SurgicalOffer(key, "開刀", 1, WorkClass.Support, float.PositiveInfinity, null, out float lives);
            var standby = new WorkOffer(new WorkKey(WorkKind.Standby, medic), "待命", "醫療回報", MedBrief.StandbyPriority,
                siteHull: 1, cls: WorkClass.Station, continuity: Continuity.Continuous, pinnedTo: medic);
            LeaseRow Reserve(int sub, int target = medic) => new LeaseRow(new WorkKey(WorkKind.Standby, target, sub), medic,
                WorkClass.Station, LeaseHold.Reserve, LeaseState.Working, 0, 0, standby.Value);
            var held = Reserve(0);
            var members = new[] { member };
            var leases = new[] { held };
            var bids = new[] { new BidRow(medic, standby.Key, standby.Value, 0.21f), new BidRow(medic, key, operation.Value - 0.80f) };
            var offers = new[] { standby, operation };
            var layers = new Dictionary<WorkKey, Layer> { [standby.Key] = Layer.Rest, [key] = Layer.Rest };
            var plan = ClearingHouse.SolveLayered(offers, layers, members, bids, leases, 20, null, Weights.Default, null, true);
            var legacy = ClearingHouse.Solve(offers, members, bids, leases, 20, null);
            bool Won(ClearingPlan p) => p.Grants.Count == 1 && p.Grants[0].MemberId == medic && p.Grants[0].Key.Equals(key);
            Check("手術：待命醫官在兩種派工模式都能接手已通過評估的開刀工作", Won(plan) && Won(legacy));
            Check("手術：暫停自己的醫療待命，保持雙手與支援條件，不假報緊急",
                LeaseRules.Admit(operation, true, held, 20, ClearingHouse.Horizon, false, default, false, 0).Verdict == AdmitVerdict.GrantAndPark &&
                (operation.Needs & WorkNeeds.BothHands) != 0 && !operation.NoDecline && !operation.HasClock &&
                operation.Class == WorkClass.Support && Stakes.Resolve(operation, 0).Layer == Layer.Rest && lives == 0f);
            var damage = Reserve(1);
            var matrix = ClearingMatrix.Build(new[] { operation }, members, bids, new[] { damage }, 20, null);
            var ordinary = new WorkOffer(new WorkKey(WorkKind.Job, patient), "一般工作", "Surgery", operation.Value,
                cls: WorkClass.Support, needs: WorkNeeds.BothHands);
            Check("手術：不動損管或他人待命，不讓一般工作跟著插隊",
                matrix.Why[0, 0] == ClearingMatrix.Block.Reserve &&
                LeaseRules.Admit(operation, true, damage, 20, ClearingHouse.Horizon, false, default, false, 0).Verdict == AdmitVerdict.Refuse &&
                !LeaseRules.MayPauseReserve(operation, Reserve(0, 9)) && !LeaseRules.MayPauseReserve(ordinary, held));
            var blocked = ClearingHouse.Solve(offers, members, new[] { bids[0] }, leases, 20, null);
            Check("手術：手術評估未通過時繼續醫療待命", blocked.Grants.Count == 1 && blocked.Grants[0].Key.Equals(standby.Key));
        }
    }
}
