using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Who sees, hears or senses what.</summary>
    internal static partial class Awareness
    {
        private static void Perceive(Character c, double now)
        {
            seen.Clear();
            var visible = c.IsBot && c.AIController != null ? c.AIController.VisibleHulls : c.GetVisibleHulls();
            if (visible != null)
            {
                foreach (var h in visible) { if (h != null) { seen.Add(h); } }
            }
            if (c.CurrentHull != null) { seen.Add(c.CurrentHull); }
            foreach (var h in seen) { Observe(h, now); }
            var monitor = Monitor(c);
            if (monitor != null && monitor.EnableHullStatus)
            {
                foreach (var h in Hull.HullList)
                {
                    if (SameSub(monitor.Item.Submarine, h.Submarine)) { Observe(h, now); }
                }
            }
            foreach (var e in events.Values)
            {
                // One direct witness per scan is enough to keep an existing location current.
                if (e.Knowers.Contains(c) && (e.Kind != Kind.Intruder || e.LocatedAt == now)) { continue; }
                string how = Perceives(c, e, monitor);
                if (how == null) { continue; }
                if (e.Kind == Kind.Intruder) { e.LocatedAt = now; }
                if (e.Knowers.Add(c)) { finders.Add((c, e, how)); }
            }
        }

        private static string Perceives(Character c, Event e, MiniMap monitor)
        {
            switch (e.Kind)
            {
                case Kind.Overheat:
                    // Only the reactor panel shows it (the siren is an alarm).
                    if (c.SelectedItem == e.Target || c.SelectedSecondaryItem == e.Target) { return "看到"; }
                    return SkillSenses(c, e) ? "技能" : null;
                case Kind.Patient when e.Target == c:
                    return "自己";
                case Kind.Intruder when ((Character)e.Target).InDetectable:
                    return Hears(c, e) ? "聽到" : null;
                case Kind.Patient when e.Hull == null:
                    return Spots(c, (Character)e.Target) ? "看到" : null;
            }
            if (Sees(e)) { return "看到"; }
            if (Hears(c, e)) { return "聽到"; }
            // VisibleHulls can lag behind movement and does not cover every window. A real ray must reach the casualty.
            if (e.Kind == Kind.Patient && e.Target is Character patient && patient.IsIncapacitated && SameSub(c.Submarine, e.Sub) &&
                Vector2.DistanceSquared(c.WorldPosition, e.Position) <= 300f * 300f && SeesThroughWindows(c, patient)) { return "看到"; }
            if (monitor != null && SameSub(monitor.Item.Submarine, e.Sub))
            {
                if (e.Kind == Kind.Breach && monitor.ShowHullIntegrity && !((Gap)e.Target).IsRoomToRoom) { return "監控"; }
                if (e.Kind == Kind.Device && monitor.EnableElectricalView) { return "監控"; }
            }
            if (e.Kind == Kind.Device && SkillSenses(c, e)) { return "技能"; }
            return null;
        }

        private static bool Sees(Event e)
        {
            if (e.Target is Gap gap)
            {
                foreach (var entity in gap.linkedTo)
                {
                    if (entity is Hull h && seen.Contains(h)) { return true; }
                }
                return false;
            }
            return e.Hull != null && seen.Contains(e.Hull);
        }

        /// <summary>Within earshot along the way the sound takes through the rooms (`Senses`).</summary>
        private static bool Hears(Character c, Event e) => e.Noise > 0f && Senses.Hears(c, e.Position, e.Hull, e.Sub, e.Noise);

        /// <summary>A crewmate out in the water, close by and in sight (through windows too).</summary>
        private static bool Spots(Character c, Character target) =>
            Vector2.DistanceSquared(c.WorldPosition, target.WorldPosition) <= OutsideSight * OutsideSight && SeesThroughWindows(c, target);

        /// <summary>Skilled enough to repair it: notices it acting up nearby, through walls.</summary>
        private static bool SkillSenses(Character c, Event e)
        {
            if (Settings.SenseSkill <= 0f || e.Target is not Item item || !SameSub(c.Submarine, e.Sub)) { return false; }
            if (Vector2.DistanceSquared(c.WorldPosition, e.Position) > Settings.SenseRange * Settings.SenseRange) { return false; }
            foreach (var repairable in item.Repairables)
            {
                foreach (var skill in repairable.RequiredSkills)
                {
                    if (c.GetSkillLevel(skill.Identifier) >= Settings.SenseSkill) { return true; }
                }
            }
            return false;
        }

        /// <summary>A powered status monitor the character is using (directly or linked to the terminal it uses).</summary>
        private static MiniMap Monitor(Character c) => FindMonitor(c.SelectedItem) ?? FindMonitor(c.SelectedSecondaryItem);

        private static MiniMap FindMonitor(Item item)
        {
            if (item == null) { return null; }
            var map = item.GetComponent<MiniMap>();
            if (map == null)
            {
                foreach (var linked in item.linkedTo)
                {
                    if (linked is Item other && (map = other.GetComponent<MiniMap>()) != null) { break; }
                }
            }
            return map != null && map.HasPower ? map : null;
        }

        /// <summary>A water detector updates only water. Older air readings keep their original expiry.</summary>
        internal readonly struct RoomReading
        {
            internal readonly float Water, Oxygen;
            internal readonly double Time, AirAt;

            internal RoomReading(float water, float oxygen, double now) =>
                (Water, Oxygen, Time, AirAt) = (water, oxygen, now, now);

            internal RoomReading(float water, double now, RoomReading? previous) =>
                (Water, Oxygen, Time, AirAt) = (water, previous?.Oxygen ?? 100f, now, previous?.AirAt ?? double.NegativeInfinity);

            internal bool AirKnown(double now, double kept) => now - AirAt < kept;
        }

        private static void Observe(Hull hull, double now) =>
            observed[hull] = new RoomReading(hull.WaterPercentage, hull.OxygenPercentage, now);

        private static bool SameSub(Submarine a, Submarine b) => a != null && b != null && (a == b || a.IsConnectedTo(b));
    }
}
