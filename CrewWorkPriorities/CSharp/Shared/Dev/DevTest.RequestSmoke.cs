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
            RequestDeadlineCheck();
            RequestsCheck();
            FabHelpCheck();
            PlayerFirstCheck();
            PlayerKitCheck();
            FabSeenCheck();
        }

        /// <summary>
        /// The grammar on SPEC §10's fixed lines: two commands, the "Name;" form, and ordinary chat left alone. 2.22.7 S7-13
        /// (&lt;HomeFixes widthfold&gt;): the full-width lines 「！bring steel x3」, 「！拿 鋼 ５」 and 「Brady；拿 鋼」 too (with
        /// widthfold off they are skipped: the dedicated server doesn't read them, as in 2.22.6); every failing case is named
        /// with what it read (12-18 printed "當成指令了" for a case that only failed because the full-width "！" wasn't read).
        /// </summary>
        private static void GrammarCheck()
        {
            bool fold = Fixes.WidthFold.On;
            var bad = new List<string>();
            int tried = 0;
            void Want(string line, RequestVerb verb, string item, int count, string to, bool? bang)
            {
                tried++;
                bool parsed = ChatGrammar.TryParse(line, out var r, fold);
                if (parsed && r.Verb == verb && r.Item == item && r.Count == count && r.Addressee == to && (bang == null || r.Bang == bang)) { return; }
                bad.Add($"「{line}」→{(parsed ? $"{r.Verb}/{r.Item}/{r.Count}/{(r.Addressee.Length > 0 ? r.Addressee : "無指名")}/{(r.Bang ? "有!" : "沒有!")}" : "不是指令")}" +
                    $"（應為 {verb}/{item}/{count}/{(to.Length > 0 ? to : "無指名")}{(bang == null ? "" : bang.Value ? "/有!" : "/沒有!")}）");
            }
            Want("!拿 鋼 5", RequestVerb.Bring, "鋼", 5, "", true);
            Want("Brady; 拿 鋼", RequestVerb.Bring, "鋼", 1, "Brady", null);
            if (fold)
            {
                Want("！bring steel x3", RequestVerb.Bring, "steel", 3, "", true);
                Want("！拿 鋼 ５", RequestVerb.Bring, "鋼", 5, "", true);
                Want("Brady；拿 鋼", RequestVerb.Bring, "鋼", 1, "Brady", null);
            }
            // 2.23.0: a yes is only the bare word ("!don't buy" once bought); each line's reading, and none of them an item request.
            void Answers(string line, DecisionKind kind, DecisionAbout about)
            {
                tried++;
                var d = DecisionGrammar.Read(line);
                if (d.Kind != kind || (kind != DecisionKind.None && d.About != about)) { bad.Add($"「{line}」→{d.Kind}/{d.About}（應為 {kind}/{about}）"); }
                if (ChatGrammar.TryParse(line, out var asked, fold)) { bad.Add($"「{line}」→當成要東西了（{asked.Verb}）"); }
            }
            foreach (var line in new[] { "!buy", "!BUY ", "!買", "！買", "! 买" }) { Answers(line, DecisionKind.Yes, DecisionAbout.Purchase); }
            foreach (var line in new[] { "!don't buy", "!do not buy", "!不買", "!不要 買", "!先不要 買", "Brady; don't buy" }) { Answers(line, DecisionKind.No, DecisionAbout.Purchase); }
            foreach (var line in new[] { "!買 鋼 5", "!Brady buy", "!buy @Brady", "!\"buy\"", "!buy?", "!買 !不買", "!不要不買", "Brady; buy", "Brady; !buy" }) { Answers(line, DecisionKind.Unclear, DecisionAbout.Purchase); }
            foreach (var line in new[] { "buy", "I will buy it", "\"!buy\"", "yes" }) { Answers(line, DecisionKind.None, DecisionAbout.None); }
            foreach (var line in new[] { "!operate", "!開刀" }) { Answers(line, DecisionKind.Yes, DecisionAbout.Surgery); }
            foreach (var line in new[] { "!don't operate", "!no operate", "!別 開刀", "!不要 開刀", "!不開刀", "!refuse" }) { Answers(line, DecisionKind.No, DecisionAbout.Surgery); }
            Answers("!skip", DecisionKind.No, DecisionAbout.Purchase | DecisionAbout.Surgery);
            Answers("!don't wire", DecisionKind.Unclear, DecisionAbout.Wiring);
            tried++;
            if (ChatGrammar.TryParse("hello", out var hello, fold) || !hello.IsNone) { bad.Add($"「hello」→當成指令了（{hello.Verb}）"); }
            // 2.22.1 review: a full-width "；" in ordinary chat reads as the "Name;" form without "!", which Chat handles only
            // when the name is one of our bots (Bang false).
            tried++;
            if (ChatGrammar.TryParse("好；要先補氧氣", out var chat, fold) && chat.Bang) { bad.Add($"「好；要先補氧氣」→當成「!」指令了（{chat.Verb}）"); }
            Check("P2 聊天指令文法", bad.Count == 0,
                bad.Count == 0 ? $"{tried} 例{(fold ? "（含全形 3 例）" : "（widthfold 關：全形 3 例略過）")}" : string.Join("；", bad));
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

        /// <summary>A recipe changed after one second. A late cancellation, a late answer and an unexplained closure remain late.</summary>
        private static void RequestDeadlineCheck()
        {
            double Delay(double reply, double withdrawn, bool closed = true) =>
                new RequestView(1, "player", "FPGA", 10, reply, closed, false, false, 0, 0, withdrawn).ReplyDelay(1210);
            const double none = double.NaN;
            Check("玩家撤回後停止等回覆，保留撤回前的逾時", Delay(none, 11) == 1 && Delay(none, 14) == 4 &&
                Delay(12, 14) == 2 && Delay(14, none) == 4 && Delay(none, none) == 1200 && Delay(none, none, false) == 1200);
        }

        /// <summary>requests: each request was answered or withdrawn within 3 s, and open requests are stepped.</summary>
        private static void RequestsCheck()
        {
            if (!Fixes.Requests.On) { return; }
            double now = GameClock.Now;
            var all = PlayerRequests.Requests().ToList();
            if (all.Count == 0) { return; }
            var late = all.Where(r => r.ReplyDelay(now) > 3.0).Select(r => $"#{r.Serial} {r.Player} {r.Words}").ToList();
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
                var want = PlayerFirstVerdict.WithPlayer;
                Check("playerfirst 玩家身上的東西不拿", verdict == want, $"{p.Name} 的 {item.Name}：{PlayerFirstRule.Words(verdict)}（應為 {PlayerFirstRule.Words(want)}）");
                return;
            }
        }

        /// <summary>Observe real bags and their untouched contents, with fixed storage and a trip at sea as controls.</summary>
        private static void PlayerKitCheck()
        {
            var cabinets = ItemScan.Of(ScanBucket.FixedContainer).Where(c => !c.Removed && c.OwnInventory != null).Take(12).ToList();
            if (cabinets.Count > 0) { Check("玩家放下工具包不會凍結整座固定櫃", !cabinets.Any(TakeGate.PortableKit)); }
            double hold = Fixes.PlayerHold.Value;
            int seen = 0;
            foreach (var bag in ItemScan.Tagged("mobilecontainer".ToIdentifier()))
            {
                if (bag.Removed || bag.ParentInventory != null || bag.OwnInventory == null || bag.GetComponent<Pickable>() == null ||
                    bag.GetComponent<Holdable>()?.Attached == true || !Ownership.PlayerTouched(bag)) { continue; }
                var tool = bag.OwnInventory.AllItems.FirstOrDefault(i => !i.Removed && !Ownership.PlayerTouchedWithin(i, hold) && !TakeGate.PlayerMade(i));
                if (tool == null) { continue; }
                var verdict = TakeGate.Judge(tool);
                if (verdict is not (PlayerFirstVerdict.Recent or PlayerFirstVerdict.Free or PlayerFirstVerdict.Hauled)) { continue; }
                if (!TakeGate.AtHome || !Ownership.PlayerTouchedWithin(bag, hold))
                {
                    Check("離港或時間到，包內工具不再受整包保護", verdict != PlayerFirstVerdict.Recent, tool.Name);
                }
                else
                {
                    Check("玩家剛放下整包，包內未單獨碰過的工具也受保護", verdict == PlayerFirstVerdict.Recent, tool.Name);
                    var owner = Ownership.PlayerToucher(bag);
                    if (owner != null)
                    {
                        Check("本人可要求取用整包中的工具", TakeGate.Judge(tool, owner) == PlayerFirstVerdict.Free, tool.Name);
                        var other = Character.CharacterList.FirstOrDefault(c => c != owner && Players.Present(c));
                        if (other != null) { Check("其他玩家的要求不能解除整包保護", TakeGate.Judge(tool, other) == PlayerFirstVerdict.Recent, tool.Name); }
                    }
                }
                if (++seen >= 12) { break; }
            }
        }

        /// <summary>fabseen: no human player with a fabricator or deconstructor selected (and not repairing it) is seen anywhere else, e.g. "at a turret".</summary>
        private static void FabSeenCheck()
        {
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
