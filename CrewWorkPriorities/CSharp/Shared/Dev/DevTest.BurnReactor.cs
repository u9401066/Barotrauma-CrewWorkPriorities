using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The burn scenario's set-up (DevTest.Burns): where the flames go for the reactor variants and "link", the reactor's
    /// delays, and what is sampled besides the meter (extinguishers being stowed, the blast).
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>Every early refusal still ends with a result line (live run 128: "burn reactor run" printed none and the suite timed out).</summary>
        private static void BurnSkipped(string why) => Log($"情境 burn 結果：略過（{why}）", Color.Orange);

        /// <summary>
        /// link: the widest dry room (300 px or more, not the reactor's) with an opening without a door to a dry room that
        /// has a boundary door of its own (K-01: the oxygen generator room and the ladder room next to it, door #501).
        /// </summary>
        private static Hull LinkRoom(Item reactorItem, out Hull neighbour)
        {
            neighbour = null;
            var reactorRoom = reactorItem?.CurrentHull;
            foreach (var h in Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && !Escort.IsExit(h) && h.FireSources.Count == 0 &&
                h.Rect.Width >= 300 && h != reactorRoom).OrderByDescending(h => h.Rect.Width))
            {
                foreach (var g in h.ConnectedGaps.Where(g => g != null && g.IsRoomToRoom && g.ConnectedDoor == null))
                {
                    var other = g.linkedTo.OfType<Hull>().FirstOrDefault(o => o != h);
                    if (other == null || other == reactorRoom || other.FireSources.Count > 0 || !DamageControl.MeantDry(other)) { continue; }
                    if (!FireSafety.BoundaryOf(h).Any(d => d.LinkedGap?.linkedTo.Contains(other) == true)) { continue; }
                    neighbour = other;
                    return h;
                }
            }
            return null;
        }

        /// <summary>
        /// run: the flames (30-50 px) go to the far end, away from the reactor, of its room or a room linked to it on the same
        /// floor (vanilla counts a linked room's fire as the room's own, and so does FireSafety.RunsReactor), the one with the
        /// most room between them and the reactor's sides: at least FireSafety.Clear's own rule (their reach plus the
        /// standoff and 50 px) and 20 px more. One flame in a room under 120 px. K-01's reactor nearly fills its room
        /// (live run 128: −101 px against a fixed 250): there the ladder room right of it.
        /// </summary>
        private static bool RunPlacement(Item reactorItem, out Hull fireRoom, out List<float> xs, out string why)
        {
            fireRoom = null;
            xs = new List<float>();
            why = null;
            var home = reactorItem.CurrentHull;
            float need = FireSafety.DamageRange(50f) + FireSafety.Settings.Standoff + 50f + 20f, best = float.NegativeInfinity, bestFar = 0f;
            int bestSide = 0, bestCount = 0;
            foreach (var h in new[] { home }.Concat(home.linkedTo.OfType<Hull>()).Distinct())
            {
                if (h.Submarine != home.Submarine || h.FireSources.Count > 0 || Math.Abs(FloorOf(h) - FloorOf(home)) > 40f) { continue; }
                int side = h == home ? (reactorItem.WorldPosition.X < h.WorldPosition.X ? 1 : -1) : Math.Sign(h.WorldPosition.X - reactorItem.WorldPosition.X);
                if (side == 0) { continue; }
                int count = h.Rect.Width < 120 ? 1 : 2;
                float far = h.Rect.Width < 70 ? h.WorldPosition.X : side > 0 ? h.WorldRect.Right - 35f : h.WorldRect.X + 35f;
                float near = far - side * 70f * (count - 1) - side * 25f;
                float clear = side > 0 ? near - reactorItem.WorldRect.Right : reactorItem.WorldRect.X - near;
                if (clear <= best) { continue; }
                (best, fireRoom, bestFar, bestSide, bestCount) = (clear, h, far, side, count);
            }
            if (fireRoom == null || best < need)
            {
                why = $"run：反應爐房和相連的房間最多離控制台 {best:0}px，要 {need:0}px";
                fireRoom = null;
                return false;
            }
            for (int k = 0; k < bestCount; k++) { xs.Add(bestFar - bestSide * 70f * k); }
            return true;
        }

        /// <summary>The rooms nobody may be in at the start of touch and run: the reactor's, those linked to it, and the flames' room.</summary>
        private static HashSet<Hull> ReactorRooms(Item reactorItem, Hull fireRoom)
        {
            var home = reactorItem.CurrentHull;
            var rooms = new HashSet<Hull> { home, fireRoom };
            rooms.UnionWith(home.linkedTo.OfType<Hull>());
            return rooms;
        }

        /// <summary>A room next to these without fire (a dry one first), to put the people from them in.</summary>
        private static Hull NextTo(HashSet<Hull> rooms) =>
            rooms.SelectMany(h => h.ConnectedGaps).Where(g => g != null && g.IsRoomToRoom).SelectMany(g => g.linkedTo).OfType<Hull>()
                .Where(h => !rooms.Contains(h) && h.FireSources.Count == 0 && h.Submarine == Submarine.MainSub)
                .OrderByDescending(DamageControl.MeantDry).FirstOrDefault();

        /// <summary>A spot to stand in the room: its path waypoint nearest the middle (not on a ladder), else its floor.</summary>
        private static Vector2 StandIn(Hull hull)
        {
            var spot = WayPoint.WayPointList.Where(w => w.CurrentHull == hull && w.SpawnType == SpawnType.Path)
                .OrderBy(w => w.Ladders != null).ThenBy(w => Vector2.DistanceSquared(w.WorldPosition, hull.WorldPosition)).FirstOrDefault();
            return spot?.WorldPosition ?? new Vector2(hull.WorldPosition.X, FloorOf(hull) + 60f);
        }

        /// <summary>
        /// The reactor's delays for the scenario: touch and run need a meltdown far enough off that touching or running it
        /// saves it (K-01's reactor has 30 s, under the round-2 meltdown model nobody could save it: live run 128), so at
        /// least 120 s; it lights a fire every 5 s (run: never). Returns what they were.
        /// </summary>
        private static (float Meltdown, float Fire) BurnDelays(Reactor reactor, bool small, bool run)
        {
            var was = (reactor.MeltdownDelay, reactor.FireDelay);
            if (small) { reactor.MeltdownDelay = Math.Max(was.MeltdownDelay, 120f); }
            reactor.FireDelay = run ? 1e6f : 5f;
            return was;
        }

        /// <summary>
        /// The delays back; a raised meltdown delay only once the reactor is in range (a hot one would melt down at once),
        /// retried every 2 s for 2 minutes. Vanilla's meltdown timer only runs down 1 a second once in range, and it built
        /// up under the raised delay: it is cut to <see cref="RestoredTimer"/> of the old delay as well, or the next overheat
        /// (the next scenario) melted the reactor down at once (2.18.0 review).
        /// </summary>
        private static void RestoreDelays(Reactor reactor, (float Meltdown, float Fire) was, int tries = 0)
        {
            if (reactor?.Item == null || reactor.Item.Removed) { return; }
            reactor.FireDelay = was.Fire;
            if (reactor.MeltdownDelay == was.Meltdown) { return; }
            bool hot = !float.IsPositiveInfinity(DamageControl.MeltdownSeconds(reactor));
            if (hot && tries < 60)
            {
                After(2.0, "burn delays", () => RestoreDelays(reactor, was, tries + 1));
                return;
            }
            float timer = reactor.meltDownTimer, cut = RestoredTimer(timer, was.Meltdown);
            reactor.meltDownTimer = cut;
            reactor.MeltdownDelay = was.Meltdown;
            Log($"情境 burn：反應爐熔毀延遲改回 {was.Meltdown:0} 秒（熔毀計時 {timer:0.0}{(cut < timer ? $" → {cut:0.0}" : "")}{(hot ? "，2 分鐘還沒降回範圍" : "")}）");
        }

        /// <summary>The meltdown timer left when the delay goes back: at most half the old delay. Checked by cwp:selftest.</summary>
        internal static float RestoredTimer(float timer, float delay) => Math.Max(0f, Math.Min(timer, delay / 2f));

        /// <summary>The bot is putting the extinguisher it holds away (vanilla's unequipping: a move or contain objective on it).</summary>
        private static bool Stowing(Character c)
        {
            if (c.AIController is not HumanAIController ai || ai.ObjectiveManager.CurrentObjective is not AIObjective current) { return false; }
            return current.GetSubObjectivesRecursive(includingSelf: true).Any(o =>
                (o is AIObjectiveMoveItem move ? move.TargetItem : o is AIObjectiveContainItem contain ? contain.ItemToContain : null) is Item item &&
                item.HasTag(Tags.FireExtinguisher) && c.HeldItems.Contains(item));
        }

        /// <summary>The verdict was fair: the team sprayed (all of it, or twice as long with fewer), or the door was about to be lost, or a rule that needs no spraying.</summary>
        private static bool FairVerdict((string Kind, int Sprayers, int Target, int Cap, double SprayedFor) v) =>
            v.Kind != "量測" || v.Sprayers >= Math.Max(1, Math.Min(v.Target, v.Cap)) || v.SprayedFor >= 10.0;
    }
}
