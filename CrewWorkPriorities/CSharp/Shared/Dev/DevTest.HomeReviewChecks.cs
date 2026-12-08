namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's review fixes at home: who keeps a station job when the cap or the sub watch is hit,
    /// which open sub repairs hold the station's, who is a patient where, which rooms count for the air, the station's
    /// level holding, the carry-back's walks, where spares may come from, the dwellers' things, the reveal across the dock,
    /// the crew's batches in a station fabricator, the turrets and the fire team. All pure, so they run without the DLC and
    /// without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void HomeReviewChecks()
        {
            const HomePlace Sub = HomePlace.Sub, Station = HomePlace.Station, Away = HomePlace.Away;

            // The station gate: (life-critical, sub has the same kind, workers counted, cap, aboard, watch, sub needs hands, recall, in station, incumbent).
            Check("哨站門檻：上限 2、已經有 3 人在做 → 先來的 2 人繼續，最後來的放下（不是全部一起放下）",
                HomeScope.StationGate(false, false, 0, 2, 5, 2, false, false, true, true) == null &&
                HomeScope.StationGate(false, false, 1, 2, 5, 2, false, false, true, true) == null &&
                HomeScope.StationGate(false, false, 2, 2, 5, 2, false, false, true, true) != null);
            Check("哨站門檻：新來的人看全部在做的人數（2/2 → 不接）", HomeScope.StationGate(false, false, 2, 2, 5, 2, false, false, false) != null);
            Check("哨站門檻：已經在哨站裡、或已經在做哨站工作的人，不因船上留守不夠被叫停（叫停也不會讓誰回船）",
                HomeScope.MayStaff(false, 0, 2, 0, 2, false, false, true) && HomeScope.MayStaff(false, 0, 2, 1, 2, false, false, false, incumbent: true) &&
                !HomeScope.MayStaff(false, 0, 2, 2, 2, false, false, false));
            Check("哨站門檻：先接的人先算（早的先；同一秒 ID 小的先）",
                HomeScope.StartedBefore(10, 7, 11, 3) && HomeScope.StartedBefore(10, 3, 10, 7) && !HomeScope.StartedBefore(10, 7, 10, 3) && !HomeScope.StartedBefore(12, 1, 11, 9));
            // Which open sub repairs hold the station's: (workable now, someone on it, left alone for, stale after 120).
            Check("船先：船上有人在修的、或能修而且沒放著超過 120 秒的，才讓哨站的維修等",
                HomeScope.SubWorkHolds(true, false, 30, 120) && HomeScope.SubWorkHolds(false, true, 500, 120) &&
                !HomeScope.SubWorkHolds(true, false, 121, 120) && !HomeScope.SubWorkHolds(false, false, 0, 120));

            // Who is a patient where: (crew sub, our station, station home, station counts for life, down or out of breath).
            Check("病人：船上照舊；接上的哨站裡受傷或倒下都算",
                HomeScope.PatientHere(true, false, false, false, false) && HomeScope.PatientHere(false, true, true, true, false));
            Check("病人：船開走後留在哨站倒下或沒氣的人也算（才有人送空氣）；只是受傷的不算；別的地方不算",
                HomeScope.PatientHere(false, true, false, true, true) && !HomeScope.PatientHere(false, true, false, true, false) &&
                !HomeScope.PatientHere(false, true, false, false, true) && !HomeScope.PatientHere(false, false, false, false, true));

            // Rooms whose air counts: (wet room, pen).
            Check("空氣：濕艙和畜欄不算空氣房間（不讓哨站一直「供氧跟不上」）；一般房間算",
                Awareness.AirRoom(false, false) && !Awareness.AirRoom(true, false) && !Awareness.AirRoom(false, true));

            // The station's level shown: (raw, shown, since the shown level was last seen, hold 10).
            Check("哨站損管等級：升高馬上算；降低要等 10 秒沒再升回去（居民進出不會每秒切換）",
                DamageControl.HeldLevel(2, 1, 0, 10) == 2 && DamageControl.HeldLevel(1, 2, 5, 10) == 2 &&
                DamageControl.HeldLevel(1, 2, 10, 10) == 1 && DamageControl.HeldLevel(0, 0, 0, 10) == 0);

            // The carry-back's walks: (bot in the station, back to, carried).
            Check("帶回原處：在哨站的人把船上的東西帶回船、收好身上哨站的東西，不用船上派得出人",
                !Ownership.CarryBackNeedsSpare(true, Sub, true) && !Ownership.CarryBackNeedsSpare(true, Sub, false) && !Ownership.CarryBackNeedsSpare(true, Station, true));
            Check("帶回原處：要走進哨站的（船上的人去拿、去放）照舊要船上派得出人",
                Ownership.CarryBackNeedsSpare(false, Station, true) && Ownership.CarryBackNeedsSpare(false, Sub, false) && Ownership.CarryBackNeedsSpare(true, Station, false));

            // Where a spare may be taken from or lie: (refuelable machine, don't-take tag, storage, refill shelf, pickable gear).
            Check("備品：供氧機裡借用的氧氣瓶不算放錯地方、也不算備品；不准拿的也不算",
                !Storage.SpareHolder(true, false, false, false, false) && !Storage.SpareHolder(false, true, true, false, false));
            Check("備品：櫃子、氧氣瓶架、固定的容器算；別人的面罩或焊槍裡的不算",
                Storage.SpareHolder(false, false, true, false, false) && Storage.SpareHolder(false, false, false, true, false) &&
                Storage.SpareHolder(false, false, false, false, false) && !Storage.SpareHolder(false, false, false, false, true));

            // The dwellers' things: (player, crew, origin, place) and the origin rules.
            Check("物歸原處：居民收自己的東西不擋；船員的 bot 照擋",
                !HomeScope.GuardRefuses(false, false, Sub, Station) && HomeScope.GuardRefuses(false, true, Sub, Station));
            Check("物歸原處：居民身上沒有紀錄的東西算居民所在的地方；從居民手上拿的也是",
                HomeScope.ResolveOrigin(null, false, Station) == Station && HomeScope.TakenRecord(null, null, false, false, false, Station) == Station);

            // The reveal across the dock: (the bot's side, the target's side).
            Check("原版裝填：船上的人不裝哨站的機器、哨站裡的人不裝船上的；同一邊、外面照舊",
                HomeScope.CrossesHome(Sub, Station) && HomeScope.CrossesHome(Station, Sub) &&
                !HomeScope.CrossesHome(Sub, Sub) && !HomeScope.CrossesHome(Station, Station) && !HomeScope.CrossesHome(Away, Station) && !HomeScope.CrossesHome(Sub, Away));

            // The crew's batch in a station fabricator: (recorded, already in the output, what the crew's batches make).
            Check("製造：哨站製造機裡只有船員這批做出來的算船員的；原本就在輸出格的、別的東西不算",
                Fabrication.CrewMade(false, false, true) && !Fabrication.CrewMade(false, true, true) && !Fabrication.CrewMade(false, false, false) && !Fabrication.CrewMade(true, false, true));

            // The turrets: (crew sub, our own station, connected to the main sub).
            Check("砲塔：船上和接上的自家哨站不打；接著的別人的前哨站、海盜基地照 2.20.5",
                Gunnery.Sheltered(true, false, false) && Gunnery.Sheltered(false, true, true) && !Gunnery.Sheltered(false, true, false) && !Gunnery.Sheltered(false, false, true));

            // The fire team: (distance, same place, carries one, can fetch one on its side, caregiver).
            Check("滅火班：在哨站裡、那一邊拿得到滅火器的人，排在船上遠的人前面；兩邊都拿不到的排最後",
                HomeScope.BotScore(500, true, false, true, false) < HomeScope.BotScore(2000, false, false, true, false) &&
                HomeScope.BotScore(500, true, false, false, false) > HomeScope.BotScore(2000, false, false, true, false));
        }
    }
}
