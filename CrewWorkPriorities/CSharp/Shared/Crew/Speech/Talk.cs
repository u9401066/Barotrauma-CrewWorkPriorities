using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>How much a line matters; the speech level decides which kinds are said.</summary>
    internal enum Talk
    {
        /// <summary>Danger to someone: contacts, husks, a crewmate in the line of fire, a flood. Never held back by the gaps.</summary>
        Alert,
        /// <summary>Asking for help or supplies: stuck, out of air, no suit, locked weapons. Never held back by the gaps.</summary>
        Help,
        /// <summary>What a bot does that the others should know: manning a turret, crafting a cure, bringing someone back.</summary>
        Report,
        /// <summary>Routine work: tidying up, changing clothes, merging ammo, taking a watch.</summary>
        Chatter,
    }

    /// <summary>What a line is about: muted one by one with &lt;Speech mute&gt;, counted in cwp_status.</summary>
    internal enum Topic
    {
        Contact, Gunnery, Ammo, AmmoStock, FireLine, FriendlyFire, Armory, Husk, Antibiotics, Escort, SubAlert,
        SelfRescue, Buddy, Rescue, Medic, Damage, Foam, Diving, Outfit, Tidy, SelfAid, Return, Work,
        Passenger, Teamwork, Readiness, Helm, Doors, Kill, Clue,
        // 2.21.0: the backlog line ("人手不足！…") and the minds' lines in character.
        Board, Mind,
    }

    /// <summary>How much the bots say (&lt;Speech level&gt;): nothing, only what matters, also reports, or everything.</summary>
    internal enum SpeechLevel { Off, Quiet, Normal, Chatty }
}
