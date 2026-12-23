using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The book's file (host only, read at the round start or when it is switched on, written at its end and by cwp_route): one list for all subs, by their names.</summary>
    internal static partial class RouteBook
    {
        private const string FileName = "routes.xml";
        /// <summary>A place where pushes helped is forgotten after this many rounds on its sub without one.</summary>
        private const int SpotRounds = 10;
        /// <summary>Two places this near (px) are one.</summary>
        private const float SpotNear = 150f;

        /// <summary>A place on a sub where a push freed someone, or where picking things up traps bots (Unstuck's memory, kept).</summary>
        private sealed class Spot
        {
            public string Sub;
            public Vector2 At;
            public bool Pushed;
            public int Pickups;
            public int Rounds;
        }

        private static List<Spot> spots => Mine.spots;
        /// <summary>The file was there and could not be read: it is not written over.</summary>
        private static ref bool unreadable => ref Mine.unreadable;

        private static void Load()
        {
            unreadable = false;
            read = true;
            string path = HostFiles.Path(FileName);
            try
            {
                if (!File.Exists(path)) { return; }
                foreach (var sub in XDocument.Load(path).Root?.Elements("Sub") ?? Enumerable.Empty<XElement>())
                {
                    string name = (string)sub.Attribute("name");
                    if (string.IsNullOrEmpty(name)) { continue; }
                    foreach (var e in sub.Elements("Stretch"))
                    {
                        if (!Enum.TryParse((string)e.Attribute("kind") ?? "", out Kind kind) || !Place(e, "from", out var a) || !Place(e, "to", out var b)) { continue; }
                        stretches.Add(new Stretch { Kind = kind, Sub = name, A = a, B = b, Count = Number(e, "count") });
                    }
                    foreach (var e in sub.Elements("Spot"))
                    {
                        if (!Place(e, "at", out var at)) { continue; }
                        spots.Add(new Spot { Sub = name, At = at, Pushed = (string)e.Attribute("pushed") == "true", Pickups = (int)Number(e, "pickups"), Rounds = (int)Number(e, "rounds") });
                    }
                }
            }
            catch (Exception e)
            {
                unreadable = true;
                stretches.Clear();
                spots.Clear();
                Log.Problem(LogArea.Movement, $"[CWP 路網] 讀不到路線記憶（{FileName}），這回合從頭記，也不覆寫它：{e.Message}");
            }
        }

        /// <summary>
        /// A round on this sub: what was learned about it fades once, and what faded away is forgotten. 2.25.1: only the sub
        /// that is played (every sub's memory used to fade at every round start, also in the editor's test).
        /// </summary>
        private static void Age(string sub)
        {
            if (!aged.Add(sub)) { return; }
            foreach (var s in stretches) { if (s.Sub == sub && s.Kind == Kind.Learned) { s.Count *= Fade; } }
            foreach (var s in spots) { if (s.Sub == sub) { s.Rounds++; } }
            int gone = stretches.RemoveAll(s => s.Sub == sub && s.Kind == Kind.Learned && s.Count < Forgotten) +
                spots.RemoveAll(s => s.Sub == sub && s.Rounds > SpotRounds);
            if (gone > 0) { dirty = true; }
        }

        private static bool Place(XElement e, string name, out Vector2 place)
        {
            place = Vector2.Zero;
            var parts = ((string)e.Attribute(name) ?? "").Split(',');
            if (parts.Length != 2 || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) { return false; }
            place = new Vector2(x, y);
            return true;
        }

        private static float Number(XElement e, string name) =>
            float.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0f && v < 1000f ? v : 0f;

        private static string Text(Vector2 v) => string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0}", v.X, v.Y);

        /// <summary>Writes the book; what went wrong, else null.</summary>
        private static string Save()
        {
            if (!HostFiles.MayWrite) { return "編輯器的測試不寫路線記憶"; }
            if (!read || unreadable) { return "這回合讀不到檔案，不覆寫"; }
            if (!dirty && stretches.Count == 0 && spots.Count == 0) { return null; }
            try
            {
                var root = new XElement("Routes");
                foreach (string name in stretches.Select(s => s.Sub).Concat(spots.Select(s => s.Sub)).Distinct().OrderBy(n => n, StringComparer.Ordinal))
                {
                    var sub = new XElement("Sub", new XAttribute("name", name));
                    foreach (var s in stretches.Where(s => s.Sub == name))
                    {
                        var e = new XElement("Stretch", new XAttribute("kind", s.Kind.ToString()), new XAttribute("from", Text(s.A)), new XAttribute("to", Text(s.B)));
                        if (s.Kind == Kind.Learned) { e.Add(new XAttribute("count", s.Count.ToString("0.##", CultureInfo.InvariantCulture))); }
                        sub.Add(e);
                    }
                    foreach (var s in spots.Where(s => s.Sub == name))
                    {
                        sub.Add(new XElement("Spot", new XAttribute("at", Text(s.At)), new XAttribute("pushed", s.Pushed ? "true" : "false"),
                            new XAttribute("pickups", s.Pickups), new XAttribute("rounds", s.Rounds)));
                    }
                    root.Add(sub);
                }
                Directory.CreateDirectory(HostFiles.Root);
                ConsumptionFile.WriteWhole(HostFiles.Path(FileName), root.ToString());
                dirty = false;
                return null;
            }
            catch (Exception e)
            {
                Log.Problem(LogArea.Movement, $"[CWP 路網] 寫不出路線記憶（{FileName}）：{e.Message}");
                return e.Message;
            }
        }

        /// <summary>The kept places of a sub go back into the stuck detection's memory.</summary>
        private static void RecallSpots(Submarine sub)
        {
            foreach (var s in spots.Where(s => s.Sub == sub.Info.Name)) { Unstuck.Recall(sub, s.At + sub.HiddenSubPosition, s.Pushed, s.Pickups); }
        }

        /// <summary>The round's end: the places the stuck detection learned this round join the kept ones.</summary>
        private static void KeepSpots()
        {
            foreach (var (sub, place, pushed, pickups) in Unstuck.Remembered())
            {
                Vector2 at = place - sub.HiddenSubPosition;
                var s = spots.FirstOrDefault(x => x.Sub == sub.Info.Name && Vector2.DistanceSquared(x.At, at) < SpotNear * SpotNear);
                if (s == null) { spots.Add(s = new Spot { Sub = sub.Info.Name, At = at }); }
                s.Pushed |= pushed;
                s.Pickups = Math.Max(s.Pickups, pickups);
                s.Rounds = 0;
                dirty = true;
            }
        }
    }
}
