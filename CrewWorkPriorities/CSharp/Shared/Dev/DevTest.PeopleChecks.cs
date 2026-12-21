using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's people at home: where someone without air is taken (the patient's own place
    /// first), what may be taken for a rescue across the dock (the side vanilla's search looks on, then the ownership
    /// boundary), the sub first for the ward round and the medic's standby, the station gate for first aid, and how much
    /// care our station's dwellers get (&lt;Passengers dwellers&gt;). All pure, so they run without the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void PeopleChecks()
        {
            // Where to take someone without air: (distance px, same place, oxygen %, breathe %, a drag gave up there); lower first.
            Check("送去有空氣處：同一處的房間算近 30 公尺（20 公尺的船上房間先於 15 公尺的哨站房間）",
                HomeScope.RankBreathable(2000f, true, 90f, 60f, false) < HomeScope.RankBreathable(1500f, false, 90f, 60f, false));
            Check("送去有空氣處：隔著艙口但近很多的（5 公尺）還是先於同一處遠的（40 公尺）",
                HomeScope.RankBreathable(500f, false, 90f, 60f, false) < HomeScope.RankBreathable(4000f, true, 90f, 60f, false));
            Check("送去有空氣處：氧氣不到 breathe、或拖過兩次拖不到 → 不去",
                float.IsPositiveInfinity(HomeScope.RankBreathable(100f, true, 55f, 60f, false)) && float.IsPositiveInfinity(HomeScope.RankBreathable(100f, true, 90f, 60f, true)));
            Check("送去有空氣處：沒有自家哨站時就是最近的（同一處，排序只看距離）",
                HomeScope.RankBreathable(1000f, true, 90f, 60f, false) < HomeScope.RankBreathable(1200f, true, 90f, 60f, false));

            // What may be taken for a rescue: (where it lies, the side the fetch happens on, its origin, whose it is for, they have one usable there).
            var sub = HomePlace.Sub;
            var station = HomePlace.Station;
            var away = HomePlace.Away;
            Check("救命拿東西：船上的病人用船上的藥 → 可以",
                HomeScope.RescueSource(sub, sub, sub, sub, true));
            Check("救命拿東西：病人在哨站，船上的藥拿不到（原版只找這一邊）；哨站的藥 → 船員沒有能拿的時候可以",
                !HomeScope.RescueSource(sub, station, sub, sub, false) && HomeScope.RescueSource(station, station, station, sub, false));
            Check("救命拿東西：同一邊有船上自己的 → 不動哨站的",
                !HomeScope.RescueSource(station, station, station, sub, true) && HomeScope.RescueSource(station, station, sub, sub, true));
            Check("救命拿東西：哨站的備品用到剩儲備也照拿（救命不看儲備）",
                HomeScope.RescueSource(station, station, station, sub, false));
            Check("救命拿東西：外面撿回來的算它躺著的地方；外面的東西不拿",
                HomeScope.RescueSource(sub, sub, away, sub, true) && !HomeScope.RescueSource(away, away, away, sub, false));
            Check("救命拿東西：居民（哨站的人）用哨站自己的；船上的只有哨站沒有時",
                HomeScope.RescueSource(station, station, station, station, true) && !HomeScope.RescueSource(station, station, sub, station, true) &&
                HomeScope.RescueSource(station, station, sub, station, false));
            // 2.22.10.1 (bringacross): what lies on the other side of the dock, brought over by an errand for that very item.
            Check("救命送過來：病人在哨站，船上的針（船員自己的）可以送過來；同一側的不算「送過來」",
                HomeScope.RescueAcross(sub, station, sub, sub, true) && !HomeScope.RescueAcross(station, station, station, sub, false));
            Check("救命送過來：哨站的東西送進船，只有船員在家裡兩側都沒有能用的時候",
                HomeScope.RescueAcross(station, sub, station, sub, false) && !HomeScope.RescueAcross(station, sub, station, sub, true));
            Check("救命送過來：外面的東西、或在外面治療的 → 不送",
                !HomeScope.RescueAcross(away, station, away, sub, false) && !HomeScope.RescueAcross(sub, away, sub, sub, false));
            // Review round 8 (correct-r8-2): the copies no rescue reaches, which the crisis craft makes (RescueGate.HardGatedOnly).
            Check("救命拿不到：放在危險源旁、病人還不算危急（這一側、碼頭另一側都沒人拿）→ 算拿不到，危機製作會做",
                RescueGate.Stuck(RescueGate.Miss.Unsafe, false) && RescueGate.Stuck(RescueGate.Miss.Unsafe, true));
            Check("救命拿不到：碼頭另一側，有跑腿送得過來 → 拿得到；送不過來（在外面治療、沒人跑、自己去拿也失敗）→ 拿不到",
                !RescueGate.Stuck(RescueGate.Miss.OtherSide, true) && RescueGate.Stuck(RescueGate.Miss.OtherSide, false));
            Check("救命拿不到：在隊友身上、在製造機的成品槽 → 不算拿不到",
                !RescueGate.Stuck(RescueGate.Miss.InPocket, false) && !RescueGate.Stuck(RescueGate.Miss.FabOutput, false));

            // The sub first for work that goes one by one: the ward round's next visit, the medic's standby bed.
            var places = new[] { (Name: "哨站病床", Place: station), (Name: "船上病床", Place: sub), (Name: "哨站二號", Place: station) };
            var first = HomeScope.SubFirst(places, p => p.Place);
            Check("船先：待命的病床、巡房的下一個，船上有就只看船上的", first.Count == 1 && first[0].Name == "船上病床");
            var stationOnly = HomeScope.SubFirst(places.Where(p => p.Place == station), p => p.Place);
            Check("船先：船上沒有才用哨站的（兩張都在）", stationOnly.Count == 2);
            Check("船先：外面的（不在哨站）也算船這邊，照舊", HomeScope.SubFirst(new[] { away, station }, p => p).SequenceEqual(new[] { away }));

            // First aid in the station: (life-critical, the sub has a patient, on station jobs, cap, aboard, sub watch, sub needs hands, recall, in the station).
            Check("哨站的傷患：船上也有傷患 → 一般的哨站傷患先等（船先）", HomeScope.StationGate(false, true, 0, 2, 5, 2, false, false, false) != null);
            Check("哨站的傷患：倒地、沒氣、危急 → 船上有傷患也照去", HomeScope.StationGate(true, true, 0, 2, 5, 2, false, false, false) == null);
            Check("哨站的傷患：工作種類有「照顧傷患」", HomeScope.WorkName(HomeWork.Rescue) == "照顧傷患");

            // How much care a dweller gets: (setting, is one of our station's dwellers, station counts for life, station is home).
            Check("居民：air（預設）→ 送空氣；哨站沒在算（沒人在、沒接上）→ 不管",
                Passengers.Effective(DwellerCare.Air, true, true, false) == DwellerCare.Air && Passengers.Effective(DwellerCare.Air, true, false, false) == DwellerCare.None);
            Check("居民：care 只在接上時治療；沒接上只送空氣",
                Passengers.Effective(DwellerCare.Care, true, true, true) == DwellerCare.Care && Passengers.Effective(DwellerCare.Care, true, true, false) == DwellerCare.Air);
            Check("居民：report 只回報；none 不管；不是居民 → 不管",
                Passengers.Effective(DwellerCare.Report, true, true, true) == DwellerCare.Report && Passengers.Effective(DwellerCare.None, true, true, true) == DwellerCare.None &&
                Passengers.Effective(DwellerCare.Care, false, true, true) == DwellerCare.None);
            Check("居民：每一級都包含前一級（care > air > report > none）",
                DwellerCare.Care > DwellerCare.Air && DwellerCare.Air > DwellerCare.Report && DwellerCare.Report > DwellerCare.None);
            Check("居民設定：dwellers=\"care\" 讀成治療；沒寫 → care；不認得的字 → care 並警告",
                ReadDwellers("care", out _) == DwellerCare.Care && ReadDwellers(null, out int quiet) == DwellerCare.Care && quiet == 0 &&
                ReadDwellers("everyone", out int warned) == DwellerCare.Care && warned == 1);
        }

        /// <summary>&lt;Passengers dwellers&gt; read by a real settings reader (null: the attribute left out); how many warnings it gave.</summary>
        private static DwellerCare ReadDwellers(string word, out int warnings)
        {
            var element = new XElement("Passengers");
            if (word != null) { element.SetAttributeValue("dwellers", word); }
            var said = new List<string>();
            var care = Passengers.ReadDwellers(new SectionReader("Passengers", element, new XElement("Root", element), said));
            warnings = said.Count;
            return care;
        }
    }
}
