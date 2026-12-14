// 2.21.3 (R2): the combat loadout's outcome monitors M-B1..M-B9 (and M-B10, scenario gaps), once a second and read-only (Outcomes.Tick calls WatchGear).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 戰備換裝 monitors (2.21.3, SPEC section 8): what the combat loadout's events say happened (a stray item, a swap from
    /// someone's inventory, diving gear involved, the armour taken off by something else, an armour worn again soon after it
    /// was taken off) and, independently, what the records and the world show (a change back overdue, a trip while engaged,
    /// one armour twice, an intruder at a fetching bot, a record's garment loose on the floor, a hostile craft close by that
    /// nobody tracks). Every line names the
    /// mechanism (戰備換裝); nothing here changes what a bot does.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The audit category of these lines (【戰備】).</summary>
        private const string GearCategory = "戰備";
        /// <summary>A change back this late after it was due is an anomaly (M-B1).</summary>
        private const double GearOverdue = 120.0;
        /// <summary>An armour worn again by the same bot this soon after its change back is a ping-pong (M-B9).</summary>
        private const double GearRewornWindow = 1800.0;

        /// <summary>The armour each bot took off at a change back, and when (M-B9).</summary>
        private static readonly Dictionary<Item, (Character Bot, double At)> gearOff = new Dictionary<Item, (Character, double)>();
        /// <summary>Since when a record has looked wrong (a grace of 2 s for the feature's own 1 Hz recheck).</summary>
        private static readonly Dictionary<(Character, InvSlotType, string), double> gearSince = new Dictionary<(Character, InvSlotType, string), double>();
        /// <summary>The combat loadout's round these memories are of.</summary>
        private static int gearRound = -1;

        /// <summary>The monitors' second: the events first, then the records and the world.</summary>
        private static void WatchGear(double now)
        {
            if (gearRound != CombatGear.Round)
            {
                gearRound = CombatGear.Round;
                gearOff.Clear();
                gearSince.Clear();
                gearBlind = default;
            }
            var events = CombatGear.TakeEvents();
            GearEvents(events, now);
            var records = CombatGear.Records.ToList();
            GearOverdueCheck(records, now);
            GearTripCheck(records, now);
            GearOwnersCheck(records, now);
            GearFloorCheck(records, now);
            GearReworn(now);
            GearBlindCraft(now);
        }

        /// <summary>A hostile craft this close (px) whose crew nobody tracks has slipped past T2 (scenario gaps, row 23).</summary>
        private const float GearBlindRange = 3000f;
        /// <summary>The craft T2 can't see and since when (scenario gaps).</summary>
        private static (Submarine Sub, double Since, bool Noted) gearBlind;

        /// <summary>
        /// Scenario gaps (row 23, T2's premise): a craft within 30 m of our hull (or docked) with hostile humans aboard, none of
        /// them tracked by the crew, for 10 s: the approach trigger can't fire for it (no armour before the boarding). Counted
        /// "敵船沒被追蹤到" and noted once per craft.
        /// </summary>
        private static void GearBlindCraft(double now)
        {
            if (!Fixes.GearCombat.On || !Fixes.GearApproach.On) { gearBlind = default; return; }
            var sub = Gunnery.UnknownHostileCraft(GearBlindRange, out int aboard);
            Audit.Watched(CombatGear.Mechanism, "M-B10 看不到的敵船", sub == null ? 0 : 1);
            if (sub == null) { gearBlind = default; return; }
            if (gearBlind.Sub != sub) { gearBlind = (sub, now, false); }
            if (gearBlind.Noted || now - gearBlind.Since < 10.0) { return; }
            gearBlind.Noted = true;
            Audit.Count(CombatGear.Mechanism, "敵船沒被追蹤到");
            Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-blind:{sub.ID}", $"敵船沒被追蹤到：{sub.Info?.Name ?? "?"} 在 30 公尺內、船上 {aboard} 個敵人都不是已知目標（接近時不會先換裝）");
        }

        /// <summary>
        /// The events: M-B3 (a stray item, counted by the snapshot), M-B6 (the armour came from someone's inventory or a player
        /// touched it lately), M-B7 (diving gear in a combat swap or change back), M-B8 (the armour taken off by something
        /// other than diving gear), and the armour a change back took off (for M-B9).
        /// </summary>
        private static void GearEvents(List<GearEvent> events, double now)
        {
            int strays = 0, worn = 0, displaced = 0, steps = 0;
            foreach (var e in events)
            {
                string who = e.Bot?.Name ?? "?";
                switch (e.Kind)
                {
                    case GearEventKind.Stray:
                        strays++;
                        Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-stray:{e.Item?.ID}:{(int)e.At}", $"換裝掉東西：{who} 的 {e.Item?.Name} → {e.Text}");
                        break;
                    case GearEventKind.Worn:
                        worn++;
                        if (e.Text != null || Ownership.PlayerTouchedWithin(e.Item, Outfit.Settings.PlayerWait))
                        {
                            Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-player:{e.Item?.ID}", $"動到玩家的東西：{who} 穿上 {e.Item?.Name}（{e.Text ?? "玩家剛碰過"}）");
                        }
                        if (DivingGear.IsDivingGear(e.Item) || DivingGear.IsDivingGear(e.Other))
                        {
                            Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-dive:{e.Bot?.ID}:{e.Slot}", $"潛水衣被換掉：{who} 穿上 {e.Item?.Name}，換下 {e.Other?.Name}");
                        }
                        if (!CombatGear.ArmourCandidate(e.Bot, out string why))
                        {
                            Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-role:{e.Bot?.ID}", $"醫官技師不換：{who} 穿上了 {e.Item?.Name}（{why}）");
                        }
                        break;
                    case GearEventKind.Step:
                        steps++;
                        if (e.Bot?.Inventory?.GetItemInLimbSlot(e.Slot) is Item now2 && DivingGear.IsDivingGear(now2))
                        {
                            Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-dive:{e.Bot?.ID}:{e.Slot}", $"潛水衣被換掉：{who} 換回時格子裡是 {now2.Name}");
                        }
                        break;
                    case GearEventKind.Restored:
                        if (e.Item != null && e.Bot != null) { gearOff[e.Item] = (e.Bot, now); }
                        break;
                    case GearEventKind.Displaced:
                        displaced++;
                        if (e.Text != null)
                        {
                            Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-taken:{e.Bot?.ID}:{e.Slot}:{(int)e.At}", $"換好的護甲被別的機制換掉：{who} 的 {e.Item?.Name}（格子裡現在是 {e.Text}）");
                        }
                        break;
                }
            }
            Audit.Watched(CombatGear.Mechanism, "M-B3 換裝掉東西", strays + worn + steps);
            Audit.Watched(CombatGear.Mechanism, "M-B6 動到玩家的東西", worn);
            Audit.Watched(CombatGear.Mechanism, "M-B7 潛水衣", worn + steps);
            Audit.Watched(CombatGear.Mechanism, "M-B8 被別的機制換掉", displaced, CombatGear.Records.Count);
        }

        /// <summary>A condition on a record that has held for 2 s (the feature rechecks once a second); false clears it.</summary>
        private static bool GearHeld(CombatGear.GearRecord r, string what, bool now, double at, double grace = 2.0)
        {
            var key = (r.Bot, r.Slot, what);
            if (!now)
            {
                gearSince.Remove(key);
                return false;
            }
            if (!gearSince.TryGetValue(key, out double since))
            {
                if (gearSince.Count > 256) { gearSince.Clear(); }
                gearSince[key] = at;
                return false;
            }
            return at - since >= grace;
        }
    }
}
