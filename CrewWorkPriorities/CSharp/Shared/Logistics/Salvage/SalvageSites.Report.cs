// 2.22.7 (K3, SPEC-2.22.7 §9, §10.1-§10.3): the salvage sites' lines: the [CWP 拾回] key and detail lines on change, salvage.back,
// the round line 拾回 (App/Outcomes prints it), the stop reasons a live run reads, and self-check 拾回 (a)-(d) (DevTest calls
// SelfCheck from its jobs smoke, NOTES-K3).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (§10): the salvage sites' lines, round line and self-check.</summary>
    internal static partial class SalvageSites
    {
        /// <summary>Sites whose budget ran out this round (the round line's 預算用完).</summary>
        private static ref int budgetsOut => ref Mine.budgetsOut;

        /// <summary>
        /// Why a live salvage run on <paramref name="sub"/> must stop now (the job's Abort; null: it may go on): the switch, a
        /// known hostile (rule 4, at once), the wreck's AI or a ruin guardian alive again (rule 3), our sub moving away (rule 5).
        /// The budget only stops new runs.
        /// </summary>
        internal static string Halt(Submarine sub)
        {
            if (!Fixes.IncidentSalvageWrecks.On || !BoardJobs.On) { return "關閉"; }
            if (sub == null || sub.Removed) { return "地點沒了"; }
            if (HostileNow(sub)) { return EndCauses.Words(EndCause.SiteHostile); }
            if (!sites.TryGetValue(sub.ID, out var s)) { return null; }
            double now = GameClock.Now;
            if (s.Place == Place.Wreck && sub.WreckAI != null && sub.WreckAI.IsAlive) { return "核心還活著"; }
            if (s.Place == Place.Ruin && now - s.GuardAt < StreakGap) { return "遺跡守衛還在"; }
            var main = Submarine.MainSub;
            if (main != null && now - movedAt < 1.0 && !DockedTo(main, sub)) { return "船在移動"; }
            return null;
        }

        /// <summary>
        /// The site's state for the lines: not salvageable (<paramref name="why"/>, a detail line on change) or salvageable
        /// (null; the key line with what is there, once per change to it).
        /// </summary>
        internal static void Note(Site s, string why, List<Item> found)
        {
            string state = why ?? "";
            if (s.LastWhy == state) { return; }
            s.LastWhy = state;
            string name = $"{Kind(s.Place)} {NameOf(s.Sub)}";
            if (why != null)
            {
                Log.Detail(LogArea.Logistics, $"[CWP 拾回] {name} 不拾回：{why}");
                return;
            }
            string dead = s.Place == Place.Ruin ? "沒看到遺跡守衛" : "核心已死";
            Log.Key(LogArea.Logistics, $"[CWP 拾回] {name}（有人進去過、{dead}、{Hysteresis.SalvageClear:0} 秒內沒看到敵人）→ {WreckSalvage.Tally(found)}" +
                $"（最多 {Fixes.SalvageHands.Value:0} 人，時間 {Math.Max(0f, Fixes.SalvageTime.Value - s.BotSeconds):0}/{Fixes.SalvageTime.Value:0} 人秒）");
        }

        /// <summary>The site is done: its budget ran out, or nothing is left (salvage.back once, when anything was brought or the budget ran out).</summary>
        internal static void Finished(Site s, bool budget)
        {
            if (budget && !s.BudgetOut)
            {
                s.BudgetOut = true;
                budgetsOut++;
                Log.Key(LogArea.Logistics, $"[CWP 拾回] {Kind(s.Place)} {NameOf(s.Sub)} 拾回時間用完（{s.BotSeconds:0}/{Fixes.SalvageTime.Value:0} 人秒）：不再派人");
            }
            int total = 0;
            foreach (int n in s.Brought) { total += n; }
            if (s.BackSaid || total == 0) { return; }
            s.BackSaid = true;
            var speaker = s.LastHand != null && !s.LastHand.Removed && !s.LastHand.IsDead ? s.LastHand : null;
            if (speaker == null) { return; }
            Speech.Say(speaker, Talk.Chatter, Topic.Work,
                Lines.Get("salvage.back", "[site]能拿的都拿回來了：[summary]。", ("site", SpokenName(s.Sub)), ("summary", SpokenWords(s.Brought))), $"cwpsalvageback{s.Sub.ID}", 60f);
        }

        /// <summary>The role words' line ids (WreckSalvage's slot order: weapon, ammunition, medicine, suit, valuable, other).</summary>
        private static readonly string[] RoleLines =
        {
            "salvage.role.weapon", "salvage.role.ammo", "salvage.role.medical", "salvage.role.suit", "salvage.role.valuable", "salvage.role.other",
        };

        /// <summary>
        /// 2.22.7 review (salvage-8): the counts by role in the players' language ("weapons 2, ammunition 5"), joined the
        /// language's way (list.join); none: salvage.none.
        /// </summary>
        private static string SpokenWords(int[] counts)
        {
            string text = null;
            for (int i = 0; i < counts.Length && i < WreckSalvage.RoleCount && i < RoleLines.Length; i++)
            {
                if (counts[i] == 0) { continue; }
                string piece = $"{Lines.Get(RoleLines[i], WreckSalvage.RoleWord(i))} {counts[i]}";
                text = text == null ? piece : Lines.Get("list.join", "[a]、[b]", ("a", text), ("b", piece));
            }
            return text ?? Lines.Get("salvage.none", "沒有");
        }

        /// <summary>2.22.7 review (salvage-8): the site's name in a bot line: its own name, else the kind in the players' language.</summary>
        internal static string SpokenName(Submarine sub)
        {
            if (sub?.Info?.DisplayName?.Value is string shown && shown.Length > 0) { return shown; }
            if (sub?.Info?.Name is string name && name.Length > 0) { return name; }
            var place = Sides.PlaceOf(sub);
            return place == Place.Ruin ? Lines.Get("salvage.kind.ruin", "遺跡") : place == Place.Wreck ? Lines.Get("salvage.kind.wreck", "沉船") : Lines.Get("salvage.kind.vessel", "敵船");
        }

        /// <summary>Counts by role in words ("武器 2、彈藥 5"; roles with none left out).</summary>
        private static string Words(int[] counts)
        {
            var text = new StringBuilder();
            for (int i = 0; i < counts.Length && i < WreckSalvage.RoleCount; i++)
            {
                if (counts[i] == 0) { continue; }
                if (text.Length > 0) { text.Append('、'); }
                text.Append(WreckSalvage.RoleWord(i)).Append(' ').Append(counts[i]);
            }
            return text.Length == 0 ? "沒有" : text.ToString();
        }

        /// <summary>
        /// The round line 拾回 (§10.2; "" prints nothing): "拾回：地點 n（沉船 a、遺跡 b、敵船 c），帶回 k 件（武器…）；因敵人中止 h；預算用完 t".
        /// </summary>
        internal static string RoundLine()
        {
            int wrecks = 0, ruins = 0, aborts = WreckSalvage.Interrupted;
            var counts = new int[WreckSalvage.RoleCount];
            foreach (var s in list)
            {
                if (s.Place == Place.Ruin) { ruins++; } else { wrecks++; }
                aborts += s.Aborts;
                for (int i = 0; i < counts.Length && i < s.Brought.Length; i++) { counts[i] += s.Brought[i]; }
            }
            int vessels = WreckSalvage.VesselsSalvaged;
            int total = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                counts[i] += WreckSalvage.VesselBrought(i);
                total += counts[i];
            }
            int places = wrecks + ruins + vessels;
            if (places == 0 && total == 0) { return ""; }
            return $"拾回：地點 {places}（沉船 {wrecks}、遺跡 {ruins}、敵船 {vessels}），帶回 {total} 件（{Words(counts)}）；因敵人中止 {aborts}；預算用完 {budgetsOut}";
        }

        /// <summary>
        /// 2.22.7 K3 merge (§10.2): the RESULT fields: sites (wrecks, ruins and enemy vessels salvaged), items brought home and
        /// runs stopped by an enemy, as in <see cref="RoundLine"/>. No allocation.
        /// </summary>
        internal static (int Sites, int Items, int Aborts) Result()
        {
            int sites = WreckSalvage.VesselsSalvaged, items = 0, aborts = WreckSalvage.Interrupted;
            foreach (var s in list)
            {
                sites++;
                aborts += s.Aborts;
                foreach (int n in s.Brought) { items += n; }
            }
            for (int i = 0; i < WreckSalvage.RoleCount; i++) { items += WreckSalvage.VesselBrought(i); }
            return (sites, items, aborts);
        }

        /// <summary>
        /// Self-check 拾回 (§10.3; only failures print): (a) no salvage item on or in an outpost, station, friendly, neutral or other
        /// vessel, a player's or crew body, or illegitimate; (b) no live run on a site with a known able hostile for more than
        /// <see cref="HostileGrace"/> s; (c) no run on a site with a live wreck AI or never visited; (d) no heavy-suit carrier with a
        /// MoveItem out of our subs. <paramref name="check"/> is DevTest's Check(name, ok, detail).
        /// </summary>
        internal static void SelfCheck(Action<string, bool, string> check)
        {
            if (check == null || !Fixes.IncidentSalvageWrecks.On) { return; }
            WreckSalvage.CheckSiteRuns(check);
            double now = GameClock.Now;
            foreach (var s in list)
            {
                if (!WreckSalvage.AnyRunOn(s.Sub)) { continue; }
                bool streak = now - s.HostileAt < StreakGap && now - s.HostileSince > HostileGrace;
                check($"沿路沒有已知敵人或怪物：{NameOf(s.Sub)}", !streak, streak ? $"{s.HostileName} 已 {now - s.HostileSince:0} 秒" : "");
                bool alive = s.Place == Place.Wreck && s.Sub.WreckAI != null && s.Sub.WreckAI.IsAlive;
                check($"拾回地點的核心已死：{NameOf(s.Sub)}", !alive, "");
            }
            WreckSalvage.CheckSitesVisited(check);
        }

        /// <summary>Round start: the round line's count (the sites are forgotten by Reset).</summary>
        private static void ResetReport() => budgetsOut = 0;
    }
}
