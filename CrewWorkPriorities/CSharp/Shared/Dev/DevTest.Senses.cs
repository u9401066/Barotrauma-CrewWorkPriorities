using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Scenarios for the senses: smoke from a fire two rooms away, an explosion and a hit on the hull out of sight.</summary>
    internal static partial class DevTest
    {
        private static IEnumerable<Hull> Neighbours(Hull hull) => hull.ConnectedGaps
            .Where(g => g != null && g.IsRoomToRoom)
            .Select(g => (g.linkedTo[0] == hull ? g.linkedTo[1] : g.linkedTo[0]) as Hull)
            .Where(h => h != null && h.Submarine == hull.Submarine);

        private static bool QuietRoom(Hull h, HashSet<Hull> watched) =>
            h.Submarine == Submarine.MainSub && !h.IsWetRoom && !Escort.IsExit(h) && h.FireSources.Count == 0 && h.WaterPercentage < 5f && !watched.Contains(h);

        /// <summary>
        /// A fire two rooms away from the bots, in rooms no smoke detector watches: does the smoke reach them, does
        /// someone go and look, follow it and find the fire? "closed": the burning room's doors shut (smoke only seeps
        /// through). "off": no smell, for comparison (found only by someone passing, or not at all).
        /// </summary>
        private static void SmokeScenario(string[] parts)
        {
            bool closed = parts.Contains("closed"), off = parts.Contains("off");
            var bots = ManagedBots().Where(c => c.CurrentHull != null).ToList();
            var watched = new HashSet<Hull>(Awareness.SmokeDetectorRooms());
            Hull fire = null, middle = null, crew = null;
            foreach (var r in Hull.HullList.Where(h => QuietRoom(h, watched) && h.Rect.Width > 250).OrderByDescending(h => h.Rect.Width))
            {
                foreach (var n in Neighbours(r).Where(h => QuietRoom(h, watched)))
                {
                    crew = Neighbours(n).FirstOrDefault(m => m != r && QuietRoom(m, watched) && !Neighbours(m).Contains(r));
                    if (crew != null)
                    {
                        middle = n;
                        break;
                    }
                }
                if (crew != null)
                {
                    fire = r;
                    break;
                }
            }
            if (fire == null || bots.Count < 2) { Log("要有三個相連、沒有煙霧偵測器的乾燥房間和兩個 bot", Color.Orange); return; }
            // Everyone who could see the fire room waits in the far one instead.
            foreach (var c in bots.Where(c => c.CurrentHull == fire || c.CurrentHull == middle).Append(bots[0]).Distinct()) { c.TeleportTo(crew.WorldPosition); }
            foreach (var gap in fire.ConnectedGaps.Concat(middle.ConnectedGaps))
            {
                if (gap?.ConnectedDoor is not Door door) { continue; }
                bool open = !(closed && gap.linkedTo.Contains(fire));
                door.TrySetState(open, isNetworkMessage: false, sendNetworkMessage: true);
            }
            bool smell = Senses.Settings.Smell;
            Senses.Settings.Smell = !off;
            foreach (var c in bots) { c.GodMode = true; }
            Log($"情境 smoke（{(closed ? "起火房間的門關著" : "門都開著")}{(off ? "，沒有煙味" : "")}）：{Storage.HullName(fire)} 起火，經過 {Storage.HullName(middle)}，" +
                $"bot 在 {Storage.HullName(crew)}（{string.Join("、", bots.Where(c => c.CurrentHull == crew).Select(c => c.Name))}）；有煙霧偵測器的房間 {watched.Count} 個");
            After(2, "smoke start", () => new FireSource(new Vector2(fire.WorldRect.X + fire.WorldRect.Width / 2f, fire.WorldRect.Y - fire.WorldRect.Height + 20f), fire));
            double smelled = -1, sent = -1, known = -1, outAt = -1;
            for (int t = 3; t <= 150; t++)
            {
                int sec = t - 2;
                After(t, "smoke watch", () =>
                {
                    var clue = Awareness.Clues.FirstOrDefault(k => k.Kind == Awareness.ClueKind.Smoke);
                    if (smelled < 0 && clue != null) { smelled = sec; }
                    if (sent < 0 && clue?.Investigator != null) { sent = sec; }
                    if (known < 0 && Awareness.Known(Awareness.Kind.Fire, fire)) { known = sec; }
                    if (known >= 0 && outAt < 0 && fire.FireSources.Count == 0) { outAt = sec; }
                    if (sec % 10 == 0)
                    {
                        Log($"情境 smoke +{sec}s：煙 {Storage.HullName(fire)} {Senses.Smoke(fire):0.00}／{Storage.HullName(middle)} {Senses.Smoke(middle):0.00}／" +
                            $"{Storage.HullName(crew)} {Senses.Smoke(crew):0.00}｜火 {fire.FireSources.Sum(f => f.Size.X):0}px｜{Investigation.Summary()}");
                    }
                    if (sec == 148)
                    {
                        Senses.Settings.Smell = smell;
                        foreach (var c in bots) { c.GodMode = false; }
                        // The control run leaves a fire nobody knows of: put it out.
                        foreach (var fs in fire.FireSources.ToList()) { fs.Remove(); }
                        Log($"情境 smoke 結果：聞到 {Seconds(smelled)}、派人 {Seconds(sent)}、看到火 {Seconds(known)}、滅掉 {Seconds(outAt)}" +
                            $"｜{(clue != null ? $"線索：{clue.Outcome ?? "未解決"}" : "沒有線索")}", known >= 0 ? Color.LightGreen : Color.Orange);
                    }
                });
            }
        }

        private static string Seconds(double s) => s < 0 ? "沒有" : $"{s:0} 秒";

        /// <summary>
        /// A harmless explosion ("blast") or a hit on the outer hull ("knock") in a room nobody is in or can see: who
        /// heard it, does someone go and look, and what does it say?
        /// </summary>
        private static void NoiseScenario(string[] parts, bool blast)
        {
            var bots = ManagedBots().Where(c => c.CurrentHull != null).ToList();
            var seen = new HashSet<Hull>(bots.SelectMany(c => (c.AIController as HumanAIController)?.VisibleHulls ?? Enumerable.Empty<Hull>()).Concat(bots.Select(c => c.CurrentHull)));
            var room = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && !seen.Contains(h) && !h.IsWetRoom && h.WaterPercentage < 5f)
                .OrderBy(h => bots.Min(c => Vector2.Distance(c.WorldPosition, h.WorldPosition))).FirstOrDefault();
            if (room == null) { Log("要有一個沒人看得到的房間", Color.Orange); return; }
            string name = blast ? "blast" : "knock";
            // The clue is looked up by when, not where: a hit on the outer wall may count for the room next to it.
            double start = Timing.TotalTime;
            if (blast)
            {
                // No damage, a little push: harmless, but not a mere sound effect (those aren't heard as explosions).
                new Explosion(400f, 10f, 0f, 0f, 0f).Explode(room.WorldPosition, null);
            }
            else
            {
                var wall = new Vector2(room.WorldRect.X, room.WorldRect.Y - room.WorldRect.Height / 2f);
                Senses.MakeNoise(Senses.NoiseKind.Knock, wall, room.Submarine, Senses.Settings.Knock, "測試敲擊");
            }
            Log($"情境 {name}：{Storage.HullName(room)}（沒人看得到；最近的 bot {bots.Min(c => Vector2.Distance(c.WorldPosition, room.WorldPosition)) / 100f:0.0} 公尺）");
            bool done = false;
            for (int t = 2; t <= 60; t += 2)
            {
                int sec = t;
                After(t, $"{name} watch", () =>
                {
                    var kind = blast ? Awareness.ClueKind.Blast : Awareness.ClueKind.Knock;
                    var clue = Awareness.Clues.FirstOrDefault(k => k.Kind == kind && k.First >= start - 0.5);
                    if (done) { return; }
                    done = clue?.Resolved == true;
                    if (sec % 10 == 0 || done)
                    {
                        Log($"情境 {name} +{sec}s：{(clue == null ? "沒人聽到" : $"{clue.Knowers.Count} 人知道，{(clue.Investigator != null ? $"{clue.Investigator.Name} 去看" : "沒人去")}，{clue.Outcome ?? "還沒看"}")}｜{Investigation.Summary()}",
                            clue?.Resolved == true ? Color.LightGreen : (Color?)null);
                    }
                });
            }
        }
    }
}
