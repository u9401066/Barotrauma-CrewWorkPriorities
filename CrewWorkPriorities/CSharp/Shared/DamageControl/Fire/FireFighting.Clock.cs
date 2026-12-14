using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1, the fire's clock (&lt;DamageFixes fireclock&gt;): each burning room's proxy clock, how soon its flames reach an
    /// open doorway, an item that explodes in a fire, a critical device that burns or someone in the room
    /// (<see cref="FireClock"/>), worked out once a second for the rooms the team works on. The fire team's offer, its doors'
    /// and its open offer carry it instead of the fake 60 s; it stays finite, so the fire is still an emergency. Off: 60 s.
    /// </summary>
    internal static partial class FireFighting
    {
        /// <summary>The same room's clock line at most this often (seconds).</summary>
        private const double ClockNoteEvery = 30.0;
        /// <summary>The items that matter in burning rooms are looked up again this often (seconds; they rarely move).</summary>
        private const double HazardRescan = 5.0;

        /// <summary>This second's proxy clock per burning room, and what it reaches.</summary>
        private static readonly Dictionary<Hull, (float Seconds, string What)> clocks = new Dictionary<Hull, (float, string)>();
        /// <summary>When each room's clock line was last written.</summary>
        private static readonly Dictionary<Hull, double> clockNoted = new Dictionary<Hull, double>();
        /// <summary>Per prefab: (burns: has OnFire effects, explodes: and an explosion).</summary>
        private static readonly Dictionary<ItemPrefab, (bool Burns, bool Explodes)> fireFacts = new Dictionary<ItemPrefab, (bool, bool)>();
        /// <summary>Items in burning rooms that explode or are critical devices that burn, per room (rebuilt every few seconds).</summary>
        private static readonly Dictionary<Hull, List<(Item Item, FireReach Reach)>> hazards = new Dictionary<Hull, List<(Item, FireReach)>>();
        /// <summary>When <see cref="hazards"/> was last rebuilt.</summary>
        private static double hazardsAt = double.NegativeInfinity;

        /// <summary>The burning rooms the crew knows of at home, as of the last refresh (read-only).</summary>
        internal static IReadOnlyList<Hull> BurningRooms => burning;

        /// <summary>
        /// The clock a fire's offers carry (the team's, its doors', its open offer): the proxy clock with fireclock on,
        /// else the 2.21.0 fake 60 s.
        /// </summary>
        internal static float ClockFor(Hull hull)
        {
            if (!Fixes.FireClock.On || hull == null) { return ClaimClock; }
            if (clocks.TryGetValue(hull, out var known)) { return known.Seconds; }
            return ProxyClock(hull, out _);
        }

        /// <summary>Forgets the clocks and the item tables (round start).</summary>
        private static void ResetClocks()
        {
            clocks.Clear();
            clockNoted.Clear();
            hazards.Clear();
            hazardsAt = double.NegativeInfinity;
            if (fireFacts.Count > 512) { fireFacts.Clear(); }
        }

        /// <summary>Once a second, after the team: each burning room's proxy clock, with its line at most every 30 s per room.</summary>
        private static void UpdateClocks()
        {
            clocks.Clear();
            if (!Fixes.FireClock.On || !Config.IsAuthority || burning.Count == 0) { return; }
            double now = Timing.TotalTime;
            if (now - hazardsAt >= HazardRescan) { ScanHazards(now); }
            foreach (var hull in burning)
            {
                float seconds = ProxyClock(hull, out string what);
                clocks[hull] = (seconds, what);
                if (clockNoted.TryGetValue(hull, out double at) && now - at < ClockNoteEvery) { continue; }
                clockNoted[hull] = now;
                float width = hull.FireSources.Sum(f => f.Size.X);
                DebugConsole.NewMessage($"[CWP 火災] {Awareness.RoomName(hull)} 火寬 {width:0} px，代理時鐘 {seconds:0} 秒（{what}）", Color.Orange);
            }
            if (clockNoted.Count > 64) { foreach (var gone in clockNoted.Keys.Where(h => !burning.Contains(h)).ToList()) { clockNoted.Remove(gone); } }
        }

        /// <summary>
        /// The room's proxy clock: per flame, the seconds its edges need to reach each open doorway it overlaps in height,
        /// each item that explodes or critical device that burns (vanilla's item range √width × 10 beyond the edge), each
        /// person of ours (our crew or a friendly NPC, never a boarder) the fire threatens (the flames' damage range; not the
        /// fire team's members on their feet, nor anyone fighting it: <see cref="Fighting"/>); the earliest, within [10 s, fireclockmax].
        /// </summary>
        private static float ProxyClock(Hull hull, out string what)
        {
            float growth = FireSafety.Growth(hull.OxygenPercentage);
            float best = float.PositiveInfinity;
            FireReach reach = FireReach.Nothing;
            string name = "";
            void Consider(float distance, FireReach kind, string label)
            {
                float t = FireClock.Seconds(distance, growth);
                if (t >= best) { return; }
                best = t;
                reach = kind;
                name = label;
            }
            hazards.TryGetValue(hull, out var items);
            foreach (var fs in hull.FireSources)
            {
                float left = fs.WorldPosition.X, right = left + fs.Size.X;
                float top = fs.WorldPosition.Y + fs.FlameHeight, bottom = fs.WorldPosition.Y - fs.Size.Y;
                foreach (var gap in hull.ConnectedGaps)
                {
                    if (gap == null || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                    var r = gap.WorldRect;
                    if (top < r.Y - r.Height || bottom > r.Y) { continue; }
                    var other = gap.linkedTo.OfType<Hull>().FirstOrDefault(h => h != hull);
                    Consider(FireClock.Apart(left, right, r.X, r.Right), FireReach.Doorway, Awareness.RoomName(other));
                }
                float itemRange = (float)Math.Sqrt(Math.Max(0f, fs.Size.X)) * 10f;
                if (items != null)
                {
                    foreach (var (item, kind) in items)
                    {
                        if (item.Removed || item.CurrentHull != hull) { continue; }
                        float x = item.WorldPosition.X;
                        Consider(FireClock.Apart(left, right, x, x) - itemRange, kind, item.Name);
                    }
                }
                foreach (var c in Character.CharacterList)
                {
                    // The team stands by the flames on purpose: not what the fire threatens (the downed of the team still are);
                    // nor is anyone fighting it, on the team or not: a player or a bot with an extinguisher in hand, or a bot
                    // vanilla has on this room's fire (a fire being fought isn't a reason to pull more hands).
                    if (c.Removed || c.IsDead || !c.IsHuman || c.CurrentHull != hull || (assigned.Contains(c) && !c.IsIncapacitated) || Fighting(c, hull)) { continue; }
                    // 2.21.3 review: only someone worth protecting (our crew, a friendly NPC); a boarder in the flames is no reason to hurry.
                    if (!c.OnOurTeam() && c.TeamID != CharacterTeamType.FriendlyNPC) { continue; }
                    float x = c.WorldPosition.X;
                    Consider(FireClock.Apart(left, right, x, x) - fs.DamageRange, FireReach.Person, c.Name);
                }
            }
            float clock = FireClock.Clamp(best, Fixes.FireClockMax.Value);
            what = reach == FireReach.Nothing || best > clock ? $"{FireClock.Verb(FireReach.Nothing)}，取上限" : $"{FireClock.Verb(reach)} {name}";
            return clock;
        }

        /// <summary>
        /// The person is fighting this room's fire, not threatened by it: on its feet with an extinguisher in hand (a player
        /// or any bot), or a bot whose current work vanilla aims at this room's fire.
        /// </summary>
        private static bool Fighting(Character c, Hull hull)
        {
            if (c.IsIncapacitated) { return false; }
            if (OpenWork.Extinguishing(c)) { return true; }
            var current = (c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective;
            return current != null && Executor.AimOf(current) == hull;
        }

        /// <summary>The items in the burning rooms that matter to the clock: ones that explode in a fire, critical devices that burn (not in a fireproof container, not carried).</summary>
        private static void ScanHazards(double now)
        {
            hazardsAt = now;
            hazards.Clear();
            var rooms = new HashSet<Hull>(burning);
            foreach (var item in Item.ItemList)
            {
                var hull = item.CurrentHull;
                if (hull == null || !rooms.Contains(hull) || item.Removed || item.Condition <= 0f || item.FireProof) { continue; }
                var (burns, explodes) = FireFacts(item.Prefab);
                if (!burns) { continue; }
                FireReach kind = explodes ? FireReach.Explosive : DamageControl.IsCritical(item) ? FireReach.Device : FireReach.Nothing;
                if (kind == FireReach.Nothing || item.GetRootInventoryOwner() is Character || InFireproof(item)) { continue; }
                if (!hazards.TryGetValue(hull, out var list)) { hazards[hull] = list = new List<(Item, FireReach)>(); }
                list.Add((item, kind));
            }
        }

        /// <summary>Some container around the item is fireproof (vanilla's DamageItems skips it).</summary>
        private static bool InFireproof(Item item)
        {
            for (var c = item.Container; c != null; c = c.Container)
            {
                if (c.FireProof) { return true; }
            }
            return false;
        }

        /// <summary>
        /// From the item's data, once per prefab: it has a StatusEffect of type OnFire (vanilla applies it while the flames
        /// reach it), and an Explosion anywhere in its definition (oxygen and fuel tanks, explosives: OnFire wears them down,
        /// then OnBroken explodes). Checked against the loaded content by the self-test.
        /// </summary>
        internal static (bool Burns, bool Explodes) FireFacts(ItemPrefab prefab)
        {
            if (prefab == null) { return (false, false); }
            if (fireFacts.TryGetValue(prefab, out var known)) { return known; }
            var root = prefab.ConfigElement?.Element;
            bool burns = false, explodes = false;
            if (root != null)
            {
                foreach (var e in root.Descendants())
                {
                    string tag = e.Name.LocalName;
                    if (tag.Equals("Explosion", StringComparison.OrdinalIgnoreCase)) { explodes = true; }
                    else if (tag.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase) &&
                        e.Attributes().Any(a => a.Name.LocalName.Equals("type", StringComparison.OrdinalIgnoreCase) && a.Value.Equals("OnFire", StringComparison.OrdinalIgnoreCase))) { burns = true; }
                }
            }
            var facts = (burns, burns && explodes);
            fireFacts[prefab] = facts;
            return facts;
        }
    }
}
