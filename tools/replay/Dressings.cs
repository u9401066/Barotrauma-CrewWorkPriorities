// 2.26.0 (package E, X2): which old dressings come off, are changed or stay (Domain/Medical/DressingRules), on the rows the mod reads
// (Integrations/Neurotrauma/medical.xml: <Dressing>, <Undress>, and what the <Treat> rows need a dressing for). The bodies are in
// tools/samples/dressings.tsv: the crew of the save of 12-23 (seven bandages, two casts, broken ribs) and what must never be taken off.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>inspect.ps1 dressings: the sample's bodies, each with what should be done; exit 1 on a difference.</summary>
    internal static class Dressings
    {
        /// <summary>The limbs in the ward round's order (MedicalKnowledge.DressedLimbs).</summary>
        private static readonly string[] Limbs = { "leftleg", "rightleg", "leftarm", "rightarm", "torso", "head" };

        public static int Run(string table, string samples)
        {
            var root = XDocument.Load(table).Root;
            var kinds = Each(root, "Dressing", "affliction", (e, id) => new DressingKind { Id = id, From = Number(e, "from", 0f), Under = Ids(e, "under"), Fresh = (string)e.Attribute("fresh") ?? "" });
            var tools = Each(root, "Undress", "item", (e, id) => new DressingTool { Item = id, Takes = Ids(e, "takes"), Skill = Number(e, "skill", 0f) });
            // As MedicalKnowledge.Holds.
            var takes = tools.SelectMany(t => t.Takes).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var holds = Each(root, "Treat", "affliction", (e, id) => new DressingHold(id, Ids(e, "given").Concat(Ids(e, "requires")).Where(takes.Contains).Distinct().ToArray(),
                (string)e.Attribute("givenanywhere") == "true")).Where(h => h.By.Length > 0).ToList();
            int rows = 0, bad = 0;
            foreach (var line in File.ReadLines(samples).Where(l => l.Length > 0 && l[0] != '#').Skip(1))
            {
                var cells = line.Split('\t');
                var marks = cells[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Mark).ToList();
                var steps = new List<DressingStep>();
                int lacking = DressingRules.Plan(marks, Enumerable.Range(1, Limbs.Length).ToList(), kinds, tools, holds, t => cells[2].Split(',').Contains(t.Item), steps);
                string got = string.Join(" ", steps.Select(s => $"{Limbs[s.Limb - 1]}:{s.Dressing.Id}:{(s.Tool == null ? "change" : "off")}"));
                if (lacking != 0) { got = $"{got} {Limbs[lacking - 1]}:notool".Trim(); }
                if (got.Length == 0) { got = "-"; }
                rows++;
                if (got == cells[3].Trim()) { continue; }
                bad++;
                Console.WriteLine($"  {cells[0]}: {got}, expected {cells[3]}");
            }
            Console.WriteLine($"DRESSINGS rows={rows} kinds={kinds.Count} tools={tools.Count} holds={holds.Count} bad={bad}");
            return bad == 0 && rows > 0 && kinds.Count > 0 && tools.Count > 0 && holds.Count > 0 ? 0 : 1;
        }

        /// <summary>"bandageddirty@torso=100", or "fracturedribs=100" for one on no limb.</summary>
        private static BodyMark Mark(string word)
        {
            var parts = word.Split('=');
            var at = parts[0].Split('@');
            return new BodyMark(at[0], float.Parse(parts[1], CultureInfo.InvariantCulture), at.Length > 1 ? Array.IndexOf(Limbs, at[1]) + 1 : 0);
        }

        private static List<T> Each<T>(XElement root, string element, string attribute, Func<XElement, string, T> make) =>
            root.Descendants(element).SelectMany(e => Ids(e, attribute).Select(id => make(e, id))).ToList();

        private static string[] Ids(XElement e, string attribute) =>
            ((string)e.Attribute(attribute) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private static float Number(XElement e, string attribute, float fallback) =>
            e.Attribute(attribute) is XAttribute a ? float.Parse(a.Value, CultureInfo.InvariantCulture) : fallback;
    }
}
