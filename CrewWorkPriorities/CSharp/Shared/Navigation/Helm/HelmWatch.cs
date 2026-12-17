using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 駕駛值班 (helm watch). When the player steps away from the nav terminal on manual steering, vanilla keeps the
    /// last thrust the player set: the sub drifts on into the rocks, or away from the player diving outside. Here, a few
    /// seconds after the last player left the helm with the sub moving — or as soon as a player is out of the sub while
    /// nobody steers — the autopilot is set to hold the current position (if it was navigating somewhere it keeps doing
    /// so, unless a player is outside: then it stops and waits), and a bot takes the helm on "maintain position": the
    /// captain first, else the best helmsman not busy with more important work. The bot hands the helm back the moment a
    /// player takes it, and steps away for player orders, docking and a crisis (the autopilot keeps holding). Nobody badly
    /// hurt or unfit by Neurotrauma's signs is sent, and one who becomes so is relieved (2.20.0: in play a crewman whose
    /// organs were failing held the helm for 12 minutes).
    /// </summary>
    internal static partial class HelmWatch
    {
        internal static Module Register() => new Module("駕駛值班")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Helm", Settings.Load) }
        };

        /// <summary>&lt;Helm&gt;: hold the sub and man the helm while the player is away from it.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static float Priority = 52f;
            public static float Delay = 5f;
            public static bool Outside = true;
            /// <summary>Also send a bot to the helm (false: only the autopilot holds; nobody is tied up).</summary>
            public static bool Crew = true;
            /// <summary>Speed (m/s) above which leaving the helm on manual counts as "still moving".</summary>
            public static float Speed = 0.5f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 52f);
                Delay = r.Float("delay", 5f, 0f, 60f);
                Outside = r.Bool("outside", true);
                Crew = r.Bool("crew", true);
                Speed = r.Float("speed", 0.5f, 0f, 10f);
            }
        }

        private const double UpdateInterval = 1.0;
        private const double FailCooldown = 60.0;
        private static readonly Identifier SteerOrder = "steer".ToIdentifier();
        private static readonly Identifier MaintainPosition = "maintainposition".ToIdentifier();

        private static Character helmsman;
        private static AIObjectiveOperateItem watch;
        private static Steering helm;
        private static double lastPlayerAt = double.NegativeInfinity;
        private static double nextUpdate, failedUntil;
        private static bool holdSet;
        /// <summary>Where our hold keeps the sub (vanilla's steer objective resets it to "here" when created).</summary>
        private static Vector2 holdPos;
        private static string lastNote;

        public static void Reset()
        {
            helmsman = null;
            watch = null;
            helm = null;
            lastPlayerAt = double.NegativeInfinity;
            nextUpdate = failedUntil = 0;
            holdSet = false;
            lastNote = null;
            ResetBoard();
            ResetAscend();
            ResetChurn();
        }

        public static bool IsWatch(AIObjective objective) => objective != null && objective == watch;

        /// <summary>A real player (not a monster: vanilla's IsBot is false for every non-human AI).</summary>
        private static bool IsHumanPlayer(Character c) => c != null && c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed;

        /// <summary>A player is steering right now: the watch steps back at once (priority 0) instead of a second later.</summary>
        public static bool PlayerAtHelm() => PlayerAt() != null;

        /// <summary>For the roster's smoke check (2.21.0): the 2.20.7 reading, without PlayerWatch, whatever the Helm kind's mode.</summary>
        internal static bool PlayerAtHelmLegacy() => helm != null && Character.CharacterList.Any(c => IsHumanPlayer(c) && AtHelm(c));

        /// <summary>
        /// The player steering the main sub (null: none): at our helm, a terminal linked to it or another nav terminal; 2.21.0
        /// with the Helm kind on, our helm through PlayerWatch (one definition, a grace after the player walks away).
        /// </summary>
        private static Character PlayerAt()
        {
            if (helm == null) { return null; }
            if (On && PlayerWatch.AtItem(helm.Item) is Character p) { return p; }
            return Character.CharacterList.FirstOrDefault(c => IsHumanPlayer(c) && AtHelm(c));
        }

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            // 2.22.0: an ascend whose Respond stage stopped running goes back to the hold (HelmWatch.Ascend.cs).
            AscendWatchdog(now);
            if (!Settings.Enabled)
            {
                Unpublish();
                Release("已關閉", null);
                return;
            }
            var mainSub = Submarine.MainSub;
            helm = mainSub == null ? null : FindHelm(mainSub);
            if (helm == null || WorldState.Docked || Level.Loaded == null)
            {
                Unpublish();
                Release(helm == null ? "船上沒有能用的駕駛台" : "停靠中", null);
                holdSet = false;
                return;
            }
            var player = PlayerAt();
            TrackPlayer(player, now);
            if (player != null)
            {
                lastPlayerAt = now;
                holdSet = false;
                Unpublish();
                Forced(HandOver.Order);
                Release($"{player.Name} 接手駕駛", helmsman != null ? $"{player.DisplayName}來開了，我回去工作。" : null);
                return;
            }
            // A bot the player ordered to the helm already steers.
            var ordered = Character.CharacterList.FirstOrDefault(c => c.IsBot && WorldState.IsAvailable(c) && c.AIController is HumanAIController ai &&
                ai.ObjectiveManager.CurrentOrders.Any(o => o?.Objective is AIObjectiveOperateItem op && op.Component is Steering));
            if (ordered != null)
            {
                Unpublish();
                Forced(HandOver.Order);
                Release($"{ordered.Name} 奉命駕駛", null);
                return;
            }
            var outside = Settings.Outside ? Character.CharacterList.FirstOrDefault(c => IsHumanPlayer(c) && c.OnOurTeam() && !WorldState.Unplaced(c) && !WorldState.IsAboard(c, mainSub)) : null;
            PlayerOutside = outside != null;
            bool manual = !helm.AutoPilot;
            bool moving = mainSub.Velocity.Length() > Settings.Speed;
            bool leftMoving = manual && moving && now - lastPlayerAt >= Settings.Delay;
            // Our hold stays manned until a player is back at the helm (someone changing the autopilot ends it).
            bool held = holdSet && helm.AutoPilot && helm.MaintainPos;
            if (holdSet && !held) { holdSet = false; }
            if (outside == null && !leftMoving && !held)
            {
                Unpublish();
                Release("不用再原地待命", null);
                return;
            }
            Hold(mainSub, outside, now);
            // A crisis needs every hand (the autopilot holds on its own); don't send someone just to call them back.
            bool crisis = DamageControl.Level >= 2 && !WorldState.InCombat;
            string why = outside != null ? $"{outside.Name} 在船外" : "玩家離開駕駛台、船還在動";
            // 2.21.0: the helm on the work board while it needs a hand (with the Helm kind on the board picks who goes).
            if (Settings.Crew && !crisis) { Publish(outside, why, now); }
            else { Unpublish(); }
            if (helmsman != null)
            {
                Maintain(now);
                return;
            }
            if (!Settings.Crew || now < failedUntil || crisis) { return; }
            // 2.21.0 with the Helm kind on: the board grants the helm (Granted); 2.20.7's pick only when it hasn't for a while.
            if (On && !FallbackDue(now)) { return; }
            var bot = PickHelmsman(mainSub);
            if (bot == null)
            {
                Note($"[CWP 掌舵] {why}：自動駕駛原地待命，沒有空閒的 bot 能去駕駛台");
                return;
            }
            if (!Man(bot))
            {
                failedUntil = now + FailCooldown;
                Note($"[CWP 掌舵] {bot.Name} 去不了駕駛台（{helm.Item.Name}），1 分鐘後再試；自動駕駛仍原地待命");
                return;
            }
            if (On) { Adopt(bot, now); }
            Log.Line($"[CWP 掌舵] {why} → {bot.Name}（駕駛 {bot.GetSkillLevel(Tags.HelmSkill):0}）去 {helm.Item.Name} 原地待命", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Helm, outside != null ? "有人在船外，我去駕駛台把船穩住。" : "駕駛台沒人，我去把船停穩。", "cwphelm", 120f);
        }

        /// <summary>The autopilot holds the current position (a navigating autopilot only stops for someone outside).</summary>
        private static void Hold(Submarine mainSub, Character outside, double now)
        {
            // 2.22.0: the ascend holds the autopilot above the sub; resetting it here would undo the ascend.
            if (ascending) { return; }
            if (holdSet && helm.AutoPilot && helm.MaintainPos) { return; }
            bool navigating = helm.AutoPilot && !helm.MaintainPos;
            if (navigating && outside == null) { return; }
            helm.AutoPilot = true;
            holdPos = (helm.ControlledSub ?? mainSub).WorldPosition;
            helm.PosToMaintain = holdPos;
            helm.MaintainPos = true;
            helm.LevelStartSelected = false;
            helm.LevelEndSelected = false;
            helm.unsentChanges = true;
            holdSet = true;
            // The 2.20 hold's own line comes first: the hold answers the player leaving the helm (or going outside), and it is said.
            Log.Line($"[CWP 掌舵] 自動駕駛改為原地待命（{(navigating ? "原本在自動航行，有人在船外先停下" : "原本手動駕駛、沒人在駕駛台")}）", Color.LightBlue);
            // 2.22.0: a record of CWP's write for the I5 monitor (not gated: this is the 2.20 hold; said: the line above).
            Actuate.Wrote(helm.Item, "駕駛值班", "自動駕駛改為原地待命", true, now);
        }

        private static void Maintain(double now)
        {
            var manager = (helmsman?.AIController as HumanAIController)?.ObjectiveManager;
            string why = null;
            // 2.22.2 (§22): each release says whether it was forced (down, order, unfit, or the ship's own need) for the churn count.
            if (manager == null || !helmsman.IsBot || !WorldState.IsAvailable(helmsman)) { why = $"{helmsman?.Name} 無法行動"; Forced(HandOver.Down); }
            else if (watch == null || watch.Abandon || !manager.Objectives.Contains(watch)) { why = "到不了駕駛台"; failedUntil = now + FailCooldown; Forced(HandOver.Other); }
            else if (manager.CurrentOrder != null || Escort.HasActiveOrders(manager)) { why = $"{helmsman.Name} 有指令"; Forced(HandOver.Order); }
            else if (Casualty.IsWounded(helmsman) || Triage.OffDuty(helmsman))
            {
                why = $"{helmsman.Name} 傷勢嚴重（{Triage.SignsText(helmsman) ?? $"生命 {AIObjectiveRescueAll.GetVitalityFactor(helmsman):0}%"}）→ 先去治療，換人掌舵";
                Forced(HandOver.Unfit);
            }
            else if (DamageControl.Level >= 2 && !WorldState.InCombat) { why = "船上危急，全員損管（自動駕駛繼續原地待命）"; Forced(HandOver.Other); }
            if (why != null) { Release(why, null); }
        }

        private static Steering FindHelm(Submarine mainSub) =>
            Item.ItemList
                .Where(i => !i.Removed && i.Submarine == mainSub && i.Condition > 0f && i.GetComponent<Steering>() != null)
                .OrderByDescending(i => i.HasTag("primarynavterminal".ToIdentifier()))
                .Select(i => i.GetComponent<Steering>())
                .FirstOrDefault(s => s.ControlledSub == null || s.ControlledSub == mainSub);

        /// <summary>At our helm, a terminal linked to it, or any other nav terminal steering the main sub.</summary>
        private static bool AtHelm(Character c)
        {
            var selected = c.SelectedItem;
            if (selected == null) { return false; }
            if (selected == helm.Item || helm.Item.linkedTo.Contains(selected)) { return true; }
            return selected.GetComponent<Steering>() is Steering other && (other.ControlledSub ?? other.Item.Submarine) == Submarine.MainSub;
        }

        /// <summary>The captain first, then helm skill; not the medic, not someone busy with more important work.</summary>
        private static Character PickHelmsman(Submarine mainSub)
        {
            Character best = null;
            float bestScore = float.MinValue;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsAboard(c, mainSub)) { continue; }
                if (c.AIController is not HumanAIController ai || Teamwork.IsHelper(c) || Gunnery.HoldsPost(c)) { continue; }
                if (Casualty.IsWounded(c) || Triage.OffDuty(c)) { continue; }
                var manager = ai.ObjectiveManager;
                if (manager.CurrentOrder != null || Escort.HasActiveOrders(manager)) { continue; }
                var current = manager.CurrentObjective;
                if (current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority && !Gunnery.IsMainWatch(current)) { continue; }
                float score = c.GetSkillLevel(Tags.HelmSkill)
                    + (Speech.IsJob(c, "captain") ? 40f : 0f)
                    - (WorldState.IsCaregiver(c) ? 25f : 0f)
                    - Math.Min(Vector2.Distance(c.WorldPosition, helm.Item.WorldPosition) / 100f, 25f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>
        /// Puts the bot at the helm on "maintain position" (its steer task, our hold point kept); the one way a helmsman is
        /// made: 2.20.7's pick, and the board's grant (2.21.0). False: the task couldn't be made.
        /// </summary>
        private static bool Man(Character bot)
        {
            if (!OrderPrefab.Prefabs.TryGet(SteerOrder, out OrderPrefab prefab) || bot.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            var order = new Order(prefab, MaintainPosition, helm.Item, helm, orderGiver: bot);
            if (manager.CreateObjective(order, 1f) is not AIObjectiveOperateItem created || created.Abandon || !created.CanBeCompleted) { return false; }
            manager.AddObjective(created);
            if (!manager.Objectives.Contains(created)) { return false; }
            // Vanilla's CreateObjective("steer") moved the hold point to wherever the sub drifted meanwhile (2.22.0: or the ascend's target).
            if (ascending && ascendHelm == helm)
            {
                helm.PosToMaintain = ascendTarget;
                helm.unsentChanges = true;
            }
            else if (holdSet)
            {
                helm.PosToMaintain = holdPos;
                helm.unsentChanges = true;
            }
            Changed(bot, Timing.TotalTime);
            helmsman = bot;
            watch = created;
            lastNote = null;
            return true;
        }

        private static void Release(string reason, string line)
        {
            DropLease(reason ?? "離開駕駛台");
            if (helmsman == null)
            {
                watch = null;
                return;
            }
            var manager = (helmsman.AIController as HumanAIController)?.ObjectiveManager;
            if (manager != null && watch != null) { manager.Objectives.Remove(watch); }
            if (line != null) { Speech.Say(helmsman, Talk.Chatter, Topic.Helm, line, "cwphelmoff", 60f); }
            if (reason != null) { Log.Line($"[CWP 掌舵] {helmsman.Name} 離開駕駛台：{reason}", Color.LightGreen); }
            helmsman = null;
            watch = null;
            lastNote = null;
        }

        private static void Note(string text)
        {
            if (text == lastNote) { return; }
            lastNote = text;
            Log.Line(text, Color.Orange);
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "駕駛值班：關閉"; }
            string pilot = helm == null ? "（沒有駕駛台）" : ascending ? "自動駕駛：上浮中（船在下沉）" : helm.AutoPilot ? (helm.MaintainPos ? "自動駕駛：原地待命" : "自動駕駛：航行中") : "手動駕駛";
            return $"駕駛值班：{(helmsman != null ? $"{helmsman.Name} 在駕駛台" : "沒有 bot 值班")}｜{pilot}";
        }
    }
}
