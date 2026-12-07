using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A bot's light wounds against what can't wait: the diving suit in a flooding room, its damage-control duty (live runs 127, 128).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// selfcare suit|duty [off] [sink]: a bot that isn't a medic, in a dry room without diving gear, gets light cuts on
        /// four limbs (not urgent; the scenario's own holes don't blast, run 128's cut the bot to 37 %: under 50 % or urgent
        /// the run is marked not valid). suit: two holes in its own room (live run 127: the mechanic treated itself and died
        /// of the pressure; run 128: the water ran down the hatch and the crew-wide alarm never came): it should start for a
        /// suit within 2 s of the holes (its own room's clock, before the alarm) and fetch it first. duty: the most skilled
        /// electrician (run 128 took the captain, who couldn't repair the box), a hole in each of three other rooms and a dead
        /// junction box: it should do its job first, while that job ranks above its own care; and nobody in the crew may hold
        /// a device job it doesn't act on for over 5 s (run 128: the captain and a medic held the junction box). off:
        /// SelfCare's rule off, for comparison (run it right after the plain one, same round). Every half second for 90 s.
        /// The sub's depth is held unless sink. cwp:fixall puts the sub right again.
        /// </summary>
        private static void SelfCareScenario(string[] parts)
        {
            bool duty = parts.Contains("duty"), off = parts.Contains("off");
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var candidates = bots.Where(c => !c.IsMedic && !HumanAIController.HasDivingGear(c) && DamageControl.MeantDry(c.CurrentHull) &&
                c.CurrentHull.WaterPercentage < 5f && c.CurrentHull.FireSources.Count == 0).ToList();
            var made = new List<Barotrauma.Gap>();
            // suit: the first of them in a room with an outer wall (an inner room can't be breached); quiet holes (no blast).
            bool Breached(Character c)
            {
                made.AddRange(Breach(c.CurrentHull, 2, 0.9f, explode: false));
                return made.Count > 0;
            }
            var bot = duty ? candidates.OrderByDescending(c => c.GetSkillLevel("electrical".ToIdentifier())).FirstOrDefault() : candidates.FirstOrDefault(Breached);
            if (bot == null || bots.Count < 2 || !AfflictionPrefab.Prefabs.ContainsKey("lacerations".ToIdentifier()))
            {
                Log($"selfcare：要至少 2 個 bot，其中一個不是醫師、沒穿潛水裝、在乾的房間裡{(duty ? "" : "（房間要有外牆可以打破）")}", Color.Orange);
                return;
            }
            LockSub(parts);
            var ai = (HumanAIController)bot.AIController;
            var manager = ai.ObjectiveManager;
            SelfCare.TestOff = off;
            // Light cuts on four limbs (live run 127: lacerations 13 each, vitality 60 %); lighter for the duty (72 % there).
            float cut = duty ? 8f : 13f;
            foreach (var limb in new[] { LimbType.LeftArm, LimbType.RightArm, LimbType.LeftLeg, LimbType.RightLeg }) { Hurt(bot, "lacerations", cut, limb); }
            Triage.Forget(bot);
            var room = bot.CurrentHull;
            Item box = null;
            if (duty)
            {
                var rooms = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h != room && DamageControl.MeantDry(h) && h.WaterPercentage < 10f && !Escort.IsExit(h) &&
                    Vector2.Distance(h.WorldPosition, room.WorldPosition) > 600f).OrderBy(h => h.ID).Take(3).ToList();
                foreach (var h in rooms) { made.AddRange(Breach(h, 1, 0.9f, explode: false)); }
                box = Item.ItemList.FirstOrDefault(i => i.Submarine == Submarine.MainSub && i.GetComponent<PowerTransfer>() != null && i.Repairables.Any() && i.GetComponent<Reactor>() == null);
                if (box != null) { box.Condition = 0f; }
            }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(bot);
            bool invalid = vitality < 50f || Triage.Urgent(bot);
            string mode = $"selfcare {(duty ? "duty" : "suit")}{(off ? " off" : "")}";
            Log($"情境 {mode}：{bot.Name}（{bot.Info?.Job?.Prefab.Identifier}，電機 {bot.GetSkillLevel("electrical".ToIdentifier()):0}）撕裂傷 {cut:0} ×4，生命 {vitality:0}%、" +
                $"出血 {bot.Bleeding:0}、{(invalid ? "傷太重（結果不準）" : "不急")}，在 {Storage.HullName(room)}｜破洞 {made.Count}（不爆炸）{(box != null ? $"、{box.Name} 壞了" : "")}");
            float waited = 0f, onDuty = 0f;
            double suited = -1, treated = -1, ownAt = -1, alarmAt = -1, tripAt = -1;
            int suitWaits = 0;
            string lastWait = null;
            // Device and oxygen jobs a bot doesn't act on: the running stretch per (bot, device), and the worst of each.
            var dead = new Dictionary<(Character, Item), float>();
            var worst = new Dictionary<(Character, Item), (string Name, float Seconds)>();
            for (int i = 1; i <= 180; i++)
            {
                double at = i / 2.0;
                After(at, "selfcare watch", () =>
                {
                    var current = manager.CurrentObjective;
                    bool self = !bot.IsDead && current?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveRescue r && r.Target == bot) == true;
                    bool urgent = bot.IsIncapacitated || Triage.Urgent(bot);
                    bool suit = HumanAIController.HasDivingSuit(bot);
                    // Only a job that really ranks above its own care counts (run 128: an inert duty counted).
                    bool job = SelfCare.DutyAhead(manager, bot);
                    if (suit && suited < 0) { suited = at; }
                    if (self && treated < 0) { treated = at; }
                    if (ownAt < 0 && DivingGear.OwnFlood(bot)) { ownAt = at; }
                    if (alarmAt < 0 && DamageControl.SuitUp) { alarmAt = at; }
                    if (tripAt < 0 && (DivingGear.FetchingDivingGear(manager, bot) || manager.Objectives.Any(o => o is AIObjectiveFindDivingGear))) { tripAt = at; }
                    string waiting = SelfCare.Waiting(bot);
                    if (waiting == "suit" && lastWait != "suit") { suitWaits++; }
                    lastWait = waiting;
                    // Treating itself while it shouldn't: no suit yet in its flooding room, or a job to do, and not urgent.
                    if (self && !urgent && (duty ? job : !suit)) { waited += 0.5f; }
                    if (job) { onDuty += 0.5f; }
                    var now = new HashSet<(Character, Item)>();
                    foreach (var c in ManagedBots())
                    {
                        if (Dispatch.DutyOf(c, out var item) is not (Dispatch.Duty.Device or Dispatch.Duty.Air) || item == null || Dispatch.Acting(c)) { continue; }
                        var key = (c, item);
                        now.Add(key);
                        dead[key] = (dead.TryGetValue(key, out float was) ? was : 0f) + 0.5f;
                        if (dead[key] > 5f && (!worst.TryGetValue(key, out var w) || w.Seconds < dead[key])) { worst[key] = ($"{c.Name} {Dispatch.DutyName(c)}", dead[key]); }
                    }
                    foreach (var key in dead.Keys.Where(k => !now.Contains(k)).ToList()) { dead.Remove(key); }
                    if (at == 1.0 && !duty)
                    {
                        Log($"情境 {mode} +1s：房間 {Storage.HullName(room)}：水 {room.WaterPercentage:0}%｜自己的破洞 {DamageControl.Seconds(DamageControl.OwnBreachSeconds(room))}淹滿｜" +
                            $"整組乾艙 {DamageControl.Seconds(DamageControl.PoolSeconds(room))}｜全船警報 {(DamageControl.SuitUp ? "有" : "無")}");
                    }
                    if (at % 5 == 0)
                    {
                        Log($"情境 selfcare +{at:0}s：{bot.Name} 做 {Doing(bot)} p={current?.Priority:0.0}｜生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}%、出血 {bot.Bleeding:0}{(urgent ? "、急" : "")}" +
                            $"｜潛水衣 {(suit ? "有" : "沒有")}｜損管工作 {(Dispatch.DutyName(bot) is string name && name.Length > 0 ? $"{name}（{(job ? "排得上" : "排不上")}）" : "無")}｜讓路 {waiting ?? "無"}｜不該治療自己的時間 {waited:0.0} 秒");
                    }
                    if (at < 90) { return; }
                    SelfCare.TestOff = false;
                    Submarine.LockY = false;
                    string T(double t) => t < 0 ? "沒有" : $"+{t:0.0}s";
                    string got = duty ? (onDuty > 0f ? $"有排得上的損管工作 {onDuty:0} 秒" : "一直沒拿到排得上的損管工作（看不出結果）")
                        : $"{(suited >= 0 ? $"+{suited:0}s 穿上潛水衣" : "沒穿上潛水衣")}｜觸發：自己房間 {T(ownAt)}／全船警報 {T(alarmAt)}｜去拿潛水衣 {T(tripAt)}｜先穿潛水衣讓路 {suitWaits} 次";
                    string deadText = worst.Count == 0 ? "0 次" : $"{worst.Count} 次（{string.Join("、", worst.Values.Select(v => $"{v.Name} {v.Seconds:0} 秒"))}）";
                    bool valid = !invalid && (!duty || onDuty > 0f);
                    pass = fail = 0;
                    Log($"情境 {mode} 結果：{bot.Name} {(bot.IsDead ? "死亡" : "活著")}｜{got}｜不該治療自己的時間 {waited:0.0} 秒｜第一次治療自己 {T(treated)}｜分派了排不上的修理 {deadText}｜" +
                        $"{SelfCare.Summary()}｜{DivingGear.Summary()}｜{Dispatch.Summary()}{(valid ? "" : "｜結果不準（傷太重或沒有排得上的工作）")}（cwp:fixall 復原）", valid ? Color.Cyan : Color.Orange);
                    if (!valid) { return; }
                    Check($"{bot.Name} 活著", !bot.IsDead);
                    Check($"不該治療自己的時間 ≤ 1 秒{(off ? "（off：規則關掉，預期失敗）" : "")}", waited <= 1f, $"{waited:0.0} 秒");
                    if (duty) { Check("沒有人拿著排不上的修理工作超過 5 秒", worst.Count == 0, deadText); }
                    else
                    {
                        Check("45 秒內穿上潛水衣", suited >= 0 && suited <= 45, T(suited));
                        // Learning of the breach (up to 1 s), the next flood check (1 s) and this 0.5 s sampling: 3 s; the trip itself starts
                        // with the own-room trigger (the same check sets both).
                        Check("破洞後 3 秒內去拿潛水衣、自己房間觸發後 1 秒內（自己房間的時鐘，不等全船警報）", tripAt >= 0 && tripAt <= 3 && ownAt >= 0 && tripAt - ownAt <= 1,
                            $"{T(tripAt)}，自己房間 {T(ownAt)}、全船警報 {T(alarmAt)}");
                    }
                    Log($"selfcare：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }
    }
}
