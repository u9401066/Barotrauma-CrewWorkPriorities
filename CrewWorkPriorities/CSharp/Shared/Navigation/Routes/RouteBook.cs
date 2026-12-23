using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 船內路線記憶 (2.23.1, &lt;SelfRescue routes&gt;): what the crew learned about our own sub's waypoints, and what the player told
    /// it with cwp_route, kept over rounds in ModConfigs/CrewWorkPriorities/routes.xml by the sub's name and the points' places
    /// (their ids change with every load). A stretch that keeps catching bots gets dearer for our bots' paths, so another way
    /// that isn't much longer is taken; a stretch the player blocks is taken only when there is no other; two points the player
    /// links are linked. Waypoint links are part of a saved sub (WayPoint.Save writes linkedTo), so the links are an overlay:
    /// every way a loaded sub becomes a file goes through Submarine.SaveToXElement, which runs without them
    /// (<see cref="SavePrefix"/>, <see cref="SaveFinalizer"/>), and the round's end takes them off before the campaign saves.
    /// </summary>
    internal static partial class RouteBook
    {
        internal static Module Register() => new Module("船內路線記憶")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Begin = Begin,
            Patches = p => p.Patch(typeof(Submarine), "SaveToXElement", typeof(RouteBook), prefix: nameof(SavePrefix), finalizer: nameof(SaveFinalizer), args: new[] { typeof(System.Xml.Linq.XElement) })
        };

        /// <summary>What an entry is.</summary>
        private enum Kind { Learned, Block, Link }

        /// <summary>One stretch between two points.</summary>
        private sealed class Stretch
        {
            public Kind Kind;
            public string Sub;
            /// <summary>The two points' places in the sub file's coordinates.</summary>
            public Vector2 A, B;
            /// <summary>Learned: how often a bot got stuck on it, fading a little each round this sub is played.</summary>
            public float Count;
            /// <summary>This round's points (null: the sub isn't here, or was changed there).</summary>
            public WayPoint From, To;
            /// <summary>A link put in by us right now.</summary>
            public bool Linked;
        }

        /// <summary>Stuck this often on one stretch: it gets dearer.</summary>
        private const float LearnFrom = 3f;
        /// <summary>Metres of detour worth taking per time from then on, and at most.</summary>
        private const float CostEach = 25f;
        private const float CostMost = 200f;
        /// <summary>A blocked stretch (still taken with no other way: nobody is shut in).</summary>
        private const float BlockCost = 2000f;
        /// <summary>What is left of a count after a round (a stretch gone round for some rounds is tried again).</summary>
        private const float Fade = 0.8f;
        private const float Forgotten = 0.5f;
        private const float CountMost = 12f;
        /// <summary>A point is the same one within this (px).</summary>
        private const float SamePlace = 5f;
        private const double Settle = 3.0;

        private static List<Stretch> stretches => Mine.stretches;
        private static Dictionary<EntityPair, float> costs => Mine.costs;
        private static ref bool resolved => ref Mine.resolved;
        private static ref bool dirty => ref Mine.dirty;
        /// <summary>2.25.0: this round's book holds what the file had. Never written back without it.</summary>
        private static ref bool read => ref Mine.read;
        /// <summary>The subs whose entries have faded this round (<see cref="Age"/>).</summary>
        private static HashSet<string> aged => Mine.aged;
        private static ref int stripped => ref Mine.stripped;

        private static bool On => SelfRescue.Settings.Routes && SelfRescue.Settings.Enabled;

        /// <summary>A new round.</summary>
        public static void Reset()
        {
            Unlink();
            stretches.Clear();
            spots.Clear();
            costs.Clear();
            aged.Clear();
            resolved = dirty = read = false;
            stripped = 0;
        }

        /// <summary>A round starts: the book is read again, its points are found once the sub is here.</summary>
        private static void Begin()
        {
            if (On && Config.IsAuthority) { Load(); }
        }

        /// <summary>LuaCs "roundEnd", before the campaign saves: the links are off for good, the book is written.</summary>
        internal static void RoundEnding()
        {
            Unlink();
            costs.Clear();
            if (!On || !Config.IsAuthority || !resolved) { return; }
            KeepSpots();
            Save();
        }

        private static void Update()
        {
            if (!Config.IsAuthority || !Config.Enabled) { return; }
            if (!On)
            {
                if (resolved)
                {
                    Unlink();
                    costs.Clear();
                    resolved = false;
                }
                return;
            }
            // R20 hold: the sub's first seconds
            if (resolved || Submarine.MainSub == null || GameClock.Now - WorldState.RoundStart < Settle) { return; }
            Resolve();
        }

        /// <summary>A point's place in its sub's file.</summary>
        private static Vector2 PlaceOf(WayPoint w) => w.Position - w.Submarine.HiddenSubPosition;

        private static IEnumerable<Submarine> OurSubs() => Submarine.Loaded.Where(s => s?.Info != null && WorldState.IsCrewSub(s));

        /// <summary>Finds the book's points in the subs that are here, puts the links in and the costs on. Switched on mid-round, it is read first.</summary>
        private static void Resolve()
        {
            if (!read) { Load(); }
            resolved = true;
            foreach (var sub in OurSubs().ToList())
            {
                Age(sub.Info.Name);
                RecallSpots(sub);
                var here = stretches.Where(s => s.Sub == sub.Info.Name).ToList();
                if (here.Count == 0) { continue; }
                var points = WayPoint.WayPointList.Where(w => w.Submarine == sub && w.SpawnType == SpawnType.Path).ToList();
                foreach (var s in here)
                {
                    s.From = At(points, s.A);
                    s.To = At(points, s.B);
                }
                int known = here.Count(s => s.From != null && s.To != null);
                Log.Detail(LogArea.Movement, $"[CWP 路網] {sub.Info.Name} 的路線記憶：{here.Count} 段（容易卡 {here.Count(s => s.Kind == Kind.Learned)}、你封的 {here.Count(s => s.Kind == Kind.Block)}、" +
                    $"你接的 {here.Count(s => s.Kind == Kind.Link)}）{(known < here.Count ? $"，{here.Count - known} 段的路點不在了（改過船？）" : "")}");
            }
            Apply();
        }

        private static WayPoint At(List<WayPoint> points, Vector2 place) => points.FirstOrDefault(w => Vector2.DistanceSquared(PlaceOf(w), place) <= SamePlace * SamePlace);

        /// <summary>The links and the costs from the entries whose points are here.</summary>
        private static void Apply()
        {
            costs.Clear();
            foreach (var s in stretches)
            {
                if (s.From == null || s.To == null || s.From.Removed || s.To.Removed) { continue; }
                switch (s.Kind)
                {
                    case Kind.Link:
                        if (!s.Linked && !s.From.linkedTo.Contains(s.To) && !s.To.linkedTo.Contains(s.From))
                        {
                            s.From.ConnectTo(s.To);
                            s.Linked = true;
                        }
                        break;
                    case Kind.Block:
                        costs[(s.From, s.To)] = costs[(s.To, s.From)] = BlockCost;
                        break;
                    case Kind.Learned when s.Count >= LearnFrom && !costs.ContainsKey((s.From, s.To)):
                        costs[(s.From, s.To)] = CostOf(s.Count);
                        break;
                }
            }
        }

        private static float CostOf(float count) => count < LearnFrom ? 0f : Math.Min(CostMost, CostEach * (count - LearnFrom + 1f));

        private static void Unlink()
        {
            foreach (var s in stretches)
            {
                if (s.Linked && !s.From.Removed && !s.To.Removed) { s.From.RemoveConnectionTo(s.To); }
                s.Linked = false;
            }
        }

        /// <summary>Some stretch costs more.</summary>
        internal static bool Any => costs.Count > 0;

        /// <summary>From <see cref="SelfRescue.NodePenaltyPostfix"/>: what this stretch costs our bots on top (metres; 0 for nearly all).</summary>
        internal static float Cost(WayPoint from, WayPoint to) => from != null && to != null && costs.TryGetValue((from, to), out float cost) ? cost : 0f;

        /// <summary>From <see cref="Unstuck"/>: a bot of ours got stuck aboard on its way along a path.</summary>
        internal static void Stuck(Character bot, SteeringPath path)
        {
            if (!On || !resolved || path == null || path.Unreachable || !WorldState.IsCrewSub(bot.Submarine)) { return; }
            var from = path.PrevNode ?? path.CurrentNode;
            var to = path.PrevNode != null ? path.CurrentNode : path.NextNode;
            if (from == null || to == null || from.Submarine != bot.Submarine || to.Submarine != bot.Submarine) { return; }
            var s = stretches.FirstOrDefault(x => x.Kind == Kind.Learned && x.From == from && x.To == to);
            if (s == null)
            {
                s = new Stretch { Kind = Kind.Learned, Sub = bot.Submarine.Info.Name, A = PlaceOf(from), B = PlaceOf(to), From = from, To = to };
                stretches.Add(s);
            }
            float before = CostOf(s.Count);
            s.Count = Math.Min(s.Count + 1f, CountMost);
            dirty = true;
            if (CostOf(s.Count) <= before) { return; }
            Apply();
            if (before <= 0f)
            {
                Log.Key(LogArea.Movement, $"[CWP 路網] {bot.Submarine.Info.Name} 的{Storage.HullName(from.CurrentHull)}這一段（#{from.ID} → #{to.ID}）已經卡了 {s.Count:0} 次 → " +
                    "有別的路就走別的路，下一回合也記得（cwp_route list 看清單、unblock 清掉）", Color.Orange);
            }
        }

        private static ref int saving => ref Mine.saving;
        private static List<Stretch> off => Mine.off;

        /// <summary>
        /// Prefix of Submarine.SaveToXElement, the one place a loaded sub is written (a SubmarineInfo made from a sub, TrySaveAs,
        /// LinkedSubmarine.Save for a docked shuttle: all of them call it): our links are taken out of the points' lists, without
        /// telling the path finders, which keep theirs.
        /// </summary>
        public static void SavePrefix()
        {
            if (saving++ > 0) { return; }
            off.Clear();
            foreach (var s in stretches)
            {
                if (!s.Linked) { continue; }
                s.From.linkedTo.Remove(s.To);
                s.To.linkedTo.Remove(s.From);
                off.Add(s);
                stripped++;
            }
        }

        /// <summary>Its finalizer (also when the save threw): the links are back.</summary>
        public static void SaveFinalizer()
        {
            if (--saving > 0) { return; }
            saving = 0;
            foreach (var s in off)
            {
                if (!s.Linked || s.From.Removed || s.To.Removed) { continue; }
                if (!s.From.linkedTo.Contains(s.To)) { s.From.linkedTo.Add(s.To); }
                if (!s.To.linkedTo.Contains(s.From)) { s.To.linkedTo.Add(s.From); }
            }
            off.Clear();
        }

        /// <summary>For cwp_status.</summary>
        public static string Summary() => !On ? "船內路線記憶：關閉"
            : $"船內路線記憶：容易卡的 {stretches.Count(s => s.Kind == Kind.Learned)} 段（{stretches.Count(s => s.Kind == Kind.Learned && s.Count >= LearnFrom)} 段加了路程）、" +
              $"你封的 {stretches.Count(s => s.Kind == Kind.Block)}、你接的 {stretches.Count(s => s.Kind == Kind.Link)}{(stripped > 0 ? $"｜存檔時拿掉再接回 {stripped} 次" : "")}";
    }
}
