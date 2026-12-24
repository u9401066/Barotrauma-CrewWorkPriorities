// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.MindsSmoke.cs
// 2.21.0 minds (WP7). Called by DevTest.LiveCheck (cwp_board check, read-only) and cwp:selftest.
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
        /// <summary>Runs the minds checks on the live crew.</summary>
        private static void MindsSmoke()
        {
            var bots = Character.CharacterList.Where(Config.IsManagedBot).ToList();
            if (!liveRun) { Log($"心智煙霧測試：受管理的 bot {bots.Count} 個、強度 {Minds.Strength:0.##}、說話語言 {Lines.Language}"); }
            MindsTraits(bots);
            MindsDeclines();
            MindsLines(bots);
            MindsSmallCrew();
            MindsPatch();
            MindsInvasive(bots);
        }

        /// <summary>The part that changes the round (tools/devtest): not in the mod, the call goes with it.</summary>
        static partial void MindsInvasive(List<Character> bots);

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
                                if (text.Length == 0 || text.Contains('[') || text.Contains(']') || text.Length > MindRules.MaxLine || CjkSpaced(text))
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
            var ctx = new MindContext(true, false, false, 0f, 0f, true, 0, offer.Key.GetHashCode(), false, GameClock.Now);
            var v = MindRules.ConsiderWith(offer, TraitVector.Neutral, state, s, 1, GameClock.Now, ctx);
            bool danger = v.Declines && v.Reason == DeclineReason.Danger;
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
    }
}
