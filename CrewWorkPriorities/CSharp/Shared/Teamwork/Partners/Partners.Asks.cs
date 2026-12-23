// 2.25.2: what the crew asks of a player. A request, never an assignment: nothing waits for him, nothing is held for him, and the
// board goes on looking for a bot. One at a time, once for each thing; silence is an answer, and "!busy" keeps the crew from
// asking him for a while.
// - The pilot: no gun of ours hits the lead threat and a short move would bring one to bear. (Who is outside while he sails is
//   HelmWatch.PlayersOut's line; the way out of a losing fight is Gunnery.WayOut's.)
// - A free player: a gun that hits the threat stands empty and no bot can go; or work the board found nobody for, whose own radio
//   line ("... who can go?", WorkBoard.Voice) then asks him by name instead of everyone.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The crew's requests to players (2.25.2).</summary>
    internal static partial class Partners
    {
        /// <summary>The same player is asked for something at most this often (s); after his no, not for this long (s).</summary>
        private const double AskAgain = 60.0, NoFor = 600.0;
        /// <summary>The pilot is asked again about the same threat only after this long (s).</summary>
        private const double SameThreat = 180.0;
        /// <summary>A gun has stood empty with a threat before it for this long (s) before a player is asked.</summary>
        private const double EmptyFor = 6.0;
        /// <summary>A player farther away than this (px, 60 m) isn't asked to come.</summary>
        private const float AskRange = 6000f;

        /// <summary>When each player was last asked, and until when he doesn't want to be.</summary>
        private static Dictionary<Character, double> askedAt => Mine.askedAt;
        private static Dictionary<Character, double> busyUntil => Mine.busyUntil;
        /// <summary>When the pilot was asked about each threat, and when a player was asked for each gun.</summary>
        private static Dictionary<Entity, double> askedFor => Mine.askedFor;
        private static ref double emptySince => ref Mine.emptySince;
        private static ref Item emptyGun => ref Mine.emptyGun;

        /// <summary>Once a second at battle stations: the pilot first (it helps every gun), else one free player for a gun.</summary>
        private static void AskPlayers(double now)
        {
            if (!Settings.Asks || !Gunnery.AtStations || players.Count == 0) { emptySince = double.NaN; return; }
            AskPilot(now);
            AskForGun(now);
        }

        /// <summary>The player at the helm is asked to move the sub so that a gun reaches the lead threat.</summary>
        private static void AskPilot(double now)
        {
            // The clock of "nobody hits it" runs whoever steers, so it is read first.
            bool wanted = Gunnery.OutOfReach(now, out var enemy, out var gun, out var move);
            // The ship is losing, or he was just told to pull away: nobody asks him to go nearer.
            if (Gunnery.CallingAway) { return; }
            if (!wanted || Asked(enemy, SameThreat, now) || Pilot() is not Character pilot || !MayAsk(pilot, now) || !Speech.MayTell(pilot, Word.Gun, now)) { return; }
            if (Speech.VoiceFor(pilot, Gunnery.Seated(gun)) is not Character voice || Submarine.MainSub is not Submarine main) { return; }
            string text = Lines.Get("partner.ask.pilot", "[pilot]，[dir]的[enemy]我們的砲打不到。船能往[move]開大約 [m] 公尺嗎？這樣[gun]就打得到。",
                ("pilot", pilot.DisplayName), ("dir", Gunnery.DirFrom(main.WorldPosition, enemy.WorldPosition)), ("enemy", enemy.DisplayName),
                ("move", Gunnery.WayWords(move)), ("m", Gunnery.Far(Vector2.Zero, move)), ("gun", gun.Name));
            if (!Speech.Tell(voice, pilot, Word.Gun, Topic.Gunnery, text, $"cwpaskpilot{enemy.ID}", (float)AskAgain)) { return; }
            NoteAsked(pilot, enemy, now);
            Log.Detail(LogArea.Combat, $"[CWP 搭檔] 請 {pilot.Name} 移船：沒有砲打得到 {enemy.DisplayName}，往{Gunnery.Bearing(move)}方約 {Gunnery.Far(Vector2.Zero, move)} 公尺後 {gun.Name} 打得到");
        }

        /// <summary>The nearest free player is asked to take a gun nobody else can.</summary>
        private static void AskForGun(double now)
        {
            var gun = Gunnery.Deserted(now, out var enemy);
            if (gun == null) { emptySince = double.NaN; return; }
            if (double.IsNaN(emptySince) || emptyGun != gun.Item) { (emptyGun, emptySince) = (gun.Item, now); }
            if (now - emptySince < EmptyFor || Asked(gun.Item, SameThreat, now)) { return; }
            if (Free(gun.Controller.Item.CurrentHull, gun.Controller.Item.WorldPosition, now) is not Character p || !Speech.MayTell(p, Word.Gun, now) || Speech.VoiceFor(p) is not Character voice) { return; }
            string text = Lines.Get("partner.ask.gun", "[player]，[gun]打得到[enemy]，可是我們沒人走得開，你能去坐嗎？", ("player", p.DisplayName), ("gun", gun.Name), ("enemy", enemy.DisplayName));
            if (!Speech.Tell(voice, p, Word.Gun, Topic.Gunnery, text, $"cwpaskgun{gun.Item.ID}", (float)AskAgain)) { return; }
            NoteAsked(p, gun.Item, now);
            Log.Detail(LogArea.Combat, $"[CWP 搭檔] 請 {p.Name} 去 {gun.Name}：打得到 {enemy.DisplayName}，沒有 bot 能去");
        }

        /// <summary>
        /// For the board's "nobody can get away" (WorkBoard.PlayerFor): the free player to ask by name for this work, never the one it
        /// is about (his own treatment, his own carry). Null: nobody free, or the requests are off, and everyone is asked as before.
        /// He counts as asked once the line was said (<see cref="NoteAskedByBoard"/>).
        /// </summary>
        internal static Character AskedByBoard(WorkOffer offer)
        {
            var site = Leases.HullOf(offer.SiteHull);
            return Settings.Asks ? Free(site, site?.WorldPosition ?? Submarine.MainSub?.WorldPosition ?? Vector2.Zero, GameClock.Now, offer.Key.Target) : null;
        }

        /// <summary>The board's line asked this player.</summary>
        internal static void NoteAskedByBoard(Character player) => NoteAsked(player, null, GameClock.Now);

        /// <summary>"!busy": this player isn't asked for a while; what he hears back.</summary>
        internal static string Busy(Character player, double now)
        {
            busyUntil[player] = now + NoFor;
            return Lines.Get("partner.ask.busy", "知道了，[min] 分鐘內不再找你幫忙。", ("min", $"{NoFor / 60.0:0}"));
        }

        /// <summary>
        /// The nearest player who can do something now, is at home within reach and is at nothing the crew needs him for: no helm,
        /// gun, reactor, patient, weld, repair or machine; he hasn't said he is busy, and nobody asked him a moment ago.
        /// <paramref name="about"/>: the entity id the work is about (himself: not asked).
        /// </summary>
        private static Character Free(Hull site, Vector2 at, double now, int about = 0) => Players.NearestAble(at, c =>
            c.ID != about && Sides.IsCrew(c) && HomeScope.IsAtHome(c) && c.SelectedCharacter == null && PlayerWatch.Doing(c) == PlayerDoing.Nothing && MayAsk(c, now) &&
            Vector2.Distance(c.WorldPosition, at) <= AskRange && (site == null || !float.IsInfinity(HullChart.Seconds(c, site))));

        /// <summary>The player who steers our sub now (null: none).</summary>
        private static Character Pilot()
        {
            foreach (var p in players) { if (PlayerWatch.Doing(p) == PlayerDoing.Helm) { return p; } }
            return null;
        }

        private static bool MayAsk(Character p, double now) =>
            !(askedAt.TryGetValue(p, out double at) && now - at < AskAgain) && !(busyUntil.TryGetValue(p, out double until) && now < until);

        private static bool Asked(Entity about, double within, double now) => askedFor.TryGetValue(about, out double at) && now - at < within;

        private static void NoteAsked(Character p, Entity about, double now)
        {
            askedAt[p] = now;
            if (about == null) { return; }
            if (askedFor.Count > 64) { askedFor.Clear(); }
            askedFor[about] = now;
        }

        private static void ResetAsks()
        {
            askedAt.Clear();
            busyUntil.Clear();
            askedFor.Clear();
            emptySince = double.NaN;
            emptyGun = null;
        }
    }
}
