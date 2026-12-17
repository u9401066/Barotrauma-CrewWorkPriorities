using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 增援 (2.20.2). In play the player went down outside with one guard against eight fish: four of the crew stood by
    /// aboard and nobody came, because "an escort out there takes care of it" and a rescue from the sub waits until no
    /// hostile is near. When a party out there is outnumbered, has someone down with hostiles around, or has no one left
    /// who can fight, the crew sends armed hands out on its own: each gets an escort objective (guard) for the one in
    /// trouble, which brings the suit, the gun, the way out, the fight and the drag home with it. It is a plain
    /// objective, not an order: nothing is saved with the campaign, and any order from a player replaces it. The gunners
    /// are asked to cover what is near the party. It ends when the one in trouble is back aboard.
    /// </summary>
    internal static partial class Escort
    {
        private sealed class Sortie
        {
            public Character Bot;
            public Character Charge;
            public AIObjectiveEscort Objective;
            public double Since;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): ended like a lost sortie.</summary>
            public bool Lapsed;
            /// <summary>
            /// 2.22.2 (§20): sent by a work-board lease (Boarding, Extract), not by the reinforcement rule: its lease ends it
            /// (<see cref="EndBoardSortie"/>), and <see cref="UpdateReinforce"/> leaves it alone.
            /// </summary>
            public bool Board;
            /// <summary>
            /// 2.22.2 review (combat-7): the enemy vessel (sub id) of a board sortie (its lease's, from the grant; deep review 2),
            /// used once its lease ended and it was kept as a reinforcement; 0: none. While that vessel fires again (Working) the
            /// bot is called home. A plain reinforcement sortie never sets it.
            /// </summary>
            public int Vessel;
            /// <summary>2.22.2 review (combat-7): kept as a reinforcement; its Errand claim is made at the next update (not inside the lease's end).</summary>
            public bool NeedsClaim;
            /// <summary>2.22.2 review (combat-6): since when a board sortie has no live Boarding or Extract lease (NaN: it has one).</summary>
            public double OrphanSince = double.NaN;
        }

        /// <summary>2.22.2 review (combat-6): seconds a board sortie may lack its lease (the lease's end is queued) before it is ended here.</summary>
        private const double OrphanGrace = 3.0;

        private static readonly Dictionary<Character, Sortie> sorties = new Dictionary<Character, Sortie>();
        private static readonly Dictionary<Character, double> lastNeed = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> nextSend = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> noneNoted = new Dictionary<Character, double>();

        /// <summary>This many hostiles on a party count as a swarm.</summary>
        internal const int Swarm = 3;
        private const double SendInterval = 3.0;
        private const double NeedMemory = 15.0;
        private const float PartyRange = 1200f;
        /// <summary>A bot out in the water this close to the one in trouble can be sent without coming from the sub.</summary>
        private const float NearOutside = 3000f;

        /// <summary>Above every job aboard, below a player's orders.</summary>
        internal static float ReinforcePriority => AIObjectiveManager.LowestOrderPriority - 0.05f;

        /// <summary>The escort objective the crew gave this bot on its own (no order behind it).</summary>
        internal static AIObjectiveEscort AutoOf(Character bot) =>
            sorties.Count > 0 && bot != null && sorties.TryGetValue(bot, out var s) && !s.Objective.Abandon ? s.Objective : null;

        /// <summary>Hands sent out to this party so far (the test harness reads it).</summary>
        internal static int SentTo(Character charge) => sorties.Values.Count(s => s.Charge == charge);

        private static void ResetReinforce()
        {
            sorties.Clear();
            lastNeed.Clear();
            nextSend.Clear();
            noneNoted.Clear();
        }

        /// <summary>
        /// Why a party out there needs hands from the sub (null: it copes). <paramref name="fighters"/>: guards able and
        /// with rounds, plus the one escorted if up. Checked by cwp:selftest.
        /// </summary>
        internal static string HelpRule(bool chargeDown, int matesDown, int hostiles, int fighters)
        {
            if (hostiles <= 0) { return null; }
            if (chargeDown) { return "倒下了，旁邊還有敵人"; }
            if (matesDown > 0) { return $"有 {matesDown} 人倒下，旁邊還有敵人"; }
            if (hostiles >= Swarm && hostiles > 2 * fighters) { return $"敵人 {hostiles} 隻，能打的只有 {fighters} 人"; }
            return null;
        }

        private static void UpdateReinforce(double now)
        {
            foreach (var s in sorties.Values.ToList())
            {
                // 2.22.2: a boarding or extraction sortie lives and ends with its board lease. 2.22.2 review (combat-6): one
                // whose lease is gone without its end reaching it (the kind's switch turned off mid-round: the lease's end
                // then finds no spec with OnEnd) is ended here after a grace, as the lease's end would have.
                if (s.Board)
                {
                    if (HasBoardLease(s)) { s.OrphanSince = double.NaN; }
                    else if (double.IsNaN(s.OrphanSince)) { s.OrphanSince = now; }
                    else if (now - s.OrphanSince >= OrphanGrace) { EndBoardSortie(s.Bot, s.Objective, "工作板的租約已經不在"); }
                    continue;
                }
                var manager = (s.Bot.AIController as HumanAIController)?.ObjectiveManager;
                // 2.22.2 review (combat-7): a former board sortie kept out there goes home when its vessel fires again.
                // 2.22.2 deep review 3: not one dragging a downed charge already out of the enemy hull (as ReleaseWhileFiring
                // spares such an extraction): it is already going home, and calling it off would drop him in the water.
                // 2.22.2 deep review 4: only a living charge (vanilla counts the dead as incapacitated); a dead one's escort
                // retreats and is sent home as before.
                if (s.Vessel != 0 && IncidentBook.State(IncidentKind.EnemyVessel, s.Vessel) == IncidentState.Working &&
                    !s.Bot.Removed && !s.Bot.IsDead && !HomeScope.IsAtHome(s.Bot) &&
                    !(s.Charge != null && !s.Charge.Removed && !s.Charge.IsDead && s.Charge.IsIncapacitated && Sides.PlaceOf(s.Charge) != Place.EnemyVessel))
                {
                    Retreat(s, manager, Boarding.Firing);
                    continue;
                }
                if (s.NeedsClaim && manager != null)
                {
                    s.NeedsClaim = false;
                    ClaimSortie(s, manager);
                }
                bool needed = lastNeed.TryGetValue(s.Charge, out double at) && now - at < NeedMemory;
                string end = s.Bot.Removed || s.Bot.IsDead ? "增援的人不在了"
                    : manager == null || !manager.Objectives.Contains(s.Objective) ? "有別的指令"
                    : s.Lapsed ? "一直在做別的（租約逾時）"
                    : s.Charge.Removed || s.Charge.IsDead ? $"{s.Charge.Name} 已經不在了"
                    : !IsAway(s.Charge) && s.Objective.OnStandby && !needed && now - s.Since > 10.0 ? $"{s.Charge.Name} 回到船上了" : null;
                if (end == null) { continue; }
                sorties.Remove(s.Bot);
                s.Objective.Abandon = true;
                CrewWorkPriorities.Log.Line($"[CWP 增援] {s.Bot.Name} 結束增援：{end}", Color.LightGreen);
            }
            var mainSub = Submarine.MainSub;
            if (!Settings.Reinforce || Settings.Reinforcements <= 0 || mainSub == null) { return; }
            foreach (var charge in Parties())
            {
                var team = TeamOf(charge);
                var group = team.Select(e => e.character).Append(charge).ToList();
                var foes = Character.CharacterList.Where(c => c.Enabled && !c.IsIncapacitated && HomeScope.HostileHere(c) &&
                    group.Any(g => Vector2.DistanceSquared(g.WorldPosition, c.WorldPosition) < PartyRange * PartyRange))
                    .OrderBy(c => Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition)).ToList();
                int fighters = team.Count(e => e.Role == EscortRole.Guard && e.HasRounds && !Casualty.IsWounded(e.character)) + (charge.IsIncapacitated ? 0 : 1);
                int matesDown = MatesOf(charge).Count(c => c.IsIncapacitated);
                string why = HelpRule(charge.IsIncapacitated, matesDown, foes.Count, fighters);
                if (why == null) { continue; }
                lastNeed[charge] = now;
                var caller = team.FirstOrDefault()?.character ?? (charge.IsIncapacitated ? null : charge);
                foreach (var foe in foes.Take(3)) { FieldsOfFire.RequestCover(foe, caller ?? charge, "船外的人被圍"); }
                if (SentTo(charge) >= Settings.Reinforcements || (nextSend.TryGetValue(charge, out double next) && now < next)) { continue; }
                nextSend[charge] = now + SendInterval;
                // 2.22.0.2 (lanerescue): the one in trouble lies in a turret's lane whose shots nothing holds: wait, ask the gunner.
                if (FiringLanes.RescueHold(charge) is string inLane)
                {
                    if (!noneNoted.TryGetValue(charge, out double laneNoted) || now - laneNoted > 30.0)
                    {
                        noneNoted[charge] = now;
                        CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why}，先不派人：{inLane}（lanerescue）", Color.Orange);
                    }
                    continue;
                }
                var bot = PickReinforcement(charge, mainSub, out string none);
                if (bot?.AIController is not HumanAIController ai)
                {
                    if (!noneNoted.TryGetValue(charge, out double noted) || now - noted > 30.0)
                    {
                        noneNoted[charge] = now;
                        CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why}，但派不出人：{none}", Color.Orange);
                    }
                    continue;
                }
                var sortie = StartSortie(bot, ai.ObjectiveManager, charge, GuardOption, board: false, now);
                var objective = sortie.Objective;
                // Present while the escort is alive in its list: a guard fights through vanilla's own combat objective (added
                // beside the escort, not under it), so "the escort is current" would end a sortie in the middle of the fight.
                ClaimSortie(sortie, ai.ObjectiveManager);
                float meters = Vector2.Distance(bot.WorldPosition, charge.WorldPosition) / 100f;
                CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why} → 派 {bot.Name} 帶武器出艙（{meters:0} 公尺，武器 {bot.GetSkillLevel(Tags.WeaponsSkill):0}）", Color.Orange);
                if (caller != null && caller.IsBot)
                {
                    Speech.Say(caller, Talk.Alert, Topic.Escort, charge.IsIncapacitated
                        ? $"{charge.DisplayName} 倒下了，敵人還有 {foes.Count} 隻，請求增援！我先把人往船上拖！"
                        : $"敵人 {foes.Count} 隻，擋不住，請求增援！{charge.DisplayName}，往船上撤！", $"cwpreinforceask{charge.ID}", null, Speech.LifeWarning, 30f, crew: true);
                }
                Speech.Say(bot, Talk.Report, Topic.Escort, $"收到，我帶武器出去支援 {charge.DisplayName}！", $"cwpreinforce{bot.ID}", 30f, fresh: true);
                FiringLanes.Announce(bot, charge);
            }
        }

        /// <summary>A reinforcement sortie as an Errand lease of its bot (the roster sees it busy; the lease's lapse ends it).</summary>
        private static void ClaimSortie(Sortie sortie, AIObjectiveManager escortOf)
        {
            var bot = sortie.Bot;
            var objective = sortie.Objective;
            RosterSweep.Claim(bot, ErrandSource.Sortie, bot.ID, $"增援@{sortie.Charge.Name}", "Escort", WorkClass.Station, null, objective,
                held: () => sorties.TryGetValue(bot, out var s) && s == sortie, lapse: () => sortie.Lapsed = true,
                working: () => Executor.Alive(escortOf, objective));
        }

        /// <summary>2.22.2 review (combat-6): a live Boarding or Extract lease of the sortie's bot runs its objective.</summary>
        private static bool HasBoardLease(Sortie s)
        {
            foreach (var lease in Leases.Table)
            {
                if (lease != null && lease.Live && lease.Bot == s.Bot && (lease.Kind == WorkKind.Boarding || lease.Kind == WorkKind.Extract) &&
                    (lease.Objective == null || lease.Objective == s.Objective)) { return true; }
            }
            return false;
        }

        /// <summary>The sortie is taken off wherever the bot is and it comes home (never a second casualty).</summary>
        private static void Retreat(Sortie s, AIObjectiveManager manager, string why)
        {
            var bot = s.Bot;
            sorties.Remove(bot);
            s.Objective.Abandon = true;
            manager?.Objectives.Remove(s.Objective);
            Log(bot, $"不再陪著 {s.Charge?.Name ?? "?"}（{why}），撤回船上", Color.Orange);
            Stranded.SendHome(manager, bot, $"撤出（{why}）", Lines.Get("vessel.retreat", "這裡太危險，我先回船上。"));
        }

        /// <summary>
        /// The crew's own escort objective for <paramref name="charge"/> (2.20.2's sending code, factored out in 2.22.2 for
        /// the board's boarding and extraction): an auto escort with the option (guard: suit, gun, follow, fight, drag the
        /// downed charge home; medic: treat in place or drag), added to the bot's list and remembered as a sortie.
        /// </summary>
        private static Sortie StartSortie(Character bot, AIObjectiveManager manager, Character charge, Identifier option, bool board, double now)
        {
            var objective = new AIObjectiveEscort(bot, manager, charge, option, 1f) { Auto = true };
            manager.AddObjective(objective);
            var sortie = new Sortie { Bot = bot, Charge = charge, Objective = objective, Since = now, Board = board };
            sorties[bot] = sortie;
            return sortie;
        }

        /// <summary>
        /// 2.22.2 (§20.1, §20.2): a board lease sends <paramref name="bot"/> with <paramref name="charge"/> (Escort.Reinforce's
        /// sending, factored out): the guard escort (<paramref name="medic"/> false: suit, gun, follow, fight, drag home if
        /// the charge goes down) or the medic escort (treat in place or drag home). The lease binds the returned objective;
        /// null: the bot has no objective manager. Replaces a sortie the bot already had. <paramref name="vessel"/>: the enemy
        /// vessel (sub id) the lease is for, kept for the sortie's end (2.22.2 deep review 2).
        /// </summary>
        internal static AIObjectiveEscort SendGuard(Character bot, Character charge, bool medic, string reason, int vessel = 0)
        {
            if (bot?.AIController is not HumanAIController ai || charge == null) { return null; }
            if (sorties.TryGetValue(bot, out var old)) { old.Objective.Abandon = true; }
            var sortie = StartSortie(bot, ai.ObjectiveManager, charge, medic ? MedicOption : GuardOption, board: true, Timing.TotalTime);
            sortie.Vessel = vessel;
            Log(bot, $"{(medic ? "救護" : "護衛")} {charge.Name}（{reason}，工作板）", Color.Orange);
            if (!medic) { FiringLanes.Announce(bot, charge); }
            return sortie.Objective;
        }

        /// <summary>
        /// 2.22.2: the board lease of a boarding or extraction sortie ended. At home (or never left): the escort objective is
        /// taken off. Over there with the charge: it stays as the crew's own escort (a plain reinforcement sortie from now on),
        /// so nobody is left alone on the enemy vessel or in the water, and ends as reinforcements do (back aboard).
        /// <paramref name="retreat"/> (the risk abort, the vessel's turrets firing again): the escort is taken off wherever the
        /// bot is and it comes home (never a second casualty; a reinforcement sortie would be exempt from StayInside).
        /// </summary>
        internal static void EndBoardSortie(Character bot, AIObjective objective, string why, bool retreat = false)
        {
            if (bot == null || !sorties.TryGetValue(bot, out var s) || !s.Board || s.Objective != objective) { return; }
            bool away = !s.Bot.IsDead && !s.Bot.Removed && !HomeScope.IsAtHome(s.Bot) && s.Charge != null && !s.Charge.Removed && !s.Charge.IsDead;
            if (away && retreat)
            {
                Retreat(s, (bot.AIController as HumanAIController)?.ObjectiveManager, $"工作板的租約結束：{why}");
                return;
            }
            if (away)
            {
                s.Board = false;
                s.Since = Timing.TotalTime;
                // 2.22.2 deep review 2: the lease's vessel recorded at the grant first (a pair already more than NearHull
                // out in the water has no vessel by position), else where they are now.
                if (s.Vessel == 0) { s.Vessel = Sides.VesselOf(s.Charge)?.ID ?? Sides.VesselOf(s.Bot)?.ID ?? 0; }
                s.NeedsClaim = true;
                lastNeed[s.Charge] = s.Since;
                Log(bot, $"工作板的租約結束（{why}），人已經在外面 → 繼續陪著 {s.Charge.Name}，回船後結束", Color.LightGreen);
                return;
            }
            sorties.Remove(bot);
            s.Objective.Abandon = true;
            (bot.AIController as HumanAIController)?.ObjectiveManager?.Objectives.Remove(s.Objective);
        }

        /// <summary>2.22.2: every escort <paramref name="charge"/> has is a board sortie (no order, no reinforcement).</summary>
        private static bool OnlyBoard(Character charge)
        {
            bool board = false;
            foreach (var s in sorties.Values)
            {
                if (s.Charge != charge) { continue; }
                if (!s.Board) { return false; }
                board = true;
            }
            if (!board) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c.IsBot && c.AIController is HumanAIController ai && Of(ai.ObjectiveManager)?.Charge == charge) { return false; }
            }
            return true;
        }

        /// <summary>The board sortie of <paramref name="bot"/> (null: none), for the board kinds' presence and the live check.</summary>
        internal static AIObjectiveEscort BoardSortieOf(Character bot) =>
            bot != null && sorties.TryGetValue(bot, out var s) && s.Board && !s.Objective.Abandon ? s.Objective : null;

        /// <summary>Whoever is out there with escorts, and anyone of ours down in the water near the sub.</summary>
        private static List<Character> Parties()
        {
            var list = Charges();
            // 2.22.2: a charge whose only escorts out are board sorties is the board's, as on the base (no party without them).
            if (sorties.Count > 0) { list.RemoveAll(OnlyBoard); }
            // 2.22.2: a board sortie's charge (a player on the enemy vessel) is the board's, not a party for the reinforcement rule.
            foreach (var s in sorties.Values) { if (!s.Board && !list.Contains(s.Charge)) { list.Add(s.Charge); } }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c) || !c.IsIncapacitated || list.Contains(c)) { continue; }
                if (c.Submarine == null && (c.CurrentHull ?? c.AnimController?.CurrentHull) == null && !WorldState.Unplaced(c)) { list.Add(c); }
            }
            list.RemoveAll(c => c.Removed || c.IsDead || !IsAway(c) || DistanceToCrewSub(c.WorldPosition) > Settings.ReinforceRange);
            return list;
        }

        private static float DistanceToCrewSub(Vector2 position)
        {
            float best = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine)) { continue; }
                var rect = hull.WorldRect;
                float x = MathHelper.Clamp(position.X, rect.X, rect.X + rect.Width);
                float y = MathHelper.Clamp(position.Y, rect.Y - rect.Height, rect.Y);
                best = Math.Min(best, Vector2.Distance(position, new Vector2(x, y)));
            }
            return best;
        }

        /// <summary>
        /// The best hand to send: aboard, able, without orders or a job that can't wait, with a suit to be had; never the
        /// medic; by weapons skill, a gun already carried, and not taken off a turret or the helm unless nobody else can.
        /// <see cref="Settings.KeepAboard"/> of the able crew stay aboard (aboard: at home, our station joined to the sub included).
        /// </summary>
        private static Character PickReinforcement(Character charge, Submarine mainSub, out string none)
        {
            none = "沒有閒著的人";
            int aboard = Character.CharacterList.Count(c => c.IsHuman && Sides.IsCrew(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c));
            bool spare = aboard - 1 >= Settings.KeepAboard;
            if (!spare) { none = $"船上只剩 {aboard} 人能行動（至少留 {Settings.KeepAboard} 人）"; }
            Character best = null;
            float bestScore = float.MinValue;
            bool noSuit = false;
            foreach (var c in Character.CharacterList)
            {
                if (c == charge || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster (far work: a tethered bot, the reactor warden, stays aboard).
                bool legacy = WorldState.IsAvailable(c) && !HasActiveOrders(ai.ObjectiveManager) && !WorldState.IsCaregiver(c) && !Casualty.IsWounded(c) &&
                    !Triage.OffDuty(c) && !FireFighting.IsAssigned(c) && !OutsideRescue.IsRescuer(c) && !BuddyAid.IsHelping(c) && !SelfRescue.IsBreaching(c);
                var need = FreeNeed.Legacy(float.NaN, FreeClaims.Unfit | FreeClaims.Caregiver | FreeClaims.FireTeam | FreeClaims.Rescuer | FreeClaims.Buddy |
                    FreeClaims.Breach, FreeFlags.Far | FreeFlags.MainSub, null, WorkClass.Station);
                if (!RosterSweep.Free(c, need, "Escort.PickReinforcement", legacy)) { continue; }
                // From aboard (while the sub can spare one), or already out there near them without an order (2.20.4).
                bool near = c.CurrentHull == null && c.Submarine == null && Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < NearOutside * NearOutside;
                if (!near && !(spare && HomeScope.IsAtHome(c))) { continue; }
                if (sorties.ContainsKey(c) || Of(c) != null) { continue; }
                bool suited = HumanAIController.HasDivingSuit(c, OutsideRescue.MinTank, true, true);
                if (!suited && !OutsideRescue.SuitObtainable(c))
                {
                    noSuit = true;
                    continue;
                }
                bool gun = c.Inventory?.FindItem(i => Weapons.IsWeapon(i) && Weapons.Get(i).Ranged, recursive: true) != null;
                float score = c.GetSkillLevel(Tags.WeaponsSkill) + (gun ? 30f : 0f) + (suited ? 15f : 0f)
                    - (Gunnery.HoldsPost(c) ? 40f : 0f) - (c.Info?.Job?.Prefab?.Identifier == CaptainJob ? 50f : 0f)
                    - Math.Min(Vector2.Distance(c.WorldPosition, charge.WorldPosition) / 100f, 30f) + (near ? 100f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            if (best == null && noSuit) { none = "有人手，但沒有能穿的潛水衣"; }
            return best;
        }
    }
}
