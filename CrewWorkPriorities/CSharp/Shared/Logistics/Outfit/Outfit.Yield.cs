using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: who gets a good item. Before, whoever looked first took it and kept it: an assistant wore the medical
    /// backpack the medic needed. Now an item that is worth clearly more to a crewmate (another managed bot at home, the
    /// slot open to it) is left for them, and (yield="true") a bot with nothing better to do hands a worn item over: it puts
    /// on its best other choice, the worn one goes where that came from and is kept for the crewmate a few minutes. Only
    /// when the crewmate gains clearly more than the bot loses.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>A crewmate who would gain clearly more from the item than this bot (<paramref name="gain"/>), or null.</summary>
        private static Character BetterFor(Item item, Character character, float gain, double now)
        {
            var info = Info(item);
            foreach (var other in Character.CharacterList)
            {
                if (!Teammate(other, character)) { continue; }
                if (Gain(other, item, info, now) is float theirs && theirs >= gain + 2f * Settings.Margin) { return other; }
            }
            return null;
        }

        /// <summary>Another managed bot of the team, alive, awake and at home.</summary>
        private static bool Teammate(Character other, Character character) =>
            other != character && !other.Removed && !other.IsDead && !other.IsIncapacitated && other.TeamID == character.TeamID &&
            Config.IsManagedBot(other) && Loadout.AtHome(other);

        /// <summary>
        /// What putting the item on is worth to a crewmate over what it wears there now; null if not for it (or it may not
        /// take it from where it lies; <paramref name="handed"/>: the item is to be handed over, it will lie where it may).
        /// </summary>
        private static float? Gain(Character other, Item item, WearInfo info, double now, bool handed = false)
        {
            if (other.Inventory is not CharacterInventory inv || Config.GetProfile(other) is not Profile profile || Unfit(other, info) != null) { return null; }
            var state = Get(other);
            if (Holding(state, info.Slot, now) || (handed ? state.Ignored.TryGetValue(item, out double until) && now < until : !Candidate(other, item, state, now))) { return null; }
            var worn = inv.GetItemInLimbSlot(info.Slot);
            if (worn == item || LeftAlone(other, profile, info.Slot, worn, now, out float floor) || info.Protection < floor - 0.01f) { return null; }
            float current = worn == null ? 0f : Current(other, worn);
            float gain = Score(other, item, info) - current;
            return gain > Threshold(info.Slot, current) ? gain : null;
        }

        /// <summary>
        /// Hands a worn item over: the crewmate who gains most from it, and this bot's best other choice for the slot; only
        /// if the crewmate gains at least twice the margin more than the bot loses. True if the trip started.
        /// </summary>
        private static bool TryYield(AIObjectiveManager manager, Character character, CharacterInventory inv, Dictionary<InvSlotType, float> open,
            Dictionary<InvSlotType, float> floors, State state, double now)
        {
            if (!Settings.Yield) { return false; }
            foreach (var slot in open.Keys)
            {
                var worn = inv.GetItemInLimbSlot(slot);
                if (worn == null) { continue; }
                var info = Info(worn);
                Character to = null;
                float best = 2f * Settings.Margin;
                foreach (var other in Character.CharacterList)
                {
                    if (!Teammate(other, character) || Gain(other, worn, info, now, handed: true) is not float gain || gain < best) { continue; }
                    to = other;
                    best = gain;
                }
                if (to == null) { continue; }
                var (alternative, score) = BestOther(character, slot, worn, floors[slot], state, now);
                if (alternative == null || best - (open[slot] - score) < 2f * Settings.Margin) { continue; }
                Begin(manager, character, state, alternative, slot, open[slot], score, to);
                return true;
            }
            return false;
        }

        /// <summary>The bot's best choice for the slot besides what it wears (null if there's none it may take).</summary>
        private static (Item Item, float Score) BestOther(Character character, InvSlotType slot, Item worn, float floor, State state, double now)
        {
            Item best = null;
            float bestScore = float.MinValue;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item == worn) { continue; }
                var info = Info(item);
                if (info.Slot != slot || info.Protection < floor - 0.01f || !Candidate(character, item, state, now) || Unfit(character, info) != null) { continue; }
                if (Claimed(item, character) || WantedByOther(item, character)) { continue; }
                // 2.21.3 review fix 2: nor a fighter's first pick (firstpick, as the direct options: else the yield took it).
                if (KeptForFighters(item, character)) { continue; }
                float score = Score(character, item, info);
                if (score <= bestScore) { continue; }
                best = item;
                bestScore = score;
            }
            return (best, bestScore);
        }

        /// <summary>Reserves the handed-over item for the crewmate (after a successful swap).</summary>
        private static void HandOver(Item item, Character to)
        {
            if (item != null && !item.Removed && to != null) { Reserve(item, to, YieldReserve); }
        }

        /// <summary>The items each bot left for a crewmate lately (so the line isn't repeated every scan).</summary>
        private static readonly Dictionary<Item, double> leftLogged = new Dictionary<Item, double>();

        /// <summary>Logs that the bot leaves the item for a crewmate (once in ten minutes per item).</summary>
        private static void NoteLeft(Character character, Item item, Character other, double now)
        {
            if (leftLogged.TryGetValue(item, out double at) && now - at < IgnoreTime) { return; }
            if (leftLogged.Count > 256) { leftLogged.Clear(); }
            leftLogged[item] = now;
            DebugConsole.NewMessage($"[CWP 換裝] {character.Name} 把 {item.Name} 留給 {other.Name}（對 {other.Name} 更有用）", Microsoft.Xna.Framework.Color.LightBlue);
        }
    }
}
