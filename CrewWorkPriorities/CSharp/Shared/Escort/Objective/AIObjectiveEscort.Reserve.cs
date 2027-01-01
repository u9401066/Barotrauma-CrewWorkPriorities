using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A helper already assigned to the same party can bring one extra dose for a full medic.
    /// An offer is never stock. Only the one item actually collected travels with the helper.
    /// </summary>
    internal sealed partial class AIObjectiveEscort
    {
        // Medic side. The packing pass publishes the first shortage it could not make room for.
        private KitNeed blockedDose;
        private AIObjectiveEscort porter;

        // Helper side. Both references belong to these two orders, not the characters' next orders.
        private AIObjectiveEscort reserveFor;
        private KitNeed reserveNeed;
        private Item reserveDose;

        internal static bool ReserveContact(bool sameParty, bool sameRoom, bool visible, float distanceSquared, bool handoff) =>
            sameParty && sameRoom && visible && distanceSquared <= (handoff ? HandRange * HandRange : 600f * 600f);

        private bool SameParty(AIObjectiveEscort other) =>
            other != null && Charge != null && !Charge.Removed && !Charge.IsDead && !Auto && !other.Auto && !Abandon && !other.Abandon &&
            Escort.Of(character) == this && Escort.Of(other.character) == other && other.Charge == Charge &&
            Config.IsManagedBot(character) && Config.IsManagedBot(other.character) &&
            !character.IsIncapacitated && !other.character.IsIncapacitated && !Returning && !other.Returning;

        private bool Contact(AIObjectiveEscort other, bool handoff)
        {
            if (other == null) { return false; }
            var c = other.character;
            float d = Vector2.DistanceSquared(character.WorldPosition, c.WorldPosition);
            bool together = character.CurrentHull == c.CurrentHull && character.Submarine == c.Submarine;
            return ReserveContact(SameParty(other), together, together && d <= 600f * 600f && Awareness.SeesThroughWindows(character, c), d, handoff);
        }

        private bool MayShare => Lending.Settings.Enabled && Pockets.Settings.Enabled && !Auto && !LeftAsIs &&
            !character.LockHands && character.Inventory != null && character.SelectedBy == null;

        private bool StillRequested() =>
            reserveNeed != null && MayShare && SameParty(reserveFor) && reserveFor.porter == this &&
            !reserveFor.IsOut && !IsOut && reserveFor.MayShare && reserveFor.blockedDose?.Supply == reserveNeed.Supply &&
            reserveNeed.Supply.Matches(reserveNeed.Sample) && reserveFor.blockedDose.Have() < reserveFor.blockedDose.Count &&
            !Pockets.HasRoomFor(reserveFor.character, reserveNeed.Sample) && CanSortKit;

        /// <summary>Only a personal shortage of this same supply prevents lending it. Unavailable unrelated gear
        /// has already been considered by the normal packing pass and must not block an otherwise idle helper.</summary>
        internal static bool CanSpareDose(float have, float keep, bool collected) => have - (collected ? 1 : 0) >= keep;

        private bool PersonalDoseCovered(Item item, bool collected) =>
            !lastNeeds.Any(n => n.Count > 0f && n.Has != null && n.Has(item) && !CanSpareDose(n.Have(), n.Count, collected)) &&
            !(Config.GetProfile(character) is Profile profile && Loadout.CarryFor(character, profile)
                .Any(e => WorldState.Holds(e.When) && e.Matches(item) && !CanSpareDose(Loadout.CountCarried(character, e), e.Count, collected)));

        /// <summary>Only after personal supplies. Never recruit another bot or delay a departure for this extra.</summary>
        private KitNeed VolunteerDose(double now)
        {
            if (Role != EscortRole.Assist || reserveDose != null || !MayShare || !prepared || !OnStandby ||
                !double.IsNaN(excursionStart) || !HomeScope.IsHome(character.Submarine) || character.CurrentHull == null ||
                !CanSortKit) { return null; }
            if (reserveNeed != null) { ForgetReserve(); }
            foreach (var c in Character.CharacterList)
            {
                if (c == character || c.CurrentHull != character.CurrentHull || !Config.IsManagedBot(c) ||
                    Escort.Of(c) is not AIObjectiveEscort medic || medic.Role != EscortRole.Medic || medic.IsOut ||
                    medic.blockedDose?.Supply is not CarryEntry entry || !Contact(medic, false) || !medic.MayShare) { continue; }
                if (medic.porter != null && medic.porter.reserveFor == medic && SameParty(medic.porter)) { continue; }
                var sample = medic.blockedDose.Sample;
                if (sample == null || sample.Removed || sample.GetRootInventoryOwner() is Character ||
                    !entry.Matches(sample) || ItemCatalog.Of(sample)?.IsMedicine != true || !Pockets.HasRoomFor(character, sample) ||
                    medic.blockedDose.Have() >= medic.blockedDose.Count || Pockets.HasRoomFor(c, sample) ||
                    !PersonalDoseCovered(sample, collected: false) ||
                    Character.CharacterList.Any(peer => peer != character && Config.IsManagedBot(peer) && Escort.Of(peer) is AIObjectiveEscort mate &&
                        mate.Charge == Charge && mate.reserveNeed?.Sample == sample && mate.reserveDose == null)) { continue; }
                var key = $"reserve{medic.blockedDose.Key}";
                if (kitBackoff.TryGetValue(key, out var wait) && now < wait.NextTry) { continue; }
                var extra = new KitNeed
                {
                    Key = key,
                    Label = entry.Label,
                    Supply = entry,
                    ForMedic = true,
                    Ids = entry.SearchIds,
                    Source = i => i == sample && Loadout.IsRestockSource(i, character),
                    Has = i => i == sample,
                    Have = () => !sample.Removed && sample.GetRootInventoryOwner() == character ? 1f : 0f,
                    Sample = sample
                };
                if (!AvailableKit(extra, sample)) { continue; }
                medic.porter = this;
                reserveFor = medic;
                reserveNeed = extra;
                return extra;
            }
            return null;
        }

        private void ForgetReserve()
        {
            if (reserveFor?.porter == this) { reserveFor.porter = null; }
            if (reserveNeed != null && cachedNeed == reserveNeed) { cachedNeed = null; kitCheckUntil = 0.0; }
            reserveFor = null;
            reserveNeed = null;
            reserveDose = null;
        }

        private void CollectedReserve(KitNeed need)
        {
            if (need != reserveNeed) { return; }
            if (need.Have() < 1f || !SameParty(reserveFor)) { ForgetReserve(); return; }
            reserveDose = need.Sample;
            var recipient = reserveFor.character;
            var item = reserveDose;
            Escort.Log(character, $"協助 {recipient.Name} 攜帶備藥 {item.Name}");
        }

        /// <summary>Keep personal kit, even if the helper used a dose on the way. No transfer through walls or into a full bag.</summary>
        private void OfferReserve()
        {
            if (reserveFor == null) { return; }
            var item = reserveDose;
            if (!SameParty(reserveFor) || !Lending.Settings.Enabled || !Pockets.Settings.Enabled ||
                (item == null && !FetchingKit && cachedNeed != reserveNeed) ||
                (item != null && (item.Removed || item.GetRootInventoryOwner() != character || Tidy.IsGiven(item, character))))
            {
                ForgetReserve();
                return;
            }
            if (item == null || !Contact(reserveFor, true) || !MayShare || !reserveFor.MayShare || character.HasEquippedItem(item) ||
                character.SelectedCharacter != null || reserveFor.character.SelectedCharacter != null || item.Condition <= 0f ||
                TakeGate.Judge(item) != PlayerFirstVerdict.Free || !reserveNeed.Supply.Matches(item)) { return; }
            var recipient = reserveFor.character;
            var supply = reserveNeed.Supply;
            var destination = reserveFor.lastNeeds.FirstOrDefault(n => n.Supply == supply);
            if (destination == null || destination.Have() >= destination.Count) { ForgetReserve(); return; }
            if (!PersonalDoseCovered(item, collected: true)) { return; }
            if (!StowDirectly(recipient, item, character)) { return; }
            reserveFor.ClaimKit(destination);
            reserveFor.kitCheckUntil = 0.0;
            reserveFor.blockedDose = null;
            Escort.Log(character, $"把備藥 {item.Name} 交給 {recipient.Name}");
            ForgetReserve();
        }
    }
}
