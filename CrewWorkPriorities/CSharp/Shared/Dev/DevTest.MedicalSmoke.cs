using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.7's medical smoke checks (patients and reusable devices), run by cwp:selftest against what is really loaded and
    /// who is really in the round, not against made-up values: every medical item prefab of every enabled mod (reusable or
    /// used up, and whether the counting, the rationing and the XML agree), and every character present (crew, players,
    /// passengers, dwellers, outpost people, hostiles, creatures): who is whose patient, who is urgent, and whether the
    /// gate, the passengers' rationing and the reserve of last doses agree on the urgent ones. Each failure names the item
    /// or the person, so a play log shows what broke.
    /// </summary>
    internal static partial class DevTest
    {
        private static void MedicalSmoke()
        {
            ReusableSmoke();
            if (Submarine.MainSub == null) { Log("略過病人的煙霧測試：沒有進行中的回合", Color.Orange); return; }
            PatientSmoke();
        }

        /// <summary>One verdict line per failing item or person (at most ten, then how many more), one passing line otherwise.</summary>
        private static void Sweep(string name, List<string> failures, int count, string unit)
        {
            if (failures.Count == 0)
            {
                Check($"{name}（{count} {unit}）", true);
                return;
            }
            foreach (var f in failures.Take(10)) { Check(name, false, f); }
            if (failures.Count > 10) { Check(name, false, $"還有 {failures.Count - 10} 個"); }
        }

        private static string ItemLabel(ItemPrefab p) => $"{p.Name.Value}[{p.Identifier}]（{p.ContentPackage?.Name ?? "?"}）";

        /// <summary>A medical item: tagged medical or chem, or one that declares a treatment.</summary>
        private static bool MedicalPrefab(ItemPrefab p) =>
            MedicalKnowledge.IsMedicine(p.Identifier) ||
            p.ConfigElement?.Element?.Descendants().Any(e => e.Name.LocalName.Equals("SuitableTreatment", StringComparison.OrdinalIgnoreCase)) == true;

        /// <summary>
        /// Every medical item prefab loaded: reusable or used up, without an exception on odd definitions; a device counted
        /// whatever its condition is never rationed (the count and the ration must agree); nothing the XML removes is
        /// reusable unless medical.xml says so; a battery-run item neither removed nor spent is reusable. With Neurotrauma:
        /// the manual defibrillator (2.20.5's "留給船員") and the other devices by name.
        /// </summary>
        private static void ReusableSmoke()
        {
            var meds = ItemPrefab.Prefabs.Where(MedicalPrefab).ToList();
            var errors = new List<string>();
            var deviceRationed = new List<string>();
            var removedReusable = new List<string>();
            var poweredConsumed = new List<string>();
            var battery = new List<string>();
            int devices = 0, reusable = 0;
            foreach (var p in meds)
            {
                try
                {
                    var id = p.Identifier;
                    bool device = MedicalKnowledge.IsDevice(id), again = MedicalKnowledge.IsReusable(id);
                    string why = MedicalKnowledge.ReusableWhy(id);
                    if (device) { devices++; }
                    if (again) { reusable++; }
                    if (why == "用電池") { battery.Add(ItemLabel(p)); }
                    if (device && !again) { deviceRationed.Add($"{ItemLabel(p)}：船上數量不看耐久（自己回滿），卻會被「留給船員」"); }
                    if (p.ConfigElement?.Element is not XElement root) { continue; }
                    bool removes = root.Descendants().Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)).Any(e =>
                        ((string)e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("target", StringComparison.OrdinalIgnoreCase)) ?? "")
                            .Split(',').Any(t => t.Trim().Equals("this", StringComparison.OrdinalIgnoreCase)) &&
                        e.Elements().Any(c => c.Name.LocalName.Equals("Remove", StringComparison.OrdinalIgnoreCase)));
                    var row = MedicalKnowledge.ReusableOverride(id);
                    if (again && removes && row != true) { removedReusable.Add($"{ItemLabel(p)}：XML 會移除它，卻算可重複用（{why}）"); }
                    if (MedicalKnowledge.Powered(root) && !again && row == null)
                    {
                        poweredConsumed.Add($"{ItemLabel(p)}：裝電池、用了不會消失也不耗損，卻算消耗品（會被留給船員）");
                    }
                }
                catch (Exception e) { errors.Add($"{ItemLabel(p)}：{e.GetType().Name} {e.Message}"); }
            }
            Log($"醫療物品 {meds.Count} 種：可重複用 {reusable}（其中自己回滿的裝置 {devices}、用電池的 {battery.Count}：{string.Join("、", battery.Take(12))}{(battery.Count > 12 ? "…" : "")}）");
            Sweep("醫療物品：判斷可不可以重複用時不出錯（各模組的定義）", errors, meds.Count, "種");
            Sweep("醫療物品：算船上數量不看耐久的裝置，也不會被「留給船員」", deviceRationed, devices, "種裝置");
            Sweep("醫療物品：XML 會把自己移除的，不算可重複用（medical.xml 指定的除外）", removedReusable, meds.Count, "種");
            Sweep("醫療物品：裝電池、用了不會消失也不耗損的，算可重複用（不會被留給船員）", poweredConsumed, meds.Count, "種");
            if (!NtBridge.Present) { Log("略過 Neurotrauma 裝置的煙霧測試（沒有安裝）", Color.Orange); return; }
            var wrong = new[] { "defibrillator", "aed", "autocpr", "bvm" }.Where(id => ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier()) && !MedicalKnowledge.IsReusable(id.ToIdentifier()))
                .Select(id => $"{id} 該算可重複用")
                .Concat(new[] { "stasisbag", "needle", "adrenaline", "antibloodloss1" }.Where(id => ItemPrefab.Prefabs.ContainsKey(id.ToIdentifier()) && MedicalKnowledge.IsReusable(id.ToIdentifier()))
                    .Select(id => $"{id} 該算消耗品")).ToList();
            Sweep("Neurotrauma：手動電擊器、AED、AutoPulse、甦醒球可重複用；停滯袋、針頭、腎上腺素、食鹽水是消耗品", wrong, 8, "種");
        }

        /// <summary>A human who is no friend of the crew here: hostile by the home scope, a terrorist, or of another fighting team.</summary>
        private static bool HostileHuman(Character c) =>
            c.IsHuman && !Patients.IsCrew(c) && (HomeScope.HostileHere(c) || c.HasTeamChange("terrorist") || c.TeamID == CharacterTeamType.Team2);

        /// <summary>
        /// Every character in the round: the patient answers don't throw (outside, no room, a creature); a hostile is never
        /// anyone's patient; whoever needs no item is urgent (so nothing is rationed from them); whoever is treated also gets air and (with dispatch) is a patient the crew can know of; someone down at
        /// home is urgent and in care, and an escort-mission person down aboard who is nobody's patient is reported; a downed
        /// dweller's bed is in the station. Then the urgent ones against the gate.
        /// </summary>
        private static void PatientSmoke()
        {
            var people = Character.CharacterList.Where(c => !c.Removed).ToList();
            var crewBot = people.FirstOrDefault(c => c.IsBot && Config.IsManagedBot(c) && !c.IsDead);
            var errors = new List<string>();
            var hostile = new List<string>();
            var noItem = new List<string>();
            var chain = new List<string>();
            var down = new List<string>();
            var dwellers = new List<string>();
            var roster = new List<string>();
            int hostiles = 0, downs = 0, dwellerCount = 0;
            foreach (var c in people)
            {
                string who = $"{c.Name}（{c.SpeciesName}，{c.TeamID}，{Storage.HullName(c.CurrentHull)}）";
                try
                {
                    var kind = Patients.KindOf(c);
                    var care = Patients.CareOf(c);
                    bool urgent = Patients.IsUrgent(c);
                    string urgency = Patients.UrgencyOf(c);
                    bool treated = Passengers.TreatedNow(c);
                    bool inCare = Patients.InCare(c, crewBot);
                    Patients.InCare(c, null);
                    Patients.Sampled(c);
                    Patients.Routine(c);
                    bool air = Patients.GetsAir(c);
                    if (c.IsDead) { continue; }
                    if (kind != PatientKind.None) { roster.Add($"{c.Name} {Patients.KindName(kind)}·{care}{(urgent ? $"·危急（{urgency}）" : "")}{(inCare ? "" : "·不在照顧中")}"); }
                    if (HostileHuman(c))
                    {
                        hostiles++;
                        if (kind != PatientKind.None || treated || air || (crewBot != null && inCare) || Awareness.CaredPatient(c))
                        {
                            hostile.Add($"{who}：是敵人，卻是{Patients.KindName(kind)}（治療 {treated}、送空氣 {air}、照顧 {inCare}、感知 {Awareness.CaredPatient(c)}）");
                        }
                        continue;
                    }
                    if (Patients.NeedsNoItem(c) && !urgent) { noItem.Add($"{who}：不用東西也能救（倒地／缺氧／心肺停止），卻不算危急：乘客的留藥會把藥扣掉"); }
                    if (treated && (!air || (Passengers.Settings.Dispatch && !Awareness.CaredPatient(c)))) { chain.Add($"{who}：會治療，卻不送空氣（{air}）或船員不會知道（{Awareness.CaredPatient(c)}）"); }
                    if (kind == PatientKind.Dweller)
                    {
                        dwellerCount++;
                        if (c.IsIncapacitated && Surgery.BedFor(c, null, out _) is Surgery.Station bed && bed.Item.Submarine != HomeScope.RoomOf(c)?.Submarine)
                        {
                            dwellers.Add($"{who}：會被送到哨站外的病床 {bed.Item.Name}（{Storage.HullName(bed.Hull)}），離開哨站就不算居民");
                        }
                    }
                    bool home = HomeScope.IsAtHome(c) || (c.Submarine != null && HomeScope.IsLifeHome(c.Submarine));
                    if (!c.IsHuman || !c.IsIncapacitated || Triage.Held(c) || !home) { continue; }
                    downs++;
                    // An escort-mission person on our sub who is nobody's patient: the passengers' rules missed them.
                    if (kind == PatientKind.None && Passengers.Settings.Enabled && c.IsEscorted && Patients.FriendlyNpcHuman(c) && WorldState.IsCrewSub(c.Submarine))
                    {
                        down.Add($"{who}：護送任務的人倒在船上，卻不是任何人的病人");
                    }
                    // Treated by the settings: the crew, a passenger, a dweller under "care", one under "air" with airlife.
                    bool cared = Patients.IsCrew(c) || kind == PatientKind.Passenger || care == CareLevel.Full || (care == CareLevel.Air && Passengers.Settings.AirLife);
                    if (kind != PatientKind.None && cared && (!urgent || !(Patients.IsCrew(c) || treated)))
                    {
                        down.Add($"{who}：{Patients.KindName(kind)}倒在家裡，危急 {urgent}、照顧中 {Patients.IsCrew(c) || treated}");
                    }
                }
                catch (Exception e) { errors.Add($"{who}：{e.GetType().Name} {e.Message}"); }
            }
            Log($"病人一覽（{roster.Count}）：{string.Join("｜", roster.Take(16))}{(roster.Count > 16 ? "…" : "")}");
            Sweep("病人：每個角色（船外、沒有房間、生物也算）的病人判斷都不出錯", errors, people.Count, "個角色");
            Sweep("病人：敵人（敵對、恐怖份子、Team2）不是任何人的病人", hostile, hostiles, "個敵人");
            Sweep("病人：不用東西也能救的人（倒地、缺氧、心肺停止）一定算危急", noItem, people.Count, "個角色");
            Sweep("病人：會治療的乘客、居民也送空氣，船員也會知道他們受傷（感知）", chain, people.Count, "個角色");
            Sweep("病人：倒在家裡的非敵人一定危急、在照顧中（照設定不治療的居民除外），護送任務的人不會沒人管", down, downs, "個倒地的人");
            Sweep("居民：倒下時會被送去的病床在哨站裡（離開哨站就不算居民）", dwellers, dwellerCount, "位居民");
            UrgentSmoke(people);
        }

        /// <summary>
        /// The urgent patients in care against every managed caregiver at home: nothing on their list is kept back (the
        /// passengers' rationing, the reserve of last doses), an air-only dweller whose life is at stake is treated, and a
        /// patient the gate lets a rescuer go to (for an item) has something on the list that rescuer would see (2.20.7: never
        /// "allowed, then every treatment taken away").
        /// </summary>
        private static void UrgentSmoke(List<Character> people)
        {
            var urgent = people.Where(c => !c.IsDead && c.CharacterHealth != null && Patients.IsUrgent(c) && (Patients.IsCrew(c) || Passengers.TreatedNow(c))).ToList();
            var carers = people.Where(c => c.IsBot && !c.IsDead && Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && HomeScope.IsAtHome(c)).Take(3).ToList();
            if (urgent.Count == 0 || carers.Count == 0)
            {
                Log($"略過危急病人的煙霧測試：危急而在照顧中的 {urgent.Count} 人、在家的醫官 {carers.Count} 人（讓人受傷後再跑一次 cwp:selftest）", Color.Orange);
                return;
            }
            var kept = new List<string>();
            var gate = new List<string>();
            var air = new List<string>();
            foreach (var p in urgent)
            {
                string who = $"{p.Name}（{Patients.KindName(Patients.KindOf(p))}，危急：{Patients.UrgencyOf(p)}）";
                try
                {
                    if (Passengers.AirOnly(p) && Passengers.Settings.AirLife && FirstAidRules.LifeCritical(p) && !Passengers.TreatedNow(p)) { air.Add($"{who}：只送空氣的居民有生命危險，卻不給救命的治療"); }
                    var plain = new Dictionary<Identifier, float>();
                    MedicalKnowledge.Lookup(p.CharacterHealth, plain, null, null);
                    foreach (var medic in carers)
                    {
                        foreach (var id in plain.Where(x => x.Value > 0f).Select(x => x.Key))
                        {
                            if (Passengers.Keeps(p, medic, id)) { kept.Add($"{who}：{medic.Name} 會把 {id} 留給船員（乘客留藥）"); }
                            if (Watch.Keeps(p, medic, null, id)) { kept.Add($"{who}：{medic.Name} 會把 {id} 留給危急的人（最後的藥）"); }
                        }
                        if (medic == p || Patients.NeedsNoItem(p) || (Passengers.TreatedNow(p) && !Passengers.Charted(p)) || !RescueGate.Allow(medic, p)) { continue; }
                        var seen = new Dictionary<Identifier, float>();
                        MedicalKnowledge.Lookup(p.CharacterHealth, seen, medic, null);
                        if (!seen.Any(x => x.Value > 0f)) { gate.Add($"{who}：急救不空轉放 {medic.Name} 去，但他能用的治療是空的（原本 {plain.Count(x => x.Value > 0f)} 樣）"); }
                    }
                }
                catch (Exception e) { gate.Add($"{who}：{e.GetType().Name} {e.Message}"); }
            }
            Sweep("危急：病人身上能用的藥不會被留給船員或留給別人", kept, urgent.Count * carers.Count, "對病人與醫官");
            Sweep("危急：只送空氣的居民有生命危險時會治療", air, urgent.Count, "位危急的");
            Sweep("危急：急救不空轉放行的，醫官看到的治療不是空的（不會放行後又全被扣掉）", gate, urgent.Count * carers.Count, "對病人與醫官");
        }
    }
}
