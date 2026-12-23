using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How a tidying trip ended, and what follows: put away; called away (no penalty, tried again when the bot is free);
    /// the cabinet filled up (the next answer is another one); no way to the cabinet (left out for this bot, the next one
    /// tried). Only "no cabinet at all" waits, and that is decided when the stack is chosen (Tidy.TryStart). 2.22.7: judged
    /// when the board job's run ends (Closed, with its EndCause), not by the restock pass.
    /// </summary>
    internal static partial class Tidy
    {
        /// <summary>From the restock pass: the fire watch (a tidying trip carrying a working extinguisher during a fire).</summary>
        internal static void Settle(AIObjectiveManager manager, Character character, double now)
        {
            // 2.21.1 (D-03): an extinguisher on its way to a cabinet during a fire, and the fire team's extinguisher monitor.
            try { WatchFire(manager, character, now); }
            catch (System.Exception e) { ModLog.Error("Tidy.WatchFire", e); }
        }

        /// <summary>The bot's tidying run ended (leased or legacy) with <paramref name="cause"/>: judged and logged with the real reason.</summary>
        private static void Closed(State state, Character character, EndCause cause, string why)
        {
            if (state.Objective == null || character != state.Bot) { return; }
            double now = GameClock.Now;
            var item = state.Item;
            var target = state.Target;
            state.Objective = null;
            state.Item = state.Target = null;
            if (item == null || item.Removed) { return; }
            if (item.GetRootInventoryOwner() != character)
            {
                if (cause == EndCause.Taken)
                {
                    Log.Detail(LogArea.Logistics, $"[CWP] {character.Name} 不用收 {item.Name} 了：{why}", Color.LightBlue);
                    return;
                }
                if (item.ParentInventory == null && target != null)
                {
                    // Vanilla's contain step drops what doesn't fit when it gets there (another bot filled the cabinet first).
                    Log.Key(LogArea.Logistics, $"[CWP] {character.Name} 到了 {target.Name} 放不進 {item.Name}，先放在地上（地板巡查會收）", Color.Orange);
                    return;
                }
                string where = item.Container != null ? $"放進 {item.Container.Name} @ {Storage.HullName(item.Container.CurrentHull)}" : "放下";
                Log.Detail(LogArea.Logistics, $"[CWP] {character.Name} 收好身上的雜物 {item.Name} → {where}（背包空位 {FreeSlots(character.Inventory)}）", Color.LightGreen);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, item.Container != null ? $"把{item.Name}收進{item.Container.Name}。" : $"把用不到的{item.Name}放下。", "cwptidy", 120f);
                return;
            }
            // Called away (something more urgent, the same kind of trip for something else, a crisis): not a failure.
            if ((!state.TimedOut && BoardJobs.Interrupted(cause)) || !ShipMode.Gate(ShipGate.ChoresNoBoarding))
            {
                if (now >= state.InterruptNoted + InterruptNoteInterval)
                {
                    state.InterruptNoted = now;
                    Log.Detail(LogArea.Logistics, $"[CWP] {character.Name} 收 {item.Name} 被打斷（{why}）→ 之後再收", Color.LightBlue);
                }
                return;
            }
            if (target == null)
            {
                // 2.20.6's way (<Storage homes="false">): vanilla's own search found nothing.
                state.Ignored[item] = now + FailCooldown;
                if (BoardJobs.Wave2) { FailMemory.Note(character, ItemKey(item), EndCause.Failed, now, why, (float)FailCooldown); }
                Log.Key(LogArea.Logistics, $"[CWP] {character.Name} 收不好 {item.Name}（原版的整理找不到櫃子；{why}）→ 10 分鐘內不再試", Color.Orange);
                return;
            }
            string reason;
            if (target.Removed || target.GetComponent<ItemContainer>()?.Inventory?.CanBePut(item) != true)
            {
                reason = $"{target.Name} 滿了或不見了 → 下次換別的櫃子";
            }
            else if (Vector2.Distance(character.WorldPosition, target.WorldPosition) > AtCabinet)
            {
                // FIXPLAN-1218 S7-1 (<StockFixes noplace>): stopped far away but closer than it set off: on its way (a timeout
                // behind other work, a long walk), so the cabinet stays in its answers.
                if (!Storage.GotNoCloser(character, target, state.StartGap))
                {
                    Log.Detail(LogArea.Logistics, $"[CWP] {character.Name} 收 {item.Name} 還沒走到 {target.Name}（{why}；比出發時近）→ 這個櫃子照樣可用，之後再收", Color.LightBlue);
                    return;
                }
                Storage.LeaveOut(character, target, cause, state.Started);
                reason = $"走不到 {target.Name} @ {Storage.HullName(target.CurrentHull)}（{why}）→ 這個櫃子先不用，換下一個";
            }
            else
            {
                Storage.LeaveOut(character, target, cause, state.Started);
                reason = $"到了 {target.Name} 卻放不進去（{why}）→ 這個櫃子先不用，換下一個";
            }
            Log.Key(LogArea.Logistics, $"[CWP] {character.Name} 收不好 {item.Name}（{reason}）", Color.Orange);
        }
    }
}
