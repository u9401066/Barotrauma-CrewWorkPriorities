using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a combat-loadout event was (for the outcome monitors, App/Outcomes/Outcomes.Gear*.cs).</summary>
    internal enum GearEventKind
    {
        /// <summary>The armour went on.</summary>
        Worn,
        /// <summary>A step of the change back went through.</summary>
        Step,
        /// <summary>The change back is done; the armour came off.</summary>
        Restored,
        /// <summary>The armour left the slot by something else.</summary>
        Displaced,
        /// <summary>An intruder came within 300 px of the bot after its trip started.</summary>
        Met,
        /// <summary>A swap left something that was on the bot outside it (put back if it could be).</summary>
        Stray,
    }

    /// <summary>One combat-loadout event (read-only for the monitors).</summary>
    internal readonly struct GearEvent
    {
        /// <summary>What happened.</summary>
        public readonly GearEventKind Kind;
        /// <summary>Who, the slot and the item (the armour, or the stray thing).</summary>
        public readonly Character Bot;
        public readonly InvSlotType Slot;
        public readonly Item Item;
        /// <summary>The garment worn before (Worn, Restored), or null.</summary>
        public readonly Item Other;
        /// <summary>The intruder (Met), or null.</summary>
        public readonly Character Hostile;
        /// <summary>Details in words (where, what is in the slot, the estimate).</summary>
        public readonly string Text;
        /// <summary>Game seconds.</summary>
        public readonly double At;

        /// <summary>Builds an event.</summary>
        public GearEvent(GearEventKind kind, Character bot, InvSlotType slot, Item item, Item other, Character hostile, string text, double at)
        {
            Kind = kind;
            Bot = bot;
            Slot = slot;
            Item = item;
            Other = other;
            Hostile = hostile;
            Text = text;
            At = at;
        }
    }

    /// <summary>
    /// 2.21.3: the combat loadout's lines ([CWP 戰備]: every transition with its reason; a repeated refusal once per 30 s per
    /// bot), its speech (once per fight and bot: gear.suitup, gear.abort, gear.restore, gear.none), its audit counts and the
    /// round report line "戰備換裝：穿上 N、換回 M、交給平時 H、放棄 K（來不及 a、交戰 b、拿不到 c）、移位 d、未換回 r", and the
    /// events the outcome monitors read.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>The round's counts for the report line.</summary>
        private sealed class Counts
        {
            public int Worn, Restored, HandedOver, Aborted, Late, Engaged, Unreached, Displaced, Unrestored, Again, None;
            /// <summary>Records at the round's end: the armour still on / off but not put back (review fix 1: both read "還穿著").</summary>
            public int WornAtEnd, NotHomeAtEnd;
        }

        private static Counts counts = new Counts();
        /// <summary>Lines said this fight (bot, line id, fight).</summary>
        private static readonly HashSet<(Character, string, int)> said = new HashSet<(Character, string, int)>();
        /// <summary>Refusal lines per bot and text: when last printed.</summary>
        private static readonly Dictionary<(Character, string), double> refused = new Dictionary<(Character, string), double>();
        /// <summary>Events since the monitors last read them.</summary>
        private static readonly List<GearEvent> events = new List<GearEvent>();
        private const double RefusalGap = 30.0;

        private static void ResetLog()
        {
            counts = new Counts();
            said.Clear();
            refused.Clear();
            events.Clear();
        }

        /// <summary>A console line of this feature.</summary>
        private static void Log(string text, Color? color = null) => CrewWorkPriorities.Log.Line(text, color ?? Color.LightSkyBlue);

        /// <summary>A record's transition, named by bot, slot and armour, with the mechanism.</summary>
        private static void Note(GearRecord r, string text, double now) =>
            Log($"[CWP 戰備] {r.Bot?.Name} {SlotWords(r.Slot)}：{text}（{StateWords(r.State)}；機制：{Mechanism}）");

        /// <summary>A refusal for a bot (no record), at most once per 30 s per bot and text.</summary>
        private static void Note(Character bot, string text, double now)
        {
            if (refused.TryGetValue((bot, text), out double at) && now - at < RefusalGap) { return; }
            if (refused.Count > 256) { refused.Clear(); }
            refused[(bot, text)] = now;
            Log($"[CWP 戰備] {bot?.Name}：{text}（機制：{Mechanism}）", Color.LightBlue);
        }

        /// <summary>An audit count of this mechanism.</summary>
        private static void Count(string counter) => Audit.Count(Mechanism, counter);

        /// <summary>Says a line once per fight and bot (Lines: Texts/Lines/Gear.*.xml, the zh-TW text as fallback).</summary>
        private static void SayOnce(Character bot, string id, string zhTw, string item)
        {
            if (bot == null || !said.Add((bot, id, fightId))) { return; }
            if (said.Count > 512) { said.Clear(); }
            string text = Lines.Get(id, zhTw, ("item", item ?? ""));
            Speech.Say(bot, Talk.Report, id == "gear.restore" ? Topic.Outfit : Topic.Armory, text, $"cwp{id}", 60f);
        }

        /// <summary>No armour aboard is worth the trip for this bot this fight: one line, one count, said once.</summary>
        private static void NoneFor(Character f, double now)
        {
            if (said.Contains((f, "gear.none", fightId))) { return; }
            Count("沒有可用");
            counts.None++;
            Note(f, $"沒有可用的護甲（第 {fightId} 場），就這樣打", now);
            SayOnce(f, "gear.none", "沒有可用的護甲，就這樣打。", null);
        }

        /// <summary>
        /// The best armour is refused by the contact clock, the route or (scenario gaps) its dangerous room: logged once per
        /// 30 s per bot, counted once per fight ("來不及", or "不去：危險房間").
        /// </summary>
        private static void LateFor(Character f, Item item, string why, double now)
        {
            bool danger = why.StartsWith(DangerRoom);
            if (said.Add((f, danger ? "danger" : "late", fightId))) { Count(danger ? "不去：危險房間" : "來不及"); }
            Note(f, $"不去拿 {item?.Name}（{why}）", now);
        }

        /// <summary>
        /// Who most likely took the record's armour out of its slot (M-B8's "by whom", scenario gaps): diving gear, a player
        /// who touched it in the last 5 s, the character holding it now, the everyday swaps (their slot change, or their trip),
        /// else unknown (a profile's &lt;Wear&gt;, another mod or vanilla). In words, "誰：…".
        /// </summary>
        private static string DisplacedBy(GearRecord r, Item inSlot, double now)
        {
            var a = r.Armour;
            string who = DivingGear.IsDivingGear(inSlot) ? "潛水裝" :
                a != null && Ownership.PlayerTouchedWithin(a, 5.0) ? "玩家" :
                a?.GetRootInventoryOwner() is Character c && c != r.Bot ? c.Name :
                Outfit.ChangedWithin(r.Bot, r.Slot, now, 5.0) || Outfit.HasTrip(r.Bot) ? "平時換裝" : "不明（設定檔 <Wear>、其他模組或原版）";
            return $"誰：{who}";
        }

        /// <summary>An event for the monitors (kept up to 256).</summary>
        private static void Emit(GearEventKind kind, GearRecord r, Character hostile, string text)
        {
            if (events.Count > 256) { events.RemoveRange(0, 64); }
            events.Add(new GearEvent(kind, r.Bot, r.Slot, r.Armour, r.Everyday, hostile, text, Timing.TotalTime));
        }

        /// <summary>
        /// A swap left something that was on the bot outside it (Outfit's conservation snapshot, IB1); <paramref name="back"/>:
        /// it was put back. Counted and logged whatever the swap was for.
        /// </summary>
        internal static void NoteStray(Character bot, Item item, string where, bool back)
        {
            Count("換裝掉東西");
            Log($"[CWP 戰備] {bot?.Name} 換裝時 {item?.Name} 掉到 {where}{(back ? "，已放回身上" : "，放不回去")}（機制：{Mechanism}）", Color.Orange);
            if (events.Count > 256) { events.RemoveRange(0, 64); }
            events.Add(new GearEvent(GearEventKind.Stray, bot, InvSlotType.None, item, null, null, where, Timing.TotalTime));
        }

        /// <summary>The events since the last call (the monitors' once-a-second read).</summary>
        internal static List<GearEvent> TakeEvents()
        {
            var list = new List<GearEvent>(events);
            events.Clear();
            return list;
        }

        /// <summary>
        /// The round report's line (asked once at the round's end): first the records still open, one line each ("回合結束，X
        /// 還穿著 Y" only when it is in the slot, else "Y 在 where"; counted "回合結束還穿著" / "回合結束沒放回", both
        /// "回合結束未換回"; armour the everyday swaps can't see is changed back next round), then the totals. Null when nothing happened.
        /// </summary>
        private static string RoundLine()
        {
            foreach (var r in records.Values.ToList())
            {
                if (r.State is GearState.Claimed or GearState.Fetching) { continue; }
                string everyday = r.Everyday == null ? "原本沒穿" : Where(r.Everyday, r.Bot);
                bool on = r.Armour != null && r.Bot?.Inventory?.GetItemInLimbSlot(r.Slot) == r.Armour;
                string what = on ? $"還穿著 {r.Armour.Name}" : $"的 {r.Armour?.Name} 在 {Where(r.Armour, r.Bot)}（沒放回）";
                string next = on && Unseen(r) ? "；平時換裝不管這件，下回合接著換回" : "";
                Log($"[CWP 戰備] 回合結束，{r.Bot?.Name} {what}（平時的衣服在 {everyday}；{StateWords(r.State)}{next}；機制：{Mechanism}）");
                Count(on ? "回合結束還穿著" : "回合結束沒放回");
                Count("回合結束未換回");
                counts.Unrestored++;
                if (on) { counts.WornAtEnd++; } else { counts.NotHomeAtEnd++; }
            }
            var c = counts;
            if (c.Worn + c.Aborted + c.None + c.Displaced + c.Unrestored == 0) { return null; }
            string end = c.WornAtEnd + c.NotHomeAtEnd > 0 ? $"（回合結束還穿著 {c.WornAtEnd}、沒放回 {c.NotHomeAtEnd}）" : "";
            return $"戰備換裝：穿上 {c.Worn}、換回 {c.Restored}、交給平時 {c.HandedOver}、放棄 {c.Aborted}（來不及 {c.Late}、交戰 {c.Engaged}、拿不到 {c.Unreached}）、" +
                $"移位 {c.Displaced}、未換回 {c.Unrestored}{end}{(c.Again > 0 ? $"、再穿 {c.Again}" : "")}{(c.None > 0 ? $"、沒有可用 {c.None}" : "")}";
        }

        /// <summary>Where an item is, in words: removed, the floor, the bot's backpack, someone's inventory, a cabinet.</summary>
        internal static string Where(Item item, Character bot)
        {
            if (item == null || item.Removed) { return "不見了"; }
            var root = item.GetRootInventoryOwner();
            if (root == bot) { return "背包"; }
            if (root is Character c) { return $"{c.Name} 身上"; }
            if (item.ParentInventory == null) { return $"地上 @{Storage.HullName(item.CurrentHull)}"; }
            return $"{(item.ParentInventory as ItemInventory)?.Container?.Item?.Name ?? "容器"} @{Storage.HullName(item.CurrentHull ?? (root as Item)?.CurrentHull)}";
        }

        /// <summary>A step in words.</summary>
        private static string StepWords(RestoreStep step) => step switch
        {
            RestoreStep.Ra => "R-a：到櫃子換回平時的衣服，護甲放進去",
            RestoreStep.Rb => "R-b：護甲脫進它的櫃子",
            RestoreStep.Rc => "R-c：平時的衣服穿回空的格子",
            _ => "—"
        };

        /// <summary>2.22.2 (K4, ADDENDUM §23.1): the checklist's "歸還護甲 e": battle armour on or displaced, still to go back.</summary>
        internal static int Pending()
        {
            int n = 0;
            foreach (var r in records.Values)
            {
                if (r.State is GearState.Worn or GearState.Displaced or GearState.RestoreDue or GearState.Restoring or GearState.Returning) { n++; }
            }
            return n;
        }
    }
}
