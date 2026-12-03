using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Getting out of a fast-growing fire (live run 127) and the 2.18.0 review's fixes around it: the self-test's numbers
    /// (how the flames grow, the burns on the way, which pumps make a tank, the readiness throttle, air before the way
    /// out) and "escape": a bot between two flames in a room that will be ablaze within seconds.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The self-test's part (no round needed): pure functions on made-up input.</summary>
        private static void EscapeChecks()
        {
            // Vanilla's growth (FireSource.Update: +20 px/s, the left edge -10 px/s; LimitSize: within the room).
            var (l1, r1) = FireSafety.Grown(300f, 40f, 0f, 600f, 1f, 5f);
            Check("火的成長：40px、氧氣足夠、5 秒 → 左右各長 50px（250–390）", Near(l1, 250f, 0.01f) && Near(r1, 390f, 0.01f), $"{l1:0}–{r1:0}");
            var (l2, r2) = FireSafety.Grown(20f, 40f, 0f, 600f, 1f, 5f);
            Check("火的成長：左邊碰到牆後右邊每秒長 20px（0–140）", Near(l2, 0f, 0.01f) && Near(r2, 140f, 0.01f), $"{l2:0}–{r2:0}");
            var (l3, r3) = FireSafety.Grown(100f, 200f, 0f, 600f, 1f, 60f);
            Check("火的成長：不超出房間（0–600）", Near(l3, 0f, 0.01f) && Near(r3, 600f, 0.01f), $"{l3:0}–{r3:0}");
            var (l4, r4) = FireSafety.Grown(100f, 200f, 0f, 600f, FireSafety.Growth(5f), 10f);
            Check("火的成長：氧氣 5% 不再長", Near(l4, 100f, 0.01f) && Near(r4, 300f, 0.01f), $"{l4:0}–{r4:0}");
            Check("火焰範圍：100px → 100、900px → 250（上限）", Near(FireSafety.DamageRange(100f), 100f, 0.01f) && Near(FireSafety.DamageRange(900f), 250f, 0.01f));
            // Three flames in a 600 px room grow until the whole room is in reach within about 5 s (live run 127).
            float covered = -1f;
            for (float t = 0f; t <= 10f && covered < 0f; t += 0.5f)
            {
                var zones = new List<(float Lo, float Hi, float Left, float Right, FireSource Fire)>();
                foreach (float x in new[] { 100f, 300f, 500f })
                {
                    var (l, r) = FireSafety.Grown(x, 10f, 0f, 600f, 1f, t);
                    float reach = FireSafety.DamageRange(r - l);
                    zones.Add((l - reach, r + reach, l, r, null));
                }
                zones.Sort((a, b) => a.Lo.CompareTo(b.Lo));
                if (FireSafety.InReach(0f, 600f, zones) >= 599f) { covered = t; }
            }
            Check("600px 房間裡的三團小火 5 秒內燒滿整間（逃生點不能選在房間裡）", covered >= 0f && covered <= 5f, $"{covered:0.0} 秒");
            // The burns on the way: overlaps counted once, a crossing counts.
            var two = new List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> { (0f, 100f, 40f, 60f, null), (50f, 200f, 100f, 150f, null), (300f, 400f, 340f, 360f, null) };
            Check("路上在火焰範圍內的長度：重疊只算一次（0→250 是 200）", Near(FireSafety.InReach(0f, 250f, two), 200f, 0.01f), $"{FireSafety.InReach(0f, 250f, two):0}");
            Check("路上在火焰範圍內的長度：反方向一樣、在空檔裡是 0", Near(FireSafety.InReach(250f, 0f, two), 200f, 0.01f) && FireSafety.InReach(220f, 280f, two) == 0f);
            // Air before the way out only once out of the flames and with CWP not taking it to air, or drowning (2.18.0 review).
            Check("缺氧：已經離開火焰、CWP 沒帶去有空氣的地方 → 原版找安全處／面罩先", FireSafety.AirFirst(true, false, false, false));
            Check("缺氧：已經離開火焰、CWP 正帶去有空氣的房間 → 不交給原版（原版穿過火去拿面罩、在火邊來回）", !FireSafety.AirFirst(true, false, false, true));
            Check("缺氧：還在火焰裡 → 先撤離", !FireSafety.AirFirst(true, false, true, false) && !FireSafety.AirFirst(true, false, true, true));
            Check("溺水：在火焰裡、往有空氣的地方也讓原版先", FireSafety.AirFirst(true, true, true, false) && FireSafety.AirFirst(true, true, false, true) && !FireSafety.AirFirst(false, true, false, false));
            // Ballast: only a pump wired to fill its room (2.18.0 review: Dugong's bilge pumps made its dry rooms ballast).
            Check("壓載：航行台 set_targetlevel 的泵 → 壓載", DamageControl.FillsByWire(true, true, true, -40f));
            Check("壓載：水位偵測器開關、往外抽的艙底泵 → 不是壓載", !DamageControl.FillsByWire(false, true, true, -100f) && !DamageControl.FillsByWire(false, true, false, 0f));
            Check("壓載：訊號讓它開著往內灌 → 壓載；按鈕按一下（沒有訊號）→ 不是", DamageControl.FillsByWire(false, true, true, 100f) && !DamageControl.FillsByWire(false, false, true, 100f));
            // The departure checklist (2.18.0 review: an unchanged list was worked out every 5 s again after 5 minutes).
            Check("整備清單：第一次照常算", Readiness.Due(30.0, 0, double.NegativeInfinity, 0.0));
            Check("整備清單：報告後 5 分鐘內不算", !Readiness.Due(200.0, 1, 25.0, 0.0));
            Check("整備清單：清單沒變 → 60 秒後才再算（不是 5 秒）", Readiness.Due(330.0, 1, 25.0, 0.0) && !Readiness.Due(335.0, 1, 25.0, 390.0) && Readiness.Due(390.0, 1, 25.0, 390.0));
        }

        /// <summary>
        /// "escape [closed|open] [grow=px/s] [lowair] [off]" (live run 127: a fire-fighter stood 4 s between flames that set the
        /// whole 688 px room ablaze within 5 s, vanilla's go-to refusing the way through its unsafe room): the bot nearest
        /// the widest dry room alone in its middle, a flame 100 px to each side of it and one at each end, each kept at
        /// least 40 + grow × t px wide (default 20, vanilla's own growth: the room ablaze within about 5 s); kept in the middle until the flames
        /// reach it. It has to start out (before the flames get to it, or within the
        /// exposure time), never stand in the flames, head for another room (the room will be ablaze), be out within the
        /// way out plus a second, not burn below 50 % and not walk back in. A room next door that the flames reach into
        /// has to count as unsafe for a bot that isn't fighting the fire. closed / open: the room's doors shut (the way
        /// out through one) or open first. lowair: the room's oxygen kept at 20 % (2.18.0 review: vanilla's finding safety,
        /// let go first for air, fetched a mask through the flames and was turned round in them): it has to head where it
        /// can breathe without gear, and vanilla's finding safety mustn't run while CWP takes it there. off: without CWP.
        /// </summary>
        private static void EscapeScenario(string[] parts)
        {
            var bots = ManagedBots().Where(c => !c.IsIncapacitated).ToList();
            var room = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && !Escort.IsExit(h) && h.FireSources.Count == 0 && h.Rect.Width > 400)
                .OrderByDescending(h => h.Rect.Width).FirstOrDefault();
            var other = room?.ConnectedGaps.Where(g => g.IsRoomToRoom).SelectMany(g => g.linkedTo).OfType<Hull>().FirstOrDefault(h => h != room);
            if (room == null || other == null || bots.Count < 1) { Log("escape：要有夠寬、有隔壁房間的乾燥房間和至少 1 個 bot", Color.Orange); return; }
            bool off = parts.Contains("off"), lowAir = parts.Contains("lowair");
            float grow = Option(parts, "grow", 20f);
            var bot = bots.OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, room.WorldPosition)).First();
            foreach (var c in bots) { c.GodMode = false; }
            foreach (var c in bots.Where(c => c != bot && c.CurrentHull == room)) { c.TeleportTo(other.WorldPosition); }
            float mid = room.WorldRect.X + room.WorldRect.Width / 2f, y = room.WorldRect.Y - room.WorldRect.Height + 20f;
            bot.TeleportTo(new Vector2(mid, room.WorldPosition.Y));
            var doors = room.ConnectedGaps.Where(g => g.ConnectedDoor != null && !g.ConnectedDoor.IsBroken).Select(g => g.ConnectedDoor).Distinct().ToList();
            var changed = new List<(Door Door, bool Open)>();
            foreach (var d in doors.Where(d => (parts.Contains("closed") && d.IsOpen) || (parts.Contains("open") && !d.IsOpen)))
            {
                changed.Add((d, d.IsOpen));
                d.TrySetState(!d.IsOpen, isNetworkMessage: false, sendNetworkMessage: true);
            }
            if (off) { Config.Enabled = false; }
            var fires = new[] { mid - 140f, mid + 100f, room.WorldRect.X + 40f, room.WorldRect.Right - 80f }.Select(x => new FireSource(new Vector2(x, y), room)).ToList();
            var meter = new Meter();
            Log($"情境 escape（每團每秒至少長 {grow:0}px{(off ? "、off" : "")}）：{bot.Name} 在 {Storage.HullName(room)}（寬 {room.Rect.Width}px）中間，兩側 100px 和房間兩端起火 {fires.Count} 處｜" +
                $"門 {doors.Count(d => d.IsOpen)}/{doors.Count} 開" + (lowAir ? $"｜氧氣壓在 20%（{bot.Name}{(HumanAIController.HasDivingGear(bot) ? "有" : "沒有")}潛水裝備）" : ""));
            double escapeAt = -1, outAt = -1, burntAt = -1;
            Hull heading = null;
            bool headingClear = false, headingAir = false, reached = false;
            int stuck = 0, vanilla = 0;
            var path = new List<(double At, Vector2 Pos)>();
            bool done = false, reachChecked = false, reachOk = true;
            string reachNote = "沒有隔壁房間被火焰範圍伸進去（門關著或太遠）";
            for (int i = 1; i <= 100; i++)
            {
                double at = i / 4.0;
                After(at, "escape watch", () =>
                {
                    if (done) { return; }
                    double now = Timing.TotalTime;
                    foreach (var f in room.FireSources.ToList()) { f.Size = new Vector2(Math.Max(f.Size.X, Math.Min(room.Rect.Width, 40f + grow * (float)at)), f.Size.Y); }
                    if (lowAir) { room.Oxygen = Math.Min(room.Oxygen, 0.2f * room.Volume); }
                    // Vanilla's finding safety in charge while CWP takes the bot out (lowair: it went for a mask through the flames).
                    if (FireSafety.Guiding(bot) && ((HumanAIController)bot.AIController).ObjectiveManager.CurrentObjective is AIObjectiveFindSafety) { vanilla++; }
                    meter.Sample(0.25f);
                    bool exposed = FireSafety.Exposed(bot), escaping = FireSafety.Escaping(bot);
                    // Kept in the middle until the flames reach it or it is taken out (its own work could take it away first).
                    reached |= exposed || escaping;
                    if (exposed && burntAt < 0) { burntAt = at; }
                    if (!reached && Math.Abs(bot.WorldPosition.X - mid) > 30f) { bot.TeleportTo(new Vector2(mid, room.WorldPosition.Y)); }
                    if (escaping && escapeAt < 0) { escapeAt = at; }
                    if (escapeAt >= 0 && heading == null && FireSafety.EscapeOf(bot) is AIObjectiveLeaveFire leave && at - escapeAt >= 0.5)
                    {
                        heading = leave.Heading;
                        headingClear = heading != null && heading != room && heading.FireSources.Count == 0;
                        headingAir = FireSafety.Breathable((HumanAIController)bot.AIController, heading);
                    }
                    if (escapeAt >= 0 && outAt < 0 && !exposed) { outAt = at; }
                    // Standing still in the flames while being taken out (vanilla's go-to refusing the unsafe room did that).
                    if (exposed && escaping)
                    {
                        path.Add((now, bot.WorldPosition));
                        path.RemoveAll(p => now - p.At > 0.8);
                        if (path.Count >= 4 && Vector2.Distance(path[0].Pos, bot.WorldPosition) < 15f)
                        {
                            stuck++;
                            Log($"情境 escape：{bot.Name} 撤離中卻站在火裡不動（{Storage.HullName(bot.CurrentHull)}）", Color.Orange);
                            path.Clear();
                        }
                    }
                    else { path.Clear(); }
                    if (!reachChecked && at >= 3.0) { reachChecked = true; reachOk = ReachNextDoor(room, bot, out reachNote); }
                    if (i % 4 == 0 || (exposed && escaping))
                    {
                        Log($"情境 escape +{at:0.00}s：火 {room.FireSources.Sum(f => f.Size.X):0}px（{room.FireSources.Count} 團）｜{Burnt(bot, null)}｜往 {Storage.HullName(FireSafety.EscapeOf(bot)?.Heading)}");
                    }
                    bool finished = at >= 25.0 || (outAt >= 0 && at - outAt >= 10.0 && !FireSafety.Escaping(bot));
                    if (!finished) { return; }
                    done = true;
                    bool ended = !FireSafety.Escaping(bot);
                    foreach (var f in Hull.HullList.Where(h => h.Submarine == Submarine.MainSub).SelectMany(h => h.FireSources).ToList()) { f.Remove(); }
                    foreach (var (d, open) in changed) { if (!d.Item.Removed) { d.TrySetState(open, isNetworkMessage: false, sendNetworkMessage: true); } }
                    Config.Enabled = true;
                    pass = fail = 0;
                    Log($"情境 escape 結果：開始撤離 {(escapeAt < 0 ? "沒有" : $"+{escapeAt:0.00}s")}、離開火焰範圍 {(outAt < 0 ? "沒有" : $"+{outAt:0.00}s")}、往 {Storage.HullName(heading)}｜{meter.Text()}｜{FireSafety.Summary()}");
                    if (off) { return; }
                    Check($"{bot.Name} 被帶出火場", escapeAt >= 0 && outAt >= 0);
                    Check("撤離中沒有站在火裡不動（原版走路拒絕走過不安全的房間）", stuck == 0, $"{stuck} 次");
                    Check("火燒到之前就開始撤離（不先被燒 exposure 秒；容許一次重新排序）", escapeAt >= 0 && (burntAt < 0 || escapeAt <= burntAt + FireSafety.SortPeriod + 0.05),
                        $"開始撤離 +{escapeAt:0.00}s、第一次被燒 {(burntAt < 0 ? "沒有" : $"+{burntAt:0.00}s")}");
                    Check("往別的房間走（整間會燒滿，不選房間裡的點）", headingClear, Storage.HullName(heading));
                    Check("在火焰範圍內沒有多待（超時 ≤ 1 秒）", meter.Overstay <= 1f, $"{meter.Overstay:+0.0;-0.0} 秒，最長 {meter.InRangeMax:0.0} 秒");
                    Check("沒有燒到 50% 以下、安全網沒出手、撤離後沒再進去", meter.MinVitality >= 50f && meter.NetHits == 0 && meter.Reentries == 0,
                        $"最低 {meter.MinVitality:0}%、安全網 {meter.NetHits} 次、再進去 {meter.Reentries} 次");
                    Check("撤離有結束（站在範圍邊緣差一點的地方不會一直撤離）", ended);
                    Check($"火焰範圍伸進隔壁：一般 bot 算它不安全（{reachNote}）", reachOk);
                    if (lowAir)
                    {
                        Check("缺氧：往不用潛水裝備就能呼吸的地方走", headingAir, Storage.HullName(heading));
                        Check("缺氧：CWP 帶出去時原版找安全處沒有接手（它穿過火去拿面罩、在火邊來回）", vanilla == 0, $"{vanilla} 次");
                    }
                    // The hold after an escape only for an order that leads back in (2.18.0 review: following someone kept it out too).
                    var m = ((HumanAIController)bot.AIController).ObjectiveManager;
                    Check("留守只看會帶它回火場的命令：跟隨、待命不算，去某個房間算", !AIObjectiveLeaveFire.LeadsBack(new AIObjectiveGoTo(bot, bot, m) { IsFollowOrder = true }) &&
                        !AIObjectiveLeaveFire.LeadsBack(new AIObjectiveGoTo(bot, bot, m) { IsWaitOrder = true }) && AIObjectiveLeaveFire.LeadsBack(new AIObjectiveGoTo(room, bot, m)));
                    Log($"escape：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }

        /// <summary>
        /// A room next door that the flames reach into (through an open door) counts as unsafe (≤ 40) for a managed bot
        /// that isn't fighting the fire nor being taken out, nor heading for it: its errands don't lead through it (live run 127).
        /// </summary>
        private static bool ReachNextDoor(Hull room, Character escaping, out string note)
        {
            var next = room.ConnectedGaps.Where(g => g.IsRoomToRoom && g.Open > 0.75f).SelectMany(g => g.linkedTo).OfType<Hull>()
                .Where(h => h != room && FireSafety.ReachedFire(h) > 0f).Distinct().ToList();
            var judge = ManagedBots().FirstOrDefault(c => c != escaping && !FireSafety.Escaping(c) && c.CurrentHull != null && !next.Contains(c.CurrentHull) &&
                c.AIController is HumanAIController ai && !ai.ObjectiveManager.HasActiveObjective<AIObjectiveExtinguishFire>() && !ai.ObjectiveManager.HasOrder<AIObjectiveExtinguishFires>() &&
                !next.Any(h => FireSafety.HeadsFor(ai, h)));
            if (next.Count == 0 || judge == null)
            {
                note = next.Count == 0 ? "略過：沒有隔壁房間被火焰範圍伸進去（門關著或太遠）" : "略過：沒有沒在滅火的 bot";
                return true;
            }
            var safety = next.Select(h => (h, s: ((HumanAIController)judge.AIController).CalculateHullSafety(h, judge))).ToList();
            note = $"{judge.Name}：{string.Join("、", safety.Select(p => $"{Storage.HullName(p.h)} 安全 {p.s:0}"))}";
            return safety.All(p => p.s <= 40f);
        }
    }
}
