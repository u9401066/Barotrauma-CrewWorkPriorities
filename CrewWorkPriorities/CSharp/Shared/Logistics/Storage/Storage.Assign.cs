// 2.25.0 W2 (<StockFixes assign>). A player says what a cabinet is for. The choice is marked on the cabinet (cwphome:<kind>,
// cwphomeset and cwphomeonly, saved with the sub); the chat command and the settings window write it here. The console's
// cwp_storage home, now as before, only names a kind's main cabinet (no cwphomeonly): what else lies there stays. What it means for where things go is in Storage.Home.cs (tier 0 for its kinds, last of all for the others).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The cabinets the players set: which kinds each is for, setting one and forgetting it.</summary>
    internal static partial class Storage
    {
        /// <summary>A cabinet's part in the players' choices, for one kind of stock.</summary>
        private enum Assigned
        {
            /// <summary>No player set it.</summary>
            No,
            /// <summary>Set for this kind.</summary>
            ForThis,
            /// <summary>Set for other kinds: this one belongs elsewhere.</summary>
            ForOthers,
        }

        /// <summary>The mark of a cabinet set by the command: for its kinds, other things come out (saves of 2.23.0 have only cwphomeset).</summary>
        private static readonly Identifier OnlyTag = "cwphomeonly".ToIdentifier();

        /// <summary>On a cabinet nobody touches that got vanilla's "don't take" tag from us: it goes with the choice.</summary>
        private static readonly Identifier KeepAddedTag = "cwpkeepadded".ToIdentifier();

        /// <summary>2.27.0: nobody of the crew takes from this cabinet or puts into it (itself, or the one it stands in).</summary>
        private static bool Kept(Item cabinet) => cabinet.HasTag(TakeGate.KeepTag) || TakeGate.IsKept(cabinet);

        /// <summary>What a cabinet is to a kind, by the players' choices (with the switch off: none was made).</summary>
        private static Assigned AssignedFor(Box box, StoreKind kind)
        {
            if (!Fixes.CabinetAssign.On || box?.Item == null || !box.Item.HasTag(OnlyTag)) { return Assigned.No; }
            if (box.Item.HasTag(HomeTag(kind))) { return Assigned.ForThis; }
            // A mark without a kind (its main moved elsewhere in an older version) is no choice.
            return MainKinds(box) > 0 ? Assigned.ForOthers : Assigned.No;
        }

        /// <summary>A player set this cabinet for some kinds of stock (other features leave it to them).</summary>
        internal static bool IsAssigned(Item cabinet)
        {
            if (!Fixes.CabinetAssign.On || cabinet == null || !cabinet.HasTag(OnlyTag)) { return false; }
            for (int k = 0; k < KindIds.Length; k++)
            {
                if (cabinet.HasTag(HomeTag((StoreKind)k))) { return true; }
            }
            return false;
        }

        /// <summary>The kinds the cabinet carries a mark for.</summary>
        private static List<StoreKind> MarkedKinds(Box box)
        {
            var kinds = new List<StoreKind>();
            for (int k = 0; k < KindIds.Length; k++)
            {
                if (box.Item.HasTag(HomeTag((StoreKind)k))) { kinds.Add((StoreKind)k); }
            }
            return kinds;
        }

        /// <summary>
        /// The cabinet is for exactly these kinds from now on: their marks put on it (and taken off the cabinets the crew chose for
        /// them; another cabinet a player set for the same kind stays one too), its other marks taken off, and what lies in it
        /// wrongly may be carried out, also what a player once put there. Returns how many things that is; <paramref name="stays"/>:
        /// what isn't for it either, but the crew never moves (<see cref="Stays"/>).
        /// </summary>
        private static int Assign(Box box, List<StoreKind> kinds, string who, out string stays)
        {
            double now = GameClock.Now;
            Unkeep(box.Item);
            for (int k = 0; k < KindIds.Length; k++)
            {
                var kind = (StoreKind)k;
                var tag = HomeTag(kind);
                if (!kinds.Contains(kind))
                {
                    if (box.Item.HasTag(tag)) { box.Item.RemoveTag(tag); }
                }
                else
                {
                    foreach (var other in boxes.Values)
                    {
                        if (other != box && other.Place == box.Place && other.Item.HasTag(tag) && !PlayerHome(other.Item)) { other.Item.RemoveTag(tag); }
                    }
                    if (!box.Item.HasTag(tag)) { box.Item.AddTag(tag); }
                }
                plans.Remove((box.Place, kind));
            }
            if (!box.Item.HasTag(PlayerHomeTag)) { box.Item.AddTag(PlayerHomeTag); }
            if (!box.Item.HasTag(OnlyTag)) { box.Item.AddTag(OnlyTag); }
            int wrong = 0;
            foreach (var item in box.Container.Inventory.AllItems)
            {
                if (kinds.Contains(KindOf(item.Prefab)) || Stays(item)) { continue; }
                wrong++;
                placedByPlayer.Remove(item);
                if (item.HasTag(PlacedTag)) { item.RemoveTag(PlacedTag); }
                skip.Remove(item);
            }
            LookAgain(now);
            stays = StayWords(box);
            Log.Key(LogArea.Logistics, $"[CWP 收納] 玩家指定：{Where(box)} 放{string.Join("、", kinds.Select(KindName))}（{who}；裡面不是的 {wrong} 件，有空就搬走）", Color.LightBlue);
            return wrong;
        }

        /// <summary>The cabinet is nobody's choice any more: its marks taken off (false: a player hadn't set it).</summary>
        private static bool Forget(Box box, string who)
        {
            if (!Unkeep(box.Item) && !PlayerHome(box.Item)) { return false; }
            NoKind(box);
            LookAgain(GameClock.Now);
            Log.Key(LogArea.Logistics, $"[CWP 收納] 玩家取消指定：{Where(box)}（{who}）→ 照平常收", Color.LightBlue);
            return true;
        }

        /// <summary>The cabinet is set for no kind any more.</summary>
        private static void NoKind(Box box)
        {
            foreach (var kind in MarkedKinds(box))
            {
                box.Item.RemoveTag(HomeTag(kind));
                plans.Remove((box.Place, kind));
            }
            Unmark(box.Item);
        }

        /// <summary>
        /// 2.27.0: nobody of the crew takes from the cabinet or puts into it from now on, for nothing. Vanilla's own tag too: its fetches
        /// ask that one.
        /// </summary>
        private static void Keep(Box box, string who)
        {
            NoKind(box);
            box.Item.AddTag(TakeGate.KeepTag);
            if (!box.Item.HasTag(Tags.DontTakeItems))
            {
                box.Item.AddTag(Tags.DontTakeItems);
                box.Item.AddTag(KeepAddedTag);
            }
            LookAgain(GameClock.Now);
            Log.Key(LogArea.Logistics, $"[CWP 收納] 玩家指定：{Where(box)} 沒有人動（{who}）", Color.LightBlue);
        }

        /// <summary>The crew uses the cabinet again (false: nobody had said to leave it alone).</summary>
        private static bool Unkeep(Item cabinet)
        {
            if (!cabinet.HasTag(TakeGate.KeepTag)) { return false; }
            cabinet.RemoveTag(TakeGate.KeepTag);
            if (cabinet.HasTag(KeepAddedTag)) { cabinet.RemoveTag(Tags.DontTakeItems); }
            cabinet.RemoveTag(KeepAddedTag);
            return true;
        }

        /// <summary>The cabinet is no player's choice any more (its kinds' marks are gone already).</summary>
        private static void Unmark(Item cabinet)
        {
            cabinet.RemoveTag(PlayerHomeTag);
            cabinet.RemoveTag(OnlyTag);
        }

        /// <summary>A choice changed: who may put what away, what had no place and the next look for things to move are asked again.</summary>
        private static void LookAgain(double now)
        {
            openers.Clear();
            reachOf.Clear();
            noPlaceMemory.Clear();
            nextScan = Math.Min(nextScan, now);
        }

        /// <summary>
        /// The cabinet can hold something of the kind: judged on what of it is at home (none: taken on the player's word).
        /// </summary>
        private static bool CanHold(Box box, StoreKind kind)
        {
            bool any = false;
            foreach (var other in boxes.Values)
            {
                if (other.Container?.Inventory == null) { continue; }
                foreach (var item in other.Container.Inventory.AllItems)
                {
                    if (KindOf(item.Prefab) != kind) { continue; }
                    if (box.Container.CanBeContained(item) && box.Container.ShouldBeContained(item, out _)) { return true; }
                    any = true;
                }
            }
            return !any;
        }

        // ---------------------------------------------------------------- which cabinet

        /// <summary>Two cabinets this much apart in reach (pixels) are not equally near.</summary>
        private const float Nearer = 40f;

        /// <summary>
        /// The cabinet the player means: the one he has open, else the nearest one he can reach from where he stands. Null, with
        /// the answer: none, a crate, not ours, or two equally near.
        /// </summary>
        private static Box CabinetAt(Character player, out string answer)
        {
            answer = null;
            EnsureMap(GameClock.Now);
            if (player.SelectedItem is Item open && open.GetComponent<ItemContainer>() != null)
            {
                if (boxes.TryGetValue(open.RootContainer ?? open, out var opened)) { return Fixed(opened, ref answer); }
                answer = Lines.Get("storage.cab.notours", "[cabinet] 不是我們船上或自己哨站的櫃子。", ("cabinet", open.Name));
                return null;
            }
            Box best = null;
            float bestDistance = float.MaxValue, second = float.MaxValue;
            foreach (var box in boxes.Values)
            {
                if (box.Mobile || box.Item.Removed || box.Item.Submarine != player.Submarine || box.Item.CurrentHull != player.CurrentHull) { continue; }
                if (!player.CanInteractWith(box.Item)) { continue; }
                float d = Vector2.Distance(player.WorldPosition, box.Item.WorldPosition);
                if (d < bestDistance)
                {
                    second = bestDistance;
                    bestDistance = d;
                    best = box;
                }
                else if (d < second) { second = d; }
            }
            if (best == null) { answer = Lines.Get("storage.cab.none", "先打開那個櫃子，或站到它旁邊再說。"); }
            else if (second - bestDistance < Nearer)
            {
                answer = Lines.Get("storage.cab.two", "旁邊不只一個櫃子，先打開你要的那一個再說。");
                return null;
            }
            return best == null ? null : Fixed(best, ref answer);
        }

        /// <summary>The cabinet when it is furniture; a crate is carried about and can't be set.</summary>
        private static Box Fixed(Box box, ref string answer)
        {
            if (IsSalePile(box.Item) || DeconBins.IsBin(box.Item))
            {
                answer = Lines.Get("storage.cab.special", "[cabinet] 已經是待售櫃或拆解箱了。", ("cabinet", box.Item.Name));
                return null;
            }
            if (!box.Mobile) { return box; }
            answer = Lines.Get("storage.cab.crate", "[cabinet] 是箱子，會被搬來搬去，不能指定。", ("cabinet", box.Item.Name));
            return null;
        }

        // ---------------------------------------------------------------- the command

        private static readonly HashSet<string> forgetWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "forget", "clear", "auto", "none", "off", "忘掉", "忘記", "忘记", "取消", "清除", "不用", "自動", "自动" };
        private static readonly HashSet<string> keepWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "keep", "untouched", "別動", "不要動", "别动", "不要动" };
        private static readonly HashSet<string> listWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "list", "all", "清單", "清单", "列表", "全部" };
        private static readonly HashSet<string> wrongWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "wrong", "misplaced", "check", "放錯", "放错", "檢查", "检查" };

        /// <summary>
        /// "!櫃子 …" / "!cabinet …" from a player (the settings window's buttons too): no words: what the cabinet he has open or
        /// stands at is for and what lies in it wrongly; kinds: it is for these; "別動" / "keep": nobody touches it; "忘掉" / "forget"; "清單" / "list": every cabinet
        /// the players set; "放錯" / "wrong": what lies wrongly anywhere. The answer goes through <paramref name="tell"/>.
        /// </summary>
        internal static void CabinetCommand(Character player, string words, Action<string> tell)
        {
            string text = (words ?? "").Trim();
            if (!Config.IsAuthority || !Settings.Enabled)
            {
                tell(Lines.Get("storage.cab.off", "分區收納關著，指定了也沒有用。"));
                return;
            }
            EnsureMap(GameClock.Now);
            if (listWords.Contains(text)) { tell(ListText()); return; }
            if (wrongWords.Contains(text)) { tell(WrongText()); return; }
            var kinds = new List<StoreKind>();
            bool forget = forgetWords.Contains(text), keep = keepWords.Contains(text);
            if (text.Length > 0 && !forget && !keep && !ReadKinds(text, kinds, out string unknown))
            {
                tell(Lines.Get("storage.cab.unknown", "不認得「[word]」。可以放：[kinds]。", ("word", unknown.Length > 0 ? unknown : text), ("kinds", EveryKind())));
                return;
            }
            var box = CabinetAt(player, out string answer);
            if (box == null)
            {
                tell(answer);
                return;
            }
            if (forget)
            {
                tell(Forget(box, player.Name) ? Lines.Get("storage.cab.forgot", "[cabinet]（[room]）不指定了，照平常收。", Named(box))
                    : Lines.Get("storage.cab.notset", "[cabinet]（[room]）本來就沒有指定。", Named(box)));
                return;
            }
            if (keep)
            {
                Keep(box, player.Name);
                tell(Lines.Get("storage.cab.keep", "[cabinet]（[room]）沒有人會動了。", Named(box)));
                return;
            }
            tell(kinds.Count == 0 ? WhatFor(box) : Set(box, kinds, player.Name));
        }

        /// <summary>The kinds set on the cabinet, and what the player should know: a kind it can't hold, what is carried out, nobody has the key.</summary>
        private static string Set(Box box, List<StoreKind> kinds, string who)
        {
            var cant = kinds.Where(k => !CanHold(box, k)).ToList();
            kinds.RemoveAll(cant.Contains);
            string no = cant.Count == 0 ? "" : Lines.Get("storage.cab.cant", "[cabinet] 放不下[kinds]。", ("cabinet", box.Item.Name), ("kinds", SaidList(cant.Select(SaidKind))));
            if (kinds.Count == 0) { return no; }
            int wrong = Assign(box, kinds, who, out string stays);
            string done = Lines.Get("storage.cab.set", "[cabinet]（[room]）現在放[kinds]。", ("cabinet", box.Item.Name), ("room", HullName(box.Item.CurrentHull)), ("kinds", SaidList(kinds.Select(SaidKind))));
            if (wrong > 0) { done = Then(done, Lines.Get("storage.cab.carryout", "裡面有 [n] 件不是，有空會搬走。", ("n", wrong.ToString()))); }
            done = Then(done, Staying(stays));
            if (!AnyoneOpens(box.Item)) { done = Then(done, Lines.Get("storage.cab.nokey", "我們沒有人打得開它，東西還是要你自己放。")); }
            return Then(done, no);
        }

        /// <summary>What the cabinet is for, what lies in it wrongly, and how to change it.</summary>
        private static string WhatFor(Box box)
        {
            var kinds = MarkedKinds(box);
            string said = SaidList(kinds.Select(SaidKind));
            string line = Kept(box.Item) ? Lines.Get("storage.cab.kept", "這個櫃子說好不動的。")
                : kinds.Count == 0 ? Lines.Get("storage.cab.free", "[cabinet]（[room]）沒有指定放什麼。", Named(box))
                : PlayerHome(box.Item) ? Lines.Get("storage.cab.yours", "[cabinet]（[room]）：你們指定放[kinds]。", ("cabinet", box.Item.Name), ("room", HullName(box.Item.CurrentHull)), ("kinds", said))
                : Lines.Get("storage.cab.ours", "[cabinet]（[room]）：船員自己拿來放[kinds]。", ("cabinet", box.Item.Name), ("room", HullName(box.Item.CurrentHull)), ("kinds", said));
            string wrong = WrongWords(box);
            if (wrong.Length > 0) { line = Then(line, Lines.Get("storage.cab.wrong", "放錯的：[items]。", ("items", wrong))); }
            if (IsAssigned(box.Item)) { line = Then(line, Staying(StayWords(box))); }
            return line + "\n" + Lines.Get("storage.cab.how", "指定：!櫃子 武器（可以寫幾種）；!櫃子 別動；!櫃子 忘掉；!櫃子 清單；!櫃子 放錯。可以放：[kinds]。", ("kinds", EveryKind()));
        }

        /// <summary>Every cabinet the players set, one a line.</summary>
        private static string ListText()
        {
            var rows = new List<string>();
            foreach (var box in boxes.Values)
            {
                bool kept = Kept(box.Item);
                if (!kept && !IsAssigned(box.Item)) { continue; }
                rows.Add(Lines.Get("storage.cab.row", "[cabinet]（[room]）：[what]", ("cabinet", box.Item.Name), ("room", HullName(box.Item.CurrentHull)), ("what", kept ? Lines.Get("storage.cab.nobody", "別動") : SaidList(MarkedKinds(box).Select(SaidKind)))));
            }
            return rows.Count == 0 ? Lines.Get("storage.cab.listnone", "還沒有指定過櫃子。打開一個櫃子，說「!櫃子 武器」就行。")
                : Lines.Get("storage.cab.list", "指定過的櫃子：") + "\n" + string.Join("\n", rows);
        }

        /// <summary>Two sentences, with a space between them where the language writes one.</summary>
        internal static string Then(string first, string next) =>
            string.IsNullOrEmpty(first) || string.IsNullOrEmpty(next) ? first + next : first + (first[^1] < 128 ? " " : "") + next;

        /// <summary>Every kind's name.</summary>
        private static string EveryKind() => SaidList(Enumerable.Range(0, KindIds.Length).Select(k => SaidKind((StoreKind)k)));

        /// <summary>A cabinet's name and room, for a line.</summary>
        private static (string Key, string Value)[] Named(Box box) => new[] { ("cabinet", box.Item.Name), ("room", HullName(box.Item.CurrentHull)) };
    }
}
