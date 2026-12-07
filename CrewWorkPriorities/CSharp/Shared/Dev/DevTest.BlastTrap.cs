using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A meltdown with the only way out of a room through the burning reactor room (live run 128, meltdown hot smallfire pin near).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// blasttrap [weak] [off]: a dry room inside the blast whose every way out of it leads through the reactor's room
        /// (K-01: the engine room and the bilge under the reactor room); the bot least fit to run the reactor there (so it
        /// isn't the reactor's hand), the others sent far away; the reactor's room set ablaze (three fires across it) and
        /// the reactor kept overheating until it blows, 60 s to its meltdown; the bot is held in its room until its blast
        /// escape starts. Live run 135 had 40 s (K-01's reactor is past saving below 32: found so at +8 s, before the
        /// trapped rule's 3 s, 8 s for the fire team, were up) and no hold (the bot, on the fire team, had walked up into the
        /// burning reactor room by then): the rule never got its turn. Passes when the bot starts out early because
        /// it is trapped ("出口要穿過火", 20 s or more left, before the reactor was found past saving), never goes back into
        /// the flames, the fire escape cuts into the blast escape at most once, the safety net isn't needed, it is alive,
        /// and when the reactor blows no wall stands between it and the bot only if it got out of the blast (crossing, or
        /// waiting at the far end of its room behind the floor: both are the design). weak: burned to about half first, so
        /// waiting is likelier than crossing; same rule. A start only once the reactor was past saving fails now (the rule
        /// had over 20 s), and is inconclusive (orange) only when that came within 12 s. The blast line gives the share of
        /// the blast that got to the bot (distance and cover). off: CWP off, for comparison (no hold). Logs a skip when the
        /// sub has no such room.
        /// </summary>
        private static void BlastTrapScenario(string[] parts)
        {
            bool weak = parts.Contains("weak"), off = parts.Contains("off");
            var reactorItem = ReactorItem();
            var reactor = reactorItem?.GetComponent<Reactor>();
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var room = reactorItem?.CurrentHull;
            if (reactor == null || room == null || bots.Count < 2 || reactor.AvailableFuel <= 1f || Submarine.MainSub.GodMode || reactorItem.Indestructible || reactorItem.InvulnerableToDamage)
            {
                Log("blasttrap：要有可以損壞、有燃料的反應爐和至少 2 個 bot", Color.Orange);
                return;
            }
            // The reactor's hand is picked by skill: the least skilled one is the one trapped.
            var bot = bots.OrderBy(c => reactor.DegreeOfSuccess(c)).First();
            float minGap = FireSafety.MinGap(bot);
            // The reactor's room and the rooms it is open to are what burns; a trapped room reaches a safe one only through them.
            var burning = new HashSet<Hull> { room };
            burning.UnionWith(room.linkedTo.OfType<Hull>());
            var hulls = Hull.HullList.Where(h => h.Submarine == room.Submarine).ToList();
            var index = hulls.Select((h, i) => (h, i)).ToDictionary(p => p.h, p => p.i);
            var edges = Barotrauma.Gap.GapList.Where(g => g.Submarine == room.Submarine && FireSafety.Passes(g, minGap)).Select(g => g.linkedTo.OfType<Hull>().Where(index.ContainsKey).ToList())
                .Where(l => l.Count == 2).Select(l => (index[l[0]], index[l[1]])).ToList();
            bool Safe(int i) => Meltdown.Beyond(hulls[i], reactorItem) || Meltdown.Outside(hulls[i], reactorItem);
            var clear = Meltdown.Cut(hulls.Count, edges, i => burning.Contains(hulls[i]), Safe);
            var anyway = Meltdown.Cut(hulls.Count, edges, i => false, Safe);
            float reach = Meltdown.BlastRange(reactorItem.Prefab);
            var pocket = hulls.Where((h, i) => !clear[i] && anyway[i] && !burning.Contains(h) && DamageControl.MeantDry(h) && h.WaterPercentage < 10f &&
                Vector2.Distance(h.WorldPosition, reactorItem.WorldPosition) < reach && h.Rect.Height > 150).OrderBy(h => Vector2.Distance(h.WorldPosition, reactorItem.WorldPosition)).FirstOrDefault();
            if (pocket == null)
            {
                Log($"blasttrap：{Submarine.MainSub.Info?.Name} 沒有出口只通到反應爐房的房間，略過", Color.Orange);
                return;
            }
            LockSub(parts);
            var far = Hull.HullList.Where(h => h.Submarine == room.Submarine && DamageControl.MeantDry(h) && h.FireSources.Count == 0).OrderByDescending(h => Vector2.Distance(h.WorldPosition, reactorItem.WorldPosition)).First();
            foreach (var c in bots.Where(c => c != bot)) { c.TeleportTo(far.WorldPosition); }
            bot.TeleportTo(new Vector2(pocket.WorldPosition.X, pocket.WorldRect.Y - pocket.WorldRect.Height + 60f));
            if (weak) { Hurt(bot, "burn", 45f); }
            float delay = reactor.MeltdownDelay, fireDelay = reactor.FireDelay;
            var meter = new Meter { Reactor = reactorItem, Net = true };
            int trappedBefore = Meltdown.TrappedStarts;
            if (off) { Config.Enabled = false; }
            // Held in its room (above the fire team's 59.4, below every escape) until its blast escape starts.
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            var hold = off ? null : new AIObjectiveTestGo(bot, manager, bot);
            if (hold != null) { manager.AddObjective(hold); }
            void Release()
            {
                if (hold != null) { manager.Objectives.Remove(hold); }
                hold = null;
            }
            Log($"情境 blasttrap{(weak ? " weak" : "")}{(off ? " off（對照：CWP 關）" : "")}：{bot.Name} 在 {Storage.HullName(pocket)}（離反應爐 {Vector2.Distance(bot.WorldPosition, reactorItem.WorldPosition):0}px，生命 {bot.Vitality / bot.MaxVitality * 100f:0}%）｜" +
                $"著火：{string.Join("、", burning.Select(Storage.HullName).Distinct())}｜其他人到 {Storage.HullName(far)}");
            // Kept overheating (a touch's automatic control is switched off again, as meltdown pin does): it can't be saved by
            // cooling, so whether the bot leaves early depends on the trapped rule alone.
            void Overheat()
            {
                reactor.PowerOn = true;
                reactor.AutoTemp = false;
                reactor.TargetFissionRate = 100f;
                reactor.TargetTurbineOutput = 0f;
            }
            After(1, "blasttrap fire", () =>
            {
                foreach (var h in burning)
                {
                    for (int k = 1; k <= 3; k++) { new FireSource(new Vector2(h.WorldRect.X + h.WorldRect.Width * k / 4f, h.WorldRect.Y - h.WorldRect.Height + 20f), h); }
                }
                Overheat();
                reactor.Temperature = 100f;
                reactor.MeltdownDelay = 60f;
                reactor.FireDelay = 1000f;
            });
            double started = -1;
            float leftAtStart = float.NaN, cover = 1f;
            int inBlast = -1;
            bool trappedSeen = false, ended = false, doomedFirst = false;
            string way = "";
            for (int k = 4; k <= 180; k++)
            {
                double at = k / 2.0;
                After(at, "blasttrap watch", () =>
                {
                    if (ended) { return; }
                    if (reactorItem.Condition > 0f)
                    {
                        Overheat();
                        cover = Cover(bot, reactorItem);
                    }
                    meter.Sample(0.5f);
                    trappedSeen |= Meltdown.Trapped(bot.CurrentHull);
                    if (started < 0 && Meltdown.Evacuating(bot))
                    {
                        Release();
                        started = at;
                        leftAtStart = Meltdown.SecondsLeft(reactorItem);
                        doomedFirst = Meltdown.Doomed(reactorItem) && Meltdown.TrappedStarts == trappedBefore;
                    }
                    if (Meltdown.WayOf(bot) is var kind && kind != Meltdown.WayKind.None) { way = kind.ToString(); }
                    if (inBlast < 0 && reactorItem.Condition <= 0f)
                    {
                        float away = Vector2.Distance(bot.WorldPosition, reactorItem.WorldPosition);
                        inBlast = away < reach && cover >= Bare ? 1 : 0;
                        Log($"情境 blasttrap +{at:0}s：爆炸，{bot.Name} 離反應爐 {away:0}px（{Storage.HullName(bot.CurrentHull)}，遮蔽 ×{cover:0.###}，{way}）｜" +
                            $"到它身上的爆炸約 {BlastShare(away, reach, cover) * 100f:0}%（原版照距離遞減：範圍 {reach:0}px 邊上是 0）");
                    }
                    if (at % 5 == 0) { Log($"情境 blasttrap +{at:0}s：{bot.Name} 做 {Doing(bot)} {bot.Vitality / bot.MaxVitality * 100f:0}%@{Storage.HullName(bot.CurrentHull)}｜熔毀還有 {Meltdown.SecondsLeft(reactorItem):0} 秒｜困住 {(Meltdown.Trapped(bot.CurrentHull) ? "是" : "否")}｜撤離方式 {Meltdown.WayOf(bot)}"); }
                    // Until the blast (or 90 s).
                    if (inBlast < 0 && at < 90) { return; }
                    ended = true;
                    Release();
                    reactor.MeltdownDelay = delay;
                    reactor.FireDelay = fireDelay;
                    Config.Enabled = true;
                    Submarine.LockY = false;
                    bool alive = !bot.IsDead;
                    bool early = started >= 0 && leftAtStart >= 20f && Meltdown.TrappedStarts > trappedBefore && !doomedFirst;
                    bool pass = alive && early && inBlast == 0 && meter.Reentries == 0 && meter.BlastFlips <= 1 && meter.NetHits == 0;
                    // Past saving within 12 s: the trapped rule (3 s, the fire team 8 s, of nobody saving it) had no turn.
                    bool unsure = !off && !pass && doomedFirst && started < 12 && alive && inBlast == 0;
                    string how = !doomedFirst ? "困在火後先走" : started < 12 ? "先判定救不回來：困住規則沒輪到，不確定" : "先判定救不回來：困住規則有時間卻沒出手";
                    Log($"情境 blasttrap 結果：{bot.Name} {(alive ? "活著" : "死亡")}｜困住 {(trappedSeen ? "有" : "沒有")}｜撤離 {(started < 0 ? "沒有" : $"+{started:0}s（熔毀還有 {leftAtStart:0} 秒，{how}）")}｜" +
                        $"撤離方式 {(way.Length > 0 ? way : "無")}｜爆炸時 {(inBlast < 0 ? "沒爆炸" : inBlast == 0 ? "在範圍外或有牆擋" : "在範圍內、沒有牆擋")}｜{meter.Text()}｜{Meltdown.Summary()}｜{FireSafety.Summary()}" +
                        $"{(off ? "（對照，不判定）" : "")}（cwp:fixall 復原）", off ? Color.LightBlue : pass ? Color.LightGreen : unsure ? Color.Orange : Color.Red);
                });
            }
        }
    }
}
