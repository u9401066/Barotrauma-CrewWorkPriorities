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
        }

        /// <summary>Unarmed bot -> the crewmate bringing it a weapon out of a cabinet only the latter can open.</summary>
        private static readonly Dictionary<Character, Handover> handovers = new Dictionary<Character, Handover>();

        /// <summary>
        /// The only weapons left are in cabinets the bot can't open (security lockers need a security or captain ID):
        /// the nearest crewmate aboard who can open one, not tied up by an order or a fight, fetches the best of them and
        /// hands it over.
        /// </summary>
        private static bool Quartermaster(Character bot, ArmEntry arm, HashSet<Item> locked, List<Item> pool, double now)
        {
            foreach (var weapon in locked.Where(pool.Contains).OrderByDescending(i => BaseScore(arm, i)))
            {
                if (handovers.Values.Any(h => h.Weapon == weapon) || failed.ContainsKey((bot, weapon))) { continue; }
                Character keyholder = null;
                float best = float.MaxValue;
                var need = FreeNeed.Legacy(float.NaN, FreeClaims.None, FreeFlags.MainSub, weapon.CurrentHull, WorkClass.Support);
                foreach (var c in Character.CharacterList)
                {
                    if (c == bot || !Config.IsManagedBot(c) || ManagerOf(c) is not AIObjectiveManager m) { continue; }
                    // 2.21: the common part through the roster, the weapon's room as the site.
                    if (!RosterSweep.Free(c, need, "Armory.Quartermaster", WorldState.IsAvailable(c) && !Escort.HasActiveOrders(m))) { continue; }
                    if (c.CurrentHull == null || !HomeScope.IsHome(c.Submarine) || m.CurrentObjective is AIObjectiveCombat) { continue; }
                    if (IsLocked(weapon, c) || handovers.Values.Any(h => h.Keyholder == c) || pending.ContainsKey(c)) { continue; }
                    float d = Vector2.DistanceSquared(c.WorldPosition, weapon.WorldPosition);
                    if (d < best)
                    {
                        best = d;
                        keyholder = c;
                    }
                }
                if (keyholder == null) { return false; }
                var manager = ManagerOf(keyholder);
                var objective = new AIObjectiveHandOver(keyholder, manager, weapon, bot, ArmPriority(arm));
                manager.AddObjective(objective);
                var handover = new Handover
                {
                    Keyholder = keyholder,
                    Weapon = weapon,
                    Origin = (weapon.ParentInventory as ItemInventory)?.Container,
                    Objective = objective,
                    Started = now
                };
                handovers[bot] = handover;
                RosterSweep.Claim(keyholder, ErrandSource.Quartermaster, bot.ID, $"代領@{weapon.Name}給{bot.Name}", "Armory", WorkClass.Support, weapon.CurrentHull, objective,
                    held: () => handovers.TryGetValue(bot, out var h) && h == handover, lapse: () => handover.Lapsed = true);
                pool.Remove(weapon);
                string where = weapon.Container?.Name ?? weapon.CurrentHull?.DisplayName?.Value ?? "?";
                DebugConsole.NewMessage($"[CWP] 代領：{keyholder.Name} 有權限，從 {where} 拿 {weapon.Name} 給 {bot.Name}", Color.LightGreen);
                Speech.Say(keyholder, Talk.Report, Topic.Armory, $"{bot.Name}，你沒槍，我去 {where} 拿 {weapon.Name} 給你！", $"cwphandover{bot.ID}", 30f);
                return true;
            }
            return false;
        }

        private static void SettleHandovers(double now)
        {
            foreach (var pair in handovers.ToList())
            {
                var h = pair.Value;
                var manager = ManagerOf(h.Keyholder);
                bool running = manager != null && manager.Objectives.Contains(h.Objective) && !h.Objective.Abandon && !h.Objective.Done &&
                    now - h.Started < HandoverLimit && !h.Lapsed && !h.Keyholder.IsDead && !pair.Key.IsDead && !pair.Key.Removed;
                if (running) { continue; }
                handovers.Remove(pair.Key);
                if (manager != null && manager.Objectives.Contains(h.Objective)) { manager.Objectives.Remove(h.Objective); }
                if (!h.Weapon.Removed && h.Weapon.GetRootInventoryOwner() == pair.Key)
                {
                    // Not returned by the recipient: it can't open the cabinet it came from.
                    DebugConsole.NewMessage($"[CWP] 代領：{pair.Key.Name} 拿到 {h.Weapon.Name}（{h.Keyholder.Name} 交給他）", Color.LightGreen);
                }
                else
                {
                    failed[(pair.Key, h.Weapon)] = now + FailCooldown;
                    DebugConsole.NewMessage($"[CWP] 代領：{h.Keyholder.Name} 沒能把 {h.Weapon.Name} 交給 {pair.Key.Name}", Color.Orange);
                }
            }
        }
    }
}
