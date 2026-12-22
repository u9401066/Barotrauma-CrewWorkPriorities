// 2.23.0 K5 (SPEC-2.23.0 §5): whether the crew may wire a device, on plain facts that Logistics/PowerWiring reads from the game.
// The grid sum is asked only by PowerWiring.Headroom, which the merge points at StationPower.
// Pure: BCL only.
namespace CrewWorkPriorities
{
    /// <summary>Why a device isn't wired by the crew (None: it may be): the first gate of <see cref="WireRules.Judge"/>. Append only.</summary>
    internal enum WireMiss : byte
    {
        /// <summary>It may be wired.</summary>
        None = 0,
        /// <summary>Not a device with a power connection, or not one that stands in our own station.</summary>
        NotOurs,
        /// <summary>It has a wire already, connected or loose in its panel: never touched.</summary>
        HasWire,
        /// <summary>The panel is locked, or the server doesn't allow rewiring.</summary>
        Locked,
        /// <summary>Broken or not fixed in place.</summary>
        NotReady,
        /// <summary>A battery (power in and power out) or a reactor: how it is wired is the player's decision.</summary>
        PlayersChoice,
        /// <summary>No junction box of the station near enough with a free place on a live grid.</summary>
        NoBox,
        /// <summary>The grid's supply can't be told (it comes through a relay or a battery).</summary>
        Unknown,
        /// <summary>The grid would be overloaded.</summary>
        Overload,
        /// <summary>Nobody has the skill the panels ask for.</summary>
        Skill,
        /// <summary>No wire, or no tool the panel asks for, in the station.</summary>
        NoParts,
    }

    /// <summary>The plain facts of one device and the box it would go to.</summary>
    internal readonly struct WireFacts
    {
        /// <summary>A device with a power connection standing in our own station.</summary>
        public readonly bool Ours;
        /// <summary>Any wire on or in its panel.</summary>
        public readonly bool Wired;
        /// <summary>Its panel is locked, or rewiring isn't allowed.</summary>
        public readonly bool Locked;
        /// <summary>Whole and fixed in place.</summary>
        public readonly bool Ready;
        /// <summary>A battery or a reactor.</summary>
        public readonly bool Special;

        /// <summary>Builds the facts.</summary>
        public WireFacts(bool ours, bool wired, bool locked, bool ready, bool special)
        {
            Ours = ours;
            Wired = wired;
            Locked = locked;
            Ready = ready;
            Special = special;
        }
    }

    /// <summary>The rules of wiring a new device (2.23.0).</summary>
    internal static class WireRules
    {
        /// <summary>The device's own gates, in order.</summary>
        public static WireMiss Judge(in WireFacts f)
        {
            if (!f.Ours) { return WireMiss.NotOurs; }
            if (f.Wired) { return WireMiss.HasWire; }
            if (f.Locked) { return WireMiss.Locked; }
            if (!f.Ready) { return WireMiss.NotReady; }
            return f.Special ? WireMiss.PlayersChoice : WireMiss.None;
        }

        /// <summary>
        /// The grid's gate for a device that draws <paramref name="need"/>: the sources' most (<paramref name="supply"/>)
        /// must cover the load now (recharging included, so on the safe side) and the device. NaN: the supply isn't known.
        /// </summary>
        public static WireMiss Grid(float supply, float load, float need)
        {
            if (float.IsNaN(supply)) { return WireMiss.Unknown; }
            return Spare(supply, load) < need ? WireMiss.Overload : WireMiss.None;
        }

        /// <summary>What the grid has left (kW; never below 0).</summary>
        public static float Spare(float supply, float load) => System.Math.Max(0f, supply - System.Math.Max(0f, load));

        /// <summary>The reason in console words (Traditional Chinese).</summary>
        public static string Words(WireMiss why) => why switch
        {
            WireMiss.None => "可以接",
            WireMiss.NotOurs => "不是我們哨站裡要接電的裝置",
            WireMiss.HasWire => "已經有電線了，不動別人接的線",
            WireMiss.Locked => "面板鎖著，或伺服器不准改線",
            WireMiss.NotReady => "壞了，或還沒固定好",
            WireMiss.PlayersChoice => "電池和反應爐怎麼接要你決定",
            WireMiss.NoBox => "附近沒有接著電、還有空位的接線盒",
            WireMiss.Unknown => "電是從繼電器或電池來的，算不出還剩多少",
            WireMiss.Overload => "接上去會超載",
            WireMiss.Skill => "沒有人的電氣技能夠",
            _ => "哨站裡沒有電線或螺絲起子",
        };
    }
}
