using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The schema written out (cwp_config schema).</summary>
    internal static partial class Schema
    {
        /// <summary>The schema as JSON (cwp_config schema writes it to schema.json): one object per setting.</summary>
        internal static string Json()
        {
            var sb = new StringBuilder($"{{\n  \"version\": {Quote(Version)},\n  \"settings\": [\n");
            var all = All;
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                sb.Append("    {");
                sb.Append($"\"section\": {Quote(s.Section)}, \"attr\": {Quote(s.Attr)}, \"type\": {Quote(s.Type.ToString().ToLowerInvariant())}, ");
                sb.Append($"\"default\": {Quote(s.Default)}, ");
                if (!float.IsNaN(s.Min)) { sb.Append($"\"min\": {s.Min.ToString(CultureInfo.InvariantCulture)}, "); }
                if (!float.IsNaN(s.Max)) { sb.Append($"\"max\": {s.Max.ToString(CultureInfo.InvariantCulture)}, "); }
                if (s.Choices != null) { sb.Append($"\"choices\": [{string.Join(", ", s.Choices.Select(Quote))}], "); }
                sb.Append($"\"words\": {Quote(s.Words)}, \"group\": {Quote(s.Group)}, \"source\": {Quote(s.Source.ToString().ToLowerInvariant())}, ");
                // 2.22.3 (§4.1): the window's layout and the key.
                sb.Append($"\"kind\": {Quote(s.Kind.ToString().ToLowerInvariant())}, \"tab\": {Quote(s.Tab.ToString().ToLowerInvariant())}, \"order\": {s.Order.ToString(CultureInfo.InvariantCulture)}, ");
                sb.Append($"\"applies\": {Quote(s.Applies.ToString().ToLowerInvariant())}, ");
                if (s.Needs.HasValue) { sb.Append($"\"needs\": {Quote(s.Needs.Value.ToString().ToLowerInvariant())}, "); }
                sb.Append($"\"key\": {Quote(s.Key)}}}");
                sb.Append(i + 1 < all.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>A JSON string literal (null: null).</summary>
        private static string Quote(string s)
        {
            if (s == null) { return "null"; }
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') { sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); }
                        else { sb.Append(c); }
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
