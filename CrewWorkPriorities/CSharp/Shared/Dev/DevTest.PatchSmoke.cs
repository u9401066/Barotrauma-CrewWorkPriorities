// 2.22.2 K3 (SPEC-2.22.2 M3/M4 acceptance, ADDENDUM §15.4): the live check's group "敵我、補丁與敵船" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print; the enemy vessel's part is
// DevTest.EnemyVesselSmoke.cs.
using Barotrauma;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "敵我、補丁與敵船" (2.22.2, K3): the patch diet, friend or foe, places, the enemy vessel.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The vanilla methods several CWP modules may still patch after M4 (SPEC-2.22.2 M4: the medical ones until 2.22.4;
        /// ADDENDUM C9 Inventory.PutItem's skipping prefixes; AIObjective.CalculatePriority left the list at the 2.22.2 merge,
        /// K4 having deleted the overhaul postfix, M5; AIObjectiveRescue.* and Item.ApplyTreatment left it at the 2.22.6 K2 merge:
        /// one CWP host per method, RescuePatches and TreatPatches). 2.26.0.1: AIObjectiveGetItem.FindTargetItem, SuitChoice for diving
        /// gear and PreciousRounds after it for a turret's loader, never both for one search. "Type.*" allows every method of the type.
        /// </summary>
        private static readonly string[] MultiPatchAllowed =
        {
            "AIObjectiveRescueAll.*", "Inventory.PutItem", "AIObjectiveGetItem.FindTargetItem",
        };

        /// <summary>The group "敵我、補丁與敵船".</summary>
        private static void PatchSmoke()
        {
            PatchDietCheck();
            SidesCheck();
            PlaceCheck();
            EnemyVesselSmoke();
        }

        /// <summary>
        /// M4: CWP's patches as Harmony holds them now (one per patching class and method); a method patched from more than one
        /// class is in the allow list.
        /// </summary>
        private static void PatchDietCheck()
        {
            var targets = CompatReport.Targets;
            if (targets.Count == 0) { return; }
            int patches = 0;
            var extra = new List<string>();
            foreach (var (method, _) in targets)
            {
                var info = Harmony.GetPatchInfo(method);
                if (info == null) { continue; }
                var hosts = new HashSet<Type>();
                foreach (var p in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers))
                {
                    if (p.owner == Patcher.HarmonyId && p.PatchMethod?.DeclaringType is Type host) { hosts.Add(host); }
                }
                patches += hosts.Count;
                if (hosts.Count > 1 && !Allowed(method)) { extra.Add($"{method.DeclaringType?.Name}.{method.Name}（{string.Join("、", hosts.Select(h => h.Name))}）"); }
            }
            Check($"補丁 {patches} 個（原版方法 {targets.Count} 個），同一方法多個 CWP 補丁：只剩允許清單", extra.Count == 0,
                extra.Count == 0 ? "" : $"清單外：{string.Join("；", extra.Take(6))}");
        }

        /// <summary>The method is in <see cref="MultiPatchAllowed"/>.</summary>
        private static bool Allowed(MethodBase method)
        {
            string type = method.DeclaringType?.Name ?? "";
            foreach (var entry in MultiPatchAllowed)
            {
                if (entry == $"{type}.*" || entry == $"{type}.{method.Name}") { return true; }
            }
            return false;
        }

        /// <summary>
        /// M3: Sides against vanilla (HumanAIController.IsFriendly, ds_all.cs 74184 @ v1.15.40.0) on this round's humans, leaving
        /// out vanilla's situational cases (husks, prisoners, hostile escortees, a pacified attacker): whom Sides calls hostile
        /// vanilla never calls friendly; a crewmate of the bot's team is vanilla's friend; whom Sides calls hostile to the crew
        /// vanilla calls no friend. Team2 is never crew outside PvP while we are Team1 (C24).
        /// </summary>
        private static void SidesCheck()
        {
            var bots = Character.CharacterList.Where(Config.IsManagedBot).Take(4).ToList();
            if (bots.Count == 0) { return; }
            var wrong = new List<string>();
            foreach (var bot in bots)
            {
                foreach (var other in Character.CharacterList)
                {
                    if (other == bot || other.Removed || other.IsDead || !other.IsHuman || other.IsHusk || other.IsPrisoner || other.IsHostileEscortee ||
                        other.ForceDisableTargetingTimer > 0f) { continue; }
                    bool friendly = Sides.Friendly(bot, other); // vanilla HumanAIController.IsFriendly itself
                    if (Sides.Hostile(bot, other) && friendly) { wrong.Add($"{bot.Name}→{other.Name}：Sides 說敵、原版說友"); }
                    else if (Sides.IsCrew(other) && other.TeamID == bot.TeamID && !friendly) { wrong.Add($"{bot.Name}→{other.Name}：同隊船員，原版說不是朋友"); }
                    else if (Sides.HostileToCrew(other) && friendly) { wrong.Add($"{bot.Name}→{other.Name}：Sides 說是船員的敵人、原版說友"); }
                }
            }
            Check("敵我：Sides 和原版 IsFriendly 一致（倒地、寵物、上銬、友善 NPC 是列出的例外）", wrong.Count == 0, string.Join("；", wrong.Take(6)));
            if (OurTeam.Team != CharacterTeamType.Team1) { return; }
            var team2 = Character.CharacterList.Where(c => !c.Removed && c.TeamID == CharacterTeamType.Team2 && Sides.IsCrew(c)).Select(c => c.Name).ToList();
            Check("敵我：Team2 不算船員", team2.Count == 0, string.Join("、", team2.Take(6)));
        }

        /// <summary>
        /// §19.2: everyone in a room of a home sub is at Home; a character in no room is in the Water; an enemy vessel's team
        /// is never ours.
        /// </summary>
        private static void PlaceCheck()
        {
            var wrong = new List<string>();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman) { continue; }
                var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
                var place = Sides.PlaceOf(c);
                if (hull == null && place != CrewWorkPriorities.Place.Water) { wrong.Add($"{c.Name} 不在房間裡卻是 {place}"); }
                if (hull != null && HomeScope.PlaceOf(hull.Submarine) == HomePlace.Sub && place != CrewWorkPriorities.Place.Home) { wrong.Add($"{c.Name} 在自己船上卻是 {place}"); }
            }
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || !Sides.IsEnemyVessel(sub)) { continue; }
                if (sub.TeamID == OurTeam.Team) { wrong.Add($"敵船 {sub.Info?.Name} 是我們的隊伍 {sub.TeamID}"); }
            }
            Check("地點：自己船上是 Home、船外是 Water；敵船不是我們的隊伍", wrong.Count == 0, string.Join("；", wrong.Take(6)));
        }
    }
}
