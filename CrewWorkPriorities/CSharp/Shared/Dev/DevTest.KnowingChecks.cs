using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's knowing and air at home: when the air of a room fails for the people in or next
    /// to it, the one hostility rule at home (pets, penned stock, a pen creature that bites, vent pests, hostile humans, the
    /// sub's rooms), where station intruders go, who speaks a warning about a place, and that station patients are under the
    /// crew's medical rules. All pure, so they run without the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void KnowingChecks()
        {
            // The air: (oxygen, occupied, next to an occupied room, limit).
            Check("家裡的空氣：有人的房間低於 50% → 算；隔壁有人 → 算；兩邊都沒人 → 不算",
                Awareness.AirFailing(45f, true, false, 50f) && Awareness.AirFailing(45f, false, true, 50f) && !Awareness.AirFailing(45f, false, false, 50f));
            Check("家裡的空氣：有人、55% → 不算；剛好 50% → 不算", !Awareness.AirFailing(55f, true, false, 50f) && !Awareness.AirFailing(50f, true, false, 50f));

            // Hostiles at home: (human, pet, penned, vent pest, attacked lately, in a room of our station).
            Check("家裡的敵人：船上的房間照原版（哨站的規則不管）", HomeScope.HostileHere(false, false, true, false, false, false) && HomeScope.HostileHere(true, true, true, false, false, false));
            Check("家裡的敵人：哨站裡的寵物不是", !HomeScope.HostileHere(false, true, false, false, false, true) && !HomeScope.HostileHere(true, true, false, false, false, true));
            Check("家裡的敵人：哨站畜欄裡的動物不是", !HomeScope.HostileHere(false, false, true, false, false, true));
            Check("家裡的敵人：畜欄裡的動物咬了人（30 秒內）→ 是", HomeScope.HostileHere(false, false, true, false, true, true));
            Check("家裡的敵人：哨站存著的怪物在走廊、沒咬人 → 不是；咬了人 → 是",
                !HomeScope.HostileHere(false, false, false, false, false, true) && HomeScope.HostileHere(false, false, false, false, true, true));
            Check("家裡的敵人：通風口的害蟲 → 是", HomeScope.HostileHere(false, false, false, true, false, true));
            Check("家裡的敵人：哨站裡敵對的人類 → 是；關在畜欄裡的人類 → 不是",
                HomeScope.HostileHere(true, false, false, false, false, true) && !HomeScope.HostileHere(true, false, true, false, false, true));

            // Where intruders go: (their room's place, the station is home).
            Check("入侵者：船上 → 登艦警報；哨站接上時 → 也是；哨站沒接上或 enabled=false → 只算哨站自己的；外面 → 都不算",
                HomeScope.SetsBoarded(HomePlace.Sub, false) && HomeScope.SetsBoarded(HomePlace.Station, true) &&
                !HomeScope.SetsBoarded(HomePlace.Station, false) && !HomeScope.SetsBoarded(HomePlace.Away, true));

            // Who speaks a warning about a place: (speaker at home in the life tier, same place, joined to it).
            Check("誰來說：在同一處的 bot（船上或算維生的哨站）先說", HomeScope.Speaks(true, true, false));
            Check("誰來說：停靠時船上的 bot 可以說哨站的事（接在一起）；船開走後不先由船上的說",
                HomeScope.Speaks(true, false, true) && !HomeScope.Speaks(true, false, false));
            Check("誰來說：不算家的地方的 bot 不先說", !HomeScope.Speaks(false, true, true));

            // Station patients: under the crew's medical rules since the people step (2.20.6).
            Check("哨站的病人：進 CWP 的醫療規則（接上時和船上的一樣，一般照護船先）", HomeScope.StationPatients);

            ParasiteContentCheck();
        }

        /// <summary>
        /// 2.21.1 (6d', parasite), on the loaded content: the sub alert's threshold for naming the infected is the parasite's
        /// own icon threshold, well past the dormant stage nobody can see (2.21.0: 5 %). Also in the live check.
        /// </summary>
        private static void ParasiteContentCheck()
        {
            bool husk = AfflictionPrefab.Prefabs.TryGet("huskinfection".ToIdentifier(), out var parasite);
            Check("船況通報（實際內容）：畫皮寄生蟲到原版的圖示門檻才說（≥ 50%，不是 5%）",
                husk && parasite.ShowIconToOthersThreshold >= 50f, husk ? $"ShowIconToOthersThreshold {parasite.ShowIconToOthersThreshold:0}" : "huskinfection 沒載入");
        }
    }
}
