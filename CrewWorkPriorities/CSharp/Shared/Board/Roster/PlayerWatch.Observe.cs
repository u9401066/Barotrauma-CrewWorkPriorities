using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reading the players once a second: what each is doing now (repairing, at the helm, a turret, the reactor, a
    /// fabricator, a patient, welding a breach, outside), the holds that outlast a short walk away, and the journal lines
    /// when a hold starts or ends ("[CWP 名冊] 玩家 Eric 在駕駛台", "玩家離開駕駛台 → 開放").
    /// </summary>
    internal static partial class PlayerWatch
    {
        /// <summary>A player's welding beam passing within this many pixels of a breach counts as welding it.</summary>
        private const float WeldSlack = 32f;
        /// <summary>Readers that find the holds older than this (seconds) read the players again first (the board not running).</summary>
        private const double StaleAfter = 1.0;
        /// <summary>The same journal line about a player at most this often (seconds).</summary>
        private const double NoteEvery = 30.0;
        /// <summary>Welding tools (vanilla's tag, as the dispatch knows them).</summary>
        private static readonly Identifier WeldingTag = "weldingequipment".ToIdentifier();

        /// <summary>What one player is held doing, since when and when it was last seen doing it.</summary>
        private sealed class Hold
        {
            /// <summary>The player.</summary>
            public Character Player;
            /// <summary>What.</summary>
            public PlayerDoing Doing;
            /// <summary>At what: the helm, turret, reactor, fabricator or device item, the patient, the breach.</summary>
            public Entity Target;
            /// <summary>The selected item it was seen at (a periscope for a turret), null: none.</summary>
            public Item Station;
            /// <summary>The room it is about (a weld's room).</summary>
            public Hull Hull;
            /// <summary>The breach being welded.</summary>
            public Gap Gap;
            /// <summary>Game seconds it started.</summary>
            public double Since;
            /// <summary>Game seconds it was last seen.</summary>
            public double Seen;
        }

        /// <summary>What a player is seen doing at one moment.</summary>
        private readonly struct Seen
        {
            /// <summary>What.</summary>
            public readonly PlayerDoing Doing;
            /// <summary>At what.</summary>
            public readonly Entity Target;
            /// <summary>The selected item it is at.</summary>
            public readonly Item Station;
            /// <summary>The room it is about.</summary>
            public readonly Hull Hull;
            /// <summary>The breach (welding).</summary>
            public readonly Gap Gap;

            /// <summary>Builds a sighting.</summary>
            public Seen(PlayerDoing doing, Entity target = null, Item station = null, Hull hull = null, Gap gap = null)
            {
                Doing = doing;
                Target = target;
                Station = station;
                Hull = hull;
                Gap = gap;
            }
        }

        /// <summary>The live holds per player.</summary>
        private static readonly Dictionary<Character, Hold> holds = new Dictionary<Character, Hold>();
        /// <summary>Players whose hold ended this pass (scratch).</summary>
        private static readonly List<Character> ended = new List<Character>();
        /// <summary>A controller item's turret (null cached too), built once per round per controller.</summary>
        private static readonly Dictionary<Item, Item> turrets = new Dictionary<Item, Item>();
        /// <summary>2.22.1 fabseen: a controller item's operated turret, lights left out (null cached too).</summary>
        private static readonly Dictionary<Item, Item> operated = new Dictionary<Item, Item>();
        /// <summary>Vanilla's searchlight tag.</summary>
        private static readonly Identifier SearchlightTag = "searchlight".ToIdentifier();
        /// <summary>A turret reloading this long (seconds) never fires: a light (the searchlight's 999999999).</summary>
        private const float LightReload = 100000f;
        /// <summary>Last time each journal line was written.</summary>
        private static readonly Dictionary<string, double> notes = new Dictionary<string, double>();
        /// <summary>Game seconds of the last read.</summary>
        private static double refreshedAt = double.NegativeInfinity;

        /// <summary>Re-reads every player (Roster.Refresh, from the board's 1 Hz tick; on demand when stale).</summary>
        public static void Refresh()
        {
            double now = Timing.TotalTime;
            refreshedAt = now;
            foreach (var c in Character.CharacterList)
            {
                if (!IsHuman(c) || !Sides.IsCrew(c)) { continue; }
                var seen = Observe(c);
                holds.TryGetValue(c, out var hold);
                if (seen.Doing != PlayerDoing.Nothing)
                {
                    if (hold != null && hold.Doing == seen.Doing && hold.Target == seen.Target)
                    {
                        hold.Seen = now;
                        hold.Station = seen.Station ?? hold.Station;
                        hold.Hull = seen.Hull;
                        hold.Gap = seen.Gap;
                        continue;
                    }
                    if (hold != null) { NoteLeave(hold, now); }
                    var start = new Hold { Player = c, Doing = seen.Doing, Target = seen.Target, Station = seen.Station, Hull = seen.Hull, Gap = seen.Gap, Since = now, Seen = now };
                    holds[c] = start;
                    NoteStart(start, now);
                }
                else if (hold != null && now - hold.Seen > Grace(hold.Doing))
                {
                    ended.Add(c);
                }
            }
            foreach (var pair in holds)
            {
                if (!IsHuman(pair.Key) || !Sides.IsCrew(pair.Key)) { ended.Add(pair.Key); }
            }
            foreach (var c in ended)
            {
                if (holds.TryGetValue(c, out var hold)) { NoteLeave(hold, now); }
                holds.Remove(c);
            }
            ended.Clear();
        }

        /// <summary>Reads the players again when nobody did for a second (the board not ticking).</summary>
        private static void EnsureFresh()
        {
            if (Timing.TotalTime - refreshedAt > StaleAfter) { Refresh(); }
        }

        /// <summary>How long a hold outlasts the player walking away.</summary>
        private static double Grace(PlayerDoing doing) => doing switch
        {
            PlayerDoing.Helm or PlayerDoing.Turret or PlayerDoing.Reactor or PlayerDoing.Fabricator => StationGrace,
            PlayerDoing.Patient => PatientGrace,
            PlayerDoing.Welding or PlayerDoing.Repairing => WorkGrace,
            _ => 0.0,
        };

        /// <summary>What the player is doing at this very moment, without the grace (the smoke check compares it with the old checks).</summary>
        internal static PlayerDoing DoingNow(Character player) => IsHuman(player) ? Observe(player).Doing : PlayerDoing.Nothing;

        /// <summary>What the player is doing at this moment (the first that applies, in this order).</summary>
        private static Seen Observe(Character c)
        {
            var selected = c.SelectedItem;
            var secondary = c.SelectedSecondaryItem;
            if ((FixedBy(selected, c) ?? FixedBy(secondary, c)) is Item fixing) { return new Seen(PlayerDoing.Repairing, fixing, fixing, fixing.CurrentHull); }
            // 2.22.1 fabseen: a fabricator or deconstructor (either selection) is seen as one before any turret, which then
            // counts only through a controller the player operates (the deconstructor's own Controller reached a searchlight
            // through its power wiring).
            bool fabSeen = Fixes.FabSeen.On;
            if (fabSeen && (Machine(selected) ?? Machine(secondary)) is Item machine) { return new Seen(PlayerDoing.Fabricator, machine, machine, machine.CurrentHull); }
            for (int i = 0; i < 2; i++)
            {
                var item = i == 0 ? selected : secondary;
                if (item == null) { continue; }
                if (SteersMainSub(item)) { return new Seen(PlayerDoing.Helm, item, item, item.CurrentHull); }
                if ((fabSeen ? OperatedTurret(item, c) : TurretOf(item)) is Item turret) { return new Seen(PlayerDoing.Turret, turret, item, turret.CurrentHull); }
                if (item.GetComponent<Reactor>() != null) { return new Seen(PlayerDoing.Reactor, item, item, item.CurrentHull); }
                if (item.GetComponent<Fabricator>() != null || item.GetComponent<Deconstructor>() != null) { return new Seen(PlayerDoing.Fabricator, item, item, item.CurrentHull); }
            }
            if (c.SelectedCharacter is Character patient && patient != c && !patient.Removed && !patient.IsDead)
            {
                return new Seen(PlayerDoing.Patient, patient, null, patient.CurrentHull);
            }
            if (WeldGap(c) is Gap gap)
            {
                var here = c.CurrentHull;
                Hull room = here != null && gap.linkedTo.Contains(here) ? here : null;
                if (room == null) { foreach (var e in gap.linkedTo) { if (e is Hull h) { room = h; break; } } }
                return new Seen(PlayerDoing.Welding, gap, null, room, gap);
            }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            if (hull == null || !HomeScope.IsHome(hull.Submarine)) { return new Seen(PlayerDoing.Outside); }
            return new Seen(PlayerDoing.Nothing);
        }

        /// <summary>The item, when the player is its current fixer (vanilla's repair in progress).</summary>
        private static Item FixedBy(Item item, Character c)
        {
            if (item == null) { return null; }
            foreach (var r in item.Repairables)
            {
                if (r.CurrentFixer == c) { return item; }
            }
            return null;
        }

        /// <summary>The item steers the main sub (a nav terminal whose controlled sub is ours), or is linked to one that does.</summary>
        private static bool SteersMainSub(Item item)
        {
            var main = Submarine.MainSub;
            if (main == null) { return false; }
            if (item.GetComponent<Steering>() is Steering s && (s.ControlledSub ?? item.Submarine) == main) { return true; }
            foreach (var e in item.linkedTo)
            {
                if (e is Item linked && linked.GetComponent<Steering>() is Steering other && (other.ControlledSub ?? linked.Submarine) == main) { return true; }
            }
            return false;
        }

        /// <summary>A fabricator or deconstructor (null: neither, or no item).</summary>
        private static Item Machine(Item item) =>
            item != null && (item.GetComponent<Fabricator>() != null || item.GetComponent<Deconstructor>() != null) ? item : null;

        /// <summary>
        /// 2.22.1 fabseen: the turret a player works through this item: the turret itself, or through a controller only when
        /// the player is its user (Controller.Select sets User only for a controller characters can select, Controller.cs:734;
        /// the deconstructor's has canbeselectedbycharacters="false", fabricators.xml:257); never a turret that is only a light
        /// (the searchlight: tag "searchlight", reload 999999999, searchlight.xml:5-19). Null: none.
        /// </summary>
        private static Item OperatedTurret(Item item, Character c)
        {
            if (item == null) { return null; }
            if (item.GetComponent<Turret>() != null) { return LightOnly(item) ? null : item; }
            if (item.GetComponent<Controller>() is not Controller controller || controller.User != c) { return null; }
            if (operated.TryGetValue(item, out var known)) { return known; }
            Item found = null;
            foreach (var e in item.linkedTo)
            {
                if (e is Item linked && linked.GetComponent<Turret>() != null && !LightOnly(linked)) { found = linked; break; }
            }
            if (found == null)
            {
                foreach (var t in item.GetConnectedComponents<Turret>(recursive: true))
                {
                    if (!LightOnly(t.Item)) { found = t.Item; break; }
                }
            }
            if (operated.Count > 512) { operated.Clear(); }
            operated[item] = found;
            return found;
        }

        /// <summary>A turret that only shines (no gun): vanilla's searchlights (tag "searchlight", a reload of 999999999).</summary>
        private static bool LightOnly(Item item) =>
            item.HasTag(SearchlightTag) || (item.GetComponent<Turret>() is Turret t && t.Reload >= LightReload);

        /// <summary>The turret this item works: itself, or the turret its controller (a periscope) is linked or wired to; null: none.</summary>
        private static Item TurretOf(Item item)
        {
            if (item == null) { return null; }
            if (item.GetComponent<Turret>() != null) { return item; }
            if (item.GetComponent<Controller>() == null) { return null; }
            if (turrets.TryGetValue(item, out var known)) { return known; }
            Item found = null;
            foreach (var e in item.linkedTo)
            {
                if (e is Item linked && linked.GetComponent<Turret>() != null) { found = linked; break; }
            }
            if (found == null)
            {
                var wired = item.GetConnectedComponents<Turret>(recursive: true);
                if (wired.Count > 0) { found = wired[0].Item; }
            }
            if (turrets.Count > 512) { turrets.Clear(); }
            turrets[item] = found;
            return found;
        }

        /// <summary>
        /// The breach the player is welding: a welding tool in hand, its trigger down or the tool firing, and its beam (from
        /// the barrel, along the aim, for the tool's range) passing within <see cref="WeldSlack"/> of a weldable hole at home
        /// (ShipFacts' leak rule: a gap in a wall, not a doorway) of the player's room (any when the player is outside); null:
        /// none. Only the aim's direction is used: a server knows a remote player's aim angle, not the cursor's distance (it
        /// puts the cursor 500 px out, Character.UpdateNetInput), so a point test would miss the weld and catch far holes.
        /// </summary>
        private static Gap WeldGap(Character c)
        {
            foreach (var item in c.HeldItems)
            {
                if (item == null || !item.HasTag(WeldingTag) || item.GetComponent<RepairTool>() is not RepairTool tool) { continue; }
                if (!tool.IsActive && !c.IsKeyDown(InputType.Shoot) && !c.IsKeyDown(InputType.Use)) { continue; }
                var source = c.AimRefPosition + (c.Submarine?.Position ?? Vector2.Zero);
                var direction = c.CursorWorldPosition - source;
                if (direction.LengthSquared() < 1f) { continue; }
                direction.Normalize();
                var start = item.WorldPosition + tool.TransformedBarrelPos;
                var end = start + direction * Math.Max(tool.Range, 1f);
                var here = c.CurrentHull;
                Gap best = null;
                float bestDistance = WeldSlack;
                foreach (var gap in here != null ? here.ConnectedGaps : Gap.GapList)
                {
                    if (gap == null || gap.ConnectedDoor != null || gap.ConnectedWall == null || gap.Open <= 0f) { continue; }
                    if (!ShipFacts.IsLeakAt(gap, HomeScope.PlaceOf(gap.Submarine))) { continue; }
                    float d = Distance(start, end, gap.WorldRect);
                    if (d < bestDistance) { best = gap; bestDistance = d; }
                }
                if (best != null) { return best; }
            }
            return null;
        }

        /// <summary>From a segment to a world rectangle: the nearest of points every 16 px along it (0: it enters the rectangle).</summary>
        private static float Distance(Vector2 a, Vector2 b, Rectangle r)
        {
            float length = Vector2.Distance(a, b);
            int steps = Math.Max(1, (int)Math.Ceiling(length / 16f));
            float best = float.MaxValue;
            for (int i = 0; i <= steps; i++)
            {
                float d = Distance(Vector2.Lerp(a, b, i / (float)steps), r);
                if (d < best) { best = d; }
                if (best <= 0f) { break; }
            }
            return best;
        }

        /// <summary>From a point to a world rectangle (y up: the rectangle spans Y − Height to Y), 0 inside.</summary>
        private static float Distance(Vector2 p, Rectangle r)
        {
            float dx = p.X < r.X ? r.X - p.X : p.X > r.X + r.Width ? p.X - (r.X + r.Width) : 0f;
            float dy = p.Y > r.Y ? p.Y - r.Y : p.Y < r.Y - r.Height ? (r.Y - r.Height) - p.Y : 0f;
            return (float)System.Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Journals a hold that starts ("玩家 Eric 在駕駛台"), while the board runs, at most every 30 s per line.</summary>
        private static void NoteStart(Hold hold, double now)
        {
            if (hold.Doing == PlayerDoing.Outside) { return; }
            Note($"玩家 {hold.Player.Name} 在{Where(hold)}", now);
        }

        /// <summary>Journals a hold that ends ("玩家離開駕駛台 → 開放"), while the board runs.</summary>
        private static void NoteLeave(Hold hold, double now)
        {
            if (hold.Doing is PlayerDoing.Outside or PlayerDoing.Nothing) { return; }
            Note($"玩家離開{Where(hold)} → 開放（{hold.Player?.Name}）", now);
        }

        /// <summary>One "[CWP 名冊]" line, only while the board is active, rate-limited per text.</summary>
        private static void Note(string text, double now)
        {
            if (!WorkBoard.Active) { return; }
            if (notes.TryGetValue(text, out double last) && now - last < NoteEvery) { return; }
            if (notes.Count > 256) { notes.Clear(); }
            notes[text] = now;
            Journal.Note(Journal.Roster, text);
        }

        /// <summary>Where a hold is, in words ("駕駛台", "砲塔 Coilgun", "壓載艙B 焊破洞").</summary>
        private static string Where(Hold hold) => hold.Doing switch
        {
            PlayerDoing.Helm => "駕駛台",
            PlayerDoing.Turret => $"砲塔 {(hold.Target as Item)?.Name}",
            PlayerDoing.Reactor => "反應爐",
            PlayerDoing.Fabricator => $"{(hold.Target as Item)?.Name}",
            PlayerDoing.Patient => $"照顧 {(hold.Target as Character)?.Name}",
            PlayerDoing.Welding => $"{RoomName(hold.Hull)} 焊破洞",
            PlayerDoing.Repairing => $"修理 {(hold.Target as Item)?.Name}",
            _ => "艙外",
        };

        /// <summary>A room's name as the game shows it.</summary>
        internal static string RoomName(Hull hull) => hull == null ? "艙外" : hull.DisplayName?.Value ?? hull.ToString();
    }
}
