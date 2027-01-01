using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Read-only sortie advice. A briefing never publishes work, changes orders or reserves a hand.</summary>
    internal static partial class Boarding
    {
        /// <summary>Guards only: the human leader, shipboard coordinator and medical cover have separate jobs.</summary>
        internal readonly struct AssaultPlan
        {
            public readonly int Fighters, Escorts, Available, TargetId;
            public readonly bool Blocked, TargetKnown, Firing;
            public readonly string Target, Roles, Risk, Candidates;
            public int MissingGuards => Math.Max(0, Fighters - Escorts);
            public bool Assembled => TargetKnown && !Blocked && !Firing && MissingGuards == 0;

            internal AssaultPlan(int fighters, int escorts, int available, int targetId, bool blocked, bool firing,
                string target, string roles, string risk, string candidates = "")
            {
                Fighters = Math.Max(1, fighters);
                Escorts = escorts;
                Available = available;
                TargetId = targetId;
                TargetKnown = targetId > 0;
                Blocked = blocked || !TargetKnown;
                Firing = firing;
                Target = target;
                Roles = roles;
                Risk = risk;
                Candidates = candidates;
            }
        }

        /// <summary>The location alone says nothing about allegiance. In particular None is not an opposing crew.</summary>
        internal static bool AssaultOpponent(CharacterTeamType ours, CharacterTeamType theirs, bool friendly) =>
            !friendly && ((ours == CharacterTeamType.Team1 && theirs == CharacterTeamType.Team2) ||
                          (ours == CharacterTeamType.Team2 && theirs == CharacterTeamType.Team1));

        /// <summary>A moving contact's old bearing cannot establish which station it occupies today.</summary>
        internal static bool AssaultContact(bool station, IncidentState? state, bool verifiedHuman, bool awareness) =>
            station ? verifiedHuman :
            (awareness || verifiedHuman) && state is IncidentState.Detected or IncidentState.Unstaffed or
                IncidentState.Assigned or IncidentState.Working or IncidentState.Contained or IncidentState.Recovered;

        /// <summary>
        /// A foreign station has no enemy-vessel incident. Require a current visual from aboard, of an able hostile
        /// human on the station's own side. Neither a monster nor a visiting bandit can change a station's allegiance.
        /// With awareness disabled the distance-only sonar fallback cannot certify an otherwise unseen target either.
        /// </summary>
        private static bool AssaultWitness(Submarine target, Character officer)
        {
            foreach (var contact in Character.CharacterList)
            {
                if (contact?.CurrentHull?.Submarine != target || contact.TeamID != target.TeamID || contact.InvisibleTimer > 0f ||
                    !Sides.AbleHostile(contact) || !HomeScope.HostileHere(contact)) { continue; }
                foreach (var eye in Character.CharacterList)
                {
                    if (!WorldState.IsAble(eye) || !eye.IsHuman || !WorldState.IsCrewSub(eye.CurrentHull?.Submarine) ||
                        (eye.IsPlayer && !Players.Able(eye)) || Vector2.DistanceSquared(eye.WorldPosition, contact.WorldPosition) > NearReach * NearReach) { continue; }
                    if (!Awareness.SeesThroughWindows(eye, contact)) { continue; }
                    // A cue may prompt a check. Only the officer's own sight or a usable report can confirm it.
                    if (officer == null || eye == officer) { return true; }
                    if (!Awareness.CanReport(eye.IsUnconscious, eye.SpeechImpediment)) { continue; }
                    if ((eye.CurrentHull == officer.CurrentHull && Vector2.DistanceSquared(eye.WorldPosition, officer.WorldPosition) <= NearReach * NearReach) ||
                        (ChatMessage.CanUseRadio(eye, out var radio) && Awareness.Receives(officer, radio))) { return true; }
                }
            }
            return false;
        }

        /// <summary>Same selection for the initial request and its arrival check. Never read an enemy crew manifest.</summary>
        private static Submarine AssaultTarget(bool station, out IncidentState? state, Character officer = null)
        {
            state = null;
            if (!Config.Enabled || !Config.IsAuthority || (!station && !IncidentBook.Enabled(IncidentKind.EnemyVessel))) { return null; }
            Submarine found = null;
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || sub.Removed || sub.ID == 0 || (found != null && sub.ID >= found.ID) ||
                    !AssaultOpponent(OurTeam.Team, sub.TeamID, WorldState.IsFriendlyOutpost(sub))) { continue; }
                if ((station && sub.Info?.IsOutpost != true) || Sides.PlaceOf(sub) != (station ? Place.Outpost : Place.EnemyVessel)) { continue; }
                var report = station ? null : IncidentBook.State(IncidentKind.EnemyVessel, sub.ID);
                if (!station && report == null) { continue; }
                bool seen = (station || !Awareness.Enabled) && AssaultWitness(sub, officer);
                if (!AssaultContact(station, report, seen, Awareness.Enabled)) { continue; }
                found = sub;
                state = report;
            }
            return found;
        }

        /// <summary>Cheap trigger: no crew allocation, equipment inventory or risk appraisal without a target.</summary>
        internal static int KnownAssaultTarget(bool station) => AssaultTarget(station, out _)?.ID ?? 0;

        /// <summary>Distinct people for this advice only. Only people actually kept aboard count against keepaboard.</summary>
        internal sealed class AssaultCrew
        {
            private readonly HashSet<int> seen = new HashSet<int>();
            private readonly List<(int Id, string Name, float Skill)> candidates = new List<(int, string, float)>();
            internal readonly List<string> Guards = new List<string>();
            internal string Medic { get; private set; }
            private int staying;

            internal AssaultCrew(int officer, int leader)
            {
                seen.Add(leader);
                if (officer > 0 && seen.Add(officer)) { staying++; }
            }

            internal void Consider(int id, string name, float skill, bool onTeam, bool guard, bool medic)
            {
                if (id <= 0 || !seen.Add(id)) { return; }
                if (onTeam)
                {
                    if (guard) { Guards.Add(name); }
                    return;
                }
                if (medic)
                {
                    staying++;
                    Medic ??= name;
                    return;
                }
                candidates.Add((id, name, skill));
            }

            internal int Available(int keep) => Math.Max(0, candidates.Count - Math.Max(0, keep - staying));
            internal bool Holds(int keep) => staying + candidates.Count >= keep;

            internal string Suggestions(int needed, int keep)
            {
                int n = Math.Min(needed, Available(keep));
                if (n <= 0) { return ""; }
                candidates.Sort((a, b) => a.Skill != b.Skill ? b.Skill.CompareTo(a.Skill) : a.Id.CompareTo(b.Id));
                var names = new string[n];
                for (int i = 0; i < n; i++) { names[i] = candidates[i].Name; }
                return string.Join("、", names);
            }
        }

        /// <summary>Only the existing escort may satisfy its own order. A second order or another duty still wins.</summary>
        private static bool AssaultDuty(Character bot, Character leader, AIObjectiveEscort escort, List<BoardLease> held)
        {
            if (bot.AIController is not HumanAIController ai || ai.ObjectiveManager == null || ai.ObjectiveManager.ForcedOrder != null ||
                MedicDuty.RescueTarget(ai) != null || ai.ObjectiveManager.CurrentObjective is AIObjectiveRescue) { return true; }
            foreach (var order in ai.ObjectiveManager.CurrentOrders)
            {
                if (escort == null || order?.Objective != escort) { return true; }
            }
            Leases.AllInto(bot, held);
            foreach (var lease in held)
            {
                if (lease.Live && (escort == null || lease.Kind != WorkKind.Boarding || lease.Key.Target != leader.ID)) { return true; }
            }
            return false;
        }

        /// <summary>A suggestion is below ship and life work. A prior escort is never a new candidate or spare watch.</summary>
        private static AssaultCrew AssaultHands(Character officer, Character leader)
        {
            var group = new AssaultCrew(officer?.ID ?? 0, leader?.ID ?? 0);
            var held = new List<BoardLease>();
            var need = new FreeNeed(WorkKind.Boarding, WorkClass.Support, float.NaN, null, FreeFlags.Far | FreeFlags.BothHands,
                FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.FireTeam | FreeClaims.Rescuer | FreeClaims.Buddy |
                FreeClaims.Breach | FreeClaims.Duty | FreeClaims.Post | FreeClaims.Gunner | FreeClaims.Helper | FreeClaims.Refueling | FreeClaims.Trip);
            foreach (var bot in Roster.Bots)
            {
                if (bot == null || bot.Removed || bot == leader || bot == officer || !bot.IsHuman || bot.IsPlayer) { continue; }
                var escort = Escort.Of(bot);
                bool aboard = WorldState.IsCrewSub(bot.CurrentHull?.Submarine);
                if (escort == null ? !aboard : leader == null || escort.Charge != leader || escort.Returning || escort.Evacuating ||
                    escort.IsDragging || escort.Treating != null || escort.Avoiding || escort.Abandon) { continue; }
                if (AssaultDuty(bot, leader, escort, held) || Roster.LightDuty(bot) ||
                    !Roster.Free(bot, escort == null ? need : need.With(FreeFlags.AllowOrdered))) { continue; }
                bool medic = WorldState.IsCaregiver(bot);
                bool guard = !medic && escort?.Role == EscortRole.Guard &&
                    (aboard ? Armory.FieldGun(bot) != null : escort.CanCover);
                group.Consider(bot.ID, bot.Name, bot.GetSkillLevel(Tags.WeaponsSkill), escort != null, guard, medic);
            }
            return group;
        }

        /// <summary>Working is the same crossfire hold as the boarding offer, including our ship firing at theirs.</summary>
        internal static string AssaultDanger(bool station, IncidentState? state, bool barred, bool emergency)
        {
            if (!station && state == IncidentState.Working) { return "敵船交火中，等雙方停火"; }
            if (!station && state is not (IncidentState.Contained or IncidentState.Recovered)) { return "敵船尚未確認壓制"; }
            if (barred) { return "暫停出艙，先等射界安全"; }
            if (emergency) { return "先處理急救、入侵或損管警報"; }
            return "";
        }

        /// <summary>Do not ground a departing crew for a detached outpost's own fire or patient.</summary>
        private static bool AssaultAlarm(IncidentKind kind)
        {
            if (!IncidentBook.Open(kind)) { return false; }
            var alerts = new List<(int Key, IncidentState State)>();
            IncidentBook.Of(kind, alerts);
            foreach (var (key, state) in alerts)
            {
                if (state is not (IncidentState.Detected or IncidentState.Unstaffed or IncidentState.Assigned or IncidentState.Working)) { continue; }
                if (kind == IncidentKind.Casualty)
                {
                    if (Entity.FindEntityByID((ushort)key) is Character patient && (!HomeScope.InStation(patient) || HomeScope.IsAtHome(patient))) { return true; }
                }
                else if (Leases.HullOf(key) is Hull room && HomeScope.IsHome(room.Submarine)) { return true; }
            }
            return false;
        }

        private static bool AssaultEmergency() => WorldState.Holds(Cond.Boarded) || DamageControl.Level >= 2 ||
            AssaultAlarm(IncidentKind.Casualty) || AssaultAlarm(IncidentKind.Fire) || AssaultAlarm(IncidentKind.Breach) ||
            WorkBoard.DeadLetterAboard();

        /// <summary>Estimate the party the leader can assemble. Supplies and the player's actual escort orders are separate.</summary>
        internal static AssaultPlan PlanAssault(Character officer, Character leader, bool station)
        {
            int wanted = Math.Max(1, (int)Math.Round(Fixes.BoardHands.Value));
            var target = AssaultTarget(station, out var state, officer);
            if (target == null)
            {
                return new AssaultPlan(wanted, 0, 0, 0, true, false, station ? "尚無確認敵對的站點" : "尚無確認的敵船",
                    "先確認目標", "沒有可用的敵情報告");
            }
            bool firing = state == IncidentState.Working;
            string label = $"{(station ? "敵對站點" : "敵船")} {target.Info?.Name ?? $"#{target.ID}"}";
            if (!Players.Able(leader) || !CombatRoles.OfficerOnWatch(officer) || officer == leader || !Roster.Fresh || Roster.Unfit(officer))
            {
                return new AssaultPlan(wanted, 0, 0, target.ID, true, firing, label, "尚未編組", "先確認帶隊玩家、留守軍官與船員名冊");
            }
            var team = AssaultHands(officer, leader);
            int keep = Math.Max(1, Escort.Settings.KeepAboard);
            int available = team.Available(keep);
            int guards = team.Guards.Count;
            int fighters = Math.Max(wanted, guards);
            string names = team.Suggestions(fighters - guards, keep);
            string roles = $"可戰護衛 {guards}/{fighters} 人，另可補 {available} 人，至少留船 {keep} 人";
            roles += team.Medic != null ? $"，留船救護 {team.Medic}" : "，尚缺留船醫護";
            if (guards > 0) { roles += $"\n已編護衛 {string.Join("、", team.Guards)}"; }
            if (names.Length > 0) { roles += $"\n建議護衛 {names}（待下令）"; }
            string risk = AssaultDanger(station, state, StayInside.Holds != null ||
                IncidentBook.Any(IncidentKind.EnemyVessel, IncidentState.Working), AssaultEmergency());
            if (risk.Length == 0 && !team.Holds(keep)) { risk = "留守人手不足"; }
            if (risk.Length == 0 && guards + available < fighters) { risk = $"護衛不足，還差 {fighters - guards - available} 人"; }
            bool blocked = risk.Length != 0;
            if (!blocked) { risk = station ? "已目視敵方人員，站內情況未明" : "敵船已壓制，艙內情況未明"; }
            return new AssaultPlan(fighters, guards, available, target.ID, blocked, firing, label, roles, risk, names);
        }
    }
}
