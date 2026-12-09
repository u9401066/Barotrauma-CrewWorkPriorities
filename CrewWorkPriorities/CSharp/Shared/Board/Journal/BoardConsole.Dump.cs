using Barotrauma;
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_board dump: the board's snapshot as JSON in ModConfigs/CrewWorkPriorities (the folder of the blood types).</summary>
    internal static partial class BoardConsole
    {
        /// <summary>Writes the snapshot and returns where.</summary>
        private static string Dump()
        {
            string folder = Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", "CrewWorkPriorities");
            string path = Path.Combine(folder, $"boarddump_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.json");
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(path, Json(WorkBoard.Snapshot()), new UTF8Encoding(false));
                return $"{Tag}已寫到 {path}";
            }
            catch (Exception e) { return $"{Tag}寫不出來（{path}）：{e.Message}"; }
        }

        /// <summary>The snapshot as JSON (hand-written: plain values only).</summary>
        private static string Json(BoardSnapshot s)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"now\": ").Append(Num(s.Now)).Append(",\n  \"strength\": ").Append(Num(s.Strength));
            sb.Append(",\n  \"mode\": ").Append(Str(WorkBoard.ModeLine()));
            sb.Append(",\n  \"offers\": [");
            for (int i = 0; i < s.Offers.Count; i++)
            {
                var o = s.Offers[i];
                sb.Append(i == 0 ? "\n    " : ",\n    ").Append($"{{\"key\": {Str(o.Key.ToString())}, \"label\": {Str(o.Label)}, \"class\": {Str(o.Class.ToString())}, " +
                    $"\"value\": {Num(o.Value)}, \"clock\": {Num(o.Clock)}, \"site\": {o.SiteHull}, \"hands\": {o.MaxHands}, \"needs\": {Str(o.Needs.ToString())}, " +
                    $"\"pinnedTo\": {o.PinnedTo}, \"source\": {Str(o.Source)}}}");
            }
            sb.Append("\n  ],\n  \"members\": [");
            for (int i = 0; i < s.Members.Count; i++)
            {
                var m = s.Members[i];
                sb.Append(i == 0 ? "\n    " : ",\n    ").Append($"{{\"id\": {m.Id}, \"name\": {Str(Journal.NameOf(m.Id))}, \"player\": {(m.IsPlayer ? "true" : "false")}, " +
                    $"\"hull\": {m.HullId}, \"fitness\": {Str(m.Fitness.ToString())}, \"avail\": {Str(m.Avail.ToString())}, \"doing\": {Str(m.Doing.ToString())}, \"trait\": {Str(m.Trait)}}}");
            }
            sb.Append("\n  ],\n  \"leases\": [");
            for (int i = 0; i < s.Leases.Count; i++)
            {
                var l = s.Leases[i];
                sb.Append(i == 0 ? "\n    " : ",\n    ").Append($"{{\"key\": {Str(l.Key.ToString())}, \"member\": {l.MemberId}, \"name\": {Str(Journal.NameOf(l.MemberId))}, " +
                    $"\"class\": {Str(l.Class.ToString())}, \"hold\": {Str(l.Hold.ToString())}, \"state\": {Str(l.State.ToString())}, \"grantedAt\": {Num(l.GrantedAt)}, " +
                    $"\"lastBeat\": {Num(l.LastBeat)}, \"worth\": {Num(l.Worth)}, \"tetherHull\": {l.TetherHull}, \"leash\": {Num(l.Leash)}}}");
            }
            sb.Append("\n  ],\n  \"bids\": [");
            for (int i = 0; i < s.Bids.Count; i++)
            {
                var b = s.Bids[i];
                sb.Append(i == 0 ? "\n    " : ",\n    ").Append($"{{\"member\": {b.MemberId}, \"key\": {Str(b.Key.ToString())}, \"slot\": {b.Slot}, \"neutral\": {Num(b.Neutral)}, " +
                    $"\"personal\": {Num(b.Personal)}, \"declined\": {(b.Declined ? "true" : "false")}, \"volunteer\": {(b.Volunteer ? "true" : "false")}, \"reason\": {Str(b.Reason)}}}");
            }
            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>A JSON number (infinity and NaN as null).</summary>
        private static string Num(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>A JSON string.</summary>
        private static string Str(string text)
        {
            var sb = new StringBuilder("\"");
            foreach (char ch in text ?? "")
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < ' ') { sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture)); }
                        else { sb.Append(ch); }
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
