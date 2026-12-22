using Barotrauma;
using Barotrauma.Networking;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>cwp_route: the book read and changed during the round, where the host's character stands.</summary>
    internal static partial class RouteBook
    {
        /// <summary>A stretch is "here" within this of the player (px).</summary>
        private const float Here = 300f;
        /// <summary>Two points farther apart than this are never linked.</summary>
        private const float LinkMost = 600f;

        private const string Usage = "cwp_route list（清單）、block（封掉你站的那一段）、unblock [編號]（清掉那一段）、link（把你身邊最近兩個沒相連的路點接起來）、clear（清掉這艘船的全部）";

        /// <summary>The console command, sent by <paramref name="sender"/> (null: typed at the host); its answer.</summary>
        internal static string Command(string args, Client sender = null)
        {
            if (!On) { return "[CWP 路網] <SelfRescue routes> 關著"; }
            if (Submarine.MainSub == null || !resolved) { return "[CWP 路網] 回合開始幾秒後才能用"; }
            var words = (args ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string verb = words.Length > 0 ? words[0].ToLowerInvariant() : "list";
            string number = words.Length > 1 ? words[1] : null;
            string answer = verb switch
            {
                "list" => List(),
                "block" => Block(sender),
                "unblock" => Unblock(number, sender),
                "link" => Link(sender),
                "clear" => Clear(),
                _ => Usage
            };
            return "[CWP 路網] " + answer;
        }

        private static List<Stretch> Ours()
        {
            var names = OurSubs().Select(s => s.Info.Name).ToHashSet();
            return stretches.Where(s => names.Contains(s.Sub)).ToList();
        }

        private static string List()
        {
            var ours = Ours();
            var kept = spots.Where(s => OurSubs().Any(x => x.Info.Name == s.Sub)).ToList();
            if (ours.Count + kept.Count == 0) { return "這艘船還沒有記下任何路段。" + Usage; }
            var sb = new StringBuilder($"{ours.Count} 段：");
            for (int i = 0; i < ours.Count; i++) { sb.Append($"\n  {i + 1}. {Words(ours[i])}"); }
            foreach (var s in kept)
            {
                sb.Append($"\n  ・（{s.At.X:0},{s.At.Y:0}）：{(s.Pushed ? "推一下就過的地方" : "")}{(s.Pickups > 0 ? $"去撿東西會出不來（{s.Pickups} 次）" : "")}，{s.Rounds} 回合前");
            }
            return sb.ToString();
        }

        private static string Words(Stretch s)
        {
            string where = s.From == null || s.To == null ? $"{s.Sub}（路點不在了）"
                : $"{Storage.HullName(s.From.CurrentHull)} #{s.From.ID} → {Storage.HullName(s.To.CurrentHull)} #{s.To.ID}";
            float cost = CostOf(s.Count);
            return s.Kind switch
            {
                Kind.Block => $"{where}：你封的（沒有別的路才走）",
                Kind.Link => $"{where}：你接的（只在回合中，不寫進船的檔案）",
                _ => $"{where}：卡過 {s.Count:0.#} 次{(cost > 0f ? $"，多算 {cost:0} 公尺的路" : "，還不到 3 次，照走")}"
            };
        }

        /// <summary>The character of who asks, aboard one of our subs; else why not.</summary>
        private static Character Standing(Client sender, out string why)
        {
            var c = HomeLoop.Asker(sender);
            why = c == null ? "找不到你的角色" : c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine) ? "要站在我們的船裡" : null;
            return why == null ? c : null;
        }

        private static IEnumerable<WayPoint> Points(Submarine sub) => WayPoint.WayPointList.Where(w => w.Submarine == sub && w.SpawnType == SpawnType.Path && w.CurrentHull != null);

        private static float DistanceTo(Vector2 p, WayPoint a, WayPoint b)
        {
            Vector2 ab = b.WorldPosition - a.WorldPosition;
            float t = ab.LengthSquared() < 1f ? 0f : MathHelper.Clamp(Vector2.Dot(p - a.WorldPosition, ab) / ab.LengthSquared(), 0f, 1f);
            return Vector2.Distance(p, a.WorldPosition + ab * t);
        }

        private static string Block(Client sender)
        {
            if (Standing(sender, out string why) is not Character c) { return why; }
            WayPoint from = null, to = null;
            float nearest = Here;
            foreach (var a in Points(c.Submarine))
            {
                foreach (var b in a.linkedTo.OfType<WayPoint>())
                {
                    if (b.CurrentHull == null || b.Submarine != a.Submarine) { continue; }
                    float d = DistanceTo(c.WorldPosition, a, b);
                    if (d >= nearest) { continue; }
                    nearest = d;
                    from = a;
                    to = b;
                }
            }
            if (from == null) { return "你身邊 3 公尺內沒有路段"; }
            Drop(stretches.Where(s => Same(s, from, to)));
            return Add(Kind.Block, from, to);
        }

        private static string Link(Client sender)
        {
            if (Standing(sender, out string why) is not Character c) { return why; }
            var near = Points(c.Submarine).Select(w => (Point: w, Away: Vector2.Distance(w.WorldPosition, c.WorldPosition)))
                .Where(p => p.Away < LinkMost).OrderBy(p => p.Away).Take(12).ToList();
            // The two nearest that aren't linked yet and see each other (never through a wall or a shut door).
            foreach (var pair in near.SelectMany((p, i) => near.Skip(i + 1).Select(q => (A: p, B: q))).OrderBy(p => p.A.Away + p.B.Away))
            {
                WayPoint a = pair.A.Point, b = pair.B.Point;
                if (a.linkedTo.Contains(b) || b.linkedTo.Contains(a) || Vector2.Distance(a.Position, b.Position) > LinkMost) { continue; }
                if (Submarine.PickBody(ConvertUnits.ToSimUnits(a.Position), ConvertUnits.ToSimUnits(b.Position), collisionCategory: Physics.CollisionWall) != null) { continue; }
                return Add(Kind.Link, a, b);
            }
            return "你身邊沒有「還沒相連、中間又沒有牆」的兩個路點";
        }

        private static bool Same(Stretch s, WayPoint a, WayPoint b) => (s.From == a && s.To == b) || (s.From == b && s.To == a);

        private static string Add(Kind kind, WayPoint from, WayPoint to)
        {
            var s = new Stretch { Kind = kind, Sub = from.Submarine.Info.Name, A = PlaceOf(from), B = PlaceOf(to), From = from, To = to };
            stretches.Add(s);
            return Changed($"記下了：{Words(s)}");
        }

        private static string Unblock(string number, Client sender)
        {
            var ours = Ours();
            Stretch s = null;
            if (int.TryParse(number, out int n)) { s = n >= 1 && n <= ours.Count ? ours[n - 1] : null; }
            else if (Standing(sender, out string why) is Character c)
            {
                s = ours.Where(x => x.From != null && x.To != null && DistanceTo(c.WorldPosition, x.From, x.To) < Here)
                    .OrderBy(x => DistanceTo(c.WorldPosition, x.From, x.To)).FirstOrDefault();
            }
            else { return why; }
            if (s == null) { return "沒有這一段（cwp_route list 看編號）"; }
            string text = Words(s);
            Drop(new[] { s });
            return Changed($"清掉了：{text}");
        }

        private static string Clear()
        {
            var ours = Ours();
            Drop(ours);
            var names = OurSubs().Select(x => x.Info.Name).ToHashSet();
            int places = spots.RemoveAll(s => names.Contains(s.Sub));
            Unstuck.ForgetPushes();
            return Changed($"這艘船的路線記憶清空了（{ours.Count} 段、{places} 個地方）");
        }

        private static void Drop(IEnumerable<Stretch> which)
        {
            foreach (var s in which.ToList())
            {
                if (s.Linked) { s.From.RemoveConnectionTo(s.To); }
                s.Linked = false;
                stretches.Remove(s);
            }
        }

        /// <summary>The change takes effect now and is written; the bots look for their ways again.</summary>
        private static string Changed(string text)
        {
            dirty = true;
            Apply();
            foreach (var c in Character.CharacterList)
            {
                if (c.IsBot && !c.Removed && Config.IsManagedBot(c) && c.AIController is HumanAIController ai) { ai.PathSteering?.ResetPath(); }
            }
            string problem = Save();
            Log.Key(LogArea.Movement, $"[CWP 路網] {text}");
            return problem == null ? text : $"{text}（這回合有效，但存不起來：{problem}）";
        }
    }
}
