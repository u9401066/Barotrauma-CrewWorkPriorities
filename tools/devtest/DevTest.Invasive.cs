using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The parts of the self-check that change the round (a mode round trip, a fault in a lease, a real order, a setting written):
    /// cwp:selftest runs them, cwp_board check never does.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>A smoke check may change the round: only under cwp:selftest, never while a live check runs.</summary>
        private static bool Invasive => Config.Testing && !liveRun;

        /// <summary>
        /// A probe that throws (a temporary Errand lease on a real bot) parks the lease and counts a strike
        /// instead of crashing; then on → off → on leaves no lease and no orphan and the same kinds on. First: the urgent suit runs.
        /// </summary>
        static partial void BoardInvasive()
        {
            if (!Invasive) { return; }
            UrgentSuits();
            var bot = Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !Leases.All(c).Any() && !Roster.InReflex(c) &&
                (c.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && !Roster.Ordered(m));
            // One more strike must not strike the kind out: that would release every real errand claim of the round.
            if (bot != null && WorkBoard.IsOn(WorkKind.Errand) && WorkBoard.StrikesOf(WorkKind.Errand) + 1 < WorkBoard.Settings.Strikes)
            {
                int before = WorkBoard.StrikesOf(WorkKind.Errand);
                var verdict = Leases.FaultingProbe(bot, out var lease, out string why);
                // The bot's mind may turn an errand down (someone else could do it): not the board's fault, nothing to test.
                if (lease == null && why != null && why.StartsWith($"{bot.Name} 不肯", StringComparison.Ordinal)) { Log($"工作板（侵入）：{why}，略過出錯注入"); }
                else if (lease == null) { Check("工作板（侵入）：測試租約拿得到", false, $"{verdict}：{why}"); }
                else
                {
                    lease.LastBeat = GameClock.Now - 120.0;
                    bool crashed = false;
                    try { Leases.Sweep(GameClock.Now); }
                    catch (Exception e) { crashed = true; Log($"工作板（侵入）：掃描丟出例外 {e.Message}", Color.Red); }
                    Check("工作板（侵入）：出錯的在場判斷只算缺席並記一次錯，不會讓掃描當掉", !crashed && lease.State == LeaseState.Parked && WorkBoard.StrikesOf(WorkKind.Errand) > before,
                        $"狀態 {lease.State}、錯誤次數 {before} → {WorkBoard.StrikesOf(WorkKind.Errand)}");
                    Leases.Release(lease, LeaseEnd.Reset, "測試結束");
                }
                WorkBoard.Forgive(WorkKind.Errand);
            }
            var onBefore = WorkBoard.AllKinds.Where(WorkBoard.IsOn).ToList();
            var mode = WorkBoard.Mode;
            WorkBoard.SetMode(BoardMode.Off);
            Check("工作板（侵入）：關掉後沒有租約、沒有待辦", Leases.Count == 0 && WorkFeed.Count == 0, $"租約 {Leases.Count}、待辦 {WorkFeed.Count}");
            WorkBoard.SetMode(mode);
            var onAfter = WorkBoard.AllKinds.Where(WorkBoard.IsOn).ToList();
            Check("工作板（侵入）：開回來後負責的種類一樣", onBefore.SequenceEqual(onAfter),
                $"之前 {string.Join("、", onBefore.Select(WorkKinds.Label))}｜之後 {string.Join("、", onAfter.Select(WorkKinds.Label))}");
            After(5, "工作板孤兒", () => BoardOrphanChecks(GameClock.Now));
        }

        /// <summary>
        /// An urgent bot's bound dive trip is at 90 or more. Urgency is read this instant, the priority at the last sort: a run that
        /// turned urgent within the last second is still below 90, so the ones below are looked at again two seconds later.
        /// </summary>
        private static void UrgentSuits()
        {
            bool Low(Character bot, AIObjective o) => SuitRun.Urgent(bot) && Executor.LeasesOf(o).Count > 0 && o.Priority < AIObjectiveManager.EmergencyObjectivePriority;
            var suspects = Leases.All().Where(l => l.Kind == WorkKind.SuitUp && l.Objective != null && Executor.DeciderOf(l.Objective) == l && Low(l.Bot, l.Objective))
                .Select(l => (l.Bot, l.Objective)).ToList();
            if (suspects.Count == 0) { return; }
            After(2, "工作板潛水急迫", () =>
            {
                var low = suspects.Where(s => Low(s.Bot, s.Objective)).Select(s => $"{s.Bot.Name}：{Journal.Describe(s.Objective)} {s.Objective.Priority:0.##}").ToList();
                Check("工作板（侵入）：急需潛水衣的 bot，綁定的潛水行程 ≥ 90", low.Count == 0, string.Join("；", low));
            });
        }

        /// <summary>The minds at strength 1 and 0, and an order's answer.</summary>
        static partial void MindsInvasive(List<Character> bots)
        {
            if (!Invasive) { return; }
            MindsStrengths(bots);
            MindsOrders(bots);
        }

        /// <summary>
        /// The verdicts of every bot on every live task at strength 1 and 0 (round-only override, restored), and at 0
        /// the gunnery planner's draft costs bit-equal with and without the minds.
        /// </summary>
        private static void MindsStrengths(List<Character> bots)
        {
            float saved = Minds.RoundStrength;
            var offers = WorkFeed.Live().Select(e => e.Offer).ToList();
            try
            {
                Minds.DryRun = true;
                foreach (float s in new[] { 1f, 0f })
                {
                    Minds.Command($"minds {s}");
                    var bad = new List<string>();
                    foreach (var offer in offers)
                    {
                        foreach (var bot in bots)
                        {
                            var need = Executor.Spec(offer.Key.Kind).NeedOf?.Invoke(offer) ?? FreeNeed.For(offer);
                            int alternatives = Roster.Alternatives(need, bot, offer.Key);
                            var v = Minds.Consider(bot, offer, alternatives);
                            float term = Minds.Term(bot, offer, 30f);
                            if (float.IsNaN(term) || float.IsInfinity(term)) { bad.Add($"{bot.Name}／{offer.Label}：個人項 {term}"); }
                            if (!v.Declines) { continue; }
                            if (s <= 0f) { bad.Add($"{bot.Name} 在強度 0 拒絕 {offer.Label}"); }
                            if (offer.NoDecline) { bad.Add($"{bot.Name} 拒絕不能拒絕的 {offer.Label}"); }
                            if (alternatives <= 0) { bad.Add($"{bot.Name} 拒絕 {offer.Label} 但沒有別人"); }
                            if (!MindRules.IsPersonal(v.Reason)) { bad.Add($"{bot.Name}：理由 {v.Reason} 不在清單上"); }
                        }
                    }
                    Check($"心智（強度 {s:0}）：{bots.Count} 個 bot × {offers.Count} 件事的判斷守規則", bad.Count == 0, string.Join("；", bad.Take(5)));
                }
                // Strength 0: the gunnery planner's draft cost is the same with and without the minds, bit for bit.
                var plan = Gunnery.LastPlan;
                if (plan.Bots != null && plan.Guns != null && plan.Bots.Count > 0)
                {
                    var guns = plan.Guns.ToList();
                    var with = Gunnery.HandsFor(plan.Bots, guns, GameClock.Now);
                    Minds.Bypass = true;
                    var without = Gunnery.HandsFor(plan.Bots, guns, GameClock.Now);
                    Minds.Bypass = false;
                    var differ = with.Zip(without, (a, b) => (a, b)).Select((p, i) => (p, i))
                        .Where(x => BitConverter.SingleToInt32Bits(x.p.a.Draft) != BitConverter.SingleToInt32Bits(x.p.b.Draft))
                        .Select(x => $"{plan.Bots[x.i].Name}：{x.p.a.Draft} ≠ {x.p.b.Draft}").ToList();
                    Check($"心智（強度 0）：砲位規劃的調派代價和沒有心智時一模一樣（{plan.Bots.Count} 個 bot）", differ.Count == 0, string.Join("；", differ.Take(4)));
                }
            }
            finally
            {
                Minds.DryRun = false;
                Minds.Bypass = false;
                Minds.Command(float.IsNaN(saved) ? "minds clear" : $"minds {saved.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        /// <summary>
        /// A harmless "wait" order through the patched SetOrder on a real bot without orders gives exactly one
        /// acknowledgement (in character; with level quiet and mute="mind"; with orders="vanilla"; with speech off: vanilla's)
        /// and the objective vanilla creates; the order is dismissed after each try.
        /// </summary>
        private static void MindsOrders(List<Character> bots)
        {
            var bot = bots.FirstOrDefault(b => Speech.CanSpeak(b) && b.AIController is HumanAIController ai && !ai.ObjectiveManager.HasOrders());
            if (bot == null || !OrderPrefab.Prefabs.TryGet("wait".ToIdentifier(), out OrderPrefab wait))
            {
                Log("心智：沒有能說話又沒命令的 bot（或沒有 wait 命令），略過命令回話測試", Color.Orange);
                return;
            }
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            var order = new Order(wait, null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
            var level = Speech.Level;
            var muted = Speech.Muted;
            bool enabled = Speech.Enabled;
            string orders = Minds.Settings.Orders;
            void Try(string how)
            {
                int before = bot.aiChatMessageQueue.Count;
                var made = manager.SetOrder(order, speak: true);
                int lines = bot.aiChatMessageQueue.Count - before;
                var expected = manager.CreateObjective(order)?.GetType();
                manager.SetOrder(order.GetDismissal(), speak: false);
                Check($"心智：{bot.Name} 收到等待命令（{how}）回一句話、目標和原版一樣", lines == 1 && made?.GetType() == expected,
                    $"說了 {lines} 句，目標 {made?.GetType().Name ?? "無"}／原版 {expected?.Name ?? "無"}");
            }
            try
            {
                Try("性格台詞");
                Speech.Level = SpeechLevel.Quiet;
                Speech.Muted = new HashSet<Topic>(muted) { Topic.Mind };
                Try("安靜、靜音 mind");
                Speech.Level = level;
                Speech.Muted = muted;
                Minds.Settings.Orders = "vanilla";
                Try("orders=vanilla");
                Minds.Settings.Orders = orders;
                Speech.Enabled = false;
                Try("CWP 對話關閉：原版的回答");
            }
            finally
            {
                Speech.Level = level;
                Speech.Muted = muted;
                Speech.Enabled = enabled;
                Minds.Settings.Orders = orders;
            }
        }

        /// <summary>A no-op cwp_config set (a setting at its shipped value set to it) raises the revision and leaves the file.</summary>
        static partial void SettingsInvasive(SettingsSnapshot snapshot)
        {
            if (!Invasive) { return; }
            var plain = snapshot.Rows.FirstOrDefault(r => r.Type == SettingType.Float && !r.FromUser && r.Value == r.Shipped && r.Section.Length > 0);
            if (plain == null) { return; }
            byte[] before = File.Exists(UserSettings.FilePath) ? File.ReadAllBytes(UserSettings.FilePath) : null;
            int revision = SettingsService.Revision;
            string said = ConfigConsole.Command($"set {plain.Section}.{plain.Attr} {plain.Shipped}");
            byte[] after = File.Exists(UserSettings.FilePath) ? File.ReadAllBytes(UserSettings.FilePath) : null;
            bool same = before == null ? after == null : after != null && before.SequenceEqual(after);
            Check("設定選單 不改值的套用：版本 +1、檔案不變", SettingsService.Revision == revision + 1 && same,
                $"{plain.Key}={plain.Shipped}：版本 {revision}→{SettingsService.Revision}、檔案{(same ? "沒變" : "變了")}｜{said}");
        }
    }
}
