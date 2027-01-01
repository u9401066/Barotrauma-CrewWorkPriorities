using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Whoever may open a locked cabinet hands the weapons out.</summary>
    internal static partial class Armory
    {
        private const double HandoverLimit = 90.0;

        private sealed class Handover
        {
            public Character Keyholder;
            public Item Weapon;
            public ItemContainer Origin;
            public AIObjectiveHandOver Objective;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the keyholder hasn't been at it for the class's limit): settled like one past its limit.</summary>
            public bool Lapsed;
            /// <summary>2.22.7 (K4, jobswave2): the board lease it carries out (null: the old pick and its errand claim).</summary>
            public BoardLease Lease;
        }

        /// <summary>
        /// Unarmed bot -> the crewmate bringing it a weapon out of a cabinet only the latter can open. 2.22.9 (K4): its fold into
        /// BoardJob.State (D-7.2) is deferred to 2.22.10 (SPEC-2.22.9 cut item 5): the arming pick, the promise test and the
        /// board read it, and the hand-over has no round played on 2.22.8 yet.
        /// </summary>
        private static Dictionary<Character, Handover> handovers => Mine.handovers;

        /// <summary>
        /// The only weapons left are in cabinets the bot can't open (security lockers need a security or captain ID):
        /// the nearest crewmate aboard who can open one, not tied up by an order or a fight, fetches the best of them and
        /// hands it over.
        /// </summary>
        private static bool Quartermaster(Character bot, ArmEntry arm, Belt belt, HashSet<Item> locked, List<Item> pool, double now)
        {
            // The locked list covers every recipient. Only offer guns this one may take, feed and carry.
            var options = locked.Where(i => pool.Contains(i) && IsLocked(i, bot) && MayIssue(arm, i, belt) && CanStow(bot, i))
                .Select(i => (Gun: i, Score: Rated(arm, i, bot, arm.Ammo, canFetch: true)))
                .Where(p => p.Score > 0f).OrderByDescending(p => p.Score);
            foreach (var (weapon, _) in options)
            {
                if (handovers.Values.Any(h => h.Weapon == weapon) || FailedLately(bot, weapon)) { continue; }
                // 2.22.7 (K4, jobswave2): on the board the hand-over is offered (Armory.Board.cs) and the board picks the keyholder.
                if (ChoreBoard.On)
                {
                    WantHandover(bot, arm, weapon);
                    pool.Remove(weapon);
                    return true;
                }
                // 2.22.9 recheck 2 (r2a-2): the old pick only with jobswave2 itself off (board off or isolated: vanilla).
                if (!ChoreBoard.OldPick) { return false; }
                Character keyholder = null;
                float best = float.MaxValue;
                var need = new FreeNeed(WorkKind.Errand, WorkClass.Support, float.NaN, weapon.CurrentHull, FreeFlags.MainSub, FreeClaims.None);
                foreach (var c in Character.CharacterList)
                {
                    if (c == bot || !Config.IsManagedBot(c) || ManagerOf(c) is not AIObjectiveManager m) { continue; }
                    // 2.21: the common part through the roster, the weapon's room as the site.
                    if (!RosterSweep.Free(c, need, "Armory.Quartermaster")) { continue; }
                    if (c.CurrentHull == null || !HomeScope.IsHome(c.Submarine) || m.CurrentObjective is AIObjectiveCombat) { continue; }
                    if (IsLocked(weapon, c) || handovers.Values.Any(h => h.Keyholder == c) || pending.ContainsKey(c) || Tied(c) != null || c.IsMedic) { continue; }
                    float d = Vector2.DistanceSquared(c.WorldPosition, weapon.WorldPosition);
                    if (d < best)
                    {
                        best = d;
                        keyholder = c;
                    }
                }
                if (keyholder == null) { return false; }
                if (BeginHandover(bot, arm, weapon, keyholder, now, null) == null) { return false; }
                pool.Remove(weapon);
                return ChoreBoard.Ran(true);
            }
            return false;
        }

        /// <summary>
        /// <paramref name="keyholder"/> fetches <paramref name="weapon"/> and hands it to <paramref name="bot"/>. The old pick and
        /// the board's grant (2.22.7, <paramref name="lease"/>: the lease is the claim) share it.
        /// </summary>
        private static Handover BeginHandover(Character bot, ArmEntry arm, Item weapon, Character keyholder, double now, BoardLease lease)
        {
            var manager = ManagerOf(keyholder);
            if (manager == null || bot.Removed || bot.IsDead || bot.Inventory == null || !IsLoose(weapon) || Promised(weapon) || LeftBe(bot) != null || !CanStow(bot, weapon) ||
                !MayIssue(arm, weapon, BeltOf(bot, arm)) || !(Rated(arm, weapon, bot, arm.Ammo, canFetch: true) > 0f)) { return null; }
            var objective = new AIObjectiveHandOver(keyholder, manager, weapon, bot, ArmPriority(arm));
            // 2.22.7 review (jobs-1): never over another job's live hand-over (vanilla keeps one objective of a type).
            if (Executor.Trips.RefuseUntracked(manager, objective, GearKind.Arm, $"代領{weapon.Name}", ArmPriority(arm))) { return null; }
            // V1 grant: the board's grant starts it (Armory.Board Act, bound to the lease); the jobswave2=false pick shares it (kept to 2.23)
            manager.AddObjective(objective);
            var handover = new Handover
            {
                Keyholder = keyholder,
                Weapon = weapon,
                Origin = (weapon.ParentInventory as ItemInventory)?.Container,
                Objective = objective,
                Started = now,
                Lease = lease
            };
            handovers[bot] = handover;
            if (lease == null)
            {
                // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(keyholder, ErrandSource.Quartermaster, bot.ID, $"代領@{weapon.Name}給{bot.Name}", "Armory", WorkClass.Support, weapon.CurrentHull, objective,
                    held: () => handovers.TryGetValue(bot, out var h) && h == handover, lapse: () => handover.Lapsed = true);
            }
            string where = weapon.Container?.Name ?? weapon.CurrentHull?.DisplayName?.Value ?? "?";
            Log.Line($"[CWP] 代領：{keyholder.Name} 有權限，從 {where} 拿 {weapon.Name} 給 {bot.Name}{(lease != null ? "（工作板）" : "")}", Color.LightGreen);
            // 2.25.0: one with a dry gun is told that, not that it has none.
            string said = BestHeld(bot, arm, out _) == null ? $"{bot.Name}，你沒槍，我去 {where} 拿 {weapon.Name} 給你！"
                : Lines.Get("combat.arm.dry", "[name]，你的槍沒子彈了，我去[where]拿[item]給你！", ("name", bot.Name), ("where", where), ("item", weapon.Name));
            Speech.Say(keyholder, Talk.Report, Topic.Armory, said, $"cwphandover{bot.ID}", 30f);
            return handover;
        }

        private static void SettleHandovers(double now)
        {
            foreach (var pair in handovers.ToList())
            {
                var h = pair.Value;
                var manager = ManagerOf(h.Keyholder);
                bool running = manager != null && manager.Objectives.Contains(h.Objective) && !h.Objective.Abandon && !h.Objective.Done &&
                    now - h.Started < HandoverLimit && !h.Lapsed && !h.Keyholder.IsDead && !pair.Key.IsDead && !pair.Key.Removed;
                // 2.26.2: a player is at the recipient's gear, or he is down: called off, and the gun is offered again later.
                string left = running ? LeftBe(pair.Key) : null;
                if (running && left == null) { continue; }
                handovers.Remove(pair.Key);
                LetGoHandover(h, done: !h.Weapon.Removed && h.Weapon.GetRootInventoryOwner() == pair.Key);
                if (manager != null && manager.Objectives.Contains(h.Objective)) { manager.Objectives.Remove(h.Objective); }
                if (!h.Weapon.Removed && h.Weapon.GetRootInventoryOwner() == pair.Key)
                {
                    // 2.25.0: issued like one it fetched itself: tidying leaves it alone and it goes back after the alarm.
                    if (Config.GetProfile(pair.Key)?.Arm?.Keep != true) { NoteIssued(pair.Key, h.Weapon, h.Origin); }
                    Log.Line($"[CWP] 代領：{pair.Key.Name} 拿到 {h.Weapon.Name}（{h.Keyholder.Name} 交給他）", Color.LightGreen);
                }
                else
                {
                    if (left == null) { failed[(pair.Key, h.Weapon)] = now + FailCooldown; }
                    // 2.26.2: it stays on the one who fetched it, and goes back like any other the armory gave out.
                    if (!h.Weapon.Removed && h.Weapon.GetRootInventoryOwner() == h.Keyholder) { NoteIssued(h.Keyholder, h.Weapon, h.Origin); }
                    Log.Line($"[CWP] 代領：{h.Keyholder.Name} 沒能把 {h.Weapon.Name} 交給 {pair.Key.Name}{(left == null ? "" : $"（{left}）")}", Color.Orange);
                }
            }
        }
    }
}
