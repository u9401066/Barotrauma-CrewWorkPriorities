using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Keeping hold of a patient on the way to the bed, by vanilla's rules (HumanoidAnimController.DragCharacter): off a
    /// ladder it lets go at once when a wall or floor is between the carrier's hands and the patient's arms, and pulls by
    /// the forearms; on a ladder it pulls the torso hard to the carrier, through platforms, but only while climbing. In live
    /// run 133 the carrier climbed down the medbay hatch faster than the patient came, stepped off the ladder, and the
    /// patient stayed lying across the hatch 1.4 m above; every grab from below was let go of in the same frame, so the
    /// "lost grips" counted frames (5 in under a second) and the transfer failed. Now a grab vanilla would drop at once isn't
    /// made, a grip lost at once is a slip (not a drop), a patient hung in a hatch is let go of and fetched from above, and
    /// on a ladder the carrier waits for a patient who trails behind.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>A grip that held less than this (s) before it was lost was undone by vanilla at once: a slip, not a drop.</summary>
        internal const double GripHeld = 0.5;
        /// <summary>
        /// The patient this far (px) above the carrier, in another room, the carrier off the ladder: hung in a hatch. (Lying on
        /// the carrier's own floor they are below its centre, so only a higher floor gets there; run 133: 130–140 px.)
        /// </summary>
        internal const float HangHeight = 60f;
        /// <summary>On a ladder the patient trailing this far behind (px, torso to torso) makes the carrier wait; it goes on within <see cref="LadderCaughtUp"/>.</summary>
        internal const float LadderLag = 90f, LadderCaughtUp = 55f;
        /// <summary>One wait on a ladder lasts at most this long (s); another only after the patient caught up.</summary>
        internal const double LadderHoldMax = 4.0;

        /// <summary>A lost grip that had held this long was a real drop; a shorter one a slip vanilla undid the moment it was made.</summary>
        internal static bool RealDrop(double heldFor) => heldFor >= GripHeld;

        /// <summary>
        /// The patient hangs above the carrier in another room (in the hatch they were to come down through) while the carrier
        /// stands below, off the ladder: pulled by the forearms from there they only wedge in, and vanilla soon lets go. Not below: a lying patient is always lower than the carrier's centre, and a
        /// drag through a door on one floor must not count.
        /// </summary>
        internal static bool Hung(float above, bool oneRoom, bool climbing) => !climbing && !oneRoom && above > HangHeight;

        /// <summary>On a ladder, holding the patient: wait for them (they trail <paramref name="lag"/> px behind)? <paramref name="waiting"/>: already waiting.</summary>
        internal static bool WaitOnLadder(float lag, bool waiting) => lag > (waiting ? LadderCaughtUp : LadderLag);

        /// <summary>
        /// A grab from the ladder only this close (torso to torso, px): from the foot with the patient still up in the
        /// hatch, the way to the bed takes the carrier off the ladder at once and the patient stays there; climbing on up to
        /// them, it grabs at their height.
        /// </summary>
        internal static bool GrabOnLadder(float lag) => lag <= LadderLag;

        /// <summary>Where the torso is (what vanilla pulls on a ladder), or the character's position.</summary>
        internal static Vector2 Torso(Character c) => (c.AnimController?.GetLimb(LimbType.Torso) ?? c.AnimController?.MainLimb)?.WorldPosition ?? c.WorldPosition;

        /// <summary>One room: the same hull, or two joined by an open gap without a door.</summary>
        internal static bool OneRoom(Hull a, Hull b) =>
            a != null && b != null && (a == b || a.ConnectedGaps.Any(g => g.ConnectedDoor == null && g.Open >= 0.9f && g.IsRoomToRoom && g.linkedTo.Contains(b)));

        /// <summary>How high above the carrier the patient is (px), and whether they are hung in a hatch now.</summary>
        internal static bool HungNow(Character carrier, Character patient, out float above)
        {
            above = patient.WorldPosition.Y - carrier.WorldPosition.Y;
            return Hung(above, OneRoom(carrier.CurrentHull, patient.CurrentHull), carrier.IsClimbing);
        }

        /// <summary>
        /// Vanilla's drag would keep this grip: on a ladder when close (<see cref="GrabOnLadder"/>: it pulls the torso
        /// through platforms); otherwise not with the patient hung above in a hatch (another room), nor with a wall or floor between either of the carrier's hands and the
        /// patient's arm it pulls (DragCharacter's own test, made for each hand; a selective collider doesn't count).
        /// </summary>
        internal static bool GripHolds(Character carrier, Character patient)
        {
            if (carrier?.AnimController == null || patient?.AnimController == null) { return true; }
            if (carrier.IsClimbing) { return GrabOnLadder(Vector2.Distance(Torso(patient), Torso(carrier))); }
            if (HungNow(carrier, patient, out _)) { return false; }
            // Different subs: vanilla converts the positions; leave it to vanilla then.
            if (carrier.Submarine != patient.Submarine) { return true; }
            var target = patient.AnimController;
            var left = target.GetLimb(LimbType.LeftForearm) ?? target.GetLimb(LimbType.Torso) ?? target.MainLimb;
            var right = target.GetLimb(LimbType.RightForearm) ?? target.GetLimb(LimbType.Torso) ?? target.MainLimb;
            var leftHand = carrier.AnimController.GetLimb(LimbType.LeftHand);
            var rightHand = carrier.AnimController.GetLimb(LimbType.RightHand);
            if (leftHand != null && left != null && !Clear(leftHand.SimPosition, left.SimPosition)) { return false; }
            return rightHand == null || right == null || Clear(rightHand.SimPosition, right.SimPosition);
        }

        /// <summary>Nothing that blocks a drag lies between two points (sim units, the same sub): DragCharacter's visibility test.</summary>
        internal static bool Clear(Vector2 fromSim, Vector2 toSim)
        {
            var body = Submarine.CheckVisibility(fromSim, toSim, ignoreLevel: false, ignoreSubs: true);
            return body == null || (body.UserData is Item item && item.GetComponent<SelectiveColliderComponent>() is SelectiveColliderComponent s && s.ColliderEnabled);
        }
    }
}
