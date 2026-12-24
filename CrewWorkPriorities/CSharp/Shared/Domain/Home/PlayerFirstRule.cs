// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests (the rule is the contract's and complete; P2 may add
// facts at the end). Pure: BCL only; the gate in Crew/Ledger/PlayerFirst.cs gathers the facts from the game.
namespace CrewWorkPriorities
{
    /// <summary>The facts about one item a bot is about to take (SPEC §5.6).</summary>
    internal readonly struct TakeFacts
    {
        /// <summary>In a human player's hands or inventory (anywhere down the containers they carry).</summary>
        public readonly bool WithPlayer;
        /// <summary>In a container or machine a human player has open (selected) now.</summary>
        public readonly bool PlayerOpen;
        /// <summary>Seconds since a human player last moved it, put it down, or made it (+infinity: never this round).</summary>
        public readonly double PlayerAgo;
        /// <summary>The output of a fabricator or deconstructor run a human player started.</summary>
        public readonly bool PlayerMade;
        /// <summary>On a station dweller (a resident's inventory) or in a container the station's residents use as theirs.</summary>
        public readonly bool Resident;
        /// <summary>In the designated deconstruct bin (taking it to the deconstructor is the bin's own job).</summary>
        public readonly bool InDeconBin;

        /// <summary>Builds the facts.</summary>
        public TakeFacts(bool withPlayer, bool playerOpen, double playerAgo, bool playerMade, bool resident, bool inDeconBin)
        {
            WithPlayer = withPlayer;
            PlayerOpen = playerOpen;
            PlayerAgo = playerAgo;
            PlayerMade = playerMade;
            Resident = resident;
            InDeconBin = inDeconBin;
        }
    }

    /// <summary>Why a bot may not take an item (Free: it may).</summary>
    internal enum PlayerFirstVerdict
    {
        /// <summary>It may take it.</summary>
        Free = 0,
        /// <summary>A player has it.</summary>
        WithPlayer,
        /// <summary>A player has its container open.</summary>
        PlayerOpen,
        /// <summary>A player moved it within the hold.</summary>
        Recent,
        /// <summary>A player's craft or deconstruction made it, within the hold.</summary>
        PlayerMade,
        /// <summary>A resident's.</summary>
        Resident,
        /// <summary>In the deconstruct bin (only the bin's job takes it).</summary>
        DeconBin,
        /// <summary>2.23.0: a haul by crate counts on it (TakeGate's own test, no player's matter).</summary>
        Hauled,
        /// <summary>2.27.0: in a cabinet a player said nobody touches (TakeGate's own test).</summary>
        Kept,
    }

    /// <summary>不拿玩家的東西 (SPEC §5.6): the one rule every taker asks while at home.</summary>
    internal static class PlayerFirstRule
    {
        /// <summary>
        /// The verdict for taking an item: never what a player holds or has open, never a resident's, never the decon bin's
        /// (unless <paramref name="forDeconBin"/>), and not what a player moved or made within <paramref name="hold"/> seconds.
        /// A player's own request for this very item (<paramref name="forThatPlayer"/>) lifts only the time hold.
        /// </summary>
        public static PlayerFirstVerdict Judge(in TakeFacts f, double hold, bool forThatPlayer, bool forDeconBin)
        {
            if (f.WithPlayer) { return PlayerFirstVerdict.WithPlayer; }
            if (f.PlayerOpen) { return PlayerFirstVerdict.PlayerOpen; }
            if (f.Resident) { return PlayerFirstVerdict.Resident; }
            if (f.InDeconBin && !forDeconBin) { return PlayerFirstVerdict.DeconBin; }
            if (forThatPlayer) { return PlayerFirstVerdict.Free; }
            if (f.PlayerAgo < hold) { return f.PlayerMade ? PlayerFirstVerdict.PlayerMade : PlayerFirstVerdict.Recent; }
            return PlayerFirstVerdict.Free;
        }

        /// <summary>The verdict's words for the journal and the I12 monitor ("玩家剛放的").</summary>
        public static string Words(PlayerFirstVerdict verdict) => verdict switch
        {
            PlayerFirstVerdict.WithPlayer => "在玩家身上",
            PlayerFirstVerdict.PlayerOpen => "玩家正打開",
            PlayerFirstVerdict.Recent => "玩家剛放的",
            PlayerFirstVerdict.PlayerMade => "玩家剛做好的",
            PlayerFirstVerdict.Resident => "居民的",
            PlayerFirstVerdict.DeconBin => "在拆解箱裡",
            PlayerFirstVerdict.Hauled => "整箱搬運中",
            PlayerFirstVerdict.Kept => "在說好不動的櫃子裡",
            _ => "可以拿",
        };
    }
}
