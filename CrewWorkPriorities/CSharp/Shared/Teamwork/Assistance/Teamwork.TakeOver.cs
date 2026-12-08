using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A specialist takes over a repair somebody is bad at: at home, the sub's repairs first, our station's (while it is
    /// home) only by the station's gate (<see cref="HomeScope.WhyNotAt"/>).
    /// </summary>
    internal static partial class Teamwork
    {
        private static void ScanTakeOver(Submarine mainSub, double now)
        {
            foreach (var item in Item.RepairableItems.Where(i => !i.Removed && HomeScope.IsHome(i.Submarine)).OrderBy(i => HomeScope.PlaceOf(i.Submarine) == HomePlace.Station ? 1 : 0))
            {
                foreach (var r in item.Repairables)
                {
                    if (r.CurrentFixer is not Character fixer || !fixer.IsBot || !fixer.IsOnPlayerTeam || r.CurrentFixerAction != Repairable.FixActions.Repair) { continue; }
                    float mine = r.DegreeOfSuccess(fixer);
                    if (mine >= GoodEnough) { continue; }
                    string key = $"takeover:{item.ID}";
                    if (Busy(key, now)) { continue; }
                    // Damage control: the reactor only changes hands with its power job; nobody is pulled off a job of theirs.
                    if (!Dispatch.AllowsTakeOver(fixer, item)) { continue; }
                    var helper = PickHelper(item.WorldPosition, TakeOverPriority,
                        c => r.DegreeOfSuccess(c) >= Math.Max(mine + Settings.SkillGap, GoodEnough) && !Fixing(c) && !Dispatch.Busy(c, item) &&
                            Dispatch.MayRepairAt(c, item, quiet: true),
                        c => Distance(c.WorldPosition, item.WorldPosition) - r.DegreeOfSuccess(c) * 1000f, except: fixer);
                    if (helper == null) { continue; }
                    var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
                    var objective = new AIObjectiveCrewRepair(helper, manager, item, TakeOverPriority);
                    float theirs = r.DegreeOfSuccess(helper);
                    Start(Kind.TakeOver, key, helper, fixer, item, objective, item.Name, TakeOverCooldown, now);
                    Dispatch.HandOver(fixer, helper, item);
                    DebugConsole.NewMessage($"[CWP 協作] 技能接手：{fixer.Name} 在修 {item.Name}（成功率 {mine:P0}）→ {helper.Name}（{theirs:P0}）去接手", Color.LightBlue);
                    Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{fixer.DisplayName}，{item.Name}我比較熟，我來修，你去忙別的。", $"cwptakeover{item.ID}", 120f, fresh: true);
                    return;
                }
            }
        }

        private static bool Fixing(Character c) => c.SelectedItem?.Repairables.Any(r => r.CurrentFixer == c) == true;
    }
}
