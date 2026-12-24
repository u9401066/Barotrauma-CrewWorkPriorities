// 2.23.0 K2 (SPEC-2.23.0 §2), reviewed: which enemy outside raises the alarm. 2.26.2 (play 12-24: one crawler that never hurt a
// wall held the whole station in the alarm for 16.7 minutes): a creature counts only when it is getting in: a wall broke under
// its blow, or it is at an open breach (StationDefenceRules.OutsideCounts). What its AI wants is no attack. A human, or an enemy
// vessel's incident, counts as before. The same enemy raises it once: when that alert ends it is set aside until it breaks a
// wall anew, comes inside or goes away. The candidates are the open-water publisher's threats.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The station's defence: the enemy outside.</summary>
    internal static partial class StationDefence
    {
        /// <summary>An enemy in the water this close (px, 60 m) to the station's or the docked sub's hull may be a threat (APPROX A-23.21).</summary>
        private const float OutsideRange = 6000f;
        /// <summary>Beyond this (px, 90 m) an enemy has gone away and may raise the alarm anew (APPROX A-23.21).</summary>
        private const float GoneRange = 9000f;
        /// <summary>The least weight in armed humans of one that only comes closer (a husk 0.5 to 0.9, a crawler 1) (APPROX A-23.21).</summary>
        private const float ThreatUnitsMin = 0.5f;
        /// <summary>Its distance is compared this often (s), and it is coming when it got this much nearer meanwhile (px, 1 m/s) (APPROX A-23.21).</summary>
        private const double ApproachEvery = 5.0;
        private const float ApproachBy = 500f;
        /// <summary>One attacking the hull is at most this far from it (px).</summary>
        private const float GnawRange = 1000f;

        /// <summary>Each enemy's distance at the last comparison, and whether it was coming closer then.</summary>
        private static Dictionary<Character, (double At, float Distance, bool Closing)> approach => Mine.approach;
        /// <summary>The enemies (creatures, humans, vessels) that raised or kept this alarm from outside, and those set aside since an alert ended, with when.</summary>
        private static HashSet<Entity> raisedBy => Mine.raisedBy;
        private static Dictionary<Entity, double> ignored => Mine.ignored;
        /// <summary>Scratch: the enemies in the water near home with their distance to the nearer hull; the vessels' incidents; what to forget.</summary>
        private static List<(Character Who, float Distance)> outside => Mine.outside;
        private static List<(int Key, IncidentState State)> vessels => Mine.vessels;
        private static readonly List<Entity> goneAway = new List<Entity>();
        /// <summary>Scratch: the breach incidents.</summary>
        private static readonly List<(int Key, IncidentState State)> breaches = new List<(int, IncidentState)>();

        /// <summary>Not at home, or the defence off: no enemy known outside, none ignored.</summary>
        private static void ForgetOutside()
        {
            approach.Clear();
            raisedBy.Clear();
            ignored.Clear();
        }

        /// <summary>
        /// An alert ended: these no longer raise one by being there, only by a blow newer than now (before 2.26.2 the state's
        /// ceiling was undone in the same step: the enemy still "attacked").
        /// </summary>
        private static void IgnoreOutside(double now)
        {
            foreach (var who in raisedBy) { ignored[who] = now; }
            raisedBy.Clear();
        }

        /// <summary>The enemy outside while docked at home, in words (null: none).</summary>
        private static string OutsideThreat(double now)
        {
            if (!AtHome)
            {
                ForgetOutside();
                return null;
            }
            string words = null;
            vessels.Clear();
            IncidentBook.Of(IncidentKind.EnemyVessel, vessels);
            foreach (var (key, state) in vessels)
            {
                if (System.Array.IndexOf(HazardOpen, state) < 0 || Entity.FindEntityByID((ushort)key) is not Submarine vessel) { continue; }
                if (state == IncidentState.Working) { ignored.Remove(vessel); }
                if (ignored.ContainsKey(vessel)) { continue; }
                raisedBy.Add(vessel);
                words = "敵船";
            }
            Boarding.Water.OutsideInto(outside, HomeScope.Station, Submarine.MainSub, GoneRange);
            foreach (var (who, distance) in outside)
            {
                bool closing = Closing(who, distance, now);
                if (HomeFacts.IsPest(who)) { continue; }
                bool aside = ignored.TryGetValue(who, out double since);
                bool broke = HomeScope.BrokeAt(who) > (aside ? since : double.NegativeInfinity);
                bool human = who.IsHuman, attacks = human && (HomeScope.AttackedRecently(who) || Gnaws(who, distance));
                var hole = broke || aside || !Gnaws(who, distance) ? null : HoleAt(who);
                bool coming = human && closing && distance <= OutsideRange && !aside && Boarding.ThreatUnits(who) >= ThreatUnitsMin && KnownOutside(who);
                if (!StationDefenceRules.OutsideCounts(human, broke, hole != null, attacks, coming, aside)) { continue; }
                if (broke || attacks) { ignored.Remove(who); }
                raisedBy.Add(who);
                words ??= broke ? $"{who.DisplayName}打破了外牆" : hole != null ? $"{who.DisplayName}在{HullChart.RoomName(hole)}的破洞外面"
                    : $"{who.DisplayName}{(attacks ? "在攻擊" : "靠近中")}（{distance / 100f:0} 公尺）";
            }
            Forget();
            return words;
        }

        /// <summary>It came closer than <see cref="ApproachBy"/> over the last <see cref="ApproachEvery"/> s.</summary>
        private static bool Closing(Character who, float distance, double now)
        {
            if (!approach.TryGetValue(who, out var last))
            {
                approach[who] = (now, distance, false);
                return false;
            }
            // R20 instance: this enemy's own next comparison
            if (now - last.At < ApproachEvery) { return last.Closing; }
            bool closing = last.Distance - distance >= ApproachBy;
            approach[who] = (now, distance, closing);
            return closing;
        }

        /// <summary>2.26.2: the room of home with an open breach that this enemy is at (within <see cref="GnawRange"/> of the room; null: none).</summary>
        private static Hull HoleAt(Character who)
        {
            breaches.Clear();
            IncidentBook.Of(IncidentKind.Breach, breaches);
            foreach (var (key, state) in breaches)
            {
                if (System.Array.IndexOf(HazardOpen, state) < 0 || Leases.HullOf(key) is not Hull hull || hull.Removed || !HomeScope.IsHome(hull.Submarine)) { continue; }
                var r = hull.WorldRect;
                float dx = System.Math.Max(0f, System.Math.Max(r.X - who.WorldPosition.X, who.WorldPosition.X - r.Right));
                float dy = System.Math.Max(0f, System.Math.Max(r.Y - r.Height - who.WorldPosition.Y, who.WorldPosition.Y - r.Y));
                if (dx * dx + dy * dy <= GnawRange * GnawRange) { return hull; }
            }
            return null;
        }

        /// <summary>A monster at the hull whose own AI is after our sub or station (it wants to; whether it does harm is asked apart).</summary>
        private static bool Gnaws(Character who, float distance) =>
            distance <= GnawRange && who.AIController is EnemyAIController { State: AIState.Attack or AIState.Aggressive } ai &&
            ai.SelectedAiTarget?.Entity?.Submarine is Submarine target && HomeScope.IsHome(target);

        /// <summary>The crew knows of it: a sonar or turret contact of the gunnery, or someone at home (a dweller too) sees it, through windows as well.</summary>
        private static bool KnownOutside(Character enemy)
        {
            if (Gunnery.HasContact(enemy)) { return true; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.IsIncapacitated || !c.IsHuman || !(HomeScope.IsDweller(c) || (Sides.IsCrew(c) && HomeScope.IsAtHome(c)))) { continue; }
                if (Vector2.DistanceSquared(c.WorldPosition, enemy.WorldPosition) <= OutsideRange * OutsideRange && Awareness.SeesThroughWindows(c, enemy)) { return true; }
            }
            return false;
        }

        /// <summary>Forgets who is gone (dead, inside, beyond <see cref="GoneRange"/>, a vessel whose incident is over).</summary>
        private static void Forget()
        {
            goneAway.Clear();
            foreach (var who in approach.Keys) { if (!Near(who)) { goneAway.Add(who); } }
            foreach (var who in ignored.Keys) { if (!Near(who)) { goneAway.Add(who); } }
            foreach (var who in goneAway)
            {
                ignored.Remove(who);
                if (who is Character c) { approach.Remove(c); }
            }
        }

        /// <summary>Still among this second's enemies outside.</summary>
        private static bool Near(Entity who)
        {
            foreach (var o in outside) { if (o.Who == who) { return true; } }
            foreach (var v in vessels) { if (System.Array.IndexOf(HazardOpen, v.State) >= 0 && v.Key == who.ID) { return who is Submarine; } }
            return false;
        }
    }
}
