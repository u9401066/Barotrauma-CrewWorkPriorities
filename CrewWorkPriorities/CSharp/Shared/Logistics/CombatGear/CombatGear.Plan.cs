using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.3: the triggers and the planner (SPEC section 3). T1: boarded with a known intruder inside; T2 (approach): no
    /// T1 and a hostile crew's craft closing within the window (Gunnery.HostileCraft); T3 (alarm, off by default): the
    /// battle alarm with a monster lead, security only. While one holds, once a second: the fighters (who may armour, able,
    /// at home, not fighting or busy, armed first, no order, no turret post, no damage-control duty, no suit, dry) in
    /// rank order each get at most one trip: the best-gain armour per slot that is safe to fetch before contact (the
    /// contact clock), one item per bot. The candidate list is cached for 3 s.
    /// </summary>
    internal static partial class CombatGear
    {
        /// <summary>The triggers this second.</summary>
        private static ref bool t1 => ref Mine.t1;
        private static ref bool t2 => ref Mine.t2;
        private static ref bool t3 => ref Mine.t3;
        /// <summary>Game seconds T2 and T3 last held, and any trigger.</summary>
        private static ref double lastT2 => ref Mine.lastT2;
        private static ref double lastT3 => ref Mine.lastT3;
        private static ref double lastAny => ref Mine.lastAny;
        /// <summary>The fight goes on with nobody aboard (review fix 2): why (null: it doesn't), and when it last did.</summary>
        private static ref string lingering => ref Mine.lingering;
        private static ref double lastLinger => ref Mine.lastLinger;
        /// <summary>T2's craft arrival and T3's lead arrival (s).</summary>
        private static ref float craftEta => ref Mine.craftEta;
        private static ref float alarmArrival => ref Mine.alarmArrival;
        /// <summary>T2's craft (null: none closing).</summary>
        private static ref Submarine craft => ref Mine.craft;
        /// <summary>The fight: its number (a trigger after a quiet spell starts the next) and whether one is on.</summary>
        private static ref int fightId => ref Mine.fightId;
        private static ref bool inFight => ref Mine.inFight;
        /// <summary>The candidate armour aboard by slot, and when it was listed.</summary>
        private static Dictionary<InvSlotType, List<Item>> pool => Mine.pool;
        private static ref double poolAt => ref Mine.poolAt;
        private const double PoolLife = 3.0;
        /// <summary>The slots, outer first (the vest matters most, a helmet next).</summary>
        internal static readonly InvSlotType[] GearSlots = { InvSlotType.OuterClothes, InvSlotType.Head, InvSlotType.InnerClothes };
        /// <summary>A bot's own room this wet (percent) or more: no trip, no change back.</summary>
        private const float WetRoom = 30f;
        /// <summary>A trip goes on this long after its trigger went off.</summary>
        private const double TriggerGrace = 20.0;
        /// <summary>The refusal and abort reason of a bot whose current order outranks the trip (review fix 2).</summary>
        internal const string OrderedNow = "命令迎戰中";
        /// <summary>The refusal and abort reason of armour whose room is dangerous (scenario gaps, row 17).</summary>
        private const string DangerRoom = "東西在危險房間";

        private static void ResetPlan()
        {
            t1 = t2 = t3 = inFight = false;
            lastT2 = lastT3 = lastAny = lastLinger = double.NegativeInfinity;
            lingering = null;
            craftEta = alarmArrival = float.PositiveInfinity;
            craft = null;
            mix = ThreatMix.Everyday;
            fightId = 0;
            pool.Clear();
            poolAt = double.NegativeInfinity;
        }

        /// <summary>A trigger holds now (T1, T2 or T3).</summary>
        internal static bool Triggered => t1 || t2 || t3;

        /// <summary>Seconds since the last boarding, approach, alarm or (review fix 2) a fight going on without boarders.</summary>
        internal static double QuietFor(double now) => now - Math.Max(Math.Max(WorldState.LastBoardedTime, lastLinger), Math.Max(lastT2, lastT3));

        /// <summary>Why the fight isn't over though nobody is aboard (null: it is): the crew in combat, a hostile craft docked or near.</summary>
        internal static string Lingering => lingering;

        /// <summary>The quiet the bot's change back waits for (Q; flapquiet after a flap; the test value when set).</summary>
        internal static float QuietNeeded(Character bot) =>
            ContactClock.Quiet(Fixes.GearRestoreAfter.Value, Armory.Settings.ReturnAfter, Fixes.GearFlapQuiet.Value,
                bot != null && restored.TryGetValue(bot, out var r) && r.Flap, TestQuiet);

        /// <summary>The triggers this second, and the fight they belong to.</summary>
        private static void Triggers(double now)
        {
            t1 = WorldState.Boarded && WorldState.Intruders.Any(i => i != null && !i.IsDead && Inside(i));
            t2 = t3 = false;
            craft = null;
            // Review fix 2: a hostile craft that holds off (a turret duel), or one docked to us, is still the fight.
            // 2.22.2 (K4, ADDENDUM §23.1 item 4): a vessel the incident book has Closed (no able hostile, no turret able to fire)
            // no longer keeps the battle armour on, near or docked (12-17 log 8057/10529: armour never put back beside the wreck).
            // Review fix: left out of the search itself, so a second hostile craft behind the wreck is still seen.
            var near = Gunnery.HostileCraftNear(Fixes.GearApproachWindow.Value * Gunnery.MinClosing, out bool docked, PostBattle.Cleared);
            lingering = WorldState.InCombat ? "還在交戰" : near == null ? null : docked ? "敵船靠上來了" : "敵船還在附近";
            if (lingering != null) { lastLinger = now; }
            if (!t1 && Fixes.GearApproach.On && Gunnery.HostileCraft(out float eta, PostBattle.Cleared) is Submarine closing && eta <= Fixes.GearApproachWindow.Value)
            {
                t2 = true;
                craft = closing;
                craftEta = eta;
                lastT2 = now;
            }
            // Docked or latched with known hostiles aboard: they board any moment (contact = the boarding lag), so the
            // fetches go on instead of ending as "警報解除" at the moment of contact (review fix 2).
            else if (!t1 && Fixes.GearApproach.On && docked)
            {
                t2 = true;
                craft = near;
                craftEta = 0f;
                lastT2 = now;
            }
            if (Fixes.GearAlarm.On && Gunnery.MonsterLead(out float arrival))
            {
                t3 = true;
                alarmArrival = arrival;
                lastT3 = now;
            }
            bool any = Triggered;
            if (any && !inFight)
            {
                inFight = true;
                // A new fight after a quiet spell (else the same one goes on: one swap per slot per fight). A trigger that
                // flickers (an approach around the window's edge) is the same fight: no line, no flap check (review).
                if (fightId == 0 || now - lastAny >= QuietNeeded(null))
                {
                    fightId++;
                    FlapCheck(now);
                    Log($"[CWP 戰備] 第 {fightId} 場：{TriggerWords()}（機制：{Mechanism}）");
                }
            }
            if (any) { lastAny = now; }
            else { inFight = false; }
        }

        /// <summary>The trigger in words.</summary>
        private static string TriggerWords() =>
            t1 ? $"登艦（入侵者 {WorldState.Intruders.Count}）" : t2 ? (craftEta <= 0f ? "敵船靠上來了" : $"敵船接近（約 {craftEta:0} 秒到）") : t3 ? $"怪物警報（約 {alarmArrival:0} 秒到）" : "沒有";

        /// <summary>The purpose of a trip started now.</summary>
        private static string Purpose() => t1 ? "登艦" : t2 ? "敵船接近" : "怪物警報";

        /// <summary>
        /// A fight within the flap window after a bot changed back (IB6, D2): it may armour again (if in time), and its next
        /// change back waits the flap quiet.
        /// </summary>
        private static void FlapCheck(double now)
        {
            foreach (var bot in restored.Keys.ToList())
            {
                var (at, _) = restored[bot];
                if (now - at > Fixes.GearFlapWindow.Value) { continue; }
                restored[bot] = (at, true);
                Log($"[CWP 戰備] {bot.Name} 換回後 {now - at:0} 秒又開戰：可以再穿，下次換回要安靜 {Fixes.GearFlapQuiet.Value:0} 秒（機制：{Mechanism}）");
            }
        }

        /// <summary>The planner's second (only with the combatgear switch on and a trigger).</summary>
        private static void Plan(double now)
        {
            // 2.22.9 recheck 2 (r2a-3, D1-a): jobswave2 on and the board's jobs not on: no fetch is planned (vanilla outfits).
            if (!OnBoard && !BoardJobs.OldPicks) { return; }
            float priority = Fixes.GearPriority.Value;
            var fighters = new List<Character>();
            foreach (var c in Character.CharacterList)
            {
                if (Fighter(c, priority, now, out _)) { fighters.Add(c); }
            }
            if (fighters.Count == 0) { return; }
            RateFight(craft, now);
            fighters.Sort((a, b) =>
            {
                int s = Security(b).CompareTo(Security(a));
                if (s != 0) { return s; }
                int ra = Config.GetProfile(a)?.Arm?.Rank ?? 99, rb = Config.GetProfile(b)?.Arm?.Rank ?? 99;
                return ra != rb ? ra.CompareTo(rb) : b.GetSkillLevel(WeaponsSkill).CompareTo(a.GetSkillLevel(WeaponsSkill));
            });
            var taken = new HashSet<Item>(records.Values.Where(r => r.Armour != null).Select(r => r.Armour));
            // Review fix 2: a guard held back for a moment keeps its best picks (non-security fighters leave them).
            var guards = HeldForGuards(fighters, taken, priority, now);
            foreach (var f in fighters)
            {
                // One trip at a time per bot (a fetch, or a change back's step or return still running).
                if (records.Values.Any(r => r.Bot == f && (r.State is GearState.Claimed or GearState.Fetching || r.Trip != null || r.Return != null))) { continue; }
                PlanFor(f, Security(f) ? taken : new HashSet<Item>(taken.Concat(guards)), priority, now);
                if (!Security(f)) { taken.UnionWith(records.Values.Where(r => r.Bot == f && r.Armour != null).Select(r => r.Armour)); }
            }
        }

        /// <summary>
        /// A fighter this second (planner step 1): may armour, able, at home, not engaged or busy, no player order, no turret
        /// post, no damage-control duty, armed first, no suit run or diving gear, a dry room; T3 only security.
        /// <paramref name="why"/>: why not.
        /// </summary>
        internal static bool Fighter(Character c, float priority, double now, out string why)
        {
            why = null;
            if (!ArmourCandidate(c, out why)) { return false; }
            var manager = ManagerOf(c);
            if (manager == null || !WorldState.IsAble(c) || c.IsIncapacitated || c.Inventory == null) { why = "倒下"; return false; }
            if (!Inside(c)) { why = "不在船上"; return false; }
            if (!t1 && !t2 && t3 && !Security(c)) { why = "怪物警報只有保安換"; return false; }
            if (Engaged(c, out var enemy)) { why = $"交戰中（{enemy?.DisplayName}）"; return false; }
            // Review fix 2: a fight order with a target outranks the trip (it would never run, holding the armour reserved).
            if (CombatRoles.OrderOutranks(c, priority)) { why = OrderedNow; return false; }
            if (CombatBusy(c, priority)) { why = "在做更急的事"; return false; }
            if (Escort.HasOrdersBesidesFight(manager)) { why = "有玩家命令"; return false; }
            if (Gunnery.HoldsPost(c)) { why = "在砲位"; return false; }
            if (Dispatch.HasDuty(c) || FireFighting.IsAssigned(c)) { why = "有損管工作"; return false; }
            if (Casualty.IsWounded(c)) { why = "受傷"; return false; }
            if (!WeaponFirst(c, now, out string arming)) { why = arming; return false; }
            if (SuitRun.Owns(c) || DivingGear.IsDivingGear(c.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes))) { why = "穿潛水裝中"; return false; }
            // Scenario gaps (row 17): not only water; a fire, lethal pressure or a hazard source in its own room too.
            if (RoomDanger(c, c.CurrentHull, c.WorldPosition) is string here) { why = $"房間危險（{here}）"; return false; }
            return true;
        }

        /// <summary>One fighter's pick: per slot (outer, head, inner) the best-gain safe armour; the first found is fetched.</summary>
        private static void PlanFor(Character f, HashSet<Item> taken, float priority, double now)
        {
            bool any = false, offered = false;
            string late = null;
            Item lateItem = null;
            foreach (var slot in GearSlots)
            {
                if (swapped.Contains((f, slot, fightId)) || RecordOf(f, slot) != null) { continue; }
                var worn = f.Inventory.GetItemInLimbSlot(slot);
                // Diving gear and a record's armour silently; 2.21.3 review: never a player's gift (Outfit leaves it too), nor
                // armour the combat measure can't rate (a several-slot suit scores about 0 and would go for any vest).
                if (KeepsWorn(f, slot, worn, now)) { continue; }
                float current = Score(f, worn);
                Item best = null;
                float bestGain = 0f, bestEta = 0f, bestContact = 0f;
                foreach (var item in Pool(slot, now))
                {
                    if (taken.Contains(item) || (skipped.TryGetValue((f, item), out double until) && now < until)) { continue; }
                    if (!Outfit.CombatCandidate(f, item, mix, now, out _)) { continue; }
                    offered = true;
                    float gain = Score(f, item) - current;
                    if (gain < Fixes.GearGainMin.Value) { continue; }
                    any = true;
                    float eta = Eta(f, item);
                    float contact = ContactFor(f, item);
                    // Scenario gaps (row 17): never into a flooded, burning, deadly or hazardous room for armour.
                    string no = ItemDanger(f, item) is string d ? $"{DangerRoom}（{d}）" :
                        ContactClock.WhyNot(eta, Fixes.GearMargin.Value, Fixes.GearMaxTrip.Value, contact, Avoids(f, item));
                    if (no != null)
                    {
                        if (late == null || gain > bestGain) { late = no; lateItem = item; }
                        continue;
                    }
                    if (best != null && (gain < bestGain - 0.5f || (gain <= bestGain + 0.5f && eta >= bestEta))) { continue; }
                    best = item;
                    bestGain = gain;
                    bestEta = eta;
                    bestContact = contact;
                }
                if (best == null) { continue; }
                taken.Add(best);
                Start(f, slot, best, bestGain, bestEta, bestContact, now);
                return;
            }
            // Nothing usable at all (not merely nothing better than what it wears) and nothing put on this fight: said once.
            if (!offered && !records.Values.Any(r => r.Bot == f)) { NoneFor(f, now); }
            else if (any && late != null) { LateFor(f, lateItem, late, now); }
        }

        /// <summary>
        /// The worn item stays whatever the pool has (<see cref="Outfit.KeptInFight"/>, the same rule firstpick keeps by):
        /// diving gear or a record's armour; a player gave it to the bot (as Outfit's own swaps), or it is armour the combat
        /// measure can't rate (several slots at once), these two logged and counted once per fight and slot.
        /// </summary>
        private static bool KeepsWorn(Character f, InvSlotType slot, Item worn, double now)
        {
            string why = Outfit.KeptInFight(f, worn);
            if (why == null) { return false; }
            if (DivingGear.IsDivingGear(worn) || HoldsItem(f, worn)) { return true; }
            if (said.Add((f, $"keep:{slot}", fightId)))
            {
                Count($"不換：{why}");
                Note(f, $"{SlotWords(slot)}的 {worn.Name} 不換（{why}）", now);
            }
            return true;
        }

        /// <summary>The armour aboard for a slot (cached 3 s): Outfit's single-slot items, not on anyone, not diving gear, at home.</summary>
        private static List<Item> Pool(InvSlotType slot, double now)
        {
            if (now - poolAt >= PoolLife || now < poolAt)
            {
                poolAt = now;
                pool.Clear();
                foreach (var s in GearSlots) { pool[s] = new List<Item>(); }
                foreach (var item in Item.ItemList)
                {
                    if (item.Removed || DivingGear.IsDivingGear(item)) { continue; }
                    var s = Outfit.CombatSlot(item);
                    if (s == InvSlotType.None || item.GetRootInventoryOwner() is Character) { continue; }
                    var sub = item.Submarine ?? item.RootContainer?.Submarine;
                    if (sub == null || !HomeScope.IsHome(sub)) { continue; }
                    pool[s].Add(item);
                }
            }
            return pool.TryGetValue(slot, out var list) ? list : new List<Item>();
        }

        /// <summary>Seconds for the bot to walk to the item and put it on.</summary>
        internal static float Eta(Character f, Item item)
        {
            var at = (item.RootContainer ?? item).WorldPosition;
            return HullChart.Seconds(f.WorldPosition, at, f.IsProtectedFromPressure) + ContactClock.SwapSeconds;
        }

        /// <summary>
        /// Seconds until a hostile can reach the bot or the armour (the contact clock): T1 the nearest known intruder's walk to
        /// either room, by its pace; T2 the craft's arrival plus the boarding lag; T3 the lead's arrival plus the lag.
        /// </summary>
        internal static float ContactFor(Character f, Item item)
        {
            if (TestContact >= 0f) { return TestContact; }
            if (t1) { return IntruderContact(f, item); }
            if (t2) { return ContactClock.FromArrival(craftEta); }
            if (t3) { return ContactClock.FromArrival(alarmArrival); }
            return float.PositiveInfinity;
        }

        /// <summary>Seconds until the nearest known intruder can be at the bot or at the item (null: at the bot), by its pace (infinite: no intruder).</summary>
        internal static float IntruderContact(Character f, Item item)
        {
            var at = item == null ? f.WorldPosition : (item.RootContainer ?? item).WorldPosition;
            var atHull = item == null ? f.CurrentHull : (item.RootContainer ?? item).CurrentHull;
            float best = float.PositiveInfinity;
            foreach (var i in WorldState.Intruders)
            {
                if (i == null || i.IsDead || i.Removed) { continue; }
                float pace = ContactClock.Pace(i.IsHuman, Husks.IsHusk(i));
                float t = Math.Min(Walk(i.WorldPosition, i.CurrentHull, f.WorldPosition, f.CurrentHull), Walk(i.WorldPosition, i.CurrentHull, at, atHull));
                best = Math.Min(best, t * pace);
            }
            return best;
        }

        /// <summary>A hostile craft closing on us or docked to us (T2; the armory draws its heavy weapons then, 2.25.0).</summary>
        internal static bool Approach => t2;

        /// <summary>The way to the item keeps clear of every intruder's room (no intruder: yes).</summary>
        internal static bool Avoids(Character f, Item item) => !t1 || RouteClear(f, item);

        /// <summary>The way to the item keeps clear of every known intruder's room.</summary>
        internal static bool RouteClear(Character f, Item item)
        {
            var at = (item.RootContainer ?? item).WorldPosition;
            var atHull = (item.RootContainer ?? item).CurrentHull;
            float dba = Walk(f.WorldPosition, f.CurrentHull, at, atHull);
            foreach (var i in WorldState.Intruders)
            {
                if (i == null || i.IsDead || i.Removed) { continue; }
                float dbi = Walk(f.WorldPosition, f.CurrentHull, i.WorldPosition, i.CurrentHull);
                float dia = Walk(i.WorldPosition, i.CurrentHull, at, atHull);
                if (!ContactClock.PathAvoids(dbi, dia, dba, ContactClock.RouteSlack)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// Walking seconds between two points by the hull chart's rooms (suited: a deadly room for the unsuited doesn't stop it,
        /// the quickest a hostile could come; no hostile-room cost), straight when a room is unknown.
        /// </summary>
        internal static float Walk(Vector2 from, Hull fromHull, Vector2 to, Hull toHull)
        {
            var main = Submarine.MainSub;
            if (main == null || fromHull == null || toHull == null) { return HullGraph.Inside(to.X - from.X, to.Y - from.Y) / HullGraph.DefaultSpeed; }
            var o = main.WorldPosition;
            // 2.22.8 (integrator, ARCHITECTURE 2.22.8 dock hull keys, dockhulls): the chart's keys, so a dock passage hull (freed id) is found too.
            return HullChart.Graph.Seconds(HullChart.KeyOf(fromHull), from.X - o.X, from.Y - o.Y, HullChart.KeyOf(toHull), to.X - o.X, to.Y - o.Y, suited: true);
        }
    }
}
