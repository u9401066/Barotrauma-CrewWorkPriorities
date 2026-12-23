// 2.22.7 K1 (SPEC-2.22.7 §3.5, design C3/D8, §4.3; contract C0). Host only (a client never reads or writes), never in the save:
// ModConfigs/CrewWorkPriorities/campaigns/<save>_<seed hash>/consumption.xml. File IO only at the round start (App calls Load)
// and with the campaign's save after its end (Close; CampaignSave), never in a tick; an error is one [CWP 庫存] Problem line and the default rates.
// The folder's key: the save file's name (GameSession.DataPath, CampaignDataPath, SaveUtil.cs :18: SavePath, else LoadPath) and the
// first 8 hex digits of an FNV-1a hash of the campaign map's seed (Map.Seed, Map.cs :74), so two campaigns on one save name
// never share a history. Ref R91: Barotrauma v1.15.40.0 SaveUtil.DefaultSaveFolder (SaveUtil.cs :87), as BoardConsole.Dump uses it.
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
    /// read at the round start and written with the campaign's save after its end; missing or unreadable means the default rates.
    /// </summary>
    internal static partial class ConsumptionFile
    {
        /// <summary>The file is read and written: &lt;StockFixes persist&gt; (off in a cwp_board legacy round, D-7.12).</summary>
        internal static bool On => Fixes.StockPersist.On;

        /// <summary>
        /// 2.22.7 recheck 5 (r5b-2): the round end may write: persist was on when the round started (Load found the campaign's
        /// folder) and still is. Turned on mid-round it waits for the next round, so one round never replaces the history.
        /// </summary>
        internal static bool Active => loaded && On;

        /// <summary>This round's Load ran with persist on, as the host, and found the campaign's folder (r5b-2's latch).</summary>
        private static ref bool loaded => ref Mine.loaded;

        /// <summary>The smoothing of a rate per trip (A-7.1).</summary>
        private const float Alpha = 0.3f;
        /// <summary>
        /// A round shorter than this at sea (hours) teaches no rate and is no trip (a port-only round, a quick hop; 2.22.7 review
        /// experience-11: TripLedger uses the same line, so a quick hop never shortens the trip length either).
        /// </summary>
        internal const double MinHours = 0.1;
        /// <summary>The trip length is the mean of this many last trips.</summary>
        private const int TripsKept = 10;
        /// <summary>The file's version: 2 since 2.23.1 (a lasting stock's use counts only what never came back).</summary>
        private const int Version = 2;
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
        private static Dictionary<StockId, Entry> entries => Mine.entries;
        /// <summary>The last trips' hours (trips.jsonl), oldest first.</summary>
        private static List<double> trips => Mine.trips;
        /// <summary>The load and save's perf slot (§11: at most 20 ms, at the round start and end only).</summary>
        private static readonly Perf.Slot perf = Perf.Own("消耗紀錄");

        /// <summary>The last load and save went well (or there was nothing to read): the RESULT field persist_ok.</summary>
        internal static bool Ok { get => Mine.Ok; private set => Mine.Ok = value; }

        /// <summary>
        /// 2.22.7 review (ledger-6): consumption.xml was there but could not be read this round: the round end does not write it
        /// (it would replace the campaign's whole history with this round's), it waits for a round that reads it.
        /// </summary>
        private static ref bool loadFailed => ref Mine.loadFailed;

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
            return HostFiles.Path("campaigns", $"{name}_{Fnv(seed):x8}"); // 2.22.10 (V9, CWP123)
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
            loadFailed = false;
            loaded = false;
            if (!On || !Config.IsAuthority) { return; }
            string folder = Folder();
            if (folder == null) { return; }
            loaded = true;
            long started = Perf.Begin();
            string path = Path.Combine(folder, FileName);
            try
            {
                try { if (File.Exists(path)) { Read(XDocument.Load(path).Root); } }
                catch (Exception e)
                {
                    Ok = false;
                    loadFailed = true;
                    entries.Clear();
                    Log.Problem(LogArea.Logistics, $"[CWP 庫存] 讀不到消耗紀錄（campaigns/{Path.GetFileName(folder)}/{FileName}）：用預設用量，這回合結束不覆寫它（{e.Message}）");
                }
                // The trips are their own file: an error there loses only the trip length (the rates stay).
                try { ReadTrips(Path.Combine(folder, TripLedger.FileName)); }
                catch (Exception e)
                {
                    Ok = false;
                    trips.Clear();
                    Log.Problem(LogArea.Logistics, $"[CWP 庫存] 讀不到航程紀錄（campaigns/{Path.GetFileName(folder)}/{TripLedger.FileName}）：用預設航程（{e.Message}）");
                }
            }
            finally { Perf.End(perf, started); }
        }

        /// <summary>The file's stocks.</summary>
        private static void Read(XElement root)
        {
            if (root == null) { return; }
            double version = Number(root, "version", 1.0);
            foreach (var e in root.Elements("Stock"))
            {
                if (!Enum.TryParse((string)e.Attribute("kind") ?? "", out StockKind kind)) { continue; }
                // Version 1 (until 2.23.0) counted every suit put down as used up: that history is wrong, it starts again.
                if (version < Version && StockRules.Lasting(kind)) { continue; }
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
                if (double.TryParse(line.Substring(from, to - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double h)) { NoteTrip(h); }
            }
        }

        /// <summary>A trip's hours joins the last ones (TripLedger, after it wrote its line).</summary>
        internal static void NoteTrip(double hours)
        {
            if (double.IsNaN(hours) || hours < MinHours) { return; }
            trips.Add(hours);
            if (trips.Count > TripsKept) { trips.RemoveAt(0); }
        }

        /// <summary>
        /// Round end (App, host only): this round's use at sea, for the campaign's next save (<see cref="CampaignSave"/>); a
        /// round of less than 6 minutes at sea changes nothing.
        /// </summary>
        internal static void Close()
        {
            if (!Active || !Config.IsAuthority || !StockLedger.On) { return; }
            double hours = StockLedger.SeaHours;
            if (hours < MinHours) { return; }
            string folder = Folder();
            if (folder == null) { return; }
            if (loadFailed)
            {
                Ok = false;
                Log.Problem(LogArea.Logistics, $"[CWP 庫存] 消耗紀錄這回合開頭讀不到，沒有覆寫（campaigns/{Path.GetFileName(folder)}/{FileName}）：這回合的用量沒記到");
                return;
            }
            var round = new List<(StockId Id, float Calm, float Incident)>();
            foreach (var row in StockLedger.All)
            {
                if (row.Persist && Kept(row.Id)) { round.Add((row.Id, row.UsedCalm, row.UsedIncident)); }
            }
            CampaignSave.OnSave(() => Save(folder, round, hours));
        }

        /// <summary>The campaign was saved: the round's use joins each stock's history (the rate smoothed per trip, α 0.3) and the file is written.</summary>
        private static void Save(string folder, List<(StockId Id, float Calm, float Incident)> round, double hours)
        {
            long started = Perf.Begin();
            string path = Path.Combine(folder, FileName);
            try
            {
                foreach (var (id, calm, incident) in round)
                {
                    if (!entries.TryGetValue(id, out var e)) { entries[id] = e = new Entry(); }
                    double used = calm + incident;
                    e.Hours += hours;
                    e.Used += used;
                    e.Calm += calm;
                    e.Incident += incident;
                    e.Rate = StockMath.Smoothed(e.Rate, (float)(used / hours), Alpha);
                }
                Directory.CreateDirectory(folder);
                WriteWhole(path, Write().ToString());
                Ok = true;
            }
            catch (Exception e)
            {
                Ok = false;
                Log.Problem(LogArea.Logistics, $"[CWP 庫存] 寫不出消耗紀錄（campaigns/{Path.GetFileName(folder)}/{FileName}）：這回合的用量沒記到（{e.Message}）");
            }
            finally { Perf.End(perf, started); }
        }

        /// <summary>
        /// 2.22.7 review (ledger-6): writes a whole file so a crash never leaves half of it: the text goes to "&lt;file&gt;.tmp" first,
        /// then replaces the file (File.Replace; a new file: File.Move).
        /// </summary>
        internal static void WriteWhole(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) { File.Replace(tmp, path, null); }
            else { File.Move(tmp, path); }
        }

        /// <summary>The file's document (sorted by key, invariant numbers).</summary>
        private static XDocument Write()
        {
            var root = new XElement("Consumption", new XAttribute("version", Version));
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
