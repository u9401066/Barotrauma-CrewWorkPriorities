// contract 2.22.0 (base commit), filled by P3 invariants (the record and I5's input; the journal line "[CWP 裝置]" is written
// by the I5 monitor in App/Outcomes, a layer that may use the journal). The API of the base commit is kept: P4 asks May before
// the ascend writes the helm, and reports every helm write (HelmWatch's hold included) to Wrote. Total and Read are additive.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One write CWP made to a device, with the player's touch as it was at that moment (for I5 and the journal).</summary>
    internal readonly struct ActuateWrite
    {
        /// <summary>The write's number this round (1, 2, …): a reader keeps the last one it saw.</summary>
        public readonly long Seq;
        /// <summary>The device written.</summary>
        public readonly Item Item;
        /// <summary>The mechanism that wrote (Audit.Mechanism words, "上浮", "掌舵待命").</summary>
        public readonly string Mechanism;
        /// <summary>Why, in Traditional Chinese.</summary>
        public readonly string Why;
        /// <summary>A line was said before the write (Speech or the journal).</summary>
        public readonly bool Said;
        /// <summary>Game seconds of the write.</summary>
        public readonly double At;
        /// <summary>Seconds since a human player last used the device, at the write (+infinity: not this round).</summary>
        public readonly double PlayerSince;
        /// <summary>The player who last used it, or is using it now (null: none).</summary>
        public readonly Character Player;
        /// <summary>A player was using it at the moment of the write.</summary>
        public readonly bool PlayerAt;

        /// <summary>Builds a record.</summary>
        public ActuateWrite(long seq, Item item, string mechanism, string why, bool said, double at, double playerSince, Character player, bool playerAt)
        {
            Seq = seq;
            Item = item;
            Mechanism = mechanism ?? "";
            Why = why ?? "";
            Said = said;
            At = at;
            PlayerSince = playerSince;
            Player = player;
            PlayerAt = playerAt;
        }
    }

    /// <summary>
    /// 裝置寫入 (2.22 design I5): the one gate CWP's own writes to devices go through (a helm's autopilot, later doors and
    /// switches). <see cref="May"/> says whether a player touched the device too recently; <see cref="Wrote"/> records the
    /// write (who, why, whether it was said) for the I5 monitor. It decides nothing else and moves nothing.
    /// </summary>
    internal static partial class Actuate
    {
        /// <summary>Writes kept (the I5 monitor reads them every second; a burst beyond this is counted, not kept).</summary>
        public const int Keep = 64;

        /// <summary>The last writes of the round, oldest first.</summary>
        private static Queue<ActuateWrite> ring => Mine.ring;
        /// <summary>Writes this round.</summary>
        private static ref long total => ref Mine.total;

        /// <summary>Writes recorded this round (the last one's <see cref="ActuateWrite.Seq"/>).</summary>
        public static long Total => total;

        /// <summary>CWP may write <paramref name="item"/> now: no human player used it within <see cref="PlayerTouch.Window"/> seconds.</summary>
        public static bool May(Item item, double now) => item != null && PlayerTouch.Since(item, now) > PlayerTouch.Window;

        /// <summary>
        /// Records a write CWP made to <paramref name="item"/>: the mechanism that wrote (Audit.Mechanism words), why (Traditional
        /// Chinese) and whether a line was said first (<paramref name="said"/>), with the player's touch at this moment. Never
        /// throws (a recording failure is ModLog's).
        /// </summary>
        public static void Wrote(Item item, string mechanism, string why, bool said, double now)
        {
            if (item == null) { return; }
            try
            {
                var at = PlayerTouch.AtNow(item);
                double since = at != null ? 0.0 : PlayerTouch.Since(item, now);
                ring.Enqueue(new ActuateWrite(++total, item, mechanism, why, said, now, since, at ?? PlayerTouch.Who(item), at != null));
                while (ring.Count > Keep) { ring.Dequeue(); }
            }
            catch (Exception e) { ModLog.Error("Actuate.Wrote", e); }
        }

        /// <summary>The kept writes numbered after <paramref name="after"/>, oldest first, into <paramref name="into"/> (the I5 monitor).</summary>
        public static void Read(long after, List<ActuateWrite> into)
        {
            foreach (var w in ring)
            {
                if (w.Seq > after) { into.Add(w); }
            }
        }

        /// <summary>Round start: forgets the writes.</summary>
        internal static void Reset()
        {
            ring.Clear();
            total = 0;
        }
    }
}
