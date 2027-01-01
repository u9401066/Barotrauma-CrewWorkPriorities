using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What is going on at home, whether anyone knows it or not: fires and damaged devices on the sub and, while it is home
    /// (<see cref="HomeScope.IsHome"/>), in our station; intruders by <see cref="HomeScope.HostileHere(Character)"/>, in the
    /// station also while it only counts for life support (they are its own then); patients on the sub and in our station
    /// while it is home (<see cref="HomeScope.StationPatients"/>), crew in the field, and the passengers and dwellers the crew looks after
    /// (<see cref="CaredPatient"/>); breaches on the sub and in our station while it is home (damage control's
    /// counts only ever take the sub's, <see cref="ShipFacts.IsBreach"/>); overheating is the sub's.
    /// </summary>
    internal static partial class Awareness
    {
        /// <summary>Below this vitality someone is a patient. Set in App/Wiring.cs.</summary>
        internal static Func<Character, float> CareThreshold = c => AIObjectiveRescueAll.GetVitalityThreshold(null, null, c);

        /// <summary>Needs treatment whatever the vitality says (Neurotrauma's wounds take none). Set in App/Wiring.cs.</summary>
        internal static Func<Character, bool> NeedsCare = c => false;

        /// <summary>
        /// Someone not of the crew whom the crew looks after as a patient (Medical's Patients: an escort passenger, a dweller
        /// of our station under dwellers="report" or more): down or hurt, a patient event like a crew member's, so anyone
        /// who sees, hears or is told of them knows (2.20.7: a passenger was known only to a medic who saw them). A dweller
        /// while the station counts for life support, a passenger where a crew member would be. Set in App/Wiring.cs.
        /// </summary>
        internal static Func<Character, bool> CaredPatient = c => false;

        /// <summary>Below this vitality (vanilla's 0 to 100) a conscious patient calls out, heard within shouting distance.</summary>
        private const float CryBelow = 50f;

        private static void ScanEvents(Submarine mainSub)
        {
            foreach (var e in events.Values) { e.Alive = false; }
            float hear = Settings.HearRange;
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count > 0 && HomeScope.IsHome(hull.Submarine)) { Touch(Kind.Fire, hull, hull, hull.WorldPosition, hear); }
            }
            foreach (var gap in Gap.GapList)
            {
                // The sub's leaks, and our station's while it is home (2.20.6: its own damage assessment reads them, never the sub's counts).
                if (!ShipFacts.IsLeak(gap) && !(ShipFacts.IsLeakAt(gap, HomePlace.Station) && HomeScope.IsHome(gap.Submarine))) { continue; }
                var hull = gap.FlowTargetHull ?? gap.linkedTo.OfType<Hull>().FirstOrDefault();
                // Water rushing in through the hull is loud; a hole in an inner wall isn't.
                Touch(Kind.Breach, gap, hull, gap.WorldPosition, gap.IsRoomToRoom ? 0f : hear);
            }
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine) || !item.Repairables.Any(r => r.IsBelowRepairThreshold)) { continue; }
                // A device that just broke down sparks and goes silent; a worn one is only noticed by looking.
                Touch(Kind.Device, item, item.CurrentHull, item.WorldPosition, item.Condition <= 0f ? hear * 0.5f : 0f);
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead) { Mine.upright.Remove(c); continue; }
                bool ours = c.IsHuman && c.OnOurTeam();
                bool cared = c.IsHuman && !ours && CaredPatient(c);
                bool dweller = cared && HomeScope.IsDweller(c);
                if (ours || cared)
                {
                    // A fall can be heard once. Neither an unconscious call nor a permanent beacon.
                    bool down = c.IsIncapacitated;
                    bool fell = down && Mine.upright.Remove(c);
                    if (!down) { Mine.upright.Add(c); }
                    // Out in the water counts too: a headset reaches the crew (not for those who aren't crew: no headset of ours).
                    bool outside = ours && c.Submarine == null && c.CurrentHull == null;
                    if (!outside && c.CurrentHull == null) { continue; }
                    bool field = !outside && !(dweller ? HomeScope.IsLifeHome(c.Submarine) : PatientPlace(c));
                    if (field)
                    {
                        var sub = c.CurrentHull.Submarine;
                        if (!FieldPatient(ours, sub != null && !sub.Removed && sub == c.Submarine, HomeScope.PlaceOf(sub))) { continue; }
                    }
                    float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
                    // A passenger or dweller a player called first aid for is one too, however light it looks (2.20.7).
                    if (c.IsIncapacitated || vitality < CareThreshold(c) || NeedsCare(c) || (cared && Asked(c)))
                    {
                        // Badly hurt and still able to: calls out (a player too, whom the bots can't hear otherwise).
                        float cry = PatientCry(c.IsIncapacitated, vitality, CanReport(c)) ? Settings.ShoutRange : 0f;
                        if (FallHeard(fell, c.IsUnconscious, !outside && !field, c.AnimController?.InWater == true))
                        {
                            cry = hear;
                        }
                        Touch(Kind.Patient, c, c.CurrentHull, c.WorldPosition, cry, field);
                    }
                }
                else if (HomeScope.HostileHere(c) && (WorldState.IsAboard(c, mainSub) || (HomeScope.InStation(c) && HomeScope.StationLife)))
                {
                    float noise = Math.Min(c.AiTarget?.SoundRange ?? 0f, hear * 3f);
                    Touch(Kind.Intruder, c, IntruderRoom(c), c.WorldPosition, noise);
                }
            }
            foreach (var reactor in ShipFacts.Reactors)
            {
                if (!reactor.Item.Removed && ShipFacts.IsOverheating(reactor))
                {
                    Touch(Kind.Overheat, reactor.Item, reactor.Item.CurrentHull, reactor.Item.WorldPosition, 0f);
                }
            }
            stale.Clear();
            foreach (var pair in events)
            {
                if (!pair.Value.Alive) { stale.Add(pair.Key); }
                else { pair.Value.Knowers.RemoveWhere(k => k.Removed || k.IsDead); }
            }
            foreach (var key in stale) { events.Remove(key); }
        }

        /// <summary>
        /// Where a crew member hurt or down is a patient event: the sub, and our station while it is home
        /// (<see cref="HomeScope.StationPatients"/>); someone down or out of breath there also on the life tier (left in the
        /// station after the sub undocked, or with &lt;Home enabled="false"&gt;), so the air help still comes.
        /// </summary>
        private static bool PatientPlace(Character c)
        {
            var sub = c.Submarine;
            return HomeScope.PatientHere(WorldState.IsCrewSub(sub), HomeScope.StationPatients && sub != null && sub == HomeScope.Station,
                HomeScope.IsHome(sub), HomeScope.IsLifeHome(sub), c.IsIncapacitated || c.Oxygen < 0f);
        }

        /// <summary>Make an away-room injury observable. Perceive and Share still decide who learns of it.</summary>
        internal static bool FieldPatient(bool crew, bool placed, HomePlace place) => crew && placed && place == HomePlace.Away;

        internal static bool PatientCry(bool incapacitated, float vitality, bool canReport) =>
            !incapacitated && vitality < CryBelow && canReport;

        /// <summary>Only the impact of a new collapse on a deck. Senses.Hears still applies range, walls and doors.</summary>
        internal static bool FallHeard(bool justFell, bool unconscious, bool aboard, bool swimming) =>
            justFell && unconscious && aboard && !swimming;

        private static void Touch(Kind kind, Entity target, Hull hull, Vector2 position, float noise, bool fieldPatient = false)
        {
            if (!events.TryGetValue((kind, target), out var e))
            {
                e = new Event { Kind = kind, Target = target, Since = GameClock.Now };
                events[(kind, target)] = e;
            }
            else if ((fieldPatient && e.Hull != hull) ||
                (kind == Kind.Intruder && !IntruderContact(e.Hull == hull, GameClock.Now - e.LocatedAt)))
            {
                // Invalidate the previous report before replacing its location with the scan's ground truth.
                e.Knowers.Clear();
                e.Broadcast = e.Radioed = e.Alarmed = false;
                e.LocatedAt = double.NegativeInfinity;
            }
            e.Alive = true;
            e.Hull = hull;
            e.Position = position;
            e.Sub = target.Submarine ?? hull?.Submarine;
            e.Noise = noise;
        }

        private static void GatherCrew()
        {
            crew.Clear();
            radioOut.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !c.OnOurTeam()) { continue; }
                // 2.21.1 (6a): who was out, so the catch-up can say "醒來" once it is awake again.
                if (c.IsUnconscious) { Slept(c); continue; }
                crew.Add(c);
                if (CanReport(c) && ChatMessage.CanUseRadio(c, out var radio)) { radioOut[c] = radio; }
            }
            GatherDwellers();
        }
    }
}
