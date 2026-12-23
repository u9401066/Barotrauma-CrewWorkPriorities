// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §8). The solve recorder for the replay tool (tools/replay, inspect.ps1 replay): with
// <BoardFixes record> on (default off; cwp_board record on|off), one JSON line per solve to
// ModConfigs/CrewWorkPriorities/board/record_<yyyyMMdd_HHmmss>.jsonl: the primitives of the solve (offers with their stake,
// rows, leases, the decline clocks, the keys in their holder's grace, every feasible cell's appraisal; Rest cells only the
// best three per offer), the grants and the dead letters. Not the computed values: the replay computes them again with
// the mod's own Domain code. 20 MB per round at most.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The board's solve recorder (2.22.2 §8).</summary>
    internal static partial class WorkBoard
    {
        /// <summary>The most bytes written per round.</summary>
        private const long RecordCap = 20L * 1024 * 1024;
        /// <summary>Rest-layer cells kept per offer (the best by total).</summary>
        private const int RecordRestCells = 3;

        /// <summary>The round's record file (null: none yet).</summary>
        private static ref string recordPath => ref Mine.recordPath;
        /// <summary>Bytes written this round.</summary>
        private static ref long recordBytes => ref Mine.recordBytes;
        /// <summary>The recorder stopped this round (the cap, or a write failed).</summary>
        private static ref bool recordStopped => ref Mine.recordStopped;
        /// <summary>Solves recorded this round.</summary>
        internal static int Recorded { get => Mine.Recorded; private set => Mine.Recorded = value; }
        /// <summary>The decline clocks as they were before the solve (the replay starts from them).</summary>
        private static Dictionary<WorkKey, double> declinedBefore => Mine.declinedBefore;
        /// <summary>One offer's Rest cells by total (reused).</summary>
        private static readonly List<(int Bot, CellTerms Cell)> restCells = new List<(int, CellTerms)>();
        /// <summary>The line being written (reused).</summary>
        private static StringBuilder recordLine => Mine.recordLine;

        /// <summary>Before the solve: no key in grace yet; the decline clocks it starts from (only while recording).</summary>
        private static void BeforeSolve()
        {
            declinedBefore.Clear();
            graceKeys.Clear();
            if (!Fixes.Record.On || recordStopped) { return; }
            foreach (var pair in declinedSince) { declinedBefore[pair.Key] = pair.Value; }
        }

        /// <summary>Turns the recorder on or off from the console; returns the line to print.</summary>
        internal static string SetRecording(bool on)
        {
            Fixes.Record.Value = on;
            if (on) { recordStopped = false; }
            return on ? $"錄製求解：開（{RecordFolder()}）" : $"錄製求解：關（這回合錄了 {Recorded} 次）";
        }

        /// <summary>The recorder's folder.</summary>
        private static string RecordFolder() => HostFiles.Path("board");

        /// <summary>One solve's line (§8), when recording and under the cap.</summary>
        private static void Record(ClearingPlan plan, double now)
        {
            if (!Fixes.Record.On || recordStopped) { return; }
            try
            {
                recordLine.Clear();
                recordLine.Append("{\"t\":").Append(Num(now)).Append(",\"n\":").Append(aboard);
                // 2.22.9: lives and layers are retired (always on); the fields stay for the replay tool's format.
                recordLine.Append(",\"lives\":true,\"layers\":true");
                recordLine.Append(",\"offers\":[");
                for (int i = 0; i < boardOffers.Count; i++) { RecordOffer(boardOffers[i], i > 0); }
                recordLine.Append("],\"rows\":[");
                var rows = Roster.Rows;
                for (int i = 0; i < rows.Count; i++)
                {
                    var m = rows[i];
                    recordLine.Append(i > 0 ? "," : "").Append("{\"id\":").Append(m.Id).Append(",\"player\":").Append(m.IsPlayer ? "true" : "false")
                        .Append(",\"fit\":").Append((int)m.Fitness).Append(",\"avail\":").Append((int)m.Avail).Append('}');
                }
                recordLine.Append("],\"leases\":[");
                for (int i = 0; i < leaseRows.Count; i++)
                {
                    var l = leaseRows[i];
                    recordLine.Append(i > 0 ? "," : "").Append("{\"k\":").Append(Key(l.Key)).Append(",\"m\":").Append(l.MemberId).Append(",\"c\":").Append((int)l.Class)
                        .Append(",\"h\":").Append((int)l.Hold).Append(",\"s\":").Append((int)l.State).Append(",\"g\":").Append(Num(l.GrantedAt))
                        .Append(",\"b\":").Append(Num(l.LastBeat)).Append(",\"w\":").Append(Num(l.Worth)).Append(",\"th\":").Append(l.TetherHull)
                        .Append(",\"le\":").Append(Num(l.Leash)).Append('}');
                }
                recordLine.Append("],\"declined\":[");
                bool first = true;
                foreach (var pair in declinedBefore)
                {
                    recordLine.Append(first ? "" : ",").Append("{\"k\":").Append(Key(pair.Key)).Append(",\"since\":").Append(Num(pair.Value)).Append('}');
                    first = false;
                }
                recordLine.Append("],\"graced\":[");
                first = true;
                foreach (var k in graceKeys) { recordLine.Append(first ? "" : ",").Append(Key(k)); first = false; }
                recordLine.Append("],\"dead\":[");
                first = true;
                foreach (var k in deadLetters.Keys) { recordLine.Append(first ? "" : ",").Append(Key(k)); first = false; }
                recordLine.Append("],\"cells\":[");
                first = true;
                foreach (var b in boardBids) { first = RecordCell(b, first); }
                recordLine.Append("],\"grants\":[");
                for (int i = 0; i < plan.Grants.Count; i++)
                {
                    var g = plan.Grants[i];
                    recordLine.Append(i > 0 ? "," : "").Append("{\"m\":").Append(g.MemberId).Append(",\"k\":").Append(Key(g.Key)).Append(",\"slot\":").Append(g.Slot)
                        .Append(",\"layer\":").Append(i < plan.Layers.Count ? (int)plan.Layers[i] : (int)Layer.Rest).Append('}');
                }
                recordLine.Append("]}\n");
                Write(recordLine.ToString());
            }
            catch (Exception e)
            {
                recordStopped = true;
                ModLog.Error("工作板：錄製求解", e);
            }
        }

        /// <summary>One offer of the record: what rebuilds the WorkOffer and its stake.</summary>
        private static void RecordOffer(in WorkOffer o, bool comma)
        {
            var s = StakeOf(o);
            recordLine.Append(comma ? "," : "").Append("{\"k\":").Append(Key(o.Key)).Append(",\"label\":").Append(Str(o.Label)).Append(",\"src\":").Append(Str(o.Source))
                .Append(",\"v\":").Append(Num(o.Value)).Append(",\"clock\":").Append(Num(o.Clock)).Append(",\"site\":").Append(o.SiteHull)
                .Append(",\"cls\":").Append((int)o.Class).Append(",\"needs\":").Append((int)o.Needs).Append(",\"cont\":").Append((int)o.Continuity)
                .Append(",\"pin\":").Append(o.PinnedTo).Append(",\"hands\":").Append(o.MaxHands).Append(",\"ttl\":").Append(Num(o.Ttl))
                .Append(",\"on\":").Append(IsOn(o.Key.Kind) ? "true" : "false").Append(",\"hard\":").Append(o.Hard ? "true" : "false").Append(",\"floor\":").Append(o.Floor ? "true" : "false")
                .Append(",\"lost\":").Append(Lost(o) ? "true" : "false")
                .Append(",\"stake\":{\"layer\":").Append((int)s.Layer).Append(",\"S\":").Append(Num(s.Lives)).Append(",\"q\":").Append(Num(s.Q))
                .Append(",\"d\":").Append(Num(s.WorkSeconds)).Append(",\"prev\":").Append(Num(s.Prevented)).Append(",\"pts\":").Append(Num(s.Points))
                .Append(",\"explicit\":").Append(s.Explicit ? "true" : "false").Append("}}");
        }

        /// <summary>One bid's cell of the record (Life and Ship all; Rest only the offer's best three); returns the next "first".</summary>
        private static bool RecordCell(in BidRow b, bool first)
        {
            if (!appraisals.TryGetValue((b.MemberId, b.Key), out var a)) { return first; }
            var layer = layers.TryGetValue(b.Key, out var l) ? l : Layer.Rest;
            if (layer == Layer.Rest && !AmongBest(b.MemberId, b.Key)) { return first; }
            var p = a.Parts;
            recordLine.Append(first ? "" : ",").Append("{\"m\":").Append(b.MemberId).Append(",\"k\":").Append(Key(b.Key)).Append(",\"tau\":").Append(Num(a.Seconds))
                .Append(",\"exact\":").Append(a.ExactPath ? "true" : "false").Append(",\"r\":").Append(Num(a.Risk))
                .Append(",\"parts\":[").Append(Num(p.Pressure)).Append(',').Append(Num(p.Drowning)).Append(',').Append(Num(p.LowAir)).Append(',')
                .Append(Num(p.Fire)).Append(',').Append(Num(p.Radiation)).Append(',').Append(Num(p.Hostile)).Append(',').Append(Num(p.Lane)).Append(']')
                .Append(",\"o\":").Append(Num(a.Opportunity)).Append(",\"c\":").Append(Num(a.Resources)).Append(",\"pick\":").Append(a.Pickup)
                .Append(",\"block\":").Append(a.Block == null ? "null" : Str(a.Block)).Append(",\"personal\":").Append(Num(b.Personal))
                .Append(",\"neutral\":").Append(Num(b.Neutral)).Append(",\"declined\":").Append(b.Declined ? "true" : "false")
                .Append(",\"vol\":").Append(b.Volunteer ? "true" : "false").Append('}');
            return false;
        }

        /// <summary>Whether a Rest cell is among its offer's best <see cref="RecordRestCells"/> by total.</summary>
        private static bool AmongBest(int bot, WorkKey key)
        {
            restCells.Clear();
            foreach (var pair in cells) { if (pair.Key.Item2.Equals(key)) { restCells.Add((pair.Key.Item1, pair.Value)); } }
            restCells.Sort((x, y) => y.Cell.Total.CompareTo(x.Cell.Total));
            for (int i = 0; i < restCells.Count && i < RecordRestCells; i++) { if (restCells[i].Bot == bot) { return true; } }
            return false;
        }

        /// <summary>Appends a line to the round's file (one line when the cap stops it).</summary>
        private static void Write(string text)
        {
            if (recordPath == null)
            {
                string folder = RecordFolder();
                Directory.CreateDirectory(folder);
                recordPath = Path.Combine(folder, $"record_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.jsonl");
                Journal.Note(Journal.Board, $"錄製求解：寫到 {recordPath}", always: true);
            }
            long bytes = Encoding.UTF8.GetByteCount(text);
            if (recordBytes + bytes > RecordCap)
            {
                recordStopped = true;
                Journal.Note(Journal.Board, $"錄製求解：這回合已滿 {RecordCap / (1024 * 1024)} MB，停止（錄了 {Recorded} 次）", always: true);
                return;
            }
            File.AppendAllText(recordPath, text, new UTF8Encoding(false));
            recordBytes += bytes;
            Recorded++;
        }

        /// <summary>A key as JSON: [kind, target, sub].</summary>
        private static string Key(WorkKey k) => $"[{(int)k.Kind},{k.Target},{k.Sub}]";

        /// <summary>A number as JSON (infinity and NaN as strings, read back by the runner).</summary>
        private static string Num(double v) =>
            double.IsNaN(v) ? "\"NaN\"" : double.IsPositiveInfinity(v) ? "\"Infinity\"" : double.IsNegativeInfinity(v) ? "\"-Infinity\"" : v.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>A string as JSON.</summary>
        private static string Str(string s)
        {
            if (string.IsNullOrEmpty(s)) { return "\"\""; }
            var sb = new StringBuilder(s.Length + 2).Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') { sb.Append('\\').Append(c); }
                else if (c < ' ') { sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); }
                else { sb.Append(c); }
            }
            return sb.Append('"').ToString();
        }

        /// <summary>Forgets the round's record (a new file next round).</summary>
        private static void ResetRecord()
        {
            recordPath = null;
            recordBytes = 0;
            recordStopped = false;
            Recorded = 0;
            declinedBefore.Clear();
            restCells.Clear();
            recordLine.Clear();
        }
    }
}
