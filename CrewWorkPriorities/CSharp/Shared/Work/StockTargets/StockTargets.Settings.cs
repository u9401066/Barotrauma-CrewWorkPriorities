// 2.22.1 P3: <HomeStock> in priorities.xml, read over StockRules.Defaults (SPEC §6.1).
// 2.22.10.2 K5 (SPEC-2.22.10.2 §2 K5.1): <HomeStock append="true"> adds the <Target> children to the defaults (a child with a
// default's kind, variant and side takes that default's place); the targets in force are the configured ones plus the surgical
// rows <StockFixes surgical> appends (SurgicalStock.Refresh, never replacing any).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The stock targets' settings.</summary>
    internal static partial class StockTargets
    {
        /// <summary>&lt;HomeStock&gt;: the targets (no &lt;Target&gt; children: StockRules.Defaults) and how many jobs run at once.</summary>
        internal static class Settings
        {
            /// <summary>The targets read from &lt;HomeStock&gt; (the defaults, the &lt;Target&gt; children, or both with append).</summary>
            public static List<StockTarget> Configured = new List<StockTarget>(StockRules.Defaults);
            /// <summary>
            /// The targets in force: <see cref="Configured"/>, then the surgical rows (2.22.10.2 K5, &lt;StockFixes surgical&gt;). A new
            /// list whenever either changes (the count's row pool starts over with it).
            /// </summary>
            public static List<StockTarget> Targets = Configured;
            /// <summary>What the station keeps of a kind it has no target of its own for, when the sub draws from it.</summary>
            public static int StationKeep = 1;
            /// <summary>Move and draw jobs offered at once (crafts: one per fabricator).</summary>
            public static int MaxJobs = 4;
            /// <summary>
            /// 2.22.10.2 C0 contract (K5 fills, SPEC-2.22.10.2 §2 K5.1): &lt;HomeStock append="true"&gt;, the &lt;Target&gt; children add to
            /// StockRules.Defaults instead of replacing them (false, the default: they replace them, as before). Read here; K5 applies it.
            /// </summary>
            public static bool Append;

            /// <summary>Reads &lt;HomeStock stationkeep maxjobs append&gt; and its &lt;Target&gt; children.</summary>
            public static void Load(SectionReader r)
            {
                StationKeep = r.Int("stationkeep", 1, 0, 50);
                MaxJobs = r.Int("maxjobs", 4, 1, 20);
                Append = r.Bool("append", false);
                var targets = new List<StockTarget>();
                foreach (var e in r.Children("Target"))
                {
                    if (Read(r, e) is StockTarget t) { targets.Add(t); }
                }
                Configured = targets.Count == 0 ? new List<StockTarget>(StockRules.Defaults) : Append ? WithDefaults(targets) : targets;
                Targets = Configured;
            }

            /// <summary>
            /// 2.22.10.2 K5 (append): the defaults with the &lt;Target&gt; children after them; a child with a default's key (kind,
            /// variant, side) takes that default's place, so no stock is counted twice.
            /// </summary>
            private static List<StockTarget> WithDefaults(List<StockTarget> targets)
            {
                var list = new List<StockTarget>(StockRules.Defaults);
                foreach (var t in targets)
                {
                    int at = list.FindIndex(d => d.Key == t.Key);
                    if (at >= 0) { list[at] = t; } else { list.Add(t); }
                }
                return list;
            }

            /// <summary>
            /// 2.22.10.2 K5: the targets in force become <see cref="Configured"/> followed by <paramref name="extra"/> (SurgicalStock's
            /// rows; none: the configured list itself; 2.23.0: and the household's rows, <see cref="House"/>). A row whose key a configured target has already is left out (the
            /// player's own target wins). Called only when the surgical rows changed.
            /// </summary>
            internal static void WithExtra(List<StockTarget> extra)
            {
                lastExtra = extra;
                if ((extra == null || extra.Count == 0) && House.Count == 0)
                {
                    Targets = Configured;
                    return;
                }
                var list = new List<StockTarget>(Configured);
                void Append(List<StockTarget> rows)
                {
                    foreach (var t in rows)
                    {
                        if (list.FindIndex(c => c.Key == t.Key) < 0) { list.Add(t); }
                    }
                }
                if (extra != null) { Append(extra); }
                Append(House);
                Targets = list;
            }

            /// <summary>The surgical rows last appended (<see cref="WithHouse"/> keeps them).</summary>
            private static List<StockTarget> lastExtra;

            /// <summary>2.23.0 K3: the household's rows (the cleaning's sprayer), appended after the surgical ones; none by default.</summary>
            internal static readonly List<StockTarget> House = new List<StockTarget>();

            /// <summary>
            /// 2.23.0 K3: the household's rows become <paramref name="rows"/>, and the targets in force are built again when that
            /// changes them (or a settings load dropped them). Asked every few seconds; no change: nothing is built.
            /// </summary>
            internal static void WithHouse(List<StockTarget> rows)
            {
                bool same = rows.Count == House.Count;
                for (int i = 0; same && i < rows.Count; i++)
                {
                    string key = rows[i].Key;
                    same = House[i].Key == key && Targets.FindIndex(t => t.Key == key) >= 0;
                }
                if (same) { return; }
                House.Clear();
                House.AddRange(rows);
                WithExtra(lastExtra);
            }

            /// <summary>One &lt;Target kind side per count extra craft life label item make&gt;; null (with a warning) when it can't be one.</summary>
            private static StockTarget? Read(SectionReader r, System.Xml.Linq.XElement e)
            {
                string Attr(string name) => e.Attribute(name)?.Value?.Trim() ?? "";
                var kind = StockRules.KindOf(Attr("kind"));
                if (kind == null)
                {
                    r.Warn($"HomeStock：<Target kind=\"{Attr("kind")}\"> 不認得（suits、o2、weldfuel、extinguisher、fuelrods、cells、fuel、material），略過");
                    return null;
                }
                string item = Attr("item");
                if (kind == StockKind.Material && item.Length == 0)
                {
                    r.Warn("HomeStock：<Target kind=\"material\"> 要寫 item（物品 ID 或標籤），略過");
                    return null;
                }
                var scale = StockRules.ScaleOf(Attr("per"));
                if (scale == null)
                {
                    r.Warn($"HomeStock：<Target per=\"{Attr("per")}\"> 不認得（crew、suit、machine 或不寫），當成固定數量");
                    scale = TargetScale.Fixed;
                }
                var side = Attr("side").Equals("station", StringComparison.OrdinalIgnoreCase) ? HomeSide.Station : HomeSide.Sub;
                // count: per unit of the scale (a fixed target: the count itself); extra: added on top.
                float per = Math.Clamp(Config.GetFloat(e, "count", scale == TargetScale.Fixed ? 0f : 1f), 0f, 20f);
                int extra = (int)Math.Clamp(Config.GetFloat(e, "extra", 0f), 0f, 99f);
                if (scale == TargetScale.Fixed)
                {
                    extra = Math.Min(99, extra + (int)Math.Round(per));
                    per = 0f;
                }
                bool craft = !Attr("craft").Equals("false", StringComparison.OrdinalIgnoreCase) && side == HomeSide.Sub;
                bool life = Attr("life").Equals("true", StringComparison.OrdinalIgnoreCase);
                string make = Attr("make");
                if (item.Length > 0) { r.WarnUnknownItems(new[] { item.ToIdentifier() }, "Target"); }
                if (make.Length > 0) { r.WarnUnknownItems(new[] { make.ToIdentifier() }, "Target"); }
                string label = Attr("label");
                if (label.Length == 0) { label = item.Length > 0 && ItemPrefab.Prefabs.TryGet(item.ToIdentifier(), out var p) ? p.Name.Value : Attr("kind"); }
                return new StockTarget(kind.Value, item, side, scale.Value, per, extra, craft, life, label, make);
            }
        }
    }
}
