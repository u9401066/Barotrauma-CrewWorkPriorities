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
            /// <summary>2.22.9 recheck 3 (r3a-1): when it was sent (StartSortie only; a board sortie's conversion keeps it).</summary>
            public double Sent;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): ended like a lost sortie.</summary>
            public bool Lapsed;
            /// <summary>
            /// 2.22.2 (§20): sent by a work-board lease (Boarding, Extract), not by the reinforcement rule: its lease ends it
            /// (<see cref="EndBoardSortie"/>), and <see cref="UpdateReinforce"/> leaves it alone.
            /// </summary>
            public bool Board;
            /// <summary>Water duty survives a lease ending near an enemy vessel, unlike its geographical Vessel ID.</summary>
            public bool Water;
            /// <summary>Pending party reduction and the charge condition at the decision, rechecked by the escort update.</summary>
            public bool Surplus, WasDown;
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

        private static Dictionary<Character, Sortie> sorties => Mine.sorties;
        private static Dictionary<Character, double> nextSend => Mine.nextSend;
        private static Dictionary<Character, double> noneNoted => Mine.noneNoted;

        /// <summary>This many hostiles on a party count as a swarm.</summary>
        internal const int Swarm = 3;
        private const double SendInterval = 3.0;
        private const float PartyRange = 1200f;
        /// <summary>A bot out in the water this close to the one in trouble can be sent without coming from the sub.</summary>
        private const float NearOutside = 3000f;

        /// <summary>Above every job aboard, below a player's orders.</summary>
        internal static float ReinforcePriority => AIObjectiveManager.LowestOrderPriority - 0.05f;

        /// <summary>The escort objective the crew gave this bot on its own (no order behind it).</summary>
        internal static AIObjectiveEscort AutoOf(Character bot) =>
            sorties.Count > 0 && bot != null && sorties.TryGetValue(bot, out var s) && !s.Objective.Abandon ? s.Objective : null;

        /// <summary>Scratch: the sorties walked by the update (it may remove some).</summary>
        private static readonly List<Sortie> sortieWalk = new List<Sortie>();
        /// <summary>Scratch: a party's hostiles, nearest the charge first (the send loop).</summary>
        private static List<Character> partyFoes => Mine.partyFoes;

        /// <summary>Hands sent out to this party so far (the test harness reads it).</summary>
        internal static int SentTo(Character charge)
        {
            int n = 0;
            foreach (var s in sorties.Values) { if (s.Charge == charge) { n++; } }
            return n;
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

        /// <summary>
        /// Twice a second: the sorties' lifecycle; then (2.22.5 W2) the old rule's shadow while the board's water offers are
        /// live (Boarding.Water.Live), else 2.22.4's send loop (its LINQ as reused lists, same order). 2.22.5 recheck 4
        /// (r4b-1): while they are live the send loop still runs for a charge on an enemy vessel that no publisher answers.
        /// </summary>
        private static void UpdateReinforce(double now)
        {
            sortieWalk.Clear();
            sortieWalk.AddRange(sorties.Values);
            foreach (var s in sortieWalk)
            {
                if (!sorties.TryGetValue(s.Bot, out var active) || active != s) { continue; }
                bool leased = s.Board && HasBoardLease(s);
                if (Recall(s) || RecallSurplus(s)) { continue; }
                // 2.22.2: a boarding or extraction sortie lives and ends with its board lease. 2.22.2 review (combat-6): one
                // whose lease is gone without its end reaching it (the kind's switch turned off mid-round: the lease's end
                // then finds no spec with OnEnd) is ended here after a grace, as the lease's end would have.
                if (s.Board)
                {
                    if (leased) { s.OrphanSince = double.NaN; }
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
                if (!s.Objective.FinishingRescue && s.Vessel != 0 && IncidentBook.State(IncidentKind.EnemyVessel, s.Vessel) == IncidentState.Working &&
                    !s.Bot.Removed && !s.Bot.IsDead && !HomeScope.IsAtHome(s.Bot) &&
                    !(s.Charge != null && !s.Charge.Removed && !s.Charge.IsDead && Players.Helpless(s.Charge) && Sides.PlaceOf(s.Charge) != Place.EnemyVessel))
                {
                    Retreat(s, manager, Boarding.Firing);
                    continue;
                }
                if (s.NeedsClaim && manager != null)
                {
                    s.NeedsClaim = false;
                    // 2.22.8 (K4, helpboard): a job pinned to it holds the bot instead of the claim (Escort.Sortie.cs).
                    if (SortieOnBoard) { KeepSortie(s, now); }
                    else if (!Teamwork.HelpToVanilla) { ClaimSortie(s, manager); }
                }
                string end = manager == null || s.Objective.Abandon || !manager.Objectives.Contains(s.Objective) ? "有別的指令"
                    : s.Lapsed && !s.Objective.FinishingRescue ? "一直在做別的（租約逾時）" : null;
                if (end != null) { StopSortie(s, manager, end, ordered: false, returnHome: true); }
            }
            sortieWalk.Clear();
            var mainSub = Submarine.MainSub;
            if (!Reinforcing || mainSub == null) { return; }
            // 2.22.5 (W2): the board's water offers send the hands (Boarding.Water).
            bool water = Boarding.Water.Live;
            PartiesInto(parties);
            foreach (var charge in parties)
            {
                // 2.22.5 recheck 4 (r4b-1): with the water offers live, only a charge neither publisher answers (VesselGap).
                if (water && !VesselGap(charge)) { continue; }
                string why = ReadParty(charge, partyFoes, out int foeCount, out var escortOut);
                if (why == null) { continue; }
                var caller = escortOut ?? (charge.IsIncapacitated ? null : charge);
                for (int i = 0; i < partyFoes.Count && i < 3; i++) { FieldsOfFire.RequestCover(partyFoes[i], caller ?? charge, "船外的人被圍"); }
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
                // 2.22.8 (K4, helpboard): the board picks the hand by PickReinforcement's rules (Escort.Sortie.cs).
                if (SortieOnBoard)
                {
                    CallSortie(charge, why, caller, foeCount, water, now);
                    continue;
                }
                // 2.22.9 review (removal-1): helpboard on with the board's jobs off or isolated: no CWP pick (vanilla).
                if (Teamwork.HelpToVanilla) { continue; }
                var bot = PickReinforcement(charge, mainSub, out string none, gap: water);
                if (bot?.AIController is not HumanAIController ai)
                {
                    if (!noneNoted.TryGetValue(charge, out double noted) || now - noted > 30.0)
                    {
                        noneNoted[charge] = now;
                        CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why}，但派不出人：{none}", Color.Orange);
                    }
                    continue;
                }
                if (!MayStart(bot, ai.ObjectiveManager, charge, water: true)) { continue; }
                var sortie = StartSortie(bot, ai.ObjectiveManager, charge, GuardOption, board: false, now);
                if (sortie == null) { continue; }
                NoteSend(now, gap: water);
                // Present while the escort is alive in its list: a guard fights through vanilla's own combat objective (added
                // beside the escort, not under it), so "the escort is current" would end a sortie in the middle of the fight.
                ClaimSortie(sortie, ai.ObjectiveManager);
                float meters = Vector2.Distance(bot.WorldPosition, charge.WorldPosition) / 100f;
                CrewWorkPriorities.Log.Line($"[CWP 增援] {charge.Name} {why} → 派 {bot.Name} 帶武器出艙（{meters:0} 公尺，武器 {bot.GetSkillLevel(Tags.WeaponsSkill):0}）", Color.LightBlue);
                // 2.22.5 (SPEC-2.22.5 §5 K1 task 4): the lines from Lines (water.ask, water.go), as the board's water path says them.
                if (caller != null && caller.IsBot)
                {
                    Speech.Say(caller, Talk.Alert, Topic.Escort, Lines.Get("water.ask", "[charge]被[n]個敵人圍住，請求支援！", ("charge", charge.DisplayName), ("n", foeCount.ToString())),
                        $"cwpreinforceask{charge.ID}", null, Speech.LifeWarning, 30f, crew: true);
                }
                Speech.Say(bot, Talk.Report, Topic.Escort, Lines.Get("water.go", "我帶武器出去支援[charge]！", ("charge", charge.DisplayName)), $"cwpreinforce{charge.ID}", 30f, crew: true, fresh: true);
                FiringLanes.Announce(bot, charge);
            }
            partyFoes.Clear();
            parties.Clear();
        }

        /// <summary>A reinforcement sortie as an Errand lease of its bot (the roster sees it busy; the lease's lapse ends it).</summary>
        private static void ClaimSortie(Sortie sortie, AIObjectiveManager escortOf)
        {
            var bot = sortie.Bot;
            var objective = sortie.Objective;
            // R36 kept helpboard 2.23 (errand 18: helpboard off, or the board's jobs off; on, Escort.Sortie.cs publishes the sortie)
            RosterSweep.Claim(bot, ErrandSource.Sortie, bot.ID, $"增援@{sortie.Charge.Name}", "Escort", WorkClass.Station, null, objective,
                held: () => sorties.TryGetValue(bot, out var s) && s == sortie, lapse: () => sortie.Lapsed = true,
                working: () => Executor.Alive(escortOf, objective));
        }

        /// <summary>2.22.2 review (combat-6): a live Boarding or Extract lease of the sortie's bot runs its objective.</summary>
        private static bool HasBoardLease(Sortie s)
        {
            var lease = SortieLease(s);
            if (lease == null) { return false; }
            // A boarding place can survive a transition between an enemy vessel and open water.
            if (lease.Kind == WorkKind.Boarding)
            {
                s.Water = Boarding.Water.IsWater(lease.Key);
                if (s.Water) { s.Vessel = 0; }
                else if (s.Vessel == 0 && !Gone(s.Charge)) { s.Vessel = Sides.VesselOf(s.Charge)?.ID ?? 0; }
            }
            return true;
        }

        /// <summary>The sortie is taken off wherever the bot is and it comes home (never a second casualty).</summary>
        private static void Retreat(Sortie s, AIObjectiveManager manager, string why)
        {
            var bot = s.Bot;
            sorties.Remove(bot);
            s.Objective.Abandon = true;
            manager?.Objectives.Remove(s.Objective);
            Log(bot, $"不再陪著 {s.Charge?.Name ?? "?"}（{why}），撤回船上");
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
            // V1 grant: the sortie the board granted (Escort.Sortie StartCalled, helpboard on); the helpboard=false pick is kept to 2.23
            manager.AddObjective(objective);
            if (objective.Abandon || !manager.Objectives.Contains(objective)) { return null; }
            var sortie = new Sortie { Bot = bot, Charge = charge, Objective = objective, Sent = now, Board = board };
            if (!board) { sortie.Water = Sides.PlaceOf(charge) != Place.EnemyVessel; }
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
            if (bot?.AIController is not HumanAIController ai || !MayStart(bot, ai.ObjectiveManager, charge, water: vessel == 0)) { return null; }
            if (sorties.TryGetValue(bot, out var old))
            {
                if (old.Objective.FinishingRescue) { return null; }
                StopSortie(old, ai.ObjectiveManager, reason, ordered: false, returnHome: false);
            }
            var sortie = StartSortie(bot, ai.ObjectiveManager, charge, medic ? MedicOption : GuardOption, board: true, GameClock.Now);
            if (sortie == null) { return null; }
            sortie.Vessel = vessel;
            sortie.Water = vessel == 0;
            Log(bot, $"{(medic ? "救護" : "護衛")} {charge.Name}（{reason}，工作板）");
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
        internal static void EndBoardSortie(Character bot, AIObjective objective, string why, bool retreat = false, bool ordered = false)
        {
            if (bot == null || !sorties.TryGetValue(bot, out var s) || !s.Board || s.Objective != objective) { return; }
            // A lease released aboard the enemy ship can only continue as an ordinary reinforcement.
            s.Board = false;
            if (Recall(s, ordered)) { return; }
            bool away = !HomeScope.IsAtHome(bot) || s.Objective.FinishingRescue;
            if (away && retreat && !s.Objective.FinishingRescue)
            {
                Retreat(s, (bot.AIController as HumanAIController)?.ObjectiveManager, $"工作板的租約結束：{why}");
                return;
            }
            if (away)
            {
                // 2.22.2 deep review 2: the lease's vessel recorded at the grant first (a pair already more than NearHull
                // out in the water has no vessel by position), else where they are now.
                if (s.Vessel == 0) { s.Vessel = Sides.VesselOf(s.Charge)?.ID ?? Sides.VesselOf(s.Bot)?.ID ?? 0; }
                s.NeedsClaim = true;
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

        /// <summary>
        /// The best hand to send: aboard, able, without orders or a job that can't wait, with a suit to be had; never the
        /// medic; by weapons skill, a gun already carried, and not taken off a turret or the helm unless nobody else can.
        /// <see cref="Settings.KeepAboard"/> of the able crew stay aboard (aboard: at home, our station joined to the sub included).
        /// 2.22.5 recheck 5 (r5a-3): a <paramref name="gap"/> send (water offers live) leaves out the water holders and its own
        /// guards still at home on their way out, as Boarding.Water's spare hands do.
        /// </summary>
        private static Character PickReinforcement(Character charge, Submarine mainSub, out string none, bool gap)
        {
            none = "沒有閒著的人";
            int aboard = Character.CharacterList.Count(c => c.IsHuman && Sides.IsCrew(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c));
            if (gap) { aboard -= Boarding.Water.HoldersAboard() + SortiesAboard(); }
            bool spare = aboard - 1 >= Settings.KeepAboard;
            if (!spare) { none = $"船上只剩 {aboard} 人能行動（至少留 {Settings.KeepAboard} 人）"; }
            Character best = null;
            float bestScore = float.MinValue;
            bool noSuit = false;
            foreach (var c in Character.CharacterList)
            {
                if (c == charge || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster (far work: a tethered bot, the ship's watch, stays aboard).
                // R36 kept helpboard 2.23: this pick runs only with helpboard off or the board's jobs off (Escort.Sortie.cs).
                if (!RosterSweep.Free(c, SortieNeed, "Escort.PickReinforcement")) { continue; }
                // From aboard (while the sub can spare one), or already out there near them without an order (2.20.4).
                bool near = c.CurrentHull == null && c.Submarine == null && Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < NearOutside * NearOutside;
                if (!near && !(spare && HomeScope.IsAtHome(c))) { continue; }
                if (sorties.ContainsKey(c) || Of(c) != null || Declined(c, charge)) { continue; }
                bool suited = HumanAIController.HasDivingSuit(c, OutsideRescue.MinTank, true, true);
                if (!suited && !OutsideRescue.SuitObtainable(c))
                {
                    noSuit = true;
                    continue;
                }
                bool gun = Armory.FieldGun(c) != null;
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
