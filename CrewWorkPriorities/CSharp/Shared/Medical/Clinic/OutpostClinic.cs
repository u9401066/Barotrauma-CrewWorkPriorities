// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.5, §2 K5.4): the outpost's medical clinic as the game knows it (vanilla MedicalClinic
// and AfflictionPrefab data, any clinic mod; never by mod name). Signature frozen at C0; owner after C0: K5, which adds the
// advice under <CareFixes clinic> (who, what, roughly the clinic's price by the game's own calculation; bots never spend money)
// and fills Queued. K2's operation planning asks Queued before it starts a long non-urgent procedure.
// 2.22.10.2 K5: everything is read from vanilla's own clinic (Ref R153: Barotrauma v1.15.40.0 (0d8280eb13) MedicalClinic.cs; Ref R154: Location.cs GetAdjustedHealCost, CampaignMode.cs InteractionType; derived):
// a clinic is open where the campaign has its MedicalClinic, the current location's type has an outpost (vanilla's price is
// int.MaxValue elsewhere, GetAdjustedPrice) and someone there runs it (an NPC whose CampaignInteractionType is MedicalClinic,
// up: how CampaignMode finds who opens the clinic menu); what it heals is MedicalClinic.IsHealable (the affliction's
// healableinmedicalclinic and its show threshold: Neurotrauma turns most of its own off, a clinic mod turns them on); the price
// is vanilla's per affliction (BaseHealCost + HealCostMultiplier × strength, the first instance at its rounded-up strength)
// through Location.GetAdjustedHealCost; "queued" is the player's pending heal list (MedicalClinic.PendingHeals: the crew
// member's CharacterInfo id and the afflictions added). CWP never calls the clinic's heal or purchase: advice only.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The outpost clinic (2.22.10.2 C0 contract, K5 fills): where it is open, what it heals and for how much, what is queued.</summary>
    internal static partial class OutpostClinic
    {
        /// <summary>
        /// The player has queued or paid this affliction of <paramref name="patient"/> at the outpost's clinic (when the game
        /// shows it): no long non-urgent surgery on it then. Read from vanilla's pending heals (a paid one is healed at once, so
        /// it is gone from the patient); false with &lt;CareFixes clinic&gt; off (2.22.10.1) or no clinic in this campaign.
        /// </summary>
        internal static bool Queued(Character patient, Identifier affliction)
        {
            if (!Fixes.CareClinic.On || patient?.Info == null || affliction.IsEmpty) { return false; }
            try
            {
                var clinic = GameMain.GameSession?.Campaign?.MedicalClinic;
                if (clinic == null) { return false; }
                int id = patient.Info.ID;
                foreach (var member in clinic.PendingHeals)
                {
                    if (member.CharacterInfoID != id || member.Afflictions.IsDefaultOrEmpty) { continue; }
                    foreach (var a in member.Afflictions)
                    {
                        if (a.Identifier == affliction) { return true; }
                    }
                }
            }
            catch (Exception e) { ModLog.Error("OutpostClinic.Queued", e); }
            return false;
        }

        /// <summary>
        /// A clinic is open where we are docked: a campaign with its MedicalClinic, docked at a friendly outpost whose location
        /// type has an outpost, and an NPC who runs the clinic there (CampaignInteractionType MedicalClinic, alive and up).
        /// <paramref name="location"/>: the current location (its heal price adjustment).
        /// </summary>
        internal static bool Open(out Location location)
        {
            location = null;
            if (!WorldState.Docked || !WorldState.AtOutpost) { return false; }
            var campaign = GameMain.GameSession?.Campaign;
            location = campaign?.Map?.CurrentLocation;
            if (campaign?.MedicalClinic == null || location?.Type == null || !location.Type.HasOutpost) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c.CampaignInteractionType == CampaignMode.InteractionType.MedicalClinic && !c.Removed && !c.IsDead && !c.IsIncapacitated) { return true; }
            }
            return false;
        }

        /// <summary>The clinic heals this affliction now (vanilla MedicalClinic.IsHealable: healable there and above its show threshold).</summary>
        internal static bool Heals(Affliction a)
        {
            if (a?.Prefab == null) { return false; }
            try { return MedicalClinic.IsHealable(a); }
            catch (Exception e)
            {
                ModLog.Error("OutpostClinic.Heals", e);
                return false;
            }
        }

        /// <summary>
        /// The clinic's price of one instance of an affliction (vanilla's NetAffliction price: the base heal cost plus the
        /// multiplier times the strength, the first instance of an affliction at its rounded-up strength), adjusted by
        /// <paramref name="location"/> (Location.GetAdjustedHealCost: its price multiplier and the reputation's discount).
        /// </summary>
        internal static int Price(Affliction a, bool first, Location location)
        {
            if (a?.Prefab == null || location == null) { return 0; }
            var prefab = a.Prefab;
            int raw = first
                ? (ushort)(prefab.BaseHealCost + (int)Math.Ceiling(a.Strength) * prefab.HealCostMultiplier)
                : (int)(prefab.BaseHealCost + prefab.HealCostMultiplier * a.Strength);
            try { return Math.Max(0, location.GetAdjustedHealCost(raw)); }
            catch (Exception e)
            {
                ModLog.Error("OutpostClinic.Price", e);
                return 0;
            }
        }
    }
}
