// contract 2.22.3 C0 (SPEC-2.22.3 §3.5), frozen; owner after C0: K2. The server half of the settings sync
// through LuaCs's networking (reflection, the 2-parameter receive delegate): cwp.cfg.get and cwp.cfg.set bound at load and at
// every round start (idempotent, like ListenFabSel), state pages to the subscribers only, results to the sender. The server
// code goes under #if SERVER; the entry point is neutral so the plugin can call it on every side. Ref R31: LuaCs 1.0.125
// NetworkingService; Ref R32: Neurotrauma's NT.ConfigUpdate/NT.ConfigRequest (idea only).
// 2.22.3 K2: Ref R31 NetworkingService (server): Receive(string, NetMessageReceived) registers the id (RegisterId, then
// netReceives[id] = callback, so binding again replaces), Start(string) writes the id, SendToClient(message, connection,
// deliveryMethod) sends to one connection (null: everyone, never used here). Ref R25 GameServer.cs ConnectedClients and
// OwnerConnection, Client.cs Connection. A client without CWP never sends get, so it is never a subscriber and never sent a
// state. Also the master gate's round-start count of CWP's patched methods (§8.3 item 6), taken here because the plugin calls
// BindSettings right after the gate.
// 2.22.3 review: a get inside a client's one-a-second limit is answered once the second is over, not dropped (client-2,
// experience-11; Ref R33: CoroutineManager.cs Invoke); the server's own settingsmenu is read once, at load, so turning it
// off really takes effect at the next launch, not in the middle of the host's session (settings-2); refusals carry their
// code for the window's wording (client-1).
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>The settings sync's server side (2.22.3 §3.5): binds the receives, answers reads, takes the owner's writes.</summary>
    internal static partial class Compat
    {
        /// <summary>CWP's own patched methods right after this round's master gate (-1: not counted yet); the 設定選單 self-check.</summary>
        internal static int PatchedAtRoundStart { get; private set; } = -1;

        /// <summary>How often BindSettings ran (the first call is the load's, whose failures Bindings.SayFailures prints).</summary>
        private static int bindCalls;

        /// <summary>
        /// Binds cwp.cfg.get and cwp.cfg.set on the server (once a load and again every round start; nothing on a client or in
        /// single player), after counting CWP's patched methods for the master gate's self-check (on the authority).
        /// </summary>
        internal static void BindSettings()
        {
            bindCalls++;
            try
            {
                if (Config.IsAuthority) { PatchedAtRoundStart = Patcher.OwnPatchedMethods(); }
            }
            catch (Exception e) { ModLog.Error("Compat.BindSettings", e); }
#if SERVER
            BindSettingsServer();
#endif
        }

#if SERVER
        /// <summary>The binding report's name of the settings sync.</summary>
        private const string SyncName = "LuaCs Networking.Receive(string, NetMessageReceived) [settings]";

        /// <summary>One client that asked for the settings (sent every state from then on).</summary>
        private sealed class Subscriber
        {
            /// <summary>The client.</summary>
            public Client Client;
            /// <summary>Its schema or mod version differs: every state goes with full rows.</summary>
            public bool Full;
            /// <summary>When it last asked (one answer a second).</summary>
            public DateTime LastGet;
            /// <summary>2.22.3 review (client-2): a get came inside the second; its answer is on its way when the second is over.</summary>
            public bool Pending;
        }

        /// <summary>
        /// 2.22.3 review (settings-2): the server's own &lt;RuntimeFixes settingsmenu&gt; as it was at load (null: not read yet).
        /// The label says "next launch"; a host who turns it off from the window keeps the window until the server restarts.
        /// </summary>
        private static bool? menuAtLaunch;

        /// <summary>The server's settings window is on (its value at load).</summary>
        private static bool MenuOn => menuAtLaunch ??= Fixes.SettingsMenu.On;

        /// <summary>The clients that sent get, pruned against the connected clients at every send.</summary>
        private static readonly List<Subscriber> subscribers = new List<Subscriber>();
        /// <summary>LuaCs's networking service and its Start(string) and SendToClient(…) (null: not bound).</summary>
        private static object networking;
        /// <summary>The cached sends (found at each bind).</summary>
        private static MethodInfo startMethod, sendMethod;
        /// <summary>The bound line was printed; SettingsService.Changed is subscribed.</summary>
        private static bool syncSaid, changedHooked;
        /// <summary>A set request is being handled (a Changed in it broadcasts once, after the result); it changed something.</summary>
        private static bool inSet, dirty;
        /// <summary>Malformed request kinds already said (once each per session).</summary>
        private static readonly HashSet<string> malformedSaid = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Binds on a running server: the receives, the sends, the binding record and the line.</summary>
        private static void BindSettingsServer()
        {
            if (GameMain.NetworkMember == null || !GameMain.NetworkMember.IsServer) { return; }
            _ = MenuOn;
            string why = TryBindSettings();
            bool ok = why == null;
            Bindings.Record(SyncName, BindingKind.Reflection, "設定選單", ok, ok ? null : $"（設定同步無法綁定：{why}）→ 停用：多人遊戲的設定視窗只能看、不能改", "settings.sync");
            if (!ok)
            {
                // At load the plugin prints every failure right after (Bindings.SayFailures); at a round start, now.
                if (bindCalls > 1) { Bindings.SayFailures(); }
                return;
            }
            if (!changedHooked)
            {
                SettingsService.Changed += OnSettingsChanged;
                changedHooked = true;
            }
            if (!syncSaid)
            {
                syncSaid = true;
                Log.Detail(LogArea.Safety, "[CWP 相容] 設定同步：已綁定 cwp.cfg.get/set（LuaCs Networking）", Color.LightGreen);
            }
        }

        /// <summary>
        /// Finds LuaCs's networking (LuaCsSetup.Instance.Networking), its Start(string), SendToClient(IWriteMessage,
        /// NetworkConnection, DeliveryMethod) (or Send, the same) and the Receive(string, delegate) whose delegate takes
        /// (IReadMessage, Client), and registers both ids; null when bound, else why not.
        /// </summary>
        private static string TryBindSettings()
        {
            try
            {
                networking = LuaCsSetup.Instance?.GetType().GetProperty("Networking")?.GetValue(LuaCsSetup.Instance);
                if (networking == null) { return "LuaCsSetup.Instance.Networking 不存在"; }
                var type = networking.GetType();
                var sendArgs = new[] { typeof(IWriteMessage), typeof(NetworkConnection), typeof(DeliveryMethod) };
                startMethod = type.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(string) }, null);
                sendMethod = type.GetMethod("SendToClient", BindingFlags.Instance | BindingFlags.Public, null, sendArgs, null) ??
                    type.GetMethod("Send", BindingFlags.Instance | BindingFlags.Public, null, sendArgs, null);
                if (startMethod == null || !typeof(IWriteMessage).IsAssignableFrom(startMethod.ReturnType)) { return "找不到 Start(string)"; }
                if (sendMethod == null) { return "找不到 SendToClient(IWriteMessage, NetworkConnection, DeliveryMethod)"; }
                foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name == "Receive"))
                {
                    var p = m.GetParameters();
                    if (p.Length != 2 || p[0].ParameterType != typeof(string) || !typeof(Delegate).IsAssignableFrom(p[1].ParameterType)) { continue; }
                    var invoke = p[1].ParameterType.GetMethod("Invoke")?.GetParameters();
                    if (invoke == null || invoke.Length != 2 || invoke[0].ParameterType != typeof(IReadMessage) || invoke[1].ParameterType != typeof(Client)) { continue; }
                    var flags = BindingFlags.Static | BindingFlags.NonPublic;
                    m.Invoke(networking, new object[] { SettingsWire.Get, Delegate.CreateDelegate(p[1].ParameterType, typeof(Compat).GetMethod(nameof(OnSettingsGet), flags)) });
                    m.Invoke(networking, new object[] { SettingsWire.Set, Delegate.CreateDelegate(p[1].ParameterType, typeof(Compat).GetMethod(nameof(OnSettingsSet), flags)) });
                    m.Invoke(networking, new object[] { SettingsWire.Language, Delegate.CreateDelegate(p[1].ParameterType, typeof(Compat).GetMethod(nameof(OnLanguage), flags)) });
                    BindCargo(m, p[1].ParameterType);
                    return null;
                }
                return "找不到 Receive(string, (IReadMessage, Client) 委派)";
            }
            catch (Exception e)
            {
                networking = null;
                return (e.InnerException ?? e).Message;
            }
        }

        /// <summary>A client's get: it becomes a subscriber and is sent the full state (its first contact).</summary>
        private static void OnSettingsGet(IReadMessage message, Client client)
        {
            try
            {
                if (client == null) { return; }
                string header = ReadText(message);
                var sub = Subscribe(client);
                bool known = SettingsWire.TryDecodeGet(header, out string schema, out string mod);
                if (!known) { SayMalformed("讀取", client); }
                sub.Full = !known || schema != Schema.Version || mod != Config.ModVersion;
                var now = DateTime.UtcNow;
                double since = (now - sub.LastGet).TotalSeconds;
                if (since < 1)
                {
                    // 2.22.3 review (client-2): still at most one answer a second per client, but a get inside the second is
                    // answered when it is over (the window waits for it), never dropped.
                    if (!sub.Pending)
                    {
                        sub.Pending = true;
                        CoroutineManager.Invoke(() => AnswerLate(sub), (float)Math.Max(0.05, 1.0 - since));
                    }
                    return;
                }
                Answer(sub, now);
            }
            catch (Exception e) { ModLog.Error("Compat.OnSettingsGet", e); }
        }

        /// <summary>2.24.0: a player's client says which language he reads (App/Wiring.cs: PlayerLanguages.FromClient).</summary>
        internal static Action<Client, string> LanguageTold;

        /// <summary>The receive of cwp.lang.</summary>
        private static void OnLanguage(IReadMessage message, Client client)
        {
            try { if (client != null) { LanguageTold?.Invoke(client, ReadText(message)); } }
            catch (Exception e) { ModLog.Error("Compat.OnLanguage", e); }
        }

        /// <summary>Tells a player's client the language he chose in the chat; only to one that told us its own (it has CWP).</summary>
        internal static void SendLanguage(Client client, string word)
        {
            try { Send(client, SettingsWire.Language, word, ""); }
            catch (Exception e) { ModLog.Error("Compat.SendLanguage", e); }
        }

        /// <summary>A get's answer: the full state to that client (its first contact, or it asked again).</summary>
        private static void Answer(Subscriber sub, DateTime now)
        {
            sub.LastGet = now;
            sub.Pending = false;
            SendState(sub, SettingsService.State(false), full: true);
        }

        /// <summary>The answer of a get that came inside the second, once it is over (the client still connected).</summary>
        private static void AnswerLate(Subscriber sub)
        {
            try
            {
                sub.Pending = false;
                Prune();
                if (subscribers.Contains(sub)) { Answer(sub, DateTime.UtcNow); }
            }
            catch (Exception e) { ModLog.Error("Compat.AnswerLate", e); }
        }

        /// <summary>
        /// A client's set (§3.5): refused unless the menu is on and the sender owns the server; otherwise the service writes,
        /// the result goes to the sender, then the state to every subscriber (or to the sender alone when nothing changed).
        /// </summary>
        private static void OnSettingsSet(IReadMessage message, Client client)
        {
            try
            {
                if (client == null) { return; }
                string header = ReadText(message), body = ReadText(message);
                var sub = Subscribe(client);
                if (!SettingsWire.TryDecodeSet(header, body, out var req))
                {
                    SayMalformed("修改", client);
                    SendResult(client, new SettingsVerdict(false, SettingsService.Revision, "[CWP 設定] 看不懂這個設定請求（客戶端和伺服器的 CWP 版本不同？）", code: "malformed"), RequestIdOf(header));
                    return;
                }
                if (!MenuOn)
                {
                    SendResult(client, new SettingsVerdict(false, SettingsService.Revision, "[CWP 設定] 伺服器關閉了設定選單", code: "disabled"), req.RequestId);
                    return;
                }
                if (!SettingsAccess.MayEdit(client))
                {
                    SendResult(client, SettingsService.Refuse($"{client.Name} 不是房主，也沒有全部權限", "[CWP 設定] 只有房主和有全部權限的玩家可以修改設定", "notowner"), req.RequestId);
                    return;
                }
                string who = SettingsAccess.IsOwner(client) ? $"房主 {client.Name}" : $"管理者 {client.Name}";
                SettingsVerdict verdict;
                inSet = true;
                dirty = false;
                try
                {
                    verdict = req.Op switch
                    {
                        "apply" => SettingsService.Apply(req.Edits, req.BaseRevision, who),
                        "reset" => SettingsService.Reset(req.Arg == "*" ? null : req.Edits.Select(e => e.Key).ToList(), req.BaseRevision, who),
                        _ => SettingsService.ApplyPreset(req.Arg, req.BaseRevision, who),
                    };
                }
                finally { inSet = false; }
                SendResult(client, verdict, req.RequestId);
                if (dirty) { BroadcastSettings(); }
                else { SendState(sub, SettingsService.State(false), sub.Full); }
            }
            catch (Exception e) { ModLog.Error("Compat.OnSettingsSet", e); }
        }

        /// <summary>SettingsService.Changed (a console write, an edited file, a set): every subscriber gets the state (a set's once, after its result).</summary>
        private static void OnSettingsChanged()
        {
            if (inSet)
            {
                dirty = true;
                return;
            }
            BroadcastSettings();
        }

        /// <summary>The state to every subscriber still connected, each with its own mayEdit and reason.</summary>
        private static void BroadcastSettings()
        {
            Prune();
            if (subscribers.Count == 0 || networking == null) { return; }
            var snapshot = SettingsService.State(false);
            foreach (var sub in subscribers.ToList()) { SendState(sub, snapshot, sub.Full); }
        }

        /// <summary>
        /// The state's pages to one subscriber: mayEdit and the reason are its own ("disabled" with no rows while the server's
        /// settingsmenu is off; "noowner" on a server without an owner).
        /// </summary>
        private static void SendState(Subscriber sub, SettingsSnapshot snapshot, bool full)
        {
            bool menu = MenuOn;
            var mine = new SettingsSnapshot
            {
                SchemaVersion = snapshot.SchemaVersion, ModVersion = snapshot.ModVersion, Preset = snapshot.Preset, PresetModified = snapshot.PresetModified,
                Revision = snapshot.Revision, MayEdit = menu && SettingsAccess.MayEdit(sub.Client), Reason = menu ? SettingsAccess.Reason(sub.Client) : "disabled",
                Rows = menu ? snapshot.Rows : Array.Empty<SettingRow>(), Mods = menu ? snapshot.Mods : null,
            };
            foreach (var (header, body) in SettingsWire.EncodeState(mine, full)) { Send(sub.Client, SettingsWire.State, header, body); }
        }

        /// <summary>A write's result to its sender only.</summary>
        private static void SendResult(Client client, SettingsVerdict verdict, int requestId)
        {
            var (header, body) = SettingsWire.EncodeResult(verdict, requestId);
            Send(client, SettingsWire.Result, header, body);
        }

        /// <summary>One message (two strings) to one client, reliable (Ref R31: Start(string), SendToClient).</summary>
        private static void Send(Client client, string id, string header, string body)
        {
            if (networking == null || client?.Connection == null) { return; }
            if (!(startMethod.Invoke(networking, new object[] { id }) is IWriteMessage message)) { return; }
            message.WriteString(header ?? "");
            message.WriteString(body ?? "");
            sendMethod.Invoke(networking, new object[] { message, client.Connection, DeliveryMethod.Reliable });
        }

        /// <summary>The subscriber of a client (made when it is new).</summary>
        private static Subscriber Subscribe(Client client)
        {
            Prune();
            var sub = subscribers.FirstOrDefault(s => s.Client == client);
            if (sub == null)
            {
                sub = new Subscriber { Client = client, Full = true, LastGet = DateTime.MinValue };
                subscribers.Add(sub);
            }
            return sub;
        }

        /// <summary>Drops subscribers no longer connected (Ref R25: GameServer.ConnectedClients).</summary>
        private static void Prune()
        {
            var live = GameMain.Server?.ConnectedClients;
            subscribers.RemoveAll(s => live == null || s.Client == null || !live.Contains(s.Client));
        }

        /// <summary>A message's next string (null when it has none or is malformed).</summary>
        private static string ReadText(IReadMessage message)
        {
            try { return message?.ReadString(); }
            catch (Exception) { return null; }
        }

        /// <summary>The request id of a set header that did not decode (its fifth field when it has one; else 0).</summary>
        private static int RequestIdOf(string header)
        {
            var h = header?.Split('|');
            return h != null && h.Length == 5 && int.TryParse(h[4], out int id) ? id : 0;
        }

        /// <summary>A malformed request of one kind, said once per session.</summary>
        private static void SayMalformed(string kind, Client client)
        {
            if (!malformedSaid.Add(kind)) { return; }
            Log.Problem(LogArea.Safety, $"[CWP 設定] 看不懂 {client?.Name ?? "?"} 送來的設定{kind}請求（格式不是 {SettingsWire.Format}？之後同類的不再說）", Color.Orange);
        }
#endif
    }
}
