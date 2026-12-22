// 2.22.7 K1 (SPEC-2.22.7 §3.5, design C3/D8, §4.3; contract C0). Host only, never in the save: trips.jsonl beside
// consumption.xml (ConsumptionFile.Folder), one line per round at sea, pruned to <StockFixes keeptrips> lines once it holds
// 20 more. The places are the campaign map's current and selected locations (Map.CurrentLocation / SelectedLocation, what
// GameSession.StartLocation / EndLocation read in a campaign, GameSession.cs :152-178, Ref R92); "incidents by kind" are the ship-mode
// episodes the ledger watched (a calm mode left for Alert, Combat, Flooding or Abandon; APPROX, counted once a second).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 航程帳 (2.22.7 §3.5, &lt;StockFixes persist&gt;): one JSON line per round at sea (times, places, hours, units used per
    /// stock, incidents by kind, salvage by role, advice count), made at the round end, written with the campaign's save.
    /// </summary>
    internal static class TripLedger
    {
        /// <summary>The file's name (beside consumption.xml).</summary>
        internal const string FileName = "trips.jsonl";
        /// <summary>The file is pruned once it holds this many lines more than keeptrips.</summary>
        private const int Slack = 20;
        /// <summary>A round shorter than this at sea (hours) writes no line (2.22.7 review experience-11: the rates' own line).</summary>
        private const double MinHours = ConsumptionFile.MinHours;

        /// <summary>Round end (App, after the round report): the round's line, for the campaign's next save (<see cref="CampaignSave"/>).</summary>
        internal static void Close()
        {
            if (!ConsumptionFile.Active || !StockLedger.On || !Config.IsAuthority) { return; }
            double hours = StockLedger.SeaHours;
            if (hours < MinHours) { return; }
            string folder = ConsumptionFile.Folder();
            if (folder == null) { return; }
            string line = Line(hours);
            CampaignSave.OnSave(() => Append(folder, line, hours));
        }

        /// <summary>The campaign was saved: appends the line, prunes the file.</summary>
        private static void Append(string folder, string line, double hours)
        {
            string path = Path.Combine(folder, FileName);
            try
            {
                Directory.CreateDirectory(folder);
                File.AppendAllText(path, line + "\n", new UTF8Encoding(false));
                Prune(path, (int)Math.Round(Fixes.KeepTrips.Value));
                ConsumptionFile.NoteTrip(hours);
            }
            catch (Exception e)
            {
                Log.Problem(LogArea.Logistics, $"[CWP 庫存] 寫不出航程帳（campaigns/{Path.GetFileName(folder)}/{FileName}）：{e.Message}");
            }
        }

        /// <summary>The round's line (hand-written JSON, invariant numbers).</summary>
        private static string Line(double hours)
        {
            var sb = new StringBuilder("{");
            double now = Timing.TotalTime;
            sb.Append("\"start\":").Append(Num(double.IsNaN(StockLedger.RoundFrom) ? 0 : StockLedger.RoundFrom));
            sb.Append(",\"end\":").Append(Num(now));
            sb.Append(",\"date\":").Append(Str(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
            Places(out string from, out string to);
            sb.Append(",\"from\":").Append(Str(from)).Append(",\"to\":").Append(Str(to));
            sb.Append(",\"hours\":").Append(Num(hours));
            sb.Append(",\"used\":{");
            bool first = true;
            foreach (var row in StockLedger.All)
            {
                float used = row.UsedCalm + row.UsedIncident;
                if (!row.Persist || used <= 0f) { continue; }
                sb.Append(first ? "" : ",").Append(Str(row.Id.ToString())).Append(':').Append(Num(used));
                first = false;
            }
            sb.Append("},\"incidents\":{");
            first = true;
            foreach (ShipModeState mode in new[] { ShipModeState.Alert, ShipModeState.Combat, ShipModeState.Flooding, ShipModeState.Abandon })
            {
                int n = StockLedger.Episodes(mode);
                if (n <= 0) { continue; }
                sb.Append(first ? "" : ",").Append(Str(mode.ToString().ToLowerInvariant())).Append(':').Append(n);
                first = false;
            }
            sb.Append("},\"salvage\":{");
            first = true;
            foreach (var pair in StockLedger.SalvagedByRole)
            {
                sb.Append(first ? "" : ",").Append(Str(pair.Key)).Append(':').Append(pair.Value);
                first = false;
            }
            sb.Append("},\"advise\":").Append(StockLedger.Result().Advise);
            return sb.Append('}').ToString();
        }

        /// <summary>Where the round started and was headed (the campaign map's current and selected locations; "" unknown).</summary>
        private static void Places(out string from, out string to)
        {
            from = to = "";
            try
            {
                var map = GameMain.GameSession?.Campaign?.Map;
                from = map?.CurrentLocation?.DisplayName?.Value ?? "";
                to = map?.SelectedLocation?.DisplayName?.Value ?? "";
            }
            catch (Exception) { from = to = ""; }
        }

        /// <summary>Keeps the last <paramref name="keep"/> lines once the file holds <see cref="Slack"/> more.</summary>
        private static void Prune(string path, int keep)
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length <= keep + Slack) { return; }
            var kept = new List<string>(keep);
            for (int i = lines.Length - keep; i < lines.Length; i++)
            {
                if (lines[i].Length > 0) { kept.Add(lines[i]); }
            }
            ConsumptionFile.WriteWhole(path, string.Join("\n", kept) + "\n");
        }

        /// <summary>A number in JSON (invariant, at most 3 decimals).</summary>
        private static string Num(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "0" : v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>A string in JSON (quotes, backslashes and control characters escaped).</summary>
        private static string Str(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char ch in s ?? "")
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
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
