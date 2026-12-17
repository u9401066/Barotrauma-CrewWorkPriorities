// contract 2.22.3 C0 (SPEC-2.22.3 §3.5, §4.4), frozen; owner after C0: K2 (stubs here). The neutral wire format of the
// settings sync: strings only, fields separated by U+001F, rows by U+001E, numbers invariant; pages of at most PageBytes.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The settings sync's messages (2.22.3 §3.5): their ids, the format number and the encoders and decoders.</summary>
    internal static class SettingsWire
    {
        /// <summary>The message ids: c→s get, s→c state, c→s set, s→c result (to the sender only).</summary>
        public const string Get = "cwp.cfg.get", State = "cwp.cfg.state", Set = "cwp.cfg.set", Result = "cwp.cfg.result";
        /// <summary>The format number every header starts with, and the most UTF-8 bytes of body in one state page.</summary>
        public const int Format = 1, PageBytes = 12000;

        /// <summary>A snapshot as state pages (header, body); full: every row's description, else key, value and source (C0 stub: none).</summary>
        public static IReadOnlyList<(string Header, string Body)> EncodeState(SettingsSnapshot s, bool full) => Array.Empty<(string, string)>();

        /// <summary>One state page read back; false for a wrong format, a malformed header or a row with the wrong field count (C0 stub: false).</summary>
        public static bool TryDecodeStatePage(string header, string body, out StatePage page)
        {
            page = null;
            return false;
        }

        /// <summary>A set request (apply: key and value rows; reset: key rows, arg "*" = all; preset: arg = the name) (C0 stub: empty).</summary>
        public static (string Header, string Body) EncodeSet(int baseRev, string op, string arg, int requestId, IReadOnlyList<SettingEdit> edits) => ("", "");

        /// <summary>A set request read back (C0 stub: false).</summary>
        public static bool TryDecodeSet(string header, string body, out SetRequest req)
        {
            req = null;
            return false;
        }

        /// <summary>A write's result for its sender, with the refused keys as rows (C0 stub: empty).</summary>
        public static (string Header, string Body) EncodeResult(SettingsVerdict v, int requestId) => ("", "");

        /// <summary>A result read back (C0 stub: false).</summary>
        public static bool TryDecodeResult(string header, string body, out SettingsVerdict v, out int requestId)
        {
            v = default;
            requestId = 0;
            return false;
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
