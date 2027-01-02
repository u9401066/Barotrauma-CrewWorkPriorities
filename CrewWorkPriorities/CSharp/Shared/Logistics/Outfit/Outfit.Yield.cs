using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: who gets a good item. Before, whoever looked first took it and kept it: an assistant wore the medical
    /// backpack the medic needed. Now an item that is worth clearly more to a crewmate (another managed bot at home, the
    /// slot open to it) is left for them, and (yield="true") a bot with nothing better to do hands a worn item over: the two swap
    /// what they wear (2.26.2, Outfit.Exchange.cs), or it puts on its best other choice out of a cabinet, the worn one goes there
    /// and is kept for the crewmate a few minutes. Only when the crewmate gains clearly more than the bot loses. 2.22.0.1 (&lt;GearFixes fairyield&gt;, <see cref="Unfair"/>):
    /// on 12-17 an assistant gave its Combat Engineer suit (19.8) away for a cook's outfit (2.8) to a mechanic who then
    /// couldn't take it (firstpick kept it for the guard), so it went to the armory and the assistant died in the outfit. 2.26.2: what
    /// would be kept for a fighter once off was given to nobody (97 refusals in the owner's rounds, and the fighter never came):
    /// now a fighter it protects better is asked first, and if he gains nothing by it in peace it is free for the others.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>A crewmate who would gain clearly more from the item than this bot (<paramref name="gain"/>), or null.</summary>
        private static Character BetterFor(Item item, Character character, float gain, double now, bool task = false)
        {
            var info = Info(item);
            bool bag = info.Slot == InvSlotType.Bag;
            if (bag && (ReservedBy(item) == character || item.GetRootInventoryOwner() == character)) { return null; }
            int own = bag ? NeedOf(character, task || Departing(character)) : 0;
            foreach (var other in Character.CharacterList)
            {
                if (!Teammate(other, character)) { continue; }
                int need = 0;
                if (bag)
                {
                    bool departing = Departing(other);
                    need = NeedOf(other, departing);
                    if (need < own || !CanCollectBag(other, item, now, departing)) { continue; }
                }
                // 2.22.0.1 (fairyield): not for a crewmate who may not take it (it is kept for a fighter).
                if (KeptAgainst(item, other) != null) { continue; }
                if (Gain(other, item, info, now) is float theirs && (need > own || (theirs > gain && theirs >= gain + 2f * Settings.Margin))) { return other; }
            }
            return null;
        }

        /// <summary>Another managed bot of the team, alive, awake and at home.</summary>
        private static bool Teammate(Character other, Character character, bool walking = false) =>
            other != character && !other.Removed && !other.IsDead && !other.IsIncapacitated && other.TeamID == character.TeamID &&
            Config.IsManagedBot(other) && Loadout.AtHome(other) && other.Inventory is CharacterInventory && !other.LockHands &&
            !HasTrip(other) && !CombatGear.Busy(other) && Armory.LeftBe(other) == null && (walking || Awareness.KnowsGearNeed(character, other));

        /// <summary>
        /// What putting the item on is worth to a crewmate over what it wears there now; null if not for it (or it may not
        /// take it from where it lies; <paramref name="handed"/>: the item is to be handed over, it will lie where it may).
        /// </summary>
        private static float? Gain(Character other, Item item, WearInfo info, double now, bool handed = false)
        {
            if (other.Inventory is not CharacterInventory inv || Config.GetProfile(other) is not Profile profile || Unfit(other, info) != null) { return null; }
            var state = Get(other);
            // 2.26.2: nobody undresses for one a player holds or is dressing, nor for a slot something is already set aside for (three uniforms in ten seconds).
            if (handed && (Armory.LeftBe(other) != null || reserved.Any(r => r.Value.By == other && now < r.Value.Until && !r.Key.Removed && Info(r.Key).Slot == info.Slot))) { return null; }
            if (Holding(state, info.Slot, now) || (handed ? state.Ignored.TryGetValue(item, out double until) && now < until : !Candidate(other, item, state, now))) { return null; }
            var worn = inv.GetItemInLimbSlot(info.Slot);
            if (worn == item || Tidy.IsGiven(worn, other) || LeftAlone(other, profile, info.Slot, worn, now, out float floor) || info.Protection < floor - 0.01f || ProfilesChoice(profile, info.Slot, worn, item)) { return null; }
            float current = worn == null ? 0f : Current(other, worn);
            float gain = Score(other, item, info) - current;
            return gain > Threshold(info.Slot, current) ? gain : null;
        }

        /// <summary>
        /// Hands a worn item over: to a fighter it protects better, else to the crewmate who gains most from it, for what that one
        /// wears there or for this bot's best other choice in a cabinet, whichever suits it better; only if the crewmate gains at
        /// least twice the margin more than the bot loses. True if the trip started.
        /// </summary>
        private static bool TryYield(AIObjectiveManager manager, Character character, Profile profile, CharacterInventory inv, Dictionary<InvSlotType, float> open,
            Dictionary<InvSlotType, float> floors, State state, double now)
        {
            if (!Settings.Yield) { return false; }
            foreach (var slot in open.Keys)
            {
                var worn = inv.GetItemInLimbSlot(slot);
                if (worn == null || Tidy.IsGiven(worn, character)) { continue; }
                var info = Info(worn);
                var takers = Character.CharacterList.Where(c => Teammate(c, character))
                    .Select(c => (To: c, Gain: Gain(c, worn, info, now, handed: true) ?? 0f, Front: Fighter(c, out _) && Protects(worn, c.Inventory?.GetItemInLimbSlot(slot))))
                    .Where(t => t.Gain > 0f && t.Gain >= 2f * Settings.Margin).OrderByDescending(t => t.Front)
                    .ThenByDescending(t => slot == InvSlotType.Bag ? NeedOf(t.To, Departing(t.To)) : 0)
                    .ThenByDescending(t => t.Gain).ToList();
                if (takers.Count == 0) { continue; }
                var (alternative, score) = BestOther(character, profile, slot, worn, floors[slot], state, now);
                foreach (var (to, gain, _) in takers)
                {
                    var theirs = to.Inventory.GetItemInLimbSlot(slot);
                    // Nobody crosses the dock for a swap (who may leave the sub is the station gate's to say).
                    float swapped = HomeScope.PlaceOf(to.Submarine) == HomeScope.PlaceOf(character.Submarine) &&
                        Suits(character, profile, slot, worn, theirs, floors[slot], state, now) ? Score(character, theirs, Info(theirs)) : float.MinValue;
                    bool swap = swapped >= score;
                    var instead = swap ? theirs : alternative;
                    float left = swap ? swapped : score;
                    if (left == float.MinValue)
                    {
                        NoteUnfair(character, worn, to, theirs == null ? "沒有別的可以換" : $"{theirs.Name} 自己不合用，也沒有別的可以換", now);
                        continue;
                    }
                    if (gain - (open[slot] - left) < 2f * Settings.Margin) { continue; }
                    // 2.26.1: what it would put on instead does nearly as well for the crewmate: he takes that one himself (a guard went to change one
                    // body armour for another, 26.8 for 26.8, to hand over the first).
                    if (!swap && KeptAgainst(alternative, to) == null && Gain(to, alternative, Info(alternative), now) is float direct && direct > gain - 2f * Settings.Margin) { continue; }
                    // 2.26.0 (play 12-23): the fighter it would be kept for may be the giver itself.
                    string why = Fighter(character, out _) && Protects(worn, instead) ? "自己是前線，這件比較能擋" : Unfair(character, open[slot], left, gain, to);
                    if (why == null && swap) { why = WhyNoExchange(character, to, slot, worn, theirs); }
                    if (why != null)
                    {
                        NoteUnfair(character, worn, to, $"{why}（換成 {instead.Name}）", now);
                        continue;
                    }
                    Begin(manager, character, state, instead, slot, open[slot], left, to, swap);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A trip can outlast a need. Recheck the same donor, slot and replacement at the point of
        /// transfer. A cabinet trip is also a donation, even though the parties never meet there.
        /// </summary>
        private static bool StillFair(Character giver, Character receiver, InvSlotType slot, Item worn, Item replacement, bool swap)
        {
            double now = GameClock.Now;
            if (!EverydayAllowed || !Settings.Yield || Ownership.Dressed(giver) || Ownership.Dressed(receiver) ||
                !Teammate(receiver, giver) || Armory.LeftBe(giver) != null ||
                worn == null || worn.Removed || giver.Inventory?.GetItemInLimbSlot(slot) != worn || Tidy.IsGiven(worn, giver) ||
                replacement == null || replacement.Removed || Config.GetProfile(giver) is not Profile profile ||
                LeftAlone(giver, profile, slot, worn, now, out float floor) || !Suits(giver, profile, slot, worn, replacement, floor, Get(giver), now) ||
                Gain(receiver, worn, Info(worn), now, handed: true) is not float gain || gain < 2f * Settings.Margin) { return false; }
            if (swap ? receiver.Inventory.GetItemInLimbSlot(slot) != replacement :
                !Candidate(giver, replacement, Get(giver), now) || Claimed(replacement, giver) || WantedByOther(replacement, giver) ||
                replacement.ParentInventory is not ItemInventory box || !(box.CanBePut(worn) || Frees(box, replacement, worn))) { return false; }
            float from = Current(giver, worn), to = Score(giver, replacement, Info(replacement));
            return gain - (from - to) >= 2f * Settings.Margin && !(Fighter(giver, out _) && Protects(worn, replacement)) &&
                Unfair(giver, from, to, gain, receiver) == null;
        }

        /// <summary>The item shields its wearer clearly better in a fight than the other (firstpick's measure).</summary>
        private static bool Protects(Item item, Item other) =>
            CombatSlot(item) != InvSlotType.None && CombatProtection(item, ThreatMix.Boarders) > CombatProtection(other, ThreatMix.Boarders) + 1f;

        /// <summary>What a crewmate wears would do for this bot in the slot (the crewmate's own part is <see cref="Gain"/>'s).</summary>
        private static bool Suits(Character character, Profile profile, InvSlotType slot, Item worn, Item theirs, float floor, State state, double now) =>
            theirs != null && theirs.Condition > 0f && Info(theirs).Slot == slot && Info(theirs).Protection >= floor - 0.01f && Unfit(character, Info(theirs)) == null &&
            !(state.Ignored.TryGetValue(theirs, out double until) && now < until) && !ProfilesChoice(profile, slot, worn, theirs);

        /// <summary>A loss of at most this share of the slot's score still counts as a comparable replacement (fairyield).</summary>
        private const float FairShare = 0.25f;

        /// <summary>
        /// 2.22.0.1 (fairyield): why handing the worn item over would leave the bot much worse off (null: fair). Fair when the
        /// replacement is comparable: it loses at most twice the margin, or, for one that is no fighter, <see cref="FairShare"/> of
        /// <paramref name="from"/> (2.26.0; the share came first, and a guard gave its uniform away for 8.1 of 33.5 points);
        /// otherwise only when the bot is no fighter and the crewmate gains at least twice what the bot loses.
        /// </summary>
        private static string Unfair(Character character, float from, float to, float gain, Character other)
        {
            float loss = from - to;
            if (loss <= 2f * Settings.Margin) { return null; }
            if (Fighter(character, out _)) { return $"自己是前線，換下來少 {loss:0.0} 分"; }
            if (loss <= FairShare * System.Math.Max(from, 0f)) { return null; }
            return gain < 2f * loss ? $"{other.Name} 只多 {gain:0.0} 分，自己少 {loss:0.0} 分（{from:0.0}→{to:0.0}）" : null;
        }

        /// <summary>
        /// 2.22.0.1 (fairyield): the fighter a loose item is kept for (firstpick), when that isn't <paramref name="other"/>,
        /// who then may not take it; quiet (<see cref="KeptForFighters"/> logs and counts, this only asks).
        /// </summary>
        private static Character KeptAgainst(Item item, Character other)
        {
            if (item == null || other == null || keeping || Fighter(other, out _)) { return null; }
            double now = GameClock.Now;
            if (now - keptAt >= KeptInterval) { RefreshKept(now); }
            return kept.TryGetValue(item, out var fighter) && Awareness.KnowsGearNeed(other, fighter) ? fighter : null;
        }

        /// <summary>When each worn item was last noted as not handed over (once in ten minutes per item).</summary>
        private static Dictionary<Item, double> unfairLogged => Mine.unfairLogged;

        /// <summary>Logs that the bot keeps the item instead of handing it to <paramref name="other"/>, and why (fairyield).</summary>
        private static void NoteUnfair(Character character, Item item, Character other, string why, double now)
        {
            if (unfairLogged.TryGetValue(item, out double at) && now - at < IgnoreTime) { return; }
            if (unfairLogged.Count > 256) { unfairLogged.Clear(); }
            unfairLogged[item] = now;
            Log.Line($"[CWP 換裝] {character.Name} 不把 {item.Name} 讓給 {other.Name}：{why}（fairyield）", Microsoft.Xna.Framework.Color.LightBlue);
        }

        /// <summary>
        /// The bot's best choice for the slot besides what it wears: in a cabinet that takes the worn one in its place (2.26.2: else
        /// that ended in the giver's own backpack, where the crewmate can't take it); null if there's none it may take.
        /// </summary>
        private static (Item Item, float Score) BestOther(Character character, Profile profile, InvSlotType slot, Item worn, float floor, State state, double now)
        {
            Item best = null;
            float bestScore = float.MinValue;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item == worn) { continue; }
                var info = Info(item);
                if (info.Slot != slot || info.Protection < floor - 0.01f || !Candidate(character, item, state, now) || Unfit(character, info) != null) { continue; }
                if (item.ParentInventory is not ItemInventory box || !(box.CanBePut(worn) || Frees(box, item, worn))) { continue; }
                if (ProfilesChoice(profile, slot, worn, item) || Claimed(item, character) || WantedByOther(item, character)) { continue; }
                // 2.21.3 review fix 2: nor a fighter's first pick (firstpick, as the direct options: else the yield took it).
                if (KeptForFighters(item, character)) { continue; }
                float score = Score(character, item, info);
                if (score <= bestScore) { continue; }
                if (slot == InvSlotType.Bag && BetterFor(item, character, score - Current(character, worn), now) != null) { continue; }
                best = item;
                bestScore = score;
            }
            return (best, bestScore);
        }

        /// <summary>With the item out, its slot in the cabinet takes the other one.</summary>
        private static bool Frees(ItemInventory box, Item item, Item other)
        {
            int at = box.FindIndex(item);
            return at >= 0 && box.GetItemsAt(at).Take(2).Count() == 1 && box.Container.CanBeContained(other, at);
        }

        /// <summary>The items each bot left for a crewmate lately (so the line isn't repeated every scan).</summary>
        private static Dictionary<Item, double> leftLogged => Mine.leftLogged;

        /// <summary>Logs that the bot leaves the item for a crewmate (once in ten minutes per item).</summary>
        private static void NoteLeft(Character character, Item item, Character other, double now)
        {
            if (leftLogged.TryGetValue(item, out double at) && now - at < IgnoreTime) { return; }
            if (leftLogged.Count > 256) { leftLogged.Clear(); }
            leftLogged[item] = now;
            Log.Line($"[CWP 換裝] {character.Name} 把 {item.Name} 留給 {other.Name}（對 {other.Name} 更有用）", Microsoft.Xna.Framework.Color.LightBlue);
        }
    }
}
