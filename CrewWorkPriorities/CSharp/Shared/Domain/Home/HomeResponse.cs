// 2.23.0 K2 (SPEC-2.23.0 §2, §6; docs/design/2.23-STATION.md). Pure: plain values only.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What an answer at home is about, in the order the crew should take them (a lower number first).</summary>
    internal enum HomeRow : byte
    {
        /// <summary>Not in the table: a player's request, a watch, a chore of the bot's own pockets.</summary>
        None = 0,
        /// <summary>Someone dies soon without help.</summary>
        LifeNow = 1,
        /// <summary>Hostiles in the station or the sub.</summary>
        Intruders = 2,
        /// <summary>A fire.</summary>
        Fire = 3,
        /// <summary>A breach, a flood, a door that keeps water out.</summary>
        Breach = 4,
        /// <summary>The reactor and the air to breathe.</summary>
        ReactorAir = 5,
        /// <summary>Power to what matters.</summary>
        Power = 6,
        /// <summary>The wounded who can wait.</summary>
        WoundedWait = 7,
        /// <summary>Pest nests in the vents.</summary>
        Nests = 8,
        /// <summary>Broken or worn devices.</summary>
        Devices = 9,
        /// <summary>Stock and fuel for later.</summary>
        Stock = 10,
        /// <summary>Dirt.</summary>
        Dirt = 11,
        /// <summary>Empties and tidying up.</summary>
        Tidying = 12,
    }

    /// <summary>
    /// 應變順序 (2.23.0): the order of answers at home, as one table. It is the documented expectation the invariant check
    /// (App/Outcomes, &lt;HomeFixes responseorder&gt;) holds the work board against; it decides nothing: the board prices in
    /// lives, and there is no second arbiter.
    /// </summary>
    internal static class HomeResponse
    {
        /// <summary>Seconds a higher row may wait while a free, able bot works on a lower one.</summary>
        public const double StarveLimit = 30.0;

        /// <summary>The rows in order, with their words.</summary>
        public static readonly IReadOnlyList<(HomeRow Row, string Words)> Table = new[]
        {
            (HomeRow.LifeNow, "快沒命的人"),
            (HomeRow.Intruders, "入侵者"),
            (HomeRow.Fire, "火"),
            (HomeRow.Breach, "破洞和進水"),
            (HomeRow.ReactorAir, "反應爐和氧氣"),
            (HomeRow.Power, "電力"),
            (HomeRow.WoundedWait, "可以等的傷患"),
            (HomeRow.Nests, "巢穴"),
            (HomeRow.Devices, "故障的裝置"),
            (HomeRow.Stock, "庫存和燃料"),
            (HomeRow.Dirt, "髒污"),
            (HomeRow.Tidying, "空罐和收拾"),
        };

        /// <summary>The row's words ("" for none).</summary>
        public static string Words(HomeRow row)
        {
            foreach (var r in Table) { if (r.Row == row) { return r.Words; } }
            return "";
        }

        /// <summary>
        /// The order is broken: <paramref name="waiting"/> has waited longer than <see cref="StarveLimit"/> while someone who
        /// could do it works on the lower <paramref name="worked"/>. Rows out of the table never break it.
        /// </summary>
        public static bool Inverted(HomeRow worked, HomeRow waiting, double waited) =>
            worked != HomeRow.None && waiting != HomeRow.None && worked > waiting && waited > StarveLimit;
    }
}
