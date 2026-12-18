using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who runs the ammo (2.21: its free test through the roster; moved out of TurretAmmo.cs, which was at its length limit).</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>
        /// A free hand: not a gunner, no orders, not fighting fire, helping a crewmate, cutting itself free or on
        /// anything ranked above the run. Ranked by loading in its profile, distance, not the medic, not a repair specialist.
        /// </summary>
        private static Character PickRunner(Submarine mainSub, ItemContainer loader)
        {
            Character best = null;
            float bestScore = float.MinValue;
            float priority = RunPriority;
            var need = FreeNeed.Legacy(priority, FreeClaims.Gunner | FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer,
                FreeFlags.MainSub, loader.Item.CurrentHull, WorkClass.Support);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster, the loader's room as the site.
                bool legacy = WorldState.IsAvailable(c) && !Escort.HasActiveOrders(manager) && !Gunnery.IsGunner(c) && !FireFighting.IsAssigned(c) && !BuddyAid.IsHelping(c) &&
                    !SelfRescue.IsBreaching(c) && !OutsideRescue.IsRescuer(c) && !(current != null && current.Priority >= priority);
                if (!RosterSweep.Free(c, need, "TurretAmmo.PickRunner", legacy) || !WorldState.IsAboard(c, mainSub)) { continue; }
                if (!loader.Item.IsInteractable(c)) { continue; }
                if (current is AIObjectiveCombat) { continue; }
                // Survival gear, medicine and anything ranked above the run stay.
                if (Executor.Trips.Active(manager, out var busy) != null && (busy.Kind == GearKind.Dive || busy.Medical || Executor.Trips.PriorityFor(busy) >= priority)) { continue; }
                var profile = Config.GetProfile(c);
                float score = (profile != null && profile.Tasks.Any(t => t.Order == LoadItems) ? 15f : 0f)
                    - Math.Min(Distance(c, loader.Item) / 100f, 25f)
                    - (WorldState.IsCaregiver(c) ? 20f : 0f)
                    - 0.25f * Math.Max(c.GetSkillLevel(MechanicalSkill), c.GetSkillLevel(ElectricalSkill));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }
    }
}
