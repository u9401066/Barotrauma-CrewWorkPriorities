// 2.22.8 (K1, SPEC-2.22.8 §3.1): the FireTeam offer's cell for one bot (FireSafety's verdicts, the extinguisher carried or
// fetched, the walk and the route's risk) and the grant's actuation (AIObjectiveFireTeam: Measure = minus the fire's width,
// StallAfter 20 s, Abort on FireSafety's escape or a lost verdict). Foam is no method of a fire offer: vanilla's foam grenade
// puts out no fire (FoamGrenades.Method.cs's header says why), so the appraisal never compares it.
// Ref R106: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb) Characters/AI/Objectives/AIObjectiveGetItem.cs :482 (searches
// the bot's sub and the connected ones), :499 (stealing), :506 (DontTakeItems containers), :765 (CheckItem) - idea only (the
// fetch seconds of Extinguishers.FetchSeconds); AIObjectiveExtinguishFire.cs :81-104 (Act fetches an extinguisher first; its
// GetItem's abandon abandons the objective) - API use.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): the FireTeam cell and actuation.</summary>
    internal static partial class FireFighting
    {
        /// <summary>A-8.2 (APPROX): a hand on site whose fire hasn't shrunk for this long has stalled (vanilla extinguishers shrink a reachable fire within seconds).</summary>
        private const float StallSeconds = 20f;
        /// <summary>The least shrinking (px of fire width) that counts as progress.</summary>
        private const float StallStep = 1f;
        /// <summary>Seconds a hull's block tally stays the reason (the board solves on events, not every second).</summary>
        private const long TallyKeep = 10;
        /// <summary>The failure memory's key of "no extinguisher to be had" (target 0 is no hull: one memory for every fire).</summary>
        private static readonly WorkKey NoGearKey = new WorkKey(WorkKind.FireTeam, 0, 0);

        /// <summary>Why bots were blocked from one hull's keys this second (the dead letter's reason).</summary>
        private sealed class BlockTally
        {
            /// <summary>The whole second it counts.</summary>
            public long Second = -1;
            /// <summary>No extinguisher carried nor to be fetched.</summary>
            public int NoExtinguisher;
            /// <summary>FireSafety's verdict (no safe spot, wounded, no air…).</summary>
            public int Safety;
            /// <summary>Anything else.</summary>
            public int Other;
            /// <summary>The first other reason.</summary>
            public string FirstOther;
            /// <summary>Bots that could go (feasible cells: the board gave them more important work).</summary>
            public int Feasible;
        }

        /// <summary>The block tally per hull.</summary>
        private static Dictionary<Hull, BlockTally> tallies => Mine.tallies;
        /// <summary>Each (bot, hull) cell this second (the keys of one hull share it; their slots differ only in the stake).</summary>
        private static Dictionary<(Character, Hull), Appraisal> cellCache => Mine.cellCache;
        /// <summary>The whole second <see cref="cellCache"/> is of.</summary>
        private static ref long cellSecond => ref Mine.cellSecond;
        /// <summary>When each board lease's run was last acted on (current or ranked at the team's priority).</summary>
        private static Dictionary<BoardLease, double> actingAt => Mine.actingAt;
        /// <summary>Scratch: leases to forget.</summary>
        private static List<BoardLease> actingGone => Mine.actingGone;
        /// <summary>The (hull, slot) grants already announced in this fire (cleared when the hull stops burning).</summary>
        private static HashSet<int> announced => Mine.announced;

        /// <summary>The round's counts: grants (all, second hand, third hand), hands that left the fire, ends without an extinguisher.</summary>
        private static ref int granted => ref Mine.granted;
        private static ref int secondHands => ref Mine.secondHands;
        private static ref int thirdHands => ref Mine.thirdHands;
        private static ref int leftFire => ref Mine.leftFire;
        private static ref int noGearEnds => ref Mine.noGearEnds;

        /// <summary>
        /// One bot's appraisal of one FireTeam key: blocked by the failure memory (any slot of the hull, or no extinguisher to
        /// be had), containment, not knowing of the fire, FireSafety (Fightable), a blood draw, the profile, home rules or the
        /// tether, or no extinguisher; else the walk (through an extinguisher when none is carried) and the route's risk.
        /// </summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            if (bot == null || !offered.TryGetValue(offer.Key, out var hull) || hull.Removed) { return Appraisal.Blocked("工作撤回了"); }
            long second = (long)GameClock.Now;
            if (second != cellSecond)
            {
                cellCache.Clear();
                cellSecond = second;
            }
            if (cellCache.TryGetValue((bot, hull), out var known)) { return known; }
            var a = Cell(bot, hull, offer.Stake);
            cellCache[(bot, hull)] = a;
            return a;
        }

        /// <summary>The cell of <see cref="Appraise"/> (counted once per bot and hull a second in the block tally).</summary>
        private static Appraisal Cell(Character bot, Hull hull, Stake stake)
        {
            if (hull.FireSources.Count == 0) { return Appraisal.Blocked("火已經滅了"); }
            double now = GameClock.Now;
            if (FailMemory.Holds(bot, NoGearKey, now) is string noGear) { return Blocked(hull, BlockKind.NoExtinguisher, "沒有拿得到的滅火器（" + noGear + "）"); }
            for (int s = 0; s < MaxKeys; s++)
            {
                if (FailMemory.Holds(bot, new WorkKey(WorkKind.FireTeam, hull.ID, s), now) is string kept) { return Blocked(hull, BlockKind.Other, kept); }
            }
            if (FireSafety.Containing(hull)) { return Appraisal.Blocked("打不贏，先關門圍堵"); }
            if (!Awareness.Knows(bot, Awareness.Kind.Fire, hull)) { return Blocked(hull, BlockKind.Other, "不知道這場火"); }
            if (FireSafety.On && Casualty.IsWounded(bot) && healthyCandidate) { return Blocked(hull, BlockKind.Safety, "傷兵"); }
            if (!FireSafety.Fightable(bot, hull, out string unsafeWhy)) { return Blocked(hull, BlockKind.Safety, unsafeWhy ?? "火場不安全"); }
            if (BloodBank.FetchingFor(bot)) { return Blocked(hull, BlockKind.Other, "在幫病人拿血"); }
            if (!FireEntryHolds(bot)) { return Blocked(hull, BlockKind.Other, "工作表現在沒有滅火"); }
            if (!HomeScope.MayWorkAt(bot, hull.Submarine, HomeWork.Fire, lifeCritical: true)) { return Blocked(hull, BlockKind.Other, "現在不能去那邊"); }
            if (Roster.TetherBlocks(bot, hull)) { return Blocked(hull, BlockKind.Other, "超出看守範圍"); }
            bool running = stake.Layer != Layer.Rest, exact = false;
            float seconds;
            if (CarriesWorking(bot)) { seconds = HullChart.Seconds(bot, hull, running, out exact); }
            else
            {
                seconds = Extinguishers.FetchSeconds(bot, hull, running);
                if (float.IsNaN(seconds) || float.IsInfinity(seconds)) { return Blocked(hull, BlockKind.NoExtinguisher, "沒有拿得到的滅火器"); }
            }
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) { return Blocked(hull, BlockKind.Other, "走不到"); }
            var parts = HazardMap.Appraise(bot, hull.ID, stake.WorkSeconds, running, fireWork: true, out string block);
            if (block != null) { return Blocked(hull, BlockKind.Safety, block); }
            TallyOf(hull).Feasible++;
            return new Appraisal(Math.Max(0f, seconds), exact, Risk.Combine(parts), parts, 0f, 0f);
        }

        /// <summary>What blocked a bot (the tally's columns).</summary>
        private enum BlockKind { NoExtinguisher, Safety, Other }

        /// <summary>A blocked cell, counted in the hull's tally for this second.</summary>
        private static Appraisal Blocked(Hull hull, BlockKind kind, string why)
        {
            var t = TallyOf(hull);
            switch (kind)
            {
                case BlockKind.NoExtinguisher: t.NoExtinguisher++; break;
                case BlockKind.Safety: t.Safety++; break;
                default:
                    t.Other++;
                    t.FirstOther ??= why;
                    break;
            }
            return Appraisal.Blocked(why);
        }

        /// <summary>The hull's tally for this second (reset when the second changed).</summary>
        private static BlockTally TallyOf(Hull hull)
        {
            long second = (long)GameClock.Now;
            if (!tallies.TryGetValue(hull, out var t)) { tallies[hull] = t = new BlockTally(); }
            if (t.Second != second)
            {
                t.Second = second;
                t.NoExtinguisher = t.Safety = t.Other = t.Feasible = 0;
                t.FirstOther = null;
            }
            return t;
        }

        /// <summary>
        /// The board's block tally of this hull as the dead letter's reason ("沒有滅火器 2、火場安全 1"); null: nobody was blocked
        /// at the board's last solve within 10 s (nobody passed the free test); someone who could go: the board gave them more important work.
        /// </summary>
        private static string BlockedWhy(Hull hull)
        {
            if (!tallies.TryGetValue(hull, out var t) || (long)GameClock.Now - t.Second > TallyKeep) { return null; }
            if (t.Feasible > 0) { return $"能去的 {t.Feasible} 人在做更要緊的事"; }
            if (t.NoExtinguisher + t.Safety + t.Other == 0) { return null; }
            string why = "";
            if (t.NoExtinguisher > 0) { why = $"沒有滅火器 {t.NoExtinguisher}"; }
            if (t.Safety > 0) { why += (why.Length > 0 ? "、" : "") + $"火場安全 {t.Safety}"; }
            if (t.Other > 0) { why += (why.Length > 0 ? "、" : "") + $"{t.FirstOther} {t.Other}"; }
            return why;
        }

        /// <summary>The neutral cost in seconds: the appraisal's walk plus the fight's seconds (+infinity: blocked).</summary>
        private static float Cost(Character bot, WorkOffer offer)
        {
            var a = Appraise(bot, offer);
            return a.Feasible ? a.Seconds + offer.Stake.WorkSeconds : float.PositiveInfinity;
        }

        /// <summary>The bot holds an extinguisher with something in it.</summary>
        private static bool CarriesWorking(Character bot)
        {
            var item = bot?.Inventory?.FindItemByTag(Tags.FireExtinguisher, recursive: true);
            return item != null && item.Condition > 0f;
        }

        /// <summary>The bot's profile has fire-fighting and its condition holds now (no allocation).</summary>
        private static bool FireEntryHolds(Character bot)
        {
            if (Config.GetProfile(bot) is not Profile profile) { return false; }
            foreach (var entry in profile.Effective)
            {
                if (entry.Order == ExtinguishFires && WorldState.Holds(entry.When)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Presence: the actuator's run while the bot acts on it (current, or ranked at the team's priority) and for 5 s after
        /// the last time it did (a run vanilla holds at 0 parks and expires).
        /// </summary>
        private static bool PresentOnBoard(BoardLease lease)
        {
            if (lease?.Bot == null || Actuator.Of(lease) is not Actuator.ActRun run || run.Objective == null) { return false; }
            double now = GameClock.Now;
            if (actingAt.Count > 16)
            {
                actingGone.Clear();
                foreach (var l in actingAt.Keys) { if (!l.Live) { actingGone.Add(l); } }
                foreach (var l in actingGone) { actingAt.Remove(l); }
            }
            if (Executor.InCurrent(lease.Bot, run.Objective) || run.Objective.Priority >= Priority - 0.01f)
            {
                actingAt[lease] = now;
                return true;
            }
            if (!actingAt.TryGetValue(lease, out double at)) { actingAt[lease] = at = now; }
            return now - at < 5.0;
        }

        /// <summary>
        /// The grant's actuation: AIObjectiveFireTeam on the leased hull, labelled with the fire-fighting order; announced once per
        /// hand and fire. Null: the fire is out or the hull is gone (nothing to start).
        /// </summary>
        internal static Actuation Act(BoardLease lease)
        {
            var hull = Leases.HullOf(lease?.Key.Target ?? 0);
            if (lease?.Bot == null || hull == null || hull.FireSources.Count == 0) { return null; }
            Granted(lease, hull);
            return new Actuation
            {
                Label = ExtinguishFires,
                Make = MakeTeam,
                Measure = MeasureFire,
                StallAfter = StallSeconds,
                MinStep = StallStep,
                Done = FireOut,
                Abort = AbortFire,
                OnStop = StopFire,
            };
        }

        /// <summary>Make: the hand's objective on its hull.</summary>
        private static readonly Func<BoardLease, AIObjectiveManager, AIObjective> MakeTeam = (l, m) =>
            Leases.HullOf(l.Key.Target) is Hull h && h.FireSources.Count > 0 ? new AIObjectiveFireTeam(l.Bot, h, m) : null;

        /// <summary>Measure: minus the total fire width in the hull (higher = more done; NaN: the hull is gone).</summary>
        private static readonly Func<BoardLease, float> MeasureFire = l => Leases.HullOf(l.Key.Target) is Hull h ? -Width(h) : float.NaN;

        /// <summary>Done: no fire left in the hull.</summary>
        private static readonly Func<BoardLease, bool> FireOut = l => !(Leases.HullOf(l.Key.Target) is Hull h) || h.FireSources.Count == 0;

        /// <summary>Abort: FireSafety's escape, the room now being contained, or FireSafety's verdict lost (the reason).</summary>
        private static readonly Func<BoardLease, string> AbortFire = l =>
        {
            if (Leases.HullOf(l.Key.Target) is not Hull h || l.Bot == null) { return null; }
            if (FireSafety.Escaping(l.Bot))
            {
                leftFire++;
                return "退出火場（火場安全）";
            }
            if (FireSafety.Containing(h)) { return "打不贏，改關門圍堵"; }
            return FireSafety.Fightable(l.Bot, h, out string why) ? null : why ?? "火場不安全";
        };

        /// <summary>OnStop: an objective given up on the extinguisher fetch (no working extinguisher in hand, not for an enemy, a removed room or being outside) is remembered (Cooldowns.NoExtinguisher).</summary>
        private static readonly Action<BoardLease, AIObjective> StopFire = (l, o) =>
        {
            if (l?.Bot == null || o is not AIObjectiveFireTeam team || !team.Abandon || CarriesWorking(l.Bot)) { return; }
            // 2.22.8 review (fire-doors-4): an enemy in the room, the room gone, or the bot outside a hull (vanilla Act's own
            // abandon) is not a missing extinguisher; the lease key's default failure memory applies instead.
            if (team.AbandonedForOther || l.Bot.CurrentHull == null) { return; }
            noGearEnds++;
            FailMemory.Note(l.Bot, NoGearKey, EndCause.NoExtinguisher, GameClock.Now, "拿不到滅火器");
        };

        /// <summary>The total width of the hull's fires (px).</summary>
        private static float Width(Hull hull)
        {
            float width = 0f;
            foreach (var fs in hull.FireSources) { width += fs.Size.X; }
            return width;
        }

        /// <summary>A grant: counted, and said once per hand and fire on the incident's speech key (§9 fire.team.go / fire.team.more).</summary>
        private static void Granted(BoardLease lease, Hull hull)
        {
            int slot = Math.Max(0, lease.Key.Sub);
            granted++;
            if (slot == 1) { secondHands++; }
            else if (slot >= 2) { thirdHands++; }
            if (!announced.Add(hull.ID * MaxKeys + Math.Min(slot, MaxKeys - 1))) { return; }
            string room = Awareness.RoomName(hull);
            string speechKey = IncidentBook.SpeechKey(IncidentKind.Fire, hull.ID);
            string text = slot == 0
                ? Lines.Get("fire.team.go", "[room]著火了，我去滅火！", ("room", room))
                : Lines.Get("fire.team.more", "我也去[room]幫忙滅火。", ("room", room));
            Speech.Say(lease.Bot, Talk.Alert, Topic.Damage, text, slot == 0 ? "cwpfireteam.go" : "cwpfireteam.more", slot == 0 ? speechKey : speechKey + ":" + slot,
                lease.Offer.Stake, 10f, fresh: true);
        }

        /// <summary>The appraisal's and the grants' memory forgotten (round start).</summary>
        private static void ResetAppraise()
        {
            tallies.Clear();
            cellCache.Clear();
            cellSecond = -1;
            actingAt.Clear();
            actingGone.Clear();
            announced.Clear();
            granted = secondHands = thirdHands = leftFire = noGearEnds = 0;
        }
    }
}
