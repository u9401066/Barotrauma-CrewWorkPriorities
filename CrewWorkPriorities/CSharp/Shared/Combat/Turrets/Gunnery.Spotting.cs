// 2.25.2 (bots as the players' teammates): what the gunnery knows, read for one player's gun (the spotter) and for a player at the
// helm. No second track and no second geometry: the contacts and their positions (Callouts, Track), the lead's score (Lead), the
// turret's own arc test on a boss's limbs (Survey) and the fields of fire (Hits). Who says it, and how often, is
// Teamwork/Partners.
using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The gunnery's knowledge for a player at a gun or the helm (2.25.2).</summary>
    internal static partial class Gunnery
    {
        /// <summary>A target for one gun: a hostile, or the turret of an enemy vessel that fires at us.</summary>
        internal struct Mark
        {
            /// <summary>The hostile (null: an enemy turret).</summary>
            public Character Enemy;
            /// <summary>The enemy turret (null: a hostile).</summary>
            public Item Turret;
            /// <summary>Where it is.</summary>
            public Vector2 At;
            /// <summary>Seconds until it reaches the hull (0: it already fires at us).</summary>
            public float Arrival;
            /// <summary>How much it presses (the lead threat's score).</summary>
            public float Score;
            /// <summary>How many of its kind are on the same side of the gun and can be hit too.</summary>
            public int Count;

            /// <summary>Its name.</summary>
            public string Name => Enemy != null ? Enemy.DisplayName : Turret?.Name ?? "";
            /// <summary>Its entity.</summary>
            public Entity Target => (Entity)Enemy ?? Turret;
        }

        /// <summary>Only what someone sees right now is called to a player (two looks of the survey); older contacts are where to look, not a target.</summary>
        private const double MarkFresh = 4.5;
        /// <summary>A target has to stay reachable this long (s): he has to hear it and turn the gun.</summary>
        private const float MarkAhead = 3f;
        /// <summary>No gun of ours has reached the lead threat for this long (s) before the pilot is asked.</summary>
        private const double OutOfReachFor = 4.0;
        /// <summary>A threat nearer to the hull than this (px) follows the sub: moving it is no help; and a move longer than this is no request.</summary>
        private const float AtTheHull = 800f, LongMove = 6000f, ShortMove = 300f;

        private static ref bool atStations => ref Mine.atStations;
        private static ref double unreachedSince => ref Mine.unreachedSince;
        private static ref Character unreached => ref Mine.unreached;

        /// <summary>Battle stations are up as of the last update.</summary>
        internal static bool AtStations => atStations;
        /// <summary>When the crew last called out the hostiles on the radio (the spotter lets that line finish).</summary>
        internal static double LastBattleCall => nextBattleCall - BattleCallGap;

        /// <summary>The turret this player sits at now (null: none).</summary>
        internal static Gun GunOf(Character player)
        {
            foreach (var g in guns) { if (!g.Item.Removed && g.Controller?.Item != null && player.IsAnySelectedItem(g.Controller.Item)) { return g; } }
            return null;
        }

        /// <summary>Someone of the crew sees this hostile right now.</summary>
        private static bool SeenNow(Character enemy, Submarine mainSub, double now) => Awareness.Enabled
            ? contacts.TryGetValue(enemy, out var contact) && now - contact.Seen <= MarkFresh
            : Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition) <= Barotrauma.Items.Components.Sonar.DefaultSonarRange;

        /// <summary>
        /// The best target this gun hits now and in <see cref="MarkAhead"/> s, or false. An enemy turret that fires at us goes first
        /// unless something is about to reach the hull. People inside another vessel are no target (their turrets are).
        /// </summary>
        internal static bool BestMark(Gun g, double now, out Mark best)
        {
            best = default;
            var mainSub = Submarine.MainSub;
            if (mainSub == null || g?.Turret == null || g.Item.Removed) { return false; }
            Vector2 subVelocity = ConvertUnits.ToDisplayUnits(mainSub.Velocity);
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy) || enemy.CurrentHull != null || !SeenNow(enemy, mainSub, now)) { continue; }
                float score = Urgency(enemy, mainSub, subVelocity, false, now, out _, out Vector2 velocity, out float arrival);
                if (score <= best.Score || !Aimable(g, enemy, velocity, arrival, out Vector2 aim)) { continue; }
                best = new Mark { Enemy = enemy, At = aim, Arrival = arrival, Score = score, Count = 1 };
            }
            if (best.Enemy == null || best.Arrival >= ChargeTime)
            {
                if (TurretFirst.Target(g.Turret) is Item turret && FieldsOfFire.Clear(g, turret.WorldPosition))
                {
                    best = new Mark { Turret = turret, At = turret.WorldPosition, Count = 1 };
                    return true;
                }
            }
            if (best.Enemy == null) { return false; }
            int side = BearingIndex(best.At - g.Item.WorldPosition);
            foreach (var other in Character.CharacterList)
            {
                if (other == best.Enemy || other.SpeciesName != best.Enemy.SpeciesName || !Outside(other) || other.CurrentHull != null || !SeenNow(other, mainSub, now)) { continue; }
                if (BearingIndex(other.WorldPosition - g.Item.WorldPosition) == side && Aimable(g, other, Vector2.Zero, 0f, out _)) { best.Count++; }
            }
            return true;
        }

        /// <summary>This gun hits the hostile now and where it will be in <see cref="MarkAhead"/> s (a boss: the nearest part of it in the arc).</summary>
        private static bool Aimable(Gun g, Character enemy, Vector2 velocity, float arrival, out Vector2 aim) =>
            AimPoint(g, enemy, IsBoss(enemy), Vector2.Zero, out aim) && FieldsOfFire.Hits(g, enemy, aim, Predict(aim, velocity, MarkAhead, arrival));

        /// <summary>The gun still hits a target called before (<paramref name="arrival"/>: seconds until it reaches the hull; an enemy turret: 0).</summary>
        internal static bool StillHits(Gun g, Entity target, double now, out float arrival)
        {
            arrival = 0f;
            if (target is Item turret) { return !turret.Removed && turret.Condition > 0f && TurretFirst.Target(g.Turret) == turret; }
            if (target is not Character { Removed: false, IsDead: false } enemy || Submarine.MainSub is not Submarine mainSub || !Outside(enemy) || enemy.CurrentHull != null || !SeenNow(enemy, mainSub, now)) { return false; }
            Urgency(enemy, mainSub, ConvertUnits.ToDisplayUnits(mainSub.Velocity), false, now, out _, out _, out arrival);
            return Aimable(g, enemy, Vector2.Zero, 0f, out _);
        }

        /// <summary>The gun's barrel points at it within about 15°: whoever sits there has it in sight.</summary>
        internal static bool PointsAt(Gun g, Vector2 at) => InBeam(g, at);

        /// <summary>
        /// The lead threat when this gun can't be turned to it at all (vanilla's own arc test, any part of a boss), with another
        /// gun of ours that hits it and who sits there (null: nobody). False: it can, or no other gun helps either.
        /// </summary>
        internal static bool BeyondArc(Gun g, out Character enemy, out Gun other, out Character gunner)
        {
            (enemy, other, gunner) = (lead, null, null);
            if (!FreshLead || lead.CurrentHull != null || g?.Turret == null || CoversAt(g, lead, leadBig, Vector2.Zero)) { return false; }
            other = FieldsOfFire.Other(g, lead, leadPos, out gunner);
            return other != null;
        }

        /// <summary>
        /// No gun of ours has hit the lead threat for <see cref="OutOfReachFor"/> s, and a short move of the sub would bring one to
        /// bear: which gun, and which way. False otherwise (also: it is at the hull and would follow us).
        /// </summary>
        internal static bool OutOfReach(double now, out Character enemy, out Gun gun, out Vector2 move)
        {
            (enemy, gun, move) = (lead, null, Vector2.Zero);
            var mainSub = Submarine.MainSub;
            if (mainSub == null || !FreshLead || lead.CurrentHull != null || Gap(leadPos, mainSub) < AtTheHull || FieldsOfFire.Other(null, lead, leadPos, out _) != null)
            {
                unreachedSince = double.NaN;
                return false;
            }
            if (double.IsNaN(unreachedSince) || unreached != lead) { (unreached, unreachedSince) = (lead, now); }
            // R20 hold: no gun has hit this threat for that long (a monster circles in and out of the arcs)
            if (now - unreachedSince < OutOfReachFor) { return false; }
            gun = FieldsOfFire.Nearest(lead, leadPos, out move);
            float length = move.Length();
            return gun != null && length >= ShortMove && length <= LongMove;
        }

        /// <summary>
        /// A gun that hits the lead threat with nobody at it, nobody coming and nobody the battle stations could send, while no
        /// other gun that hits it is manned (null: none): only a player can take it.
        /// </summary>
        internal static Gun Deserted(double now, out Character enemy)
        {
            enemy = lead;
            if (!FreshLead || lead.CurrentHull != null || FieldsOfFire.Covers(lead, out _, true)) { return null; }
            var gun = FieldsOfFire.Other(null, lead, leadPos, out var gunner);
            return gun != null && gunner == null && !Coming(gun) && !CanMan(gun, now) ? gun : null;
        }

        /// <summary>Where a point lies from another, in the speech language ("左上方", "to the upper left").</summary>
        internal static string DirFrom(Vector2 from, Vector2 to) => BearingIndex(to - from) switch
        {
            0 => Lines.Get("partner.at.right", "右方"),
            1 => Lines.Get("partner.at.upright", "右上方"),
            2 => Lines.Get("partner.at.up", "上方"),
            3 => Lines.Get("partner.at.upleft", "左上方"),
            4 => Lines.Get("partner.at.left", "左方"),
            5 => Lines.Get("partner.at.downleft", "左下方"),
            6 => Lines.Get("partner.at.down", "下方"),
            _ => Lines.Get("partner.at.downright", "右下方"),
        };

        /// <summary>Which way the sub should go, in the speech language ("往左上方", "up and to the left": Gunnery.WayOut's words).</summary>
        internal static string WayWords(Vector2 move) => DirWords(move);

        /// <summary>Metres between two points, for a line.</summary>
        internal static string Far(Vector2 from, Vector2 to) => $"{Vector2.Distance(from, to) * Physics.DisplayToRealWorldRatio:0}";

        /// <summary>Round start.</summary>
        private static void ResetSpotting()
        {
            atStations = false;
            unreachedSince = double.NaN;
            unreached = null;
        }
    }
}
