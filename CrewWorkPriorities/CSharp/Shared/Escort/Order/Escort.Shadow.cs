// contract 2.22.5 C0 (SPEC-2.22.5 §3.1 W2, §4.3); 2.22.5 K1: written. The spec places these members in Escort.Reinforce.cs;
// that file is 388 lines, so they live in this part (same class, K1 owns both files). With the board's water offers live
// (Boarding.Water.Live: <IncidentFixes waterparty>, <IncidentFixes boarding> and the board on for Boarding), the Reinforce send
// loop is skipped and the old HelpRule runs here as a counted shadow, every 5 s, without LINQ (hot path: tools/hotpaths.txt).
// The party reading without LINQ (ReadParty, PartiesInto: 2.22.4's loop, Parties() and Charges() as loops, in the same
// order) serves both paths.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The escort's old reinforcement rule as a shadow of the board's water offers (2.22.5 W2).</summary>
    internal static partial class Escort
    {
        /// <summary>The shadow's step (s).</summary>
        private const double ShadowEvery = 5.0;

        /// <summary>The shadow's next run (Cadence.Due).</summary>
        private static ref double nextShadow => ref Mine.nextShadow;
        /// <summary>The charges the old rule and the board disagree on now (one line per spell).</summary>
        private static HashSet<Character> disagreeing => Mine.disagreeing;
        /// <summary>Scratch: this run's disagreeing charges.</summary>
        private static readonly HashSet<Character> disagreeNow = new HashSet<Character>();
        /// <summary>Scratch: the parties (reused by the shadow and the send loop).</summary>
        private static List<Character> parties => Mine.parties;
        /// <summary>Scratch: a party's group (its escorts out and the charge).</summary>
        private static readonly List<Character> partyGroup = new List<Character>();
        /// <summary>The perf slot (§11: ≤ 0.1 ms every 5 s).</summary>
        private static readonly Perf.Slot shadowPerf = Perf.Own("增援影子");

        /// <summary>Sends by the old Reinforce loop this round (0 while the water offers are live: self-check 開放水域 b).</summary>
        internal static int OwnSends { get => Mine.OwnSends; private set => Mine.OwnSends = value; }
        /// <summary>Game seconds of the old loop's last send this round (NaN: none; the self-check compares it with Boarding.Water.LiveSince).</summary>
        internal static double LastSendAt { get => Mine.LastSendAt; private set => Mine.LastSendAt = value; }
        /// <summary>2.22.5 recheck 4 (r4b-1): sends by the old loop this round for a charge in the enemy-vessel gap (<see cref="VesselGap"/>).</summary>
        internal static int GapSends { get => Mine.GapSends; private set => Mine.GapSends = value; }

        /// <summary>
        /// Every 5 s while the water offers are live: HelpRule for each of the parties, compared with Boarding.Water.Answered;
        /// each disagreement spell is one Detail line "[CWP 增援] 舊規則/工作板不同：…" and counted (water_diff).
        /// </summary>
        internal static void ShadowHelp(double now)
        {
            if (!Cadence.Due(ref nextShadow, now, ShadowEvery)) { return; }
            long started = Perf.Begin();
            try
            {
                disagreeNow.Clear();
                PartiesInto(parties);
                foreach (var charge in parties)
                {
                    // r4b-1: a charge in the enemy-vessel gap is the old loop's own (UpdateReinforce sends for him), not a difference.
                    if (VesselGap(charge)) { continue; }
                    string why = ReadParty(charge, null, out _, out _);
                    // 2.22.5 review (water-7): a charge the vessel publisher covers was answered by the board too (its offers);
                    // recheck 5 (r5a-1): so is a downed one the Extract publisher answers.
                    bool board = Boarding.Water.Answered(charge) || Extract.Covers(charge);
                    // 2.25.1: someone only to be brought home, nobody hostile near: the old rule never asked for that.
                    if ((why != null) == board || Boarding.Water.Fetching(charge)) { continue; }
                    disagreeNow.Add(charge);
                    if (!disagreeing.Add(charge)) { continue; }
                    Boarding.Water.NoteDiff();
                    string old = why != null ? $"「{why}」" : "沒有要求";
                    CrewWorkPriorities.Log.Detail(LogArea.Combat, $"[CWP 增援] 舊規則/工作板不同：{charge.Name} 舊規則 {old} → 工作板 {Boarding.Water.Explain(charge)}");
                }
                disagreeing.IntersectWith(disagreeNow);
                disagreeNow.Clear();
                parties.Clear();
            }
            finally { Perf.End(shadowPerf, started); }
        }

        /// <summary>
        /// HelpRule's reading of one party (2.22.4's send loop, without LINQ): the hostiles near any of the group (its escorts
        /// out and the charge) within PartyRange, the fighters (guards able with rounds, plus the charge if up), the mates
        /// down. <paramref name="foes"/>: when given, the hostiles, nearest the charge first (stable, as OrderBy);
        /// <paramref name="caller"/>: the first escort out with the charge (null: none).
        /// </summary>
        private static string ReadParty(Character charge, List<Character> foes, out int count, out Character caller)
        {
            partyGroup.Clear();
            caller = null;
            int fighters = charge.IsIncapacitated ? 0 : 1;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.IsIncapacitated || !c.IsBot) { continue; }
                var escort = Of(c);
                if (escort == null || escort.Charge != charge || !escort.IsOut) { continue; }
                caller ??= c;
                partyGroup.Add(c);
                if (escort.Role == EscortRole.Guard && escort.HasRounds && !Casualty.IsWounded(c)) { fighters++; }
            }
            partyGroup.Add(charge);
            foes?.Clear();
            count = 0;
            float range2 = PartyRange * PartyRange;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || c.IsIncapacitated || !HomeScope.HostileHere(c)) { continue; }
                bool near = false;
                foreach (var g in partyGroup)
                {
                    if (Vector2.DistanceSquared(g.WorldPosition, c.WorldPosition) < range2) { near = true; break; }
                }
                if (!near) { continue; }
                count++;
                if (foes != null) { InsertByDistance(foes, c, charge.WorldPosition); }
            }
            int matesDown = 0;
            float team2 = AIObjectiveEscort.TeamRange * AIObjectiveEscort.TeamRange;
            foreach (var c in Character.CharacterList)
            {
                if (c == charge || c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c) || !IsAway(c) || !c.IsIncapacitated) { continue; }
                if (Of(c)?.Charge == charge || Vector2.DistanceSquared(c.WorldPosition, charge.WorldPosition) < team2) { matesDown++; }
            }
            partyGroup.Clear();
            return HelpRule(charge.IsIncapacitated, matesDown, count, fighters);
        }

        /// <summary>Inserts <paramref name="c"/> after every foe no farther from <paramref name="at"/> (OrderBy's stable order).</summary>
        private static void InsertByDistance(List<Character> foes, Character c, Vector2 at)
        {
            float d = Vector2.DistanceSquared(c.WorldPosition, at);
            int i = foes.Count;
            while (i > 0 && Vector2.DistanceSquared(foes[i - 1].WorldPosition, at) > d) { i--; }
            foes.Insert(i, c);
        }

        /// <summary>
        /// Whoever is out there with escorts, and anyone of ours down in the water near the sub (2.22.4's Parties() and
        /// Charges() as loops, in the same order): into <paramref name="list"/>, cleared first.
        /// </summary>
        private static void PartiesInto(List<Character> list)
        {
            list.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.Removed || c.IsDead) { continue; }
                var e = Of(c);
                if (e != null && e.IsOut && e.Charge != null && !e.Charge.Removed && !e.Charge.IsDead && !list.Contains(e.Charge)) { list.Add(e.Charge); }
            }
            // 2.22.2: a charge whose only escorts out are board sorties is the board's, as on the base (no party without them).
            if (sorties.Count > 0)
            {
                for (int i = list.Count - 1; i >= 0; i--) { if (OnlyBoard(list[i])) { list.RemoveAt(i); } }
            }
            // 2.22.2: a board sortie's charge (a player on the enemy vessel) is the board's, not a party for the reinforcement rule.
            foreach (var s in sorties.Values) { if (!s.Board && !list.Contains(s.Charge)) { list.Add(s.Charge); } }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !Sides.IsCrew(c) || !c.IsIncapacitated || list.Contains(c)) { continue; }
                if (c.Submarine == null && (c.CurrentHull ?? c.AnimController?.CurrentHull) == null && !WorldState.Unplaced(c)) { list.Add(c); }
            }
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var c = list[i];
                if (c.Removed || c.IsDead || !IsAway(c) || DistanceToCrewSub(c.WorldPosition) > Settings.ReinforceRange) { list.RemoveAt(i); }
            }
        }

        /// <summary>The distance from a world point to the nearest room of a home sub (px; float.MaxValue: none).</summary>
        internal static float DistanceToCrewSub(Vector2 position)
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
        /// The old loop sent someone (the round's count and the self-check's time). <paramref name="gap"/> (r4b-1): sent while
        /// the water offers are live, for a charge in the enemy-vessel gap (<see cref="GapSends"/>; not the self-check's own send).
        /// </summary>
        private static void NoteSend(double now, bool gap)
        {
            if (gap)
            {
                GapSends++;
                return;
            }
            OwnSends++;
            LastSendAt = now;
        }

        /// <summary>
        /// 2.22.5 recheck 4 (r4b-1): a charge on an enemy vessel that neither publisher answers (Boarding.Water.Answered: no
        /// water offer, it leaves enemy vessels to the vessel publisher; no vessel cover, which needs the vessel's incident at
        /// Working, Contained or Recovered with hostiles aboard and &lt;IncidentFixes enemyvessel&gt; on). 2.22.4's send loop
        /// still answers him, so the default config is never weaker than 2.22.4 (incident Detected, Unstaffed or Assigned,
        /// no incident yet, or enemyvessel off). 2.22.5 recheck 5 (r5a-1): a downed charge whose Extract offer is live (even
        /// blocked while the vessel fires) or held is answered by the Extract publisher (Extract.Covers): the old loop sends
        /// no guard past the board's firing block, nor a second rescuer beside its single extractor.
        /// </summary>
        private static bool VesselGap(Character charge) =>
            Sides.PlaceOf(charge) == Place.EnemyVessel && !Boarding.Water.Answered(charge) && !Extract.Covers(charge);

        /// <summary>
        /// 2.22.5 recheck 5 (r5a-3): the old loop's own guards (not board sorties) still at home and able, on their way out;
        /// Boarding.Water's spare hands and the gap sends' count of the crew aboard leave them out (as its water holders).
        /// </summary>
        internal static int SortiesAboard() => SortiesAboard(out _);

        /// <summary>
        /// <see cref="SortiesAboard()"/> with the latest start among them (<paramref name="latest"/>: game seconds, -infinity:
        /// none; 2.22.9 recheck 2, r2a-7: a sortie back aboard keeps its old start, so Boarding.Water's 留船 (b) watch can
        /// tell a return from a new departure; recheck 3, r3a-1: the time it was sent, which a board sortie's conversion
        /// while away does not reset).
        /// </summary>
        internal static int SortiesAboard(out double latest)
        {
            int n = 0;
            latest = double.NegativeInfinity;
            foreach (var s in sorties.Values)
            {
                var bot = s.Bot;
                if (s.Board || bot == null || bot.Removed || bot.IsDead || s.Objective == null || s.Objective.Abandon) { continue; }
                if (bot.IsHuman && Sides.IsCrew(bot) && WorldState.IsAvailable(bot) && HomeScope.IsAtHome(bot))
                {
                    n++;
                    if (s.Sent > latest) { latest = s.Sent; }
                }
            }
            return n;
        }

        /// <summary>Round start: the shadow's spells and the send counts (ResetReinforce).</summary>
        private static void ResetShadow()
        {
            nextShadow = 0;
            disagreeing.Clear();
            disagreeNow.Clear();
            parties.Clear();
            partyGroup.Clear();
            OwnSends = 0;
            GapSends = 0;
            LastSendAt = double.NaN;
        }
    }
}
