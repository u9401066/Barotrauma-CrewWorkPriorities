using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A mission that brings people back alive (<see cref="Patients.RescueMission"/>: an escort, hostages, NTCS Mission
    /// Expansion's crew rescue). In play the survivor of a crew rescue was brought aboard in arrest, bled out from an
    /// internal bleeding the wreck had given him, and the sub had no AED and one adrenaline. Now, once a round, shortly
    /// after the start, the medic says what to take along (blood, the heart's drug, a defibrillator: the best known for
    /// blood loss, cardiac arrest and fibrillation), that the wounded are treated where they lie before the drag, and what
    /// of it is aboard and what is missing ("[CWP 急救] 任務…"); when a player leaves the sub while it is on, the reminder
    /// goes to them once more. 2.26.0 (play 12-23): only while somebody is still to be brought in (<see cref="Patients.SomeoneAway"/>;
    /// an escort's people were sitting in our own boat, and the player who went out to four breaches was told to take blood
    /// along for them): with an escort all aboard the medic only says once whom we have with us. And only blood that fits.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>Seconds after the round start before the brief (the missions and the crew are set up by then).</summary>
        private const double BriefAfter = 20.0;
        private const double OutingEvery = 600.0;
        private static readonly Identifier BloodLoss = "bloodloss".ToIdentifier();
        private static ref double roundStart => ref Mine.roundStart;
        private static ref double lastOuting => ref Mine.lastOuting;
        private static ref bool briefed => ref Mine.briefed;
        /// <summary>The guests of an escort have been announced (once a round).</summary>
        private static ref bool guestsSaid => ref Mine.guestsSaid;
        private static ref string briefMission => ref Mine.briefMission;
        /// <summary>One reminder is heard by everyone on the radio: another player heading out within this long (s) needs none of his own.</summary>
        private const double OutingTogether = 30.0;
        private static HashSet<Character> outside => Mine.outside;
        /// <summary>When each player last had the reminder (2.25.1: each has his own; before, one player's kept it from the others).</summary>
        private static Dictionary<Character, double> outingTold => Mine.outingTold;

        private static void MissionBrief(double now)
        {
            if (Submarine.MainSub == null) { return; }
            if (double.IsNaN(roundStart)) { roundStart = now; }
            // R20 hold: the mission brief waits BriefAfter from the round start
            if (now - roundStart < BriefAfter) { return; }
            var mission = Patients.RescueAhead();
            if (!guestsSaid) { guestsSaid = Guests(); }
            if (mission != null && !briefed && Brief(mission, null))
            {
                briefed = true;
                briefMission = Patients.Name(mission);
            }
            // A player heading out (in the water, or in another sub: the wreck) while it is on.
            foreach (var c in Character.CharacterList)
            {
                if (!Patients.IsPlayerPatient(c) || !Patients.IsCrew(c)) { continue; }
                bool away = c.Submarine == null || !HomeScope.IsHome(c.Submarine);
                if (!away) { outside.Remove(c); continue; }
                // Nobody to bring back: nothing to remind him of (he hears it if someone falls out while he is there).
                if (mission == null) { continue; }
                if (!outside.Add(c) || (outingTold.TryGetValue(c, out double told) && now - told < OutingEvery)) { continue; }
                outingTold[c] = now;
                if (now - lastOuting < OutingTogether) { continue; }
                lastOuting = now;
                Brief(mission, c);
            }
        }

        /// <summary>Who briefs: a caregiver at home who can talk, else any of our bots there (null: nobody).</summary>
        private static Character Briefer() => Speech.Anyone(WorldState.IsCaregiver, c => Config.IsManagedBot(c) && HomeScope.IsAtHome(c));

        /// <summary>An escort with everybody aboard: a caregiver says once who travels with us. False: no caregiver to say it yet, or no such mission.</summary>
        private static bool Guests()
        {
            if (Patients.EscortAboard() == null || Passengers.Aboard().ToList() is not { Count: > 0 } guests ||
                Briefer() is not Character speaker || !WorldState.IsCaregiver(speaker)) { return false; }
            Speech.Say(speaker, Talk.Report, Topic.Medic, Lines.Get("care.guests", "這趟有客人同行：[names]。誰受傷了就叫他來找我。", ("names", Party.Names(guests))), "cwpguests", 300f, crew: true);
            return true;
        }

        /// <summary>
        /// The brief (<paramref name="player"/>: the one heading out, the reminder): each thing once, what is aboard with how many
        /// there are (in words: "take O- ×19" would ask him to carry nineteen), what isn't in a sentence of its own. False:
        /// nobody to say it.
        /// </summary>
        private static bool Brief(Mission mission, Character player)
        {
            if (Briefer() is not Character speaker) { return false; }
            var away = Patients.StillAway(mission).Take(2).ToList();
            var take = TakeAlong(away.Count == 1 ? BloodTypes.Known(away[0]) : null);
            var have = take.Where(t => t.Aboard > 0).Select(t => $"{t.Name}（船上 {t.Aboard}）").ToList();
            var missing = take.Where(t => t.Aboard == 0).Select(t => t.Name).ToList();
            string names = have.Count > 0 ? string.Join("、", have) : "急救用品";
            CrewWorkPriorities.Log.Line($"[CWP 急救] 任務「{Patients.Name(mission)}」要把人活著帶回來{(player != null ? $"，{player.Name} 出去了" : "")} → 帶 {names}；找到人先就地處理（CPR、止血、輸血）再拖回船" +
                $"{(missing.Count > 0 ? $"｜缺：{string.Join("、", missing)}" : "")}｜{speaker.Name} 說", missing.Count > 0 ? Color.Orange : Color.LightGreen);
            string stock = missing.Count > 0 ? $"船上沒有{string.Join("、", missing)}。" : "";
            string text = player != null
                ? $"{player.DisplayName}，出去救人的話帶{names}，找到人先就地處理再拖回來。{stock}"
                : $"這趟要把人活著帶回來：出去救人帶{names}，找到人先就地 CPR、止血、輸血，再拖回船。{stock}";
            // 2.22.2 review (spec-9): to a player heading out, only while nobody shoots at him (§20.3; he is away by design).
            Speech.SayTo(speaker, player, Talk.Report, Topic.Medic, text, player != null ? $"cwpmissionout{player.ID}" : "cwpmissionbrief", 300f, crew: player == null, awayOk: true);
            return true;
        }

        /// <summary>
        /// What to take along to save someone: the best known (by effect) consumable for blood loss, the best for a cardiac
        /// arrest and the best device for fibrillation (with Neurotrauma: a blood pack, adrenaline, the AED), with how many
        /// are aboard. Read from what is loaded, not by name: other medical mods' items count the same way. 2.26.0: only blood
        /// that may go to <paramref name="type"/> (null: not known, O- only; play 12-23 named six packs of AB-).
        /// </summary>
        internal static List<(Identifier Item, string Name, int Aboard)> TakeAlong(string type)
        {
            var list = new List<(Identifier, string, int)>();
            void Best(Identifier affliction, bool device)
            {
                var r = MedicalKnowledge.RemediesFor(affliction).FirstOrDefault(x => x.From < 999f && string.IsNullOrEmpty(x.Requires) && ItemPrefab.Prefabs.ContainsKey(x.Item) &&
                    !ItemBans.Banned(x.Item) && MedicalKnowledge.IsReusable(x.Item) == device && RescueGate.FitsBloodType(x.Item, type) && !list.Any(l => l.Item1 == x.Item));
                if (r != null) { list.Add((r.Item, ItemName(r.Item), MedicalKnowledge.CountAboard(r.Item))); }
            }
            Best(BloodLoss, false);
            Best(CardiacArrestId, false);
            Best(FibrillationId, true);
            return list;
        }

        private static string MissionSummary() => briefMission != null ? $"｜救人任務「{briefMission}」已提醒" : "";
    }
}
