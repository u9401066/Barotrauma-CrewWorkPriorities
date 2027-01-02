// 2.26.0 (B10): split from Boarding.WaterLines.cs (the file limit): one charge's spell of needing help, now with the threats it is about.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's water publisher: a charge's spell.</summary>
    internal static partial class Boarding
    {
        /// <summary>The spell of one charge (2.22.5 §3.1).</summary>
        internal static partial class Water
        {
            /// <summary>A single departure. Closing on the exit is progress even when the ship is moving.</summary>
            internal sealed class Approach
            {
                internal readonly int Lease;
                internal readonly Hull Exit;
                private readonly double until;
                private float best;
                private double moved = double.NegativeInfinity;

                internal Approach(int lease, Hull exit, double start, float seconds, float distance)
                {
                    Lease = lease;
                    Exit = exit;
                    best = distance;
                    until = start + (float.IsFinite(seconds) ? Math.Clamp(seconds + 3f, (float)HoldNeed, 30f) : HoldNeed);
                }

                /// <summary>Half a metre towards the hatch, not pacing or drifting. Never slide the ETA window.</summary>
                internal bool Progress(int lease, double now, float distance)
                {
                    if (lease != Lease || now >= until) { return false; }
                    if (distance <= best - 0.5f * PixelsPerMetre) { best = distance; moved = now; }
                    return now - moved < 5.0;
                }
            }

            /// <summary>Known clearance wins. A brief loss of contact can extend a moving departure only.</summary>
            internal static bool KeepContact(bool cleared, double gap, bool moving) =>
                !cleared && (gap < HoldNeed || moving);

            /// <summary>One charge's spell of needing help (from the first offer until its cover is dropped).</summary>
            internal sealed class Episode
            {
                /// <summary>Game seconds the spell began.</summary>
                public double Since;
                /// <summary>Game seconds the rule last asked for help (q_raw &gt; 0, or down with a threat near).</summary>
                public double LastNeed;
                /// <summary>The threats of that reading (B10, 2.26.0; none when he only has to be fetched).</summary>
                public readonly List<Character> Near = new List<Character>();
                /// <summary>There were threats, and all of them are dead.</summary>
                public bool Over => Near.Count > 0 && Near.TrueForAll(t => t.Removed || t.IsDead);
                /// <summary>Help is needed now, for these.</summary>
                public void Needed(double now, List<Character> foes) { LastNeed = now; Near.Clear(); Near.AddRange(foes); }
                /// <summary>The offers' q now.</summary>
                public float Q;
                /// <summary>q_raw at the last reading (Σ weights − BoardThreat × fighters).</summary>
                public float QRaw;
                /// <summary>Threats near at the last reading.</summary>
                public int Threats;
                /// <summary>Someone was granted in this spell (counted once in <see cref="Covered"/>).</summary>
                public bool Granted;
                /// <summary>A gap in contact can keep existing guards, never recruit their replacements.</summary>
                public bool HoldOnly;
                /// <summary>Only the most recent grant of each seat, cleared with the episode.</summary>
                private readonly Dictionary<int, Approach> departures = new Dictionary<int, Approach>();
                /// <summary>Why the charge's last hold was withdrawn, for the lease log.</summary>
                public string EndReason;

                internal void Depart(BoardLease lease, Character charge)
                {
                    int seat = lease.Key.Sub;
                    departures.Remove(seat);
                    var bot = lease.Bot;
                    if (!HomeScope.IsAtHome(bot)) { return; }
                    float seconds = ToExit(bot, charge.WorldPosition, out int id);
                    if (id == 0 || !float.IsFinite(seconds)) { return; }
                    if (!HumanAIController.HasDivingSuit(bot, OutsideRescue.MinTank, true, true)) { seconds += SuitUpSeconds; }
                    foreach (var exit in exits)
                    {
                        if (exit.ID != id) { continue; }
                        departures[seat] = new Approach(lease.Id, exit, lease.GrantedAt, seconds, Vector2.Distance(bot.WorldPosition, exit.WorldPosition));
                        break;
                    }
                }

                internal bool Moving(BoardLease lease, double now)
                {
                    if (lease?.Bot == null || lease.Bot.Removed || lease.Bot.IsDead ||
                        !departures.TryGetValue(lease.Key.Sub, out var leg) || leg.Exit == null || leg.Exit.Removed ||
                        !HomeScope.IsAtHome(lease.Bot)) { return false; }
                    return leg.Progress(lease.Id, now, Vector2.Distance(lease.Bot.WorldPosition, leg.Exit.WorldPosition));
                }
                /// <summary>A dead letter is open now (counted once per run of it in <see cref="DeadLetters"/>).</summary>
                public bool Dead;
                /// <summary>water.ask was said (once per spell); water.go was, and water.off not yet.</summary>
                public bool Asked, Said;
                /// <summary>Game seconds of the last dead-letter journal line.</summary>
                public double DeadNoted = double.NegativeInfinity;
                /// <summary>Game seconds water.nobody was last said.</summary>
                public double NobodySaid = double.NegativeInfinity;
                /// <summary>The turret-lane hold at the last reading (FiringLanes.RescueHold; null: none).</summary>
                public string Lane;
                /// <summary>Game seconds of the last lane reading.</summary>
                public double LaneAt = double.NegativeInfinity;
                /// <summary>Where the charge was when the offers were last published (the self-check's (d)).</summary>
                public Place Place = Place.Water;
            }
        }
    }
}
