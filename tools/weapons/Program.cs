// 2.25.0 (W1): every ranged and melee weapon of vanilla and of every installed package with its tier and the reason, made by
// the mod's own reader and rule from the packages' files. What the game does before that (reading the file lists, merging a
// variant into its base, a package's override winning) is done here again, after vanilla's Prefab code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>cwp-weapons &lt;game&gt; &lt;installed mods&gt; &lt;CrewWorkPriorities&gt; [out.tsv]: the table, the counts, the doubtful ones.</summary>
    internal static class Program
    {
        /// <summary>One item definition.</summary>
        private sealed class Def
        {
            public string Id, Package;
            public XElement Root;
            public string[] Tags;
        }

        /// <summary>One package's items and the names of its files' folder.</summary>
        private sealed class Package
        {
            public string Name, Folder;
            public readonly Dictionary<string, Def> Items = new Dictionary<string, Def>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly Dictionary<string, string> afflictionTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Length < 3) { Console.WriteLine("usage: cwp-weapons <game folder> <installed mods folder> <CrewWorkPriorities folder> [out.tsv]"); return 2; }
            string game = args[0];
            var vanilla = Load(Path.Combine(game, "Content", "ContentPackages", "Vanilla.xml"), game);
            var installed = Directory.GetDirectories(args[1]).OrderBy(d => d, StringComparer.Ordinal)
                .Select(d => Path.Combine(d, "filelist.xml")).Where(File.Exists).Select(f => Load(f, game)).Where(p => p != null).ToList();
            // The packages switched on, highest priority first; then vanilla.
            var enabled = new List<Package>();
            string config = Path.Combine(game, "config_player.xml");
            if (File.Exists(config))
            {
                foreach (var e in XDocument.Load(config).Descendants("package"))
                {
                    string folder = Path.GetFullPath(Path.GetDirectoryName((string)e.Attribute("path") ?? "") ?? "");
                    var p = installed.FirstOrDefault(i => Path.GetFullPath(i.Folder).Equals(folder, StringComparison.OrdinalIgnoreCase));
                    if (p != null) { enabled.Add(p); }
                }
            }
            var world = enabled.Append(vanilla).ToList();
            foreach (var p in installed.Append(vanilla))
            {
                var scope = new[] { p }.Concat(world).Concat(installed).ToList();
                foreach (var def in p.Items.Values.ToList()) { Merge(def, scope, 0); }
            }
            // The shipped corrections (Integrations/<Mod>/integration.xml), as Weapons.Classify applies them.
            var ruled = new List<(string[] Ids, string Tier)>();
            foreach (string file in Directory.GetFiles(Path.Combine(args[2], "Integrations"), "integration.xml", SearchOption.AllDirectories))
            {
                foreach (var w in XDocument.Load(file).Root.Elements("Weapon").Where(w => w.Attribute("tier") != null))
                {
                    ruled.Add((((string)w.Attribute("items")).Split(',').Select(s => s.Trim()).ToArray(), (string)w.Attribute("tier")));
                }
            }
            var rows = new List<(Package P, Def D, WeaponTraits T, WeaponTierRules.Verdict V, string Feed)>();
            foreach (var p in new[] { vanilla }.Concat(installed))
            {
                var scope = new[] { p }.Concat(world).Distinct().ToList();
                var found = new Dictionary<string, List<XElement>>(StringComparer.OrdinalIgnoreCase);
                IEnumerable<XElement> Find(string key)
                {
                    if (found.TryGetValue(key, out var hit)) { return hit; }
                    var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var list = new List<XElement>();
                    foreach (var def in scope.SelectMany(s => s.Items.Values))
                    {
                        if (ids.Add(def.Id) && (def.Id.Equals(key, StringComparison.OrdinalIgnoreCase) || def.Tags.Contains(key, StringComparer.OrdinalIgnoreCase))) { list.Add(def.Root); }
                    }
                    return found[key] = list;
                }
                foreach (var def in p.Items.Values)
                {
                    if (!WeaponReader.Children(def.Root, "RangedWeapon").Any() && !WeaponReader.Children(def.Root, "MeleeWeapon").Any()) { continue; }
                    var t = WeaponReader.Read(def.Root, Find, Wound);
                    var verdict = WeaponTierRules.Of(t, Combat(def.Root));
                    foreach (var (ids, tier) in ruled)
                    {
                        if (ids.Any(i => i.Equals(def.Id, StringComparison.OrdinalIgnoreCase)) && Enum.TryParse(tier, true, out WeaponTier set)) { verdict = new WeaponTierRules.Verdict(set, "integration.xml"); }
                    }
                    // 2.26.2: what a bot may carry for it.
                    string feed = string.Join(",", WeaponReader.FeedOf(def.Root, Find).Rounds.Select(r => WeaponReader.Attr(r, "identifier")).OrderBy(id => id, StringComparer.Ordinal));
                    rows.Add((p, def, t, verdict, feed));
                }
            }
            string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            if (args.Length > 3)
            {
                var sb = new StringBuilder("package\ton\tid\ttier\tdoubt\treason\tcombat\thands\tstows\treload\thit\tstun\tdps\tblast\twall\tburns\trounds\ttags\tfeed\n");
                foreach (var (p, d, t, v, feed) in rows.OrderBy(r => r.P.Name).ThenBy(r => r.V.Tier).ThenBy(r => r.D.Id))
                {
                    sb.AppendLine(string.Join("\t", p.Name, world.Contains(p) ? "1" : "0", d.Id, v.Tier, F(v.Doubt), v.Why, F(Combat(d.Root)), t.Hands, t.Stows ? 1 : 0, F(t.Reload), F(t.Hit), F(t.Stun),
                        F(t.Dps), F(t.Blast), F(t.Wall), t.Burns ? 1 : 0, t.Rounds, string.Join(",", d.Tags), feed));
                }
                File.WriteAllText(args[3], sb.ToString(), new UTF8Encoding(false));
            }
            foreach (bool ranged in new[] { true, false })
            {
                var part = rows.Where(r => r.T.Ranged == ranged).ToList();
                Console.WriteLine($"{(ranged ? "ranged" : "melee")}: {part.Count} definitions in {part.Select(r => r.P).Distinct().Count()} packages: " +
                    string.Join(", ", part.GroupBy(r => r.V.Tier).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
            }
            foreach (var g in rows.Where(r => r.T.Ranged).GroupBy(r => r.P.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"  {g.Key}: " + string.Join(", ", g.GroupBy(r => r.V.Tier).OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Count()}")));
            }
            Console.WriteLine("most doubtful ranged weapons:");
            foreach (var (p, d, t, v, _) in rows.Where(r => r.T.Ranged && r.V.Doubt > 0f).OrderByDescending(r => r.V.Doubt).ThenBy(r => r.D.Id).Take(20))
            {
                Console.WriteLine($"  {F(v.Doubt)} {d.Id} [{p.Name}] {v.Tier}: {v.Why}");
            }
            return 0;
        }

        /// <summary>Vanilla's combat value.</summary>
        private static float Combat(XElement root) =>
            WeaponReader.Children(root, "RangedWeapon").Concat(WeaponReader.Children(root, "MeleeWeapon")).Select(e => WeaponReader.Float(e, "combatpriority")).DefaultIfEmpty(0f).Max();

        /// <summary>A wound or a burn by the affliction's own type.</summary>
        private static bool Wound(string id) => afflictionTypes.TryGetValue(id, out string type) && (type == "damage" || type == "burn");

        /// <summary>The items (and affliction types) of one content package.</summary>
        private static Package Load(string filelist, string game)
        {
            XElement root;
            try { root = XDocument.Load(filelist).Root; }
            catch (Exception e) { Console.WriteLine($"skipped {Path.GetFileName(Path.GetDirectoryName(filelist))}: {e.Message}"); return null; }
            var p = new Package { Name = (string)root.Attribute("name") ?? "?", Folder = Path.GetDirectoryName(filelist) };
            foreach (var e in root.Descendants())
            {
                bool item = WeaponReader.Is(e, "Item");
                if (!item && !WeaponReader.Is(e, "Afflictions")) { continue; }
                string file = ((string)e.Attribute("file") ?? "").Replace("%ModDir%", p.Folder);
                if (!Path.IsPathRooted(file)) { file = Path.Combine(game, file); }
                XElement content;
                try { content = XDocument.Load(file).Root; }
                catch (Exception) { continue; }
                if (item) { Items(p, content); }
                else
                {
                    foreach (var a in content.DescendantsAndSelf())
                    {
                        if (WeaponReader.Attr(a, "identifier") is string id && WeaponReader.Attr(a, "type") is string type) { afflictionTypes[id] = type.ToLowerInvariant(); }
                    }
                }
            }
            return p;
        }

        /// <summary>The item definitions under a file's root, an Items group or an Override.</summary>
        private static void Items(Package p, XElement e)
        {
            if (WeaponReader.Is(e, "Items") || WeaponReader.Is(e, "Override"))
            {
                foreach (var child in e.Elements()) { Items(p, child); }
                return;
            }
            if (WeaponReader.Attr(e, "identifier") is not string id || id.Length == 0) { return; }
            p.Items[id] = new Def { Id = id, Package = p.Name, Root = e, Tags = TagsOf(e) };
        }

        private static string[] TagsOf(XElement e) => (WeaponReader.Attr(e, "tags") ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();

        /// <summary>A variant merged with its base (a definition that varies its own identifier: with the next package's).</summary>
        private static void Merge(Def def, List<Package> scope, int depth)
        {
            if (WeaponReader.Attr(def.Root, "variantof") is not string of || of.Length == 0 || depth > 8) { return; }
            var parent = scope.Select(s => s.Items.TryGetValue(of, out var d) ? d : null).FirstOrDefault(d => d != null && d != def);
            if (parent == null) { return; }
            Merge(parent, scope, depth + 1);
            var merged = new XElement(parent.Root);
            Replace(merged, def.Root);
            merged.Attributes().Where(a => WeaponReader.Attr(merged, "variantof") == a.Value).ToList().ForEach(a => a.Remove());
            def.Root = merged;
            def.Tags = TagsOf(merged);
        }

        /// <summary>Vanilla's VariantExtensions.CreateVariantXML: attributes replaced (*, + scale and add), the n-th child of a name merged.</summary>
        private static void Replace(XElement element, XElement variant)
        {
            foreach (var a in variant.Attributes())
            {
                var old = element.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(a.Name.LocalName, StringComparison.OrdinalIgnoreCase));
                if (old == null) { element.Add(new XAttribute(a)); continue; }
                float.TryParse(old.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out float before);
                if ((a.Value.StartsWith("*") || a.Value.StartsWith("+")) && float.TryParse(a.Value.Substring(1), NumberStyles.Any, CultureInfo.InvariantCulture, out float by))
                {
                    old.Value = (a.Value[0] == '*' ? before * by : before + by).ToString("G", CultureInfo.InvariantCulture);
                }
                else { old.Value = a.Value; }
            }
            var gone = new List<XElement>();
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var originals = element.Elements().ToList();
            foreach (var child in variant.Elements())
            {
                string name = child.Name.LocalName;
                if (name.Equals("clear", StringComparison.OrdinalIgnoreCase))
                {
                    gone.AddRange(originals);
                    foreach (var after in child.ElementsAfterSelf()) { element.Add(new XElement(after)); }
                    break;
                }
                if (name.Equals("clearall", StringComparison.OrdinalIgnoreCase))
                {
                    gone.AddRange(originals.Where(o => child.Elements().Any(c => WeaponReader.Is(o, c.Name.LocalName))));
                    continue;
                }
                counts.TryGetValue(name, out int n);
                counts[name] = n + 1;
                var same = originals.Where(o => WeaponReader.Is(o, name)).Skip(n).FirstOrDefault();
                if (same == null) { element.Add(new XElement(child)); }
                else if (!child.HasAttributes && !child.HasElements) { gone.Add(same); }
                else { Replace(same, child); }
            }
            foreach (var e in gone.Distinct()) { if (e.Parent != null) { e.Remove(); } }
        }
    }
}
