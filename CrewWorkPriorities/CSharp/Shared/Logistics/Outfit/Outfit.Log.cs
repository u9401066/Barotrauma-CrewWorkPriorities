using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: Outfit's console lines, tagged [CWP 換裝]: a swap and what it brings ("X：A → B（多 N 格／防護 +p／速度 -s%／
    /// 醫療 +10；評分 a→b）"), a failure (then that item waits ten minutes), an item never considered and why (once per kind
    /// and reason a round), an item left for a crewmate (once in ten minutes per item).
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>Kinds of items already logged as never considered, with the reason.</summary>
        private static HashSet<(Identifier, string)> unfitLogged => Mine.unfitLogged;

        /// <summary>Logs the outcome of a finished swap; a failed item is skipped for a while, a changed slot holds.</summary>
        internal static void Settle(AIObjectiveManager manager, Character character, double now)
        {
            if (!states.TryGetValue(character, out var state) || state.Objective == null) { return; }
            // 2.26.2: a player holds it or has just dressed it: a change begun before that is called off, nobody's fault.
            if (manager.Objectives.Contains(state.Objective) && Armory.LeftBe(character) is string left) { Executor.Trips.Drop(manager, state.Objective, TripEnd.Preempted, left); }
            if (manager.Objectives.Contains(state.Objective)) { return; }
            var objective = state.Objective;
            var yieldTo = state.YieldTo;
            state.Objective = null;
            state.YieldTo = null;
            var target = objective.Target;
            if (character.Inventory?.GetItemInLimbSlot(objective.Slot) == target)
            {
                state.Changed[objective.Slot] = now;
                var old = objective.Old;
                if (objective.With is Character with && old != null)
                {
                    Get(with).Changed[objective.Slot] = now;
                    Log.Key(LogArea.Logistics, $"[CWP 換裝] {character.Name} 的 {old.Name} ↔ {with.Name} 的 {target.Name}（{SlotName(objective.Slot)}；{character.Name} 評分 {state.From:0.#}→{state.To:0.#}，{with.Name} 評分 {Score(with, target, Info(target)):0.#}→{Score(with, old, Info(old)):0.#}）", Color.LightGreen);
                    TellGiver(with, state.TheirGift, target, null, old);
                    if (TellGiver(character, state.Gift, old, with, target)) { return; }
                    Speech.Say(character, Talk.Chatter, Topic.Outfit, $"{with.DisplayName}，這個{old.Name}你用比較合適，跟你換。", "cwpoutfit", 120f);
                    Speech.Say(with, Talk.Chatter, Topic.Outfit, $"好啊，那我的{target.Name}給你。", "cwpoutfitswap", 120f, delay: 1.5f);
                    return;
                }
                string rest = "";
                if (old != null && !old.Removed)
                {
                    // Kept for the crewmate where he can take it, not in this bot's own backpack.
                    if (yieldTo != null && old.GetRootInventoryOwner() == character) { yieldTo = null; }
                    if (yieldTo != null) { Reserve(old, yieldTo, YieldReserve); }
                    rest = old.GetRootInventoryOwner() == character ? $"，{old.Name} 先收進背包" : $"，{old.Name} 放回櫃子";
                    if (yieldTo != null) { rest += $"，讓給 {yieldTo.Name}"; }
                }
                Log.Line($"[CWP 換裝] {character.Name}：{old?.Name ?? "（空）"} → {target.Name}（{SlotName(objective.Slot)}：{state.Detail}；評分 {state.From:0.#}→{state.To:0.#}）{rest}", Color.LightGreen);
                if (TellGiver(character, state.Gift, old, yieldTo, target)) { return; }
                Speech.Say(character, Talk.Chatter, Topic.Outfit, $"換上{target.Name}了，比原本的好用。", "cwpoutfit", 120f);
                return;
            }
            if (objective.Failure == null) { return; }
            state.Ignored[target] = now + IgnoreTime;
            Log.Detail(LogArea.Logistics, $"[CWP 換裝] {character.Name} 沒換成 {target.Name}（{objective.Failure}）→ 10 分鐘內不再試這件", Color.LightBlue);
        }

        /// <summary>Logs, once per kind and reason a round, that a better-scoring item is never put on.</summary>
        private static void NoteUnfit(Character character, Item item, string why)
        {
            if (!unfitLogged.Add((item.Prefab.Identifier, why))) { return; }
            if (unfitLogged.Count > 512) { unfitLogged.Clear(); }
            Log.Line($"[CWP 換裝] 不考慮 {item.Name}（{character.Name} 評分較高但{why}）", Color.LightBlue);
        }

        /// <summary>What the new item brings over the old one, in words: slots, protection, speed, the main skill, the rest.</summary>
        private static string Describe(Character character, Item old, Item item)
        {
            var role = RoleOf(character);
            var a = old == null ? new WearInfo() : Info(old);
            var b = Info(item);
            float SlotsOf(WearInfo i) => i.General + i.MedicalSlots * (role.Medic ? 1f : SpecialShare) + i.AmmoSlots * (role.Guard ? 2f / 3f : SpecialShare);
            float SkillOf(WearInfo i) => i.Skills.Where(s => s.skill == role.Primary).Sum(s => s.value);
            var parts = new List<string>();
            int slots = (int)MathF.Round(SlotsOf(b) - SlotsOf(a));
            if (slots != 0) { parts.Add(slots > 0 ? $"多 {slots} 格" : $"少 {-slots} 格"); }
            if (b.MedicalSlots > 0f && role.Medic) { parts.Add($"醫療格 {b.MedicalSlots:0}"); }
            float protection = b.Protection - a.Protection;
            if (MathF.Abs(protection) >= 1f) { parts.Add($"防護 {protection:+0;-0}"); }
            float walk = (b.Walk - a.Walk) * 100f;
            if (MathF.Abs(walk) >= 1f) { parts.Add($"速度 {walk:+0;-0}%"); }
            float skill = SkillOf(b) - SkillOf(a);
            if (MathF.Abs(skill) >= 1f) { parts.Add($"{role.Primary} {skill:+0;-0}"); }
            float rest = b.Extra - a.Extra + (b.Ranged - a.Ranged) * 10f + (b.Melee - a.Melee) * 5f + (b.Repair - a.Repair) * 10f + (b.Care - a.Care) * 10f;
            if (MathF.Abs(rest) >= 1f) { parts.Add($"其他效果 {rest:+0;-0}"); }
            return parts.Count == 0 ? "品質較好" : string.Join("／", parts);
        }
    }
}
