using Barotrauma;
using Barotrauma.Networking;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The cargo commands. Reading a count never grants permission to move anything.</summary>
    internal static partial class CargoSpace
    {
        /// <summary>Only Clear consents. Help includes a cargo command followed by anything unexpected.</summary>
        internal enum Intent { None, Help, Status, Clear, Skip }

        internal static string Help => Lines.Get("cargo.help", "貨架：!貨位 狀態 查空位、!貨位 清空 搬開潛水衣和砲塔彈藥箱、!貨位 略過 停止並取消預留。");

        /// <summary>Read a complete command in one language. No name, item, quantity or extra words are accepted.</summary>
        internal static Intent Read(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) { return Intent.None; }
            string line = text.Trim();
            if (line[0] != '!' && line[0] != '！') { return Intent.None; }
            int i = 1;
            while (i < line.Length && !char.IsWhiteSpace(line[i])) { i++; }
            string word = line.Substring(1, i - 1);
            if (!word.Equals("cargo", StringComparison.OrdinalIgnoreCase) && word != "貨位" && word != "货位") { return Intent.None; }
            if (line.Contains('\n') || line.Contains('\r')) { return Intent.Help; }
            string action = line.Substring(i).TrimStart();
            if (word == "貨位") { return action switch { "狀態" => Intent.Status, "清空" => Intent.Clear, "略過" => Intent.Skip, _ => Intent.Help }; }
            if (word == "货位") { return action switch { "状态" => Intent.Status, "清空" => Intent.Clear, "略过" => Intent.Skip, _ => Intent.Help }; }
            return action.ToLowerInvariant() switch { "status" => Intent.Status, "clear" => Intent.Clear, "skip" => Intent.Skip, _ => Intent.Help };
        }

        /// <summary>A server console can execute another client's line as the host. It cannot consent on the host's behalf.</summary>
        internal static string Answer(Intent intent, Character player, Client client, bool console)
        {
            if (intent == Intent.Help || intent == Intent.None) { return Help; }
            if (GameMain.NetworkMember != null && console) { return Lines.Get("decide.chat", "同意要由本人在聊天裡打，主控台分不出是誰打的。什麼都沒做。"); }
            if (!Config.IsAuthority || !Config.Enabled || !Fixes.Requests.On || !Here(player) || Compat.ClientOf(player) != client)
            {
                return Lines.Get("request.nochar", "要有角色才能叫人。");
            }
            double now = GameClock.Now;
            var s = Current(now);
            if (intent == Intent.Status)
            {
                string status = Status(s);
                return s == null ? status + " " + AtPort() : CanWork ? status : status + " " + Unavailable();
            }
            if (s == null) { return AtPort(); }
            if (!Speech.IsJob(player, "captain") && !SettingsAccess.MayEdit(client) && player != PickPlayer(aboard: true))
            {
                return Lines.Get("cargo.denied", "請船長、房主或管理員下令。他們都不在時，由船員選的那位玩家決定。");
            }
            if (intent == Intent.Skip)
            {
                s.Decided = true;
                s.Unsettled.Clear();
                s.Held = false;
                s.Deadline = 0;
                s.OrderedBy = null;
                return Lines.Get("cargo.skip", "這次停靠不再詢問，也不再騰位或預留。想改主意可以打 !貨位 清空。");
            }
            if (intent != Intent.Clear) { return Help; }
            if (!CanWork) { return Unavailable(); }
            if (s.Deadline > 0) { return Status(s); }
            if (Storage.CargoBlockers(out int free) == 0)
            {
                return s.Held ? Status(s) : Lines.Get("cargo.none", "貨架目前空 [free] 格，沒有可搬的潛水衣或砲塔彈藥箱。", ("free", free.ToString()));
            }
            s.Decided = true;
            s.OrderedBy = player;
            s.Held = true;
            s.Deadline = now + TryFor;
            return Lines.Get("cargo.start", "收到，接下來五分鐘有空的人會試著騰位，急事優先。找不到合適的櫃子就不搬。打 !貨位 狀態 查進度，!貨位 略過 取消。");
        }

        /// <summary>Report observed slots and blockers, never an estimate of how many mission crates will fit.</summary>
        private static string Status(Stay s)
        {
            int n = Storage.CargoBlockers(out int free);
            if (s?.Deadline > 0)
            {
                return Lines.Get("cargo.working", "正在騰位。貨架空 [free] 格，架上還有 [n] 件可搬的裝備。打 !貨位 略過 取消。", ("free", free.ToString()), ("n", n.ToString()));
            }
            if (s?.Held == true)
            {
                return Lines.Get("cargo.reserved", "貨架空 [free] 格，預留到離港。架上有 [n] 件可搬的裝備。打 !貨位 略過 解除預留。", ("free", free.ToString()), ("n", n.ToString()));
            }
            return Lines.Get("cargo.status", "貨架空 [free] 格，有 [n] 件可搬的裝備。目前沒有預留。", ("free", free.ToString()), ("n", n.ToString()));
        }

        private static string AtPort() => Lines.Get("cargo.port", "要停靠有商店的前哨站才能請船員騰位。");

        /// <summary>Explain the switch that prevents board work, including when it changes during the move.</summary>
        private static string Unavailable()
        {
            if (!Storage.Settings.Enabled || !Storage.Settings.Reshelve)
            {
                return Lines.Get("cargo.off", "無法騰位或預留，請先開啟「分區收納」和「歸位」。");
            }
            if (!BoardJobs.Wave2)
            {
                return Lines.Get("cargo.jobs", "無法騰位或預留，工作板必須接管第二波雜務（jobswave2）。");
            }
            return Lines.Get("cargo.disabled", "船員已停止受理玩家要求，騰位和預留已取消。");
        }
    }
}
