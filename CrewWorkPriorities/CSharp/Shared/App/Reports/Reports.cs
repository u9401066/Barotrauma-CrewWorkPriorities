using Barotrauma;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_status: the settings in use, every feature's own line, what each bot is doing and what it would do next.</summary>
    internal static partial class Reports
    {
        internal static Module Register() => new Module("工作追蹤") { Reset = ResetTrace };

        public static string Status()
        {
            WorldState.Refresh(force: true);
            var sb = new StringBuilder();
            sb.AppendLine($"[CWP] enabled={Config.Enabled}, authority={Config.IsAuthority}, 追蹤={Config.Trace}｜戰鬥={WorldState.InCombat} 登艦={WorldState.Boarded} 停靠={WorldState.Docked} 前哨站={WorldState.AtOutpost} 自家哨站={WorldState.AtHome}");
            sb.AppendLine($"{Modules.Summary()}｜{Bindings.Summary()}");
            sb.AppendLine(Armory.Summary());
            sb.AppendLine(Gunnery.Summary());
            sb.AppendLine(FieldsOfFire.Summary());
            sb.AppendLine(ReactorFuel.Summary());
            sb.AppendLine(HomeScope.Summary());
            if (HomeScope.Station != null) { sb.AppendLine(Awareness.AirSummary()); }
            // 2.22.10 (NOTES-K3 §5): the recall runs at any outpost, so its summary shows without a station too.
            sb.AppendLine(HomeScope.Station != null ? $"{DamageControl.StationSummary()}｜{Departure.RecallSummary()}" : Departure.RecallSummary());
            sb.AppendLine($"{Refuel.Summary()}｜{BuddyAid.AirSummary()}");
            sb.AppendLine(Upkeep.Summary());
            sb.AppendLine(Empties.Summary());
            sb.AppendLine($"{BulkHaul.Summary()}｜{StationHands.Summary()}"); // 2.23.0 K4
            sb.AppendLine(Doorways.Summary());
            sb.AppendLine(Perf.Summary());
            // 2.21.1: the audit's round so far (also with <Audit lines="off">, which only stops its console lines).
            sb.AppendLine(Audit.Summary());
            sb.AppendLine($"工作板：{WorkBoard.ModeLine()}");
            string stock = AmmoStock.Summary();
            if (stock.Length > 0) { sb.AppendLine(stock); }
            string level = DamageControl.Level switch { 2 => $"危急（{DamageControl.CrisisReason}）", 1 => "損管中", _ => "平時" };
            sb.AppendLine($"損管：{level}｜破洞 {DamageControl.Breaches}｜{Precious.Summary()}｜{FoamGrenades.Summary()}｜{WeldWatch.Summary()}");
            sb.AppendLine(WeldReach.Summary());
            sb.AppendLine(Dispatch.Summary());
            sb.AppendLine(SealGuard.Summary());
            sb.AppendLine(FireSafety.Summary());
            sb.AppendLine($"{Meltdown.Summary()}｜{SuitRun.Summary()}｜{DivingGear.Summary()}｜{SelfCare.Summary()}");
            sb.AppendLine(Awareness.Summary());
            sb.AppendLine($"{Senses.Summary()}｜{Investigation.Summary()}");
            sb.AppendLine($"{NeurotraumaCare.Summary()}｜{MedicalKnowledge.UseSummary()}｜{MedicalCrafting.Summary()}｜{BloodTypes.Summary()}");
            // 2.22.10 (NOTES-K2 §3, lint R37): the capability, not "is Neurotrauma there" (the core is declared at every load).
            if (MedicalKnowledge.HasBloodTypes) { sb.AppendLine(BloodBank.Summary()); }
            if (Capabilities.Has(Capability.Surgery)) { sb.AppendLine(Surgery.Summary()); }
            sb.AppendLine(Fabrication.Summary());
            sb.AppendLine(RescueGate.Summary());
            sb.AppendLine(Speech.Summary());
            sb.AppendLine(Storage.Summary());
            if (HomeScope.Station != null) { sb.AppendLine($"{Ownership.Summary()}{Loadout.HomeSummary()}"); }
            sb.AppendLine($"{Pockets.Summary()}｜{Recharge.Summary()}｜{HealthScanner.Summary()}");
            sb.AppendLine($"{FloorSweep.Summary()}｜{Trail.Summary()}");
            sb.AppendLine(Travel.Summary());
            sb.AppendLine(RouteMend.Summary());
            sb.AppendLine($"{RouteBook.Summary()}｜{IdleRooms.Summary()}");
            sb.AppendLine(Triage.Summary());
            sb.AppendLine(MedBrief.Summary());
            sb.AppendLine(Rounds.Summary());
            sb.AppendLine(Watch.Summary());
            sb.AppendLine(Efficacy.Summary());
            sb.AppendLine(Hazards.Summary());
            sb.AppendLine(Supplies.Summary());
            sb.AppendLine(Sidearm.Summary());
            sb.AppendLine(Teamwork.Summary());
            sb.AppendLine(Passengers.Summary());
            sb.AppendLine($"{HelmWatch.Summary()}｜{BattleDoors.Summary()}｜{Readiness.Summary()}");
            sb.AppendLine($"{Departure.Summary()}｜{Extinguishers.Summary()}");
            sb.AppendLine($"{Lending.Summary()}｜{Scooters.Summary()}｜{Kills.Summary()}｜{InjuryLog.Summary()}");
            string acting = WorldState.ActingMedic != null ? $"（代理醫師：{WorldState.ActingMedic.Name}）" : "";
            sb.AppendLine($"可用醫師：{(WorldState.AvailableMedics.Any() ? string.Join(", ", WorldState.AvailableMedics.Select(c => c.Name)) : "無")}{acting}");
            var gaps = Config.Fallback.Where(f => WorldState.Holds(f.When) && !WorldState.IsCovered(f)).ToList();
            sb.AppendLine($"人手缺口（由補位清單接手）：{(gaps.Any() ? string.Join(", ", gaps) : "無")}");

            int count = 0;
            foreach (var character in Character.CharacterList)
            {
                if (!Config.IsManagedBot(character)) { continue; }
                count++;
                var manager = ((HumanAIController)character.AIController).ObjectiveManager;
                var profile = Config.GetProfile(character);
                string job = character.Info?.Job?.Prefab?.Identifier.Value ?? "?";
                if (profile == null)
                {
                    sb.AppendLine($"- {character.Name} [{job}] 原版行為（仍計入人手）");
                }
                else
                {
                    var listed = profile.Tasks.Select(t => t.ToString());
                    var fallback = profile.Effective.Where(t => t.IsFallback && TaskSpawner.IsActive(t)).Select(t => $"*{t}");
                    sb.AppendLine($"- {character.Name} [{job}] {profile.Id}：{string.Join(" > ", listed.Concat(fallback))}");
                    if (profile.Carry.Any())
                    {
                        sb.AppendLine($"    攜帶：{string.Join(", ", profile.Carry.Select(c => $"{c.Key} {Loadout.CountCarried(character, c)}/{c.Count}"))}");
                    }
                    if (profile.Wear.Any())
                    {
                        sb.AppendLine($"    穿戴：{string.Join(", ", profile.Wear.Select(w => Loadout.DescribeWear(character, w)))}");
                    }
                    if (profile.Arm != null && Armory.Settings.Enabled)
                    {
                        sb.AppendLine($"    {Armory.DescribeBot(character, profile.Arm)}");
                    }
                }
                sb.AppendLine($"    目前：{Executor.Trips.Describe(manager.CurrentObjective)}" +
                    (manager.CurrentOrders.Any() ? $"｜手動指令：{string.Join(", ", manager.CurrentOrders.Select(o => o.Identifier.Value))}" : ""));
                if (Escort.Of(manager) is AIObjectiveEscort escort) { sb.AppendLine($"    陪同出艙：{escort.Status}"); }
                var top = manager.Objectives.OrderByDescending(o => o.Priority).Take(8).Select(o => $"{Executor.Trips.Describe(o)}={o.Priority:0.#}");
                sb.AppendLine($"    排程：{string.Join(", ", top)}");
                // 2.21.0: the work board's word on this bot (its lease and reason, declines, what comes next).
                if (WorkBoard.Active) { sb.AppendLine($"    工作板：{BoardWhy(character)}"); }
            }
            if (count == 0) { sb.AppendLine("（目前沒有己方 bot）"); }
            if (Config.Warnings.Any()) { sb.AppendLine($"設定警告 {Config.Warnings.Count} 個，詳見 cwp_catalog"); }
            string conflicts = ConflictSummary();
            if (!string.IsNullOrEmpty(conflicts)) { sb.AppendLine(conflicts); }
            return sb.ToString().TrimEnd();
        }

        /// <summary>Journal.Why for cwp_status; a failure there costs only this line.</summary>
        private static string BoardWhy(Character bot)
        {
            try { return Journal.Why(bot); }
            catch (System.Exception e) { ModLog.Error("Reports.BoardWhy", e); return "（讀不到）"; }
        }
    }
}
