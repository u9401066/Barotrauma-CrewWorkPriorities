using System.Collections.Generic;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.8 (K6): a medical.xml row may name a fix switch, fix="needlerenew" (read only while the switch is on) or
    /// fix="!needlerenew" (only while it is off), so an XML-only rule change stays behind its switch. The name is a
    /// &lt;CareFixes&gt; attribute, or "Section.attr" for another area. The table is built again when a switch it read
    /// changes, so the switch applies at once.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>The switches the last build read, with the value each had then.</summary>
        private static readonly List<(Fixes.Switch Switch, bool On)> fixesRead = new List<(Fixes.Switch, bool)>();

        /// <summary>
        /// A row's fix="…" allows it now (no attribute: always). An unknown switch is reported (cwp_medical) and the row is
        /// read, as before the attribute existed.
        /// </summary>
        private static bool FixAllows(XElement e)
        {
            string text = ((string)e.Attribute("fix") ?? "").Trim();
            if (text.Length == 0) { return true; }
            bool negate = text[0] == '!';
            string name = negate ? text.Substring(1).Trim() : text;
            var found = FixSwitch(name);
            if (found == null)
            {
                tableWarnings.Add($"medical.xml：fix=\"{text}\" 不是一個修正開關（照讀）");
                return true;
            }
            bool on = found.On;
            bool known = false;
            foreach (var (s, _) in fixesRead) { known |= ReferenceEquals(s, found); }
            if (!known) { fixesRead.Add((found, on)); }
            return on != negate;
        }

        /// <summary>The switch a fix="…" names: a &lt;CareFixes&gt; attribute first, then "Section.attr", then any area's attribute.</summary>
        private static Fixes.Switch FixSwitch(string name)
        {
            string section = "CareFixes";
            string attr = name;
            int dot = name.IndexOf('.');
            if (dot > 0)
            {
                section = name.Substring(0, dot);
                attr = name.Substring(dot + 1);
            }
            Fixes.Switch any = null;
            foreach (var s in Fixes.All)
            {
                if (s.Attr != attr) { continue; }
                if (s.Section == section) { return s; }
                any ??= dot > 0 ? null : s;
            }
            return any;
        }

        /// <summary>
        /// A switch the last build read is now the other way: the table is cleared (BuildAgain) and the caller builds it again.
        /// Cheap enough for every read of the table (a handful of switches, no allocation).
        /// </summary>
        private static bool FixesChanged()
        {
            for (int i = 0; i < fixesRead.Count; i++)
            {
                if (fixesRead[i].Switch.On == fixesRead[i].On) { continue; }
                BuildAgain();
                fixesRead.Clear();
                return true;
            }
            return false;
        }
    }
}
