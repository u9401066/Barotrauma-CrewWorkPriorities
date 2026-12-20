// target: CrewWorkPriorities/CSharp/Shared/Board/Roster/Roster.cs
// contract 2.21.0 (base commit, revision 2). Owner after fan-out: WP3 roster.
// The rows (bots and players) and their refresh; the free test is in Roster.Free.cs (2.22.9 K1: the swept sites' recorded
// old-vs-new verdicts are gone with the old expressions, D1). The delegates are connected in App/RosterClaims.cs.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who is on the crew and who is free (phase 3): one row a second per managed bot and per observed player, and the one
    /// free test (<see cref="WhyNot"/>) that replaces the hand-written ones: managed, available where the work is, hands,
    /// player orders, the site's own threshold, the 2.20 claims it names, and a tether (the reactor warden refuses far work).
    /// Players are counted as workforce and never assigned.
    /// </summary>
    internal static partial class Roster
    {
        /// <summary>A player order or an escort holds the bot (Escort.HasActiveOrders). Connected in App/RosterClaims.cs.</summary>
        public static Func<AIObjectiveManager, bool> Ordered = m => false;
        /// <summary>
        /// 2.22.6.1 H7: a player's own order only, not the crew's own sortie (Escort.HasPlayerOrders): what parks a lease
        /// whose own grant started that sortie (<see cref="Leases"/>' sweep). Connected in App/RosterClaims.cs.
        /// </summary>
        public static Func<AIObjectiveManager, bool> PlayerOrdered = m => false;
        /// <summary>Wounded or off duty (Casualty.IsWounded, Triage.OffDuty).</summary>
        public static Func<Character, bool> Unfit = c => false;
        /// <summary>On light duty (Casualty.OnLightDuty).</summary>
        public static Func<Character, bool> LightDuty = c => false;
        /// <summary>In a reflex: escaping a fire or a blast, breaching out, the suit run.</summary>
        public static Func<Character, bool> InReflex = c => false;
        /// <summary>The first of the named 2.20 claims the bot has, in words (null: none).</summary>
        public static Func<Character, FreeClaims, string> Claimed = (c, f) => null;
        /// <summary>The current objective counts as idle for <see cref="FreeFlags.IdleLikeIsFree"/> (idle, standing by).</summary>
        public static Func<AIObjective, bool> IdleLike = o => o is AIObjectiveIdle;
        /// <summary>A tethered bot was refused far work its site's old test would have given it (ReactorFuel.SayFar: "我在顧反應爐，走不開。", rate-limited there).</summary>
        public static Action<Character> TetherRefused = c => { };

        /// <summary>Rows older than this (seconds) are rebuilt on demand by the readers that need this second's crew (the board not running).</summary>
        private const double FreshFor = 1.5;

        /// <summary>This second's rows, bots first in list order, then the players.</summary>
        private static readonly List<MemberRow> rows = new List<MemberRow>();
        /// <summary>This second's managed bots.</summary>
        private static readonly List<Character> bots = new List<Character>();
        /// <summary>This second's players (observed only).</summary>
        private static readonly List<Character> players = new List<Character>();
        /// <summary>2.22.5: the row index of each of this second's bots, parallel to <see cref="bots"/> (players are in the rows between them).</summary>
        private static readonly List<int> botRows = new List<int>();
        /// <summary>Scratch lists for a scan when the rows are stale (reused, no allocation per call; one per caller, as one may run inside the other).</summary>
        private static readonly List<Character> scanAlternatives = new List<Character>(), scanUntethered = new List<Character>();
        /// <summary>Game seconds of the last <see cref="Refresh"/> (−∞: never this round).</summary>
        private static double refreshedAt = double.NegativeInfinity;
        /// <summary><see cref="Hands"/> as counted by the last refresh.</summary>
        private static int handsCached;

        /// <summary>Rebuilds the rows (WorkBoard.Compute step 1, 1 Hz, after HomeScope's staffing; also caches Hands). PlayerWatch is re-read first.</summary>
        public static void Refresh()
        {
            double now = Timing.TotalTime;
            PlayerWatch.Refresh();
            rows.Clear();
            bots.Clear();
            botRows.Clear();
            players.Clear();
            int hands = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed) { continue; }
                if (Config.IsManagedBot(c))
                {
                    var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
                    bots.Add(c);
                    var row = BotRow(c, manager);
                    botRows.Add(rows.Count);
                    rows.Add(row);
                    // 2.22.5: the unfit and order checks are the row's own (asked once in BotRow, the same frame).
                    if (WorldState.IsAble(c) && (row.Bits & (MemberBits.Unfit | MemberBits.Ordered)) == 0) { hands++; }
                }
                else if (PlayerWatch.IsHuman(c) && c.OnOurTeam())
                {
                    players.Add(c);
                    rows.Add(PlayerRow(c));
                }
            }
            handsCached = hands;
            refreshedAt = now;
            alternatives.Clear();
        }

        /// <summary>
        /// A managed bot's row: place, fitness, availability, skills, hands, suit, weapon, trait. 2.22.5 (ROADMAP §3.9, the
        /// 2.22.4 spec-15 deferral): the four checks Fitness and Avail mask (Down hides Unfit, Ordered hides Reflex) are each
        /// asked once and kept unmasked in <see cref="MemberRow.Bits"/>, for the crew member's machine (BotStates.Read); the
        /// Fitness and Avail they give are the same as before (unfit and the reflex are now asked for every bot, as
        /// BotStates.Read asked them in 2.22.4; the delegates only read).
        /// </summary>
        private static MemberRow BotRow(Character c, AIObjectiveManager manager)
        {
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            bool down = c.IsDead || c.IsIncapacitated || c.IsUnconscious;
            bool unfit = Unfit(c);
            bool ordered = manager != null && Ordered(manager);
            bool reflex = InReflex(c);
            var fitness = down ? MemberFitness.Down
                : unfit ? MemberFitness.OffDuty
                : LightDuty(c) ? MemberFitness.LightDuty
                : MemberFitness.Fit;
            var avail = ordered ? MemberAvail.Ordered
                : reflex ? MemberAvail.Reflex
                : !HomeScope.Available(c) ? MemberAvail.Away
                : MemberAvail.Free;
            var bits = (down ? MemberBits.Down : MemberBits.None) | (unfit ? MemberBits.Unfit : MemberBits.None)
                | (ordered ? MemberBits.Ordered : MemberBits.None) | (reflex ? MemberBits.Reflex : MemberBits.None);
            var p = c.WorldPosition;
            return new MemberRow(c.ID, false, hull?.ID ?? 0, p.X, p.Y, fitness, avail,
                c.GetSkillLevel(Tags.MedicalSkill), c.GetSkillLevel(Tags.WeaponsSkill),
                Math.Max(c.GetSkillLevel(Tags.MechanicalSkill), c.GetSkillLevel(Tags.ElectricalSkill)), c.GetSkillLevel(Tags.HelmSkill),
                WorldState.HasHands(c, true), Suited(c), Armed(c), trait: TraitSource.TraitOf(c), bits: bits);
        }

        /// <summary>A player's row: observed only (never assignable), with what PlayerWatch sees it doing.</summary>
        private static MemberRow PlayerRow(Character c)
        {
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            var fitness = c.IsDead || c.IsIncapacitated || c.IsUnconscious ? MemberFitness.Down : MemberFitness.Fit;
            var doing = PlayerWatch.Doing(c);
            var p = c.WorldPosition;
            return new MemberRow(c.ID, true, hull?.ID ?? 0, p.X, p.Y, fitness, doing == PlayerDoing.Outside ? MemberAvail.Away : MemberAvail.Free,
                c.GetSkillLevel(Tags.MedicalSkill), c.GetSkillLevel(Tags.WeaponsSkill),
                Math.Max(c.GetSkillLevel(Tags.MechanicalSkill), c.GetSkillLevel(Tags.ElectricalSkill)), c.GetSkillLevel(Tags.HelmSkill),
                WorldState.HasHands(c, true), Suited(c), Armed(c), doing, PlayerWatch.DoingTarget(c), "");
        }

        /// <summary>Wears a diving suit (any, tank or not).</summary>
        private static bool Suited(Character c) =>
            HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false);

        /// <summary>Holds a working weapon in its hands (Weapons' own recognition, as the armory and the sidearm use it).</summary>
        private static bool Armed(Character c)
        {
            foreach (var item in c.HeldItems)
            {
                if (item != null && item.Condition > 0f && Weapons.IsWeapon(item)) { return true; }
            }
            return false;
        }

        /// <summary>The rows of this second: bots and players.</summary>
        public static IReadOnlyList<MemberRow> Rows => rows;

        /// <summary>The managed bots of this second.</summary>
        public static IReadOnlyList<Character> Bots => bots;

        /// <summary>The players of this second (observed, never assigned).</summary>
        public static IReadOnlyList<Character> Players => players;

        /// <summary>
        /// 2.22.5: the unmasked checks of the <paramref name="botIndex"/>-th of this second's bots (<see cref="Bots"/>), when the
        /// rows were refreshed at <paramref name="at"/> and that row is the bot <paramref name="id"/>'s; false otherwise.
        /// </summary>
        internal static bool BitsOf(int botIndex, int id, double at, out MemberBits bits)
        {
            bits = MemberBits.None;
            if (refreshedAt != at || botIndex < 0 || botIndex >= botRows.Count) { return false; }
            int r = botRows[botIndex];
            if (r >= rows.Count || rows[r].Id != id) { return false; }
            bits = rows[r].Bits;
            return true;
        }

        /// <summary>Game seconds of the last refresh (−∞: none this round): the smoke check looks at it.</summary>
        internal static double RefreshedAt => refreshedAt;

        /// <summary>The rows are from this second (the board's tick ran).</summary>
        internal static bool Fresh => Timing.TotalTime - refreshedAt <= FreshFor;

        /// <summary>n for Few(n): managed bots that are fit and not under a player order (counted once per board tick in Refresh; a scan when the rows are stale).</summary>
        public static int Hands
        {
            get
            {
                if (Fresh) { return handsCached; }
                int n = 0;
                foreach (var c in Character.CharacterList)
                {
                    if (!Config.IsManagedBot(c) || !WorldState.IsAble(c) || Unfit(c)) { continue; }
                    if ((c.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && Ordered(m)) { continue; }
                    n++;
                }
                return n;
            }
        }

        /// <summary>The managed bots now: this second's rows when fresh, else a scan into the caller's reused list (no allocation).</summary>
        private static List<Character> BotsNow(List<Character> scratch)
        {
            if (Fresh) { return bots; }
            scratch.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (Config.IsManagedBot(c)) { scratch.Add(c); }
            }
            return scratch;
        }

        /// <summary>Forgets the rows, the recorded verdicts and the caches (round start); the list of sites stays (it describes the code, not the round).</summary>
        public static void Reset()
        {
            rows.Clear();
            bots.Clear();
            botRows.Clear();
            players.Clear();
            scanAlternatives.Clear();
            scanUntethered.Clear();
            refreshedAt = double.NegativeInfinity;
            handsCached = 0;
            alternatives.Clear();
            PlayerWatch.Reset();
        }
    }
}
