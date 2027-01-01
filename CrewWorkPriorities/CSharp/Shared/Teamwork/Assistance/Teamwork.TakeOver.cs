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
            ReviewRepair(now);
            foreach (var item in Item.RepairableItems.Where(i => !i.Removed && HomeScope.IsHome(i.Submarine)).OrderBy(i => HomeScope.PlaceOf(i.Submarine) == HomePlace.Station ? 1 : 0))
            {
                foreach (var r in item.Repairables)
                {
                    if (r.CurrentFixer is not Character fixer || !fixer.OnOurTeam() || r.CurrentFixerAction != Repairable.FixActions.Repair) { continue; }
                    if (fixer.IsPlayer) { ObserveRepair(fixer, item, r, now); continue; }
                    if (!fixer.IsBot) { continue; }
                    float mine = r.DegreeOfSuccess(fixer);
                    if (mine >= GoodEnough || !StillHelps(item, fixer)) { continue; }
                    string key = $"takeover:{item.ID}";
                    if (Busy(key, now)) { continue; }
                    // Damage control: the reactor only changes hands with its power job; nobody is pulled off a job of theirs.
                    if (!Dispatch.AllowsTakeOver(fixer, item)) { continue; }
                    Func<Character, bool> accept = c => r.DegreeOfSuccess(c) >= Math.Max(mine + Settings.SkillGap, GoodEnough) && !Fixing(c) && !Dispatch.Busy(c, item) &&
                        Dispatch.MayRepairAt(c, item, quiet: true);
                    // 2.22.8 (K4, helpboard): the board picks the specialist by PickHelper's rules (Teamwork.Help.cs).
                    if (HelpOnBoard)
                    {
                        OfferHelp(Kind.TakeOver, key, fixer, item, TakeOverPriority, TakeOverCooldown, item.Name, $"修 {item.Name} 的成功率只有 {mine:P0}", accept, now);
                        continue;
                    }
                    if (HelpToVanilla) { continue; }
                    var helper = PickHelper(item.WorldPosition, TakeOverPriority, accept,
                        c => Distance(c.WorldPosition, item.WorldPosition) - r.DegreeOfSuccess(c) * 1000f, except: fixer);
                    if (helper == null) { continue; }
                    // 2.22.2 (K4, SPEC M5): vanilla's single repair run by the actuator at the take-over's value (AIObjectiveCrewRepair is gone).
                    var objective = Actuator.Run(helper, TakeOverActuation(helper, item), () => TakeOverPriority, "技能接手", $"接手修 {item.Name}");
                    if (objective == null) { continue; }
                    float theirs = r.DegreeOfSuccess(helper);
                    Start(Kind.TakeOver, key, helper, fixer, item, objective, item.Name, TakeOverCooldown, now);
                    Dispatch.HandOver(fixer, helper, item);
                    Log.Line($"[CWP 協作] 技能接手：{fixer.Name} 在修 {item.Name}（成功率 {mine:P0}）→ {helper.Name}（{theirs:P0}）去接手", Color.LightBlue);
                    Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{fixer.DisplayName}，{item.Name}我比較熟，我來修，你去忙別的。", $"cwptakeover{item.ID}", 120f, fresh: true);
                    return;
                }
            }
        }

        /// <summary>
        /// 2.26.0 (F5): a better hand at <paramref name="fixer"/>'s repair still changes something: he is at it, and the device is
        /// below vanilla's repair threshold (above it is an overhaul: done in seconds, and nothing hangs on the skill). On 12-23
        /// "I know the supercapacitor better, I'll do it" came a second after it was finished, by a bot 29 s away.
        /// </summary>
        private static bool StillHelps(Item item, Character fixer) =>
            !Upkeep.OnlyOverhaul(item) && item.Repairables.Any(r => r.CurrentFixer == fixer && r.CurrentFixerAction == Repairable.FixActions.Repair);

        /// <summary>The crew-list label of a take-over (vanilla's repair order).</summary>
        private static readonly Identifier RepairLabel = "repairsystems".ToIdentifier();

        /// <summary>
        /// A take-over's actuation: <c>new AIObjectiveRepairItem(helper, item, mgr, 1, isPriority: true)</c> (ds 89132: no skill
        /// gate, to full condition, as AIObjectiveCrewRepair's own sub-objective was), the repair tool let go when it stops.
        /// </summary>
        private static Actuation TakeOverActuation(Character helper, Item item) => new Actuation
        {
            Label = RepairLabel,
            Make = (_, manager) => new AIObjectiveRepairItem(helper, item, manager, 1f, isPriority: true),
            OnStop = (_, _) => Actuator.LetGo(helper, item),
        };

        private static bool Fixing(Character c) => c.SelectedItem?.Repairables.Any(r => r.CurrentFixer == c) == true;
    }
}
