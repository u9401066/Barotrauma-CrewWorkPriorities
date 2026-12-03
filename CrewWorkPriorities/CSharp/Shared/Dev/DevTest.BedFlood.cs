using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The "bed wetroute" run: only a room on the way from the patient to the bed is flooded, so the transfer is refused
    /// for the route (「路上不安全」). In run 133 the water ran from that room through its open door and hatch into the start
    /// room and the medbay, and the reason became the bed room's: now that room's doors and hatches are shut (bots open them
    /// as they pass) and the start's and the bed's rooms are kept dry every second. Water reaching the bed room anyway is
    /// still a right answer, logged as not testing the route.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// A room on the way from this path node to the bed's spot to flood, or null: not the start's, not the bed's, and
        /// not joined to the start's by an open gap without a door (in run 132 the water flowed into the start room and the
        /// patient lay in it for 118 s without being moved).
        /// </summary>
        private static Hull RouteRoom(BedRun run, WayPoint from)
        {
            var finder = (run.Patient.AIController as HumanAIController)?.PathSteering?.PathFinder;
            var path = Compat.FindPath(finder, from.SimPosition, run.Bed.Spot.SimPosition, Submarine.MainSub, "CWP test", n => n.Waypoint.CurrentHull != null, from.CurrentHull);
            if (path == null || path.Unreachable) { return null; }
            return path.Nodes.Select(n => n.CurrentHull).FirstOrDefault(h => h != null && h != from.CurrentHull && h != run.Bed.Hull && !Surgery.SameRoom(h, run.Bed) && !Joined(h, from.CurrentHull));
        }

        /// <summary>Two hulls of one room: an open gap without a door between them (water flows freely).</summary>
        private static bool Joined(Hull a, Hull b) =>
            a != null && b != null && a.ConnectedGaps.Any(g => g.ConnectedDoor == null && g.Open > 0f && g.linkedTo.Contains(b));

        /// <summary>wetroute: the room between the patient and the bed (on the path) half full of water, and only that room.</summary>
        private static void FloodRoute(BedRun run)
        {
            var from = WayPoint.WayPointList.Where(w => w.CurrentHull == run.Patient.CurrentHull && w.SpawnType == SpawnType.Path)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, run.Patient.WorldPosition)).FirstOrDefault();
            var hull = from == null ? null : RouteRoom(run, from);
            if (hull == null)
            {
                run.Invalid = true;
                Log("情境 bed wetroute：無效：路上沒有別的房間可以淹", Color.Orange);
                return;
            }
            run.Flooded = hull;
            run.FloodWas = hull.WaterVolume;
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap.ConnectedDoor is not Door door || !door.IsOpen || run.Shut.Contains(door)) { continue; }
                door.TrySetState(false, isNetworkMessage: false, sendNetworkMessage: true);
                run.Shut.Add(door);
            }
            var dry = new[] { run.StartHull, run.Bed.Hull }.Where(h => h != null).ToList();
            dry.AddRange(Hull.HullList.Where(h => dry.Any(d => Joined(h, d))).ToList());
            foreach (var h in dry.Where(h => h != hull).Distinct()) { run.Dry.Add((h, h.WaterVolume)); }
            hull.WaterVolume = hull.Volume * 0.5f;
            Surgery.DecideNow();
            Log($"情境 bed wetroute：{Storage.HullName(hull)} 淹到 50%（關上它的 {run.Shut.Count} 扇門／艙口，{string.Join("、", run.Dry.Select(d => Storage.HullName(d.Hull)).Distinct())} 每秒保持乾的）");
        }

        /// <summary>Every second: the route's room stays half full, the start's and the bed's rooms no wetter than they were.</summary>
        private static void KeepFlood(BedRun run)
        {
            if (run.Flooded == null) { return; }
            run.Flooded.WaterVolume = run.Flooded.Volume * 0.5f;
            foreach (var (h, was) in run.Dry) { if (h.WaterVolume > was) { h.WaterVolume = was; } }
        }

        /// <summary>The end of the run: the water as it was, the doors shut for it open again.</summary>
        private static void EndFlood(BedRun run)
        {
            if (run.Flooded != null) { run.Flooded.WaterVolume = run.FloodWas; }
            foreach (var d in run.Shut.Where(d => !d.Item.Removed && !d.IsOpen)) { d.TrySetState(true, isNetworkMessage: false, sendNetworkMessage: true); }
        }

        /// <summary>
        /// wetroute's verdict: no drag into water, and the reason is the flooded room on the way (what the run tests) or,
        /// when water got into the bed's room after all, the bed's room (also right; the route then wasn't tested).
        /// </summary>
        private static void WetrouteVerdict(BedRun run, string name)
        {
            bool route = run.Notes.Any(n => n.Contains("路上不安全"));
            bool bedRoom = run.Notes.Any(n => n.StartsWith("病床在") && n.Contains("進水"));
            Check($"{name}：寫出不送的原因「路上不安全」（水還是流進病床的房間時，「病床在…進水」也對）", route || bedRoom, string.Join("／", run.Notes));
            if (!route && bedRoom) { Log($"{name}：這次的原因是病床的房間進水，「只有路上進水」沒測到", Color.Orange); }
            Check($"{name}：病人沒被拖進水 10% 以上的房間（起點房間淹進來的水不算）", run.WetEntered == 0, $"{run.WetEntered} 秒，起點房間 {run.WetStart} 秒");
        }
    }
}
