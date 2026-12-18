// 2.22.7 (K3, SPEC-2.22.7 §3.9 S1, rules 1-6; A-7.6, A-7.7): the wrecks and ruins the crew has stood in this round, whether
// each may be salvaged now, and its hands and bot-seconds. <IncidentFixes salvagewrecks> (default off). App/BoardKinds wires
// Tick into the actuator's 1 Hz monitors and Reset into the round reset; App/Outcomes prints RoundLine as 拾回 (the round
// line and the self-check are in SalvageSites.Report.cs).
// Ref R82: the dead-wreck test is vanilla's own (EventManager.cs:605 @ v1.15.40.0 (0d8280eb13):
// s.Info.IsWreck && (s.WreckAI == null || !s.WreckAI.IsAlive); Submarine.cs:477 WreckAI). Derived (the same test).
// Ref R86: ruins are Submarines of SubmarineInfo.Type Ruin (Level.Ruins; Sides.PlaceOf reads the type). Idea only.
// Ref R87: Tags.GuardianShelter ("guardianshelter", the guardian pods of Content/Items/Alien/alienitems.xml, whose trigger
// shelters a "ruinguardian" in radius 100) and the guardians' species tag (CharacterParams.cs:31 HasTag). Idea only.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 沉船遺跡拾回的地點 (2.22.7 §3.9, &lt;IncidentFixes salvagewrecks&gt;): which wrecks and ruins the crew has stood in this round
    /// (known, I3), which are dead, clear of able hostiles for Hysteresis.SalvageClear and still near our sub (Hysteresis.SubStill),
    /// and each site's hands and bot-seconds budget. Bots never explore for salvage; never an outpost, a friendly or neutral sub.
    /// </summary>
    internal static partial class SalvageSites
    {
        /// <summary>One wreck or ruin the crew has stood in this round.</summary>
        internal sealed class Site
        {
            /// <summary>The site's sub.</summary>
            public Submarine Sub;
            /// <summary>Wreck or Ruin.</summary>
            public Place Place;
            /// <summary>When a crew character first stood in it this round.</summary>
            public double VisitedAt;
            /// <summary>The last second an able hostile was seen in or near it (set at the first visit: unscanned is not clear).</summary>
            public double HostileAt;
            /// <summary>The first second of the current sighting streak (self-check 拾回 (b)).</summary>
            public double HostileSince = double.NegativeInfinity;
            /// <summary>The last hostile seen there ("" until one is).</summary>
            public string HostileName = "";
            /// <summary>Metres from the site's box of the last hostile seen (0: inside).</summary>
            public float HostileMeters;
            /// <summary>Ruins: the last second a live guardian (or a pod's occupant) was seen in or near it (A-7.7).</summary>
            public double GuardAt = double.NegativeInfinity;
            /// <summary>Bot-seconds spent by salvagers on it this round (the salvagetime budget, per site).</summary>
            public float BotSeconds;
            /// <summary>The budget ran out (counted and said once).</summary>
            public bool BudgetOut;
            /// <summary>salvage.go was said for it (once per site per round).</summary>
            public bool GoSaid;
            /// <summary>salvage.back was said for it (once per site).</summary>
            public bool BackSaid;
            /// <summary>When salvage.stop was last said (at most once per 60 s per site).</summary>
            public double StopSaidAt = double.NegativeInfinity;
            /// <summary>Items brought home from it, by WreckSalvage's role order (the last slot: other items, 2.22.7 recheck 2 r2a-7).</summary>
            public readonly int[] Brought = new int[WreckSalvage.RoleCount];
            /// <summary>Salvage runs stopped by a hostile.</summary>
            public int Aborts;
            /// <summary>The last reason it was not salvageable (the detail line prints on change).</summary>
            public string LastWhy;
            /// <summary>The last salvager who brought something from it (the salvage.back speaker).</summary>
            public Character LastHand;
            /// <summary>Ruins: its guardian pods (Tags.GuardianShelter), listed at the first visit.</summary>
            public readonly List<Item> Pods = new List<Item>();
        }

        /// <summary>Our main sub moving at least this fast (m/s; Submarine.Velocity is in sim units, metres) is "moving" (rule 5).</summary>
        private const float MovingSpeed = 2f;
        /// <summary>A character within this many px of a guardian pod is its occupant (the pod's trigger radius is 100).</summary>
        private const float PodRange = 150f;
        /// <summary>salvage.stop at most once per site per this many seconds (§9).</summary>
        private const double StopLineEvery = 60.0;
        /// <summary>Seconds a sighting streak may run with a live salvage job before self-check 拾回 (b) fails.</summary>
        internal const double HostileGrace = 5.0;
        /// <summary>A gap longer than this between two sightings starts a new streak (the scan is once a second).</summary>
        private const double StreakGap = 1.5;
        /// <summary>Held items remembered before the table is cleared (a round's worth; no item walk).</summary>
        private const int HeldMax = 1024;
        /// <summary>px per metre (vanilla's display unit).</summary>
        private const float PxPerMetre = 100f;
        private static readonly Identifier RuinGuardian = "ruinguardian".ToIdentifier();

        /// <summary>The sites by sub ID.</summary>
        private static readonly Dictionary<int, Site> sites = new Dictionary<int, Site>();
        /// <summary>The same sites, for loops without a dictionary enumerator.</summary>
        private static readonly List<Site> list = new List<Site>();
        /// <summary>Characters a client controlled this round (a player's body is never salvaged, A-7.11).</summary>
        private static readonly HashSet<Character> played = new HashSet<Character>();
        /// <summary>The last second a player held each item in a hand (the 60 s rule beside PlayerTouch's selections).</summary>
        private static readonly Dictionary<Item, double> held = new Dictionary<Item, double>();
        /// <summary>The last second our main sub moved at <see cref="MovingSpeed"/> or more.</summary>
        private static double movedAt = double.NegativeInfinity;
        /// <summary>The previous tick (the bot-seconds' step).</summary>
        private static double lastTick = double.NaN;
        /// <summary>The tick's own perf slot (§11: at most 0.1 ms a second).</summary>
        private static readonly Perf.Slot perf = Perf.Own("拾回地點");

        /// <summary>A crew character (player or bot) has stood in one of the sub's hulls this round.</summary>
        internal static bool Visited(Submarine sub) => sub != null && sites.ContainsKey(sub.ID);

        /// <summary>The site record of a visited wreck or ruin (null: none).</summary>
        internal static Site Of(Submarine sub) => sub != null && sites.TryGetValue(sub.ID, out var s) ? s : null;

        /// <summary>The visited sites (read-only use).</summary>
        internal static IReadOnlyList<Site> All => list;

        /// <summary>A client controls or controlled this character this round (A-7.11).</summary>
        internal static bool Played(Character c) => c != null && (c.IsRemotePlayer || c.IsPlayer || played.Contains(c));

        /// <summary>Seconds since a player held <paramref name="item"/> in a hand or had it (or its container) selected (+infinity: not this round).</summary>
        internal static double PlayerSince(Item item, double now)
        {
            double since = Math.Min(PlayerTouch.Since(item, now), item.Container != null ? PlayerTouch.Since(item.Container, now) : double.PositiveInfinity);
            if (held.TryGetValue(item, out double at)) { since = Math.Min(since, Math.Max(0.0, now - at)); }
            return since;
        }

        /// <summary>A hostile was seen in or near the site within the last second (rule 4's stop, the jobs' Abort).</summary>
        internal static bool HostileNow(Submarine sub) => sub != null && sites.TryGetValue(sub.ID, out var s) && Timing.TotalTime - s.HostileAt < StreakGap;

        /// <summary>
        /// The site may be salvaged now (§3.9 rules 1-6); <paramref name="why"/> the first rule that fails, in words (null: it may).
        /// </summary>
        internal static bool Salvageable(Submarine sub, out string why)
        {
            why = null;
            double now = Timing.TotalTime;
            if (!Fixes.IncidentSalvageWrecks.On || !BoardJobs.On) { why = "沉船遺跡拾回關閉"; return false; }
            var place = Sides.PlaceOf(sub);
            if (sub == null || sub.Removed || place is not (Place.Wreck or Place.Ruin) || sub.TeamID == CharacterTeamType.FriendlyNPC)
            {
                why = $"{Sides.Words(place)}：不拾回";
                return false;
            }
            if (!sites.TryGetValue(sub.ID, out var s)) { why = "沒人進去過"; return false; }
            // Rule 3 (V7): vanilla's own dead-wreck test (EventManager's per-wreck events); ruins by A-7.7.
            if (place == Place.Wreck && sub.WreckAI != null && sub.WreckAI.IsAlive) { why = "核心還活著"; return false; }
            if (place == Place.Ruin && now - s.GuardAt < Hysteresis.SalvageClear) { why = "遺跡守衛還在"; return false; }
            if (now - s.HostileAt < Hysteresis.SalvageClear)
            {
                why = s.HostileName.Length > 0 ? $"{now - s.HostileAt:0} 秒前看到 {s.HostileName}" : $"剛有人進去，{Hysteresis.SalvageClear:0} 秒內沒看到敵人才算清空";
                return false;
            }
            var main = Submarine.MainSub;
            if (main == null) { why = "沒有主船"; return false; }
            if (now - movedAt < Hysteresis.SubStill && !DockedTo(main, sub)) { why = "船在移動"; return false; }
            if (s.BotSeconds >= Fixes.SalvageTime.Value) { why = "拾回時間用完"; return false; }
            return true;
        }

        /// <summary>Our main sub is docked to the site (rule 5's exception).</summary>
        private static bool DockedTo(Submarine main, Submarine site)
        {
            foreach (var other in main.DockedTo)
            {
                if (other == site) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Once a second (the actuator's monitors): who stands in which site, hostile and guardian sightings, our sub's motion,
        /// the players' hands, the salvagers' bot-seconds. No allocation once the sites are known (a new site lists its pods).
        /// </summary>
        internal static void Tick(double now)
        {
            if (!Fixes.IncidentSalvageWrecks.On) { return; }
            long started = Perf.Begin();
            float step = double.IsNaN(lastTick) ? 0f : (float)Math.Min(Math.Max(now - lastTick, 0.0), 2.0);
            lastTick = now;
            var main = Submarine.MainSub;
            if (main != null && main.Velocity.LengthSquared() >= MovingSpeed * MovingSpeed) { movedAt = now; }
            if (held.Count > HeldMax) { held.Clear(); }
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed) { continue; }
                if (c.IsRemotePlayer || c.IsPlayer)
                {
                    played.Add(c);
                    NoteHand(c, InvSlotType.RightHand, now);
                    NoteHand(c, InvSlotType.LeftHand, now);
                }
                var hull = c.CurrentHull;
                if (Sides.IsCrew(c))
                {
                    if (!c.IsDead && hull?.Submarine is Submarine sub && !sites.ContainsKey(sub.ID) && Sides.PlaceOf(sub) is Place.Wreck or Place.Ruin) { Track(sub, c, now); }
                    continue;
                }
                if (list.Count == 0 || c.IsDead) { continue; }
                bool hostile = Sides.HostileToCrew(c) && (!c.IsIncapacitated || WorldState.StaysHostile(c));
                bool guardian = c.Params != null && c.Params.HasTag(RuinGuardian);
                if (!hostile && !guardian) { continue; }
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    float gap = hull != null && hull.Submarine == s.Sub ? 0f : Sides.HullDistance(s.Sub, c.WorldPosition);
                    if (gap > Sides.NearHull) { continue; }
                    if (s.Place == Place.Ruin && (guardian || InPod(s, c))) { s.GuardAt = now; }
                    if (hostile) { Sighted(s, c, gap, now); }
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                int hands = WreckSalvage.HandsOn(s.Sub);
                if (hands > 0 && step > 0f) { s.BotSeconds += hands * step; }
            }
            Perf.End(perf, started);
        }

        /// <summary>Notes the item in a player's hand (the 60 s rule).</summary>
        private static void NoteHand(Character c, InvSlotType slot, double now)
        {
            if (c.Inventory?.GetItemInLimbSlot(slot) is Item item) { held[item] = now; }
        }

        /// <summary>A live non-crew character within <see cref="PodRange"/> of one of the ruin's guardian pods (its occupant, A-7.7).</summary>
        private static bool InPod(Site s, Character c)
        {
            for (int i = 0; i < s.Pods.Count; i++)
            {
                var pod = s.Pods[i];
                if (!pod.Removed && Vector2.DistanceSquared(pod.WorldPosition, c.WorldPosition) <= PodRange * PodRange) { return true; }
            }
            return false;
        }

        /// <summary>A hostile in or near a site: a new sighting (the site was clear) stops its salvage at once (rule 4).</summary>
        private static void Sighted(Site s, Character c, float gap, double now)
        {
            bool fresh = now - s.HostileAt >= Hysteresis.SalvageClear;
            if (now - s.HostileAt > StreakGap) { s.HostileSince = now; }
            s.HostileAt = now;
            if (!fresh && s.HostileName.Length > 0) { return; }
            s.HostileName = c.DisplayName ?? c.SpeciesName.Value;
            s.HostileMeters = gap / PxPerMetre;
            if (fresh) { Stopped(s, now); }
        }

        /// <summary>Rule 4's stop: every salvager of the site is called back (WreckSalvage's Abort reads the sighting), one line.</summary>
        private static void Stopped(Site s, double now)
        {
            int called = WreckSalvage.HandsOn(s.Sub);
            if (called == 0) { return; }
            s.Aborts++;
            string where = s.HostileMeters < 0.5f ? "在裡面" : $"{s.HostileMeters:0} 公尺";
            Log.Key(LogArea.Logistics, $"[CWP 拾回] {Kind(s.Place)} {NameOf(s.Sub)} 停止：看到 {s.HostileName}（{where}）→ 叫回 {called} 人");
            if (now - s.StopSaidAt < StopLineEvery || WreckSalvage.SalvagerOn(s.Sub) is not Character speaker) { return; }
            s.StopSaidAt = now;
            Speech.Say(speaker, Talk.Alert, Topic.Work,
                Lines.Get("salvage.stop", "[site]裡有[enemy]，大家先撤回來！", ("site", SpokenName(s.Sub)), ("enemy", s.HostileName)),
                $"cwpsalvagestop{s.Sub.ID}", (float)StopLineEvery, crew: true);
        }

        /// <summary>A crew character stood in a wreck or ruin for the first time this round: the site becomes known (I3, A-7.6).</summary>
        private static void Track(Submarine sub, Character who, double now)
        {
            var s = new Site { Sub = sub, Place = Sides.PlaceOf(sub), VisitedAt = now, HostileAt = now };
            if (s.Place == Place.Ruin)
            {
                // Ref R21: Submarine.GetItems(false) filters the item list by sub (contained items included), as WreckSalvage.Scan.
                foreach (var item in sub.GetItems(false))
                {
                    if (!item.Removed && item.HasTag(Tags.GuardianShelter)) { s.Pods.Add(item); }
                }
            }
            sites[sub.ID] = s;
            list.Add(s);
            Log.Detail(LogArea.Logistics, $"[CWP 拾回] {Kind(s.Place)} {NameOf(sub)}：{who.Name} 進去過（{Hysteresis.SalvageClear:0} 秒內沒看到敵人才算清空{(s.Pods.Count > 0 ? $"；守衛艙 {s.Pods.Count} 個" : "")}）");
        }

        /// <summary>The site's word: 沉船, 遺跡 (敵船 for the enemy-vessel salvage).</summary>
        internal static string Kind(Place place) => place == Place.Ruin ? "遺跡" : place == Place.Wreck ? "沉船" : "敵船";

        /// <summary>The sub's display name (the lines' [site]); else its file name; else 沉船 / 遺跡.</summary>
        internal static string NameOf(Submarine sub)
        {
            if (sub?.Info?.DisplayName?.Value is string shown && shown.Length > 0) { return shown; }
            if (sub?.Info?.Name is string name && name.Length > 0) { return name; }
            return Kind(Sides.PlaceOf(sub));
        }

        /// <summary>Round start: forgets the sites, the players' bodies and hands, our sub's motion.</summary>
        internal static void Reset()
        {
            sites.Clear();
            list.Clear();
            played.Clear();
            held.Clear();
            movedAt = double.NegativeInfinity;
            lastTick = double.NaN;
            ResetReport();
        }
    }
}
