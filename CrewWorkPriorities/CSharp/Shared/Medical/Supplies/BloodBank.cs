using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 海上血庫 (the blood bank at sea; only with Neurotrauma, where no blood pack can be made aboard: the only steady
    /// source is drawing it from the crew with an empty pack). In peace a medic with medical 30 or more right now (below
    /// that Neurotrauma draws 40, and from 38 its model ends in cardiac arrest) keeps enough compatible blood aboard by
    /// drawing it from healthy crewmates (<see cref="AIObjectiveDrawBlood"/>). When someone needs blood now and nothing
    /// aboard fits, it draws from a crewmate who can give, and as a last resort from a healthy escort passenger. A donor is
    /// protected afterwards: their blood loss isn't treated (<see cref="Exempt"/>), else the medic gave the blood straight
    /// back. Players are never drawn from; they can be asked. A draw by anyone (a player too) is noticed in
    /// <see cref="Item.ApplyTreatment"/>. The parts: the stock and its targets (BloodBank.Stock.cs), who may give and who
    /// draws (BloodBank.Donors.cs), when and from whom (BloodBank.Drawing.cs).
    /// </summary>
    internal static partial class BloodBank
    {
        internal static Module Register() => new Module("血庫")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("BloodBank", Settings.Load) },
            // 2.22.6 K2 (SPEC-2.22.6 §3.9): DrawPrefix/Postfix are called from the merged Item.ApplyTreatment patch at
            // VeryHigh (Medical/Patches/TreatPatches).
        };

        /// <summary>
        /// Ruled out as a donor while any of these is above 0 (Neurotrauma: a pack drawn with sepsis, acidosis or alkalosis
        /// is tagged and harms whoever gets it; the heart, bleeding, surgery, a stasis bag; NTCS Mission Expansion: a
        /// mission patient, a trial subject).
        /// </summary>
        private const string DefaultUnfit = "sepsis,acidosis,alkalosis,increasedheartrate,fibrillation,cardiacarrest,hypoxemia,internalbleeding,arterialcut," +
            "stasis,hemotransfusionshock,surgeryincision,retractedskin,clampedbleeding,drilledbones,ntme_patient,ntme_trial_cardiac,ntme_trial_neuro,ntme_trial_regen";
        /// <summary>Missions that need more blood aboard besides any escort mission (NTCS Mission Expansion's crew rescue).</summary>
        private const string DefaultMissions = "ntme_crewrescue";

        /// <summary>&lt;BloodBank&gt;: the blood bank at sea (Neurotrauma only).</summary>
        internal static class Settings
        {
            /// <summary>The medic draws blood (a donor's protection stays either way; with &lt;Medical enabled="false"&gt; neither).</summary>
            public static bool Enabled = true;
            /// <summary>Compatible packs wanted aboard for each crewmate whose type is known.</summary>
            public static int PerPerson = 2;
            /// <summary>O- kept back while someone is untested or passengers are aboard (else 1).</summary>
            public static int ONeg = 2;
            /// <summary>Seconds between two draws from one person, and how long a donor's blood loss isn't treated.</summary>
            public static float Cooldown = 600f;
            /// <summary>players="ask": the medic asks a player on the radio; nobody draws from a player.</summary>
            public static bool AskPlayers;
            /// <summary>passengers="emergency": a healthy escort passenger may give once a round when nothing else helps.</summary>
            public static bool FromPassengers = true;
            /// <summary>Any of these above 0 rules a donor out.</summary>
            public static Identifier[] Unfit = Config.SplitIds(DefaultUnfit).ToArray();
            /// <summary>Missions that need more blood aboard (besides any escort mission).</summary>
            public static Identifier[] Missions = Config.SplitIds(DefaultMissions).ToArray();

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                PerPerson = r.Int("perperson", 2, 0, 10);
                ONeg = r.Int("oneg", 2, 0, 10);
                Cooldown = r.Float("cooldown", 600f, 300f, 3600f);
                AskPlayers = r.Choice("players", "never", "never", "ask") == "ask";
                FromPassengers = r.Choice("passengers", "emergency", "emergency", "never") == "emergency";
                Unfit = r.Ids("unfit", DefaultUnfit);
                Missions = r.Ids("missions", DefaultMissions);
            }
        }

        /// <summary>Neurotrauma's empty pack: used on a living human it draws their blood (NTItemsData, "emptybloodpack").</summary>
        internal static readonly Identifier EmptyPack = "emptybloodpack".ToIdentifier();
        private static readonly Identifier BloodLossId = "bloodloss".ToIdentifier();
        private static readonly Identifier PressureId = "bloodpressure".ToIdentifier();
        private static readonly Identifier SepsisId = "sepsis".ToIdentifier(), AcidosisId = "acidosis".ToIdentifier(), AlkalosisId = "alkalosis".ToIdentifier();
        /// <summary>
        /// A donor's protection ends with any of these (Neurotrauma's ids: the heart stopping or fibrillating, bleeding
        /// inside, a cut artery) or with bleeding of vanilla's kind: then blood may well be needed again.
        /// </summary>
        private static readonly Identifier[] LapseArrest = { "fibrillation".ToIdentifier(), "cardiacarrest".ToIdentifier() };
        private static readonly Identifier[] LapseBleeding = { "internalbleeding".ToIdentifier(), "arterialcut".ToIdentifier() };
        /// <summary>The respiratory arrest is no lapse (the heart still beats): kept out of the "arrest" aliases.</summary>
        private static readonly Identifier[] LapseNotArrest = { "respiratoryarrest".ToIdentifier() };
        /// <summary>
        /// The lapse ids with the adapters' "arrest" and "bleeding" aliases (2.22.7, carried over from 2.22.6, through
        /// MedicalKnowledge.ConceptSet; built once per round). Neurotrauma adds nothing beyond the literals.
        /// </summary>
        private static Identifier[] LapseArrestIds => MedicalKnowledge.ConceptSet("bloodbank.lapse.arrest", "arrest", LapseArrest, LapseNotArrest);
        private static Identifier[] LapseBleedingIds => MedicalKnowledge.ConceptSet("bloodbank.lapse.bleeding", "bleeding", LapseBleeding, System.Array.Empty<Identifier>());

        /// <summary>A draw from a donor with up to this much blood loss is protected: more means it went wrong (a player below medical 30 draws 40).</summary>
        private const float ExemptUpTo = 35f;
        /// <summary>
        /// Neurotrauma's faster heartbeat after a draw (the blood pressure down to about 70: about 20 at its peak, gone within
        /// a few minutes) isn't treated while below this: more means something else is going on (it fibrillates at 100).
        /// </summary>
        private const float HeartRateUpTo = 40f;
        private static readonly Identifier HeartRateId = "increasedheartrate".ToIdentifier();
        /// <summary>
        /// Blood loss rising by this share of what a draw takes from them (<see cref="EstimatedDraw"/>: 30, or 40 by
        /// someone below medical 30) under an empty pack is a draw; at least <see cref="MinDrained"/>.
        /// </summary>
        private const float DrainedShare = 0.6f;
        private const float MinDrained = 5f;

        private sealed class Donation
        {
            public double At;
            public float Before, After;
            public Character By;
        }

        /// <summary>Who gave blood this round, and when (CWP's draws and anyone else's).</summary>
        private static readonly Dictionary<Character, Donation> drawn = new Dictionary<Character, Donation>();

        public static void Reset()
        {
            drawn.Clear();
            ResetDrawing();
        }

        /// <summary>
        /// A donor whose blood loss isn't treated now: drawn within &lt;BloodBank cooldown&gt; seconds, no more blood loss than a
        /// good draw leaves (35), not bleeding, the heart beating normally. No blood or saline goes back into them for the
        /// drawn blood (it comes back by itself in about 5 minutes; saline would also make the next pack from them tainted),
        /// and the drawn blood alone doesn't make them a patient. Kept while drawing is switched off, for a player's draws.
        /// </summary>
        internal static bool Exempt(Character c)
        {
            if (c?.CharacterHealth == null || drawn.Count == 0 || !drawn.TryGetValue(c, out var d) || c.IsDead) { return false; }
            if (Timing.TotalTime - d.At > Settings.Cooldown || Timing.TotalTime < d.At) { return false; }
            if (Level(c, BloodLossId) > ExemptUpTo || c.Bleeding > 0f) { return false; }
            foreach (var id in LapseArrestIds)
            {
                if (Level(c, id) > 0f) { return false; }
            }
            foreach (var id in LapseBleedingIds)
            {
                if (Level(c, id) > 0f) { return false; }
            }
            return true;
        }

        /// <summary>
        /// This affliction of a donor just drawn (<see cref="Exempt"/>) is the draw's own and goes away by itself: the drawn
        /// blood, and the faster heartbeat that follows (below <see cref="HeartRateUpTo"/>). Not a reason to treat them or
        /// to count them as a patient (an AED for it would stun the donor, and it held the stock back).
        /// </summary>
        internal static bool ExemptFrom(Character c, Affliction a) =>
            a != null && (a.Identifier == BloodLossId || (a.Identifier == HeartRateId && a.Strength < HeartRateUpTo)) && Exempt(c);

        /// <summary>Seconds since this person last gave blood (null: not this round).</summary>
        internal static double? SinceDrawn(Character c) => c != null && drawn.TryGetValue(c, out var d) ? Timing.TotalTime - d.At : (double?)null;

        /// <summary>The test harness: count this person as having just given blood (true), or as not having given (false).</summary>
        internal static void SetDrawn(Character c, bool now)
        {
            if (c == null) { return; }
            if (now) { drawn[c] = new Donation { At = Timing.TotalTime, Before = 0f, After = Level(c, BloodLossId) }; }
            else
            {
                drawn.Remove(c);
                passengerDrawn.Remove(c);
            }
            MedicalKnowledge.Forget(c);
            Triage.Forget(c);
        }

        /// <summary>The test harness: decide on the next tick, as if the last draw had started long ago (the other rules stay).</summary>
        internal static void DecideNow()
        {
            // 2.22.10 (§3.4): the update is a Cadence timer now, whose 0 means "first run, wait the offset": due now instead.
            nextUpdate = Timing.TotalTime;
            nextStart = 0;
            lastWhy = disabled = null;
        }

        /// <summary>The test harness: what the bank is doing ("" when nothing).</summary>
        internal static string Doing => job == null ? "" : $"{job.Medic.Name} {job.What}";

        /// <summary>The strongest of this affliction on them (any limb), 0 when there is none.</summary>
        private static float Level(Character c, Identifier id)
        {
            float best = 0f;
            if (c?.CharacterHealth == null) { return best; }
            foreach (var a in c.CharacterHealth.GetAllAfflictions())
            {
                if (a.Identifier == id && a.Strength > best) { best = a.Strength; }
            }
            return best;
        }

        /// <summary>
        /// Right before an empty pack goes on someone (before Neurotrauma's own prefix draws): their blood loss and what
        /// would taint the pack (Neurotrauma tags it for sepsis, acidosis or alkalosis above 0). X below 0: not a draw.
        /// </summary>
        public static void DrawPrefix(Item __instance, Character character, out Vector4 __state)
        {
            __state = new Vector4(-1f, 0f, 0f, 0f);
            try
            {
                if (__instance?.Prefab.Identifier != EmptyPack || character?.CharacterHealth == null || !Config.IsAuthority || !MedicalKnowledge.HasBloodTypes) { return; }
                __state = new Vector4(Level(character, BloodLossId), Level(character, SepsisId), Level(character, AcidosisId), Level(character, AlkalosisId));
            }
            catch (Exception e) { ModLog.Error("BloodBank.DrawPrefix", e); }
        }

        /// <summary>
        /// After an empty pack went on someone: if their blood loss rose, blood was drawn (by a bot or a player, the
        /// donor a crewmate or anyone): the donor is protected from now on, and a tainted pack is said.
        /// </summary>
        public static void DrawPostfix(Character user, Character character, Vector4 __state, bool __runOriginal)
        {
            // 2.22.2 (C0, §11.4): Expected, as BloodTypes' postfix on the same method (counted once there; here only read).
            _ = __runOriginal;
            try
            {
                if (__state.X < 0f || character?.CharacterHealth == null) { return; }
                float after = Level(character, BloodLossId);
                float expected = EstimatedDraw(character);
                if (after - __state.X < Math.Max(MinDrained, DrainedShare * (float.IsInfinity(expected) ? DrawAmount : expected))) { return; }
                drawn[character] = new Donation { At = Timing.TotalTime, Before = __state.X, After = after, By = user };
                // A passenger gives once a round, by whomever it was drawn.
                if (Passengers.IsPassenger(character)) { passengerDrawn.Add(character); }
                bool ours = job?.Draw != null && job.Draw.Donor == character && job.Medic == user;
                if (!ours)
                {
                    playerDraws++;
                    Log.Line($"[CWP 血庫] {user?.Name ?? "?"} 從 {character.Name} 抽了一袋血（失血 {__state.X:0} → {after:0}）→ 之後 {Settings.Cooldown:0} 秒內" +
                        $"不為抽掉的血輸血或補液（失血超過 {ExemptUpTo:0}、出血或心臟出狀況時照常治療）", Color.LightBlue);
                }
                if (__state.Y > 0f || __state.Z > 0f || __state.W > 0f) { Tainted(user, character, __state); }
            }
            catch (Exception e) { ModLog.Error("BloodBank.DrawPostfix", e); }
        }

        /// <summary>
        /// The pack just drawn carries Neurotrauma's tags (whoever gets it: sepsis, or acidosis/alkalosis): said in the log
        /// and by a medic. It still stacks with clean ones, so it is only left out of the bank's count. A known limitation:
        /// vanilla's first aid takes whichever pack of that kind it finds first, so a bot may still give it. Neurotrauma
        /// transfuses in its own ApplyTreatment prefix, which a CWP prefix can't reliably hold back, and holding back the
        /// only pack left could cost a dying patient more than the sepsis does; so the player is told to take it out.
        /// </summary>
        private static void Tainted(Character user, Character donor, Vector4 before)
        {
            var what = new List<string>();
            if (before.Y > 0f) { what.Add("敗血症"); }
            if (before.Z > 0f) { what.Add("酸中毒"); }
            if (before.W > 0f) { what.Add("鹼中毒"); }
            string text = string.Join("、", what);
            Log.Line($"[CWP 血庫] {user?.Name ?? "?"} 從 {donor.Name} 抽的血帶 {text} 標記（Neurotrauma：受血者會跟著敗血症或酸鹼失衡）→ 不算進血庫，別給人輸。" +
                "已知限制：它會和同型乾淨的血袋疊在一起，bot 急救時分不出來、可能拿去輸，請自己拿出來另外放或丟掉", Color.Orange);
            var speaker = user != null && Config.IsManagedBot(user) ? user
                : Character.CharacterList.FirstOrDefault(c => c.IsMedic && Config.IsManagedBot(c) && WorldState.IsAvailable(c));
            if (speaker != null) { Speech.Say(speaker, Talk.Report, Topic.Medic, $"剛從{donor.DisplayName}抽的那袋帶{text}標記，別給人輸，也別放進醫療櫃。", $"cwpbloodtainted{donor.ID}", 60f); }
        }

        /// <summary>A pack carrying Neurotrauma's tags from a tainted donor ("sepsis", "acid:N", "alkal:N").</summary>
        internal static bool IsTainted(Item item)
        {
            foreach (var tag in (item?.Tags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (tag.Equals("sepsis", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("acid", StringComparison.OrdinalIgnoreCase) ||
                    tag.StartsWith("alkal", StringComparison.OrdinalIgnoreCase)) { return true; }
            }
            return false;
        }

        /// <summary>For cwp_status and cwp_medical.</summary>
        public static string Summary()
        {
            if (!MedicalKnowledge.HasBloodTypes) { return "血庫：沒有 Neurotrauma，不動作"; }
            if (!MedicalKnowledge.Settings.Use) { return $"血庫：醫療知識關閉（<Medical enabled=\"false\">），不抽血、捐血後也沒有保護｜本回合捐血 {drawn.Count} 人"; }
            if (!Settings.Enabled) { return $"血庫：不抽血（捐血後的保護照常）｜本回合捐血 {drawn.Count} 人"; }
            var stock = Count();
            var plan = Targets();
            double now = Timing.TotalTime;
            var recovering = drawn.Where(p => !p.Key.Removed && now - p.Value.At < Settings.Cooldown)
                .Select(p => $"{p.Key.Name} {now - p.Value.At:0} 秒前（失血 {Level(p.Key, BloodLossId):0}{(Exempt(p.Key) ? "，不輸血" : "")}）").ToList();
            return $"血庫：庫存 {stock.Total}/{plan.T}（上限 {plan.M}；O- {stock.Of("o_negative")}/{plan.R}{(stock.Tainted > 0 ? $"；帶標記的 {stock.Tainted} 袋不算" : "")}）" +
                $"｜本回合抽 {drawnCount} 袋（緊急 {emergencyCount}、乘客 {passengerCount}、沒抽成 {failedCount}；別人抽 {playerDraws} 次）" +
                $"{(recovering.Count > 0 ? $"｜恢復中：{string.Join("、", recovering)}" : "")}" +
                $"{(job != null ? $"｜{job.Medic.Name} 正在{job.What}" : "")}{(disabled != null ? $"｜本回合停用：{disabled}" : lastWhy != null ? $"｜{lastWhy}" : "")}";
        }
    }
}
