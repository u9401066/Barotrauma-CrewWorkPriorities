// contract 2.22.8 C0 (SPEC-2.22.8 §3.6, D-8.18, §4.3); body K4. With <BoardFixes helpboard> on (latched at the round's first
// read) and the board's jobs on, Teamwork's non-medical errands are BoardJobs, as the 2.22.6 resupply job (Teamwork.Board.cs):
// the scans still find the need (技能接手 a repair somebody is bad at, 送料 welding fuel or a diver's tank, the scanner's cell
// (RequestBattery), 清路 what blocks a stuck bot (RequestClear), 送彈匣 an empty gun) but register it here instead of
// picking a helper; HelpJobs publishes one Support job per need (Sub = ErrandSource.Teamwork 19, Target the item it is
// about: the repaired device, the spare, the obstacle), the board picks the helper by PickHelper's rules (HelperUnfit, the
// need's own accept, the range; the walk to the item, and for a delivery on to the one in need, as seconds), and the grant
// starts the same objective, registered as a Teamwork job without the claim (Start(board: true)). App/BoardKinds adds
// HelpJobs to BoardJobs.Sources. helpboard off: the scans pick and claim as in 2.22.7. The medical kinds (stretcher, the
// medic's resupply, the life-saver) keep their own paths (<CareFixes rescueboard>).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K4): Teamwork's help jobs on the board (helpboard).</summary>
    internal static partial class Teamwork
    {
        /// <summary>The report group of the help jobs.</summary>
        private const string HelpGroup = "協作";
        /// <summary>A need the scans no longer report is withdrawn after this many seconds (APPROX: the 2 s scan, the battery's 5 s ask, with slack).</summary>
        private const double HelpFresh = 10.0;
        /// <summary>Seconds of the work at the end (APPROX: a hand-over, a repair's start, picking the obstacle up).</summary>
        private const float HelpWorkSeconds = 2f;

        /// <summary>&lt;BoardFixes helpboard&gt; as read at the round's first look (null: not read yet).</summary>
        private static ref bool? helpSwitch => ref Mine.helpSwitch;

        /// <summary>&lt;BoardFixes helpboard&gt;, latched for the round (a Restore switch applied at the next round; 2.22.9: no legacy round any more).</summary>
        internal static bool HelpSwitch => helpSwitch ??= Fixes.HelpBoard.On;

        /// <summary>Teamwork's non-medical errands go through the board: helpboard on for this round and the board's jobs on.</summary>
        internal static bool HelpOnBoard => HelpSwitch && BoardJobs.On;

        /// <summary>
        /// 2.22.9 review (removal-1, D1-a): helpboard on but the board's jobs not on (mode off or shadow, or the Job kind isolated):
        /// no CWP pick for the non-medical help or the sortie; vanilla does that work. The old pick runs only with helpboard off.
        /// </summary>
        internal static bool HelpToVanilla => HelpSwitch && !BoardJobs.On;

        /// <summary>The kind of the job Start is registering now (the claim counter reads it while the claim is made).</summary>
        private static ref Kind claimKind => ref Mine.claimKind;

        /// <summary>
        /// 認領 (b): a Teamwork claim being made now is one helpboard moved to the board (a non-medical kind with the board on);
        /// the medical kinds keep their claim behind &lt;CareFixes rescueboard&gt;.
        /// </summary>
        internal static bool HelpClaimOnBoard => HelpOnBoard && claimKind is not (Kind.Stretcher or Kind.MedicSupply);

        /// <summary>One need found by a scan, and its job.</summary>
        private sealed class HelpNeed
        {
            /// <summary>The kind of help.</summary>
            public Kind Kind;
            /// <summary>The scan's key ("takeover:…", "supply:fuel:…", "battery:…", "clear:…", "ammo:…").</summary>
            public string Key;
            /// <summary>Who needs it (the fixer, the worker, the stuck bot, the fighter).</summary>
            public Character Client;
            /// <summary>The item it is about (the device, the spare, the obstacle): the job's target.</summary>
            public Item Target;
            /// <summary>The run's priority (the scan's rank).</summary>
            public float Priority;
            /// <summary>The cooldown after a start (the scan's hold).</summary>
            public double Hold;
            /// <summary>What is brought or done, for the job's record.</summary>
            public string What;
            /// <summary>Why it is needed, for the line and the radio.</summary>
            public string Because;
            /// <summary>The scan's own test of a helper (PickHelper's accept; null: any).</summary>
            public Func<Character, bool> Accept;
            /// <summary>2.25.2: the patient a player needs it for, and whether that is a life (Kind.PlayerCare).</summary>
            public Character Patient;
            public bool Life;
            /// <summary>Last seen by a scan.</summary>
            public double Seen;
            /// <summary>Only the engineer the player accepted may take over.</summary>
            public Character Engineer;
            /// <summary>A helper has been sent (the job is no longer wanted).</summary>
            public bool Started;
            /// <summary>The board job (built once).</summary>
            public BoardJob Job;
        }

        /// <summary>The needs by scan key.</summary>
        private static Dictionary<string, HelpNeed> helpNeeds => Mine.helpNeeds;
        /// <summary>Scan keys to forget (reused).</summary>
        private static readonly List<string> helpGone = new List<string>();

        /// <summary>
        /// A scan found a need (helpboard): kept, or refreshed, for HelpJobs. A target another need already uses (two welders
        /// nearest the same spare) waits for it. Returns true while the need is kept.
        /// </summary>
        private static bool OfferHelp(Kind kind, string key, Character client, Item target, float priority, double hold, string what, string because,
            Func<Character, bool> accept, double now)
        {
            if (target == null || target.Removed || client == null) { return false; }
            if (helpNeeds.TryGetValue(key, out var need) && need.Target == target)
            {
                if (!need.Started) { need.Seen = now; }
                return true;
            }
            foreach (var other in helpNeeds.Values)
            {
                if (other.Target == target && other.Key != key) { return false; }
            }
            need = new HelpNeed { Kind = kind, Key = key, Client = client, Target = target, Priority = priority, Hold = hold, What = what, Because = because, Accept = accept, Seen = now };
            var state = need;
            need.Job = new BoardJob
            {
                Appraise = (bot, offer) => AppraiseHelp(state, bot),
                Act = lease => ActHelp(state, lease),
                // Held by its run once started (the board keeps a held job only while it is still wanted); else while a scan reports it.
                Wanted = () => HelpOnBoard && Settings.Enabled && helpNeeds.TryGetValue(state.Key, out var n) && n == state &&
                    (state.Started ? BoardJobs.Busy(state.Job.Offer.Key) : GameClock.Now - state.Seen <= HelpFresh),
                Priority = () => state.Priority,
                Group = HelpGroup,
                About = key, // 2.25.0: the key is the item; who needs it, and for what, changes
            };
            helpNeeds[key] = need;
            return true;
        }

        /// <summary>The need is registered and waiting for a helper (RequestBattery's "on its way" while the board decides).</summary>
        private static bool HelpWanted(string key) => helpNeeds.TryGetValue(key, out var need) && !need.Started;

        /// <summary>
        /// Publishes this second's help jobs (a BoardJobs source, helpboard on); forgets the needs no scan reports and no run
        /// carries. The reinforcement sorties under the same switch publish from here too (Escort.PublishSorties).
        /// </summary>
        internal static void HelpJobs(double now)
        {
            Escort.PublishSorties(now);
            CloseCombat.PublishPostHelp(now);
            if (helpNeeds.Count == 0) { return; }
            helpGone.Clear();
            bool on = HelpOnBoard && Config.Enabled && Config.IsAuthority && Settings.Enabled;
            foreach (var need in helpNeeds.Values)
            {
                bool busy = BoardJobs.Busy(need.Job.Offer.Key);
                if (!on || need.Target.Removed || need.Client.Removed || ((need.Started || now - need.Seen > HelpFresh) && !busy))
                {
                    helpGone.Add(need.Key);
                    continue;
                }
                if (need.Started) { continue; }
                if (need.Kind is Kind.Supply or Kind.AmmoShare or Kind.PlayerCare &&
                    !SpareAvailable(need.Target, new WorkKey(WorkKind.Job, need.Target.ID, (int)ErrandSource.Teamwork))) { continue; }
                var hull = need.Target.CurrentHull ?? (need.Target.GetRootInventoryOwner() as Character)?.CurrentHull;
                need.Job.Offer = HelpOffer(need, hull?.ID ?? 0);
                if (need.Engineer != null) { BoardJobs.Pinned(need.Job, need.Engineer); }
                BoardJobs.Publish(need.Job);
            }
            foreach (string key in helpGone) { helpNeeds.Remove(key); }
            helpGone.Clear();
        }

        /// <summary>
        /// PickHelper's rules for one bot as blocks (HelperUnfit, not the one in need, the need's accept, the range), the walk
        /// to the item (and for a delivery on to the one in need) as seconds. 2.22.10.2 K3: plus what the errand costs a patient
        /// waiting for this bot (<see cref="RunWait"/>: a medic at work, a surgeon an operation waits for), and the scanner
        /// cell's "assistants first" (TrySupply's half distance on the direct path) as half the walk for an assistant.
        /// </summary>
        private static Appraisal AppraiseHelp(HelpNeed need, Character bot)
        {
            var target = need.Target;
            if (target.Removed) { return Appraisal.Blocked("東西不見了"); }
            if (bot == need.Client) { return Appraisal.Blocked("是要幫的人"); }
            if (need.Kind is Kind.Supply or Kind.AmmoShare or Kind.PlayerCare &&
                !SpareAvailable(target, need.Job.Offer.Key)) { return Appraisal.Blocked(AcceptWords(need.Kind)); }
            string why = HelperUnfit(bot);
            if (why == null && need.Kind == Kind.ClearPath && !WorldState.HasHands(bot, both: true)) { why = "手不空"; }
            if (why == null && need.Accept != null && !need.Accept(bot)) { why = AcceptWords(need.Kind); }
            if (why == null && Distance(bot.WorldPosition, target.WorldPosition) > Settings.Range) { why = "太遠"; }
            if (why != null) { return Appraisal.Blocked(why); }
            var hull = target.CurrentHull ?? (target.GetRootInventoryOwner() as Character)?.CurrentHull;
            float seconds = HullChart.Seconds(bot, hull) + HelpWorkSeconds;
            if (need.Kind is Kind.Supply or Kind.AmmoShare or Kind.PlayerCare) { seconds += HullChart.Seconds(hull, need.Client.CurrentHull); }
            if (AssistantsFirst(need) && Speech.IsJob(bot, "assistant")) { seconds *= 0.5f; }
            seconds += RunWait(bot, need.Client, out _);
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? Appraisal.Blocked("走不到") : new Appraisal(seconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>Patients whose busy runner was said (<see cref="NoteBusyRunner"/>): once per patient a round.</summary>
        private static HashSet<Character> busyRunnerSaid => Mine.busyRunnerSaid;

        /// <summary>
        /// 2.22.10.2 K3 (F3): a runner the patient's wait was charged for (<see cref="RunWait"/>: a medic at work, a surgeon an
        /// operation waits for) was still the board's pick for this patient's life-saver: nobody else got there sooner. Once per
        /// patient a round; nothing when the runner was free.
        /// </summary>
        internal static void NoteBusyRunner(Character runner, Character patient, Item item)
        {
            if (runner == null || patient == null || RunWait(runner, patient, out string why) <= 0f || !busyRunnerSaid.Add(patient)) { return; }
            if (busyRunnerSaid.Count > 64) { busyRunnerSaid.Clear(); }
            Log.Key(LogArea.Medical, $"[CWP 協作] 醫療補給：{runner.Name} {why}，仍去拿 {item?.Name}（救 {patient.Name}；沒有人更快到）", Color.Orange);
        }

        /// <summary>
        /// The need is one TrySupply asks with assistants first (RequestBattery's scanner cell, key "battery:…"): a chore a medic
        /// shouldn't walk for.
        /// </summary>
        private static bool AssistantsFirst(HelpNeed need) => need.Kind == Kind.Supply && need.Key.StartsWith("battery:", StringComparison.Ordinal);

        /// <summary>Why the need's own test refused a helper, in words.</summary>
        private static string AcceptWords(Kind kind) => kind switch
        {
            Kind.TakeOver => "修這個沒比較熟",
            Kind.ClearPath => "手不空",
            _ => "拿不到那樣東西",
        };

        /// <summary>The grant: the scan's objective for the board's helper, registered as a Teamwork job (no claim). Null: the need is over.</summary>
        private static Actuation ActHelp(HelpNeed need, BoardLease lease)
        {
            var helper = lease?.Bot;
            if (helper?.AIController is not HumanAIController || !HelpOnBoard || need.Started || need.Target.Removed || Running(need.Key)) { return null; }
            if (need.Client.Removed || need.Client.IsDead) { return null; }
            return need.Kind switch
            {
                Kind.TakeOver => ActTakeOver(need, helper),
                Kind.ClearPath => ActClear(need, helper),
                _ => ActHandOver(need, helper),
            };
        }

        /// <summary>A board-granted take-over: vanilla's single repair (TakeOverActuation), the fixer handed over (Dispatch.HandOver). Null: it isn't needed any more (<see cref="StillHelps"/>), nothing said.</summary>
        private static Actuation ActTakeOver(HelpNeed need, Character helper)
        {
            var item = need.Target;
            var fixer = need.Client;
            if (!StillHelps(item, fixer))
            {
                // The need lives on for HelpFresh after the last scan that saw it: over now, so it isn't handed to the next one either.
                need.Seen = double.NegativeInfinity;
                return null;
            }
            var act = TakeOverActuation(helper, item);
            var make = act.Make;
            act.Make = (l, manager) =>
            {
                var objective = make(l, manager);
                Start(Kind.TakeOver, need.Key, helper, fixer, item, objective, item.Name, need.Hold, GameClock.Now, board: true);
                if (!manager.Objectives.Contains(objective)) { return null; }
                need.Started = true;
                Dispatch.HandOver(fixer, helper, item);
                Log.Key(LogArea.Damage, $"[CWP 協作] 技能接手：{fixer.Name} 在修 {item.Name} → {helper.Name} 去接手（工作板）", Color.LightBlue);
                Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{fixer.DisplayName}，{item.Name}我比較熟，我來修，你去忙別的。", $"cwptakeover{item.ID}", 120f, fresh: true);
                return objective;
            };
            return act;
        }

        /// <summary>A board-granted supply or ammo run: the hand-over (as TrySupply's), its line and radio.</summary>
        private static Actuation ActHandOver(HelpNeed need, Character helper)
        {
            var spare = need.Target;
            var client = need.Client;
            var key = need.Job.Offer.Key;
            if (!SpareAvailable(spare, key)) { return null; }
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    Func<bool> wanted = need.Kind == Kind.PlayerCare ? () => PlayerDelivery(need, helper) : FuelDelivery(need.Key, helper, client, spare, key);
                    if ((wanted != null && !wanted()) || !SpareAvailable(spare, key) || !SupplySource.Claim(spare, key)) { return null; }
                    var objective = new AIObjectiveHandOver(helper, manager, spare, client, need.Priority, stillWanted: wanted);
                    // 2.22.10.2 review (spec-9): the start and the end lines name the same item #id.
                    Start(need.Kind, need.Key, helper, client, spare, objective, $"{need.What} {SupplySource.Name(spare)}", need.Hold, GameClock.Now, board: true);
                    if (!manager.Objectives.Contains(objective)) { SupplySource.Unclaim(spare, key); return null; }
                    SupplySource.Watch(objective, helper, spare, key);
                    need.Started = true;
                    Log.Key(LogArea.Board, $"[CWP 協作] {KindNames[(int)need.Kind]}：{client.Name} {need.Because}（{Room(client)}）→ {helper.Name} 拿 {SupplySource.Name(spare)} 送過去（工作板）", Color.LightBlue);
                    if (need.Kind == Kind.PlayerCare) { SayBrings(need, helper); }
                    else { Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{client.DisplayName}，{need.Because}，我拿{spare.Name}過去給你，你繼續做。", $"cwpsupply{client.ID}", 60f, fresh: true); }
                    return objective;
                },
                Abort = l => spare.Removed ? "東西沒了" : client.Removed || client.IsDead ? "要幫的人不在了" : null,
                OnStop = (l, o) => SupplySource.Unclaim(spare, key),
            };
        }

        /// <summary>A board-granted path clear: the floor sweep's clear (FloorSweep.Clear), counted as RequestClear's.</summary>
        private static Actuation ActClear(HelpNeed need, Character helper)
        {
            var item = need.Target;
            var stuck = need.Client;
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    double now = GameClock.Now;
                    if (FloorSweep.Clear(helper, item, now) == null || FloorSweep.ClearObjective(item, helper) is not AIObjective objective) { return null; }
                    need.Started = true;
                    cooldown[need.Key] = now + need.Hold;
                    clearRequests++;
                    Log.Key(LogArea.Movement, $"[CWP 協作] 清路：{stuck.Name} 卡在 {Room(stuck)}，自己搬不動 {item.Name} → {helper.Name} 來搬開（工作板）", Color.LightBlue);
                    Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{stuck.DisplayName}，擋路的{item.Name}我來搬。", $"cwpclear{item.ID}", 60f, fresh: true);
                    return objective;
                },
            };
        }
    }
}
