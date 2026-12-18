// 2.21.0 integration (WP0): cwp_board legacy, every 2.21.0 switch back to its 2.20.7 value for the round (IMPL section 7's
// last column), and putting the settings back at the next round.
namespace CrewWorkPriorities
{
    /// <summary>
    /// cwp_board legacy: the board off, the minds neutral, the CPR runner, caregivers by skill, the reactor warden,
    /// safe scrap, the station tanks' back trips and origin tags, the players counted by the dispatch, and (review fix 1) the
    /// 2.21.1/2.21.2 hotfixes that have a switch, all as in 2.20.7 for this round (hotfixes without one stay). Switches with their own round flag (the board's mode, Minds.LegacyRound, ReactorFuel.Legacy) are
    /// cleared by their modules' round reset; the plain settings fields are kept here and put back at the next round, and
    /// set again after a settings reload during the round (the reload reads the file's values into them).
    /// </summary>
    internal static partial class BoardKinds
    {
        /// <summary>The settings values the legacy round replaced (the file's, restored at the next round).</summary>
        private struct Saved
        {
            /// <summary>&lt;Resuscitation runner&gt;.</summary>
            public bool Runner;
            /// <summary>&lt;Medical caregivers="skill"&gt;.</summary>
            public bool CaregiversBySkill;
            /// <summary>&lt;Empties scrap&gt;.</summary>
            public string Scrap;
            /// <summary>&lt;Empties origintags&gt;.</summary>
            public bool OriginTags;
            /// <summary>&lt;Empties backevery&gt;.</summary>
            public float BackEvery;
            /// <summary>&lt;Board players&gt; as PlayerWatch reads it.</summary>
            public bool Players;
            /// <summary>2.21.1/2.21.2 hotfixes (review fix 1): &lt;Surgery players prep&gt;, &lt;Scanner spares players&gt;,
            /// &lt;Outfit overprofile yield&gt;, &lt;Hazards emitters&gt;, &lt;Medical verify&gt;, &lt;CloseCombat tooclose&gt;.</summary>
            public bool SurgeryPlayers, TablePrep, ScannerSpares, ScannerPlayers, OverProfile, Yield, Emitters, Verify, TooClose;
        }

        /// <summary>cwp_board legacy is in force this round.</summary>
        private static bool legacyRound;
        /// <summary>What the settings said before the legacy round (valid while <see cref="legacyRound"/>).</summary>
        private static Saved saved;

        /// <summary>The module: at the round start the legacy round ends and the settings it replaced come back.</summary>
        internal static Module Register() => new Module("2.20.7 回合")
        {
            Reset = EndLegacy
        };

        /// <summary>cwp_board legacy: every 2.21.0 switch to its 2.20.7 value for the round; returns the line to print.</summary>
        private static string Legacy()
        {
            WorkBoard.SetMode(BoardMode.Off);
            Minds.LegacyRound = true;
            ReactorFuel.Legacy = true;
            // 2.21.1: every behaviour fix's switch reads off for the round (Fixes.Switch.On).
            Fixes.LegacyRound = true;
            // 2.22.2 review (consistency-4): the adapters' facts are declared again, now off (their switches read off).
            Integrations.Redeclare();
            if (!legacyRound) { saved = Capture(); }
            legacyRound = true;
            ApplyLegacy();
            return "[CWP 工作板] 本回合全部回到 2.20.7：工作板關閉（含 2.20 指派登記和名冊）、心智中性（不拒絕、原版回答命令）、" +
                "CPR 跑腿關、照顧者照 2.20.7 順序、燃料留守關、安全拆解關（scrap=off）、哨站氣瓶不定時帶回、" +
                "不寫來源標籤、損管不算玩家、2.21.1/2.21.2 有開關的 hotfix 關（玩家開刀、手術台準備、掃描器備用電池、讓裝備、" +
                "防具清單只是下限、輻射源危險、醫療驗證、槍口前 3 公尺停火）、2.21.3 修正全關；沒有開關的 hotfix 照舊（例如換裝評分的口袋格分數）；" +
                // 2.22.2 (C0, ADDENDUM §14): the new sections are Fixes switches, off with Fixes.LegacyRound (except <SafetyFixes>
                // and usersettings, which protect the save and change nothing the crew does).
                "2.22.2：工作板經濟（條命、分層、風險、路徑、事件、死信）關、損管回 Dispatch.Rank、搬運試點關、紀錄分級和台詞上限關、" +
                "敵船事故和戰後清單關、模組轉接的新事實關（模組安全和使用者設定照開）；" +
                // 2.22.3 review (experience-9): evacuate, pressuredoors and starvedwhy are plain switches (off); settingsmenu stays.
                "2.22.3：提前撤離、關門保乾、缺電原因關（設定選單照開）；" +
                // 2.22.4 review (paths-6, experience-9): every 2.22.4 switch is a plain switch (off with Fixes.LegacyRound).
                "2.22.4：分格執行（回到每秒一次的整串）、補丁完整計時、全船狀態、船員狀態機、租約狀態檢查、照命令時問玩家、" +
                "破洞與火災事故、戰鬥崗位份量、破洞放棄記在失敗記憶關；" +
                // 2.22.5 (C0, SPEC-2.22.5 §8): every 2.22.5 switch is a plain switch (off with Fixes.LegacyRound); the escort
                // and warden mirrors are <MachineFixes mirrors>, already named off with the 2.22.4 switches' round.
                "2.22.5：船外增援經工作板、事故收尾清單、收尾重開門、線索查看經工作板（含沒人能去的查看不算危機）、潛水衣收好期限、出港列出低狀況裝置、陪同與看守的狀態鏡像關；" +
                // 2.22.6 (C0, SPEC-2.22.6 §4.4, §8): every 2.22.6 switch is a plain switch (off with Fixes.LegacyRound); the
                // patch merges, caches, brief steps and readers have no switch (behaviour-equal).
                "2.22.6：careplan（一個病人一張計畫）、explicitstakes（醫療明訂人命）、rescueboard（救治交給工作板）、" +
                "outsideretry（出艙救援換路）、evaccarry（撤離帶著傷患）、craftincrisis（急救中做缺的藥）關；" +
                // Hotfix 2.22.6.1 (FIXPLAN-1218 §1, packages A-C): plain Fixes switches (off with Fixes.LegacyRound), named here.
                "2.22.6.1：playergates（玩家開刀過關）、surgerycall（開刀提醒看時機）、prepsafe（手術台整備守本分）、" +
                "coldstore（冷藏品進冷藏）、playercare（哨站玩家傷患不受人手上限）、" +
                "muzzlefrom（射線從砲口起算）、lanewall（牆後的人不算在射線上）、laneshoo（叫擋砲口的人讓開）、" +
                "combataside（護衛交戰中讓開射線）、boardwater（敵船旁水中掩護照登艦例外）、ownsortie（工作板派的掩護不算玩家命令）、" +
                "handover（哨站搬運換手不砍新的人）、switchrelay（開關關著的繼電器不算缺電）、fuelgens（不給燃料發電機充電）、" +
                "refilltag（只有標成可充的才算可充）關；" +
                // 2.22.7 (C0, SPEC-2.22.7 §4.4, §8): every 2.22.7 switch is a plain switch (off with Fixes.LegacyRound; persist
                // too, so a legacy round never changes the rates, D-7.12); ItemIndex's removal and the home facts have no switch
                // (behaviour-equal); the executor's trip guard follows jobswave2 and Fixes.LegacyRound, so it is off for the rest
                // of a legacy round even when jobswave2 was latched on at round start (recheck 5, r5b-1).
                "2.22.7：ledger（庫存帳）、persist（記錄消耗）、advisebuy（建議購買）、storage（收納容量）、" +
                "jobswave2（雜務第二波上板，含 F3 的母港搬運、手術台整備字樣）、salvagewrecks（沉船遺跡拾回）、" +
                // 12-18 rounds (F2): canisters and harbor.
                "emptybin（空罐箱要收得下氧氣瓶）、shelfswap（架子滿了就換位、留一格）、cellsuse（一次性氧氣電池用到底）、" +
                "cleanupcrates（不往原版會清空的貨箱搬）、stationcap（哨站多的有上限）、stationspares（哨站換下的半罐留著用）、" +
                "stationfuel（哨站發電機空了從船上拿）、stationadvice（哨站空罐怎麼辦的建議）、" +
                // 12-18 rounds (F1): storage.
                "noplace（沒地方放的記憶共用）、mainrepick（主櫃滿了換櫃）、" +
                // 2.22.7 (FIXPLAN-1218, 12-18 rounds, F3): plain Fixes switches (off with Fixes.LegacyRound), named here.
                "widthfold（聊天指令全形轉半形）、endtags（停靠中換輪也記原處）關；" +
                // 2.22.8 (C0, SPEC-2.22.8 §4.4, §8; FIXPLAN-1218 §3.1-§3.3): every 2.22.8 switch is a plain switch (KeepInLegacy false).
                "2.22.8：fireboard（救火隊由工作板決定）、doorboard（門的工作由工作板決定）、" +
                "reactorowner（反應爐只有一個主人）、weldboard（船外焊補和泡沫上板）、" +
                "helpboard（協作雜務上板）、dockhulls（港口通道房間不撞號）、powerfeed（缺電有人處理）、" +
                "armedwindow（敵船穩住後不擋出艙）、covertenure（掩護不頻繁換人）、" +
                "escortgap（護衛從破洞進房）、escortammo（護衛丟雜物換彈藥）、" +
                "gunnergrace（第二砲手不亂換）、stableline（玩家倒下時不說穩住）、" +
                "armoryammo（出艙護衛只補彈藥）、keepwatch（留船值班不亂換人）、" +
                "stationpatient（哨站傷患有醫官或理由）、opiateguard（鴉片類藥物禁忌）、" +
                "lifefirst（危急時先救命）、needlerenew（胸針提早換）、deusizine（神效劑只在大失血用）、" +
                "castbandage（石膏前先用繃帶）、bloodfit（只列合血型的血袋）、" +
                "missingnow（已給過的不算缺藥）、memokey（治療快取更精準）、" +
                "arrestfirst（有人心跳停止時醫官先救）關" +
                "（下一回合照 priorities.xml）";
        }

        /// <summary>From Config.Loaded: a reload during the legacy round read the file's values; keep them for later and stay 2.20.7.</summary>
        internal static void SettingsReloaded()
        {
            if (!legacyRound) { return; }
            saved = Capture();
            ApplyLegacy();
        }

        /// <summary>The settings fields as they are now.</summary>
        private static Saved Capture() => new Saved
        {
            Runner = Resuscitation.Settings.Runner,
            CaregiversBySkill = Patients.CaregiversBySkill,
            Scrap = Empties.Settings.Scrap,
            OriginTags = HomeScope.Settings.OriginTags,
            BackEvery = Empties.Settings.BackEvery,
            Players = PlayerWatch.CountsInDamageControl,
            SurgeryPlayers = Surgery.Settings.Players,
            TablePrep = Surgery.Settings.Prep,
            ScannerSpares = HealthScanner.Settings.Spares,
            ScannerPlayers = HealthScanner.Settings.Players,
            OverProfile = Outfit.Settings.OverProfile,
            Yield = Outfit.Settings.Yield,
            Emitters = Hazards.Settings.Emitters,
            Verify = MedicalKnowledge.Settings.Verify,
            TooClose = CloseCombat.Settings.TooClose,
        };

        /// <summary>The 2.20.7 value of every settings field the legacy round switches.</summary>
        private static void ApplyLegacy()
        {
            Resuscitation.Settings.Runner = false;
            Patients.CaregiversBySkill = false;
            Empties.Settings.Scrap = "off";
            HomeScope.Settings.OriginTags = false;
            Empties.Settings.BackEvery = 0f;
            PlayerWatch.CountsInDamageControl = false;
            Surgery.Settings.Players = false;
            Surgery.Settings.Prep = false;
            HealthScanner.Settings.Spares = false;
            HealthScanner.Settings.Players = false;
            Outfit.Settings.OverProfile = false;
            Outfit.Settings.Yield = false;
            Hazards.Settings.Emitters = false;
            MedicalKnowledge.Settings.Verify = false;
            CloseCombat.Settings.TooClose = false;
            // Review fix 2: the sources aboard were classified with emitters on.
            Hazards.SourcesChanged();
        }

        /// <summary>Round start (and unload): the settings the legacy round replaced come back.</summary>
        private static void EndLegacy()
        {
            Fixes.LegacyRound = false;
            if (!legacyRound) { return; }
            legacyRound = false;
            Resuscitation.Settings.Runner = saved.Runner;
            Patients.CaregiversBySkill = saved.CaregiversBySkill;
            Empties.Settings.Scrap = saved.Scrap;
            HomeScope.Settings.OriginTags = saved.OriginTags;
            Empties.Settings.BackEvery = saved.BackEvery;
            PlayerWatch.CountsInDamageControl = saved.Players;
            Surgery.Settings.Players = saved.SurgeryPlayers;
            Surgery.Settings.Prep = saved.TablePrep;
            HealthScanner.Settings.Spares = saved.ScannerSpares;
            HealthScanner.Settings.Players = saved.ScannerPlayers;
            Outfit.Settings.OverProfile = saved.OverProfile;
            Outfit.Settings.Yield = saved.Yield;
            Hazards.Settings.Emitters = saved.Emitters;
            MedicalKnowledge.Settings.Verify = saved.Verify;
            CloseCombat.Settings.TooClose = saved.TooClose;
            Hazards.SourcesChanged();
        }
    }
}
