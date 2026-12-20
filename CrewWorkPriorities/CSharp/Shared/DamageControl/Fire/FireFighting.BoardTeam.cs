// 2.22.8 (K1, SPEC-2.22.8 §3.1, §10): the fire team's second while the board grants it (FireFighting.BoardDecides): the
// burning rooms, the hands each room's fire needs (FireSafety's model, as the 2.20.7 team sized it, without the LINQ), who is
// on the team (the live FireTeam leases), the room's dead letter after 15 s without a hand, and the team's journal line.
// The 2.20.7 pick (RefreshTeam) runs only with the board not deciding.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): the board-granted fire team's refresh.</summary>
    internal static partial class FireFighting
    {
        /// <summary>The journal and console tag of the fire team's lines.</summary>
        private const string FireTag = "火場";
        /// <summary>Seconds a published hand may stay ungranted before its dead letter (§10.1, §9 fire.team.none).</summary>
        private const double DeadLetterAfter = 15.0;

        /// <summary>This second's bots that could join (the healthy test, FireSafety's fighters per room, minteam).</summary>
        private static readonly List<Character> pool = new List<Character>();
        /// <summary>FireSafety.UpdateRooms's fighters per room: the pool's bots that may fight it (made once).</summary>
        private static readonly Func<Hull, int> PoolFighters = CountFighters;
        /// <summary>FireSafety.UpdateRooms's fighters with no fire: none (made once).</summary>
        private static readonly Func<Hull, int> NoFighters = h => 0;
        /// <summary>Since when each published (hull, slot) has had no hand (removed while held).</summary>
        private static readonly Dictionary<int, double> unheldSince = new Dictionary<int, double>();
        /// <summary>The (hull, slot) dead letters already written in this fire.</summary>
        private static readonly HashSet<int> deadLettered = new HashSet<int>();
        /// <summary>The rooms burning at the last refresh (a new fire counts once).</summary>
        private static readonly HashSet<Hull> wasAlight = new HashSet<Hull>();
        /// <summary>Scratch: this second's burning rooms as a set.</summary>
        private static readonly HashSet<Hull> alightNow = new HashSet<Hull>();
        /// <summary>Scratch: keys of rooms no longer burning.</summary>
        private static readonly List<int> coldKeys = new List<int>();
        /// <summary>Each room's team as last written (the journal line on a change).</summary>
        private static readonly Dictionary<Hull, int> teamSignature = new Dictionary<Hull, int>();
        /// <summary>2.22.9 recheck 2 (r2a-1): rooms handed to vanilla, contained as "nobody can get there" while a bot could go, since when.</summary>
        private static readonly Dictionary<Hull, double> noHandsSince = new Dictionary<Hull, double>();
        /// <summary>Scratch: rooms whose vanilla-hands clock is dropped (no longer burning).</summary>
        private static readonly List<Hull> coldHulls = new List<Hull>();
        /// <summary>The dead letters' reasons this round, by reason.</summary>
        private static readonly Dictionary<string, int> deadReasons = new Dictionary<string, int>();

        /// <summary>The round's counts: fires, dead letters, ClaimBook holds found while the board decided.</summary>
        private static int fires, unstaffed, claimsWhileBoard;

        /// <summary>
        /// 2.22.9 review (removal-1, D1): fireboard on but the FireTeam kind not on: the burning rooms for the clocks, no team,
        /// no member held back; vanilla's own fire-fighting does the work (the old team runs only with fireboard off).
        /// 2.22.9 recheck 2 (r2a-1): FireSafety is told the real hands per room (the bots that could go, as the board's pool),
        /// never none: zero hands would mark every fire "nobody can get there" after 3 s and contain it, which keeps vanilla's
        /// fire-fighting off every burning room.
        /// </summary>
        private static void RefreshToVanilla()
        {
            burning.Clear();
            subFire = stationFire = false;
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count == 0 || !HomeScope.IsHome(hull.Submarine) || !Awareness.Known(Awareness.Kind.Fire, hull)) { continue; }
                burning.Add(hull);
                if (WorldState.IsCrewSub(hull.Submarine)) { subFire = true; }
                if (HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station) { stationFire = true; }
            }
            if (burning.Count > 0) { lastFireTime = Timing.TotalTime; }
            wasBurning = burning.Count > 0;
            assigned.Clear();
            teams.Clear();
            teamComplete = healthyCandidate = false;
            pool.Clear();
            if (burning.Count > 0 && Config.IsAuthority)
            {
                // 2.22.9 recheck 3 (r3a-2): the healthy-hand flag as RefreshBoard sets it, so the wounded still leave fires to
                // healthy crew (FireSafety.WoundedLeaveFires) in the vanilla hand-off too.
                foreach (var c in Character.CharacterList)
                {
                    if (!BoardCandidate(c)) { continue; }
                    pool.Add(c);
                    if (!Casualty.IsWounded(c)) { healthyCandidate = true; }
                }
            }
            FireSafety.UpdateRooms(burning, burning.Count > 0 ? PoolFighters : NoFighters);
            WatchVanillaHands(Timing.TotalTime);
        }

        /// <summary>
        /// 2.22.9 recheck 2 (r2a-1, the 火場 self-check's vanilla line): since when each room handed to vanilla has been called
        /// "nobody can get there" while the pool has a bot that could fight it (removed once that is no longer so).
        /// </summary>
        private static void WatchVanillaHands(double now)
        {
            coldHulls.Clear();
            foreach (var hull in noHandsSince.Keys)
            {
                if (!burning.Contains(hull)) { coldHulls.Add(hull); }
            }
            foreach (var hull in coldHulls) { noHandsSince.Remove(hull); }
            foreach (var hull in burning)
            {
                if (FireSafety.Containing(hull) && FireSafety.NoHands(hull) && CountFighters(hull) > 0)
                {
                    if (!noHandsSince.ContainsKey(hull)) { noHandsSince[hull] = now; }
                }
                else { noHandsSince.Remove(hull); }
            }
        }

        /// <summary>
        /// The board-granted team's second: the burning rooms (as RefreshTeam finds them), FireSafety's rooms with the pool's
        /// fighters, the hands per room (<see cref="NeededBoard"/>), the members (the live leases), the dead letters and the
        /// team line. No member is picked here.
        /// </summary>
        private static void RefreshBoard()
        {
            burning.Clear();
            alightNow.Clear();
            subFire = stationFire = false;
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count == 0 || !HomeScope.IsHome(hull.Submarine) || !Awareness.Known(Awareness.Kind.Fire, hull)) { continue; }
                burning.Add(hull);
                alightNow.Add(hull);
                if (!wasAlight.Contains(hull)) { fires++; }
                if (WorldState.IsCrewSub(hull.Submarine)) { subFire = true; }
                if (HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station) { stationFire = true; }
            }
            ForgetCold();
            double now = Timing.TotalTime;
            if (burning.Count == 0)
            {
                teams.Clear();
                if (wasBurning && Config.IsAuthority) { Journal.Note(FireTag, "火已撲滅", true); }
                wasBurning = teamComplete = healthyCandidate = false;
                FireSafety.UpdateRooms(burning, NoFighters);
                SyncAssigned();
                return;
            }
            lastFireTime = now;
            wasBurning = true;
            if (!Config.IsAuthority) { return; }
            Reveal();
            pool.Clear();
            healthyCandidate = false;
            foreach (var c in Character.CharacterList)
            {
                if (!BoardCandidate(c)) { continue; }
                pool.Add(c);
                if (!Casualty.IsWounded(c)) { healthyCandidate = true; }
            }
            FireSafety.UpdateRooms(burning, PoolFighters);
            NeededBoard();
            SyncAssigned();
            WatchUnstaffed(now);
            NoteTeams();
        }

        /// <summary>The pool's bots that may fight this room's fire (FireSafety.Fightable, cached a second).</summary>
        private static int CountFighters(Hull hull)
        {
            int n = 0;
            foreach (var c in pool)
            {
                if (FireSafety.Fightable(c, hull, out _)) { n++; }
            }
            return n;
        }

        /// <summary>
        /// A bot that could join (the 2.20.7 Eligible without the pick): a managed bot available at home with both hands, no
        /// player order, not drawing blood, fire-fighting in its profile now, and a fire it knows of that it may work at.
        /// </summary>
        private static bool BoardCandidate(Character c)
        {
            if (!c.IsBot || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { return false; }
            if (!WorldState.IsAvailable(c) || !HomeScope.IsAtHome(c) || !WorldState.HasHands(c, both: true) || Escort.HasActiveOrders(ai.ObjectiveManager)) { return false; }
            if (BloodBank.FetchingFor(c) || !FireEntryHolds(c)) { return false; }
            foreach (var h in burning)
            {
                if (Awareness.Knows(c, Awareness.Kind.Fire, h) && HomeScope.MayWorkAt(c, h.Submarine, HomeWork.Fire, lifeCritical: true) && !Roster.TetherBlocks(c, h)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The hands per burning room (TeamFor), as <see cref="Needed"/> sizes them: with fire safety enough to put it out within
        /// FireTime (one more for someone down in its flames, the extra hands after spraying without winning), minteam for the
        /// only fire when there are bots without a damage-control job; none for a room being contained. Without fire safety: one
        /// per room and per 150 px, minteam for the only fire.
        /// </summary>
        private static void NeededBoard()
        {
            teams.Clear();
            int rooms = 0;
            foreach (var hull in burning) { if (!FireSafety.Containing(hull)) { rooms++; } }
            int free = 0;
            foreach (var c in pool) { if (assigned.Contains(c) || !Dispatch.HasDuty(c)) { free++; } }
            bool enough = free >= Settings.MinTeam;
            float amount = 0f;
            if (FireSafety.On)
            {
                var stock = FireSafety.Extinguishing();
                amount = stock.Amount > 0f ? stock.Amount : 60f;
            }
            foreach (var hull in burning)
            {
                if (FireSafety.Containing(hull)) { continue; }
                float width = Width(hull);
                int hands;
                if (FireSafety.On)
                {
                    hands = FireSafety.HandsNeeded(width, hull.FireSources.Count, hull.OxygenPercentage, amount, FireSafety.Settings.FireTime);
                    if (DownedIn(hull)) { hands++; }
                    hands = TeamOf(hands, Settings.MinTeam, rooms == 1, enough, FireSafety.ExtraHands(hull));
                }
                else { hands = TeamOf(Math.Max(1, 1 + (int)(width / WidthPerHand)), Settings.MinTeam, rooms == 1, enough, 0); }
                teams[hull] = hands;
            }
        }

        /// <summary>Someone down in this room's flames (an extra hand: they can't leave unaided).</summary>
        private static bool DownedIn(Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.IsIncapacitated && !c.IsDead && c.CurrentHull == hull && FireSafety.Exposed(c)) { return true; }
            }
            return false;
        }

        /// <summary>The members are the live FireTeam leases' holders on the published keys; the team is complete when every key this second has one.</summary>
        private static void SyncAssigned()
        {
            assigned.Clear();
            int open = 0;
            foreach (var pair in offered)
            {
                if (Leases.Holder(pair.Key) is BoardLease l && l.Live && l.Bot != null) { assigned.Add(l.Bot); }
                else if (offeredNow.Contains(pair.Key)) { open++; }
            }
            teamComplete = burning.Count > 0 && offeredNow.Count > 0 && open == 0;
        }

        /// <summary>
        /// Each published hand without a holder for 15 s gets its dead letter once in this fire: a Problem line with the reason
        /// (the board's block tally or the fire team's own); the room's first hand also on the radio when there is a reason
        /// (§9 fire.team.none, the incident's speech key: one speaker).
        /// </summary>
        private static void WatchUnstaffed(double now)
        {
            foreach (var pair in offered)
            {
                var key = pair.Key;
                var hull = pair.Value;
                int id = hull.ID * MaxKeys + Math.Min(Math.Max(0, key.Sub), MaxKeys - 1);
                if (!offeredNow.Contains(key) || (Leases.Holder(key) is BoardLease l && l.Live))
                {
                    unheldSince.Remove(id);
                    continue;
                }
                if (!unheldSince.TryGetValue(id, out double since)) { unheldSince[id] = since = now; }
                if (now - since < DeadLetterAfter || deadLettered.Contains(id)) { continue; }
                deadLettered.Add(id);
                DeadLetter(hull, key.Sub);
            }
        }

        /// <summary>One hand's dead letter: counted, its reason tallied, the Problem line, and the first hand's radio line.</summary>
        private static void DeadLetter(Hull hull, int slot)
        {
            unstaffed++;
            string why = FighterOutsideBoard(hull) ?? BoardWhy(hull);
            string reason = why ?? "原因不明";
            deadReasons[reason] = deadReasons.TryGetValue(reason, out int n) ? n + 1 : 1;
            string room = Awareness.RoomName(hull);
            Log.Problem(LogArea.Damage, $"[CWP 火場] {room} 第 {slot + 1} 個人：沒人能去（{reason}）");
            if (slot != 0 || why == null) { return; }
            var speaker = Speaker(hull);
            if (speaker == null) { return; }
            var stake = readings.TryGetValue(hull, out var r) && r.Trapped ? Speech.LifeWarning : default;
            Speech.Say(speaker, Talk.Help, Topic.Damage, Lines.Get("fire.team.none", "[room]的火沒人能去：[reason]。", ("room", room), ("reason", SpokenWhy(why))),
                "cwpfireteam.none", IncidentBook.SpeechKey(IncidentKind.Fire, hull.ID), stake, 60f);
        }

        /// <summary>The nearest bot able to speak that knows of this fire (null: none).</summary>
        private static Character Speaker(Hull hull)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Speech.CanSpeak(c) || !Awareness.Knows(c, Awareness.Kind.Fire, hull)) { continue; }
                float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(c.WorldPosition, hull.WorldPosition);
                if (d < bestDistance) { best = c; bestDistance = d; }
            }
            return best;
        }

        /// <summary>
        /// The [CWP 火場] key line when a room's team changes: "火災 機艙（3 個火源，寬 420）→ 滅火隊 3 人：Liza 1.0、Brady 0.5、
        /// Carl 0.25 條命（份量）" (each hand's share of the room's stake).
        /// </summary>
        private static void NoteTeams()
        {
            foreach (var hull in burning)
            {
                int signature = 17;
                int hands = 0;
                for (int s = 0; s < MaxKeys; s++)
                {
                    if (Leases.Holder(new WorkKey(WorkKind.FireTeam, hull.ID, s)) is BoardLease l && l.Live && l.Bot != null && offered.ContainsKey(l.Key))
                    {
                        unchecked { signature = signature * 31 + (l.Bot.ID + 1) * (s + 7); }
                        hands++;
                    }
                }
                if (teamSignature.TryGetValue(hull, out int last) && last == signature) { continue; }
                teamSignature[hull] = signature;
                if (hands == 0) { continue; }
                var sb = new StringBuilder();
                sb.Append("火災 ").Append(Awareness.RoomName(hull)).Append("（").Append(hull.FireSources.Count).Append(" 個火源，寬 ").Append(Width(hull).ToString("0"))
                    .Append("）→ 滅火隊 ").Append(hands).Append(" 人：");
                float lives = readings.TryGetValue(hull, out var r) ? FireStake.Lives(r, Weights.Default, HazardMap.Aboard()) : 0f;
                int written = 0;
                for (int s = 0; s < MaxKeys; s++)
                {
                    if (Leases.Holder(new WorkKey(WorkKind.FireTeam, hull.ID, s)) is not BoardLease l || !l.Live || l.Bot == null) { continue; }
                    if (written++ > 0) { sb.Append("、"); }
                    sb.Append(l.Bot.Name).Append(' ').Append((lives * Weights.Default.HandShare(s)).ToString("0.00"));
                }
                sb.Append(" 條命（份量）");
                Journal.Note(FireTag, sb.ToString(), true);
            }
        }

        /// <summary>The rooms no longer burning: their grant announcements, dead letters, unheld clocks and team lines are forgotten.</summary>
        private static void ForgetCold()
        {
            foreach (var h in wasAlight)
            {
                if (alightNow.Contains(h)) { continue; }
                teamSignature.Remove(h);
                for (int s = 0; s < MaxKeys; s++)
                {
                    int id = h.ID * MaxKeys + s;
                    announced.Remove(id);
                    deadLettered.Remove(id);
                    unheldSince.Remove(id);
                }
            }
            wasAlight.Clear();
            foreach (var h in alightNow) { wasAlight.Add(h); }
            if (unheldSince.Count > 64)
            {
                coldKeys.Clear();
                foreach (var id in unheldSince.Keys) { coldKeys.Add(id); }
                foreach (var id in coldKeys) { unheldSince.Remove(id); }
            }
        }

        /// <summary>The board team's memory forgotten (round start).</summary>
        private static void ResetBoardTeam()
        {
            pool.Clear();
            unheldSince.Clear();
            deadLettered.Clear();
            wasAlight.Clear();
            alightNow.Clear();
            teamSignature.Clear();
            noHandsSince.Clear();
            deadReasons.Clear();
            fires = unstaffed = claimsWhileBoard = 0;
        }
    }
}
