// 2.21.3 (R2): the combat loadout's record and world checks (M-B1, M-B2, M-B3 twin, M-B4, M-B5, M-B9), read-only.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 戰備換裝 monitors on the records and the world (2.21.3): M-B1 a change back overdue (downed bots told apart), M-B2 a
    /// fetch while engaged, busy, being armed or by a medic or fixer, and (review fix 2) one that isn't the bot's current
    /// objective for 10 s, M-B5 an intruder at a fetching bot (M-B2's twin), M-B4
    /// one armour in two records and a record's armour on someone else, the twin of M-B3: a record's armour or everyday
    /// garment loose on the floor, and M-B9 an armour the same bot wears again within 30 minutes of changing back.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>M-B1: a record due for its change back that isn't done 120 s later, with what holds it (downed bots apart).</summary>
        private static void GearOverdueCheck(List<CombatGear.GearRecord> records, double now)
        {
            int due = 0;
            foreach (var r in records)
            {
                if (double.IsNaN(r.DueAt)) { continue; }
                due++;
                double late = now - r.DueAt;
                if (late < GearOverdue) { continue; }
                bool down = r.Bot.IsIncapacitated || r.Bot.IsUnconscious;
                string why = r.Waiting ?? CombatGear.StateWords(r.State);
                Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-late:{r.Bot.ID}:{r.Slot}:{(int)r.DueAt}{(down ? ":down" : "")}",
                    $"{r.Bot.Name} 還穿著 {r.Armour?.Name}（該換回已 {late:0} 秒：{why}{(down ? "；倒下中" : "")}）");
            }
            Audit.Watched(CombatGear.Mechanism, "M-B1 該換回沒換回", due, records.Count);
        }

        /// <summary>
        /// M-B2: a fetch under way while the bot is engaged or busy with something more urgent, while the armory is arming it,
        /// or by a bot that may not armour (2 s grace for the 1 Hz recheck), or (scenario gaps, row 17) standing in a flooded,
        /// burning, deadly or hazardous room on its way. M-B5 (its twin, from the world): an intruder within 300 px of a
        /// fetching bot, with the contact predicted against the time it took.
        /// </summary>
        private static void GearTripCheck(List<CombatGear.GearRecord> records, double now)
        {
            int trips = 0;
            float priority = Fixes.GearPriority.Value;
            foreach (var r in records)
            {
                if (r.State != GearState.Fetching) { continue; }
                trips++;
                var bot = r.Bot;
                bool engaged = CombatGear.Engaged(bot, out var enemy) || CombatGear.CombatBusy(bot, priority);
                if (GearHeld(r, "engaged", engaged, now))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-engaged:{bot.ID}:{(int)r.TripStart}", $"交戰中去換裝：{bot.Name} 去拿 {r.Armour?.Name}（{enemy?.DisplayName ?? "更急的事"}）");
                }
                if (GearHeld(r, "arming", CombatGear.Arming(bot), now))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-arming:{bot.ID}:{(int)r.TripStart}", $"先拿槍：{bot.Name} 還在領武器就去拿 {r.Armour?.Name}");
                }
                if (GearHeld(r, "role", !CombatGear.ArmourCandidate(bot, out string role), now))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-role:{bot.ID}", $"醫官技師不換：{bot.Name} 去拿 {r.Armour?.Name}（{role}）");
                }
                // Review fix 2 (the twin of the order rule): a trip that something else outranks never runs; 10 s not current.
                var current = (bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
                if (GearHeld(r, "idle", r.Trip != null && current != r.Trip, now, grace: 10.0))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-idle:{bot.ID}:{(int)r.TripStart}", $"排了沒去：{bot.Name} 去拿 {r.Armour?.Name} 的路程 10 秒沒輪到（在做 {Executor.Trips.Describe(current)}）");
                }
                // Scenario gaps (row 17): where the bot really is on its way, whatever the planner thought of the rooms.
                string danger = CombatGear.RoomDanger(bot, bot.CurrentHull, bot.WorldPosition);
                if (GearHeld(r, "danger", danger != null, now))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-danger:{bot.ID}:{(int)r.TripStart}", $"換裝途中在危險房間：{bot.Name} 去拿 {r.Armour?.Name}，人在 {Storage.HullName(bot.CurrentHull)}（{danger}）");
                }
                foreach (var i in WorldState.Intruders)
                {
                    if (i == null || i.IsDead || Vector2.Distance(i.WorldPosition, bot.WorldPosition) > CombatGear.ContactRange) { continue; }
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-met:{bot.ID}:{(int)r.TripStart}",
                        $"換裝途中接敵：{bot.Name} 去拿 {r.Armour?.Name}，{i.DisplayName} 在 {Vector2.Distance(i.WorldPosition, bot.WorldPosition) / 100f:0.#} 公尺（估 {(float.IsPositiveInfinity(r.Contact) ? "不明" : $"{r.Contact:0}")} 秒，實際 {now - r.TripStart:0} 秒）");
                    break;
                }
            }
            Audit.Watched(CombatGear.Mechanism, "M-B2 交戰中去換裝", trips, records.Count);
            Audit.Watched(CombatGear.Mechanism, "M-B5 換裝途中接敵", trips, records.Count);
        }

        /// <summary>M-B4: one armour in two records; a worn record's armour on another character (2 s grace), from the items' owners.</summary>
        private static void GearOwnersCheck(List<CombatGear.GearRecord> records, double now)
        {
            var seen = new Dictionary<Item, CombatGear.GearRecord>();
            int looked = 0;
            foreach (var r in records)
            {
                if (r.Armour == null) { continue; }
                looked++;
                if (seen.TryGetValue(r.Armour, out var first))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-twice:{r.Armour.ID}", $"兩人搶同一件：{r.Armour.Name}（{first.Bot.Name}、{r.Bot.Name}）");
                    continue;
                }
                seen[r.Armour] = r;
                var owner = r.Armour.Removed ? null : r.Armour.GetRootInventoryOwner() as Character;
                bool other = owner != null && owner != r.Bot && r.State is not GearState.Displaced;
                if (GearHeld(r, "owner", other, now))
                {
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-owner:{r.Armour.ID}:{owner.ID}", $"兩人搶同一件：{r.Bot.Name} 的 {r.Armour.Name} 在 {owner.Name} 身上（{CombatGear.StateWords(r.State)}）");
                }
            }
            Audit.Watched(CombatGear.Mechanism, "M-B4 兩人搶同一件", looked, records.Count);
        }

        /// <summary>The twin of M-B3: a live record's armour or everyday garment lying loose on the floor (vanilla drops a vest a diving suit replaces, V16).</summary>
        private static void GearFloorCheck(List<CombatGear.GearRecord> records, double now)
        {
            int looked = 0;
            foreach (var r in records)
            {
                foreach (var item in new[] { r.Armour, r.Everyday })
                {
                    if (item == null) { continue; }
                    looked++;
                    bool loose = !item.Removed && item.ParentInventory == null && item.Container == null && r.State is not (GearState.Claimed or GearState.Fetching);
                    if (!GearHeld(r, $"floor:{item.ID}", loose, now)) { continue; }
                    Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-floor:{item.ID}:{r.Bot.ID}", $"換裝掉東西：{r.Bot.Name} 的 {item.Name} → 地上 @{Storage.HullName(item.CurrentHull)}（{CombatGear.StateWords(r.State)}）");
                }
            }
            Audit.Watched(CombatGear.Mechanism, "M-B3 地上的護甲", looked, records.Count);
        }

        /// <summary>M-B9: the bot that changed out of an armour wears it again within 30 minutes without a combat record (ping-pong with the everyday swaps).</summary>
        private static void GearReworn(double now)
        {
            int looked = 0;
            foreach (var item in gearOff.Keys.ToList())
            {
                var (bot, at) = gearOff[item];
                if (item.Removed || bot == null || bot.Removed || now - at > GearRewornWindow)
                {
                    gearOff.Remove(item);
                    continue;
                }
                looked++;
                var slot = CombatGear.GearSlots.FirstOrDefault(s => bot.Inventory?.GetItemInLimbSlot(s) == item);
                if (bot.Inventory?.GetItemInLimbSlot(slot) != item || CombatGear.RecordOf(bot, slot) != null) { continue; }
                gearOff.Remove(item);
                Audit.Note(GearCategory, CombatGear.Mechanism, $"gear-reworn:{item.ID}:{bot.ID}", $"換回又被穿上：{bot.Name} 換回 {now - at:0} 秒後又穿上 {item.Name}（應交給平時換裝）");
            }
            Audit.Watched(CombatGear.Mechanism, "M-B9 換回又被穿上", looked, gearOff.Count);
        }
    }
}
