// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.MindsSmoke.cs
// 2.21.0 minds (WP7). Called from DevTest.Checks.cs (cwp:selftest) and DevTest.LiveCheck (cwp_board check, read-only).
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of 2.21's minds on this round's crew and content: every trait known or neutral, strength 0 identical to neutral, floors hold, lines exist in every language, the trait never written.</summary>
    internal static partial class DevTest
    {
        /// <summary>Runs the minds checks on the live crew (the parts that change the round only under the dev harness).</summary>
        private static void MindsSmoke()
        {
            var bots = Character.CharacterList.Where(Config.IsManagedBot).ToList();
            if (!liveRun) { Log($"心智煙霧測試：受管理的 bot {bots.Count} 個、強度 {Minds.Strength:0.##}、說話語言 {Lines.Language}"); }
            MindsTraits(bots);
            MindsDeclines();
            MindsLines(bots);
            MindsSmallCrew();
            MindsPatch();
            if (!Invasive) { return; }
            MindsStrengths(bots);
            MindsOrders(bots);
        }

        /// <summary>The trait table against the loaded traits, every bot's trait, the vectors' bounds, vanilla's trait never written.</summary>
        private static void MindsTraits(List<Character> bots)
        {
            var loaded = NPCPersonalityTrait.Traits.Select(t => t.Identifier.Value).ToList();
            var missing = TraitTable.Defaults.Keys.Where(k => !loaded.Any(l => l.Equals(k, StringComparison.OrdinalIgnoreCase))).ToList();
            Check("心智：特質表的每個特質都是遊戲載入的特質", missing.Count == 0, $"遊戲裡沒有：{string.Join("、", missing)}");
            var foreign = loaded.Where(l => !TraitTable.Defaults.ContainsKey(l) && !Minds.Settings.Traits.ContainsKey(l)).ToList();
            if (foreign.Count > 0 && !liveRun) { Log($"心智：模組的特質用中性值（可在 <Minds> 設定）：{string.Join("、", foreign)}", Color.Orange); }
            var outOfRange = new List<string>();
            foreach (var pair in TraitTable.Defaults.Concat(Minds.Settings.Traits)) { VectorBounds(pair.Key, pair.Value, outOfRange); }
            var unresolved = new List<string>();
            var written = new List<string>();
            foreach (var bot in bots)
            {
                var (trait, known, why, vector, vanilla) = Minds.Inspect(bot);
                VectorBounds($"{bot.Name}（{trait}）", vector, outOfRange);
                string own = bot.Info?.PersonalityTrait?.Identifier.Value;
                // A vanilla trait of the table must resolve to its row (a casing or spelling slip would leave it neutral).
                if (!known && TraitTable.Defaults.ContainsKey(trait ?? "")) { unresolved.Add($"{bot.Name}：{trait} 在表上卻沒認出（{why}）"); }
                if (!known && string.IsNullOrEmpty(why)) { unresolved.Add($"{bot.Name}：{trait} 中性但沒有原因"); }
                if (!TraitSource.Overridden(bot) && !Minds.Settings.Characters.ContainsKey(bot.Name ?? "") && own != null && !own.Equals(trait, StringComparison.OrdinalIgnoreCase))
                {
                    unresolved.Add($"{bot.Name}：原版特質 {own}，心智用 {trait}");
                }
                if (!ReferenceEquals(vanilla, bot.Info?.PersonalityTrait)) { written.Add($"{bot.Name}：{vanilla?.Identifier.Value ?? "無"} → {own ?? "無"}"); }
            }
            Check($"心智：每個 bot 的特質都認得或有中性的理由（{bots.Count} 個）", unresolved.Count == 0, string.Join("；", unresolved.Take(5)));
            Check("心智：每個特質向量都在 0.5-2.0（whim 0-0.2）", outOfRange.Count == 0, string.Join("；", outOfRange.Take(5)));
            Check("心智：原版的性格特質（Info.PersonalityTrait）沒被改過", written.Count == 0, string.Join("；", written.Take(5)));
        }

        /// <summary>One vector's multipliers within 0.5..2.0 and its whim within 0..0.2 (a default-constructed vector is all zeros).</summary>
        private static void VectorBounds(string who, TraitVector v, List<string> into)
        {
            float[] m = { v.Risk, v.Calm, v.Duty, v.Diligence, v.Social, v.Initiative, v.Stubborn, v.Vigilance, v.Stamina };
            if (m.Any(x => !(x >= 0.5f && x <= 2f)) || !(v.Whim >= 0f && v.Whim <= 0.2f)) { into.Add($"{who}：{string.Join("/", m.Select(x => x.ToString("0.##")))} whim {v.Whim:0.##}"); }
        }

        /// <summary>The declines of this round as they were decided: floors, reasons, never a player, journalled, no task left to everyone.</summary>
        private static void MindsDeclines()
        {
            var bad = new List<string>();
            int count = 0;
            foreach (var d in Minds.Declines)
            {
                count++;
                string who = $"{d.Bot?.Name ?? "?"} 拒絕 {d.Label}（{MindRules.Words(d.Reason)}）";
                if (d.NoDecline) { bad.Add($"{who}：這件事不能拒絕（人命、有時限的船況或玩家）"); }
                if (d.Alternatives <= 0) { bad.Add($"{who}：沒有別人能做"); }
                if (!MindRules.IsPersonal(d.Reason)) { bad.Add($"{who}：理由不在清單上（{d.Reason}）"); }
                if (d.Distrusted != null && !d.Distrusted.IsBot) { bad.Add($"{who}：不信任的是玩家 {d.Distrusted.Name}"); }
                if (!Minds.Journalled(d.Bot, d.Key)) { bad.Add($"{who}：沒寫進紀錄"); }
            }
            Check($"心智：本回合的拒絕都守規則（{count} 次）", bad.Count == 0, string.Join("；", bad.Take(5)));
            var worst = Minds.WorstAllDeclined;
            Check("心智：沒有一件事被全船的 bot 拒絕超過 10 秒", worst.Seconds <= 10.0, $"{worst.Label} {worst.Seconds:0} 秒");
        }

        /// <summary>Every catalog line in every group and language, filled with this crew's names and rooms: nothing left in brackets, chat length.</summary>
        private static void MindsLines(List<Character> bots)
        {
            var speakers = bots.Take(3).ToList();
            var other = bots.Count > 1 ? bots[1] : null;
            foreach (string language in Lines.Shipped)
            {
                var missing = new List<string>();
                var broken = new List<string>();
                if (!Lines.HasIn("mind.word.someone", language)) { missing.Add("mind.word.someone"); }
                foreach (string id in Minds.LineIds)
                {
                    foreach (string group in TraitTable.Groups)
                    {
                        for (int n = 1; n <= 2; n++)
                        {
                            string key = $"{id}.{group}.{n}";
                            if (!Lines.HasIn(key, language)) { missing.Add(key); continue; }
                            // Only the values the line's caller fills: an order acknowledgement (Minds.AckLine) has no [who].
                            bool ack = id.StartsWith("mind.ack.", StringComparison.Ordinal);
                            foreach (var bot in speakers.DefaultIfEmpty())
                            {
                                var vars = ack
                                    ? new[] { ("name", bot?.Name ?? "Brady"), ("room", Awareness.RoomName(bot?.CurrentHull)) }
                                    : new[] { ("name", bot?.Name ?? "Brady"), ("who", other?.Name ?? "Lindy"), ("room", Awareness.RoomName(bot?.CurrentHull)) };
                                string text = Lines.GetIn(language, key, "", vars);
                                // 2.21.1 (2e, <MindFixes cjkspace>): no space left between two CJK characters around a filled-in name or room.
                                if (text.Length == 0 || text.Contains('[') || text.Contains(']') || text.Length > MindRules.MaxLine || (Fixes.CjkSpace.On && CjkSpaced(text)))
                                {
                                    broken.Add($"{key}：「{text}」");
                                    break;
                                }
                            }
                        }
                    }
                }
                Check($"心智台詞（{language}）：{Minds.LineIds.Length} 種 × {TraitTable.Groups.Length} 組 × 2 句都有", missing.Count == 0,
                    $"缺 {missing.Count} 句：{string.Join("、", missing.Take(6))}");
                Check($"心智台詞（{language}）：用這一船的名字和房間填好，沒有剩下 [ ]、不超過 {MindRules.MaxLine} 字", broken.Count == 0, string.Join("；", broken.Take(4)));
            }
            if (!liveRun && !Lines.Shipped.Contains(Lines.Language)) { Log($"心智：說話語言 {Lines.Language} 沒有 CWP 的台詞，新台詞用英文，命令回話用原版的", Color.Orange); }
        }

        /// <summary>A space between two CJK characters (what Lines.Fill takes out around a filled-in CJK name with cjkspace on).</summary>
        private static bool CjkSpaced(string text)
        {
            for (int i = 1; i + 1 < text.Length; i++)
            {
                if (text[i] == ' ' && Lines.IsCjk(text[i - 1]) && Lines.IsCjk(text[i + 1])) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.21.1 (3a, edge): the promise of priorities.xml that a three-bot crew almost never refuses. At the configured
        /// strength on three bots, a neutral mind at the worst stress, with a known hostile at the site of a live task that
        /// may be declined, gives no "danger" reason (with &lt;MindFixes statescale&gt; on; off it is only reported).
        /// </summary>
        private static void MindsSmallCrew()
        {
            var offer = WorkFeed.Live().Select(e => e.Offer).FirstOrDefault(o => !o.NoDecline && o.PinnedTo == 0 && o.Class != WorkClass.Chore);
            if (offer.Key.Kind == WorkKind.None)
            {
                if (!liveRun) { Log("  心智（三人船）：現在沒有能拒絕的工作，略過"); }
                return;
            }
            float s = MindRules.Effective(Minds.Settings.Strength, 3);
            var state = new MindState { Stress = 100f };
            var ctx = new MindContext(true, false, false, 0f, 0f, true, 0, offer.Key.GetHashCode(), false, Timing.TotalTime, Fixes.StateScale.On);
            var v = MindRules.ConsiderWith(offer, TraitVector.Neutral, state, s, 1, Timing.TotalTime, ctx);
            bool danger = v.Declines && v.Reason == DeclineReason.Danger;
            if (!Fixes.StateScale.On)
            {
                if (!liveRun) { Log($"  心智（三人船，statescale 關）：中性的 bot 壓力 100 {(danger ? "會" : "不會")}因為危險拒絕「{offer.Label}」（強度 {s:0.##}）"); }
                return;
            }
            Check($"心智（三人船，強度 {s:0.##}）：中性的 bot 壓力 100 也不會因為危險拒絕「{offer.Label}」", !danger, $"{v.Act}／{v.Reason}");
        }

        /// <summary>
        /// The order acknowledgement's patch is on AIObjectiveManager.SetOrder (a game update could have dropped it). Since
        /// 2.22.2 M4 the one SetOrder patch is Escort's merged "OrderHook" (Escort.SetOrderPrefix/Postfix), which calls Minds'
        /// answer; 2.22.6.1 (R1, selfcheck-2) looks for that patch, not for one declared on Minds (always a false failure).
        /// </summary>
        private static void MindsPatch()
        {
            var method = AccessTools.Method(typeof(AIObjectiveManager), nameof(AIObjectiveManager.SetOrder), new[] { typeof(Order), typeof(bool) });
            var info = method == null ? null : Harmony.GetPatchInfo(method);
            bool prefix = info?.Prefixes.Any(p => p.PatchMethod.DeclaringType == typeof(Escort) && p.PatchMethod.Name == nameof(Escort.SetOrderPrefix)) == true;
            bool postfix = info?.Postfixes.Any(p => p.PatchMethod.DeclaringType == typeof(Escort) && p.PatchMethod.Name == nameof(Escort.SetOrderPostfix)) == true;
            Check("心智：命令回話的補丁（Escort 合併的 SetOrder 補丁）在 AIObjectiveManager.SetOrder 上", prefix && postfix, method == null ? "找不到 SetOrder" : $"前置 {prefix}、後置 {postfix}");
        }

        /// <summary>
        /// Invasive: the verdicts of every bot on every live task at strength 1 and 0 (round-only override, restored), and at 0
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
                    var with = Gunnery.HandsFor(plan.Bots, guns, Timing.TotalTime);
                    Minds.Bypass = true;
                    var without = Gunnery.HandsFor(plan.Bots, guns, Timing.TotalTime);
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
        /// Invasive: a harmless "wait" order through the patched SetOrder on a real bot without orders gives exactly one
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
    }
}
