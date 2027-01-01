using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One serial background pass over the files already selected by Barotrauma. No game objects on this thread.</summary>
    internal static class ModAudit
    {
        /// <summary>Data copied on the main thread. Never use a mod name or ID directly as a file name.</summary>
        internal sealed class Source
        {
            internal string Key, Name, Version, Hash;
            internal bool Incomplete;
            internal readonly List<(string Path, string Hash)> Files = new();
        }

        private const int MaxRows = 60000;
        private const int ReportLimit = 5000;
        private const int PreviewLimit = 6;
        private const int XmlLimit = 32 * 1024 * 1024;
        private const string Schema = "1";

        private static string Label(string value) =>
            new string((value ?? "").Where(c => !char.IsControl(c)).Take(120).ToArray());

        private static string Digest(string value) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

        /// <summary>Order matters when two active files declare the same identifier. Unknown hashes force a fresh read.</summary>
        private static string Stamp(Source mod)
        {
            if (mod.Files.Any(f => string.IsNullOrEmpty(f.Hash))) { return ""; }
            return Digest(string.Join("|", mod.Files.Select(f => f.Hash)));
        }

        private static XmlReaderSettings Limits() => new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = XmlLimit,
            IgnoreComments = true, IgnoreProcessingInstructions = true
        };

        /// <summary>Our compact UTF-8 cache ends at its root. A matching header alone cannot rule out a truncated file.</summary>
        private static bool Complete(FileStream stream, bool empty)
        {
            string suffix = empty ? "/>" : "</Package>";
            if (stream.Length < suffix.Length) { return false; }
            stream.Seek(-suffix.Length, SeekOrigin.End);
            foreach (char c in suffix) { if (stream.ReadByte() != c) { return false; } }
            return true;
        }

        /// <summary>Read the cache header first. Identical packages need neither a prefab walk nor an XML comparison.</summary>
        private static XElement Previous(string path, string key, string stamp, Source mod, out bool same)
        {
            same = false;
            if (!File.Exists(path)) { return null; }
            using var stream = File.OpenRead(path);
            using var reader = XmlReader.Create(stream, Limits());
            reader.MoveToContent();
            if (reader.Name != "Package" || reader.GetAttribute("key") != key) { throw new InvalidDataException(); }
            if (reader.GetAttribute("schema") != Schema) { return null; }
            if (!int.TryParse(reader.GetAttribute("count"), out int rows) || rows < 0 || rows > MaxRows ||
                (reader.IsEmptyElement && rows != 0)) { throw new InvalidDataException(); }
            if (stamp.Length > 0 && reader.GetAttribute("stamp") == stamp &&
                reader.GetAttribute("version") == mod.Version && reader.GetAttribute("hash") == mod.Hash)
            {
                // Never read the full body on the common, unchanged path. This is the last access to the reader.
                if (!Complete(stream, reader.IsEmptyElement)) { throw new InvalidDataException(); }
                same = true;
                return null;
            }
            var snapshot = XElement.Load(reader);
            if (rows != snapshot.Elements("Entry").Count()) { throw new InvalidDataException(); }
            return snapshot;
        }

        /// <summary>Reject partial reads as a unit. A faulty update must not turn last week's definitions into removals.</summary>
        private static XElement Capture(Source mod, string key, string stamp)
        {
            var result = new XElement("Package", new XAttribute("key", key), new XAttribute("schema", Schema),
                new XAttribute("version", mod.Version), new XAttribute("hash", mod.Hash), new XAttribute("stamp", stamp));
            int count = 0;
            foreach (var f in mod.Files)
            {
                if (string.IsNullOrWhiteSpace(f.Path) || !Path.IsPathFullyQualified(f.Path) ||
                    !string.Equals(Path.GetExtension(f.Path), ".xml", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException();
                }
                using var reader = XmlReader.Create(f.Path, Limits());
                var root = XElement.Load(reader);
                if (!ModFacts.SupportedRoot(root)) { throw new InvalidDataException(); }
                foreach (var entry in ModFacts.Read(root))
                {
                    if (++count > MaxRows) { throw new InvalidDataException(); }
                    result.Add(entry);
                }
            }
            result.SetAttributeValue("count", count);
            return result;
        }

        /// <summary>Write the report before advancing the baselines. A failed file never prevents another mod's comparison.</summary>
        internal static string Run(IEnumerable<Source> sources, string folder, string report, string latest, Action<string, string> put)
        {
            var details = new StringBuilder();
            var preview = new List<string>();
            var pending = new List<(string File, string Xml)>();
            int baseline = 0, unchanged = 0, compared = 0, changed = 0, errors = 0, visible = 0;
            foreach (var group in sources.GroupBy(m => m.Key, StringComparer.Ordinal))
            {
                var mod = group.First();
                string name = Label(mod.Name);
                try
                {
                    if (mod.Incomplete || group.Count() != 1) { throw new InvalidDataException(); }
                    string key = Digest(mod.Key), path = Path.Combine(folder, key + ".xml");
                    string stamp = Stamp(mod);
                    XElement previous = null;
                    bool same = false, damaged = false;
                    try { previous = Previous(path, key, stamp, mod, out same); }
                    catch (Exception ex) when (ex is XmlException or InvalidDataException)
                    {
                        // Do not turn unreadable history into removals. Only a complete current capture can replace it.
                        damaged = true;
                    }
                    if (same) { unchanged++; continue; }
                    var current = Capture(mod, key, stamp);
                    string xml = current.ToString(SaveOptions.DisableFormatting);
                    if (xml.Length > XmlLimit) { throw new InvalidDataException(); }
                    if (previous == null)
                    {
                        pending.Add((path, xml));
                        baseline++;
                        if (damaged)
                        {
                            string note = $"! {name} | 原基準損壞，已重建 / Damaged baseline rebuilt";
                            details.AppendLine(note);
                            if (preview.Count < PreviewLimit) { preview.Add(note); }
                        }
                        details.AppendLine($"+ {name} {Label(mod.Version)} | 建立基準 / baseline ({current.Attribute("count").Value})");
                        continue;
                    }
                    compared++;
                    string heading = $"{name} {Label((string)previous.Attribute("version"))} → {Label(mod.Version)}";
                    details.AppendLine().AppendLine(heading);
                    int count = 0;
                    foreach (string line in ModImpact.Compare(previous, current))
                    {
                        if (visible++ < ReportLimit) { details.AppendLine(line); }
                        if (preview.Count < PreviewLimit) { preview.Add(heading + " | " + line); }
                        count++;
                    }
                    pending.Add((path, xml));
                    changed += count;
                    if (count == 0) { details.AppendLine("追蹤項目無差異 / No tracked differences"); }
                }
                catch (Exception e)
                {
                    errors++;
                    string note = $"! {name} | 未完成，保留上次基準 / Incomplete, baseline kept ({e.GetType().Name})";
                    details.AppendLine(note);
                    if (preview.Count < PreviewLimit) { preview.Add(note); }
                }
            }
            string summary = $"模組變更 / Mod changes | 基準 baseline {baseline} | 略過 unchanged {unchanged} | 比對 compared {compared} | " +
                $"異動 ID changed {changed} | 未完成 incomplete {errors}";
            if (visible > ReportLimit) { details.AppendLine($"省略 / omitted {visible - ReportLimit}"); }
            string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {summary}\n" +
                "僅檢查已啟用的物品與病症 XML，未檢查腳本。建議複查，不代表衝突。\n" +
                "Active item and affliction XML only. Scripts excluded. Review suggestions, not confirmed conflicts.\n" + details;
            if (changed > 0) { put(latest, text); }
            put(report, text);
            foreach (var row in pending) { put(row.File, row.Xml); }
            return summary + "\nreports/mod-impact.txt | 最近一次異動 / Last changes: reports/mod-impact-last.txt" +
                (preview.Count == 0 ? "" : "\n" + string.Join("\n", preview));
        }
    }
}
