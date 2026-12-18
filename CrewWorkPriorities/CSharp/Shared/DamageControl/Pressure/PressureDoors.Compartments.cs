// 2.22.3 K3 (SPEC-2.22.3 §3.9): the flooding compartments, worked out afresh every second (no caching across seconds). Seeds
// are home rooms the crew knows turn lethal within doorhorizon (SuitRun's forecast) or already have pressure; grown across
// open openings into rooms at least 70 % water. A boundary door joins one to a drier room (under 70 %) and is open, home's,
// working and not one bots must keep open; airlocks (wet rooms) are never part of it (they are meant to flood, as DoorControl).
// Ref R26: Hull.cs (LethalPressure :277), Gap.cs (room-to-room equalisation only when both are full) @ v1.15.40.0.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The flooding compartments and their boundary doors (2.22.3 §3.9).</summary>
    internal static partial class PressureDoors
    {
        /// <summary>A room counts as flooded (grown into, never a dry side) from this much water, in % as the crew knows it.</summary>
        private const float WetPercent = 70f;
        /// <summary>Recheck r5b-1: the missing forecast was said this round.</summary>
        private static bool noForecastSaid;

        /// <summary>
        /// 2.22.3 recheck (r5b-1): evacuate and the doorhorizon seeds read the suit run's pressure forecast (SuitRun's Sample,
        /// SPEC §3.8/§3.9); with &lt;SuitRun enabled="false"&gt; there is none: no bot leaves early, and compartments are seeded
        /// only from rooms known to be full and under pressure. Said once a round, at the first flooding second.
        /// </summary>
        private static void NoForecast()
        {
            if (noForecastSaid || SuitRun.On || !(Fixes.Evacuate.On || Fixes.PressureDoors.On)) { return; }
            noForecastSaid = true;
            string what = (Fixes.Evacuate.On ? "不會提早撤離" : "") + (Fixes.Evacuate.On && Fixes.PressureDoors.On ? "，" : "") +
                (Fixes.PressureDoors.On ? "關門保乾只關已經淹滿受壓的那一區（不看 doorhorizon 預測）" : "");
            Log.Key(LogArea.Damage, $"[CWP 撤離] 潛水衣路線（<SuitRun enabled>）關著，沒有水壓預測 → {what}", Microsoft.Xna.Framework.Color.Orange);
        }

        /// <summary>One flooding compartment this second.</summary>
        private sealed class Compartment
        {
            /// <summary>Its id: the least room id in it (the D3 shout's event key).</summary>
            public int Id;
            /// <summary>Its rooms.</summary>
            public readonly HashSet<Hull> Rooms = new HashSet<Hull>();
            /// <summary>Its open boundary doors to drier rooms.</summary>
            public readonly List<Boundary> Doors = new List<Boundary>();
            /// <summary>The unprotected people in it or on their way out of it this second.</summary>
            public readonly List<Character> Occupants = new List<Character>();
        }

        /// <summary>One open door between a compartment and a drier room.</summary>
        private sealed class Boundary
        {
            /// <summary>The door.</summary>
            public Door Door;
            /// <summary>Its room in the compartment.</summary>
            public Hull Wet;
            /// <summary>Its room outside (the dry side).</summary>
            public Hull Dry;
            /// <summary>The compartment.</summary>
            public Compartment Of;
        }

        /// <summary>The compartments this second.</summary>
        private static readonly List<Compartment> compartments = new List<Compartment>();
        /// <summary>Each compartment room's compartment.</summary>
        private static readonly Dictionary<Hull, Compartment> roomOf = new Dictionary<Hull, Compartment>();
        /// <summary>Each boundary door's entry.</summary>
        private static readonly Dictionary<Door, Boundary> boundaries = new Dictionary<Door, Boundary>();
        /// <summary>The boundary doors by the ids of the two rooms they join (both orders: a cached route's consecutive rooms).</summary>
        private static readonly Dictionary<(int, int), Boundary> byPair = new Dictionary<(int, int), Boundary>();
        /// <summary>The dry part reached from a dry room this second (worked out when asked).</summary>
        private static readonly Dictionary<Hull, HashSet<Hull>> dryParts = new Dictionary<Hull, HashSet<Hull>>();

        /// <summary>A room that may be part of a compartment: at home, not an airlock or other wet room.</summary>
        private static bool Member(Hull h) => h != null && !h.Removed && h.Submarine != null && HomeScope.IsHome(h.Submarine) && !h.IsWetRoom;

        /// <summary>A compartment's seed: turns lethal within doorhorizon by the crew's forecast, or has pressure the crew knows of.</summary>
        private static bool Seed(Hull h, float horizon) => Member(h) && (SuitRun.KnownLethal(h) < horizon || SuitRun.CrewPressure(h) > 0f);

        /// <summary>The compartments from their seeds, grown across open openings into flooded rooms, then their boundary doors.</summary>
        private static void Build()
        {
            ClearSecond();
            float horizon = Fixes.DoorHorizon.Value;
            var queue = new Queue<Hull>();
            foreach (var seed in Hull.HullList)
            {
                if (roomOf.ContainsKey(seed) || !Seed(seed, horizon)) { continue; }
                var comp = new Compartment { Id = seed.ID };
                Add(comp, seed, queue);
                while (queue.Count > 0)
                {
                    var h = queue.Dequeue();
                    foreach (var gap in h.ConnectedGaps)
                    {
                        if (gap == null || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                        foreach (var entity in gap.linkedTo)
                        {
                            if (entity is not Hull other || other == h || roomOf.ContainsKey(other) || !Member(other)) { continue; }
                            if (Seed(other, horizon) || Awareness.Water(other) >= WetPercent) { Add(comp, other, queue); }
                        }
                    }
                }
                compartments.Add(comp);
            }
            foreach (var comp in compartments) { Bound(comp); }
        }

        /// <summary>A room joins the compartment (its id the least room id).</summary>
        private static void Add(Compartment comp, Hull h, Queue<Hull> queue)
        {
            roomOf[h] = comp;
            comp.Rooms.Add(h);
            comp.Id = Math.Min(comp.Id, h.ID);
            queue.Enqueue(h);
        }

        /// <summary>The compartment's open boundary doors: to a drier room of home outside every compartment, a door damage control may shut.</summary>
        private static void Bound(Compartment comp)
        {
            foreach (var room in comp.Rooms)
            {
                foreach (var gap in room.ConnectedGaps)
                {
                    if (gap?.ConnectedDoor is not Door door || !gap.IsRoomToRoom || boundaries.ContainsKey(door)) { continue; }
                    var other = Other(gap, room);
                    if (other == null || roomOf.ContainsKey(other) || !Member(other) || Awareness.Water(other) >= WetPercent) { continue; }
                    if (!door.IsOpen || !ShipFacts.HomeDoor(door) || door.IsBroken || door.IsJammed || door.IsStuck || door.BotsShouldKeepOpen) { continue; }
                    var b = new Boundary { Door = door, Wet = room, Dry = other, Of = comp };
                    comp.Doors.Add(b);
                    boundaries[door] = b;
                    byPair[(room.ID, other.ID)] = b;
                    byPair[(other.ID, room.ID)] = b;
                }
            }
        }

        /// <summary>The room on the other side of an opening (null: none, outside).</summary>
        private static Hull Other(Gap gap, Hull room)
        {
            foreach (var entity in gap.linkedTo)
            {
                if (entity is Hull h && h != room) { return h; }
            }
            return null;
        }

        /// <summary>
        /// The dry part behind a door: the rooms reached from its dry room through open openings (doors open, openings without
        /// one) without entering a compartment, at home. Worked out once a second per dry room.
        /// </summary>
        private static HashSet<Hull> DryPart(Hull dry)
        {
            if (dryParts.TryGetValue(dry, out var part)) { return part; }
            part = new HashSet<Hull> { dry };
            var queue = new Queue<Hull>();
            queue.Enqueue(dry);
            while (queue.Count > 0)
            {
                var h = queue.Dequeue();
                foreach (var gap in h.ConnectedGaps)
                {
                    if (gap == null || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                    var other = Other(gap, h);
                    if (other == null || part.Contains(other) || roomOf.ContainsKey(other) || other.Submarine == null || !HomeScope.IsHome(other.Submarine)) { continue; }
                    part.Add(other);
                    queue.Enqueue(other);
                }
            }
            dryParts[dry] = part;
            return part;
        }

        /// <summary>The people (crew and friendly NPC humans, players included, alive) in these rooms: whom the water would reach next.</summary>
        private static int People(HashSet<Hull> rooms)
        {
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || c.CurrentHull == null || !rooms.Contains(c.CurrentHull)) { continue; }
                if (Sides.IsCrew(c) || Patients.FriendlyNpcHuman(c)) { n++; }
            }
            return n;
        }

        /// <summary>
        /// Ship lives the door keeps dry (§3.9): FloodSpreadShare × the people behind it + DeviceLives (APPROX A15: the expected
        /// lives per person if the door stays open).
        /// </summary>
        private static float Lives(int people) => Weights.Default.FloodSpreadShare * people + Weights.Default.DeviceLives;

        /// <summary>The flood clock of the dry side: its pool's fill time, else doorhorizon when unknown.</summary>
        private static float DryClock(Hull dry)
        {
            float pool = DamageControl.PoolSeconds(dry);
            return float.IsInfinity(pool) || float.IsNaN(pool) ? Fixes.DoorHorizon.Value : pool;
        }
    }
}
