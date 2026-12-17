// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills the group; LiveCheck runs it as "玩家要求"). Smoke and edge
// checks on this round's real state, read-only, only failures print; no logic mirrored from the code under test.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "玩家要求" (2.22.1 母港自主, P2 player requests).</summary>
    internal static partial class DevTest
    {
        /// <summary>Loaded items whose three names are checked against the matcher.</summary>
        private const int MatchSamples = 3;

        /// <summary>
        /// The group "玩家要求": the chat grammar on fixed lines, the item match on this round's prefabs (zh-TW, English,
        /// identifier), the take gate on real items, the fabricator seen; each P2 switch one line. Read-only.
        /// </summary>
        private static void RequestSmoke()
        {
            GrammarCheck();
            MatchCheck();
            RequestsCheck();
            FabHelpCheck();
            PlayerFirstCheck();
            FabSeenCheck();
        }

        /// <summary>The grammar on SPEC §10's fixed lines: two commands, the "Name;" form, and ordinary chat left alone.</summary>
        private static void GrammarCheck()
        {
            bool a = ChatGrammar.TryParse("!拿 鋼 5", out var r1) && r1.Verb == RequestVerb.Bring && r1.Item == "鋼" && r1.Count == 5 && r1.Addressee.Length == 0;
            bool b = ChatGrammar.TryParse("！bring steel x3", out var r2) && r2.Verb == RequestVerb.Bring && r2.Item == "steel" && r2.Count == 3;
            bool c = ChatGrammar.TryParse("Brady; 拿 鋼", out var r3) && r3.Verb == RequestVerb.Bring && r3.Item == "鋼" && r3.Count == 1 && r3.Addressee == "Brady";
            bool d = !ChatGrammar.TryParse("hello", out var r4) && r4.IsNone;
            // 2.22.1 review: a full-width "；" in ordinary chat reads as the "Name;" form without "!", which Chat handles only
            // when the name is one of our bots (Bang false); a "!" command says Bang.
            bool e = (!ChatGrammar.TryParse("好；要先補氧氣", out var r5) || !r5.Bang) && r1.Bang && r2.Bang;
            Check("P2 聊天指令文法", a && b && c && d && e,
                $"!拿 鋼 5→{r1.Verb}/{r1.Item}/{r1.Count}；！bring steel x3→{r2.Verb}/{r2.Item}/{r2.Count}；Brady; 拿 鋼→{r3.Verb}/{r3.Item}/{r3.Addressee}；hello→{(d ? "不是指令" : r4.Verb.ToString())}；好；要先補氧氣→{(e ? "沒有「!」只認我們的 bot 名" : "當成指令了")}");
        }

        /// <summary>
        /// The matcher on this round's prefabs: three loaded items whose server-language name, English name and identifier are
        /// each unique among the candidates resolve to themselves, clearly.
        /// </summary>
        private static void MatchCheck()
        {
            var list = PlayerRequests.MatchList();
            if (list.Count == 0) { return; }
            var seen = new Dictionary<string, int>();
            foreach (var cand in list)
            {
                foreach (var n in cand.Names.Append(ItemMatch.Normalize(cand.Id)).Distinct()) { seen[n] = seen.TryGetValue(n, out int k) ? k + 1 : 1; }
            }
            var bad = new List<string>();
            int tried = 0;
            foreach (var cand in list)
            {
                if (tried >= MatchSamples || cand.Names.Count < 2 || !ItemPrefab.Prefabs.TryGet(cand.Id.ToIdentifier(), out var prefab)) { continue; }
                string zh = prefab.Name.Value, en = Compat.EnglishName(prefab);
                var words = new[] { zh, en, cand.Id };
                if (en.Length == 0 || words.Any(w => !seen.TryGetValue(ItemMatch.Normalize(w), out int k) || k != 1)) { continue; }
                tried++;
                foreach (var w in words)
                {
                    var m = ItemMatch.Best(w, list);
                    if (m.Id != cand.Id || !m.Clear) { bad.Add($"「{w}」→{(m.Id.Length > 0 ? m.Id : "無")}{(m.Clear ? "" : "（不明確）")}"); }
                }
            }
            if (tried == 0) { return; }
            Check("P2 物品名稱比對（中文、英文、識別碼）", bad.Count == 0, bad.Count == 0 ? $"{tried} 樣" : string.Join("；", bad.Take(4)));
        }

        /// <summary>requests: every request of the round had its first answer within 3 s, and the book is stepped while there are open ones.</summary>
        private static void RequestsCheck()
        {
            if (!Fixes.Requests.On) { return; }
            double now = Timing.TotalTime;
            var all = PlayerRequests.Requests().ToList();
            if (all.Count == 0) { return; }
            var late = all.Where(r => (double.IsNaN(r.RepliedAt) ? now : r.RepliedAt) - r.AskedAt > 3.0).Select(r => $"#{r.Serial} {r.Player} {r.Words}").ToList();
            bool stepped = !all.Any(r => !r.Closed) || now - PlayerRequests.SteppedAt < 3.0;
            Check("requests 玩家要求有回覆、有在處理", late.Count == 0 && stepped,
                $"{all.Count} 件（開著 {all.Count(r => !r.Closed)}）；晚回覆：{(late.Count > 0 ? string.Join("、", late.Take(3)) : "無")}；上次處理 {now - PlayerRequests.SteppedAt:0} 秒前");
        }

        /// <summary>fabhelp: on a server the client signal's receiver is registered; reports are counted with the server's re-check.</summary>
        private static void FabHelpCheck()
        {
            if (!Fixes.Requests.On || !Fixes.FabHelp.On || GameMain.NetworkMember == null || !GameMain.NetworkMember.IsServer) { return; }
            Check("fabhelp 加工台配方回報有在收", Compat.FabSelListening,
                $"收到 {PlayerRequests.FabSelReceived} 則，伺服器複查不通過 {PlayerRequests.FabSelRefused} 則（沒有 LuaCs 網路接收時只剩 !缺 <產品>）");
        }

        /// <summary>playerfirst: an item in a living player's inventory is refused as "with a player" (on), or always free (off).</summary>
        private static void PlayerFirstCheck()
        {
            foreach (var p in Character.CharacterList)
            {
                if (p == null || p.Removed || p.IsDead || !p.IsPlayer || !p.IsHuman || p.Inventory == null) { continue; }
                var item = p.Inventory.AllItems.FirstOrDefault(i => i != null && !i.Removed);
                if (item == null) { continue; }
                var verdict = TakeGate.Judge(item);
                var want = Fixes.PlayerFirst.On ? PlayerFirstVerdict.WithPlayer : PlayerFirstVerdict.Free;
                Check("playerfirst 玩家身上的東西不拿", verdict == want, $"{p.Name} 的 {item.Name}：{PlayerFirstRule.Words(verdict)}（應為 {PlayerFirstRule.Words(want)}）");
                return;
            }
        }

        /// <summary>fabseen: no human player with a fabricator or deconstructor selected (and not repairing it) is seen anywhere else, e.g. "at a turret".</summary>
        private static void FabSeenCheck()
        {
            if (!Fixes.FabSeen.On) { return; }
            var wrong = new List<string>();
            int looked = 0;
            foreach (var p in Character.CharacterList)
            {
                if (p == null || p.Removed || p.IsDead || !p.IsPlayer || !p.IsHuman || !p.OnOurTeam()) { continue; }
                var machine = new[] { p.SelectedItem, p.SelectedSecondaryItem }.FirstOrDefault(i =>
                    i != null && (i.GetComponent<Fabricator>() != null || i.GetComponent<Deconstructor>() != null));
                if (machine == null || machine.Repairables.Any(r => r.CurrentFixer == p)) { continue; }
                looked++;
                var doing = PlayerWatch.DoingNow(p);
                if (doing != PlayerDoing.Fabricator) { wrong.Add($"{p.Name} 在 {machine.Name} 卻被看成 {doing}"); }
            }
            if (looked == 0) { return; }
            Check("fabseen 玩家在加工台看得出來", wrong.Count == 0, wrong.Count == 0 ? $"{looked} 人" : string.Join("；", wrong));
        }
    }
}
