// 2.25.0 W2 and W3. All four are read at use time and apply at once.
namespace CrewWorkPriorities
{
    /// <summary>2.25.0: the players' cabinets, the armory's key holders, and what idle hands may still do.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// assign (W2, Feature): a player says what the cabinet he has open or stands at is for ("!櫃子 武器" / "!cabinet weapons");
        /// those things go there first, everything else goes there last and is carried out when there is time. Off: the command
        /// is ordinary chat, and a cabinet set with cwp_storage home is a kind's main cabinet as in 2.23.0 (its label may lose).
        /// </summary>
        public static readonly Switch CabinetAssign = Add("StockFixes", "assign", true, "玩家指定櫃子放什麼");
        /// <summary>
        /// armorykey (W2, Feature): weapons, ammunition and explosives lying about go to a bot that can open the armory's cabinets
        /// first; when none of them comes, to whoever can open another one. Off: whoever can open any cabinet that takes them.
        /// </summary>
        public static readonly Switch ArmoryKey = Add("StockFixes", "armorykey", true, "軍械先找有鑰匙的人收");
        /// <summary>
        /// idlewalk (W3, Feature): an idle bot's walk doesn't make a chore worthless (up to Weights.IdleWalkMax seconds): a nearer bot or
        /// a better job still comes first. Off: a chore is left lying when the walk costs more than it is worth (30 s for the least).
        /// </summary>
        public static readonly Switch IdleWalk = Add("BoardFixes", "idlewalk", true, "閒著時遠的雜事也去做");
        /// <summary>
        /// outposthands (W3, Feature): docked at somebody else's outpost with the crew ashore and work waiting aboard that nobody
        /// there does, up to two idle bots go back aboard. Off: they stay ashore until the departure recall.
        /// </summary>
        public static readonly Switch OutpostHands = Add("HomeFixes", "outposthands", true, "船上有事就從據點派人回去");
    }
}
