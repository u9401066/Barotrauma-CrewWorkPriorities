// contract 2.22.1 (base commit). Owner after fan-out: P1 home loop (append only: P3 and P4 may add a task at the end, with
// its label and class). Pure: BCL only, no game type, no clock.
namespace CrewWorkPriorities
{
    /// <summary>
    /// What one job of the home port is (2.22.1 母港自主). It is the sub-key of a Restock or Deliver key on the work board
    /// (WorkKey.Sub), so two jobs of different tasks about the same item never share a key.
    /// </summary>
    internal enum HomeTask
    {
        /// <summary>No task.</summary>
        None = 0,
        /// <summary>Bring a player what they asked for (P2; kind Deliver).</summary>
        Deliver,
        /// <summary>Bring a player at a fabricator what their recipe lacks (P2; kind Deliver).</summary>
        FabHelp,
        /// <summary>Move a spare from one place of the same home side to the stock's home (P3; kind Restock).</summary>
        Stock,
        /// <summary>Craft toward a stock target (P3; kind Restock).</summary>
        Craft,
        /// <summary>Take what a player put in the designated deconstruct bin to a deconstructor (P3; kind Restock).</summary>
        Decon,
        /// <summary>Carry over what a full sub has too much of (P4, D6; kind Restock).</summary>
        Surplus,
        /// <summary>Carry over what the station needs (P4, C9; 2.26.2: for any need of it; kind Restock).</summary>
        Spares,
        /// <summary>Put a station item back in its storage home (P4; kind Restock, chore class).</summary>
        Tidy,
        /// <summary>Bring the sub's things left in the station back aboard (P4; kind Restock).</summary>
        Return,
        /// <summary>Clean a dirty room (2.23.0 K3; kind Restock, chore class). A fixed number: other packages append too.</summary>
        Clean = 20,
        /// <summary>2.23.0 K5: wire a new device in the station to the nearest junction box (kind Restock; its own number, so packages adding tasks don't clash).</summary>
        Wire = 50,
        /// <summary>2.26.2: carry what the station has and the sub needs aboard (kind Restock; its own number).</summary>
        Aboard = 60,
    }

    /// <summary>The fixed facts of each home task: its word, its label and the class its offers get.</summary>
    internal static class HomeTasks
    {

        /// <summary>The task's name in the console, the journal and the docked summary (Traditional Chinese).</summary>
        public static string Label(HomeTask task) => task switch
        {
            HomeTask.Deliver => "送給玩家",
            HomeTask.FabHelp => "送料到加工台",
            HomeTask.Stock => "補庫存",
            HomeTask.Craft => "製作補庫存",
            HomeTask.Decon => "拆解箱",
            HomeTask.Surplus => "多的搬去哨站",
            HomeTask.Spares => "搬去哨站",
            HomeTask.Tidy => "哨站收納",
            HomeTask.Return => "帶回船上",
            HomeTask.Aboard => "哨站的搬上船",
            HomeTask.Clean => "打掃",
            HomeTask.Wire => "幫新裝置接電",
            _ => "無",
        };

        /// <summary>The class an offer of this task gets (Support for the players' requests, Chore for tidying, Upkeep for the rest).</summary>
        public static WorkClass ClassOf(HomeTask task) => task switch
        {
            HomeTask.Deliver or HomeTask.FabHelp => WorkClass.Support,
            HomeTask.Tidy or HomeTask.Clean => WorkClass.Chore,
            _ => WorkClass.Upkeep,
        };

        /// <summary>The task a key's sub-key names (None: not a home task).</summary>
        public static HomeTask Of(WorkKey key) =>
            (key.Kind == WorkKind.Deliver || key.Kind == WorkKind.Restock) && key.Sub > 0 && System.Enum.IsDefined(typeof(HomeTask), key.Sub) ? (HomeTask)key.Sub : HomeTask.None;
    }
}
