// contract 2.22.8 C0 (SPEC-2.22.8 §3.8 P1, §4.3); body K3. App/Wiring calls PublishPowerFeed once a second in the board
// phase (its own try and perf slot) under <ShipFixes powerfeed>: per starved important load (StarvedTick's diagnosis, its
// cause settled) the response by cause, said once per load and episode ([CWP 電力], Key):
// - BrokenLink with a really broken blocker: a repair job on it (PowerFeed.WantRepair; one per blocker), unless damage control
//   already has a Device job on it (one job per item: the Device job wins); a tripped link that isn't broken: report only;
// - RelayOpen: the players are asked once per relay per 10 minutes (power.relay, Cooldowns.RelayAsk); never written (D-8.13);
// - SourceDown: a reactor is the owner's PowerUp (ReactorFuel reads the cause); a fuel generator is handed to refuelling
//   (power-2, G16: Refuel.PowerStarved, the Restock draw); empty batteries are the charge jobs' and the Battery row's;
// - Overload: the reactor owner's Auto (ReactorFuel reads the cause) when the reactor is on manual and not a player's; else
//   report only (review reactor-power-10); a broken junction on the way shows as BrokenLink; 2.23.0 (K1): at our station
//   without a reactor on the grid the answer is the station's power verdict and what fixes it (StationPower.AnswerFor);
// - NoSource, Unknown: report only.
// Then the pumps' reason lines (DamageControl.PumpLines). Hot path: no LINQ, no lambda, no new list (reused fields).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): PowerFeed, acting on starved loads.</summary>
    internal static partial class Dispatch
    {
        /// <summary>This second's settled starved loads (reused).</summary>
        private static readonly List<StarvedFact> feedFacts = new List<StarvedFact>();
        /// <summary>Per load: the cause and episode start last answered (said once per load, cause and episode).</summary>
        private static readonly Dictionary<Item, (StarvedCause Cause, double Since)> feedSaid = new Dictionary<Item, (StarvedCause, double)>();
        /// <summary>When each relay was last asked about.</summary>
        private static readonly Dictionary<Item, double> relayAsked = new Dictionary<Item, double>();
        /// <summary>An engineer first among the speakers (made once).</summary>
        private static readonly Func<Character, bool> EngineerFirst = IsEngineer;
        /// <summary>The round the feed's memory belongs to.</summary>
        private static double feedRoundOf = double.NaN;
        /// <summary>2.22.8 review (governance-5): the "powerfeed on, starvedwhy off" line was said this round.</summary>
        private static bool feedBlindSaid;

        /// <summary>Publishes the PowerFeed answers of this second (hot path: no LINQ, no allocation).</summary>
        internal static void PublishPowerFeed(double now)
        {
            if (feedRoundOf != WorldState.RoundStart)
            {
                feedRoundOf = WorldState.RoundStart;
                feedSaid.Clear();
                relayAsked.Clear();
                feedBlindSaid = false;
            }
            if (!PowerFeed.On) { return; }
            if (!Fixes.StarvedWhy.On && !feedBlindSaid)
            {
                // governance-5 (Art. 6.4, no silent fallback): the answers read the starved diagnosis, which starvedwhy turns off.
                feedBlindSaid = true;
                Log.Key(LogArea.Damage, "[CWP 電力] 自檢：缺電有人處理（powerfeed）開著，但缺電原因診斷（starvedwhy）關著 → 斷線不修、繼電器不問、電源停不交出去，只剩電池充電", Microsoft.Xna.Framework.Color.Orange);
            }
            // 2.25.2: the guns that fight back first (PowerFeed.Guns.cs).
            PowerFeed.FeedGuns(now);
            DamageControl.StarvedFacts(feedFacts);
            for (int i = 0; i < feedFacts.Count; i++)
            {
                var f = feedFacts[i];
                switch (f.Cause)
                {
                    case StarvedCause.BrokenLink:
                        FeedBroken(f, now);
                        break;
                    case StarvedCause.RelayOpen:
                        FeedRelay(f, now);
                        break;
                    case StarvedCause.SourceDown:
                        FeedSource(f, now);
                        break;
                    case StarvedCause.Overload:
                        FeedOverload(f);
                        break;
                    case StarvedCause.NoSource:
                        if (!AlreadyAnswered(f)) { Answered(f, PowerFeed.Answer.NoSource, StationPower.AnswerFor(f.Load) ?? "只回報（接不到電源，要接線）"); }
                        break;
                    default:
                        Answered(f, PowerFeed.Answer.Other, "只回報");
                        break;
                }
            }
            DamageControl.PumpLines(now);
        }

        /// <summary>BrokenLink: a broken blocker gets its repair job (or is damage control's Device job); a tripped one is reported.</summary>
        private static void FeedBroken(in StarvedFact f, double now)
        {
            var blocker = f.Blocker;
            if (blocker == null || blocker.Removed || !DamageControl.Broken(blocker))
            {
                Answered(f, PowerFeed.Answer.Other, "只回報（沒有壞，可能跳脫）");
                return;
            }
            if (HasDeviceJob(blocker))
            {
                Answered(f, PowerFeed.Answer.Device, $"損管已經派人修 {blocker.Name}");
                return;
            }
            PowerFeed.WantRepair(f.Load, blocker, now);
            Answered(f, PowerFeed.Answer.Repair, $"派人修 {blocker.Name}（工作板）");
        }

        /// <summary>RelayOpen: the players are asked (once per relay per Cooldowns.RelayAsk seconds); nothing is written.</summary>
        private static void FeedRelay(in StarvedFact f, double now)
        {
            var relay = f.Blocker;
            Answered(f, PowerFeed.Answer.Relay, relay == null ? "只回報" : $"{relay.Name} 關著 → 問玩家，不自己開");
            if (relay == null || (relayAsked.TryGetValue(relay, out double at) && now - at < Cooldowns.RelayAsk)) { return; }
            var speaker = Speech.Anyone(EngineerFirst);
            if (speaker == null) { return; }
            relayAsked[relay] = now;
            Speech.Say(speaker, Talk.Help, Topic.Damage, Lines.Get("power.relay", "[load]沒電，因為[relay]是關的，要打開嗎？", ("load", f.Load.Name), ("relay", relay.Name)),
                $"cwppowerrelay{relay.ID}", Cooldowns.RelayAsk, crew: true);
        }

        /// <summary>SourceDown: a fuel generator to refuelling (power-2), a reactor to its owner, empty batteries to the charge jobs.</summary>
        private static void FeedSource(in StarvedFact f, double now)
        {
            var blocker = f.Blocker;
            if (blocker != null && !blocker.Removed && DamageControl.IsFuelGenerator(blocker))
            {
                Refuel.PowerStarved(blocker, now);
                Answered(f, PowerFeed.Answer.Generator, $"{blocker.Name} 沒燃料 → 交給換燃料（從存貨拿）");
                return;
            }
            if (AlreadyAnswered(f)) { return; }
            if (PlayersReactor(f))
            {
                Answered(f, PowerFeed.Answer.Other, StationPower.AnswerFor(f.Load) ?? "只回報（哨站的反應爐由玩家操作）");
                return;
            }
            if (f.Source != null)
            {
                // Review reactor-power-10: the owner's reading drops a source down the player shut off (LastUserWasPlayer).
                var reactor = f.Source.GetComponent<Barotrauma.Items.Components.Reactor>();
                if (!ReactorOwner.On) { Answered(f, PowerFeed.Answer.Other, "只回報（反應爐主人關閉）"); }
                else if (reactor != null && reactor.LastUserWasPlayer) { Answered(f, PowerFeed.Answer.Other, "只回報（玩家最後手動設定，不碰）"); }
                // Recheck 2 (r2a-4): the owner's own conditions (OwnerStep: Reading's sourceDown, the withdraw for a broken reactor).
                else if (f.Source.Condition <= 0f) { Answered(f, PowerFeed.Answer.Other, "只回報（反應爐壞了，修理是損管的工作）"); }
                else if (reactor != null && reactor.AvailableFuel <= 0f && !DamageControl.FuelAboard) { Answered(f, PowerFeed.Answer.Other, "只回報（反應爐沒有燃料，船上也沒有燃料棒）"); }
                else { Answered(f, PowerFeed.Answer.Reactor, "交給反應爐主人上電"); }
                return;
            }
            // 2.23.0 (K1): at our station the power reading says what is missing (a battery nothing charges waited here for good).
            Answered(f, PowerFeed.Answer.Other, StationPower.AnswerFor(f.Load) ?? "電池沒電 → 等充電工作（反應爐有餘量時）");
        }

        /// <summary>
        /// Overload (2.22.8 review reactor-power-10): the owner's Auto takes it only for a reactor on manual, switched on, not
        /// circuit-driven and not set by a player (ReactorRules.Wanted); otherwise it is reported only, counted under Other.
        /// </summary>
        private static void FeedOverload(in StarvedFact f)
        {
            if (AlreadyAnswered(f)) { return; }
            var reactor = f.Source?.GetComponent<Barotrauma.Items.Components.Reactor>();
            // 2.23.0 (K1, play 12-21): no reactor on it: at our station the reading's verdict and what fixes it, not "report only".
            if (PlayersReactor(f)) { Answered(f, PowerFeed.Answer.Other, StationPower.AnswerFor(f.Load) ?? "只回報（哨站的反應爐由玩家操作）"); }
            else if (reactor == null) { Answered(f, PowerFeed.Answer.Other, StationPower.AnswerFor(f.Load) ?? "只回報（不是反應爐供電）"); }
            else if (!ReactorOwner.On) { Answered(f, PowerFeed.Answer.Other, "只回報（反應爐主人關閉）"); }
            else if (reactor.AutoTemp) { Answered(f, PowerFeed.Answer.Other, "只回報（反應爐已經是自動控制）"); }
            else if (reactor.LastUserWasPlayer) { Answered(f, PowerFeed.Answer.Other, "只回報（玩家最後手動設定，不碰）"); }
            else if (!reactor.PowerOn || reactor.CurrentlyControlledBySignals) { Answered(f, PowerFeed.Answer.Other, "只回報（反應爐關著或由電路控制）"); }
            else { Answered(f, PowerFeed.Answer.Reactor, "交給反應爐主人改回自動（自動會跟著負載）"); }
        }

        /// <summary>2.23.0: the shortage hangs on a reactor the reactor owner doesn't look after (our station's: ReactorFuel.OwnerStep takes the crew's sub only).</summary>
        private static bool PlayersReactor(in StarvedFact f) => f.Source != null && !WorldState.IsCrewSub(f.Source.Submarine);

        /// <summary>This load's shortage has its answer already (the same cause and episode).</summary>
        private static bool AlreadyAnswered(in StarvedFact f) =>
            feedSaid.TryGetValue(f.Load, out var said) && said.Cause == f.Cause && said.Since == f.Since;

        /// <summary>The answer said once per load, cause and episode ([CWP 電力], Key) and counted.</summary>
        private static void Answered(in StarvedFact f, PowerFeed.Answer answer, string words)
        {
            var load = f.Load;
            if (AlreadyAnswered(f)) { return; }
            feedSaid[load] = (f.Cause, f.Since);
            PowerFeed.Count(answer);
            string detail = f.Detail.Length > 0 ? $"：{f.Detail}" : "";
            Log.Key(LogArea.Damage, $"[CWP 電力] {load.Name}（{Awareness.RoomName(load.CurrentHull)}）缺電（{DamageControl.Words(f.Cause)}{detail}）→ {words}");
        }

        /// <summary>Damage control has a Device job on <paramref name="item"/> now (its threats list it): PowerFeed leaves it to the dispatch.</summary>
        internal static bool HasDeviceJob(Item item)
        {
            if (item == null || !On) { return false; }
            foreach (var threat in DamageControl.Threats)
            {
                if (threat.Item == item && DutyFor(threat.Kind) == Duty.Device) { return true; }
            }
            return false;
        }

        /// <summary>The speaker test: an engineer.</summary>
        private static bool IsEngineer(Character c) => Speech.IsJob(c, "engineer");
    }
}
