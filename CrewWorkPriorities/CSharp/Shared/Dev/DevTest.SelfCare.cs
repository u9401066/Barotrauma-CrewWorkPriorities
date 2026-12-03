using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A bot's light wounds against what can't wait: the diving suit in a flooding room, its damage-control duty (live run 127).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// selfcare suit|duty [off]: a bot that isn't a medic, in a dry room without diving gear, gets light cuts on four
        /// limbs (not urgent). suit: two holes in its own room (live run 127: the mechanic treated itself and died of the
        /// pressure): it should fetch the suit first. duty: a hole in each of three other rooms and a dead junction box
        /// (damage control gives it a job; live run 127: the engineer at 72 % patched itself up instead): it should do the
        /// job first. off: SelfCare's rule off, for comparison. Every half second for 90 s: what it does, and how long it
        /// treated itself while it shouldn't have (not urgent, no suit yet / a job to do). Passes alive, at most 1 s of that,
        /// and suited within 45 s (suit) or with a job at some point (duty). cwp:fixall puts the sub right again.
        /// </summary>
        private static void SelfCareScenario(string[] parts)
        {
            bool duty = parts.Contains("duty"), off = parts.Contains("off");
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var candidates = bots.Where(c => !c.IsMedic && !HumanAIController.HasDivingGear(c) && DamageControl.MeantDry(c.CurrentHull) &&
                c.CurrentHull.WaterPercentage < 5f && c.CurrentHull.FireSources.Count == 0).ToList();
            var made = new List<Barotrauma.Gap>();
            // suit: the first of them in a room with an outer wall (an inner room can't be breached).
            bool Breached(Character c)
            {
                made.AddRange(Breach(c.CurrentHull, 2, 0.9f));
                return made.Count > 0;
            }
            var bot = duty ? candidates.FirstOrDefault() : candidates.FirstOrDefault(Breached);
            if (bot == null || bots.Count < 2 || !AfflictionPrefab.Prefabs.ContainsKey("lacerations".ToIdentifier()))
            {
                Log($"selfcare：要至少 2 個 bot，其中一個不是醫師、沒穿潛水裝、在乾的房間裡{(duty ? "" : "（房間要有外牆可以打破）")}", Color.Orange);
                return;
            }
            var ai = (HumanAIController)bot.AIController;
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
                foreach (var h in rooms) { made.AddRange(Breach(h, 1, 0.9f)); }
                box = Item.ItemList.FirstOrDefault(i => i.Submarine == Submarine.MainSub && i.GetComponent<PowerTransfer>() != null && i.Repairables.Any() && i.GetComponent<Reactor>() == null);
                if (box != null) { box.Condition = 0f; }
            }
            Log($"情境 selfcare {(duty ? "duty" : "suit")}{(off ? " off" : "")}：{bot.Name}（{bot.Info?.Job?.Prefab.Identifier}）撕裂傷 {cut:0} ×4，生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}%、" +
                $"出血 {bot.Bleeding:0}、{(Triage.Urgent(bot) ? "急（傷太重，結果不準）" : "不急")}，在 {Storage.HullName(room)}｜破洞 {made.Count}{(box != null ? $"、{box.Name} 壞了" : "")}");
            float waited = 0f, onDuty = 0f;
            double suited = -1, treated = -1;
            for (int i = 1; i <= 180; i++)
            {
                double at = i / 2.0;
                After(at, "selfcare watch", () =>
                {
                    var current = ai.ObjectiveManager.CurrentObjective;
                    bool self = !bot.IsDead && current?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveRescue r && r.Target == bot) == true;
                    bool urgent = bot.IsIncapacitated || Triage.Urgent(bot);
                    bool suit = HumanAIController.HasDivingSuit(bot);
                    bool job = Dispatch.HasDuty(bot) || (DamageControl.Active && FireFighting.IsAssigned(bot));
                    if (suit && suited < 0) { suited = at; }
                    if (self && treated < 0) { treated = at; }
                    // Treating itself while it shouldn't: no suit yet in its flooding room, or a job to do, and not urgent.
                    if (self && !urgent && (duty ? job : !suit)) { waited += 0.5f; }
                    if (job) { onDuty += 0.5f; }
                    if (at % 5 == 0)
                    {
                        Log($"情境 selfcare +{at:0}s：{bot.Name} 做 {Doing(bot)} p={current?.Priority:0.0}｜生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}%、出血 {bot.Bleeding:0}{(urgent ? "、急" : "")}" +
                            $"｜潛水衣 {(suit ? "有" : "沒有")}｜損管工作 {(Dispatch.DutyName(bot) is string name && name.Length > 0 ? name : "無")}｜讓路 {SelfCare.Waiting(bot) ?? "無"}｜不該治療自己的時間 {waited:0.0} 秒");
                    }
                    if (at < 90) { return; }
                    SelfCare.TestOff = false;
                    bool pass = !bot.IsDead && waited <= 1f && (duty ? onDuty > 0f : suited >= 0 && suited <= 45);
                    string got = duty ? (onDuty > 0f ? $"有損管工作 {onDuty:0} 秒" : "一直沒拿到損管工作（看不出結果）") : (suited >= 0 ? $"+{suited:0}s 穿上潛水衣" : "沒穿上潛水衣");
                    Log($"情境 selfcare 結果：{bot.Name} {(bot.IsDead ? "死亡" : "活著")}｜{got}｜不該治療自己的時間 {waited:0.0} 秒｜第一次治療自己 {(treated < 0 ? "沒有" : $"+{treated:0}s")}｜{SelfCare.Summary()}（cwp:fixall 復原）",
                        pass ? Color.LightGreen : Color.Red);
                });
            }
        }
    }
}
