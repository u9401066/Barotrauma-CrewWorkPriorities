using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The duty offers' constants and the players in damage control. While the board runs and &lt;Board players&gt; is on, a
    /// player welding a breach is one welder fewer to send, and a player at the reactor (PlayerWatch, with its grace) fills
    /// the reactor's quota. 2.22.9 (D-9.1, P2 deleted): the dispatch's own duty leases (2.21.0's ClaimBook, damageboard off)
    /// are gone; every duty is a board grant (Dispatch.Board.cs).
    /// </summary>
    internal static partial class Dispatch
    {
        /// <summary>The same "player welding" line at most this often (seconds).</summary>
        private const double WeldNoteEvery = 30.0;
        /// <summary>2.22.2 (damageboard): a duty offer's time to live; republished each second (as the claims' 3 s).</summary>
        private const float DutyTtl = 3f;
        /// <summary>
        /// 2.22.2 (damageboard): seconds added to a cell the 2.20.7 pick would have ranked last (a medic at the leaks, a
        /// non-designated hand at the reactor, a welder at the pumps, a device below vanilla's skill threshold); APPROX, used by
        /// Cost (the neutral bid).
        /// </summary>
        private const float PreferSeconds = 60f;

        /// <summary>The roster's part of who may be given a job (CanTake): able, at home, no order, fit, not on the fire team or a post, not on more important leased work.</summary>
        private static readonly FreeNeed DutyNeed = new FreeNeed(WorkKind.DamageDuty, WorkClass.Ship, float.NaN, null, FreeFlags.MainSub | FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.FireTeam | FreeClaims.Post | FreeClaims.Leased);

        /// <summary>The players last counted welding per room (for the line on change).</summary>
        private static readonly Dictionary<string, (int Players, double At)> welders = new Dictionary<string, (int, double)>();

        /// <summary>Game seconds the bot was given its current duty (NaN: none): a duty handed over between two refreshes has no lease yet.</summary>
        internal static double DutySince(Character c) => c != null && duties.TryGetValue(c, out var a) ? a.Since : double.NaN;

        /// <summary>
        /// Players count in damage control now: the board active and the duties not in shadow (shadow is 2.20.7, and Active
        /// alone is true in shadow too), and &lt;Board players&gt; (PlayerWatch.CountsInDamageControl).
        /// </summary>
        private static bool PlayersCount => WorkBoard.Active && !WorkBoard.IsShadow(WorkKind.DamageDuty) && PlayerWatch.CountsInDamageControl;

        /// <summary>Forgets the welder lines and the open offers (round start).</summary>
        private static void ResetLeases()
        {
            welders.Clear();
            ResetOpen();
        }

        /// <summary>
        /// The hands a threat's job gets: the pumps' quota, the seal guard's allotment for a breach job, else the threat's
        /// own; with players counting, minus the players welding its breaches (never below 0, journalled when it changes).
        /// </summary>
        private static int HandsFor(DamageControl.Threat t)
        {
            int hands = t.Kind == DamageControl.ThreatKind.Pumps ? Settings.PumpHands : t.Gaps != null ? SealGuard.Hands(t.Gaps, t.Hands) : t.Hands;
            if (!PlayersCount || t.Kind is not (DamageControl.ThreatKind.Pool or DamageControl.ThreatKind.Buoyancy or DamageControl.ThreatKind.Crush)) { return hands; }
            int players = 0;
            Hull room = null;
            foreach (var c in Character.CharacterList)
            {
                if (!PlayerWatch.IsHuman(c)) { continue; }
                var gap = PlayerWatch.WeldingGap(c);
                if (gap == null) { continue; }
                bool ours = t.Gaps != null ? t.Gaps.Contains(gap) : t.Hull != null && gap.linkedTo.Contains(t.Hull);
                if (!ours) { continue; }
                players++;
                room ??= gap.linkedTo.OfType<Hull>().FirstOrDefault();
            }
            int left = Math.Max(0, hands - players);
            NoteWelders(room ?? t.Hull, players, hands - left);
            return left;
        }

        /// <summary>"[CWP 名冊] 玩家在 壓載艙B 焊破洞：損管少派 1 人" when the count for a room changes (at most every 30 s for the same count).</summary>
        private static void NoteWelders(Hull room, int players, int fewer)
        {
            if (room == null) { return; }
            string name = PlayerWatch.RoomName(room);
            double now = Timing.TotalTime;
            if (welders.TryGetValue(name, out var last) && last.Players == players && now - last.At < WeldNoteEvery) { return; }
            if (players == 0 && !welders.ContainsKey(name)) { return; }
            welders[name] = (players, now);
            if (players == 0) { welders.Remove(name); return; }
            Journal.Note(Journal.Roster, $"玩家在 {name} 焊破洞：損管少派 {fewer} 人");
        }

        /// <summary>
        /// The reactor's quota counts this one as a player at the controls: with players counting, PlayerWatch (the controls
        /// or a linked controller, with its 5 s grace) on top of 2.20.7's test; else 2.20.7 (a player with the reactor selected).
        /// The old test stays inside: AtItem names one player per reactor, and 2.20.7 counted two players at one reactor twice.
        /// </summary>
        private static bool PlayerAtReactor(Character c, List<Item> reactors)
        {
            if (c.IsPlayer && reactors.Contains(c.SelectedItem)) { return true; }
            if (!PlayersCount || !PlayerWatch.IsHuman(c)) { return false; }
            foreach (var reactor in reactors)
            {
                if (PlayerWatch.AtItem(reactor) == c) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The clock a duty offer carries (2.21.1 5a, realclocks): the job's own; NaN (none) is infinite. 2.22.9 (D1): the fake
        /// 60 s of 2.21.0 is gone with &lt;DamageFixes realclocks&gt;; WorkOffer.Floor keeps a clockless duty undeclinable.
        /// </summary>
        private static float DutyClock(float clock) => float.IsNaN(clock) ? float.PositiveInfinity : clock;
    }
}
