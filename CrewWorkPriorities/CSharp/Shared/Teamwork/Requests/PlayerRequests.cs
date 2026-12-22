// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (fills the chat handler, the request book, the
// deliveries and the fabricator help; the public members are frozen). The LuaCs chatMessage hook calls Chat
// (App/CrewWorkPrioritiesPlugin.cs); cwp_home bring calls FromConsole.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 玩家要求 (2.22.1, SPEC §5): a human player types "!拿 鋼 5" (or "!bring steel 5") and a free bot brings it; "!缺" at a
    /// fabricator brings what its recipe lacks. Requests become Deliver jobs on the board (HomeJobs), answered in chat.
    /// Everything runs on the server (or in single player); &lt;HomeFixes requests="false"&gt; (or a legacy round) reads no
    /// chat at all: 2.22.0.
    /// </summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The module: its step and round reset (switches and numbers in &lt;HomeFixes&gt;, aliases in &lt;HomeRequests&gt;).</summary>
        internal static Module Register() => new Module("玩家要求")
        {
            Tick = (m, c) => Tick(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("HomeRequests", LoadSettings) },
            Patches = p =>
            {
                // I12: what a managed bot picks up is judged by the take gate at that moment (Ownership's prefix of the same
                // method records where things came from; this one only reads).
                p.Patch(typeof(Inventory), nameof(Inventory.PutItem), typeof(PlayerRequests), prefix: nameof(PickPrefix),
                    args: new[] { typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
            },
        };

        /// <summary>Seconds after asking without a grant before the private "收到，等有空的人" (inside I11's 3 s at a 1 s step).</summary>
        private const double AckAfter = 1.5;
        /// <summary>Seconds without a free bot before "大家都在忙更急的事" (the request stays open).</summary>
        private const double BusyAfter = 30.0;
        /// <summary>Seconds an open request nobody took waits before it is dropped (said; the player may ask again).</summary>
        private const double ExpireAfter = 600.0;

        /// <summary>Game seconds of the last step.</summary>
        private static double steppedAt = double.NegativeInfinity;

        /// <summary>Game seconds the module last stepped (the self check: the book is looked after).</summary>
        internal static double SteppedAt => steppedAt;

        /// <summary>
        /// A chat line from a player (App/ChatLine): the text, his character, his client (null: single player). Returns what the hook returns: null
        /// leaves the message alone; a Lua true (DynValue) swallows a "BotName; …" line vanilla would drop as "player not
        /// found". Only commands are read; ordinary chat is never touched.
        /// </summary>
        public static object Chat(string text, Character player, Client client)
        {
            try
            {
                if (!Fixes.Requests.On || !Config.Enabled || !Config.IsAuthority || string.IsNullOrEmpty(text)) { return null; }
                // 2.23.0 K5: an answer to the crew's own question (only while its choice is on; Decisions.cs).
                if (Decided(text, player, client, false, out bool swallow)) { return swallow ? Compat.LuaTrue : null; }
                // 2.22.7 S7-13 (<HomeFixes widthfold>): the grammar folds full-width itself (NFKC does nothing on the dedicated server).
                if (!ChatGrammar.TryParse(text, out var req, Fixes.WidthFold.On)) { return null; }
                bool vanillaNamed = VanillaNamed(text, req.Addressee);
                var named = BotNamed(req.Addressee);
                if (vanillaNamed && named == null) { return null; }
                // 2.25.0: with <StockFixes assign> off "!櫃子 …" is ordinary chat.
                if (req.Verb == RequestVerb.Cabinet && !Fixes.CabinetAssign.On) { return null; }
                // Without "!" only "OurBot；…" is a command: 「好；要先補氧氣」 (the width fold or NFKC reads "；" as ";") is ordinary chat.
                if (!req.Bang && named == null) { return null; }
                Handle(req, player, client, named);
                return vanillaNamed ? Compat.LuaTrue : null;
            }
            catch (Exception e)
            {
                ModLog.Error("PlayerRequests.Chat", e);
                return null;
            }
        }

        /// <summary>cwp_home bring &lt;item&gt; [n] from the console (the host, single player included): a request for the host's character.</summary>
        public static string FromConsole(string args, Character host)
        {
            if (!Fixes.Requests.On) { return "[CWP 玩家要求] <HomeFixes requests> 關著（2.22.0：不受理）"; }
            if (host == null) { return "[CWP 玩家要求] " + Lines.Get("request.nochar", "要有角色才能叫人。"); }
            string line = (args ?? "").Trim();
            if (line.Length == 0) { return "[CWP 玩家要求] " + HelpText(); }
            string command = line[0] == '!' || line[0] == '！' ? line : "!拿 " + line;
            try { if (Decided(command, host, null, true, out _)) { return $"[CWP 玩家要求] {host.Name}：{line}"; } }
            catch (Exception e)
            {
                ModLog.Error("PlayerRequests.FromConsole", e);
                return "[CWP 玩家要求] 出錯了（看錯誤記錄）";
            }
            if (!ChatGrammar.TryParse(command, out var req, Fixes.WidthFold.On)) { return $"[CWP 玩家要求] 看不懂：{line}"; }
            try { Handle(req, host, null, BotNamed(req.Addressee)); }
            catch (Exception e)
            {
                ModLog.Error("PlayerRequests.FromConsole", e);
                return "[CWP 玩家要求] 出錯了（看錯誤記錄）";
            }
            return $"[CWP 玩家要求] {host.Name}：{line}（開著的要求 {Open} 件）";
        }

        /// <summary>The module's tick (per bot sort): steps the book at most once a second.</summary>
        private static void Tick()
        {
            double now = Timing.TotalTime;
            if (now - steppedAt < 1.0 && now >= steppedAt) { return; }
            steppedAt = now;
            if (!Config.IsAuthority || !Fixes.Requests.On) { return; }
            Step(now);
        }

        /// <summary>
        /// One step: read finished loads, drop requests whose player left, plan what still needs a load, offer every load
        /// not held (HomeJobs.Publish), say the waiting and busy lines, close what is done, help at fabricators.
        /// </summary>
        private static void Step(double now)
        {
            foreach (var load in loads.ToList()) { Track(load); }
            foreach (var r in book.Where(q => !q.Closed).ToList())
            {
                if (!Here(r.Player))
                {
                    Close(r, "玩家不在了");
                    continue;
                }
                Plan(r);
                bool refused = false;
                foreach (var load in LoadsOf(r).ToList())
                {
                    if (load.Bot != null || HomeJobs.Of(load.Key) != null) { continue; }
                    if (!HomeJobs.Publish(load.Job)) { refused = true; }
                }
                if (refused && !BoardTakes())
                {
                    SayTo(r, null, "request.noboard", "工作板沒開，請自己拿。");
                    r.Reasoned = true;
                    Close(r, "工作板沒開");
                    continue;
                }
                Waiting(r, now);
                CloseIfDone(r);
            }
            AutoHelp(now);
        }

        /// <summary>A request nobody has taken yet: the private acknowledgement after 1.5 s, the busy line after 30 s, dropped after 10 min.</summary>
        private static void Waiting(Request r, double now)
        {
            double waited = now - r.AskedAt;
            // A "!做" order's delivery whose output never became free to take (taken by someone, still in the machine).
            if (!r.Closed && r.Order != null && !LoadsOf(r).Any() && waited >= ExpireAfter)
            {
                SayTo(r, null, "request.orderlost", "做好的 [item] 沒辦法送過去，在加工台或櫃子裡找找。", ("item", r.Words));
                r.Reasoned = true;
                Close(r, "做好的找不到");
                return;
            }
            if (r.Closed || r.EverHeld || !LoadsOf(r).Any()) { return; }
            if (!r.AckSaid && double.IsNaN(r.RepliedAt) && waited >= AckAfter)
            {
                r.AckSaid = true;
                Tell(r, Lines.Get("request.ack", "收到：[item]，等有空的人。", ("item", r.Words)));
            }
            if (!r.BusySaid && waited >= BusyAfter)
            {
                r.BusySaid = true;
                r.Reasoned = true;
                SayTo(r, null, "request.busy", "大家都在忙更急的事，[item] 等一下。", ("item", r.Words));
            }
            if (waited >= ExpireAfter)
            {
                SayTo(r, null, "request.expired", "[item] 等太久了，先取消；需要再叫一次。", ("item", r.Words));
                Close(r, "等太久");
            }
        }

        /// <summary>Closes a request with no load going whose every part arrived or has no more source (a shortage was said when planned).</summary>
        private static void CloseIfDone(Request r)
        {
            if (r.Closed || LoadsOf(r).Any()) { return; }
            if (r.Parts.Any(p => p.Delivered < p.Want && !p.Exhausted)) { return; }
            int got = r.Parts.Sum(p => p.Delivered);
            Close(r, got == 0 ? "沒有東西" : r.Parts.All(p => p.Delivered >= p.Want) ? "送到了" : "送了一部分");
        }

        /// <summary>Round start: an empty book, the take gate's memory, the names built again, the backlog source and the client listener registered.</summary>
        private static void Reset()
        {
            ResetBook();
            ResetFabHelp();
            ResetNames();
            ResetWatch();
            TakeGate.Reset();
            TakeGate.Journaled = text => Journal.Note(Tag, text);
            steppedAt = double.NegativeInfinity;
            HomeBacklog.Register("玩家要求", () => Open);
            if (Fixes.Requests.On && Fixes.FabHelp.On) { Compat.ListenFabSel(OnFabSel); }
        }
    }
}
