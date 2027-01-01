using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Who someone is to the crew as a patient (<see cref="Patients.KindOf"/>).</summary>
    internal enum PatientKind { None, Player, Crew, Passenger, Dweller }

    /// <summary>How much of the crew's care someone gets (<see cref="Patients.CareOf"/>), each level including the ones before it.</summary>
    internal enum CareLevel { None, Report, Air, Full }

    /// <summary>
    /// 誰是病人 (2.20.7): the one place that says who is a patient of the crew and how much care they get. Until 2.20.6
    /// some fifteen places each asked IsOnPlayerTeam, TeamID, IsPassenger or IsCared their own way, and every new kind of
    /// patient (the station's dwellers in 2.20.6) reached only some of them: a passenger was never dispatched, never on the
    /// rounds and never forecast. Everything in Medical and the first-aid dispatch asks here (tools/lint_cwp.py R12 keeps
    /// raw team checks out of them). <see cref="IsCrew"/> is the crew's team for what isn't about patients (who holds an
    /// item, who may give, whose blood is typed).
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>
        /// Player and crew: the crew's team (a player is a human not run by the AI); a passenger: this round's escort
        /// passenger or abandoned outpost's hostage, alive and not turned hostile (<see cref="Passengers.IsPassenger"/>); a dweller: one of our own
        /// station's people while in it (<see cref="HomeScope.IsDweller"/>); everyone else (outpost people, hostiles,
        /// terrorists, creatures) is no patient of the crew.
        /// </summary>
        internal static PatientKind KindOf(Character c)
        {
            if (c == null || c.Removed || c.IsDead || !c.IsHuman) { return PatientKind.None; }
            if (c.OnOurTeam()) { return c.IsBot ? PatientKind.Crew : PatientKind.Player; }
            if (Passengers.IsPassenger(c)) { return PatientKind.Passenger; }
            return HomeScope.IsDweller(c) ? PatientKind.Dweller : PatientKind.None;
        }

        /// <summary>How much care: everything for the crew, players and passengers; a dweller as &lt;Passengers dwellers&gt; says (and only while the station counts).</summary>
        internal static CareLevel CareOf(Character c) => KindOf(c) switch
        {
            PatientKind.Player or PatientKind.Crew or PatientKind.Passenger => CareLevel.Full,
            PatientKind.Dweller => Passengers.DwellerMode(c) switch
            {
                DwellerCare.Care => CareLevel.Full,
                DwellerCare.Air => CareLevel.Air,
                DwellerCare.Report => CareLevel.Report,
                _ => CareLevel.None
            },
            _ => CareLevel.None
        };

        /// <summary>The word for the log ("乘客", "居民"…).</summary>
        internal static string KindName(PatientKind kind) => kind switch
        {
            PatientKind.Player => "玩家",
            PatientKind.Crew => "船員",
            PatientKind.Passenger => "乘客",
            PatientKind.Dweller => "居民",
            _ => "不是病人"
        };

        /// <summary>
        /// On the crew's team (a bot, a player): for what isn't about who is a patient (who holds an item, who may treat,
        /// whose blood is typed, the crew's report).
        /// </summary>
        internal static bool IsCrew(Character c) => c != null && c.OnOurTeam();

        /// <summary>The same team (vanilla's own rule for first aid and forgiving friendly fire).</summary>
        internal static bool SameTeam(Character a, Character b) => a != null && b != null && a.TeamID == b.TeamID;

        /// <summary>A human of the friendly NPC team, not ours: what an escort passenger and a dweller both are.</summary>
        internal static bool FriendlyNpcHuman(Character c) => c != null && c.IsHuman && !c.OnOurTeam() && c.TeamID == CharacterTeamType.FriendlyNPC;

        /// <summary>A passenger or a dweller: a patient who is not crew (rationed, looked over first, never a pair of hands).</summary>
        internal static bool Outsider(Character c) => KindOf(c) is PatientKind.Passenger or PatientKind.Dweller;

        /// <summary>
        /// Someone the crew treats now (medicine, the first-aid dispatch): of this bot's team, an escort passenger or a
        /// dweller under dwellers="care" (<see cref="Passengers.IsCared"/>), or a dweller under dwellers="air" while their
        /// life is at stake (<see cref="AirLife"/>). Who of the crew treats them is still the first-aid rules' (MayTreat:
        /// no dog-pile).
        /// </summary>
        internal static bool InCare(Character c, Character bot) =>
            c != null && !c.Removed && !c.IsDead && (SameTeam(c, bot) || Passengers.TreatedNow(c));

        /// <summary>
        /// The crew knows about them when down or hurt (a patient event, the radio): a passenger, a dweller under
        /// dwellers="report" or more. Crew members are known by Awareness itself.
        /// </summary>
        internal static bool KnownOutsider(Character c) => Outsider(c) && CareOf(c) >= CareLevel.Report;

        /// <summary>
        /// Gets the routine care (the ward rounds, watchful waiting's trends): the crew, players, passengers and dwellers
        /// under dwellers="care" while the station is home.
        /// </summary>
        internal static bool Routine(Character c) => KindOf(c) switch
        {
            PatientKind.Player or PatientKind.Crew or PatientKind.Passenger => true,
            PatientKind.Dweller => CareOf(c) == CareLevel.Full,
            _ => false
        };

        /// <summary>Forecast every second (the triage's trends, Neurotrauma's rising signs): the routine ones and every dweller the crew gets air to.</summary>
        internal static bool Sampled(Character c) => Routine(c) || (KindOf(c) == PatientKind.Dweller && CareOf(c) >= CareLevel.Air);

        /// <summary>
        /// Only moved within their own place (a dragged patient, a bed): a dweller, who is one of the station's people only
        /// while in it (<see cref="HomeScope.IsDweller"/>); carried onto the sub they would be nobody's patient.
        /// </summary>
        internal static bool StaysInPlace(Character c) => KindOf(c) == PatientKind.Dweller;

        /// <summary>Even when two vessels are docked, a station resident must stay on the station.</summary>
        internal static bool TransferAllowed(bool resident, bool sameVessel, bool connected) =>
            sameVessel || (!resident && connected);

        /// <summary>Shared by the stretcher and the air rescue, including their retained destinations.</summary>
        internal static bool TransferAllowed(bool resident, Hull from, Hull to) =>
            from?.Submarine is Submarine origin && to?.Submarine is Submarine target && !to.Removed &&
            TransferAllowed(resident, origin == target, origin != target && !resident && origin.IsConnectedTo(target));

        /// <summary>Brought air when down or suffocating (buddy aid): the crew, players, passengers and dwellers under dwellers="air" or more.</summary>
        internal static bool GetsAir(Character c) => KindOf(c) is PatientKind.Player or PatientKind.Crew || Passengers.AirFor(c);
    }
}
