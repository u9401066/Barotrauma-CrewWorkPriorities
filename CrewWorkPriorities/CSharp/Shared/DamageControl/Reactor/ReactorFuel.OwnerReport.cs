// 2.22.8 (K3, SPEC-2.22.8 §9 lines, §10.2 round line, §10.3 self-check 反應爐): what the reactor's single owner says and
// counts. Lines: "[CWP 反應爐] 唯一主人：…" (Key, once per owner), a mode's start (Key for Cool/PowerUp, Detail otherwise), a
// yield to more urgent work (Key, with the reactor.yield alert), a player's manual setting kept (Detail, once per stretch), a
// non-owner's autonomous operate set to 0 (Detail, once per bot a minute). The round line and the RESULT fields read the
// counters; the self-check reads the seats (ReactorOwner's accessors, wired in Dev/ by the integrator: ARCHITECTURE 2.22.8 reactor owner).
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the reactor owner's lines, counts and self-check.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>Owner grants this round (RESULT reactor_owners).</summary>
        private static ref int ownerGrants => ref Mine.ownerGrants;
        /// <summary>Executor starts by mode this round (index = ReactorMode).</summary>
        private static int[] modeStarts => Mine.modeStarts;
        /// <summary>Auto chores finished (the reactor back on automatic control).</summary>
        private static ref int autoDone => ref Mine.autoDone;
        /// <summary>Owner yields to more urgent work (parked by a pre-emption, or outranked).</summary>
        private static ref int yields => ref Mine.yields;
        /// <summary>Stretches a player's manual setting was kept (Auto wanted but the player was the last user).</summary>
        private static ref int playerKept => ref Mine.playerKept;
        /// <summary>Reactor-seconds an operate or swap offer stood with no owner holding it (recheck 3 r3b-1: offered, not taken).</summary>
        private static ref int unheldSeconds => ref Mine.unheldSeconds;
        /// <summary>Non-owner autonomous reactor operates set to 0 (PriorityRules, RESULT reactor_nonowner), once per bot a minute.</summary>
        private static ref int nonOwnerZero => ref Mine.nonOwnerZero;
        /// <summary>When each bot's non-owner zero was last counted (once a minute).</summary>
        private static Dictionary<Character, double> nonOwnerAt => Mine.nonOwnerAt;
        /// <summary>When an owner seat first lacked an executor (self-check (a'): a lease with nothing to run; NaN: it has one).</summary>
        private static Dictionary<Item, double> idleSince => Mine.idleSince;

        /// <summary>Owner grants this round.</summary>
        internal static int OwnerGrants => ownerGrants;
        /// <summary>Non-owner autonomous operates set to 0 this round.</summary>
        internal static int NonOwnerZeroed => nonOwnerZero;

        /// <summary>A new owner: "唯一主人" (Key) and the reactor.owner chatter, once per owner per reactor.</summary>
        private static void SayOwner(Watch watch, Seat seat, Character bot)
        {
            if (bot == null || seat.Said == bot) { return; }
            seat.Said = bot;
            CrewWorkPriorities.Log.Key(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：唯一主人：{bot.Name}（{ModeWord(seat.Mode)}）");
            Speech.Say(bot, Talk.Chatter, Topic.Damage, Lines.Get("reactor.owner", "反應爐我來顧。"), $"cwpreactorowner{bot.ID}", 3600f);
        }

        /// <summary>A mode's executor started: Cool and PowerUp a Key line with the class and lives, the others a Detail line.</summary>
        private static void OwnerLine(Watch watch, Seat seat, Character bot, ReactorMode mode)
        {
            if (bot == null) { return; }
            if (mode is ReactorMode.Cool or ReactorMode.PowerUp)
            {
                var w = Weights.Default;
                float lives = (mode == ReactorMode.Cool ? w.DeviceLivesMeltdown : w.DeviceLivesPower) * System.Math.Max(1, HazardMap.Aboard());
                string why = mode == ReactorMode.Cool ? $"過熱（溫度 {watch.Reactor.Temperature:0}）" : "沒有供電";
                string player = watch.Reactor.LastUserWasPlayer ? "；玩家最後手動設定，不覆蓋" : "";
                CrewWorkPriorities.Log.Key(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：主人 {bot.Name}：{why} → {ModeWord(mode)}（船，{lives:0.#} 條命）{player}");
                return;
            }
            CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：主人 {bot.Name} → {ModeWord(mode)}");
        }

        /// <summary>The owner left the reactor for more urgent work: counted, a Key line and the reactor.yield alert (vanilla turns auto back on as it leaves).</summary>
        private static void Yielded(Watch watch, Character bot, string why)
        {
            if (bot == null) { return; }
            yields++;
            string need = string.IsNullOrEmpty(why) ? "更急的事" : why;
            CrewWorkPriorities.Log.Key(LogArea.Damage, $"[CWP 反應爐] {Label(watch.Item)}：唯一主人：{bot.Name}（{ModeWord(watch.Seat.Mode)}）｜{need} → 讓出（反應爐改自動）");
            // 2.22.8 review (experience-1): the park reason is an internal label ("先去…"), kept for the Key line only; the radio
            // says a localized word.
            string spoken = Lines.Get("reactor.yield.need", "更急的事");
            Speech.Say(bot, Talk.Alert, Topic.Damage, Lines.Get("reactor.yield", "反應爐先交給自動，我去處理[need]。", ("need", spoken)), $"cwpreactoryield{watch.Item.ID}", 60f, fresh: true);
        }

        /// <summary>A player's manual setting is kept (on manual, a player its last user): counted and said once per stretch.</summary>
        private static void NotePlayerKept(Seat seat, Reactor reactor)
        {
            bool kept = !reactor.AutoTemp && reactor.LastUserWasPlayer;
            if (!kept)
            {
                seat.PlayerKept = false;
                return;
            }
            if (seat.PlayerKept) { return; }
            seat.PlayerKept = true;
            playerKept++;
            CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 反應爐] {Label(reactor.Item)}：手動控制，玩家是最後設定的人 → 不改回自動、不覆蓋");
        }

        /// <summary>PriorityRules set a non-owner's autonomous operate on a reactor to 0 (ARCHITECTURE 2.22.8 reactor owner): counted and said once per bot a minute.</summary>
        internal static void NoteNonOwnerZero(Character bot)
        {
            if (bot == null) { return; }
            double now = GameClock.Now;
            if (nonOwnerAt.TryGetValue(bot, out double at) && now - at < 60.0) { return; }
            nonOwnerAt[bot] = now;
            nonOwnerZero++;
            CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 反應爐] 非主人的自動操作歸 0：{bot.Name}（原版 operatereactor）");
        }

        /// <summary>The owner seat's mode on <paramref name="reactor"/> (Ward: off, or not watched).</summary>
        internal static ReactorMode OwnerMode(Item reactor) =>
            OwnerOn && reactor != null && watches.TryGetValue(reactor, out var watch) ? watch.Seat.Mode : ReactorMode.Ward;

        /// <summary>The bot holding the owner lease on <paramref name="reactor"/> (null: none, or the owner is off).</summary>
        internal static Character OwnerOf(Item reactor) => OwnerLease(reactor)?.Bot;

        /// <summary>
        /// The owner claims <paramref name="reactor"/>'s controls: it is watched and an operate or swap offer stands on it (Cool,
        /// PowerUp, Auto or Swap; not the warden's Ward), or (recheck 2, r2a-3) the held seat is running or switching to one of
        /// those. Unwatched reactors, quiet ones and the warden's Ward are left to vanilla (D-8.31). Recheck 3 (r3b-1): only while
        /// an owner really holds the seat (a live, held, unparked lease): an offer nobody has taken yet, or can take, claims
        /// nothing, so vanilla's own operate still runs an overheating reactor.
        /// </summary>
        internal static bool OwnerClaims(Item reactor) =>
            OwnerLease(reactor) is BoardLease lease && lease.State != LeaseState.Parked && watches.TryGetValue(reactor, out var watch) &&
            ((watch.Seat.Published && watch.Seat.Mode != ReactorMode.Ward) || ClaimsControls(watch.Seat.Exec) || ClaimsControls(watch.Seat.Pending));

        /// <summary>A seat mode that has the owner at the controls or the rods (Cool, PowerUp, Auto, Swap).</summary>
        private static bool ClaimsControls(ReactorMode mode) => mode is ReactorMode.Cool or ReactorMode.PowerUp or ReactorMode.Auto or ReactorMode.Swap;

        /// <summary>The round line (§10.2): "反應爐：主人 n 人次（看守 a、降溫 b、上電 c、換燃料 d、改自動 e、撤離 f）；讓出 y；非主人操作歸 0 z；玩家設定保留 p；有工作沒主人 u 秒".</summary>
        internal static string OwnerRoundLine()
        {
            if (!OwnerOn && ownerGrants == 0) { return ""; }
            return $"反應爐：主人 {ownerGrants} 人次（看守 {modeStarts[(int)ReactorMode.Ward]}、降溫 {modeStarts[(int)ReactorMode.Cool]}、上電 {modeStarts[(int)ReactorMode.PowerUp]}、" +
                $"換燃料 {modeStarts[(int)ReactorMode.Swap]}、改自動 {modeStarts[(int)ReactorMode.Auto]}（完成 {autoDone}）、撤離 {modeStarts[(int)ReactorMode.Leave]}）；" +
                $"讓出 {yields}；非主人操作歸 0 {nonOwnerZero}；玩家設定保留 {playerKept}；有工作沒主人 {unheldSeconds} 秒";
        }

        /// <summary>
        /// Self-check 反應爐 (§10.3), printing only failures: (a) one owner per reactor: no other managed bot runs an un-ordered
        /// operate objective on it with priority &gt; 0, and a held owner lease doesn't go 15 s with no executor; (b) the owner's
        /// operate objective has Override false; (c) no one-for-one swap left a spent rod beside a live one for more than 5 s.
        /// </summary>
        internal static void OwnerSelfCheck(List<string> problems)
        {
            if (problems == null || !OwnerOn) { return; }
            double now = GameClock.Now;
            foreach (var watch in watches.Values)
            {
                var item = watch.Item;
                if (item.Removed) { continue; }
                var seat = watch.Seat;
                var owner = OwnerOf(item);
                // Only while the owner claims the controls (review reactor-power-5; recheck 2 r2a-3: a warden's Ward lease claims
                // nothing): otherwise vanilla's own operate is allowed.
                if (OwnerClaims(item)) { CheckOthers(problems, watch, owner); }
                // (a') a held lease between executors is normal for a second; 15 s is a lost switch.
                bool idle = owner != null && seat.Exec == NoExec && seat.Pending == NoExec && seat.Lease.State != LeaseState.Parked;
                if (!idle) { idleSince.Remove(item); }
                else if (!idleSince.TryGetValue(item, out double since)) { idleSince[item] = now; }
                else if (now - since > 15.0) { problems.Add($"反應爐 (a)：{Label(item)} 的主人 {owner.Name} 拿著租約 {now - since:0} 秒沒有在做任何模式（{ModeWord(seat.Mode)}）"); }
                // (b)
                if (seat.Operate != null && seat.Operate.Override) { problems.Add($"反應爐 (b)：{Label(item)} 主人的操作目標 Override 是 true（會蓋掉玩家的設定）"); }
                // (c)
                double after = now - seat.SwapDoneAt;
                if (after > 5.0 && after < 60.0 && SpentBesideLive(watch)) { problems.Add($"反應爐 (c)：{Label(item)} 換燃料棒 {after:0} 秒後，燒完的燃料棒還在新的旁邊"); }
            }
        }

        /// <summary>Self-check (a): another managed bot's un-ordered operate objective on this reactor with priority &gt; 0.</summary>
        private static void CheckOthers(List<string> problems, Watch watch, Character owner)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == owner || !Config.IsManagedBot(c) || ManagerOf(c) is not AIObjectiveManager manager) { continue; }
                foreach (var objective in manager.Objectives)
                {
                    if (objective is not AIObjectiveOperateItem op || op.Component != watch.Reactor || op.Priority <= 0f || manager.IsOrder(op)) { continue; }
                    problems.Add($"反應爐 (a)：{Label(watch.Item)} 不只一個主人：{c.Name} 的自動操作優先度 {op.Priority:0.#}（主人 {owner?.Name ?? "沒有"}）");
                    return;
                }
            }
        }

        /// <summary>The reactor holds a spent rod (condition 0) beside a live one.</summary>
        private static bool SpentBesideLive(Watch watch)
        {
            bool spent = false, live = false;
            foreach (var rod in watch.Container.Inventory.AllItems)
            {
                if (!rod.HasTag(FuelTag)) { continue; }
                if (rod.Condition <= 0f) { spent = true; } else { live = true; }
            }
            return spent && live;
        }

        /// <summary>Round start: the owner's counts forgotten.</summary>
        private static void ResetOwnerReport()
        {
            ownerGrants = autoDone = yields = playerKept = nonOwnerZero = unheldSeconds = 0;
            System.Array.Clear(modeStarts, 0, modeStarts.Length);
            nonOwnerAt.Clear();
            idleSince.Clear();
        }
    }
}
