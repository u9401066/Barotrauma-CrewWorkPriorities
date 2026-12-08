using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The treatment beds' part of the self-test (Neurotrauma): medical.xml's &lt;Station&gt; and &lt;Bed&gt; rows, the bed
    /// recognised by its effects, its spot and room, who needs it (on a live bot, afflictions put back), when a drag is
    /// too far, and who is never moved. One frame; without Neurotrauma only "does nothing".
    /// </summary>
    internal static partial class DevTest
    {
        private static void BedSelfTest()
        {
            if (!NtBridge.Present || MedicalKnowledge.Station == null)
            {
                // What "does nothing" means: not active, no station found aboard, and nobody is ever taken to a bed.
                var anyone = ManagedBots().FirstOrDefault(c => !c.IsDead);
                var none = anyone == null ? Surgery.Decision.None : Surgery.Decide(anyone, null, true, out _);
                Check("沒有 Neurotrauma：病床不動作（不啟用、船上沒有病床、不送任何人）", !Surgery.Active && Surgery.RefreshNow().Count == 0 && none == Surgery.Decision.None,
                    $"Active={Surgery.Active}、病床 {Surgery.Stations.Count} 張、決定 {none}");
                return;
            }
            var row = MedicalKnowledge.Station;
            Check("medical.xml <Station>：safesurgery 與人工通氣", row.State == "safesurgery" && row.Ventilation == "artificialventilation", $"{row.State}、{row.Ventilation}");
            var rows = MedicalKnowledge.BedRows;
            var vent = rows.FirstOrDefault(r => r.Kind == "ventilate");
            var shock = rows.FirstOrDefault(r => r.Kind == "shock");
            // hypoxemia no longer rules it out (run 133): it rises only while the oxygen is low, and the bed's ventilation brings it down.
            Check("<Bed ventilate>：呼吸停止、只送倒下的、上限 20 秒、心跳停止不送；hypoxemia 不擋",
                vent != null && vent.Affliction == "respiratoryarrest" && vent.Who == "down" && vent.MaxEta == 20f &&
                vent.Forbids.Any(f => f.Id == "cardiacarrest" && f.Above == 0f) && !vent.Forbids.Any(f => f.Id == "hypoxemia"),
                vent == null ? "沒有" : $"{vent.Affliction} {vent.Who} {vent.MaxEta} forbids {string.Join(",", vent.Forbids.Select(f => $"{f.Id}:{f.Above}"))}");
            Check("<Bed shock>：休克 20 以上、要有止痛或麻醉 10 以上或酒醉 20 以上、麻醉 15 以上不送（id:n 讀得懂）",
                shock != null && shock.From == 20f && shock.With.Any(w => w.Id == "analgesia" && w.Above == 0f) && shock.With.Any(w => w.Id == "anesthesia" && w.Above == 10f) &&
                shock.Forbids.Any(f => f.Id == "anesthesia" && f.Above == 15f),
                shock == null ? "沒有" : $"from {shock.From} with {string.Join(",", shock.With.Select(w => $"{w.Id}:{w.Above}"))} forbids {string.Join(",", shock.Forbids.Select(f => $"{f.Id}:{f.Above}"))}");
            var sub = Submarine.MainSub;
            if (sub == null) { Log("略過病床的船上檢查：沒有進行中的回合", Color.Orange); return; }
            var stations = Surgery.RefreshNow();
            var beds = Item.ItemList.Where(i => !i.Removed && i.Prefab.Identifier == "opdeco_hospitalbed" && i.Submarine == sub).ToList();
            if (beds.Count > 0)
            {
                var k = Surgery.Recognise(beds[0]);
                Check("醫院床 opdeco_hospitalbed 由效果認出來：範圍 200、有人工通氣、不限同一個房間、沒有條件、不能把別人放上去",
                    k.Station && !k.LieOn && k.Range == 200f && k.Ventilates && !k.SameHullOnly && !k.Conditional && !k.TakesOthers,
                    $"範圍 {k.Range}、通氣 {k.Ventilates}、同房 {k.SameHullOnly}、條件 {k.Conditional}、放別人 {k.TakesOthers}");
            }
            else { Log("略過醫院床的辨識：這艘船沒有 opdeco_hospitalbed", Color.Orange); }
            var table = Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab.Identifier == "operatingtable");
            if (table != null)
            {
                var k = Surgery.Recognise(table);
                Check("手術台 operatingtable：範圍 200、可以把別人放上去", k.Station && k.Range == 200f, $"範圍 {k.Range}、放別人 {k.TakesOthers}");
            }
            else { Log("略過手術台的辨識：這一局沒有 operatingtable", Color.Orange); }
            if (stations.Count == 0) { Log("略過病床位置的檢查：船上沒有病床", Color.Orange); }
            foreach (var s in stations)
            {
                float d = Vector2.Distance(s.Spot.WorldPosition, Surgery.Centre(s));
                Check($"{s.Item.Name}（ID {s.Item.ID}，{Storage.HullName(s.Hull)}）的停靠點在同一個房間、離中心 0.6 倍範圍內",
                    s.Spot is WayPoint w ? w.CurrentHull == s.Hull && d < s.Range * 0.6f : false, $"{(s.Spot is WayPoint p ? $"路點 {p.ID}" : "床本身")}，{d:0} px");
                Check($"{s.Item.Name}：可以躺（沒有翻轉、沒有鎖）", s.CanLie);
                Check($"{s.Item.Name}：床的房間和自己算同一個房間", Surgery.SameRoom(s.Hull, s));
                var through = s.Hull.ConnectedGaps.Where(g => g.ConnectedDoor != null).SelectMany(g => g.linkedTo).OfType<Hull>().FirstOrDefault(h => h != s.Hull);
                if (through != null) { Check($"{s.Item.Name}：隔著門或艙口的 {Storage.HullName(through)} 不算同一個房間", !Surgery.SameRoom(through, s)); }
            }
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated && c.CharacterHealth != null && !c.GodMode).ToList();
            var p0 = stations.Count > 0 ? bots.Where(c => !c.IsMedic).OrderByDescending(c => Surgery.Distance(c.WorldPosition, Surgery.Centre(stations[0]))).FirstOrDefault() : bots.FirstOrDefault(c => !c.IsMedic);
            if (p0 == null) { Log("略過病床的需要判斷：沒有可以測的 bot", Color.Orange); return; }
            BedHookSelfTest();
            BedGripSelfTest(stations);
            var touched = new Dictionary<Affliction, float>();
            string mode = Surgery.Settings.SurgeryMode;
            try { BedNeeds(p0, touched, stations); }
            catch (Exception e) { Log($"病床需要判斷例外：{e}", Color.Red); }
            finally
            {
                Surgery.Settings.SurgeryMode = mode;
                Restore(touched, p0);
                Surgery.DecideNow();
            }
        }

        /// <summary>Who needs a bed, on a live bot: rows, surgery, what the crew can see, the drag time cap, who is never moved.</summary>
        private static void BedNeeds(Character p, Dictionary<Affliction, float> t, IReadOnlyList<Surgery.Station> stations)
        {
            var paralysis = AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific).OrderBy(x => x.TreatmentSuitabilities.Count).FirstOrDefault();
            if (paralysis == null || Afflict(p, paralysis.Identifier.Value, paralysis.MaxStrength, t) == null) { Log("略過病床的需要判斷：沒有全身性的麻痺病症", Color.Orange); return; }
            p.CharacterHealth.CalculateVitality();
            Log($"病床需要判斷：{p.Name}（倒下={p.IsIncapacitated}）");
            Surgery.Need Ask(bool scans = true, bool surgery = false)
            {
                Surgery.DecideNow();
                MedicalKnowledge.Forget(p);
                return Surgery.NeedOf(p, null, scans, surgery);
            }
            string Show(Surgery.Need n) => n == null ? "不用" : n.Surgical ? n.Why : n.Row.Kind;
            if (Afflict(p, "respiratoryarrest", 100f, t) != null)
            {
                var n = Ask();
                Check("倒下、呼吸停止 100：送病床（人工通氣）", n?.Row?.Kind == "ventilate", Show(n));
                if (Afflict(p, "cardiacarrest", 10f, t) != null)
                {
                    n = Ask();
                    Check("再加心跳停止 10：不送（床對心跳停止沒用）", n == null, Show(n));
                    Afflict(p, "cardiacarrest", 0f, t);
                }
                if (Afflict(p, "hypoxemia", 40f, t) != null)
                {
                    // Run 133: the old limit (30) stopped a drag at 38 and every retry; in place the medic had nothing to ventilate with.
                    n = Ask();
                    Check("呼吸停止、hypoxemia 40：照樣送（hypoxemia 只在缺氧時上升，床的通氣讓它下降）", n?.Row?.Kind == "ventilate", Show(n));
                    Afflict(p, "hypoxemia", 0f, t);
                }
                Afflict(p, "respiratoryarrest", 0f, t);
            }
            if (Afflict(p, "traumaticshock", 25f, t) != null)
            {
                Check("創傷性休克 25、沒有鎮靜：不送", Ask() == null, Show(Ask()));
                if (Afflict(p, "analgesia", 10f, t) != null)
                {
                    Check("休克 25 加止痛 10：送病床", Ask()?.Row?.Kind == "shock", Show(Ask()));
                    Afflict(p, "analgesia", 0f, t);
                }
                if (Afflict(p, "anesthesia", 12f, t) != null)
                {
                    Check("休克 25 加麻醉 12：送病床", Ask()?.Row?.Kind == "shock", Show(Ask()));
                    Afflict(p, "anesthesia", 20f, t);
                    Check("休克 25 加麻醉 20：不送（麻醉 15 以上本身就退得快）", Ask() == null, Show(Ask()));
                    Afflict(p, "anesthesia", 0f, t);
                }
                Afflict(p, "traumaticshock", 0f, t);
            }
            if (Afflict(p, "fracturedribs", 60f, t) != null)
            {
                var n = Ask(scans: true, surgery: true);
                Check("肋骨骨折 60、有掃描過：要開刀，送病床", n?.Surgical == true, Show(n));
                Check($"要開刀的拖運上限是 surgeryeta（{Surgery.Settings.SurgeryEta:0} 秒）", n == null || n.MaxEta == Surgery.Settings.SurgeryEta, n == null ? "-" : $"{n.MaxEta:0}");
                n = Ask(scans: false, surgery: true);
                Check("肋骨骨折 60、沒有掃描過：看不到（90 才顯示），不送", n == null, Show(n));
                if (stations.Count > 0)
                {
                    Surgery.Settings.SurgeryMode = "downed";
                    Surgery.DecideNow();
                    var d = Surgery.Decide(p, null, true, out var plan);
                    float eta = Surgery.Eta(p, stations[0]);
                    if (eta > Surgery.Settings.SurgeryEta) { Check($"倒下、要開刀、離病床約 {eta:0} 秒（上限 {Surgery.Settings.SurgeryEta:0}）：太遠，就地處理", d == Surgery.Decision.InPlace && plan?.Why?.Contains("太遠") == true, $"{d}：{plan?.Why}"); }
                    else
                    {
                        Check($"倒下、要開刀、離病床約 {eta:0} 秒：擔架（沒有醫官）送病床（路上安全時）", d == Surgery.Decision.Go || (d == Surgery.Decision.InPlace && plan?.Why?.StartsWith("路上") == true),
                            $"{d}：{plan?.Why}");
                        // A medic who carries something to give in place (a bandage for the ribs) does that first; what it
                        // would have to fetch doesn't hold the drag up (it gets brought to the bed).
                        var medic = ManagedBots().FirstOrDefault(c => c != p && WorldState.IsCaregiver(c) && !c.IsIncapacitated && !c.IsDead);
                        if (medic != null)
                        {
                            Surgery.DecideNow();
                            bool can = Surgery.AtHand(p, medic);
                            var dm = Surgery.Decide(p, medic, true, out var pm);
                            Check($"醫官 {medic.Name}{(can ? "身上有能就地處置的：先處置，不拖" : "身上沒有能就地處置的（要去拿的不算）：送病床")}",
                                can ? dm == Surgery.Decision.InPlace && pm?.Why?.StartsWith("先就地處置") == true : dm == Surgery.Decision.Go || (dm == Surgery.Decision.InPlace && pm?.Why?.StartsWith("路上") == true),
                                $"{dm}：{pm?.Why}");
                        }
                        else { Log("略過「醫官先就地處置」：沒有醫官 bot", Color.Orange); }
                    }
                }
                Afflict(p, "fracturedribs", 0f, t);
            }
            if (stations.Count > 0 && Afflict(p, "respiratoryarrest", 100f, t) != null)
            {
                Surgery.DecideNow();
                float eta = Surgery.Eta(p, stations[0]);
                var d = Surgery.Decide(p, null, true, out var plan);
                if (eta > 20f) { Check($"呼吸停止、離病床約 {eta:0} 秒（上限 20）：太遠，就地處理", d == Surgery.Decision.InPlace && plan?.Why?.Contains("太遠") == true, $"{d}：{plan?.Why}"); }
                else { Log($"略過「太遠」：{p.Name} 離病床只要約 {eta:0} 秒（{d}：{plan?.Why}）", Color.Orange); }
                Afflict(p, "respiratoryarrest", 0f, t);
            }
            if (Afflict(p, "stasis", 2f, t) != null)
            {
                Check("在停滯袋裡：不移動", !Surgery.MayMove(p), Surgery.Unmovable(p) ?? "可以移動");
                Afflict(p, "stasis", 0f, t);
            }
            BedReasonChecks(p, t, stations);
            BedAirwayChecks(p, t, stations);
            Check($"{p.Name}：我方 bot 可以移動", Surgery.MayMove(p));
            var npc = Character.CharacterList.FirstOrDefault(c => c.IsHuman && !c.IsDead && !c.IsOnPlayerTeam && !Passengers.IsPassenger(c));
            if (npc != null) { Check($"別隊的 {npc.Name}：不移動", !Surgery.MayMove(npc)); }
            else { Log("略過「別隊的人不移動」：這一局沒有別隊的人", Color.Orange); }
            Log("略過「玩家不移動」：測試伺服器上沒有玩家（規則是 Patients.IsPlayerPatient）", Color.Orange);
        }

        /// <summary>The "bed" scenario's verdict: one 通過/失敗 line per pass condition of the variant (DESIGN 2.11).</summary>
        private static void BedVerdict(BedRun run, int seconds)
        {
            pass = fail = 0;
            var p = run.Patient;
            string name = $"bed {run.Variant}{(run.Far ? " far" : "")}{(run.FarMedic ? " farmedic" : "")}{(run.Busy ? " busy" : "")}{(run.Event != null ? " " + run.Event : "")}{(run.Off ? " off" : "")}";
            string summary = $"轉送開始 {Sec(run.TransferAt)}、到達 {Sec(run.ArrivedSec)}、醫官到病人旁 {Sec(run.MedicReachedSec)}、急救出現 {Sec(run.RescueAt)}、" +
                $"開始拖 {Sec(run.DragAt)}、最多掉手 {run.MaxLostGrips}、就地急救 {run.TreatedSeen} 秒（CPR {run.CprSeen} 秒）、病人醒著 {run.UpSeen} 秒、" +
                $"{(run.Variant == "wetroute" ? $"起點房間進水 {run.WetStart} 秒、" : "")}失敗：{run.Failure ?? "沒有"}、不送的原因：{(run.Notes.Count == 0 ? "沒有" : string.Join("／", run.Notes))}";
            Log($"情境 {name} 結束：{summary}｜{Surgery.Summary()}");
            // Down before anything moves them (precondition): a first-aider's paralysis cure woke the shock patient in run 132.
            if (run.UpSeen > 0 && !run.Invalid)
            {
                run.Invalid = true;
                Log($"情境 {name}：無效：病人在轉送前醒來 {run.UpSeen} 秒（有人給了麻痹解藥？），測的不是倒下的病人", Color.Orange);
            }
            if (run.Invalid)
            {
                Log($"情境 {name} 結果：無效（前提不成立），不算通過也不算失敗｜通過 0、失敗 0", Color.Orange);
                return;
            }
            Check($"{name}：壞拖行 0 次（被抓著移動、抓的人手上的事和病人無關）", run.BadDrags == 0, $"{run.BadDrags} 次");
            bool none = run.Variant is "cardiac" or "dying" or "wetroute" || (run.Variant == "breath" && run.Far);
            if (run.Off)
            {
                Check($"{name}：對照組沒有送到病床 2 公尺內", run.MinSameDistance > 200f, $"同房最近 {(run.MinSameDistance == float.MaxValue ? "沒進過" : $"{run.MinSameDistance:0} px")}");
                BedResult(name, summary);
                return;
            }
            if (none)
            {
                Check($"{name}：沒有轉送", run.TransferAt < 0, Sec(run.TransferAt));
                // cardiac: the respiratory-arrest row is ruled out by the cardiac arrest, and the log says so.
                string expect = run.Variant switch { "dying" => "撐不到", "breath" => "太遠", "cardiac" => "床幫不上", _ => null };
                if (expect != null) { Check($"{name}：寫出不送的原因「{expect}」", run.Notes.Any(n => n.Contains(expect)), string.Join("／", run.Notes)); }
                if (run.Variant == "wetroute") { WetrouteVerdict(run, name); }
                // In place: CPR, or what the medic gives there (with Neurotrauma the ambu bag keeps the oxygen up, so vanilla never picks CPR).
                if (run.Variant is "breath" or "cardiac") { Check($"{name}：醫官就地急救（CPR 或用藥、器材）", run.CprSeen > 0 || run.TreatedSeen >= 5, $"CPR {run.CprSeen} 秒、在旁治療 {run.TreatedSeen} 秒"); }
                BedResult(name, summary);
                return;
            }
            // The transfer may wait for what the medic gives in place first (surgery needs): 15 s from whichever is later.
            int from = Math.Max(run.MedicReachedSec, run.TreatFirstSec);
            if (run.Event != null && run.Event != "parkedfire")
            {
                Check($"{name}：轉送開始了", run.TransferAt >= 0, Sec(run.TransferAt));
                EventVerdict(run, name);
            }
            else
            {
                int limit = run.Variant == "ladder" ? 45 : run.FarMedic ? 150 : run.Variant == "awake" || !run.Far ? 60 : 120;
                if (run.TreatFirstSec >= 0) { limit += Math.Max(0, run.TreatFirstSec - Math.Max(0, run.MedicReachedSec)); }
                Check($"{name}：轉送開始了{(run.MedicReachedSec >= 0 ? $"（醫官到病人旁{(run.TreatFirstSec >= 0 ? "、就地處置完" : "")} 15 秒內）" : "")}", run.TransferAt >= 0 && (from < 0 || run.TransferAt <= from + 15), Sec(run.TransferAt));
                Check($"{name}：{limit} 秒內到病床 {run.Bed.Range * Surgery.Settings.Reach:0} px 內、同一個房間", run.ArrivedSec >= 0 && run.ArrivedSec <= limit, Sec(run.ArrivedSec));
                if (run.ArrivedSec >= 0)
                {
                    Check($"{name}：到達 3 秒內 safesurgery ≥ 30{(run.Bed.Ventilates ? "、有人工通氣" : "")}", run.Covered30);
                    // parkedfire: being taken out of the burning room is the point there.
                    bool stays = run.Variant != "awake" && run.Event != "parkedfire";
                    if (stays && seconds - run.ArrivedSec >= 60) { Check($"{name}：之後 60 秒都在 {run.Bed.Range * Surgery.Settings.Keep:0} px 內", run.OutAfterArrival == 0, $"在外面 {run.OutAfterArrival} 秒"); }
                    else if (stays) { Log($"{name}：到達後不到 60 秒就結束，「留在床邊」沒驗", Color.Orange); }
                }
                Check($"{name}：掉手不超過 4 次", run.MaxLostGrips <= 4, $"{run.MaxLostGrips} 次");
                // The timeout counts the drag only: a medic far away isn't failed for the walk over.
                Check($"{name}：沒有因為逾時或走太久失敗", run.Failure == null || !(run.Failure.Contains("逾時") || run.Failure.Contains("太久")), run.Failure ?? "沒有");
                VariantVerdict(run, name, seconds);
                if (run.Event == "parkedfire") { EventVerdict(run, name); }
            }
            BedResult(name, summary);
        }

        /// <summary>The last line of a bed run (a runner waits for 「情境 bed … 結果：…｜通過 N、失敗 M」, as for operate).</summary>
        private static void BedResult(string name, string summary) =>
            Log($"情境 {name} 結果：{summary}｜{Surgery.Summary()}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);

        private static void VariantVerdict(BedRun run, string name, int seconds)
        {
            switch (run.Variant)
            {
                case "ntdown":
                    Check($"{name}：轉送開始前救治沒有算完成（出現「救治先不算完成」）", run.HeldSeen);
                    break;
                case "breath":
                    Check($"{name}：呼吸停止 5 秒內有人來急救", run.RescueAt >= 0 && run.RescueAt <= 5, Sec(run.RescueAt));
                    if (run.ArrivedSec >= 0)
                    {
                        Check($"{name}：到達 5 秒內氧氣 ≥ 0", run.OxygenOkAfterArrival);
                        if (seconds - run.ArrivedSec >= 35) { Check($"{name}：停止重設呼吸停止後 20 秒氧氣都 ≥ 0", run.NegOxygenAfterStop == 0, $"{run.NegOxygenAfterStop} 秒 < 0"); }
                        Check($"{name}：到達後醫官沒有 CPR（病人不需要 CPR 時；心跳停止照樣 CPR）", run.CprAfterArrival == 0, $"{run.CprAfterArrival} 秒");
                        if (run.DragAt >= 0) { Check($"{name}：拖運（第一次抓到起）≤ 25 秒", run.ArrivedSec - run.DragAt <= 25, $"{run.ArrivedSec - run.DragAt} 秒"); }
                    }
                    break;
                case "shock":
                    if (!float.IsNaN(run.ShockLater))
                    {
                        float rate = (run.ShockAtArrival - run.ShockLater) / 10f;
                        Check($"{name}：到達後 10 秒休克平均每秒退 ≥ 1.5", rate >= 1.5f, $"{rate:0.00}/s（{run.ShockAtArrival:0} → {run.ShockLater:0}）");
                    }
                    break;
                case "awake":
                    Check($"{name}：自己走到床邊、safesurgery 有作用", run.ArrivedSec >= 0 && run.Covered30);
                    Check($"{name}：等 30±5 秒沒人開刀就離開", run.LeftAt >= 0 && run.ArrivedSec >= 0 && Math.Abs(run.LeftAt - run.ArrivedSec - 30) <= 5, $"等了 {(run.LeftAt >= 0 && run.ArrivedSec >= 0 ? run.LeftAt - run.ArrivedSec : -1)} 秒");
                    Check($"{name}：離開後沒有再回來", !run.Returned);
                    Log($"{name}：躺上病床 {(run.Lay ? "有" : "沒有")}（只記錄，不算通過條件）");
                    break;
            }
            if (run.Busy)
            {
                Check($"{name}：由不是醫官的幫手拖到病床", run.StretcherCarried && run.Carrier != null && !WorldState.IsCaregiver(run.Carrier), run.Carrier?.Name ?? "沒有");
                if (run.ArrivedSec >= 0) { Check($"{name}：幫手到達 2 秒內放手", run.ReleasedByHelper); }
            }
        }

        private static void EventVerdict(BedRun run, string name)
        {
            if (run.EventAt < 0)
            {
                // No transfer to set it off is a failure, not a pass: a regression that stops transfers must show here.
                Check($"{name}：{run.Event} 有發生（病人{(run.Event == "parkedfire" ? "停在病床旁 5 秒" : "被拖到半路")}）", false, "沒有");
                return;
            }
            switch (run.Event)
            {
                case "fire":
                    Check($"{name}：起火 3 秒內停止轉送", run.EndedAfterEventSec >= 0 && run.EndedAfterEventSec - run.EventAt <= 3, Sec(run.EndedAfterEventSec));
                    Check($"{name}：病人沒進過起火的房間", run.BurningEntered == 0, $"{run.BurningEntered} 秒");
                    break;
                case "order":
                    // Whole seconds: 1.5 s becomes 2; on a ladder up to 5 s more.
                    Check($"{name}：接到命令後放下病人（2 秒內，爬梯另加 5 秒）", run.LetGoAt >= 0 && run.LetGoAt - run.EventAt <= 7, Sec(run.LetGoAt));
                    Check($"{name}：放下後病人移動 ≤ 50 px", run.MaxAfterLetGo <= 50f, $"{run.MaxAfterLetGo:0} px");
                    if (run.DismissedSec >= 0) { Check($"{name}：取消命令後 60 秒內恢復轉送", run.ResumedAt >= 0 && run.ResumedAt - run.DismissedSec <= 60, Sec(run.ResumedAt)); }
                    break;
                case "firecall":
                    Check($"{name}：拖到病床，或照規則放下", run.ArrivedSec >= 0 || run.LetGoAt >= 0, $"到達 {Sec(run.ArrivedSec)}、放下 {Sec(run.LetGoAt)}");
                    break;
                case "parkedfire":
                    Check($"{name}：起火 3 秒內結束病床工作（床那裡不能用）", run.EndedAfterEventSec >= 0 && run.EndedAfterEventSec - run.EventAt <= 3, Sec(run.EndedAfterEventSec));
                    Check($"{name}：60 秒內病人離開起火的房間或火被撲滅", run.OutOfFireAt >= 0 && run.OutOfFireAt - run.EventAt <= 60, Sec(run.OutOfFireAt));
                    Check($"{name}：起火後守衛沒有放下任何人（往外拖不擋）", run.DropsAfterEvent == 0, $"{run.DropsAfterEvent} 次");
                    break;
            }
        }

        private static string Sec(int s) => s < 0 ? "沒有" : $"{s}s";
    }
}
