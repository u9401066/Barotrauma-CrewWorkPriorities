using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (母港自主): what the station's work asks of zoned storage. Which cabinets a player made a kind's main cabinet
    /// (cwp_storage home: a tag of its own, saved with the sub like the main-cabinet tag) and which items a player put
    /// somewhere: the surplus never takes from either. The home backlog's "收納" (moves left while docked at home). And the
    /// "[CWP 收納]" decision lines, said once per item per stay while docked at home with &lt;HomeFixes stationtidy&gt; (the
    /// log had 2,515 of them an hour, the same few tanks again and again).
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>On a cabinet a player chose as a kind's main cabinet (cwp_storage home &lt;kind&gt; &lt;id&gt;); "auto" removes it.</summary>
        private static readonly Identifier PlayerHomeTag = "cwphomeset".ToIdentifier();
        /// <summary>Items whose decision line was said this stay (docked at home).</summary>
        private static readonly HashSet<Item> saidThisStay = new HashSet<Item>();
        /// <summary>Docked at home last step (a new stay clears <see cref="saidThisStay"/>).</summary>
        private static bool stayJoined;
        /// <summary>Misplaced things the last reshelve scan found for a bot (0: none, or it found nothing).</summary>
        private static int lastFound;

        /// <summary>Round start (from Reset): the stay's lines and the backlog's source (idempotent).</summary>
        private static void ResetHarbor()
        {
            saidThisStay.Clear();
            stayJoined = false;
            lastFound = 0;
            HomeBacklog.Register("收納", () => MovesLeft);
        }

        /// <summary>Once a second from Update: a stay at home ending forgets the lines said in it.</summary>
        private static void StepHarbor()
        {
            bool joined = HomeScope.Joined;
            if (joined != stayJoined) { saidThisStay.Clear(); }
            stayJoined = joined;
        }

        /// <summary>A player made this cabinet a kind's main cabinet (cwp_storage home): the surplus never takes from it.</summary>
        internal static bool PlayerHome(Item cabinet) => cabinet != null && cabinet.HasTag(PlayerHomeTag);

        /// <summary>A player put this item where it is (this round, or saved with the item): left where it is.</summary>
        internal static bool PlayerPlaced(Item item) => item != null && (placedByPlayer.ContainsKey(item) || item.HasTag(PlacedTag));

        /// <summary>The cabinet is the main cabinet of this kind at its place (its tag).</summary>
        internal static bool IsMainFor(Item cabinet, StoreKind kind) => cabinet != null && cabinet.HasTag(HomeTag(kind));

        /// <summary>
        /// The home backlog: storage moves still to do while docked at home (those under way, plus one more when the last
        /// scan found something), capped by &lt;Storage moves&gt;; 0 away from home or with storage off.
        /// </summary>
        internal static int MovesLeft =>
            !Settings.Enabled || !Settings.Reshelve || !HomeScope.Joined ? 0 : System.Math.Min(MaxMoves, moves.Count + (lastFound > 0 ? 1 : 0));

        /// <summary>
        /// The decision line for this item was said this stay already (docked at home, &lt;HomeFixes stationtidy&gt; on): not
        /// again. Away, or the switch off: 2.22.0's once a minute per item.
        /// </summary>
        private static bool SaidThisStay(Item item)
        {
            if (item == null || !Fixes.StationTidy.On || !HomeScope.Joined) { return false; }
            if (saidThisStay.Count > 4096) { saidThisStay.Clear(); }
            return !saidThisStay.Add(item);
        }
    }
}
