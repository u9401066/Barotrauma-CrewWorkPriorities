// 2.22.7 K1 (SPEC-2.22.7 §3.5, design C3/D8, §4.3; contract C0). Host only (a client never reads or writes), never in the save:
// ModConfigs/CrewWorkPriorities/campaigns/<save>_<seed hash>/consumption.xml. File IO only at the round start and end (App
// calls Load and Save there), never in a tick; an error is one [CWP 庫存] Problem line and the default rates.
// The folder's key: the save file's name (GameSession.DataPath, CampaignDataPath, ds 186217: SavePath, else LoadPath) and the
// first 8 hex digits of an FNV-1a hash of the campaign map's seed (Map.Seed, ds 155510), so two campaigns on one save name
// never share a history. Ref: Barotrauma v1.15.40.0 SaveUtil.DefaultSaveFolder (ds 186276), as BoardConsole.Dump uses it.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 消耗紀錄 (2.22.7 §3.5, &lt;StockFixes persist&gt;): units used per hour at sea per stock, smoothed per trip (APPROX A-7.1),
    /// read at the round start and written at its end; missing or unreadable means the default rates.
    /// </summary>
    internal static class ConsumptionFile
    {
        /// <summary>The file is read and written: &lt;StockFixes persist&gt; (off in a cwp_board legacy round, D-7.12).</summary>
        internal static bool On => Fixes.StockPersist.On;

        /// <summary>The smoothing of a rate per trip (A-7.1).</summary>
        private const float Alpha = 0.3f;
        /// <summary>A round shorter than this at sea (hours) teaches no rate (a port-only round, a quick hop).</summary>
        private const double MinHours = 0.1;
        /// <summary>The trip length is the mean of this many last trips.</summary>
        private const int TripsKept = 10;
        /// <summary>The file's name.</summary>
        private const string FileName = "consumption.xml";

        /// <summary>One stock's history.</summary>
        private sealed class Entry
        {
            /// <summary>Hours at sea counted for it.</summary>
            public double Hours;
            /// <summary>Units used over those hours (calm and incident).</summary>
            public double Used;
            /// <summary>Units used in calm modes.</summary>
            public double Calm;
            /// <summary>Units used in incident modes.</summary>
            public double Incident;
            /// <summary>The smoothed rate (units per hour; NaN: none yet).</summary>
            public float Rate = float.NaN;
        }

        /// <summary>The histories by stock (only the sub's own stocks, scope 0: no allocation when the count asks a rate).</summary>
        private static readonly Dictionary<StockId, Entry> entries = new Dictionary<StockId, Entry>();
        /// <summary>The last trips' hours (trips.jsonl), oldest first.</summary>
        private static readonly List<double> trips = new List<double>();
        /// <summary>The load and save's perf slot (§11: at most 20 ms, at the round start and end only).</summary>
        private static readonly Perf.Slot perf = Perf.Own("消耗紀錄");

        /// <summary>The last load and save went well (or there was nothing to read): the RESULT field persist_ok.</summary>
        internal static bool Ok { get; private set; } = true;

        /// <summary>
        /// The campaign's folder (null: no campaign, or no save path): campaigns/&lt;save name&gt;_&lt;seed hash&gt; under
        /// ModConfigs/CrewWorkPriorities.
        /// </summary>
        internal static string Folder()
        {
            var session = GameMain.GameSession;
            if (session?.Campaign == null) { return null; }
            var data = session.DataPath;
            string save = !string.IsNullOrEmpty(data.SavePath) ? data.SavePath : data.LoadPath;
            if (string.IsNullOrEmpty(save)) { return null; }
            string name = Sanitize(Path.GetFileNameWithoutExtension(save));
            string seed = session.Campaign.Map?.Seed ?? "";
            return Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", "CrewWorkPriorities", "campaigns", $"{name}_{Fnv(seed):x8}");
        }

        /// <summary>A file name part: letters, digits, '-' and '_' kept, anything else '_' (at most 48 characters).</summary>
        private static string Sanitize(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s ?? "")
            {
                sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
                if (sb.Length >= 48) { break; }
            }
            return sb.Length == 0 ? "campaign" : sb.ToString();
        }

        /// <summary>FNV-1a over the string's characters (stable across processes, unlike string.GetHashCode).</summary>
        private static uint Fnv(string s)
        {
            uint hash = 2166136261;
            foreach (char ch in s)
            {
                hash ^= ch;
                hash *= 16777619;
            }
            return hash;
        }

        /// <summary>A stock has a history: the sub's own (scope 0), not a turret's or a storage zone's.</summary>
        private static bool Kept(StockId id) => id.Scope == 0 && !id.IsEmpty && id.Kind != StockKind.TurretAmmo && id.Kind != StockKind.Storage;

        /// <summary>Round start (App, host only): reads the campaign's rates and the last trips' hours; an error: default rates and one Problem line.</summary>
        internal static void Load()
        {
            entries.Clear();
            trips.Clear();
            Ok = true;
            if (!On || !Config.IsAuthority) { return; }
            string folder = Folder();
            if (folder == null) { return; }
            long started = Perf.Begin();
            string path = Path.Combine(folder, FileName);
            try
            {
                if (File.Exists(path)) { Read(XDocument.Load(path).Root); }
                ReadTrips(Path.Combine(folder, TripLedger.FileName));
            }
            catch (Exception e)
            {
                Ok = false;
                entries.Clear();
                trips.Clear();
                Log.Problem(LogArea.Logistics, $"[CWP 庫存] 讀不到消耗紀錄（campaigns/{Path.GetFileName(folder)}/{FileName}）：用預設用量（{e.Message}）");
            }
            finally { Perf.End(perf, started); }
        }

        /// <summary>The file's stocks.</summary>
        private static void Read(XElement root)
        {
            if (root == null) { return; }
            foreach (var e in root.Elements("Stock"))
            {
                if (!Enum.TryParse((string)e.Attribute("kind") ?? "", out StockKind kind)) { continue; }
                string variant = (string)e.Attribute("variant") ?? "";
                var id = new StockId(kind, 0, variant.Length > 0 ? variant : null);
                if (!Kept(id)) { continue; }
                entries[id] = new Entry
                {
                    Hours = Number(e, "hours"),
                    Used = Number(e, "used"),
                    Calm = Number(e, "calm"),
                    Incident = Number(e, "incident"),
                    Rate = (float)Number(e, "rate", double.NaN),
                };
            }
        }

        /// <summary>An attribute as a number (invariant culture; <paramref name="fallback"/> when missing or not a finite number).</summary>
        private static double Number(XElement e, string name, double fallback = 0.0) =>
            double.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 ? v : fallback;

        /// <summary>The last trips' hours from trips.jsonl (the "hours" field of each line).</summary>
        private static void ReadTrips(string path)
        {
            if (!File.Exists(path)) { return; }
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int at = line.IndexOf("\"hours\":", StringComparison.Ordinal);
                if (at < 0) { continue; }
                int from = at + 8, to = from;
                while (to < line.Length && (char.IsDigit(line[to]) || line[to] == '.' || line[to] == '-' || line[to] == 'E' || line[to] == 'e' || line[to] == '+')) { to++; }
                if (double.TryParse(line.Substring(from, to - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double h) && h > 0) { NoteTrip(h); }
            }
        }

        /// <summary>A trip's hours joins the last ones (TripLedger, after it wrote its line).</summary>
        internal static void NoteTrip(double hours)
        {
            if (hours <= 0 || double.IsNaN(hours)) { return; }
            trips.Add(hours);
            if (trips.Count > TripsKept) { trips.RemoveAt(0); }
        }

        /// <summary>
        /// Round end (App, host only, after TripLedger.Close): this round's use at sea joins each stock's history (the rate smoothed
        /// per trip, α 0.3) and the file is written; a round of less than 6 minutes at sea changes nothing.
        /// </summary>
        internal static void Save()
        {
            if (!On || !Config.IsAuthority || !StockLedger.On) { return; }
            double hours = StockLedger.SeaHours;
            if (hours < MinHours) { return; }
            string folder = Folder();
            if (folder == null) { return; }
            long started = Perf.Begin();
            string path = Path.Combine(folder, FileName);
            try
            {
                foreach (var row in StockLedger.All)
                {
                    if (!row.Persist || !Kept(row.Id)) { continue; }
                    if (!entries.TryGetValue(row.Id, out var e)) { entries[row.Id] = e = new Entry(); }
                    double used = row.UsedCalm + row.UsedIncident;
                    e.Hours += hours;
                    e.Used += used;
                    e.Calm += row.UsedCalm;
                    e.Incident += row.UsedIncident;
                    e.Rate = StockMath.Smoothed(e.Rate, (float)(used / hours), Alpha);
                }
                Directory.CreateDirectory(folder);
                File.WriteAllText(path, Write().ToString(), new UTF8Encoding(false));
                Ok = true;
            }
            catch (Exception e)
            {
                Ok = false;
                Log.Problem(LogArea.Logistics, $"[CWP 庫存] 寫不出消耗紀錄（campaigns/{Path.GetFileName(folder)}/{FileName}）：這回合的用量沒記到（{e.Message}）");
            }
            finally { Perf.End(perf, started); }
        }

        /// <summary>The file's document (sorted by key, invariant numbers).</summary>
        private static XDocument Write()
        {
            var root = new XElement("Consumption", new XAttribute("version", "1"));
            var ids = new List<StockId>(entries.Keys);
            ids.Sort(CompareIds);
            foreach (var id in ids)
            {
                var e = entries[id];
                root.Add(new XElement("Stock",
                    new XAttribute("kind", id.Kind.ToString()),
                    new XAttribute("variant", id.Variant ?? ""),
                    new XAttribute("hours", e.Hours.ToString("0.###", CultureInfo.InvariantCulture)),
                    new XAttribute("used", e.Used.ToString("0.###", CultureInfo.InvariantCulture)),
                    new XAttribute("calm", e.Calm.ToString("0.###", CultureInfo.InvariantCulture)),
                    new XAttribute("incident", e.Incident.ToString("0.###", CultureInfo.InvariantCulture)),
                    new XAttribute("rate", float.IsNaN(e.Rate) ? "" : e.Rate.ToString("0.####", CultureInfo.InvariantCulture))));
            }
            return new XDocument(root);
        }

        /// <summary>The file's order: by kind, then variant.</summary>
        private static int CompareIds(StockId a, StockId b)
        {
            int k = a.Kind.CompareTo(b.Kind);
            return k != 0 ? k : string.CompareOrdinal(a.Variant, b.Variant);
        }

        /// <summary>A stock's rate in units per hour at sea (NaN: no history: the row's default rate, StockRules.DefaultRate).</summary>
        internal static float Rate(StockId id) => On && entries.TryGetValue(id, out var e) ? e.Rate : float.NaN;

        /// <summary>The mean length of the last trips in hours (NaN: none: &lt;StockFixes triphours&gt;).</summary>
        internal static float TripHours()
        {
            if (!On || trips.Count == 0) { return float.NaN; }
            double sum = 0;
            foreach (double h in trips) { sum += h; }
            return (float)(sum / trips.Count);
        }
    }
}
