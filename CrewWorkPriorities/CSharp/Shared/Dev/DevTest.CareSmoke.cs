// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.CareSmoke.cs
// contract 2.21.0 (base commit; called from DevTest.Checks.cs). Filled by WP5 medical. Read-only: nothing here changes the round.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of 2.21's medical kinds and g2 on this round's real patients and content: one caregiver per patient, CPR kept while a runner fetches, the life-saver beats CPR's score, strength 0 equals the caregiver order.</summary>
    internal static partial class DevTest
    {
        /// <summary>Runs the care checks on every patient and rescuer present (read-only; cwp_board check and cwp:selftest).</summary>
        private static void CareSmoke()
        {
            LifeSaverScoreSmoke();
            if (Submarine.MainSub == null)
            {
                if (!liveRun) { Log("略過救治的煙霧測試：沒有進行中的回合", Color.Orange); }
                return;
            }
            TreatLeaseSmoke();
            CareOrderSmoke();
            ReserveCareSmoke();
            var unattended = Patients.Unattended(Timing.TotalTime, 5.0);
            Sweep("救治：危急的病人同一間有空著的人超過 5 秒，一定有人在處理", unattended, Patients.Watched, "個危急的病人");
            // 2.21.1 (R-03): the round's record of one patient with two caregivers for over 5 s (expected none).
            Sweep("救治：同一個病人沒有兩個照顧者超過 5 秒（R-03）", Patients.TwoCaregivers(), Patients.CaregiversWatched, "件救治租約");
            CareLines();
            CprRunnerSmoke();
            // Hotfix 2.22.6.1 (H1, H2, H3, H9): DevTest.HotfixCare.cs.
            HotfixCareSmoke();
        }

        /// <summary>2.21.1 (7a): the warden's hand-over lines exist in every language shipped, filled without a bracket left.</summary>
        private static void CareLines()
        {
            var missing = new List<string>();
            foreach (string language in Lines.Shipped)
            {
                foreach (string id in new[] { "care.surgery.handoff", "care.surgery.handoff.none" })
                {
                    string text = Lines.GetIn(language, id, "", ("who", "Brady"));
                    if (!Lines.HasIn(id, language) || text.Contains('[')) { missing.Add($"{language}：{id}"); }
                }
            }
            Check("救治台詞：顧爐交出去去開刀的兩句在三種語言都有", missing.Count == 0, string.Join("、", missing));
        }

        /// <summary>
        /// g2 on the loaded content: every item that treats a cardiac arrest (its own declaration or medical.xml / Neurotrauma's
        /// table) and lies somewhere in the round, brought to a rescuer while the patient's oxygen is at −50, wins vanilla's
        /// carried-item comparison against CPR's 5000: the score LifeFirst raises it to times the suitability the game itself
        /// gives that item against the arrest (AfflictionPrefab.GetTreatmentSuitability on the real item, vanilla's by id or
        /// type and CWP's postfix: not the estimate the raise was computed from). And for each patient in arrest now with
        /// oxygen below zero: the life-savers on the real list (CWP's first-aid filters, LifeFirst included) beat CPR's score,
        /// on the list and times the game's best suitability of a real one against the patient's afflictions.
        /// </summary>
        private static void LifeSaverScoreSmoke()
        {
            if (!Resuscitation.Settings.Runner || !Resuscitation.Settings.LifeFirst) { return; }
            var arrest = "cardiacarrest".ToIdentifier();
            if (!AfflictionPrefab.Prefabs.TryGet(arrest, out var arrestPrefab))
            {
                if (!liveRun) { Log("略過 CPR 跑腿的救命品分數：沒有心跳停止（沒裝 Neurotrauma）", Color.Orange); }
                return;
            }
            var low = new List<string>();
            int items = 0;
            foreach (var id in Resuscitation.SaversFor(arrest))
            {
                if (!ItemPrefab.Prefabs.TryGet(id, out var prefab) || ItemBans.Banned(id)) { continue; }
                var real = Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab == prefab);
                if (real == null) { continue; }
                items++;
                float raised = Resuscitation.BeatsCpr(1f, -50f, Resuscitation.SuitabilityFor(id, prefab, arrest));
                float game = arrestPrefab.GetTreatmentSuitability(real);
                if (!(raised * game > 5000f)) { low.Add($"{ItemLabel(prefab)}：送到後清單上 {raised:0}，遊戲算的適用度 {game:0.##}，原版比較 {raised * game:0}，沒有高過 CPR 的 5000"); }
            }
            if (items > 0 || !liveRun) { Sweep("CPR 跑腿：每個治心跳停止的救命品，原版氧氣 -50 時送到手上就會先用（高過 CPR 的 5000）", low, items, "個救命品"); }

            var live = new List<string>();
            int patients = 0;
            foreach (var p in Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.IsHuman && c.Oxygen < 0f && Resuscitation.InArrest(c)))
            {
                var medic = Character.CharacterList.FirstOrDefault(c => c != p && Config.IsManagedBot(c) && !c.IsDead && WorldState.IsCaregiver(c)) ??
                    Character.CharacterList.FirstOrDefault(c => c != p && Config.IsManagedBot(c) && !c.IsDead);
                if (medic == null) { continue; }
                patients++;
                try
                {
                    var list = new Dictionary<Identifier, float>();
                    // Read-only: the life-savers' log line isn't said for this look-up.
                    Resuscitation.Probing++;
                    try { MedicalKnowledge.Lookup(p.CharacterHealth, list, medic, null, 10f); }
                    finally { Resuscitation.Probing--; }
                    float cpr = -p.Oxygen * 100f;
                    foreach (var (id, value) in list.Where(e => e.Value > 0f && Resuscitation.IsLifeSaver(e.Key, p)))
                    {
                        if (value <= cpr) { live.Add($"{p.Name}（氧氣 {p.Oxygen:0}）：{id} 在 {medic.Name} 的清單上 {value:0}，不到 CPR 的 {cpr:0}"); continue; }
                        var real = medic.Inventory?.FindItem(i => i.Prefab.Identifier == id, recursive: true) ?? Item.ItemList.FirstOrDefault(i => !i.Removed && i.Prefab.Identifier == id);
                        if (real == null) { continue; }
                        float game = p.CharacterHealth.GetAllAfflictions().Select(a => a.Prefab.GetTreatmentSuitability(real)).DefaultIfEmpty(0f).Max();
                        if (!(value * game > cpr)) { live.Add($"{p.Name}（氧氣 {p.Oxygen:0}）：{id} 清單上 {value:0} × 遊戲算的適用度 {game:0.##} = {value * game:0}，不到 CPR 的 {cpr:0}，送到手上也不會用"); }
                    }
                }
                catch (Exception e) { live.Add($"{p.Name}：{e.GetType().Name} {e.Message}"); }
            }
            if (patients > 0) { Sweep("CPR 跑腿：現在心肺停止、氧氣低於 0 的人，清單上的救命品都高過 CPR", live, patients, "個病人"); }
        }

        /// <summary>
        /// With the board's Treat on: one caregiver per patient (no key held twice, no bot with two live Treat leases, no
        /// player), a holder treats only its patient, itself or a life in the nets, and every life the crew knows of has a
        /// holder, a player at them or a stated reason (blocked) a few seconds after it was published.
        /// </summary>
        private static void TreatLeaseSmoke()
        {
            if (!WorkBoard.IsOn(WorkKind.Treat))
            {
                if (!liveRun) { Log("略過救治租約的檢查：工作板的救治（treat）沒開", Color.Orange); }
                return;
            }
            var leases = Leases.All().Where(l => l.Kind == WorkKind.Treat).ToList();
            var twice = new List<string>();
            foreach (var g in leases.GroupBy(l => l.Key).Where(g => g.Count() > 1)) { twice.Add($"{Patients.PatientOf(g.First())?.Name ?? g.Key.ToString()}：{string.Join("、", g.Select(l => l.Bot?.Name))} 同時拿著"); }
            foreach (var g in leases.Where(l => l.State != LeaseState.Parked).GroupBy(l => l.Bot).Where(g => g.Count() > 1)) { twice.Add($"{g.Key?.Name}：同時救治 {string.Join("、", g.Select(l => Patients.PatientOf(l)?.Name))}"); }
            foreach (var l in leases.Where(l => l.Bot == null || PlayerWatch.IsHuman(l.Bot))) { twice.Add($"{Patients.PatientOf(l)?.Name}：救治租約在玩家 {l.Bot?.Name} 身上"); }
            Sweep("救治：一個病人只有一個人拿著，一個人只救一個，玩家從不拿租約", twice, leases.Count, "個救治租約");

            var astray = new List<string>();
            foreach (var l in leases.Where(l => l.State != LeaseState.Parked))
            {
                var p = Patients.PatientOf(l);
                if (p == null || l.Bot?.AIController is not HumanAIController ai || MedicDuty.RescueTarget(ai) is not Character q || q == p || q == l.Bot) { continue; }
                var other = Leases.Holder(Patients.TreatKey(q));
                bool net = Patients.LifeAtStake(q) && (other == null || other.Bot == l.Bot || other.State == LeaseState.Parked || (l.Bot.CurrentHull != null && l.Bot.CurrentHull == q.CurrentHull));
                bool free = other == null && !Patients.LifeAtStake(q);
                if (!net && !free) { astray.Add($"{l.Bot.Name} 拿著 {p.Name} 的救治，卻在處理 {q.Name}（{other?.Bot?.Name ?? "沒人"} 拿著）"); }
            }
            Sweep("救治：拿著租約的人只處理自己的病人、自己，或救命的安全網／同房間", astray, leases.Count, "個救治租約");

            var open = new List<string>();
            int lives = 0;
            double now = Timing.TotalTime;
            foreach (var p in Character.CharacterList)
            {
                if (!Patients.CareOffer(p, out var offer) || offer.Class != WorkClass.Life) { continue; }
                lives++;
                if (!WorkFeed.TryGet(offer.Key, out var entry)) { open.Add($"{p.Name}：救治沒在工作板上"); continue; }
                if (now - entry.FirstSeen < 3.0) { continue; }
                bool blocked = entry.State == FeedState.Blocked && !string.IsNullOrEmpty(entry.Why);
                // 2.22.6 (K1 merge, NOTES-K1 §4): with rescueboard on the board grants Treat and the reason sits on the plan (or the
                // board's dead letter), not on the feed entry.
                if (Fixes.CareRescueBoard.On && (CarePlan.Why(p) != null || WorkBoard.DeadLetters.ContainsKey(offer.Key))) { blocked = true; }
                if (Leases.Holder(offer.Key) == null && PlayerWatch.Treating(p) == null && !blocked) { open.Add($"{p.Name}（{Patients.UrgencyOf(p) ?? "危急"}）：{now - entry.FirstSeen:0} 秒沒人拿、也沒寫原因"); }
            }
            Sweep("救治：每個危急的病人都有人拿著、有玩家在處理，或寫明為什麼沒人能去", open, lives, "個危急的病人");
        }

        /// <summary>
        /// caregivers="profile" with minds at strength 0: the caregiver order's pick on the live rows is among the bots
        /// treating each patient (board off: the 2.20.7 rules decided; on: the leases), any difference lasting over 10 s fails.
        /// </summary>
        private static void CareOrderSmoke()
        {
            if (!Patients.OrderWatched)
            {
                if (!liveRun) { Log("略過照顧者順序的比對：caregivers=\"skill\" 或心智強度不是 0", Color.Orange); }
                return;
            }
            var differs = Patients.OrderDiffers(Timing.TotalTime, 10.0);
            int treated = Character.CharacterList.Count(p => Character.CharacterList.Any(c => c != p && c.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p));
            Sweep("救治：照顧者順序（2.20.7 的優先順序）選的人就是在處理的人（不一致超過 10 秒才算）", differs, treated, "個正在處理的病人");
        }

        /// <summary>
        /// A standby never keeps a caregiver from a patient: nobody asked this second for a patient's Treat task was turned
        /// away "留著待命" (the damage reserve of battle stations, a medic's care standby: LeaseRules.BreaksReserve yields to
        /// care of any class; an idle medic holding the reserve still treats a gunner's wound).
        /// </summary>
        private static void ReserveCareSmoke()
        {
            var held = new List<string>();
            int patients = 0;
            foreach (var p in Character.CharacterList)
            {
                if (p == null || p.Removed || !Patients.CareOffer(p, out _)) { continue; }
                patients++;
                var passed = Patients.PassedOver(p);
                if (passed == null) { continue; }
                foreach (var pair in passed)
                {
                    if (pair.Value != null && pair.Value.Contains("留著待命")) { held.Add($"{Journal.NameOf(pair.Key)} 沒接 {p.Name}：{pair.Value}"); }
                }
            }
            Sweep("救治：留著待命（損管預備、醫療待命）的人不會因此被擋掉照顧病人", held, patients, "個病人");
        }

        /// <summary>
        /// g2 in the round: no rescuer of a patient who needed CPR when it set off is fetching something that isn't a
        /// life-saver, and every such fetch has its logged reason (its own fetch was the plan); every life-saver run hands
        /// the item to someone at that patient.
        /// </summary>
        private static void CprRunnerSmoke()
        {
            if (!Resuscitation.Settings.Runner || !Resuscitation.Settings.Cpr) { return; }
            var wrong = new List<string>();
            int fetching = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.IsDead || c.AIController is not HumanAIController ai || Patients.RescueAllOf(ai) is not AIObjectiveRescueAll all) { continue; }
                foreach (var r in all.Objectives.Values.OfType<AIObjectiveRescue>())
                {
                    var get = r.getItemObjective;
                    var p = r.Target;
                    if (get == null || get.IsCompleted || get.Abandon || p == null || p == c || !Resuscitation.FetchStartedInArrest(get)) { continue; }
                    fetching++;
                    var savers = new HashSet<Identifier>();
                    foreach (var aff in Resuscitation.LifeAfflictions(p)) { savers.UnionWith(Resuscitation.SaversFor(aff)); }
                    var ids = get.IdentifiersOrTags?.ToList() ?? new List<Identifier>();
                    var other = ids.Where(id => !savers.Contains(id)).ToList();
                    if (other.Count > 0) { wrong.Add($"{c.Name} 替 {p.Name}（{Resuscitation.ArrestOf(p) ?? "要 CPR"}）去拿 {string.Join("、", other.Take(4))}：不是救命品，心肺停止時不該為它停 CPR"); }
                    if (!Resuscitation.SelfFetchLogged(c, p, 120.0)) { wrong.Add($"{c.Name} 替 {p.Name} 去拿 {string.Join("、", ids.Take(4))}，卻沒有「自己去拿」的紀錄（應該有人送或先 CPR）"); }
                }
            }
            Sweep("CPR 跑腿：心肺停止時救的人只為救命品離開，而且每次都記下為什麼自己去", wrong, fetching, "個去拿東西的救護者");

            var runs = Teamwork.LifeSaverRuns().ToList();
            var astray = new List<string>();
            foreach (var run in runs)
            {
                var to = run.Recipient;
                bool atPatient = to != null && (to.SelectedCharacter == run.Patient || (to.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == run.Patient));
                if (!atPatient) { astray.Add($"{run.Runner?.Name} 把 {run.Item?.Name} 送給 {to?.Name}，但 {to?.Name} 不在處理 {run.Patient.Name}"); }
            }
            Sweep("CPR 跑腿：送救命品的人都是送到正在救那個病人的人手上", astray, runs.Count, "趟跑腿");
        }
    }
}
