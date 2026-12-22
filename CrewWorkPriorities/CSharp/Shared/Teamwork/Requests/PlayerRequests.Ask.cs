// 2.22.1 P2 (player requests): reading a command (SPEC §5.1) and naming the item (§5.2). The candidates are built once per
// round from the pickable prefabs shown in the menus: the server language's name, the English name, the identifier and the
// <HomeRequests> aliases. Reachable counts are added only when a query is ambiguous (one pass over the item index).
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The commands and the item names of the player requests.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The reachable counts are reused this long (seconds) by a run of ambiguous queries.</summary>
        private const double ReachEvery = 2.0;

        /// <summary>This round's candidates (null: not built yet).</summary>
        private static List<MatchCandidate> candidates;
        /// <summary>The candidates were built with &lt;HomeFixes widthfold&gt; on (misc-1: rebuilt when the switch changes).</summary>
        private static bool candidatesFolded;

        /// <summary>
        /// A name as the query is matched: 2.22.7 review (misc-1), with &lt;HomeFixes widthfold&gt; folded the same way as the
        /// chat line (ChatGrammar.FoldWidth), so 「手槍（消音）」 still matches when NFKC does nothing (the dedicated server).
        /// </summary>
        private static string MatchName(string text) => ItemMatch.Normalize(Fixes.WidthFold.On ? ChatGrammar.FoldWidth(text) : text);
        /// <summary>The prefab of each candidate's identifier.</summary>
        private static readonly Dictionary<string, ItemPrefab> prefabsById = new Dictionary<string, ItemPrefab>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Item component element names, and whether they make an item pickable (a Pickable or derived type).</summary>
        private static readonly Dictionary<string, bool> pickableElements = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Reachable stacks by prefab identifier at <see cref="reachAt"/>.</summary>
        private static readonly Dictionary<string, int> reach = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Game seconds the reachable counts were made.</summary>
        private static double reachAt = double.NegativeInfinity;

        /// <summary>A living character of ours: only such a player asks for things or answers.</summary>
        private static bool CanAsk(Character player) => player != null && !player.Removed && !player.IsDead && player.OnOurTeam();

        /// <summary>One parsed command from a player (or the host's console): answered at once, or put in the book.</summary>
        private static void Handle(ChatRequest req, Character player, Client client, Character named)
        {
            if (!CanAsk(player))
            {
                Tell(client, Lines.Get("request.nochar", "要有角色才能叫人。"));
                return;
            }
            if (req.Verb is RequestVerb.Bring or RequestVerb.Craft or RequestVerb.Need && NoHands(client)) { return; }
            switch (req.Verb)
            {
                case RequestVerb.Help: Tell(client, HelpText()); break;
                case RequestVerb.Status: Tell(client, StatusText(player)); break;
                case RequestVerb.Cancel: Cancel(player, client); break;
                case RequestVerb.Bring: Bring(req, player, client, named); break;
                case RequestVerb.Craft: Craft(req, player, client); break;
                case RequestVerb.Need: Need(req, player, client, named); break;
                case RequestVerb.Cabinet: Storage.CabinetCommand(player, req.Item, text => Tell(client, text)); break;
            }
        }

        /// <summary>The work board takes Deliver jobs now (the board on for deliver; &lt;HomeFixes loop&gt; retired into the base in 2.22.9).</summary>
        private static bool BoardTakes() => WorkBoard.IsOn(WorkKind.Deliver);

        /// <summary>2.25.1: nobody could ever answer: no bot of the crew is alive (the book's steps run from the bots, so the request got no word at all). Said.</summary>
        private static bool NoHands(Client client)
        {
            foreach (var c in Character.CharacterList) { if (Config.IsManagedBot(c) && !c.IsDead && !c.Removed) { return false; } }
            Tell(client, Lines.Get("request.nobots", "現在沒有能幫忙的船員，要自己拿。"));
            return true;
        }

        /// <summary>"!拿 鋼 5": a request in the book, planned at once (so "nothing here" is said at once).</summary>
        private static void Bring(ChatRequest req, Character player, Client client, Character named)
        {
            if (req.Item.Length == 0)
            {
                Tell(client, Lines.Get("request.noitem", "要拿什麼？例如 !拿 鋼 5"));
                return;
            }
            if (!BoardTakes())
            {
                Tell(client, Lines.Get("request.noboard", "工作板沒開，請自己拿。"));
                return;
            }
            var prefab = Match(req.Item, client);
            if (prefab == null) { return; }
            var r = NewRequest(player, client, HomeTask.Deliver, named, Timing.TotalTime);
            r.Parts.Add(new Part { Prefab = prefab, Name = prefab.Name.Value, Want = Clamp(req.Count, r) });
            Journal.Note(Tag, $"#{r.Serial} {player.Name} 要 {r.Words}{(named != null ? $"（指名 {named.Name}）" : "")}");
            Plan(r);
            CloseIfDone(r);
        }

        /// <summary>The count cut to &lt;HomeFixes requestmax&gt;, said when cut.</summary>
        private static int Clamp(int count, Request r)
        {
            int max = Math.Max(1, (int)Fixes.RequestMax.Value);
            if (count <= max) { return count; }
            Tell(r, Lines.Get("request.clamp", "一次最多 [n] 個。", ("n", max.ToString())));
            return max;
        }

        /// <summary>"!做 潛水衣 2": P3's planner (StockTargets.TryCraftFor) plans it; the answer is its reason when it can't.</summary>
        private static void Craft(ChatRequest req, Character player, Client client)
        {
            if (req.Item.Length == 0)
            {
                Tell(client, Lines.Get("request.nocraft", "要做什麼？例如 !做 潛水衣"));
                return;
            }
            var prefab = Match(req.Item, client);
            if (prefab == null) { return; }
            if (prefab.FabricationRecipes.Count == 0)
            {
                Tell(client, Lines.Get("request.norecipe", "[item] 不能用加工台做。", ("item", prefab.Name.Value)));
                return;
            }
            int n = Math.Min(Math.Max(1, req.Count), Math.Max(1, (int)Fixes.RequestMax.Value));
            bool ok = StockTargets.TryCraftFor(player, prefab, n, out string why);
            if (ok) { orderClients[player] = client; }
            // The planner's notes on success (a reserve dipped into, the run cap, the machines busy) are said too (SPEC §1.3);
            // the output is brought only while the board takes Deliver jobs (OrderMade), else it waits at the machine.
            string note = ok && !string.IsNullOrEmpty(why) ? "（" + why + "）" : "";
            Tell(client, !ok ? Lines.Get("request.craftno", "做不了 [item]：[why]", ("item", prefab.Name.Value), ("why", why ?? ""))
                : BoardTakes() ? Lines.Get("request.craftok", "[item] ×[n] 排進加工了，做好送過去。", ("item", prefab.Name.Value), ("n", n.ToString())) + note
                : Lines.Get("request.craftstay", "[item] ×[n] 排進加工了，做好放在加工台（工作板沒開，沒辦法送）。", ("item", prefab.Name.Value), ("n", n.ToString())) + note);
            Journal.Note(Tag, $"{player.Name} 要做 {prefab.Name.Value} ×{n}：{(ok ? "排進加工" + note : why)}");
        }

        /// <summary>The client of each player's last accepted "!做" order (null: the host's console), for the delivery's replies.</summary>
        private static readonly Dictionary<Character, Client> orderClients = new Dictionary<Character, Client>();

        /// <summary>
        /// One output of a player's "!做" order came out (Fabrication.Made): it is added to that player's open delivery of the
        /// order, or a new one is opened (SPEC §5.4 "the made item is delivered as a request when done"). Nothing while the
        /// board doesn't take Deliver jobs or the requests are off: the output then waits at the machine, as the reply said.
        /// </summary>
        internal static void OrderMade(Character player, Item item)
        {
            if (!Fixes.Requests.On || !Config.IsAuthority || item == null || item.Removed || !Here(player) || !BoardTakes()) { return; }
            var r = book.FirstOrDefault(q => !q.Closed && q.Player == player && q.Order == item.Prefab);
            if (r == null)
            {
                orderClients.TryGetValue(player, out var client);
                r = NewRequest(player, client, HomeTask.Deliver, null, Timing.TotalTime);
                r.Order = item.Prefab;
                // Answered and explained already: the "!做" reply said it is brought when done (I11's reply and reason).
                r.RepliedAt = Timing.TotalTime;
                r.Reasoned = true;
                r.Parts.Add(new Part { Prefab = item.Prefab, Name = item.Prefab.Name.Value, Want = 0 });
            }
            r.Parts[0].Want++;
            r.Parts[0].Exhausted = false;
            Journal.Note(Tag, $"#{r.Serial} {player.Name} 的 {item.Name} 做好了，送過去（{r.Words}）");
            Plan(r);
        }

        /// <summary>"!取消": closes the player's open requests (their jobs withdrawn, a carried stack goes home).</summary>
        private static void Cancel(Character player, Client client)
        {
            var mine = book.Where(r => !r.Closed && r.Player == player).ToList();
            foreach (var r in mine) { Close(r, "玩家取消"); }
            Tell(client, mine.Count > 0 ? Lines.Get("request.cancel", "取消了 [n] 件要求。", ("n", mine.Count.ToString()))
                : Lines.Get("request.cancelnone", "沒有要取消的要求。"));
        }

        /// <summary>"!狀態": the docked summary (P4's) or the mode and backlog, the player's own open requests, who does what (2.25.2), and the household list (2.23.0).</summary>
        private static string StatusText(Character player)
        {
            int mine = book.Count(r => !r.Closed && r.Player == player);
            string summary = Harbor.Summary();
            string own = Lines.Get("request.status", "家裡：[mode]；待辦：[backlog]；你的要求：[n] 件。",
                ("mode", HomeModes.Words(HomeLoop.Mode)), ("backlog", HomeBacklog.Words()), ("n", mine.ToString()));
            string house = Household.Status(), shares = Partners.Shares();
            return (string.IsNullOrEmpty(summary) ? own : summary + " " + own) + (shares.Length > 0 ? "\n" + shares : "") + (house.Length > 0 ? "\n" + house : "");
        }

        /// <summary>The prefab a query names, or null after telling the player why (unknown, or which one of up to four).</summary>
        private static ItemPrefab Match(string query, Client client)
        {
            var list = Candidates();
            var m = ItemMatch.Best(query, list);
            if (m.Kind != MatchKind.None && !m.Clear) { m = ItemMatch.Best(query, WithReach(list)); }
            if (m.Kind == MatchKind.None || !prefabsById.TryGetValue(m.Id, out var prefab))
            {
                Tell(client, Lines.Get("request.unknown", "找不到「[query]」這個東西。", ("query", query)));
                return null;
            }
            if (!m.Clear)
            {
                bool english = query.All(c => c < 128);
                var names = new[] { m.Id }.Concat(m.Others).Select(id => prefabsById.TryGetValue(id, out var p) ? Shown(p, english) : id);
                Tell(client, Lines.Get("request.ambiguous", "你是要 [list] 哪一個？", ("list", string.Join("、", names))));
                return null;
            }
            return prefab;
        }

        /// <summary>A prefab's name in a reply: the server language's, with the English name after it for an English query.</summary>
        private static string Shown(ItemPrefab prefab, bool english)
        {
            string name = prefab.Name.Value;
            string en = english ? Compat.EnglishName(prefab) : "";
            return en.Length > 0 && !en.Equals(name, StringComparison.OrdinalIgnoreCase) ? $"{name}（{en}）" : name;
        }

        /// <summary>This round's candidates (the self check matches real prefabs against them).</summary>
        internal static IReadOnlyList<MatchCandidate> MatchList() => Candidates();

        /// <summary>This round's candidates, built on first use: every pickable prefab shown in the menus, with its names.</summary>
        private static List<MatchCandidate> Candidates()
        {
            if (candidates != null && candidatesFolded == Fixes.WidthFold.On) { return candidates; }
            candidatesFolded = Fixes.WidthFold.On;
            candidates = new List<MatchCandidate>();
            prefabsById.Clear();
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (prefab == null || prefab.HideInMenus || !Pickable(prefab)) { continue; }
                string id = prefab.Identifier.Value;
                if (prefabsById.ContainsKey(id)) { continue; }
                var names = new List<string> { MatchName(prefab.Name.Value), MatchName(Compat.EnglishName(prefab)) };
                if (Aliases.TryGetValue(id, out var words)) { names.AddRange(words.Select(MatchName)); }
                names.RemoveAll(n => n.Length == 0);
                prefabsById[id] = prefab;
                candidates.Add(new MatchCandidate(id, names.Distinct().ToList(), 0));
            }
            return candidates;
        }

        /// <summary>The prefab has a Pickable component (or a type derived from it: Holdable, Wearable, Throwable, …).</summary>
        private static bool Pickable(ItemPrefab prefab)
        {
            foreach (var element in prefab.ConfigElement.Elements())
            {
                string name = element.Name.LocalName;
                if (!pickableElements.TryGetValue(name, out bool pickable))
                {
                    var type = typeof(Pickable).Assembly.GetType("Barotrauma.Items.Components." + name, false, true);
                    pickableElements[name] = pickable = type != null && typeof(Pickable).IsAssignableFrom(type);
                }
                if (pickable) { return true; }
            }
            return false;
        }

        /// <summary>The candidates with how many stacks of each the crew can reach now (for the tie-break of an ambiguous query).</summary>
        private static List<MatchCandidate> WithReach(List<MatchCandidate> list)
        {
            double now = Timing.TotalTime;
            if (now - reachAt > ReachEvery || now < reachAt)
            {
                reachAt = now;
                reach.Clear();
                // 2.22.7 (K4, W6): every item (ItemIndex's every-prefab candidates were the whole list).
                foreach (var item in ItemScan.World)
                {
                    if (item.Removed || item.GetRootInventoryOwner() is Character || HomeScope.IsHarborMachine(item)) { continue; }
                    var place = HomeScope.PlaceOf((item.RootContainer ?? item).Submarine);
                    if (place == HomePlace.Away || (place == HomePlace.Station && !TakeGate.AtHome)) { continue; }
                    string id = item.Prefab.Identifier.Value;
                    reach[id] = reach.TryGetValue(id, out int n) ? n + 1 : 1;
                }
            }
            return list.Select(c => new MatchCandidate(c.Id, c.Names, reach.TryGetValue(c.Id, out int n) ? n : 0)).ToList();
        }

        /// <summary>
        /// The "Name; …" form vanilla would drop ("player not found"): the line's first ASCII ";" ends the bot's name the
        /// grammar read (full-width "；" and vanilla's radio prefix are not this form).
        /// </summary>
        private static bool VanillaNamed(string text, string addressee)
        {
            if (string.IsNullOrEmpty(addressee)) { return false; }
            string raw = text.Trim();
            int semi = raw.IndexOf(';');
            if (semi <= 0) { return false; }
            int full = raw.IndexOf('；');
            if (full >= 0 && full < semi) { return false; }
            string head = raw.Substring(0, semi).Trim();
            return MatchName(head) == MatchName(addressee);
        }

        /// <summary>The managed bot of that name (case and width ignored); null: none or no name.</summary>
        private static Character BotNamed(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) { return null; }
            string wanted = MatchName(name);
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c) && MatchName(c.Name) == wanted) { return c; }
            }
            return null;
        }

        /// <summary>Forgets the candidates (round start; a settings reload changes the aliases).</summary>
        private static void ResetNames()
        {
            candidates = null;
            prefabsById.Clear();
            reach.Clear();
            reachAt = double.NegativeInfinity;
        }
    }
}
