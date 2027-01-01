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
            Check("感知：清醒但失語與昏迷者都不能轉報，仍能說話的目擊者可以",
                !Awareness.CanReport(false, 100f) && !Awareness.CanReport(true, 0f) && Awareness.CanReport(false, 99f));
            Check("外勤傷患：在外地房間的我方人員可被發現，沒有把當地視為家裡",
                !HomeScope.PatientHere(false, false, false, false, true) && Awareness.FieldPatient(true, true, HomePlace.Away));
            Check("外勤傷患：乘客、站民、位置未定和自家站點不走外勤通道",
                !Awareness.FieldPatient(false, true, HomePlace.Away) && !Awareness.FieldPatient(true, false, HomePlace.Away) &&
                !Awareness.FieldPatient(true, true, HomePlace.Station) && !Awareness.FieldPatient(true, true, HomePlace.Sub));
            Check("外勤傷患：生命 4% 能出聲才會喊，倒地、失語或生命 55% 都不額外發聲",
                Awareness.PatientCry(false, 4f, Awareness.CanReport(false, 0f)) &&
                !Awareness.PatientCry(true, 4f, true) && !Awareness.PatientCry(false, 4f, Awareness.CanReport(false, 100f)) &&
                !Awareness.PatientCry(false, 55f, true));
            Check("入侵者：舊艙目擊不能調度新艙掩護，同艙情報逾時也得重查",
                Awareness.IntruderContact(true, 1.0) && !Awareness.IntruderContact(false, 1.0) &&
                Awareness.IntruderContact(true, 15.0) && !Awareness.IntruderContact(true, 16.0));
            Check("居民：在喊話外的無線電手不能取代近處聽者，能收訊才可優先轉報",
                Awareness.BetterListener(true, false, 20f, false, float.MaxValue) &&
                !Awareness.BetterListener(false, true, 200f, false, 20f) && Awareness.BetterListener(true, true, 200f, false, 20f));

            // An unwitnessed alarm, then a direct reading followed by two alarms straddling the original expiry.
            var waterOnly = new Awareness.RoomReading(35f, 0.0, null);
            var sight = new Awareness.RoomReading(37f, 22f, 10.0);
            var rising = new Awareness.RoomReading(50f, 69.0, sight);
            var flooded = new Awareness.RoomReading(80f, 70.0, rising);
            Check("水警：單獨響起沒有氧氣讀值，反覆響也不延長實測值期限",
                !waterOnly.AirKnown(0.0, 60.0) && rising.AirKnown(69.0, 60.0) && rising.Oxygen == sight.Oxygen &&
                !flooded.AirKnown(70.0, 60.0) && flooded.Water == 80f && flooded.Time == 70.0);

            Check("空氣帳本：寫入時的各艙最小值必須吻合當次總表，漏寫、誤寫及舊取樣都要報錯",
                LedgerSampleAgrees(347f, 10.0, (9.1, 347f)) && !LedgerSampleAgrees(347f, 10.0, (9.1, 338f)) &&
                !LedgerSampleAgrees(float.PositiveInfinity, 10.0, (9.1, 347f)) && !LedgerSampleAgrees(347f, 10.0, (7.9, 347f)) &&
                !LedgerSampleAgrees(347f, 10.0, (double.NaN, 347f)) && !LedgerSampleAgrees(347f, 10.0, (9.1, 345.9f)));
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
    }
}
