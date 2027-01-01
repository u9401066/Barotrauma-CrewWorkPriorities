using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's movement, combat and gear at home: our own station is never "away" for the escort,
    /// which rooms a bot leaves by, the restock gate where the bot stands, whose suits a bot may put on, where a bot in the
    /// water swims back to, whose gear gets whose fresh cell, and the sub's fabricators first. All pure, so they run without
    /// the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void MovementChecks()
        {
            // Away for the escort: (in a room, crew sub, our own station, a friendly outpost, outposts="true").
            Check("陪同：自家哨站不算出門，outposts=\"true\" 也一樣（接上或沒接上都是）",
                !Escort.Away(true, false, true, true, true) && !Escort.Away(true, false, true, true, false));
            Check("陪同：別人的友善前哨站照舊（outposts=\"true\" 才算出門）",
                Escort.Away(true, false, false, true, true) && !Escort.Away(true, false, false, true, false));
            Check("陪同：船上不算、水裡和沉船算出門（照舊）",
                !Escort.Away(true, true, false, false, true) && Escort.Away(false, false, false, false, false) && Escort.Away(true, false, false, false, false));
            CaveTrailChecks();

            // Which room to leave by: (from home, a real way out, the room is at home, the room is on the bot's sub).
            Check("出艙：在家（船、接上的哨站）只走真正的出口，哨站的氣閘也可以",
                AIObjectiveLeaveSub.ExitAllowed(true, true, true, false) && AIObjectiveLeaveSub.ExitAllowed(true, true, true, true));
            Check("出艙：在家不從牆上的破洞出去，也不走別艘船的出口",
                !AIObjectiveLeaveSub.ExitAllowed(true, false, true, true) && !AIObjectiveLeaveSub.ExitAllowed(true, true, false, false));
            Check("出艙：沉船、遺跡裡照舊（那艘的任何房間、破洞也算）",
                AIObjectiveLeaveSub.ExitAllowed(false, false, false, true) && !AIObjectiveLeaveSub.ExitAllowed(false, true, true, false));

            // The restock gate: (on its own sub, in our station joined to the sub).
            Check("補貨：在自己船上照舊全部做", Loadout.RestockGate(true, false) == Loadout.RestockAt.Here);
            Check("補貨：在接上的自家哨站 → 站裡能做的做，缺船上的東西先回船拿", Loadout.RestockGate(false, true) == Loadout.RestockAt.Aboard);
            Check("補貨：在別人的前哨站、沉船、水裡 → 不補（不拿別人的）", Loadout.RestockGate(false, false) == Loadout.RestockAt.None);

            // Whose gear a bot may put on: (its origin, where the bot stands).
            var sub = HomePlace.Sub;
            var station = HomePlace.Station;
            var away = HomePlace.Away;
            // 2.26.2: two bags swapped, the medic's into six ordinary slots and nine for medicine (the scanner is no medicine).
            Check("交換包包：每一疊都有位置才換；挪一挪放得下的算放得下，多一件就不換",
                PackPlan.Fit(8, 15, (s, p) => p < 6 || s > 0) != null && PackPlan.Fit(2, 2, (s, p) => s == 0 || p == 0) is { } plan && plan[0] == 1 && plan[1] == 0 &&
                PackPlan.Fit(3, 2, (s, p) => true) == null && PackPlan.Fit(0, 0, (s, p) => false) != null);
            Check("潛水衣：船上的（船員的）在家哪裡都能穿", HomeScope.MayWear(sub, sub) && HomeScope.MayWear(sub, station));
            Check("潛水衣：哨站的只給在站裡的人穿；在船上的不去拿", HomeScope.MayWear(station, station) && !HomeScope.MayWear(station, sub));
            Check("潛水衣：外面撿回來的照舊誰都能穿", HomeScope.MayWear(away, sub) && HomeScope.MayWear(away, station));

            // Back from the water: (distance px, a way in, our station's room); lower first.
            Check("回船：一樣近時回船上的入口，不回哨站的",
                AIObjectiveComeAboard.RoomScore(1500f, true, false) < AIObjectiveComeAboard.RoomScore(1500f, true, true));
            Check("回船：哨站的入口近很多（40 公尺）就從哨站進去",
                AIObjectiveComeAboard.RoomScore(1000f, true, true) < AIObjectiveComeAboard.RoomScore(5000f, true, false));
            Check("回船：入口先於一般房間（照舊）",
                AIObjectiveComeAboard.RoomScore(1500f, true, false) < AIObjectiveComeAboard.RoomScore(1000f, false, false));

            // Whose gear it is (a fresh cell or tank comes from that place only), and which fabricator first.
            Check("換電池、氧氣瓶：哨站的裝備用哨站的，其他（船上、外面撿的）算船員的",
                Recharge.GearPlace(station) == station && Recharge.GearPlace(sub) == sub && Recharge.GearPlace(away) == sub);
            Check("製造機：船上的先，哨站的（接上時）才輪到", Fabrication.MachineRank(sub) < Fabrication.MachineRank(station));
            Check("哨站的工作種類有「保養」（換電池、取出製造好的東西也走哨站的規則）", HomeScope.WorkName(HomeWork.Upkeep).StartsWith("保養"));
        }

        private static void CaveTrailChecks()
        {
            Check("洞穴跟隨：水下隔岩壁，原版判定靠近或相距不到三公尺仍需查視線",
                Travel.ProbeWater(true, true, 80f * 80f) && Travel.ProbeWater(true, false, 250f * 250f));
            Check("洞穴跟隨：出入艙口仍由原版接近，遠處才查路線",
                !Travel.ProbeWater(false, true, 80f * 80f) && !Travel.ProbeWater(false, false, 250f * 250f) &&
                Travel.ProbeWater(false, false, 300f * 300f));

            // The same swim around a rock, then in open water. The ends are only 80 px apart.
            var blocked = new List<Trail.Crumb>();
            var open = new List<Trail.Crumb>();
            int probes = 0;
            bool AroundRock(Vector2 from, Vector2 to)
            {
                probes++;
                return !(from.X < 40f && to.X > 40f && from.Y < 200f && to.Y < 200f);
            }
            foreach (Vector2 p in new[] { Vector2.Zero, new Vector2(0, 190), new Vector2(80, 300), new Vector2(80, 160), new Vector2(80, 0) })
            {
                var crumb = new Trail.Crumb(p, null);
                Trail.Record(blocked, crumb, AroundRock);
                Trail.Record(open, crumb, (a, b) => true);
            }
            Check("回航：隔著岩壁保留繞行點，同一條路在開放水域可以抄近路",
                blocked.Count == 5 && blocked[2].World.Y == 300f && open.Count == 2 && probes == 1);
            var dense = new List<Trail.Crumb>();
            for (int i = 0; i < 8; i++) { dense.Add(new Trail.Crumb(new Vector2(0, i), null)); }
            dense.Add(new Trail.Crumb(new Vector2(80, 300), null));
            probes = 0;
            Trail.Record(dense, new Trail.Crumb(new Vector2(80, 0), null), AroundRock);
            Check("回航：狹窄迴廊不逐點探測岩壁，達上限時保留繞路", probes > 0 && probes <= 3 && dense.Count == 10);
        }
    }
}
