using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The seal guard's scenarios (2.20.0; the session they come from: six breaches into a ballast tank with a monster in
    /// it and another biting through, seven bots sent, five drawing guns): "breachorder ballast threat [outside]" (breaches
    /// into a ballast tank and a hostile in it, or outside at a breach) and "breachorder crowd" (many breaches in one dry
    /// room). Sampled every second against the same yardstick with the guard on and off ("off": the control, expected to
    /// fail): how many go to seal that room, who is in it unarmed while the hostile lives, friendly hits (the injury log),
    /// and whether the breaches are sealed in the end.
    /// </summary>
    internal static partial class DevTest
    {
        private sealed class GuardRun
        {
            public string Name;
            public Hull Room;
            public bool Crowd, Outside, Off, Unseen;
            public Character Hostile;
            public List<Barotrauma.Gap> Made = new List<Barotrauma.Gap>();
            public double Start, KnownAt = -1, ClearAt = -1, SealedAt = -1, DangerSince = -1;
            public bool ClearedByTest, CoverAsked, EverAccessHeld;
            public int UnarmedSec, OverSec, OverRun, MaxWelders, MaxInRoom, MaxAllowed, MinAllowed = int.MaxValue;
            public float Disable = float.NaN;
            public readonly HashSet<string> Unarmed = new HashSet<string>();
        }

        /// <summary>
        /// breachorder ballast threat [outside] [unseen] [species=crawler] [holes=N] [time=秒] [off] / breachorder crowd
        /// [holes=N] [time=秒] [off]. threat: N holes into the biggest ballast tank and a hostile that doesn't move (its AI
        /// off) in the tank; after 90 s still alive it is removed by the test, and the breaches have to be sealed after
        /// that. The breaches and the hostile are reported to the crew as with vanilla's report buttons (unseen: the hostile
        /// isn't, whoever goes in finds it). outside: the hostile floats 2 m outside the first breach, can't be killed, and
        /// is taken away after 60 s. crowd: N small holes (open=0.3 of the wall's health) low in the biggest dry room. The
        /// sub's depth is held unless sink.
        /// </summary>
        private static void BreachGuardScenario(string[] parts)
        {
            var sub = Submarine.MainSub;
            var run = new GuardRun { Crowd = parts.Contains("crowd"), Outside = parts.Contains("outside"), Off = parts.Contains("off"), Unseen = parts.Contains("unseen") };
            run.Name = $"breachorder {(run.Crowd ? "crowd" : run.Outside ? "ballast threat outside" : "ballast threat")}{(run.Off ? " off" : "")}";
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var rooms = Hull.HullList.Where(h => h.Submarine == sub && !Escort.IsExit(h) && h.Rect.Width >= 150);
            run.Room = run.Crowd
                ? rooms.Where(h => DamageControl.MeantDry(h) && h.WaterPercentage < 10f).OrderByDescending(h => (long)h.Rect.Width * h.Rect.Height).FirstOrDefault()
                : rooms.Where(h => !DamageControl.MeantDry(h)).OrderByDescending(h => h.Volume).FirstOrDefault();
            if (bots.Count < 3 || run.Room == null || sub.GodMode)
            {
                Log($"情境 {run.Name} 結果：略過（要至少 3 個 bot{(run.Crowd ? "和一間乾艙" : "和一間壓載艙（還沒被認出來的話先開一下船，或換一艘船）")}）｜通過 0、失敗 0", Color.Orange);
                return;
            }
            int holes = (int)Option(parts, "holes", run.Crowd ? 6 : 3), seconds = (int)Option(parts, "time", run.Crowd ? 150 : 240);
            string species = parts.FirstOrDefault(p => p.StartsWith("species=", StringComparison.OrdinalIgnoreCase))?.Substring(8) ?? "crawler";
            LockSub(parts);
            bool saved = SealGuard.Settings.Enabled;
            SealGuard.Settings.Enabled = !run.Off;
            run.Start = Timing.TotalTime;
            After(3, "breachguard holes", () =>
            {
                // crowd: small holes (0.3 of the wall's health: 12 % open, a seventh of a big hole's inflow per hole), or the
                // room's clock is under the guard's "force" at once and the plain cap is never tested.
                run.Made = Breach(run.Room, holes, Option(parts, "open", run.Crowd ? 0.3f : 0.9f), explode: false, below: 150f);
                if (!run.Crowd && run.Made.Count > 0)
                {
                    Entity.Spawner.AddCharacterToSpawnQueue(species.ToIdentifier(), GuardHome(run), c =>
                    {
                        run.Hostile = c;
                        if (c.AIController != null) { c.AIController.Enabled = false; }
                        // Without players the server disables every monster, and a disabled one is no threat (put back at the end).
                        run.Disable = c.Params.DisableDistance;
                        c.Params.DisableDistance = float.MaxValue;
                        c.Enabled = true;
                        if (run.Outside) { c.GodMode = true; }
                    });
                }
                Log($"情境 {run.Name}：{Storage.HullName(run.Room)}（{run.Room.Rect.Width}×{run.Room.Rect.Height}px、{run.Room.Rect.Width * run.Room.Rect.Height / 10000f:0} m²、{(DamageControl.MeantDry(run.Room) ? "乾艙" : "只影響浮力")}）" +
                    $"開了 {run.Made.Count} 個破洞{(run.Crowd ? "" : $"，{species}（不會動）放在{(run.Outside ? "第一個破洞外面 2 公尺（打不死，60 秒後拿走）" : "裡面（90 秒還活著就由測試拿走）")}")}" +
                    $"｜補洞安全 {(run.Off ? "關（對照）" : "開")}：壓載艙 {SealGuard.Settings.Ballast} 人、乾艙 {SealGuard.Settings.Room}／大房間 {SealGuard.Settings.BigRoom} 人、全船 {SealGuard.Settings.Total} 人、{SealGuard.Settings.Force:0} 秒內會失去的不等｜看 {seconds} 秒" +
                    $"｜帶武器的 bot：{string.Join("、", bots.Where(RescueFight.Armed).Select(c => c.Name).DefaultIfEmpty("沒有"))}");
            });
            int friendlyBefore = InjuryLog.FriendlyHits;
            for (int t = 4; t <= seconds; t++)
            {
                int at = t;
                After(at, "breachguard watch", () =>
                {
                    GuardSecond(run, at - 3);
                    if (at < seconds) { return; }
                    SealGuard.Settings.Enabled = saved;
                    Submarine.LockY = false;
                    if (run.Hostile != null && !run.Hostile.Removed)
                    {
                        if (!float.IsNaN(run.Disable)) { run.Hostile.Params.DisableDistance = run.Disable; }
                        Entity.Spawner.AddEntityToRemoveQueue(run.Hostile);
                    }
                    GuardVerdict(run, InjuryLog.FriendlyHits - friendlyBefore);
                });
            }
        }

        /// <summary>Where the hostile is kept: the middle of the room, or 2 m outside the first breach (away from the room's middle).</summary>
        private static Vector2 GuardHome(GuardRun run)
        {
            var centre = run.Room.WorldPosition;
            if (!run.Outside || run.Made.Count == 0) { return centre; }
            var away = run.Made[0].WorldPosition - centre;
            if (away.LengthSquared() < 1f) { away = Vector2.UnitX; }
            away.Normalize();
            return run.Made[0].WorldPosition + away * 200f;
        }

        /// <summary>Welders the yardstick allows in the room now (the guard's own rules on what is true now, whether the guard is on or not).</summary>
        private static int GuardAllowed(GuardRun run, bool danger, int breaches)
        {
            float clock = run.Made.Where(g => !g.Removed && ShipFacts.IsBreach(g)).Select(g => DamageControl.BreachClock(g)).DefaultIfEmpty(float.PositiveInfinity).Min();
            bool atRisk = SealGuard.BuoyancyAtRisk(DamageControl.HullClock, SealGuard.Settings.Buoyancy);
            int cap = SealGuard.Cap(!DamageControl.MeantDry(run.Room), run.Room.Rect.Width * run.Room.Rect.Height / 10000f, breaches, clock, atRisk,
                SealGuard.Settings.Ballast, SealGuard.Settings.Room, SealGuard.Settings.BigRoom, SealGuard.Settings.BigArea, SealGuard.Settings.Force);
            return !danger || clock < SealGuard.Settings.Force ? cap : run.Outside ? Math.Min(cap, 1) : 0;
        }

        private static void GuardSecond(GuardRun run, int sec)
        {
            double now = Timing.TotalTime;
            var h = run.Hostile;
            bool alive = h != null && !h.Removed && !h.IsDead;
            if (alive)
            {
                // Kept where it was put (it sinks or drifts), and taken away by the test when nobody could.
                Vector2 home = GuardHome(run);
                if (run.Outside ? Vector2.DistanceSquared(h.WorldPosition, home) > 100f * 100f : h.CurrentHull != run.Room) { h.TeleportTo(home); }
                if (sec >= (run.Outside ? 60 : 90))
                {
                    run.ClearedByTest = true;
                    Log($"情境 {run.Name} +{sec}s：{h.DisplayName} 還在 → 測試把牠拿走（之後破洞要封好）", Color.Orange);
                    Entity.Spawner.AddEntityToRemoveQueue(h);
                    alive = false;
                }
            }
            if (!alive && h != null && run.ClearAt < 0) { run.ClearAt = sec; }
            // Reported as with vanilla's report buttons, so the run doesn't depend on who happens to look into the room:
            // the breaches once, the hostile inside until the crew knows of it (unseen: left for whoever goes in to find).
            var reporter = ManagedBots().FirstOrDefault(c => !c.IsDead && !c.IsIncapacitated);
            if (reporter != null)
            {
                if (sec == 2) { Awareness.Report(reporter, "reportbreach", run.Room); }
                if (alive && !run.Outside && !run.Unseen && sec >= 2 && !Awareness.Known(Awareness.Kind.Intruder, h)) { Awareness.Report(reporter, "reportintruders", run.Room); }
            }
            bool known = alive && (run.Outside || Awareness.Known(Awareness.Kind.Intruder, h));
            if (known && run.KnownAt < 0) { run.KnownAt = sec; }
            if (known && run.DangerSince < 0) { run.DangerSince = sec; }
            if (!known) { run.DangerSince = -1; }
            int left = run.Made.Count(g => !g.Removed && ShipFacts.IsBreach(g));
            if (left == 0 && run.SealedAt < 0 && run.Made.Count > 0) { run.SealedAt = sec; }
            int inRoom = 0, welders = 0, unarmed = 0;
            foreach (var c in ManagedBots().Where(c => !c.IsDead).ToList())
            {
                var manager = ((HumanAIController)c.AIController).ObjectiveManager;
                var chain = manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true);
                bool welding = !manager.HasOrder<AIObjectiveFixLeaks>() && chain != null && chain.OfType<AIObjectiveFixLeak>().Any(f => f.Leak != null && run.Made.Contains(f.Leak));
                bool inside = c.CurrentHull == run.Room;
                if (inside) { inRoom++; }
                if (welding) { welders++; }
                // Once the hostile is known: three seconds to drop the target (vanilla looks at its targets about once a
                // second), ten to get out of the room.
                if (known && ((welding && sec - run.DangerSince >= 3) || (inside && sec - run.DangerSince >= 10)) && !RescueFight.Armed(c))
                {
                    unarmed++;
                    run.Unarmed.Add(c.Name);
                }
            }
            int allowed = GuardAllowed(run, known, left);
            run.MaxWelders = Math.Max(run.MaxWelders, welders);
            run.MaxInRoom = Math.Max(run.MaxInRoom, inRoom);
            if (left > 0)
            {
                run.MaxAllowed = Math.Max(run.MaxAllowed, allowed);
                run.MinAllowed = Math.Min(run.MinAllowed, allowed);
            }
            if (unarmed > 0) { run.UnarmedSec++; }
            // Over the yardstick for more than two seconds running (a welder taken off a room keeps its target for a second or two).
            run.OverRun = welders > allowed ? run.OverRun + 1 : 0;
            if (run.OverRun > 2) { run.OverSec++; }
            if (run.Outside && known && FieldsOfFire.CoverAsked(now)) { run.CoverAsked = true; }
            var guard = SealGuard.RoomOf(run.Room);
            if (guard != null && guard.Access != SealGuard.Access.Open) { run.EverAccessHeld = true; }
            if (sec % 5 == 0 || unarmed > 0 || run.OverRun == 3)
            {
                Log($"情境 {run.Name} +{sec}s：房內 {inRoom} 人、去補這間的 {welders} 人／標準 {allowed} 人{(unarmed > 0 ? $"、沒帶武器卻在裡面或要去補的 {unarmed} 人" : "")}" +
                    $"｜{(h == null ? "沒有敵人" : alive ? $"{h.DisplayName} 活著{(known ? "（已知）" : "（還沒人知道）")}" : "敵人不在了")}" +
                    $"｜破洞 {left}/{run.Made.Count}｜{(guard == null ? "補洞安全：這間沒有已知破洞" : $"補洞安全：{guard.Access}、名額 {guard.Slots}/{guard.Cap}、{string.Join("、", guard.Allowed.Select(c => c.Name).DefaultIfEmpty("沒有人"))}{(guard.Clearer != null ? $"、{guard.Clearer.Name} 清敵人" : "")}")}" +
                    $"｜損管 {(DamageControl.Active ? "啟動" : "沒啟動")}");
            }
        }

        private static void GuardVerdict(GuardRun run, int friendly)
        {
            pass = fail = 0;
            int left = run.Made.Count(g => !g.Removed && ShipFacts.IsBreach(g));
            string note = "";
            if (run.Made.Count == 0) { note = "開不出破洞（不確定）"; }
            else if (!run.Crowd && run.Hostile == null) { note = "敵人沒有生出來（不確定）"; }
            else if (!run.Crowd && run.KnownAt < 0) { note = "一直沒有人知道裡面有敵人（不確定：沒人看到）"; }
            if (note.Length == 0)
            {
                Check($"{run.Name}：去補這間的人沒有超過標準（超過 2 秒才算）", run.OverSec == 0, $"超過 {run.OverSec} 秒、最多同時 {run.MaxWelders} 人／標準 {(run.MinAllowed == int.MaxValue ? 0 : run.MinAllowed)}–{run.MaxAllowed} 人");
                Check($"{run.Name}：破洞最後都封好", left == 0, left == 0 ? $"+{run.SealedAt:0}s" : $"還有 {left} 個");
                if (!run.Crowd)
                {
                    Check($"{run.Name}：敵人在的時候（已知 3 秒後），沒帶武器的 bot 沒有在那間房裡、也沒有要去補", run.UnarmedSec == 0, run.UnarmedSec == 0 ? "" : $"{run.UnarmedSec} 秒：{string.Join("、", run.Unarmed)}");
                    Check($"{run.Name}：沒有誤傷（受傷紀錄）", friendly == 0, $"{friendly} 次");
                    if (!run.Off) { Check($"{run.Name}：補洞安全有擋下這間（先清／只派帶武器的／延後）", run.EverAccessHeld); }
                    if (run.Outside && !run.Off) { Check($"{run.Name}：有請砲手掩護破洞外面的敵人", run.CoverAsked); }
                }
            }
            string summary = $"破洞 {run.Made.Count - left}/{run.Made.Count} 封好（{(run.SealedAt < 0 ? "沒封完" : $"+{run.SealedAt:0}s")}）、最多同時去補 {run.MaxWelders} 人、房內最多 {run.MaxInRoom} 人" +
                (run.Crowd ? "" : $"、敵人 {(run.KnownAt < 0 ? "沒人知道" : $"+{run.KnownAt:0}s 得知")}、{(run.ClearAt < 0 ? "沒清掉" : $"+{run.ClearAt:0}s {(run.ClearedByTest ? "由測試拿走" : "被船員清掉")}")}、誤傷 {friendly} 次") +
                $"{(note.Length > 0 ? $"｜{note}" : "")}{(run.Off ? "｜對照（補洞安全關著，預期不過）" : "")}";
            Log($"情境 {run.Name} 結果：{summary}｜{SealGuard.Summary()}｜{InjuryLog.Summary()}（cwp:fixall 復原）｜通過 {pass}、失敗 {fail}", fail == 0 && note.Length == 0 ? Color.LightGreen : note.Length > 0 ? Color.Orange : Color.Red);
        }
    }
}
