using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How a tidying trip ended, and what follows: put away; called away (no penalty, tried again when the bot is free);
    /// the cabinet filled up (the next answer is another one); no way to the cabinet (left out for this bot, the next one
    /// tried). Only "no cabinet at all" waits, and that is decided when a trip starts (Tidy.TryStart).
    /// </summary>
    internal static partial class Tidy
    {
        /// <summary>Judges the bot's finished trip (from the restock pass) and logs it with the real reason.</summary>
        internal static void Settle(AIObjectiveManager manager, Character character, double now)
        {
            // 2.21.1 (D-03): an extinguisher on its way to a cabinet during a fire, and the fire team's extinguisher monitor.
            try { WatchFire(manager, character, now); }
            catch (System.Exception e) { ModLog.Error("Tidy.WatchFire", e); }
            if (!states.TryGetValue(character, out var state) || state.Objective == null) { return; }
            var objective = state.Objective;
            if (manager.Objectives.Contains(objective))
            {
                if (now - state.Started < TripTimeout) { return; }
                // Waiting behind other work all that time is being called away, not a failure of the trip.
                bool current = manager.CurrentObjective == objective;
                Managed.Drop(manager, objective, current ? ManagedEnd.TimedOut : ManagedEnd.Preempted, Storage.WhyOff(manager, objective, true, TripTimeout));
            }
            var item = state.Item;
            var target = state.Target;
            state.Objective = null;
            state.Item = state.Target = null;
            if (item == null || item.Removed) { return; }
            if (item.GetRootInventoryOwner() != character)
            {
                if (item.ParentInventory == null && target != null)
                {
                    // Vanilla's contain step drops what doesn't fit when it gets there (another bot filled the cabinet first).
                    DebugConsole.NewMessage($"[CWP] {character.Name} 到了 {target.Name} 放不進 {item.Name}，先放在地上（地板巡查會收）", Color.Orange);
                    return;
                }
                string where = item.Container != null ? $"放進 {item.Container.Name} @ {Storage.HullName(item.Container.CurrentHull)}" : "放下";
                DebugConsole.NewMessage($"[CWP] {character.Name} 收好身上的雜物 {item.Name} → {where}（背包空位 {FreeSlots(character.Inventory)}）", Color.LightGreen);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, item.Container != null ? $"把{item.Name}收進{item.Container.Name}。" : $"把用不到的{item.Name}放下。", "cwptidy", 120f);
                return;
            }
            var ending = Managed.EndOf(objective, manager);
            // Called away (something more urgent, the same kind of trip for something else, a crisis): not a failure.
            if (ending?.Interrupted == true || !WorldState.Holds(Cond.Peace) || DamageControl.Active)
            {
                if (now >= state.InterruptNoted + InterruptNoteInterval)
                {
                    state.InterruptNoted = now;
                    string why = ending?.Interrupted == true ? ending.Describe() : "不是平時了";
                    DebugConsole.NewMessage($"[CWP] {character.Name} 收 {item.Name} 被打斷（{why}）→ 之後再收", Color.LightBlue);
                }
                return;
            }
            if (target == null)
            {
                // 2.20.6's way (<Storage homes="false">): vanilla's own search found nothing.
                state.Ignored[item] = now + FailCooldown;
                DebugConsole.NewMessage($"[CWP] {character.Name} 收不好 {item.Name}（原版的整理找不到櫃子；{ending?.Describe() ?? "?"}）→ 10 分鐘內不再試", Color.Orange);
                return;
            }
            string reason;
            if (target.Removed || target.GetComponent<ItemContainer>()?.Inventory?.CanBePut(item) != true)
            {
                reason = $"{target.Name} 滿了或不見了 → 下次換別的櫃子";
            }
            else if (Vector2.Distance(character.WorldPosition, target.WorldPosition) > AtCabinet)
            {
                Storage.MarkUnreachable(character, target);
                reason = $"走不到 {target.Name} @ {Storage.HullName(target.CurrentHull)}（{ending?.Describe() ?? "?"}）→ 這個櫃子先不用，換下一個";
            }
            else
            {
                Storage.MarkUnreachable(character, target);
                reason = $"到了 {target.Name} 卻放不進去（{ending?.Describe() ?? "?"}）→ 這個櫃子先不用，換下一個";
            }
            DebugConsole.NewMessage($"[CWP] {character.Name} 收不好 {item.Name}（{reason}）", Color.Orange);
        }
    }
}
