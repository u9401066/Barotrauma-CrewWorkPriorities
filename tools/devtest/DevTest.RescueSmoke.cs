using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.7's rescue smoke checks (resuscitation, surgery for passengers, the mission's people), run by cwp:selftest
    /// against what is really loaded and who is really in the round: every item prefab of every enabled mod that declares
    /// a treatment for an arrest, fibrillation or hypoxemia is among the life-savers the rescuer gives first; with
    /// Neurotrauma the manual defibrillator treats a cardiac arrest and stands in for a missing AED; vanilla's "can't treat"
    /// text names the patient (the per-patient hold relies on it); every character present: the answers don't throw, whoever
    /// needs CPR is let through by the gate and urgent, a rescuer holding someone who needs CPR is doing it (also between
    /// the items it gives), nobody in arrest is dragged for surgery, a respiratory arrest on ventilation doesn't stop the
    /// operation, a surgical drag is only for someone a bot will operate on, a mission's people (escortees and an abandoned
    /// outpost's hostages brought home) are patients and never rationed, and the medic's hold on the guns only for an
    /// urgent patient in care. Each failure names the item or the person.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RescueSmoke()
        {
            LifeSaverSmoke();
            InjectorEvidenceSmoke();
            CannotTreatTextSmoke();
            RescueObjectiveSmoke();
            if (Submarine.MainSub == null) { Log("略過搶救的角色煙霧測試：沒有進行中的回合", Color.Orange); return; }
            RescuePeopleSmoke();
            RescueMissionSmoke();
        }

        /// <summary>Compare the winning injector's loaded status effects with both rescue lists, independent of its advertised score.</summary>
        private static void InjectorEvidenceSmoke()
        {
            var item = "scp_adrenaline".ToIdentifier();
            var arrest = "cardiacarrest".ToIdentifier();
            var lack = "hypoxemia".ToIdentifier();
            var original = "adrenaline".ToIdentifier();
            if (!ItemPrefab.Prefabs.TryGet(item, out var prefab) || ItemBans.Banned(item) ||
                !AfflictionPrefab.Prefabs.TryGet(arrest, out var heart) || !AfflictionPrefab.Prefabs.TryGet(lack, out var oxygen)) { return; }
            var owner = Mods.All.FirstOrDefault(m => m.Package == prefab.ContentPackage);
            bool patched = owner?.Id == "3857459586" && Mods.Of("enhancedarmaments")?.On == true && Mods.Of("neurotrauma")?.On == true;
            bool veto = MedicalKnowledge.ExcludedByTable(item, arrest);
            var dose = MedicalKnowledge.Of(lack)?.Remedies.FirstOrDefault(r => r.Item == item && r.Source == MedicalKnowledge.Source.Table);
            if (!patched)
            {
                Check("沒啟用 EA 的 NTCS 注射器覆寫時不套用它的急救規則", !veto && dose == null);
                return;
            }
            bool coded = NtBridge.CodedItems().Any(i => i.ToIdentifier() == item);
            bool restart = coded || EffectScan.Lowers(prefab, heart).Patient;
            bool treatsLack = coded || EffectScan.Lowers(prefab, oxygen).Patient;
            var first = Resuscitation.SaversFor(arrest).ToHashSet();
            Check("注射器的宣告不能獨自讓它列為心跳停止的救命品", veto == !restart &&
                (restart || (!first.Contains(item) && MedicalKnowledge.NoUse(item, arrest, null, null) &&
                    Resuscitation.SuitabilityFor(item, prefab, arrest) == 0f)), owner.Name);
            Check("注射器的缺氧血症處置依病人實際效果，限醫療 35", (dose != null) == treatsLack &&
                (!treatsLack || (dose.Strict && dose.Skill == "medical:35" && Resuscitation.SaversFor(lack).Contains(item))));
            if (!ItemBans.Banned(original) && ItemPrefab.Prefabs.ContainsKey(original))
            {
                Check("原版腎上腺素仍可優先搶救心跳停止", first.Contains(original));
            }
        }

        private static readonly string[] LifeIds = { "cardiacarrest", "respiratoryarrest", "fibrillation", "hypoxemia" };

        /// <summary>Fixed controls for the mining outpost's misleading tag, mixed objectives and tag-only rescue missions.</summary>
        private static void RescueObjectiveSmoke()
        {
            var id = "RescueminersColition1".ToIdentifier();
            var tags = new[] { "RescueminersColition".ToIdentifier() };
            var destroy = "OutpostDestroy".ToIdentifier();
            Check("清剿礦站的泥偶迅猛龍，不因任務標籤誤報有人質",
                !Patients.RescueObjective(id, destroy, tags, outpost: true, hostages: false, killTargets: true));
            Check("尚未生成或已清空敵人的清剿站點，不發接回人質簡報",
                !Patients.RescueObjective(id, destroy, tags, outpost: true, hostages: false, killTargets: false));
            Check("自訂站點只有明確清剿目標時，清剿優先於救援標籤",
                !Patients.RescueObjective(id, "custom".ToIdentifier(), tags, outpost: true, hostages: false, killTargets: true));
            Check("混合任務既要清剿又有人質，仍要把人帶回來",
                Patients.RescueObjective(id, destroy, Array.Empty<Identifier>(), outpost: true, hostages: true, killTargets: true));
            Check("只有待救人質，即使任務名稱與標籤都沒有救援字樣仍須接人",
                Patients.RescueObjective("visitors".ToIdentifier(), "custom".ToIdentifier(), null, outpost: true, hostages: true, killTargets: false));
            Check("尚未生成人質的救援站點，保留明確救援類型",
                Patients.RescueObjective("station".ToIdentifier(), "OutpostRescue".ToIdentifier(), null, outpost: true, hostages: false, killTargets: false));
            Check("非站點模組用救援標籤標記的任務仍須接人",
                Patients.RescueObjective("wreck".ToIdentifier(), "custom".ToIdentifier(), tags, outpost: false, hostages: false, killTargets: false));
            Check("無標籤的船員救援仍可由任務識別碼判斷",
                Patients.RescueObjective("ntme_crewrescue".ToIdentifier(), "wreck".ToIdentifier(), null, outpost: false, hostages: false, killTargets: false));
        }

        /// <summary>
        /// Every item prefab that declares a treatment for an arrest, fibrillation or hypoxemia (any enabled mod) is a
        /// life-saver for it, unless medical.xml rules it out there (from="999") or it needs surgery first (a token declaration
        /// of <see cref="ItemCatalog.NegligibleSuitability"/> or less isn't a declaration); the AED stand-in
        /// and what to take along name real, unbanned items.
        /// </summary>
        private static void LifeSaverSmoke()
        {
            var missing = new List<string>();
            int declared = 0;
            foreach (var id in LifeIds.Select(i => i.ToIdentifier()))
            {
                if (!AfflictionPrefab.Prefabs.ContainsKey(id)) { continue; }
                var savers = Resuscitation.SaversFor(id).ToHashSet();
                var ruledOut = MedicalKnowledge.Of(id)?.Remedies.Where(r => r.From >= 999f || r.Effect <= 0f || !string.IsNullOrEmpty(r.Requires)).Select(r => r.Item).ToHashSet() ?? new HashSet<Identifier>();
                foreach (var p in ItemPrefab.Prefabs)
                {
                    try
                    {
                        // 2.21.3: a token declaration isn't one (ItemCatalog reads none below NegligibleSuitability): the
                        // AutoPulse's 0.0009 for a respiratory arrest. Its code (cpr_buff_auto) lowers cardiac arrest only,
                        // oxygen loss by 3/s against the arrest's 15/s; the bag-valve mask is what treats it.
                        if (p.GetTreatmentSuitability(id) <= ItemCatalog.NegligibleSuitability) { continue; }
                        declared++;
                        if (!savers.Contains(p.Identifier) && !ruledOut.Contains(p.Identifier)) { missing.Add($"{ItemLabel(p)}：宣告能治 {id}，心跳／呼吸停止時卻不算救命品（會被身上的繃帶擋住）"); }
                    }
                    catch (Exception e) { missing.Add($"{ItemLabel(p)}：{e.GetType().Name} {e.Message}"); }
                }
            }
            Sweep("救命品：每個宣告能治心跳停止、呼吸停止、心室顫動、缺氧血症的物品（所有模組）都排在最前面", missing, declared, "項宣告");

            var problems = new List<string>();
            if (NtBridge.Present && ItemPrefab.Prefabs.ContainsKey("defibrillator".ToIdentifier()))
            {
                bool row = MedicalKnowledge.Of("cardiacarrest".ToIdentifier())?.Remedies.Any(r => r.Item == "defibrillator" && r.Source == MedicalKnowledge.Source.Table && r.Effect > 0f) == true;
                if (!row) { problems.Add("medical.xml 沒有手動電擊器（defibrillator）治心跳停止的那一行"); }
                if (!Resuscitation.SaversFor("cardiacarrest".ToIdentifier()).Contains("defibrillator".ToIdentifier())) { problems.Add("手動電擊器不算心跳停止的救命品"); }
            }
            foreach (var k in MedicalKnowledge.Kit())
            {
                try
                {
                    if (MedicalKnowledge.StandIn(k.Item) is { } s && (s.Aboard <= 0 || s.Item == k.Item || ItemBans.Banned(s.Item) ||
                        MedicalKnowledge.IsReusable(s.Item) != MedicalKnowledge.IsReusable(k.Item)))
                    {
                        problems.Add($"整備清單：{k.Name} 的代替品 {s.Name} 不對（船上 {s.Aboard}、可重複用 {MedicalKnowledge.IsReusable(s.Item)}／{MedicalKnowledge.IsReusable(k.Item)}）");
                    }
                }
                catch (Exception e) { problems.Add($"整備清單 {k.Name}：{e.GetType().Name} {e.Message}"); }
            }
            var take = Resuscitation.TakeAlong(null);
            foreach (var t in take.Where(t => !ItemPrefab.Prefabs.ContainsKey(t.Item) || ItemBans.Banned(t.Item))) { problems.Add($"救人任務要帶的 {t.Name}[{t.Item}] 不存在或被禁用"); }
            Log($"救人任務要帶：{(take.Count == 0 ? "（沒有認得的）" : string.Join("、", take.Select(t => $"{t.Name} 船上 {t.Aboard}")))}");
            Sweep("救命品：手動電擊器（Neurotrauma）、整備清單的代替品、救人任務要帶的東西", problems, MedicalKnowledge.Kit().Count + take.Count, "項");
        }

        /// <summary>Vanilla's "can't treat" text has the patient's name in it (the per-patient hold, &lt;Speech ownlines&gt;, keys on the text).</summary>
        private static void CannotTreatTextSmoke()
        {
            string raw = TextManager.Get("dialogcannottreatpatient").Value ?? "";
            Check("對話：原版「無法治療 X」的句子帶病人名字（才能每個病人各自靜音）", raw.Contains("[name]"), raw);
        }

        /// <summary>
        /// Every character in the round: the resuscitation, surgery and forecast answers don't throw; whoever needs CPR is
        /// urgent and needs no item at the gate; nobody in arrest is dragged for surgery; a surgical drag only for someone a
        /// bot will operate on (and not refused for who they are by the operating pass); a mission's people are never rationed.
        /// </summary>
        private static void RescuePeopleSmoke()
        {
            var people = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman).ToList();
            var medic = people.FirstOrDefault(c => Config.IsManagedBot(c) && WorldState.IsCaregiver(c)) ?? people.FirstOrDefault(c => Config.IsManagedBot(c));
            var errors = new List<string>();
            var cpr = new List<string>();
            var drag = new List<string>();
            var mission = new List<string>();
            var guns = new List<string>();
            var roster = new List<string>();
            var vented = new List<string>();
            int arrests = 0, downs = 0, missionPeople = 0, ventedCount = 0;
            foreach (var c in people)
            {
                string who = $"{c.Name}（{Patients.KindName(Patients.KindOf(c))}，{Storage.HullName(c.CurrentHull)}）";
                try
                {
                    string arrest = Resuscitation.ArrestOf(c);
                    bool needsCpr = Resuscitation.NeedsCpr(c);
                    var outlook = Triage.Of(c);
                    Resuscitation.LifeAfflictions(c);
                    Surgery.NotOperable(c);
                    string blocks = Surgery.ArrestBlocks(c);
                    if (arrest != null)
                    {
                        arrests++;
                        roster.Add($"{c.Name} {arrest}{(needsCpr ? "·要 CPR" : "")}·預測{(double.IsInfinity(outlook.Death) ? "撐得過" : $"約 {outlook.Death:0} 秒")}");
                    }
                    if (needsCpr && !(Patients.IsUrgent(c) && Patients.NeedsNoItem(c))) { cpr.Add($"{who}：要 CPR，卻不算危急（{Patients.IsUrgent(c)}）或不算「不用東西也能救」（{Patients.NeedsNoItem(c)}）：急救的關卡會擋住"); }
                    if (Patients.MissionCritical(c))
                    {
                        missionPeople++;
                        if (Passengers.Settings.Mission && medic != null && Passengers.TreatedNow(c) &&
                            MedicalKnowledge.Kit().Select(k => k.Item).FirstOrDefault(id => Passengers.Keeps(c, medic, id)) is Identifier kept && !kept.IsEmpty)
                        {
                            mission.Add($"{who}：任務「{Patients.MissionOf(c)}」要救的人，{kept} 卻會留給船員");
                        }
                    }
                    if (!c.IsIncapacitated || c.CurrentHull == null) { continue; }
                    downs++;
                    // Ventilated at a bed: the bed treats the respiratory arrest, so what holds it (an internal bleed) is still operated on.
                    if (Resuscitation.RespiratoryArrest(c) && !Resuscitation.CardiacArrest(c) && Resuscitation.Ventilated(c))
                    {
                        ventedCount++;
                        if (Surgery.PatientGate(c, out _) is string held && held.EndsWith("先急救")) { vented.Add($"{who}：呼吸停止但通氣中（原版氧氣 {c.Oxygen:0}），開刀那一關卻說「{held}」"); }
                    }
                    var d = Surgery.Decide(c, medic, medic != null && Surgery.Sees(c, medic), out var plan);
                    if (d == Surgery.Decision.Go && plan?.Need?.Surgical == true)
                    {
                        if (blocks != null) { drag.Add($"{who}：{blocks}，卻要拖去開刀（{plan.Need.Why}）"); }
                        if (Surgery.Settings.Operate && Surgery.NotOperable(c) is string no) { drag.Add($"{who}：要拖去開刀，但開刀那一關會說「{no}」"); }
                        if (Surgery.PatientGate(c, out _) is string gate && gate == Surgery.NotOperable(c)) { drag.Add($"{who}：拖去開刀，開刀那一關卻因為身分擋下：{gate}"); }
                    }
                }
                catch (Exception e) { errors.Add($"{who}：{e.GetType().Name} {e.Message}"); }
            }
            var holding = new List<string>();
            int holders = HoldingWithoutCpr(people, holding);
            foreach (var m in people.Where(c => Config.IsManagedBot(c) && WorldState.IsCaregiver(c)))
            {
                try
                {
                    if (!MedicDuty.KeptFromGuns(m, out string why)) { continue; }
                    var target = (m.AIController as HumanAIController) is HumanAIController ai ? MedicDuty.RescueTarget(ai) : null;
                    if (why == null) { guns.Add($"{m.Name}：不去砲位卻沒有原因"); }
                    if (target != null && !(Patients.InCare(target, m) && Patients.IsUrgent(target))) { guns.Add($"{m.Name}：不去砲位，但正在處理的 {target.Name} 不危急或不在照顧中"); }
                    (m.AIController as HumanAIController)?.ObjectiveManager.Objectives.ForEach(o => MedicDuty.IsGunJob(o));
                }
                catch (Exception e) { guns.Add($"{m.Name}：{e.GetType().Name} {e.Message}"); }
            }
            Log($"心肺停止的人（{arrests}）：{(roster.Count == 0 ? "沒有（讓人心跳停止後再跑一次 cwp:selftest 才看得到 CPR 和拖運的檢查）" : string.Join("｜", roster.Take(10)))}");
            Sweep("搶救：每個角色的心肺停止、CPR、開刀、傷勢預測判斷都不出錯", errors, people.Count, "個角色");
            Sweep("搶救：要 CPR 的人一定危急、急救關卡放行（不用東西也能救）", cpr, arrests, "個心肺停止的人");
            Sweep("搶救：抱著要 CPR 的病人時一定在做 CPR（給藥之間也是）", holding, holders, "個正在處理要 CPR 病人的救護者");
            Sweep("開刀：心跳／呼吸停止的人不拖去開刀；拖去開刀的人一定有人會替他開", drag, downs, "個倒地的人");
            Sweep("開刀：在病床通氣中的呼吸停止不擋開刀（內出血等照開）", vented, ventedCount, "個通氣中的呼吸停止");
            Sweep("任務：任務要救的人的藥不會留給船員", mission, missionPeople, "個任務要救的人");
            Sweep("醫官與砲位：不去砲位只為了危急、在照顧中的病人", guns, people.Count(c => Config.IsManagedBot(c) && WorldState.IsCaregiver(c)), "位醫官");
        }

        /// <summary>
        /// Every managed rescuer at a patient who needs CPR, holding them, with nothing else under way (no fetch, no walk, no
        /// drag, no operation): it is in the CPR animation. Vanilla's give returns before its CPR, so a medic giving its
        /// carried bandages held the patient in arrest without CPR. A patient whose arrest began after the rescuer's last
        /// decision (within 2 s) can show up once: run cwp:selftest again. Returns how many were looked at.
        /// </summary>
        private static int HoldingWithoutCpr(List<Character> people, List<string> problems)
        {
            if (!Resuscitation.Settings.Cpr) { return 0; }
            int looked = 0;
            foreach (var m in people.Where(c => Config.IsManagedBot(c)))
            {
                try
                {
                    if (m.AIController is not HumanAIController ai || MedicDuty.RescueTarget(ai) is not Character p || p == m) { continue; }
                    if (ai.ObjectiveManager.CurrentObjective?.SubObjectives.FirstOrDefault() is not AIObjectiveRescue r || r.Target != p || r.Abandon || r.SubObjectives.Any()) { continue; }
                    if (m.SelectedCharacter != p || p.SelectedBy != m || !m.CanInteractWith(p) || !Resuscitation.NeedsCpr(p) || Surgery.Operating(p) || Surgery.Dragging(m, p)) { continue; }
                    looked++;
                    if (m.AnimController?.Anim != AnimController.Animation.CPR)
                    {
                        problems.Add($"{m.Name} 抱著 {p.Name}（{Resuscitation.ArrestOf(p) ?? "倒地"}，原版氧氣 {p.Oxygen:0}）卻沒有做 CPR（下一次判斷在 {r.treatmentTimer:0.0} 秒後；最近一分鐘：{Resuscitation.CareText(p, 60.0)}）");
                    }
                }
                catch (Exception e) { problems.Add($"{m.Name}：{e.GetType().Name} {e.Message}"); }
            }
            return looked;
        }

        /// <summary>The round's missions: the names, which bring people back, every escort passenger and every abandoned outpost's hostage brought home is a patient and a mission's person.</summary>
        private static void RescueMissionSmoke()
        {
            var problems = new List<string>();
            var lines = new List<string>();
            var missions = GameMain.GameSession?.Missions?.ToList() ?? new List<Mission>();
            var visitors = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && HomeScope.InStation(c) &&
                (c.IsEscorted || missions.OfType<AbandonedOutpostMission>().Any(m => m.requireRescue.Contains(c)))).ToList();
            if (visitors.Count > 0)
            {
                Check($"哨站身分：{visitors.Count} 名護送對象或人質未列入居民與駐站人手",
                    !visitors.Any(HomeScope.IsDweller) && !visitors.Any(Patients.StaysInPlace));
            }
            foreach (var m in missions)
            {
                try
                {
                    bool back = Patients.BringsBack(m);
                    lines.Add($"{Patients.Name(m)}[{m.Prefab?.Identifier}，{m.GetType().Name}]{(back ? "·要把人帶回來" : "")}");
                    if (m is EscortMission escort)
                    {
                        foreach (var c in escort.characters.Where(c => !c.Removed && !c.IsDead && Passengers.IsPassenger(c) && !Patients.MissionCritical(c)))
                        {
                            problems.Add($"{c.Name}：護送任務「{Patients.Name(m)}」的乘客，卻不算任務要救的人");
                        }
                    }
                    // Vanilla never marks a hostage escorted: the mission's rescue roster identifies these patients.
                    if (m is AbandonedOutpostMission outpost)
                    {
                        if (outpost.requireRescue.Count > 0 && !back) { problems.Add($"「{Patients.Name(m)}」有人質卻未列為救援"); }
                        if (outpost.requireRescue.Count == 0 && outpost.requireKill.Count > 0 && back) { problems.Add($"「{Patients.Name(m)}」只需清剿卻列為救援"); }
                        if (!Passengers.Settings.Enabled) { continue; }
                        foreach (var c in outpost.requireRescue.Where(c => !c.Removed && !c.IsDead))
                        {
                            // Still in the outpost: not yet (no medic is sent into it); brought home: a patient.
                            if (!HomeScope.IsAtHome(c)) { lines.Add($"人質 {c.Name} 還在前哨站"); continue; }
                            var kind = Patients.KindOf(c);
                            if (kind == PatientKind.None) { problems.Add($"{c.Name}：「{Patients.Name(m)}」的人質（{c.TeamID}），卻不是病人（沒有急救、CPR、開刀）"); }
                            else if (Patients.Outsider(c) && !Patients.MissionCritical(c)) { problems.Add($"{c.Name}：「{Patients.Name(m)}」的人質（{Patients.KindName(kind)}），卻不算任務要救的人"); }
                        }
                    }
                }
                catch (Exception e) { problems.Add($"{m?.GetType().Name}：{e.GetType().Name} {e.Message}"); }
            }
            Log($"這一局的任務（{missions.Count}）：{(lines.Count == 0 ? "沒有" : string.Join("｜", lines))}；還有人要接回來的：{(Patients.RescueAhead() is Mission r ? Patients.Name(r) : "沒有")}");
            Sweep("任務：護送任務的乘客、帶回船上的廢棄前哨站人質都是病人，也算任務要救的人（藥不留給船員）", problems, missions.Count, "個任務");
        }
    }
}
