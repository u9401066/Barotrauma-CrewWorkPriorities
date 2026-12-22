using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What there is to do: everything the bot knows about, also what vanilla never reports to it.</summary>
    internal static partial class TaskSpawner
    {
        private static readonly Dictionary<Type, FieldInfo> ignoreFields = new Dictionary<Type, FieldInfo>();
        private static readonly Dictionary<Character, double> helpNoted = new Dictionary<Character, double>();
        private const double HelpNoteInterval = 120.0;

        private static readonly Identifier RepairMechanical = "repairmechanical".ToIdentifier();
        private static readonly Identifier RepairElectrical = "repairelectrical".ToIdentifier();
        private static readonly Identifier Mechanical = "mechanical".ToIdentifier();
        private static readonly Identifier Electrical = "electrical".ToIdentifier();
        /// <summary>The tag vanilla's refuelitems loads (oxygen dispensers, generators): not the sub-only loading.</summary>
        private static readonly Identifier RefuelableTag = "refuelableitem".ToIdentifier();

        /// <summary>
        /// Non-ordered loops only act on "reported" targets. Vanilla bots report a damaged device only when they
        /// see it below half the repair threshold (≈40%), so worn/smoking devices were never fixed. Every damaged
        /// device, breach, injured crewmate (or player) and intruder the bot knows about (<see cref="Awareness"/>: seen, heard,
        /// told over the radio, shown on a status monitor, alarm) is reported, whatever its condition.
        /// Targets a bot gave up on stay ignored forever in vanilla: critical patients are retried every
        /// <see cref="PatientRetryInterval"/> seconds, and during damage control critical devices and leaks every
        /// <see cref="IgnoreRetryInterval"/> seconds (leaks also after it, while one into a dry room is still open:
        /// <see cref="DamageControl.SealTail"/>).
        /// </summary>
        private static void RevealTargets(AIObjective objective, Character character, bool retryDevices, bool retryLeaks, bool retryPatients)
        {
            if (objective.objectiveManager.IsOrder(objective)) { return; }
            if (objective is AIObjectiveRepairItems repair)
            {
                // A bot only keeps one repair task. With nobody left for the other specialty, or nothing of its own to
                // fix while the other kind waits, it repairs everything (the vanilla skill check still keeps it away
                // from devices it would likely botch).
                var own = repair.Identifier == RepairMechanical ? Mechanical : repair.Identifier == RepairElectrical ? Electrical : Identifier.Empty;
                if (!own.IsEmpty)
                {
                    var other = own == Mechanical ? Electrical : Mechanical;
                    bool otherCovered = WorldState.Covers(own == Mechanical ? RepairElectrical : RepairMechanical);
                    bool help = otherCovered && HelpOther(repair, character, own, other);
                    if (help && repair.RelevantSkill == own && (!helpNoted.TryGetValue(character, out double noted) || Timing.TotalTime >= noted))
                    {
                        helpNoted[character] = Timing.TotalTime + HelpNoteInterval;
                        Log.Line($"[CWP] {character.Name}：沒有{SkillName(own)}裝置要修，先支援{SkillName(other)}維修", Color.LightBlue);
                        Speech.Say(character, Talk.Chatter, Topic.Work, $"沒有{SkillName(own)}裝置要修，我去幫忙修{SkillName(other)}的。", "cwphelprepair", 300f);
                    }
                    repair.RelevantSkill = otherCovered && !help ? own : Identifier.Empty;
                }
                foreach (var item in Item.RepairableItems)
                {
                    if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Knows(character, Awareness.Kind.Device, item)) { continue; }
                    if (AIObjectiveRepairItems.IsValidTarget(item, character)) { repair.ReportedTargets.Add(item); }
                }
                if (retryDevices) { IgnoreList(repair)?.RemoveWhere(DamageControl.IsCritical); }
            }
            else if (objective is AIObjectiveFixLeaks leaks)
            {
                foreach (var gap in Gap.GapList)
                {
                    if (AIObjectiveFixLeaks.IsValidTarget(gap, character) && Awareness.Knows(character, Awareness.Kind.Breach, gap)) { leaks.ReportedTargets.Add(gap); }
                }
                if (retryLeaks && IgnoreList(leaks) is HashSet<Gap> ignored) { RetryLeaks(character, ignored); }
            }
            else if (objective is AIObjectiveRescueAll rescue)
            {
                foreach (var c in Character.CharacterList)
                {
                    // Who is a patient of this bot is Patients' (2.20.7): its own team, and the passengers and dwellers the crew
                    // treats (Patients.InCare); vanilla's same-team filter left them to whoever happened to see them.
                    if (c == character || c.IsDead || !(Patients.SameTeam(c, character) || (Passengers.Settings.Dispatch && Patients.InCare(c, character)))) { continue; }
                    // Hurt enough: down, below the care threshold, or (Neurotrauma) something a known treatment covers or a
                    // serious sign at full vitality, as the crew's awareness counts a patient.
                    // A player's call for first aid about them counts too (2.20.7, Awareness.Asked).
                    // (2.21.0: the one rule, Patients.Hurt, which the work board's Treat publisher asks too.)
                    if (!Patients.Hurt(c, character, objective.objectiveManager)) { continue; }
                    // Vanilla treats a patient out in the water only from out there too.
                    bool reachable = character.Submarine == null
                        ? c.Submarine == null && c.CurrentHull == null
                        : c.CurrentHull != null && character.Submarine.IsEntityFoundOnThisSub(c.CurrentHull, includingConnectedSubs: true, allowDifferentTeam: false, allowDifferentType: true);
                    if (!reachable) { continue; }
                    if (!Awareness.Knows(character, Awareness.Kind.Patient, c)) { continue; }
                    rescue.ReportedTargets.Add(c);
                    // "醫官 X 得知乘客 Y 受傷（第一次受傷後 t 秒）": once per caregiver and injury.
                    if (Patients.Outsider(c)) { Passengers.Learned(character, c); }
                }
                // A rescue given up on (medicine out of reach, patient moved, interrupted) is never retried in vanilla,
                // so a bleeding crewmate, or the bot itself, could be left to die with medicine in the next room. Back on the
                // list only when urgent and the rescue gate would let it go now (RescueGate.Retry: one verdict for both).
                if (retryPatients)
                {
                    IgnoreList(rescue)?.RemoveWhere(c => RescueGate.Retry(character, c));
                }
            }
            else if (objective is AIObjectiveLoadItems loadItems)
            {
                // Loading (turret ammo, racks) is the sub's: our station's containers are never revealed to it, and none of
                // Home & Harbor's machines (they fill themselves). Refuelling (the station's machines) is left as it was.
                // Neither across the dock between the sub and our station: vanilla fetches what it loads on the bot's own side,
                // so a bot on the sub would fill the station's dispenser with the sub's tanks, and one in the station the
                // sub's racks with the station's ammo (an ordinary draw across places, CrossesHome); a target revealed
                // while the bot stood on the other side is taken back.
                bool refuel = loadItems.TargetContainerTags.Contains(RefuelableTag);
                var side = HomeScope.PlaceOf(character.Submarine);
                foreach (var item in Item.ItemList)
                {
                    if (item.Submarine == null || item.GetComponent<ItemContainer>() == null) { continue; }
                    if (character.Submarine != null && !character.Submarine.IsConnectedTo(item.Submarine)) { continue; }
                    if ((!refuel && (HomeScope.PlaceOf(item.Submarine) == HomePlace.Station || HomeScope.IsHarborMachine(item))) ||
                        HomeScope.CrossesHome(side, HomeScope.PlaceOf(item.Submarine)))
                    {
                        loadItems.ReportedTargets.Remove(item);
                        continue;
                    }
                    loadItems.ReportedTargets.Add(item);
                }
            }
            else if (objective is AIObjectiveFightIntruders fight)
            {
                // Vanilla only goes for intruders the bot saw itself; a radio call or a shout counts too.
                RevealIntruders(fight, character, WorldState.Intruders);
                // 2.23.0: the crew left in our station while the sub is away fights what is in there.
                if (Fixes.HomeStationDefence.On && HomeScope.InStation(character)) { RevealIntruders(fight, character, HomeScope.StationIntruders); }
            }
            else if (objective is AIObjectiveCleanupItems cleanup)
            {
                // Vanilla stores a cleaned-up item where it lies: nothing of the other home place, no pen's food (MayTidy, ownership).
                foreach (var item in Item.CleanableItems)
                {
                    if (AIObjectiveCleanupItems.IsItemInsideValidSubmarine(item, character) && HomeScope.MayTidy(item)) { cleanup.ReportedTargets.Add(item); }
                }
            }
        }

        /// <summary>The known intruders of <paramref name="from"/> this bot knows of, as targets of its fight loop.</summary>
        private static void RevealIntruders(AIObjectiveFightIntruders fight, Character character, IReadOnlyList<Character> from)
        {
            foreach (var c in from)
            {
                if (Awareness.Knows(character, Awareness.Kind.Intruder, c) && AIObjectiveFightIntruders.IsValidTarget(c, character, fight.TargetCharactersInOtherSubs))
                {
                    fight.ReportedTargets.Add(c);
                }
            }
        }

        /// <summary>
        /// Nothing of the bot's own kind is waiting (all fixed, out of its skill, or someone else is on it) while devices
        /// of the other kind are: pitch in instead of idling. A device of the other kind already started gets finished.
        /// </summary>
        private static bool HelpOther(AIObjectiveRepairItems repair, Character character, Identifier own, Identifier other)
        {
            if (repair.SubObjectives.FirstOrDefault() is AIObjectiveRepairItem current && current.Item != null && !NeedsSkill(current.Item, own))
            {
                return true;
            }
            bool otherWaiting = false;
            foreach (var item in Item.RepairableItems)
            {
                if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Knows(character, Awareness.Kind.Device, item)) { continue; }
                if (!AIObjectiveRepairItems.IsValidTarget(item, character) || DamageControl.WaitsForPumps(item)) { continue; }
                if (item.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != character)) { continue; }
                // Skill too low for it (vanilla gate): the bot would only stand there.
                if (AIObjectiveRepairItems.GetTargetPriority(item, character, AIObjectiveRepairItems.RequiredSuccessFactor) <= 0f) { continue; }
                if (NeedsSkill(item, own)) { return false; }
                if (NeedsSkill(item, other)) { otherWaiting = true; }
            }
            return otherWaiting;
        }

        private static bool NeedsSkill(Item item, Identifier skill) =>
            item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == skill));

        private static string SkillName(Identifier skill) => skill == Mechanical ? "機械" : skill == Electrical ? "電子" : skill.Value;

        /// <summary>The loop's own list of targets it gave up on (vanilla never retries them); also cleared for a Treat lease (Patients.Board).</summary>
        internal static HashSet<T> IgnoreList<T>(AIObjectiveLoop<T> loop)
        {
            var type = loop.GetType();
            if (!ignoreFields.TryGetValue(type, out var field))
            {
                field = AccessTools.Field(type, "ignoreList");
                ignoreFields[type] = field;
            }
            return field?.GetValue(loop) as HashSet<T>;
        }
    }
}
