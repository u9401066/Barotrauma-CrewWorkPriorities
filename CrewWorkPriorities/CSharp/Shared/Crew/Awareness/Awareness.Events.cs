using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is going on aboard, whether anyone knows it or not.</summary>
    internal static partial class Awareness
    {
        /// <summary>Below this vitality someone is a patient. Set in App/Wiring.cs.</summary>
        internal static Func<Character, float> CareThreshold = c => AIObjectiveRescueAll.GetVitalityThreshold(null, null, c);

        /// <summary>Needs treatment whatever the vitality says (Neurotrauma's wounds take none). Set in App/Wiring.cs.</summary>
        internal static Func<Character, bool> NeedsCare = c => false;

        /// <summary>Below this vitality (vanilla's 0 to 100) a conscious patient calls out, heard within shouting distance.</summary>
        private const float CryBelow = 50f;

        private static void ScanEvents(Submarine mainSub)
        {
            foreach (var e in events.Values) { e.Alive = false; }
            float hear = Settings.HearRange;
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count > 0 && WorldState.IsCrewSub(hull.Submarine)) { Touch(Kind.Fire, hull, hull, hull.WorldPosition, hear); }
            }
            foreach (var gap in Gap.GapList)
            {
                if (!ShipFacts.IsLeak(gap)) { continue; }
                var hull = gap.FlowTargetHull ?? gap.linkedTo.OfType<Hull>().FirstOrDefault();
                // Water rushing in through the hull is loud; a hole in an inner wall isn't.
                Touch(Kind.Breach, gap, hull, gap.WorldPosition, gap.IsRoomToRoom ? 0f : hear);
            }
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || !item.Repairables.Any(r => r.IsBelowRepairThreshold)) { continue; }
                // A device that just broke down sparks and goes silent; a worn one is only noticed by looking.
                Touch(Kind.Device, item, item.CurrentHull, item.WorldPosition, item.Condition <= 0f ? hear * 0.5f : 0f);
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead) { continue; }
                if (c.IsHuman && c.IsOnPlayerTeam)
                {
                    // Out in the water counts too: a headset reaches the crew.
                    bool outside = c.Submarine == null && c.CurrentHull == null;
                    if (!outside && (c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine))) { continue; }
                    float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
                    if (c.IsIncapacitated || vitality < CareThreshold(c) || NeedsCare(c))
                    {
                        // Badly hurt and still able to: calls out (a player too, whom the bots can't hear otherwise).
                        float cry = !c.IsIncapacitated && vitality < CryBelow && c.SpeechImpediment < 100f ? Settings.ShoutRange : 0f;
                        Touch(Kind.Patient, c, c.CurrentHull, c.WorldPosition, cry);
                    }
                }
                else if (WorldState.IsHostile(c) && WorldState.IsInside(c, mainSub))
                {
                    float noise = Math.Min(c.AiTarget?.SoundRange ?? 0f, hear * 3f);
                    Touch(Kind.Intruder, c, c.CurrentHull ?? c.AnimController?.CurrentHull, c.WorldPosition, noise);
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

        private static void Touch(Kind kind, Entity target, Hull hull, Vector2 position, float noise)
        {
            if (!events.TryGetValue((kind, target), out var e))
            {
                e = new Event { Kind = kind, Target = target, Since = Timing.TotalTime };
                events[(kind, target)] = e;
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
                if (c.Removed || c.IsDead || c.IsUnconscious || !c.IsHuman || !c.IsOnPlayerTeam) { continue; }
                crew.Add(c);
                if (c.SpeechImpediment < 100f && ChatMessage.CanUseRadio(c, out var radio)) { radioOut[c] = radio; }
            }
        }
    }
}
