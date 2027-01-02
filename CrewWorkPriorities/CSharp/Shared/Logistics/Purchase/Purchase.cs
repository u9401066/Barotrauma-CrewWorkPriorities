// 2.23.0 K5 (SPEC-2.23.0 §5): buying what the purchase list (PurchaseList.cs) says is missing, with a player's word. Off by
// default. There is no "auto": on a server vanilla pays from the wallet of a client (Ref R251, Compat.Purchase.cs), so every
// purchase takes that player's own money first and needs his word each time.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 代為採購 (2.23.0, &lt;Purchase mode="ask"&gt;): docked where a store sells what the crew is short of, the list and its total are
    /// asked once per docking; "!買" by a player who may spend the crew's money buys exactly that list through vanilla's
    /// store, "!不買" ends it for this docking. The question expires, and a list or price that changed is asked again.
    /// </summary>
    internal static partial class Purchase
    {
        /// <summary>The question stays open this long (s).</summary>
        private const double AskFor = 300.0;
        /// <summary>The household list's place of the open question.</summary>
        private const int HouseOrder = 510;

        /// <summary>The module: its settings and the household row.</summary>
        internal static Module Register()
        {
            Household.Register("採購", HouseOrder, Row);
            return new Module("代為採購")
            {
                Sections = new[] { new SettingsSection("Purchase", Settings.Load) },
            };
        }

        /// <summary>&lt;Purchase&gt;: whether to ask, the limits, and what is bought.</summary>
        internal static class Settings
        {
            /// <summary>"off" or "ask".</summary>
            public static string Mode = "off";
            /// <summary>At most this much per docking; the payer keeps at least <see cref="Keep"/>.</summary>
            public static int Cap = 1000, Keep = 3000;
            /// <summary>What is bought: life-saving things, fuel, materials.</summary>
            public static bool LifeSaving = true, Fuel = true, Materials;

            /// <summary>Reads the section ("auto" is no mode: a warning and off).</summary>
            public static void Load(SectionReader r)
            {
                Mode = r.Choice("mode", "off", "off", "ask");
                Cap = r.Int("cap", 1000, 0, 100000);
                Keep = r.Int("keep", 3000, 0, 1000000);
                LifeSaving = r.Bool("lifesaving", true);
                Fuel = r.Bool("fuel", true);
                Materials = r.Bool("materials", false);
            }
        }

        /// <summary>The crew asks (the list it asks about needs &lt;StockFixes ledger advisebuy&gt;; the answer needs chat to be read, &lt;HomeFixes requests&gt;).</summary>
        internal static bool On => Settings.Mode == "ask" && PurchaseList.On && Fixes.Requests.On && Config.IsAuthority;

        /// <summary>Defer an optional gear request while a player is deciding on the same purchase.</summary>
        internal static bool Considering(string item, double now) => On && asked.Count > 0 &&
            question.State(question.Subject, now, AskFor, 0.0, 0.0) == QuestionState.Waiting &&
            asked.Any(line => line.Item == item && line.Count > 0);

        /// <summary>The question of this docking.</summary>
        private static PlayerQuestion question => Mine.question;
        /// <summary>The lines asked about.</summary>
        private static ref List<PurchaseLine> asked => ref Mine.asked;
        /// <summary>Who was sent the list asked about, and when: only they can say yes to it (by client; single player: by character).</summary>
        private static Dictionary<object, double> sent => Mine.sent;
        /// <summary>2.25.1: who of those who may spend said no to this question.</summary>
        private static HashSet<Character> refused => Mine.refused;
        /// <summary>Spent this docking; the players said no.</summary>
        private static ref int spent => ref Mine.spent;
        private static ref bool declined => ref Mine.declined;

        /// <summary>
        /// The crew asks now (PurchaseList.Step, once per docking, in place of its advice line). False: the mode is off, or
        /// nothing on the list can be bought here within the limits (the advice line is said as before).
        /// </summary>
        internal static bool Ask(double now)
        {
            if (!On || declined) { return false; }
            var lines = Plan();
            if (lines.Count == 0) { return false; }
            Put(lines, now);
            return true;
        }

        /// <summary>Once a ledger count: a question nobody answered closes (said in the console, nothing bought).</summary>
        internal static void Step(double now)
        {
            if (asked.Count == 0) { return; }
            if (On && question.State(question.Subject, now, AskFor, 0.0, 0.0) == QuestionState.Waiting) { return; }
            Log.Key(LogArea.Logistics, On ? "[CWP 採購] 沒人回答，不買（要買再打 !買，會重新問一次）" : "[CWP 採購] 設定關了，不買");
            Close();
        }

        /// <summary>What would be bought now: the list's missing things a store here sells, cut to the limits.</summary>
        private static List<PurchaseLine> Plan()
        {
            var wanted = new List<PurchaseLine>();
            var taken = new Dictionary<string, int>(StringComparer.Ordinal);
            var spenders = Compat.Spenders();
            if (spenders.Count == 0) { return wanted; }
            int most = spenders.Max(s => Compat.BalanceOf(s.Client));
            int budget = PurchaseRules.Budget(Settings.Cap, spent, most, Settings.Keep);
            if (budget <= 0) { return wanted; }
            foreach (var row in StockLedger.All)
            {
                if (!PurchaseList.Listed(row) || !Wants(PurchaseRules.UseOf(row.Id.Kind))) { continue; }
                var prefab = PurchaseList.PrefabOf(row);
                if (prefab == null || ItemBans.Banned(prefab) || !Compat.BuyOffer(prefab, out var store, out int price, out int available)) { continue; }
                string id = prefab.Identifier.Value;
                taken.TryGetValue(id, out int already);
                int n = Math.Min(row.Missing - (already > 0 ? 0 : Compat.OnOrder(prefab)), available - already);
                if (n <= 0) { continue; }
                taken[id] = already + n;
                wanted.Add(new PurchaseLine(id, store.Value, n, price, PurchaseRules.UseOf(row.Id.Kind)));
            }
            return PurchaseRules.Fit(wanted, budget);
        }

        /// <summary>Things for this use are bought.</summary>
        private static bool Wants(PurchaseUse use) => use switch
        {
            PurchaseUse.LifeSaving => Settings.LifeSaving,
            PurchaseUse.Fuel => Settings.Fuel,
            PurchaseUse.Materials => Settings.Materials,
            _ => false,
        };

        /// <summary>Asks: one line by a crew member, the whole list privately to everyone who may answer, and the console.</summary>
        private static void Put(List<PurchaseLine> lines, double now)
        {
            asked = lines;
            sent.Clear();
            refused.Clear();
            question.Ask(PurchaseRules.Signature(lines), now);
            string total = PurchaseRules.Total(lines).ToString();
            Log.Key(LogArea.Logistics, $"[CWP 採購] 問要不要買（{AskFor / 60:0} 分鐘內有效）：{Words(lines)}；共 {total} 馬克，上限 {Settings.Cap}（這次停靠已花 {spent}），至少留 {Settings.Keep}");
            string text = Lines.Get("purchase.ask", "這裡買得到 [n] 樣缺的東西，共 [price] 馬克。要買打 !買，不要打 !不買。", ("n", lines.Count.ToString()), ("price", total));
            if (Speech.Anyone() is Character speaker) { Speech.Say(speaker, Talk.Report, Topic.Readiness, text, "cwppurchaseask", 0f, crew: true); }
            foreach (var (player, client) in Compat.Spenders()) { Send(player, client, now); }
        }

        /// <summary>The whole list asked about, to one player who may answer.</summary>
        private static void Send(Character player, Client client, double now)
        {
            string list = Lines.Get("purchase.list", "採購清單：[items]。共 [price] 馬克，由打 !買 的人付：先扣自己的錢包，不夠的扣船隊帳戶。貨在下一回合開始時送到船上貨艙。[min] 分鐘內有效。",
                ("items", Words(asked)), ("price", PurchaseRules.Total(asked).ToString()), ("min", $"{AskFor / 60:0}"));
            if (!Compat.DirectMessage(client, list)) { return; }
            sent[(object)client ?? player] = now;
        }

        /// <summary>This player has had the list long enough to read it.</summary>
        private static bool HasRead(Character player, Client client, double now) =>
            sent.TryGetValue((object)client ?? player, out double at) && now - at >= PlayerQuestion.ReadFor;

        /// <summary>"潛水衣 ×1（1200）、氧氣瓶 ×2（80）": the lines with what each costs.</summary>
        private static string Words(IReadOnlyList<PurchaseLine> lines) => string.Join("、", lines.Select(l => $"{NameOf(l.Item)} ×{l.Count}（{l.Cost}）"));

        /// <summary>An item's name in the server's language.</summary>
        private static string NameOf(string id) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) ? p.Name.Value : id;

        /// <summary>
        /// "!買" from <paramref name="player"/>: the answer to say to him. Buys only when he may spend, the question is open, the
        /// list and prices are still exactly the ones asked about, and he himself was sent them; otherwise it says why, or
        /// asks (him) again.
        /// </summary>
        internal static string Confirm(Character player, Client client, double now)
        {
            if (!On || !(PurchaseList.AtStore || PurchaseList.AtHome)) { return Lines.Get("purchase.nothere", "現在不能買：要停靠在有商店的地方，而且庫存帳要開著。"); }
            if (!Compat.Spenders().Any(s => s.Player == player)) { return Lines.Get("purchase.denied", "你沒有動用船隊資金的權限，請有權限的人打 !買。"); }
            var lines = Plan();
            if (lines.Count == 0)
            {
                Close();
                return Lines.Get("purchase.nothing", "現在沒有要買的（不缺、這裡沒賣，或上限和要留的錢不夠）。");
            }
            string subject = PurchaseRules.Signature(lines);
            var state = question.State(subject, now, AskFor, 0.0, 0.0);
            if (state != QuestionState.Waiting)
            {
                // Never bought unseen: no open question, too old, or another list or price than the one he read.
                declined = false;
                Put(lines, now);
                return state == QuestionState.Changed ? Lines.Get("purchase.changed", "清單或價格變了，還沒買。看過新的清單再打一次 !買。")
                    : Lines.Get("purchase.again", "這是現在的清單，還沒買。同意的話再打一次 !買。");
            }
            if (!HasRead(player, client, now))
            {
                // Someone who joined or got the permission after the question, or a message too soon after it: he reads first.
                Send(player, client, now);
                return Lines.Get("purchase.again", "這是現在的清單，還沒買。同意的話再打一次 !買。");
            }
            int total = PurchaseRules.Total(lines), balance = Compat.BalanceOf(client);
            if (balance - total < Settings.Keep)
            {
                return Lines.Get("purchase.poor", "你付得出 [have] 馬克，買完會少於要留的 [keep]，沒買。", ("have", balance.ToString()), ("keep", Settings.Keep.ToString()));
            }
            if (!question.Answer(true, subject, now, AskFor)) { return Lines.Get("purchase.again", "這是現在的清單，還沒買。同意的話再打一次 !買。"); }
            return Buy(player, client, lines, balance);
        }

        /// <summary>Buys the lines and says what was paid; a store that refused a line is named in the console.</summary>
        private static string Buy(Character player, Client client, List<PurchaseLine> lines, int balance)
        {
            var bought = new List<(ItemPrefab Prefab, int Count)>();
            try
            {
                foreach (var store in lines.GroupBy(l => l.Store))
                {
                    Compat.Buy(store.Key.ToIdentifier(), store.Select(l => (ItemPrefab.Prefabs[l.Item.ToIdentifier()], l.Count)), client, bought);
                }
            }
            catch (Exception e) { ModLog.Error("代為採購", e); }
            int paid = balance - Compat.BalanceOf(client);
            spent += Math.Max(0, paid);
            Close();
            // Bought once, the docking's question is done; "!買" may still ask for what is left.
            declined = true;
            string what = string.Join("、", bought.Select(b => $"{b.Prefab.Name.Value} ×{b.Count}"));
            Log.Key(LogArea.Logistics, bought.Count == 0 ? $"[CWP 採購] {player.Name} 同意了，但商店沒賣成（付了 {paid}）"
                : $"[CWP 採購] {player.Name} 同意，買了 {what}；付 {paid} 馬克（{(client == null ? "船隊帳戶" : "先扣他的錢包，不夠的扣船隊帳戶")}），下一回合開始時送到船上貨艙");
            if (bought.Count == 0) { return Lines.Get("purchase.failed", "商店沒有賣成，錢沒有扣。"); }
            return Lines.Get("purchase.done", "買好了：[items]，付了 [price] 馬克。貨在下一回合開始時送到船上貨艙。", ("items", what), ("price", paid.ToString()));
        }

        /// <summary>"!不買": no question again this docking once everyone who may spend said so. "" when nothing was asked.</summary>
        internal static string Decline(Character player)
        {
            if (asked.Count == 0) { return ""; }
            var spenders = Compat.Spenders().ToList();
            if (!spenders.Any(s => s.Player == player)) { return Lines.Get("purchase.denied", "你沒有動用船隊資金的權限，請有權限的人打 !買。"); }
            // 2.25.1: his no is his own: the question stays open for the others who may spend.
            refused.Add(player);
            var others = spenders.Where(s => !refused.Contains(s.Player)).Select(s => s.Player).ToList();
            if (others.Count > 0)
            {
                Log.Key(LogArea.Logistics, $"[CWP 採購] {player.Name} 說不買；{string.Join("、", others.Select(o => o.Name))} 還可以決定");
                return Lines.Get("purchase.skip.own", "好，你不買。[others]還可以打 !買。", ("others", Party.Names(others)));
            }
            Close();
            declined = true;
            Log.Key(LogArea.Logistics, $"[CWP 採購] {player.Name} 說不買，這次停靠不再問");
            return Lines.Get("purchase.skip", "好，這次停靠不買。");
        }

        /// <summary>The household row while the question is open.</summary>
        private static HouseRow? Row() => !On || asked.Count == 0 ? (HouseRow?)null
            : new HouseRow($"要買 {asked.Count} 樣補給，共 {PurchaseRules.Total(asked)} 馬克：!買 確認、!不買 跳過", HouseBy.Player, HouseWeight.Buy); // K1's scale (HouseWeight): just above the stocks

        /// <summary>The question is over.</summary>
        private static void Close()
        {
            question.Clear();
            sent.Clear();
            refused.Clear();
            asked = new List<PurchaseLine>();
        }

        /// <summary>Not docked at a store any more : the next docking asks afresh.</summary>
        internal static void NewStay()
        {
            Close();
            spent = 0;
            declined = false;
        }
    }
}
