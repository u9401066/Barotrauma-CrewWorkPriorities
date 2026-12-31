// contract 2.22.3 C0 (SPEC-2.22.3 §3.5, §4.4), frozen; owner after C0: K2. The neutral wire format of the
// settings sync: strings only, fields separated by U+001F, rows by U+001E, numbers invariant; pages of at most PageBytes.
// 2.22.3 K2: the encoders and decoders. Every field is cleaned of control characters (the separators can't occur in one; a
// value written through Schema.Validate never has one), every header field of '|' (except the result's line, the last field,
// split with a count). A decoder returns false for another Format, a malformed header or a row with the wrong field count;
// its caller says so once. Short rows take type, range and layout from this side's schema (identical by Schema.Version) and the
// shipped value from this side's priorities.xml (the same mod version ships the same file). EncodeGet/TryDecodeGet are
// additions to §4.4 for the "get" header (K1's client and Compat.Settings share them). 2.22.3 review (client-1): the result
// header also carries the verdict's code, count and argument, and WhyCode reads a refused key's reason as a code, so the
// window words every result in the player's language (the Traditional Chinese line stays for the log).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The settings sync's messages (2.22.3 §3.5): their ids, the format number and the encoders and decoders.</summary>
    internal static partial class SettingsWire
    {
        /// <summary>The message ids: c→s get, s→c state, c→s set, s→c result (to the sender only).</summary>
        public const string Get = "cwp.cfg.get", State = "cwp.cfg.state", Set = "cwp.cfg.set", Result = "cwp.cfg.result";
        /// <summary>2.24.0: a player's own language: one string, "auto" or a language's name (client to server; back when he chose it in the chat).</summary>
        public const string Language = "cwp.lang";
        /// <summary>2.27.0: private crew question or cancellation, and the client's opt-in or choice.</summary>
        public const string Cargo = "cwp.cargo";
        /// <summary>The format number every header starts with, and the most UTF-8 bytes of body in one state page.</summary>
        /// <remarks>2 since 2.27.0: the state's header also carries the mods found (SettingsWire.Mods.cs).</remarks>
        public const int Format = 2, PageBytes = 12000;

        /// <summary>The field separator (U+001F, unit) and the row separator (U+001E, record).</summary>
        private const char Field = '\u001F', Row = '\u001E';

        /// <summary>The format number as headers write it.</summary>
        private static readonly string FormatText = Format.ToString(CultureInfo.InvariantCulture);

        /// <summary>The set request's operations.</summary>
        private static readonly string[] Ops = { "apply", "reset", "preset" };

        /// <summary>The get header (§3.5): "&lt;format&gt;|&lt;this side's schema version&gt;|&lt;this side's mod version&gt;".</summary>
        public static string EncodeGet() => string.Join("|", FormatText, Head(Schema.Version), Head(Config.ModVersion));

        /// <summary>A get header read back; false for another format or a malformed header.</summary>
        public static bool TryDecodeGet(string header, out string schemaVersion, out string modVersion)
        {
            schemaVersion = modVersion = null;
            var h = header?.Split('|');
            if (h == null || h.Length != 3 || h[0] != FormatText) { return false; }
            schemaVersion = h[1];
            modVersion = h[2];
            return true;
        }

        /// <summary>A snapshot as state pages (header, body); full: every row's description, else key, value and source.</summary>
        public static IReadOnlyList<(string Header, string Body)> EncodeState(SettingsSnapshot s, bool full)
        {
            var bodies = new List<string>();
            var page = new StringBuilder();
            int bytes = 0;
            foreach (var r in s?.Rows ?? Array.Empty<SettingRow>())
            {
                if (r == null) { continue; }
                string row = full ? FullRow(r) : ShortRow(r);
                int size = Encoding.UTF8.GetByteCount(row);
                // A page holds whole rows up to PageBytes (a single longer row, which no setting has, gets a page of its own).
                if (page.Length > 0 && bytes + 1 + size > PageBytes)
                {
                    bodies.Add(page.ToString());
                    page.Clear();
                    bytes = 0;
                }
                if (page.Length > 0)
                {
                    page.Append(Row);
                    bytes++;
                }
                page.Append(row);
                bytes += size;
            }
            bodies.Add(page.ToString());
            var pages = new List<(string, string)>(bodies.Count);
            for (int i = 0; i < bodies.Count; i++)
            {
                string header = string.Join("|", FormatText, Head(s?.SchemaVersion), Int(s?.Revision ?? 0), Int(i + 1), Int(bodies.Count), Head(s?.Preset),
                    Bit(s?.PresetModified == true), Bit(s?.MayEdit == true), Head(s?.ModVersion), Bit(full), Head(s?.Reason ?? "ok"),
                    i == 0 ? ModsText(s?.Mods) : "");
                pages.Add((header, bodies[i]));
            }
            return pages;
        }

        /// <summary>One state page read back; false for a wrong format, a malformed header or a row with the wrong field count.</summary>
        public static bool TryDecodeStatePage(string header, string body, out StatePage page)
        {
            page = null;
            var h = header?.Split('|');
            if (h == null || h.Length != 12 || h[0] != FormatText) { return false; }
            if (!TryInt(h[2], out int revision) || !TryInt(h[3], out int number) || !TryInt(h[4], out int pages) || number < 1 || pages < number) { return false; }
            if (!TryBit(h[6], out bool modified) || !TryBit(h[7], out bool mayEdit) || !TryBit(h[9], out bool full)) { return false; }
            var rows = new List<SettingRow>();
            if (!string.IsNullOrEmpty(body))
            {
                foreach (string text in body.Split(Row))
                {
                    var row = full ? FullRowOf(text) : ShortRowOf(text);
                    if (row == null) { return false; }
                    rows.Add(row);
                }
            }
            page = new StatePage
            {
                SchemaVersion = h[1], Revision = revision, Page = number, Pages = pages, Preset = h[5], Modified = modified, MayEdit = mayEdit,
                ModVersion = h[8], Full = full, Reason = h[10], Rows = rows, Mods = ModsOf(h[11]),
            };
            return true;
        }

        /// <summary>
        /// A set request (apply: key and value rows, a key alone = back to the shipped value; reset: key rows, arg "*" = all;
        /// preset: arg = the name).
        /// </summary>
        public static (string Header, string Body) EncodeSet(int baseRev, string op, string arg, int requestId, IReadOnlyList<SettingEdit> edits)
        {
            op = (op ?? "").Trim().ToLowerInvariant();
            string header = string.Join("|", FormatText, Int(baseRev), Head(op), Head(arg), Int(requestId));
            var list = edits ?? Array.Empty<SettingEdit>();
            string body = op switch
            {
                "apply" => string.Join(Row.ToString(), list.Select(e => e.Value == null ? Clean(e.Key) : Clean(e.Key) + Field + Clean(e.Value))),
                "reset" when arg != "*" => string.Join(Row.ToString(), list.Select(e => Clean(e.Key))),
                _ => "",
            };
            return (header, body);
        }

        /// <summary>A set request read back; false for another format, an unknown operation, a malformed header or row.</summary>
        public static bool TryDecodeSet(string header, string body, out SetRequest req)
        {
            req = null;
            var h = header?.Split('|');
            if (h == null || h.Length != 5 || h[0] != FormatText || !TryInt(h[1], out int baseRevision) || !TryInt(h[4], out int requestId)) { return false; }
            string op = h[2];
            if (Array.IndexOf(Ops, op) < 0 || (op == "preset" && h[3].Length == 0)) { return false; }
            var edits = new List<SettingEdit>();
            if (!string.IsNullOrEmpty(body))
            {
                if (op == "preset") { return false; }
                foreach (string text in body.Split(Row))
                {
                    var f = text.Split(Field);
                    if (f[0].Length == 0 || f.Length > (op == "apply" ? 2 : 1)) { return false; }
                    edits.Add(new SettingEdit(f[0], f.Length == 2 ? f[1] : null));
                }
            }
            req = new SetRequest { BaseRevision = baseRevision, RequestId = requestId, Op = op, Arg = h[3], Edits = edits };
            return true;
        }

        /// <summary>
        /// A write's result for its sender, with the refused keys as rows (the line is the header's last field, kept whole):
        /// "1|ok|rev|requestId|code|count|arg|line" (2.22.3 review, client-1: the code, count and argument the window words in
        /// the player's language).
        /// </summary>
        public static (string Header, string Body) EncodeResult(SettingsVerdict v, int requestId)
        {
            string header = string.Join("|", FormatText, Bit(v.Ok), Int(v.Revision), Int(requestId), Head(v.Code), Int(v.Count), Head(v.Arg), v.Line ?? "");
            string body = string.Join(Row.ToString(), (v.Rejected ?? Array.Empty<(string, string)>()).Select(r => Clean(r.Key) + Field + Clean(r.Why)));
            return (header, body);
        }

        /// <summary>A result read back; false for another format, a malformed header or a row that is not key and reason.</summary>
        public static bool TryDecodeResult(string header, string body, out SettingsVerdict v, out int requestId)
        {
            v = default;
            requestId = 0;
            var h = header?.Split(new[] { '|' }, 8);
            if (h == null || h.Length != 8 || h[0] != FormatText || !TryBit(h[1], out bool ok) || !TryInt(h[2], out int revision) || !TryInt(h[3], out int id) ||
                !TryInt(h[5], out int count)) { return false; }
            var rejected = new List<(string, string)>();
            if (!string.IsNullOrEmpty(body))
            {
                foreach (string text in body.Split(Row))
                {
                    var f = text.Split(Field);
                    if (f.Length != 2) { return false; }
                    rejected.Add((f[0], f[1]));
                }
            }
            requestId = id;
            v = new SettingsVerdict(ok, revision, h[7], rejected, h[4], count, h[6]);
            return true;
        }

        /// <summary>
        /// 2.22.3 review (client-1): a refused key's reason (Schema.Validate's or SettingsService.Apply's Traditional Chinese
        /// words) as a code and its argument, for the window's own text: control, bool, number, range ("5–60"), choice (the
        /// words), words (the unknown ones as Arg, the allowed ones as Choices: 2.22.3 recheck r2a-5, no Traditional Chinese
        /// tail in the other languages), unknown, shippedonly; ("", why, "") when it is none of them.
        /// </summary>
        public static (string Code, string Arg, string Choices) WhyCode(string why)
        {
            why = why ?? "";
            if (why == "不能有控制字元") { return ("control", "", ""); }
            if (why == "要寫 true 或 false") { return ("bool", "", ""); }
            if (why == "要寫數字") { return ("number", "", ""); }
            if (why == "不認得") { return ("unknown", "", ""); }
            if (why.StartsWith("只從模組附的", StringComparison.Ordinal)) { return ("shippedonly", "", ""); }
            if (why.StartsWith("超出 ", StringComparison.Ordinal)) { return ("range", why.Substring(3), ""); }
            if (why.StartsWith("可用 ", StringComparison.Ordinal)) { return ("choice", why.Substring(3), ""); }
            if (why.StartsWith("不認得 ", StringComparison.Ordinal))
            {
                // Schema.Validate: "不認得 a, b（可用 x, y）".
                string rest = why.Substring(4);
                int cut = rest.IndexOf("（可用 ", StringComparison.Ordinal);
                if (cut < 0) { return ("words", rest, ""); }
                string choices = rest.Substring(cut + 4);
                if (choices.EndsWith("）", StringComparison.Ordinal)) { choices = choices.Substring(0, choices.Length - 1); }
                return ("words", rest.Substring(0, cut), choices);
            }
            return ("", why, "");
        }

        /// <summary>A full row: key, type, kind, tab, order, applies, shipped, value, min, max, choices (comma-joined), fromUser, words.</summary>
        private static string FullRow(SettingRow r) => string.Join(Field.ToString(), Clean(r.Key), Lower(r.Type), Lower(r.Kind), Lower(r.Tab), Int(r.Order),
            Lower(r.Applies), Clean(r.Shipped), Clean(r.Value), Num(r.Min), Num(r.Max), r.Choices == null ? "" : Clean(string.Join(",", r.Choices)),
            Bit(r.FromUser), Clean(r.Words));

        /// <summary>A short row: key, value, fromUser.</summary>
        private static string ShortRow(SettingRow r) => string.Join(Field.ToString(), Clean(r.Key), Clean(r.Value), Bit(r.FromUser));

        /// <summary>A full row read back (null: malformed).</summary>
        private static SettingRow FullRowOf(string text)
        {
            var f = text.Split(Field);
            if (f.Length != 13 || f[0].Length == 0) { return null; }
            if (!TryEnum(f[1], out SettingType type) || !TryEnum(f[2], out SettingKind kind) || !TryEnum(f[3], out SettingTab tab) || !TryEnum(f[5], out SettingApplies applies)) { return null; }
            if (!TryInt(f[4], out int order) || !TryNum(f[8], out float min) || !TryNum(f[9], out float max) || !TryBit(f[11], out bool fromUser)) { return null; }
            var (section, attr) = Split(f[0]);
            return new SettingRow
            {
                Key = f[0], Section = section, Attr = attr, Type = type, Kind = kind, Tab = tab, Order = order, Applies = applies, Shipped = f[6], Value = f[7],
                Min = min, Max = max, Choices = f[10].Length == 0 ? null : f[10].Split(','), FromUser = fromUser, Words = f[12],
            };
        }

        /// <summary>A short row read back with this side's schema (null: malformed, or a key this side doesn't know).</summary>
        private static SettingRow ShortRowOf(string text)
        {
            var f = text.Split(Field);
            if (f.Length != 3 || !TryBit(f[2], out bool fromUser)) { return null; }
            var info = Schema.ByKey(f[0]);
            if (info == null) { return null; }
            var row = SettingsService.RowOf(info);
            row.Value = f[1];
            row.FromUser = fromUser;
            return row;
        }

        /// <summary>A key's element and attribute as this side's schema names them (else from the key: "" and the key for a root one).</summary>
        private static (string Section, string Attr) Split(string key)
        {
            var info = Schema.ByKey(key);
            if (info != null) { return (info.Section ?? "", info.Attr); }
            int dot = key.LastIndexOf('.');
            return dot < 0 ? ("", key) : (key.Substring(0, dot), key.Substring(dot + 1));
        }

        /// <summary>A field without control characters (so neither separator occurs in it).</summary>
        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) { return ""; }
            if (!s.Any(c => c < ' ')) { return s; }
            return new string(s.Select(c => c < ' ' ? ' ' : c).ToArray());
        }

        /// <summary>A header field: cleaned, and '|' replaced by '¦'.</summary>
        private static string Head(string s) => Clean(s).Replace('|', '¦');

        /// <summary>An enum's name in lower case.</summary>
        private static string Lower<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

        /// <summary>An enum read back by name (case ignored; a number is refused).</summary>
        private static bool TryEnum<T>(string text, out T value) where T : struct, Enum =>
            Enum.TryParse(text, true, out value) && text.Length > 0 && !char.IsDigit(text[0]) && text[0] != '-' && Enum.IsDefined(typeof(T), value);

        /// <summary>An integer in the invariant culture.</summary>
        private static string Int(int i) => i.ToString(CultureInfo.InvariantCulture);

        /// <summary>An integer read back.</summary>
        private static bool TryInt(string text, out int i) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out i);

        /// <summary>A bound ("" for none).</summary>
        private static string Num(float f) => float.IsNaN(f) ? "" : f.ToString(CultureInfo.InvariantCulture);

        /// <summary>A bound read back ("" is none).</summary>
        private static bool TryNum(string text, out float f)
        {
            f = float.NaN;
            return text.Length == 0 || float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out f);
        }

        /// <summary>A flag as "0" or "1".</summary>
        private static string Bit(bool b) => b ? "1" : "0";

        /// <summary>A flag read back (only "0" and "1").</summary>
        private static bool TryBit(string text, out bool b)
        {
            b = text == "1";
            return text == "0" || text == "1";
        }
    }

    /// <summary>One decoded state page (2.22.3 §3.5): the header's fields and its rows.</summary>
    internal sealed class StatePage
    {
        /// <summary>The schema's version, the mod's version, the preset and the reason ("ok", "noowner", "disabled").</summary>
        public string SchemaVersion, ModVersion, Preset, Reason;
        /// <summary>The revision, this page's number and how many pages the revision has.</summary>
        public int Revision, Page, Pages;
        /// <summary>The preset was changed afterwards; this client may edit; the rows are full.</summary>
        public bool Modified, MayEdit, Full;
        /// <summary>The rows of this page.</summary>
        public List<SettingRow> Rows;
        /// <summary>The mods found on the server (the first page only; null: not told).</summary>
        public ModsPage Mods;
    }

    /// <summary>One decoded set request (2.22.3 §3.5).</summary>
    internal sealed class SetRequest
    {
        /// <summary>The revision the client saw, and its request id.</summary>
        public int BaseRevision, RequestId;
        /// <summary>apply | reset | preset, and its argument.</summary>
        public string Op, Arg;
        /// <summary>The edits (apply: key and value; reset: key with a null value).</summary>
        public List<SettingEdit> Edits;
    }
}
