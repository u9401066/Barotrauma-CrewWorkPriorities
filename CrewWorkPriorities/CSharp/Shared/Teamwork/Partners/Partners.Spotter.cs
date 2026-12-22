// 2.25.2: the spotter of a player at a gun. Only a voice: no bot leaves its work for it (the crew's contacts are the crew's
// knowledge anyway, and with one player and eight bots nobody would be spared). Said: the target his gun hits, with side and
// distance from the gun; the next one when that is gone or something else is about to reach the hull; or, when the lead threat is out
// of his arc for good, which gun has it. Not said: what his barrel already points at, another of the same kind on the same side,
// anything the gun does not hit now and three seconds from now.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The spotter (2.25.2).</summary>
    internal static partial class Partners
    {
        /// <summary>What one player at a gun has been told.</summary>
        private sealed class Scope
        {
            /// <summary>The gun.</summary>
            public Item Gun;
            /// <summary>Since when he sits there.</summary>
            public double Since;
            /// <summary>The last target called (or already in his sight), where it was from the gun, and when.</summary>
            public Entity Target;
            public string Kind = "";
            public Vector2 Toward;
            public double At = double.NegativeInfinity;
            /// <summary>Since when that target can't be hit any more (NaN: it can).</summary>
            public double LostSince = double.NaN;
            /// <summary>When he was last told that the threat is out of his arc.</summary>
            public double CantAt = double.NegativeInfinity;
            /// <summary>Who speaks to him: the same voice as long as it can.</summary>
            public Character Voice;
        }

        /// <summary>He has settled at the periscope (s), and the crew's own call of the hostiles is over (s).</summary>
        private const double SatFor = 2.0, AfterCall = 3.0;
        /// <summary>A target that swims in and out of the arc is lost only after this long (s).</summary>
        private const double LostFor = 4.0;
        /// <summary>Another one of the same kind within this angle of the last call (rad, about 40°) is no news for this long (s; APPROX A-25.30).</summary>
        private const float SameSide = 0.7f;
        private const double SameKindFor = 45.0;
        /// <summary>A target this near the hull (s) goes before the one he was given, if that one is still this far from it.</summary>
        private const float Rush = 5f, NoRush = 15f;
        /// <summary>"Out of your arc" at most this often (s).</summary>
        private const double CantAgain = 60.0;

        private static readonly Dictionary<Character, Scope> scopes = new Dictionary<Character, Scope>();

        /// <summary>Every player at a gun while battle stations are up.</summary>
        private static void SpotFor(double now)
        {
            foreach (var p in players)
            {
                var gun = Settings.Spotter ? Gunnery.GunOf(p) : null;
                if (gun == null) { scopes.Remove(p); continue; }
                if (!scopes.TryGetValue(p, out var s) || s.Gun != gun.Item) { scopes[p] = s = new Scope { Gun = gun.Item, Since = now, Voice = s?.Voice }; }
                if (!Gunnery.AtStations || now - s.Since < SatFor || now - Gunnery.LastBattleCall < AfterCall) { continue; }
                Spot(p, gun, s, now);
            }
            if (scopes.Count > players.Count) { foreach (var gone in new List<Character>(scopes.Keys)) { if (!players.Contains(gone)) { scopes.Remove(gone); } } }
        }

        /// <summary>One player's second: is there something to call, and is it news to him.</summary>
        private static void Spot(Character p, Gunnery.Gun gun, Scope s, double now)
        {
            if (!Gunnery.BestMark(gun, now, out var mark))
            {
                Beyond(p, gun, s, now);
                return;
            }
            var from = gun.Item.WorldPosition;
            var toward = Vector2.Normalize(mark.At - from);
            if (Gunnery.PointsAt(gun, mark.At))
            {
                // He has it in his sight: known, nothing to say.
                Called(s, mark, toward, now);
                return;
            }
            bool next = s.Target != null;
            if (next && !News(gun, s, mark, toward, now)) { return; }
            if (!Speech.MayTell(p, Word.Gun, now) || Voice(s, p, mark.Enemy) is not Character voice) { return; }
            string what = mark.Count > 1 ? $"{mark.Name} ×{mark.Count}" : mark.Name;
            var values = new (string, string)[] { ("player", p.DisplayName), ("dir", Gunnery.DirFrom(from, mark.At)), ("m", Gunnery.Far(from, mark.At)), ("enemy", what) };
            string text = mark.Turret != null
                ? Lines.Get("partner.spot.turret", "[player]，敵船的[enemy]在開火，[dir] [m] 公尺，你打得到！", values)
                : next ? Lines.Get("partner.spot.next", "[player]，下一個：[dir] [m] 公尺，[enemy]！", values)
                : Lines.Get("partner.spot.first", "[player]，[dir] [m] 公尺，[enemy]，你那座打得到！", values);
            if (Speech.Tell(voice, p, Word.Gun, Topic.Gunnery, text, $"cwpspot{mark.Target.ID}", 10f)) { Called(s, mark, toward, now); }
        }

        /// <summary>
        /// The target is news: the last one is gone (or out of reach a while), or this one is about to reach the hull and that one
        /// isn't. More of the same kind on the same side is what he is shooting at already.
        /// </summary>
        private static bool News(Gunnery.Gun gun, Scope s, in Gunnery.Mark mark, Vector2 toward, double now)
        {
            if (s.Target == mark.Target) { s.LostSince = double.NaN; return false; }
            bool gone = s.Target.Removed || s.Target is Character { IsDead: true } or Item { Condition: <= 0f };
            bool still = Gunnery.StillHits(gun, s.Target, now, out float arrival);
            if (still) { s.LostSince = double.NaN; }
            else if (double.IsNaN(s.LostSince)) { s.LostSince = now; }
            if (s.Kind == mark.Name && now - s.At < SameKindFor && Vector2.Dot(s.Toward, toward) >= System.MathF.Cos(SameSide)) { return false; }
            return gone || (!still && now - s.LostSince >= LostFor) || (still && mark.Enemy != null && mark.Arrival < Rush && arrival > NoRush);
        }

        /// <summary>He knows this target now.</summary>
        private static void Called(Scope s, in Gunnery.Mark mark, Vector2 toward, double now)
        {
            (s.Target, s.Kind, s.Toward, s.At, s.LostSince) = (mark.Target, mark.Name, toward, now, double.NaN);
        }

        /// <summary>
        /// Nothing for his gun: when the lead threat is where it can't be turned to and another gun hits it, he hears which (and
        /// who is at it, or that nobody is: he may go there himself).
        /// </summary>
        private static void Beyond(Character p, Gunnery.Gun gun, Scope s, double now)
        {
            if (now - s.CantAt < CantAgain || !Speech.MayTell(p, Word.Gun, now) || !Gunnery.BeyondArc(gun, out var enemy, out var other, out var gunner) || gunner == p) { return; }
            if (Voice(s, p, gunner) is not Character voice) { return; }
            var values = new (string, string)[] { ("player", p.DisplayName), ("enemy", enemy.DisplayName), ("dir", Gunnery.DirFrom(gun.Item.WorldPosition, enemy.WorldPosition)),
                ("gun", other.Name), ("gunner", gunner?.DisplayName ?? "") };
            string text = gunner != null
                ? Lines.Get("partner.spot.theirs", "[player]，[dir]的[enemy]你那座轉不過去，[gunner]的[gun]在打。", values)
                : Lines.Get("partner.spot.empty", "[player]，[dir]的[enemy]你那座轉不過去，[gun]打得到，現在沒人坐。", values);
            if (Speech.Tell(voice, p, Word.Gun, Topic.Gunnery, text, "cwpspotbeyond", (float)CantAgain)) { s.CantAt = now; }
        }

        /// <summary>
        /// A player's sonar (or periscope) found something new: the other players at the guns hear it, whether or not it is in range
        /// yet. The finder has seen it himself, so with one player nobody is told (the battle call comes when it is near).
        /// </summary>
        internal static void SonarContact(Character finder, Character enemy, int count, Submarine mainSub)
        {
            if (!Settings.Sonar) { return; }
            foreach (var p in Character.CharacterList)
            {
                if (p == finder || !Players.Present(p) || !Sides.IsCrew(p) || Gunnery.GunOf(p) is not Gunnery.Gun gun || Speech.VoiceFor(p) is not Character voice) { continue; }
                Speech.Tell(voice, p, Word.Gun, Topic.Contact, Lines.Get("partner.sonar", "[player]，[finder]在聲納上看到[enemy]，[dir] [m] 公尺！",
                    ("player", p.DisplayName), ("finder", finder.DisplayName), ("enemy", count > 1 ? $"{enemy.DisplayName} ×{count}" : enemy.DisplayName),
                    ("dir", Gunnery.DirFrom(gun.Item.WorldPosition, enemy.WorldPosition)), ("m", Gunnery.Far(gun.Item.WorldPosition, enemy.WorldPosition))), $"cwpsonarfor{p.ID}", 15f);
            }
        }

        /// <summary>The voice this player already knows as his spotter, else who saw it, else the nearest he hears.</summary>
        private static Character Voice(Scope s, Character p, Character saw)
        {
            if (s.Voice == null || !Speech.Hears(s.Voice, p)) { s.Voice = Speech.VoiceFor(p, saw); }
            return s.Voice;
        }
    }
}
