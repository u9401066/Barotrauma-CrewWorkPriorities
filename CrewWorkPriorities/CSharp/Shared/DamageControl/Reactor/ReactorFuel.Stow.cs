using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What comes out of a reactor is put away by whoever took it out (2.20.7, &lt;ReactorFuel putaway&gt;). Played 12-08:
    /// the worn rod went to vanilla's put-away, which gave up within a second, and one engineer carried a spent rod for 73
    /// minutes. Now, once the rod job is over and the bot has no other errand, one rod after another: a rod no reactor here
    /// burns any more (<see cref="WantsToBurn"/>) goes to the empties (<see cref="Empties.Stow"/>: recycling), else to its
    /// home; a rod with fuel left goes to the rods' home (<see cref="Storage.HomeFor"/>), where the next swap finds it first.
    /// Nowhere to put it: it stays with the bot for the tidying, said once.
    /// </summary>
    internal static partial class ReactorFuel
    {
        /// <summary>A bot busy with another errand: its rods wait this long, then they are left to the tidying.</summary>
        private const double StowWait = 120.0;
        /// <summary>A trip to the cabinet that takes longer than this is given up.</summary>
        private const double StowTimeout = 240.0;

        private sealed class Stowing
        {
            public Character Bot;
            public Item Rod;
            public AIObjectiveMoveItem Trip;
            public ItemContainer Target;
            public double Since;
            /// <summary>The rod still burns (to the rods' home) rather than being spent.</summary>
            public bool Burns;
            /// <summary>Trips started for it (one taken away for something more urgent is started again, a few times).</summary>
            public int Tries;
        }

        private static List<Stowing> stowing => Mine.stowing;
        private static ref int stowedHome => ref Mine.stowedHome;
        private static ref int stowedEmpty => ref Mine.stowedEmpty;
        private static ref int stowedLeft => ref Mine.stowedLeft;

        private static void ResetStow()
        {
            stowing.Clear();
            stowedHome = stowedEmpty = stowedLeft = 0;
        }

        /// <summary>The rods a bot took out of a reactor (or fetched for nothing): put away one after another.</summary>
        private static void QueueStow(Character bot, IEnumerable<Item> rods, double now)
        {
            if (bot == null || rods == null) { return; }
            foreach (var rod in rods)
            {
                if (rod == null || rod.Removed || stowing.Any(s => s.Rod == rod)) { continue; }
                stowing.Add(new Stowing { Bot = bot, Rod = rod, Since = now });
            }
        }

        /// <summary>The bot still has the rod: in its pockets, or on the floor where it dropped it (pockets full).</summary>
        private static bool StillHas(Character bot, Item rod) =>
            rod.GetRootInventoryOwner() == bot || (rod.ParentInventory == null && rod.Container == null && rod.CurrentHull != null);

        private static void UpdateStow(double now)
        {
            foreach (var s in stowing.ToList())
            {
                var manager = ManagerOf(s.Bot);
                if (s.Trip != null)
                {
                    var end = Executor.Trips.EndOf(s.Trip, manager);
                    bool inside = !s.Rod.Removed && s.Rod.Container == s.Target.Item;
                    if (end != null && end.End == TripEnd.Running && !inside)
                    {
                        if (now - s.Since < StowTimeout) { continue; }
                        Executor.Trips.Drop(manager, s.Trip, TripEnd.TimedOut, "收燃料棒太久");
                        end = Executor.Trips.EndOf(s.Trip, manager);
                    }
                    // Taken for the next swap meanwhile (a rod with fuel left in its pocket), or gone: nothing to put away.
                    if (s.Rod.Removed || s.Rod.Container?.GetComponent<Reactor>() != null)
                    {
                        stowing.Remove(s);
                        continue;
                    }
                    // Called away (not a failure of its own): the bot still has it, so it goes again when free.
                    if (!inside && end != null && end.Interrupted && !s.Rod.Removed && StillHas(s.Bot, s.Rod) && s.Tries < 3)
                    {
                        s.Trip = null;
                        s.Since = now;
                        continue;
                    }
                    stowing.Remove(s);
                    if (inside)
                    {
                        if (s.Burns) { stowedHome++; } else { stowedEmpty++; }
                        if (end?.End == TripEnd.Running) { Executor.Trips.Drop(manager, s.Trip, TripEnd.Completed, "燃料棒收好了"); }
                        continue;
                    }
                    stowedLeft++;
                    Log($"[CWP 燃料] {s.Bot.Name} 沒把 {s.Rod.Name}（{s.Rod.ConditionPercentage:0}%）放進 {s.Target.Item.Name}（{end?.Describe() ?? "不明"}）→ 留給整理", Color.Orange);
                    continue;
                }
                if (s.Bot.Removed || s.Bot.IsDead || s.Rod.Removed || manager == null || !StillHas(s.Bot, s.Rod) || s.Rod.Container?.GetComponent<Reactor>() != null)
                {
                    stowing.Remove(s);
                    continue;
                }
                // One errand at a time: after the rod job (or whatever came up), not instead of it.
                if (Executor.Trips.Active(manager, out _) != null || !WorldState.IsAvailable(s.Bot))
                {
                    if (now - s.Since < StowWait) { continue; }
                    stowing.Remove(s);
                    stowedLeft++;
                    Log($"[CWP 燃料] {s.Bot.Name} 一直有別的事，{s.Rod.Name}（{s.Rod.ConditionPercentage:0}%）先帶在身上 → 留給整理", Color.Orange);
                    continue;
                }
                StartStow(s, manager, now);
            }
        }

        private static void StartStow(Stowing s, AIObjectiveManager manager, double now)
        {
            var rod = s.Rod;
            var bot = s.Bot;
            string what = $"{rod.Name}（{rod.ConditionPercentage:0}%）";
            s.Burns = WantsToBurn(rod);
            if (!s.Burns && Empties.Stow(bot, rod))
            {
                stowing.Remove(s);
                stowedEmpty++;
                Log($"[CWP 燃料] 用完的 {what} → 回收（{bot.Name}；{BurnWhyNot(rod)}）", Color.LightGreen);
                return;
            }
            var target = Storage.HomeFor(rod, bot);
            if (target == null)
            {
                stowing.Remove(s);
                stowedLeft++;
                Log($"[CWP 燃料] {bot.Name} 拿出來的 {what} 找不到地方放（{Storage.HomeReason(rod)}）→ 先帶在身上，留給整理", Color.Orange);
                return;
            }
            var trip = new AIObjectiveMoveItem(bot, rod, manager, null, target)
            {
                // Can't put it in: it stays on the bot (the tidying), never dropped where it stands.
                DropIfFails = false,
                Equip = false
            };
            Executor.Trips.Add(manager, trip, new TripInfo(GearKind.Stow, $"收好{rod.Name}", BurnUpPriority, Cond.None));
            if (!manager.Objectives.Contains(trip))
            {
                stowing.Remove(s);
                return;
            }
            s.Trip = trip;
            s.Tries++;
            s.Target = target;
            s.Since = now;
            string where = $"{target.Item.Name} @ {Storage.HullName(target.Item.CurrentHull)}";
            Log(s.Burns
                ? $"[CWP 燃料] 拿出來的 {what} 還能燒 → {bot.Name} 放回燃料棒的家 {where}（{Storage.HomeReason(rod)}；下次先用它）"
                : $"[CWP 燃料] 用完的 {what} → 回收沒有接手，{bot.Name} 先放進 {where}（{BurnWhyNot(rod)}）", Color.LightBlue);
        }

        /// <summary>For cwp_status: what came out of the reactors and where it went.</summary>
        private static string StowSummary() =>
            stowedHome + stowedEmpty + stowedLeft == 0 ? "" : $"｜拿出來的燃料棒：放回家 {stowedHome} 根、用完的交給回收／收好 {stowedEmpty} 根、留給整理 {stowedLeft} 根";
    }
}
