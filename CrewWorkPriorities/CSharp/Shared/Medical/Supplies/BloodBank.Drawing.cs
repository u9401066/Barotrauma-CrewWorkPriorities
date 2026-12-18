using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When the bank draws, and from whom (FINAL §2.5.3). At most one draw starts every 90 s and 3 in 10 minutes, not in
    /// the first minute of a round, and with no more donors recovering than max(1, ⌊N/3⌋). Someone of the crew the crew
    /// knows to be hurt (<see cref="Awareness"/>) needing blood now (<see cref="MedicalKnowledge.NeedsBlood"/>) with no
    /// compatible clean pack aboard comes first, whatever else is going on short of a boarding: their type tested first
    /// if nobody knows it, then a crewmate who can give and whose blood fits, then (players="ask") a player is asked, then
    /// (passengers="emergency") a healthy escort passenger, announced on the radio first ("緊急徵用…"), tested first if
    /// nobody knows their type. Meanwhile the medic's own first aid waits if it has nothing to give that patient and nobody
    /// else is worse off (<see cref="HoldsFirstAid"/>). Otherwise, only in peace with none of the crew needing care, the
    /// stock is topped up from the best crew donor (BloodBank.Donors.cs). Each draw is checked half a second later: the
    /// donor's blood loss rose by most of what a draw takes and a pack of their type turned up; if not, Neurotrauma does
    /// it differently and the bank stops for the round. What it decided not to do, and why, is logged when the reason
    /// changes. Nothing is drawn with &lt;Medical enabled="false"&gt;: a donor's protection lives in the medical knowledge.
    /// </summary>
    internal static partial class BloodBank
    {
        private const double UpdateInterval = 10.0;
        private const double RoundDelay = 60.0;
        private const double StartInterval = 90.0;
        private const double Window = 600.0;
        private const int MaxPerWindow = 3;
        private const double Timeout = 150.0;
        private const double VerifyAfter = 0.5, VerifyWithin = 3.0;
        private const double RetestAfter = 300.0;
        private const float StockPriority = 22f;
        /// <summary>
        /// Drawing (or testing) for someone who needs blood now: the top of automatic work (player orders still win); the
        /// medic's own first aid for that patient waits meanwhile while it has nothing else to give (<see cref="Fetching"/>).
        /// </summary>
        internal static float EmergencyPriority => Config.TopPriority;
        /// <summary>A draw counts as done when the donor's blood loss rose by this share of what was expected.</summary>
        private const float VerifiedShare = 0.8f;

        private sealed class Job
        {
            public Character Medic, Donor, Patient;
            public AIObjectiveDrawBlood Draw;
            public AIObjectiveBloodTest Test;
            public double Started, NextCheck;
            public bool Passenger;
            public string What;
            /// <summary>2.22.6: the board lease the job carries out (null: the old pick's claim).</summary>
            public BoardLease Lease;
        }

        private static Job job;
        /// <summary>When each of CWP's draws this round succeeded.</summary>
        private static readonly List<double> draws = new List<double>();
        private static readonly HashSet<Character> passengerDrawn = new HashSet<Character>();
        private static readonly Dictionary<Character, double> asked = new Dictionary<Character, double>(), untestable = new Dictionary<Character, double>();
        /// <summary>Whom a medic couldn't get to lately (vanilla's go-to gave up on an unsafe room on the way): not picked until then.</summary>
        private static readonly Dictionary<Character, double> unreachable = new Dictionary<Character, double>();
        /// <summary>Someone the medic couldn't get to isn't picked again for this long (another donor is tried meanwhile).</summary>
        private const double UnreachableFor = 30.0;
        private static double nextUpdate, nextStart;
        private static string disabled, lastWhy;
        private static int drawnCount, emergencyCount, passengerCount, failedCount, playerDraws;

        private static void ResetDrawing()
        {
            job = null;
            draws.Clear();
            passengerDrawn.Clear();
            asked.Clear();
            untestable.Clear();
            unreachable.Clear();
            nextUpdate = nextStart = 0;
            disabled = lastWhy = null;
            drawnCount = emergencyCount = passengerCount = failedCount = playerDraws = 0;
            canTreat.Clear();
            ResetBoard();
        }

        /// <summary>
        /// This medic is getting blood for this patient right now (testing a type or drawing, not done yet): its first aid
        /// for them waits meanwhile if there's nothing else to give (FirstAidRules), else it outranked the draw.
        /// </summary>
        internal static bool Fetching(Character medic, Character patient) =>
            job != null && job.Medic == medic && job.Patient == patient && patient != null &&
            (job.Draw != null ? job.Draw.DrawnAt < 0.0 && !job.Draw.IsCompleted : job.Test != null && !job.Test.IsCompleted);

        /// <summary>
        /// This medic is getting blood for a patient right now (an emergency test or draw, not the stock): damage control's
        /// jobs (59.15) and the fire team (59.4) leave it alone. They outrank the draw (59) and took the medic away mid-way:
        /// the bank's only job then stood still up to 150 s while another medic stayed idle (2.18.0 review).
        /// </summary>
        internal static bool FetchingFor(Character medic) => job?.Patient is Character p && Fetching(medic, p);

        private const double TreatCacheTime = 1.0;
        private static readonly Dictionary<(Character, Character), (double At, bool Can)> canTreat = new Dictionary<(Character, Character), (double, bool)>();

        /// <summary>
        /// The medic could give this patient something now (<see cref="MedicalKnowledge.CanTreat"/>), asked at most once a
        /// second per pair: vanilla's rescuer and the priorities ask every frame.
        /// </summary>
        private static bool CanTreatNow(Character medic, Character patient)
        {
            double now = Timing.TotalTime;
            var key = (medic, patient);
            if (canTreat.TryGetValue(key, out var known) && now >= known.At && now - known.At < TreatCacheTime) { return known.Can; }
            if (canTreat.Count > 64) { canTreat.Clear(); }
            bool can = MedicalKnowledge.CanTreat(patient, medic);
            canTreat[key] = (now, can);
            return can;
        }

        /// <summary>
        /// This medic is getting blood for this patient (<see cref="Fetching"/>) and has nothing to do for them meanwhile:
        /// nothing it could give now and no CPR (oxygen below 0: that keeps them alive until the blood comes).
        /// </summary>
        internal static bool WaitsForBlood(Character medic, Character patient) =>
            Fetching(medic, patient) && patient.Oxygen >= 0f && !CanTreatNow(medic, patient);

        /// <summary>
        /// This medic's first aid as a whole (vanilla's RescueAll, which PriorityRules puts at the medic's first task, 59, and
        /// above it with someone down) waits for the blood it is getting now: there is nothing to do for that patient
        /// meanwhile (<see cref="WaitsForBlood"/>), and nobody else among <paramref name="patients"/> is in danger, would
        /// die sooner (<see cref="Triage.Rank"/>) and can be helped by this medic now (an item, CPR); someone it could only
        /// stand by doesn't count, or that would hold the draw back just the same. Else the draw at
        /// <see cref="EmergencyPriority"/> never came first, and a downed patient waited 150 s with the medic standing by,
        /// again and again.
        /// </summary>
        internal static bool HoldsFirstAid(Character medic, IReadOnlyCollection<Character> patients)
        {
            var p = job?.Patient;
            if (p == null || job.Medic != medic || !Fetching(medic, p)) { return false; }
            if (patients.Contains(p) && !WaitsForBlood(medic, p)) { return false; }
            double rank = Triage.Rank(p);
            return !patients.Any(t => t != p && !Triage.Held(t) && Triage.Urgent(t) && Triage.Rank(t) < rank && (t.Oxygen < 0f || CanTreatNow(medic, t)));
        }

        /// <summary>The bank draws at all (Neurotrauma aside): &lt;BloodBank enabled&gt;, and the medical knowledge on (it protects a donor).</summary>
        internal static bool Draws => Settings.Enabled && MedicalKnowledge.Settings.Use;

        private static bool Active => Draws && Config.Enabled && Config.IsAuthority && MedicalKnowledge.HasBloodTypes && Submarine.MainSub != null;

        /// <summary>From the per-bot tick: follows a job every time (cheap), decides every 10 s.</summary>
        private static void Update()
        {
            if (!Active) { return; }
            double now = Timing.TotalTime;
            if (job != null) { Follow(now); }
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            if (job != null || disabled != null) { return; }
            want = null;
            try { Decide(now); }
            catch (Exception e) { ModLog.Error("BloodBank.Decide", e); }
        }

        /// <summary>
        /// Not drawing, and why: logged once while the reason stays the same, numbers aside (a donor's seconds since giving
        /// or blood loss change every time); cwp_status shows the latest.
        /// </summary>
        private static void Wait(string why)
        {
            bool same = Words(why) == Words(lastWhy);
            lastWhy = why;
            if (!same && why != null) { Log.Detail(LogArea.Medical, $"[CWP 血庫] 先不抽：{why}", Color.LightGray); }
        }

        /// <summary>The reason without its numbers.</summary>
        private static string Words(string why) => why == null ? null : new string(why.Where(ch => !char.IsDigit(ch) && ch != '.').ToArray());

        private static void Decide(double now)
        {
            if (now - WorldState.RoundStart < RoundDelay) { return; }
            var crew = Crew();
            var stock = Count();
            // Someone the crew knows to be hurt (not one down alone where nobody saw) needs blood now and nothing aboard fits them.
            var patient = crew.Where(c => HomeScope.IsAtHome(c) && !Triage.Held(c) && !Exempt(c) && MedicalKnowledge.NeedsBlood(c) &&
                Awareness.Known(Awareness.Kind.Patient, c) && stock.For(BloodTypes.Known(c)) == 0).OrderBy(Triage.Rank).FirstOrDefault();
            if (WorldState.Boarded) { Wait(patient != null ? $"{patient.Name} 需要輸血，但正被登艦" : null); return; }
            if (patient != null && HardMode()) { Wait($"{patient.Name} 需要輸血，但船在{HardWords()}（捐血的人會變成第二個傷患）"); return; }
            if (now < nextStart) { return; }
            if (draws.Count(t => now - t < Window) >= MaxPerWindow) { Wait($"10 分鐘內已經抽了 {MaxPerWindow} 袋"); return; }
            if (patient != null) { Emergency(patient, crew, now); return; }
            if (!CrewMayGive(crew.Count, now)) { Wait("捐過血、還在恢復的船員已經夠多"); return; }
            Restock(crew, stock, now);
        }

        /// <summary>
        /// Topping up the stock: in peace, none of the crew needing care, a gap the best crew donor's blood closes. A
        /// passenger in a bad way doesn't hold it back (a mission patient may stay so the whole mission, the very time more
        /// blood is wanted): a medic treating them is busy and isn't picked (<see cref="PickDrawer"/>).
        /// </summary>
        private static void Restock(List<Character> crew, Stock stock, double now)
        {
            // 2.22.6 (§3.5, D-6.12, <CareFixes rescueboard>): on the board only in the ship mode's Calm while it is live; else the old flags.
            if (!(OnBoard && ShipMode.Live ? ShipMode.Calm : WorldState.Holds(Cond.Peace) && !DamageControl.Active)) { Wait(null); return; }
            var hurt = crew.FirstOrDefault(c => c.IsIncapacitated || Casualty.IsWounded(c) || Triage.Urgent(c) || MedicalKnowledge.NeedsCare(c));
            if (hurt != null) { Wait($"{hurt.Name} 需要治療"); return; }
            var plan = Targets();
            if (stock.Total >= plan.M) { Wait(null); return; }
            var candidates = Candidates(crew.Where(c => WhyNotCrew(c) == null), plan, stock);
            if (candidates.Count == 0)
            {
                bool gap = stock.Total < plan.T || stock.Of("o_negative") < plan.R || Short(plan, stock).Count > 0;
                if (gap && Settings.AskPlayers)
                {
                    var players = Candidates(crew.Where(Askable), plan, stock);
                    if (players.Count > 0) { Ask(players[0].Donor, players[0].Type, "血庫", now); }
                }
                Wait(gap ? $"血庫 {stock.Total}/{plan.T}，沒有能捐、血型又補得上的 bot（{Unable(crew)}）" : null);
                return;
            }
            // The best donor someone can draw from (the only medic able to draw can't draw from itself).
            string busy = null;
            foreach (var (donor, type, score) in candidates)
            {
                var medic = PickDrawer(donor, StockPriority, out string why);
                if (medic == null || !Approachable(medic, donor))
                {
                    busy ??= $"想抽 {donor.Name}（{BloodTypes.Display(type)}），但{(medic == null ? why : Unsafe(donor))}";
                    continue;
                }
                Start(medic, donor, type, null, passenger: false, StockPriority, now,
                    $"補庫存（{stock.Total}/{plan.T}，{BloodTypes.Display(type)} 補得上 {score} 個缺口）",
                    $"{donor.DisplayName}，血庫的{BloodTypes.Display(type)}不夠，借你一袋血；之後幾分鐘會有點虛，正常的。");
                return;
            }
            Wait(busy);
        }

        /// <summary>Why nobody of the crew can give, the first few reasons (for the log).</summary>
        private static string Unable(List<Character> crew) =>
            string.Join("、", crew.Where(c => c.IsBot).Select(c => (c, why: WhyNotCrew(c))).Where(p => p.why != null).Take(3).Select(p => $"{p.c.Name}：{p.why}"));

        /// <summary>
        /// Someone needs blood now and nothing aboard fits: their type first if unknown (an analyser aboard), then a crewmate,
        /// a player asked, a passenger.
        /// </summary>
        private static void Emergency(Character patient, List<Character> crew, double now)
        {
            float priority = EmergencyPriority;
            string ptype = BloodTypes.Known(patient);
            string held = null, waits = null;
            if (ptype == null && Test(patient, patient, now, $"{patient.Name} 需要輸血，血型還沒驗、船上也沒有 O-", out held)) { return; }
            bool Fits(string type) => type != null && BloodTypes.FitFor(BloodTypes.PackFor(type), ptype) > 0f;
            // The crew only while not too many of them are still recovering from giving (a passenger doesn't weaken the crew).
            bool crewMay = CrewMayGive(crew.Count, now);
            var donors = crew.Where(c => crewMay && c != patient && WhyNotCrew(c) == null && Fits(BloodTypes.Known(c)))
                .OrderByDescending(c => BloodTypes.FitFor(BloodTypes.PackFor(BloodTypes.Known(c)), ptype))
                .ThenBy(c => BloodTypes.Universality(BloodTypes.Known(c)))
                .ThenBy(c => Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition)).ToList();
            string need = $"{patient.Name}（{BloodTypes.Display(ptype)}）需要輸血、船上沒有能用的血{(held != null ? $"（等安全再驗：{held}）" : "")}";
            string busy = null;
            foreach (var donor in donors)
            {
                string type = BloodTypes.Known(donor);
                var medic = PickDrawer(donor, priority, out string why, emergency: true);
                if (medic == null || !Approachable(medic, donor))
                {
                    busy ??= $"想抽 {donor.Name}，但{(medic == null ? why : Unsafe(donor))}";
                    continue;
                }
                Start(medic, donor, type, patient, passenger: false, priority, now, $"緊急：{need}",
                    $"{donor.DisplayName}，{patient.DisplayName}急需輸血、船上沒有能用的血，先借你一袋。");
                return;
            }
            if (Settings.AskPlayers && crew.FirstOrDefault(c => c != patient && Askable(c) && Fits(BloodTypes.Known(c))) is Character player)
            {
                Ask(player, BloodTypes.Known(player), $"{patient.DisplayName}急需輸血，", now);
            }
            string crewWhy = busy ?? (crewMay ? Unable(crew) : "捐過血、還在恢復的船員已經夠多");
            if (!Settings.FromPassengers) { Wait($"{need}，沒有能捐的船員（{crewWhy}）；乘客不抽（passengers=\"never\"）"); return; }
            // Fit to give, or fit but for the type nobody has tested yet (tested first).
            var passengers = Passengers.Aboard().Select(p => (p, why: WhyNotPassenger(p))).Where(x => x.why == null || x.why == Untyped).Select(x => x.p).ToList();
            var fit = passengers.Where(p => Fits(BloodTypes.Known(p))).OrderBy(p => Vector2.DistanceSquared(p.WorldPosition, patient.WorldPosition)).FirstOrDefault();
            if (fit != null)
            {
                var medic = PickDrawer(fit, priority, out string why, emergency: true);
                if (medic == null || !Approachable(medic, fit)) { Wait($"{need}，想向乘客 {fit.Name} 借血，但{(medic == null ? why : Unsafe(fit))}"); return; }
                string type = BloodTypes.Known(fit);
                Log.Problem(LogArea.Medical, $"[CWP 血庫] 緊急徵用：{need}，船員沒人能捐 → 向乘客 {fit.Name}（{BloodTypes.Display(type)}）借一袋", Color.Orange);
                Speech.Say(medic, Talk.Alert, Topic.Passenger, $"緊急徵用：{patient.DisplayName}急需輸血、船上沒有能用的血。乘客{fit.DisplayName}，跟你借一袋血，抽完會有點虛，不會有危險。",
                    $"cwpbloodemergency{fit.ID}", 600f);
                Start(medic, fit, type, patient, passenger: true, priority, now, $"緊急徵用乘客：{need}", null);
                return;
            }
            var untested = passengers.Where(p => BloodTypes.Known(p) == null).OrderBy(p => Vector2.DistanceSquared(p.WorldPosition, patient.WorldPosition)).FirstOrDefault();
            // Only when the blood could then be drawn (a medic who can get an empty pack): else the test is for nothing.
            bool packs = Character.CharacterList.Any(m => m.IsMedic && m.IsBot && WhyNotDrawer(m) == null && RescueGate.Reachable(EmptyPack, m));
            if (untested != null && packs && Test(untested, patient, now, $"{need}，船員沒人能捐 → 先驗乘客 {untested.Name} 的血型", out waits)) { return; }
            if (untested != null && !packs) { crewWhy += "；沒有醫官拿得到空血袋"; }
            if (waits != null) { crewWhy += $"；{waits}，等安全再驗"; }
            // Each passenger's reason (just tested: the analyser's bit of blood loss has to come back first, about 10 s).
            var reasons = Passengers.Aboard().Take(3).Select(p => $"{p.Name}：{WhyNotPassenger(p) ?? "血型不合"}").ToList();
            Wait($"{need}，船員沒人能捐（{crewWhy}），乘客也沒有合適的（{(reasons.Count == 0 ? "船上沒有乘客" : string.Join("、", reasons))}）");
        }

        /// <summary>
        /// Tests this person's blood type first, for the patient (a medic free to do it and an analyser aboard, not tried
        /// lately, no other test running): started or not. Not while they are where the medic can't go
        /// (<see cref="Approachable"/>, said in <paramref name="held"/>): tried again at the next decision, not 5 minutes later.
        /// </summary>
        private static bool Test(Character target, Character patient, double now, string why, out string held)
        {
            float priority = EmergencyPriority;
            held = null;
            if (BloodTypes.TestRunning || (untestable.TryGetValue(target, out double until) && now < until)) { return false; }
            if (!Item.ItemList.Any(i => !i.Removed && i.Prefab.Identifier == BloodTypes.Analyser && i.Condition >= BloodTypes.AnalyserCharge &&
                WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine))) { return false; }
            // Nobody to test them (the only medic is the one to test): go on without, O- only.
            if (PickDrawer(target, priority, out _, emergency: true, pack: false) is not Character medic || medic.AIController is not HumanAIController ai) { return false; }
            if (!Approachable(medic, target))
            {
                held = Unsafe(target);
                return false;
            }
            if (OnBoard) { Want(true, target, null, patient, false, priority, now, why, null); }
            else { BeginTest(medic, ai, target, patient, priority, now, why); }
            return true;
        }

        /// <summary>
        /// A player who may be asked to give: aboard our sub, fit to give (<see cref="WhyNotBody"/>), and someone can draw it
        /// safely (<see cref="SafeDrawer"/>).
        /// </summary>
        private static bool Askable(Character c) =>
            Patients.IsPlayerPatient(c) && HomeScope.IsAtHome(c) && WhyNotBody(c) == null && SafeDrawer(c) != null;

        /// <summary>
        /// Who could draw this player's blood with a sure Neurotrauma check (medical 30 or more, the user's skill: below it
        /// the draw may be 40, from 38 its model ends in cardiac arrest): the player themselves, else another player aboard;
        /// null: nobody (then they aren't asked).
        /// </summary>
        private static Character SafeDrawer(Character player)
        {
            if (player.GetSkillLevel(MedicalSkill) >= DrawerSkill) { return player; }
            return Character.CharacterList.FirstOrDefault(c => c != player && Patients.IsPlayerPatient(c) && Patients.IsCrew(c) && !c.IsIncapacitated &&
                HomeScope.IsAtHome(c) && c.GetSkillLevel(MedicalSkill) >= DrawerSkill);
        }

        /// <summary>
        /// Asks a player on the radio to give, drawn by themselves or (below medical 30) by another player who has it; at most
        /// every &lt;BloodBank cooldown&gt; seconds each. Nobody draws a player's blood on their own.
        /// </summary>
        private static void Ask(Character player, string type, string forWhat, double now)
        {
            if (asked.TryGetValue(player, out double last) && now - last < Settings.Cooldown) { return; }
            var medic = Character.CharacterList.FirstOrDefault(c => c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c));
            if (medic == null || SafeDrawer(player) is not Character drawer) { return; }
            // 2.22.2 §20.3 (nobedcall): no instruction to a player who is away, under attack or just hit.
            if (Fixes.NoBedCall.On && Surgery.Untimely(player, now)) { Speech.CountUntimely(); return; }
            asked[player] = now;
            Log.Line($"[CWP 血庫] 問玩家 {player.Name}（{BloodTypes.Display(type)}）願不願意捐血：{forWhat}" +
                $"{(drawer == player ? "（自己抽）" : $"（{player.Name} 醫療不到 {DrawerSkill:0}，請 {drawer.Name} 幫他抽）")}（不會自動抽玩家的血）", Color.LightBlue);
            string how = drawer == player ? "願意的話自己用一個空血袋抽一袋，抽完交給我。"
                : $"你的醫療不到 {DrawerSkill:0}，自己抽可能抽到 40，會有危險；願意的話請{drawer.DisplayName}用空血袋幫你抽一袋，抽完交給我。";
            Speech.Say(medic, Talk.Help, Topic.Medic, $"{player.DisplayName}，{forWhat}缺{BloodTypes.Display(type)}的血。{how}", $"cwpbloodask{player.ID}", Settings.Cooldown);
        }

        /// <summary>
        /// A draw decided: on the board (<see cref="OnBoard"/>) offered as the job the board grants to a medic it picks
        /// (<see cref="Want"/>); else started with the medic the old pick chose.
        /// </summary>
        private static void Start(Character medic, Character donor, string type, Character patient, bool passenger, float priority, double now, string why, string line)
        {
            if (medic.AIController is not HumanAIController ai) { return; }
            if (OnBoard)
            {
                Want(false, donor, type, patient, passenger, priority, now, why, line);
                return;
            }
            Begin(medic, ai, donor, type, patient, passenger, priority, now, why, line);
        }

        /// <summary>The draw starts: the objective, the job (and off the board its claim), the next start 90 s on, the log and the line.</summary>
        private static void Begin(Character medic, HumanAIController ai, Character donor, string type, Character patient, bool passenger, float priority, double now, string why, string line)
        {
            var objective = new AIObjectiveDrawBlood(medic, ai.ObjectiveManager, donor, type, priority);
            ai.ObjectiveManager.AddObjective(objective);
            job = new Job { Medic = medic, Donor = donor, Patient = patient, Draw = objective, Started = now, Passenger = passenger, What = $"抽 {donor.Name} 的血" };
            if (!OnBoard) { Claim(job); }
            nextStart = now + StartInterval;
            lastWhy = null;
            Log.Detail(LogArea.Medical, $"[CWP 血庫] {medic.Name}（醫療 {medic.GetSkillLevel(MedicalSkill):0}）去抽 {donor.Name}（{BloodTypes.Display(type)}）的血：{why}", Color.LightBlue);
            if (line != null) { Speech.Say(medic, Talk.Report, Topic.Medic, line, $"cwpblooddraw{donor.ID}", 120f); }
        }
    }
}
