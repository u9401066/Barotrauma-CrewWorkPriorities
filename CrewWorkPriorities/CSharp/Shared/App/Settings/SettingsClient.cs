#if CLIENT
// 2.22.3 K1 (SPEC-2.22.3 §3.5 "Client", §5 K1 task 3): the client's half of the settings sync, through LuaCs's networking
// found by reflection (a dev API that drifts between builds, R2). The receives for cwp.cfg.state and cwp.cfg.result are
// bound on the first window open per GameMain.Client (a client's Receive asks the server for the id, which needs a live
// client, V16) with the delegate of one parameter (IReadMessage); sends go through Start(string) and SendToServer, the
// optional parameters filled from their defaults. The window never reads the Schema for values in multiplayer: rows come from
// the server; short rows (same schema version) take type, range and layout from the local Schema, which is the same by hash.
// Whole file client only (lint R28). The message formats are SettingsWire's (K2); this file only moves strings.
// Ref R31: LuaCs 1.0.125 client NetworkingService (NetMessageReceived(IReadMessage), Receive(string, NetMessageReceived)
// calls RequestId, Start(string), SendToServer(IWriteMessage, DeliveryMethod = Reliable) queued until connected; messages by
// string id are matched by HandleNetMessageString). Ref R32: Neurotrauma's NT.ConfigRequest on menu open (idea only).
// Ref R33: CoroutineManager.cs Invoke(Action, float) and StopCoroutines(CoroutineHandle) (the 5 s wait for an answer).
// 2.22.3 review: a bind failure has a code the window words in the player's language (client-1); "伺服器沒有回應" goes to the
// log only while no state ever came from this server in this session (client-2: a late answer is not a server without CWP).
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The settings window's link to the server (2.22.3 §3.5): asks for the settings on open, puts the state pages of one
    /// revision together, sends the host's writes with a request id and hands their results to the window.
    /// </summary>
    internal static partial class SettingsClient
    {
        /// <summary>Seconds to wait for the server's first complete answer, and for a write's result.</summary>
        internal const float Wait = 5f;

        /// <summary>The client the receives were bound for (a new connection binds again).</summary>
        private static GameClient boundFor;

        /// <summary>LuaCs's networking service (LuaCsSetup.Instance.Networking).</summary>
        private static object networking;

        /// <summary>Its Start(string) and SendToServer(IWriteMessage, DeliveryMethod) methods.</summary>
        private static MethodInfo start, send;

        /// <summary>SendToServer's parameters (the optional ones are filled from their defaults).</summary>
        private static ParameterInfo[] sendParameters;

        /// <summary>Why the sync could not be bound for this client (null: bound, or not tried).</summary>
        internal static string BindError { get; private set; }

        /// <summary>
        /// 2.22.3 review (client-1): <see cref="BindError"/> as a code for the window's wording (noclient, nonetworking,
        /// noreceive, nostart, nosend, exception; null: bound).
        /// </summary>
        internal static string BindCode { get; private set; }

        /// <summary>2.22.3 review (client-2): the client a complete state came from this session (the "no answer" line is then not logged).</summary>
        private static GameClient answeredBy;

        /// <summary>The bind failure and the "no answer" line were printed this session.</summary>
        private static bool toldBind, toldSilent, toldBad;

        /// <summary>The last request id used (a counter; never 0).</summary>
        private static int requestId;

        /// <summary>The id of the write whose result is awaited (0: none).</summary>
        private static int awaiting;

        /// <summary>A complete snapshot arrived since the last get.</summary>
        private static bool answered;

        /// <summary>Counts the gets (the wait of an older one is ignored).</summary>
        private static int asked;

        /// <summary>The wait for the server's answer.</summary>
        private static CoroutineHandle waiting;

        /// <summary>The pages of the revision being put together, by page number (null: none).</summary>
        private static Dictionary<int, StatePage> pages;

        /// <summary>The revision of <see cref="pages"/>.</summary>
        private static int pagesRevision;

        /// <summary>The last full rows by key (the shipped value of a short row).</summary>
        private static readonly Dictionary<string, SettingRow> fullRows = new Dictionary<string, SettingRow>(StringComparer.Ordinal);

        /// <summary>
        /// Asks the server for the settings (the window opened, or 重試): binds if needed, sends cwp.cfg.get with this client's
        /// schema and mod version, and waits <see cref="Wait"/> seconds for a complete answer.
        /// </summary>
        internal static void RequestState()
        {
            answered = false;
            pages = null;
            if (!Bind()) { return; }
            var message = Start(SettingsWire.Get);
            // Header "<format>|<schema version>|<mod version>" (§3.5, SettingsWire.EncodeGet, read by Compat.Settings with
            // TryDecodeGet); the body is empty, written so a reader of two strings is fine.
            message.WriteString(SettingsWire.EncodeGet());
            message.WriteString("");
            Send(message);
            int ask = ++asked;
            StopWaiting();
            waiting = CoroutineManager.Invoke(() => SettingsWindow.Guard("等待伺服器", () => Silent(ask)), Wait);
        }

        /// <summary>
        /// Sends one write (apply: key and value edits; reset: keys, arg "*" for all; preset: arg the name) based on
        /// <paramref name="baseRevision"/>; returns its request id, 0 when it can't be sent.
        /// </summary>
        internal static int SendSet(string op, string arg, IReadOnlyList<SettingEdit> edits, int baseRevision)
        {
            if (!Bind()) { return 0; }
            requestId = requestId == int.MaxValue ? 1 : requestId + 1;
            var (header, body) = SettingsWire.EncodeSet(baseRevision, op, arg ?? "", requestId, edits ?? Array.Empty<SettingEdit>());
            var message = Start(SettingsWire.Set);
            message.WriteString(header ?? "");
            message.WriteString(body ?? "");
            Send(message);
            awaiting = requestId;
            return requestId;
        }

        /// <summary>
        /// 重試: the receives are bound again (a failed bind, or LuaCs reset its handlers: its Receive replaces the handler of an
        /// id, so binding twice is harmless), then the settings are asked for again.
        /// </summary>
        internal static void Retry()
        {
            boundFor = null;
            RequestState();
        }

        /// <summary>The window closed: no result is awaited, partial pages and the wait are dropped (the receives stay bound).</summary>
        internal static void Forget()
        {
            awaiting = 0;
            pages = null;
            asked++;
            StopWaiting();
        }

        /// <summary>Stops the wait for an answer.</summary>
        private static void StopWaiting()
        {
            if (waiting != null) { CoroutineManager.StopCoroutines(waiting); }
            waiting = null;
        }

        /// <summary>The wait ran out: without a complete answer the window is read only with 「伺服器沒有回應」 (logged once a session).</summary>
        private static void Silent(int ask)
        {
            waiting = null;
            if (ask != asked || answered) { return; }
            if (!toldSilent && !ReferenceEquals(answeredBy, GameMain.Client))
            {
                toldSilent = true;
                Log.Problem(LogArea.Safety, "[CWP 設定選單] 伺服器沒有回應（可能沒裝 CWP 2.22.3 以上）", Color.Orange);
            }
            SettingsWindow.NoAnswer();
        }

        /// <summary>
        /// Binds the receives once per client (a failure: one "[CWP 相容] 設定同步無法綁定" line, a Bindings entry with it, and
        /// the window stays read only); false when the sync can't be used.
        /// </summary>
        private static bool Bind()
        {
            var client = GameMain.Client;
            if (client == null)
            {
                BindError = "沒有連線";
                BindCode = "noclient";
                return false;
            }
            if (ReferenceEquals(client, boundFor) && BindError == null) { return true; }
            boundFor = null;
            string why = null;
            try
            {
                why = Lookup();
                BindCode = why == null ? null : BindCode;
            }
            catch (Exception e)
            {
                why = (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message;
                BindCode = "exception";
            }
            Bindings.Record("LuaCs Networking.Receive(string, NetMessageReceived) [settings client]", BindingKind.Reflection, "設定選單", why == null,
                why == null ? null : why + " → 停用：多人連線時設定視窗只能看不能改", key: "settings.client");
            BindError = why;
            if (why != null)
            {
                if (!toldBind)
                {
                    toldBind = true;
                    Log.Problem(LogArea.Safety, $"[CWP 相容] 設定同步無法綁定：{why}", Color.Orange);
                }
                return false;
            }
            boundFor = client;
            return true;
        }

        /// <summary>Finds LuaCs's networking and its methods and registers the receives; null when done, else why not.</summary>
        private static string Lookup()
        {
            networking = LuaCsSetup.Instance?.GetType().GetProperty("Networking")?.GetValue(LuaCsSetup.Instance);
            if (networking == null)
            {
                BindCode = "nonetworking";
                return "LuaCs 沒有 Networking";
            }
            var methods = networking.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public);
            var receive = methods.FirstOrDefault(IsReceive);
            start = methods.FirstOrDefault(m => m.Name == "Start" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string)
                && typeof(IWriteMessage).IsAssignableFrom(m.ReturnType));
            send = methods.FirstOrDefault(IsSend);
            BindCode = receive == null ? "noreceive" : start == null ? "nostart" : send == null ? "nosend" : null;
            if (receive == null) { return "找不到 Receive(string, NetMessageReceived(IReadMessage))"; }
            if (start == null) { return "找不到 Start(string)"; }
            if (send == null) { return "找不到 SendToServer(IWriteMessage, DeliveryMethod)"; }
            sendParameters = send.GetParameters();
            var type = receive.GetParameters()[1].ParameterType;
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            receive.Invoke(networking, new object[] { SettingsWire.State, Delegate.CreateDelegate(type, typeof(SettingsClient).GetMethod(nameof(OnState), flags)) });
            receive.Invoke(networking, new object[] { SettingsWire.Result, Delegate.CreateDelegate(type, typeof(SettingsClient).GetMethod(nameof(OnResult), flags)) });
            receive.Invoke(networking, new object[] { SettingsWire.Language, Delegate.CreateDelegate(type, typeof(SettingsClient).GetMethod(nameof(OnLanguage), flags)) });
            receive.Invoke(networking, new object[] { SettingsWire.Cargo, Delegate.CreateDelegate(type, typeof(SettingsClient).GetMethod(nameof(OnCargo), flags)) });
            return null;
        }

        /// <summary>The client's Receive(string, delegate) whose delegate takes one IReadMessage and returns nothing (V16).</summary>
        private static bool IsReceive(MethodInfo m)
        {
            if (m.Name != "Receive") { return false; }
            var p = m.GetParameters();
            if (p.Length != 2 || p[0].ParameterType != typeof(string) || !typeof(Delegate).IsAssignableFrom(p[1].ParameterType)) { return false; }
            var invoke = p[1].ParameterType.GetMethod("Invoke");
            var q = invoke?.GetParameters();
            return q != null && q.Length == 1 && q[0].ParameterType == typeof(IReadMessage) && invoke.ReturnType == typeof(void);
        }

        /// <summary>SendToServer(IWriteMessage, …) whose other parameters are a DeliveryMethod or optional.</summary>
        private static bool IsSend(MethodInfo m)
        {
            if (m.Name != "SendToServer") { return false; }
            var p = m.GetParameters();
            return p.Length >= 1 && p[0].ParameterType == typeof(IWriteMessage) && p.Skip(1).All(x => x.ParameterType == typeof(DeliveryMethod) || x.IsOptional);
        }

        /// <summary>A new message with LuaCs's header for <paramref name="id"/>.</summary>
        private static IWriteMessage Start(string id) => (IWriteMessage)start.Invoke(networking, new object[] { id });

        /// <summary>Sends a message to the server, reliably (the other optional parameters at their defaults).</summary>
        private static void Send(IWriteMessage message)
        {
            var args = new object[sendParameters.Length];
            args[0] = message;
            for (int i = 1; i < args.Length; i++)
            {
                args[i] = sendParameters[i].ParameterType == typeof(DeliveryMethod) ? DeliveryMethod.Reliable : sendParameters[i].DefaultValue;
            }
            send.Invoke(networking, args);
        }

        /// <summary>Reads a message's header and body (a missing body is empty).</summary>
        private static (string, string) Read(IReadMessage message)
        {
            string header = message.ReadString();
            string body;
            try { body = message.ReadString(); }
            catch (Exception) { body = ""; } // a message of one string has no body (reading past its end throws)
            return (header ?? "", body ?? "");
        }

        /// <summary>LuaCs's receive of cwp.cfg.state: one page; never throws into LuaCs.</summary>
        private static void OnState(IReadMessage message) => SettingsWindow.Guard("讀取伺服器設定", () =>
        {
            var (header, body) = Read(message);
            if (!SettingsWire.TryDecodeStatePage(header, body, out var page) || page == null)
            {
                Unreadable(header);
                return;
            }
            Page(page);
        });

        /// <summary>LuaCs's receive of cwp.cfg.result: the result of the awaited write goes to the window; another id is ignored.</summary>
        private static void OnResult(IReadMessage message) => SettingsWindow.Guard("讀取套用結果", () =>
        {
            var (header, body) = Read(message);
            if (!SettingsWire.TryDecodeResult(header, body, out var verdict, out int id))
            {
                Unreadable(header);
                return;
            }
            if (id == 0 || id != awaiting) { return; }
            awaiting = 0;
            SettingsWindow.Answered(verdict);
        });

        /// <summary>A message the decoder refused (another format): one line a session.</summary>
        private static void Unreadable(string header)
        {
            if (toldBad) { return; }
            toldBad = true;
            string start = header.Length > 40 ? header.Substring(0, 40) : header;
            Log.Problem(LogArea.Safety, $"[CWP 設定選單] 失敗：伺服器送來的設定看不懂（格式不同？開頭「{start}」）", Color.Orange);
        }

        /// <summary>
        /// One state page: pages of one revision are put together (a newer revision drops a partial older one) and the
        /// snapshot goes to the window once all are in.
        /// </summary>
        private static void Page(StatePage page)
        {
            if (!SettingsWindow.IsOpen) { return; }
            if (pages != null && page.Revision < pagesRevision) { return; }
            if (pages == null || page.Revision != pagesRevision)
            {
                pages = new Dictionary<int, StatePage>();
                pagesRevision = page.Revision;
            }
            pages[page.Page] = page;
            if (pages.Count < Math.Max(1, page.Pages)) { return; }
            var all = pages.OrderBy(p => p.Key).Select(p => p.Value).ToList();
            pages = null;
            answered = true;
            answeredBy = GameMain.Client;
            StopWaiting();
            SettingsWindow.Show(Assemble(all));
        }

        /// <summary>The snapshot of a complete set of pages: the first page's header, every page's rows (short rows completed).</summary>
        private static SettingsSnapshot Assemble(List<StatePage> all)
        {
            var first = all[0];
            bool full = all.Any(p => p.Full);
            Dictionary<string, SettingInfo> schema = null;
            Dictionary<string, SettingRow> local = null;
            var rows = new List<SettingRow>();
            foreach (var row in all.SelectMany(p => p.Rows ?? new List<SettingRow>()))
            {
                if (row == null || string.IsNullOrEmpty(row.Key)) { continue; }
                if (full)
                {
                    fullRows[row.Key] = row;
                    rows.Add(row);
                    continue;
                }
                schema ??= Index(Schema.All, s => s.Key);
                if (!schema.TryGetValue(row.Key, out var info)) { continue; }
                Complete(row, info);
                if (row.Shipped == null)
                {
                    if (fullRows.TryGetValue(row.Key, out var known)) { row.Shipped = known.Shipped; }
                    else
                    {
                        local ??= Index(SettingsService.State(mayEdit: false).Rows ?? Array.Empty<SettingRow>(), r => r.Key);
                        row.Shipped = local.TryGetValue(row.Key, out var mine) && mine.Shipped != null ? mine.Shipped : info.Default;
                    }
                }
                rows.Add(row);
            }
            return new SettingsSnapshot
            {
                SchemaVersion = first.SchemaVersion, ModVersion = first.ModVersion, Preset = first.Preset ?? "", Revision = first.Revision,
                PresetModified = first.Modified, MayEdit = first.MayEdit, Reason = string.IsNullOrEmpty(first.Reason) ? "ok" : first.Reason, Rows = rows, Mods = first.Mods,
            };
        }

        /// <summary>A short row (key, value, source) takes its description from the local schema entry of the same key.</summary>
        private static void Complete(SettingRow row, SettingInfo info)
        {
            row.Section = info.Section;
            row.Attr = info.Attr;
            row.Type = info.Type;
            row.Kind = info.Kind;
            row.Tab = info.Tab;
            row.Order = info.Order;
            row.Applies = info.Applies;
            row.Min = info.Min;
            row.Max = info.Max;
            row.Choices = info.Choices;
            row.Words = string.IsNullOrEmpty(row.Words) ? info.Words : row.Words;
        }

        /// <summary>Items by key, the first of a key kept.</summary>
        private static Dictionary<string, T> Index<T>(IEnumerable<T> items, Func<T, string> key)
        {
            var d = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                string k = key(item);
                if (k != null && !d.ContainsKey(k)) { d[k] = item; }
            }
            return d;
        }
    }
}
#endif
