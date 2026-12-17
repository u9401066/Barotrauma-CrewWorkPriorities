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
        /// <summary>Carry the sub's surplus over to the station (P4, D6; kind Restock).</summary>
        Surplus,
        /// <summary>Top up the station's spares for its machines (P4, C9; kind Restock).</summary>
        Spares,
        /// <summary>Put a station item back in its storage home (P4; kind Restock, chore class).</summary>
        Tidy,
        /// <summary>Bring the sub's things left in the station back aboard (P4; kind Restock).</summary>
        Return,
    }

    /// <summary>The fixed facts of each home task: its word, its label and the class its offers get.</summary>
    internal static class HomeTasks
    {
        /// <summary>The console word of a task ("deliver", "craft", ...).</summary>
        public static string Id(HomeTask task) => task.ToString().ToLowerInvariant();

        /// <summary>The task's name in the console, the journal and the docked summary (Traditional Chinese).</summary>
        public static string Label(HomeTask task) => task switch
        {
            HomeTask.Deliver => "送給玩家",
            HomeTask.FabHelp => "送料到加工台",
            HomeTask.Stock => "補庫存",
            HomeTask.Craft => "製作補庫存",
            HomeTask.Decon => "拆解箱",
            HomeTask.Surplus => "多的搬去哨站",
            HomeTask.Spares => "補哨站備品",
            HomeTask.Tidy => "哨站收納",
            HomeTask.Return => "帶回船上",
            _ => "無",
        };

        /// <summary>The class an offer of this task gets (Support for the players' requests, Chore for tidying, Upkeep for the rest).</summary>
        public static WorkClass ClassOf(HomeTask task) => task switch
        {
            HomeTask.Deliver or HomeTask.FabHelp => WorkClass.Support,
            HomeTask.Tidy => WorkClass.Chore,
            _ => WorkClass.Upkeep,
        };

        /// <summary>The board kind that carries the task (Deliver for the players' requests, Restock for the rest).</summary>
        public static WorkKind KindOf(HomeTask task) => task is HomeTask.Deliver or HomeTask.FabHelp ? WorkKind.Deliver : WorkKind.Restock;

        /// <summary>The task a key's sub-key names (None: not a home task).</summary>
        public static HomeTask Of(WorkKey key) =>
            (key.Kind == WorkKind.Deliver || key.Kind == WorkKind.Restock) && key.Sub > 0 && System.Enum.IsDefined(typeof(HomeTask), key.Sub) ? (HomeTask)key.Sub : HomeTask.None;
    }
}
