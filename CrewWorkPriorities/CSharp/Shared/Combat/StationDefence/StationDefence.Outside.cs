// 2.23.0 K2 (SPEC-2.23.0 §2), reviewed: which enemy outside raises the alarm. It takes an attack, or a strong enemy really coming
// closer, or an enemy vessel's incident; and the same enemy raises it once: when that alert ends without an attack it is
// ignored until it attacks, comes inside or goes away. The candidates are the open-water publisher's threats.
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
        private static readonly Dictionary<Character, (double At, float Distance, bool Closing)> approach = new Dictionary<Character, (double, float, bool)>();
        /// <summary>The enemies (creatures, humans, vessels) that raised or kept this alarm from outside, and those ignored since an alert ended without their attack.</summary>
        private static readonly HashSet<Entity> raisedBy = new HashSet<Entity>(), ignored = new HashSet<Entity>();
        /// <summary>Scratch: the enemies in the water near home with their distance to the nearer hull; the vessels' incidents; what to forget.</summary>
        private static readonly List<(Character Who, float Distance)> outside = new List<(Character, float)>();
        private static readonly List<(int Key, IncidentState State)> vessels = new List<(int, IncidentState)>();
        private static readonly List<Entity> goneAway = new List<Entity>();

        /// <summary>Round start or the defence off: no enemy known outside, none ignored.</summary>
        private static void ResetOutside()
        {
            approach.Clear();
            raisedBy.Clear();
            ignored.Clear();
        }

        /// <summary>An alert ended without these attacking: they no longer raise one just by being there.</summary>
        private static void IgnoreOutside()
        {
            ignored.UnionWith(raisedBy);
            raisedBy.Clear();
        }

        /// <summary>The enemy outside while docked at home, in words (null: none).</summary>
        private static string OutsideThreat(double now)
        {
            if (!AtHome)
            {
                ResetOutside();
                return null;
            }
            string words = null;
            vessels.Clear();
            IncidentBook.Of(IncidentKind.EnemyVessel, vessels);
            foreach (var (key, state) in vessels)
            {
                if (System.Array.IndexOf(HazardOpen, state) < 0 || Entity.FindEntityByID((ushort)key) is not Submarine vessel) { continue; }
                if (state == IncidentState.Working) { ignored.Remove(vessel); }
                if (ignored.Contains(vessel)) { continue; }
                raisedBy.Add(vessel);
                words = "敵船";
            }
            Boarding.Water.OutsideInto(outside, HomeScope.Station, Submarine.MainSub, GoneRange);
            foreach (var (who, distance) in outside)
            {
                bool closing = Closing(who, distance, now);
                if (HomeFacts.IsPest(who)) { continue; }
                bool attacks = HomeScope.AttackedRecently(who) || Gnaws(who, distance);
                if (attacks) { ignored.Remove(who); }
                else if (!closing || distance > OutsideRange || ignored.Contains(who) || Boarding.ThreatUnits(who) < ThreatUnitsMin || !KnownOutside(who)) { continue; }
                raisedBy.Add(who);
                words ??= $"{who.DisplayName}{(attacks ? "在攻擊" : "靠近中")}（{distance / 100f:0} 公尺）";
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

        /// <summary>A monster at the hull whose own AI is attacking our sub or station (heard through the hull).</summary>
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
            foreach (var who in ignored) { if (!Near(who)) { goneAway.Add(who); } }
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
