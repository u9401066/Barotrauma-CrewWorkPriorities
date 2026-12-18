// contract 2.22.1 (base commit). Owner after fan-out: P2 player requests. Its switches and numbers on <HomeFixes> in priorities.xml
// (written by the base with its note; the owner keeps its attributes' lines of the note). cwp_board legacy turns every
// switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.22.1 母港自主, SPEC §9): the players' requests, the fabricator help, the take gate and the fabricator seen. On by default; "false" is 2.22.0.</summary>
    internal static partial class Fixes
    {
        /// <summary>requests (P2): players' chat commands (!拿 / !bring …) are answered by a bot that brings the item.</summary>
        public static readonly Switch Requests = Add("HomeFixes", "requests", true, "玩家喊話要東西");
        /// <summary>fabhelp (P2): "!缺 / !need" and, for players running the CWP client script, a recipe left waiting at a fabricator: a bot brings what it lacks.</summary>
        public static readonly Switch FabHelp = Add("HomeFixes", "fabhelp", true, "加工台缺料送過去");
        /// <summary>playerfirst (P2): no bot takes what a player holds, has open, or moved or made within playerhold seconds, nor a resident's.</summary>
        public static readonly Switch PlayerFirst = Add("HomeFixes", "playerfirst", true, "不拿玩家剛放、剛做好的東西");
        /// <summary>fabseen (P2): a player at a fabricator or deconstructor is seen there, not "at a turret" through its wiring to a searchlight.</summary>
        public static readonly Switch FabSeen = Add("HomeFixes", "fabseen", true, "看得到玩家在加工台");
        /// <summary>
        /// widthfold (2.22.7, FIXPLAN-1218 S7-13): the chat grammar turns full-width letters, digits and punctuation
        /// (U+FF01-U+FF5E) and the ideographic space into ASCII itself (ChatGrammar.FoldWidth): the dedicated server runs with
        /// invariant globalization, where NFKC changes nothing. Off: 2.22.6 (NFKC only; on the dedicated server 「！拿」,
        /// 「Brady；拿」 and 「５」 are not read).
        /// </summary>
        public static readonly Switch WidthFold = Add("HomeFixes", "widthfold", true, "聊天指令全形轉半形");
        /// <summary>deliverpriority (P2): the priority of a delivery to a player (above home jobs, under first aid and the fight loop).</summary>
        public static readonly Number DeliverPriority = AddNumber("HomeFixes", "deliverpriority", 45f, 5f, 55f);
        /// <summary>playerhold (P2): seconds a thing a player moved or made is left alone.</summary>
        public static readonly Number PlayerHold = AddNumber("HomeFixes", "playerhold", 120f, 0f, 1800f);
        /// <summary>fabdwell (P2): seconds a client-reported recipe must stay selected before its missing ingredients are fetched.</summary>
        public static readonly Number FabDwell = AddNumber("HomeFixes", "fabdwell", 6f, 1f, 60f);
        /// <summary>requestmax (P2): the most items of one request (a bigger count is cut to this, and said).</summary>
        public static readonly Number RequestMax = AddNumber("HomeFixes", "requestmax", 20f, 1f, 100f);
    }
}
