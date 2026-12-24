// 2.25.0 W2 and W3 (and seakeep, from the review). All are read at use time and apply at once.
namespace CrewWorkPriorities
{
    /// <summary>2.25.0: the players' cabinets, the armory's key holders, and what idle hands may still do.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// assign (W2, Feature): a player says what the cabinet he has open or stands at is for ("!櫃子 武器" / "!cabinet weapons");
        /// those things go there first, everything else goes there last and is carried out when there is time. Off: the command
        /// is ordinary chat. A cabinet set with cwp_storage home is a kind's main cabinet and no more, as in 2.23.0, on or off.
        /// </summary>
        public static readonly Switch CabinetAssign = Add("StockFixes", "assign", true, "玩家指定櫃子放什麼");
        /// <summary>
        /// armorykey (W2, Feature): weapons, ammunition and explosives lying about go to a bot that can open the armory's cabinets
        /// first; when none of them comes, to whoever can open another one. Off: whoever can open any cabinet that takes them.
        /// </summary>
        public static readonly Switch ArmoryKey = Add("StockFixes", "armorykey", true, "軍械先找有鑰匙的人收");
        /// <summary>
        /// seakeep (review round 1; with &lt;HomeFixes craft&gt;): the stock ledger's crafts at sea leave this many of every material aboard,
        /// unless they are for a life-critical stock, welding fuel or fuel rods. 0: only the medical kit's and the life reserve's floors.
        /// </summary>
        public static readonly Number SeaKeep = AddNumber("StockFixes", "seakeep", 6f, 0f, 50f);
        /// <summary>
        /// craftset (2.26.2, Feature): a small craft of ours keeps its own set (Storage.Craft.cs): a suit nobody aboard needs goes to a
        /// sled with a place for it or a docked shuttle's locker, what lies aboard stays, and no main cabinet is chosen there. Off: 2.26.1.
        /// </summary>
        public static readonly Switch CraftSet = Add("StockFixes", "craftset", true, "小艇留著自己的潛水衣");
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
        /// <summary>
        /// stationgear (2.26.2, Feature): docked at our own station in calm, the crew changes into better things lying there and fills its
        /// everyday kit there (HomeScope.Supply.cs says when, Loadout.StationGives what). Off: the station's things stay the station's.
        /// </summary>
        public static readonly Switch StationGear = Add("HomeFixes", "stationgear", true, "在自家哨站換好裝備、補日常用品");
    }
}
