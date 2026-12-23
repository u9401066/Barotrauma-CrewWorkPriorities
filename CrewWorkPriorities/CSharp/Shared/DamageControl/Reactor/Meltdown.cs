using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 熔毀撤離 (meltdown). Vanilla melts a reactor down once its meltdown timer reaches its delay: the timer runs while the
    /// temperature is above the allowed range and only falls 1/s once it is back in it, and the blast (reactor.xml: 750 px,
    /// explosion damage and burns 500, walls 300) kills everyone near it. Vanilla bots keep working next to it, and 2.18.0's
    /// "stay at the controls with a meltdown under 20 s away" kept the hand there 4 s before the blast and sent another into
    /// a reactor room ablaze (live run 127: both died). Now the reactor's hand goes to (or stays at) the controls only while
    /// that still cools it into its range in time, as vanilla runs them for it (<see cref="HandCoolSeconds"/>,
    /// <see cref="Prevents"/>) and, in the flames, it holds out for that and the way out (FireSafety). Every other managed
    /// bot within the blast (plus <see cref="Settings.Margin"/>) leaves it in time for the walk out, at once when nothing
    /// can save it any more (<see cref="AIObjectiveLeaveBlast"/>), and stays out until it has blown or the timer falls; one
    /// says so on the radio, which is all the players get.
    /// </summary>
    internal static partial class Meltdown
    {
        internal static Module Register() => new Module("熔毀撤離") { Tick = Tick, Reset = Reset, Sections = new[] { new SettingsSection("Meltdown", Settings.Load) } };

        /// <summary>Above player orders (60-70) and the hold out of a fire (80), below the way out of the flames (95) and vanilla's fleeing (100).</summary>
        internal const float EscapePriority = 94f;
        private const double UpdateInterval = 0.5;
        /// <summary>A hand just picked counts as on its way this long before it has to be at the controls or going there (vanilla re-ranks once a second).</summary>
        private const double Grace = 5.0;

        /// <summary>One reactor's run-up to a meltdown, from the timer running until it blows or falls again.</summary>
        private sealed class Run
        {
            public double Since, At;
            public float Left;
            /// <summary>
            /// Can't be saved any more: nobody could cool it in time (kept until it ends), or the controls do nothing
            /// (<see cref="ByStall"/>: until something brings the fission or the temperature down again).
            /// </summary>
            public bool Doomed, ByStall;
            /// <summary>Who or what is saving it right now ("" nobody, null not looked at yet).</summary>
            public string Plan;
            /// <summary>Since when nobody has been saving it (NaN: someone is).</summary>
            public double NobodySince = double.NaN;
            /// <summary>The one saving it: the only one in the blast who stays past the walk out (<see cref="MustLeave"/>).</summary>
            public Character Saver;
            public bool Warned;
            /// <summary>2.25.1: the players who heard the warning while they were in the blast; one who comes near later hears it too.</summary>
            public readonly HashSet<Character> Heard = new HashSet<Character>();
            public readonly StallWatch Stall = new StallWatch();
            public readonly List<string> Evacuated = new List<string>();
        }

        private static Dictionary<Item, Run> runs => Mine.runs;
        private static Dictionary<Character, AIObjectiveLeaveBlast> escapes => Mine.escapes;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int evacuations => ref Mine.evacuations;
        private static ref int warnings => ref Mine.warnings;
        private static ref int doomed => ref Mine.doomed;
        private static ref int trappedStarts => ref Mine.trappedStarts;
        /// <summary>Nobody saving it this long: bots trapped behind the fire leave (the reactor's hand and the fire team after <see cref="HandHold"/>).</summary>
        private const double TrappedHold = 3.0, HandHold = 8.0;

        /// <summary>For the test harness: bots sent out of a blast, run-ups found past saving, and early starts from behind the fire, this round.</summary>
        internal static int Evacuations => evacuations;
        internal static int DoomedCount => doomed;
        internal static int TrappedStarts => trappedStarts;

        public static void Reset()
        {
            runs.Clear();
            escapes.Clear();
            blasts.Clear();
            trapped.Clear();
            burns.Clear();
            nextUpdate = 0.0;
            evacuations = warnings = doomed = trappedStarts = 0;
        }

        /// <summary>This reactor is running up to a meltdown the crew knows about (the leave-the-blast job holds until it isn't).</summary>
        internal static bool Running(Item reactor) => reactor != null && runs.ContainsKey(reactor);

        /// <summary>Can't be saved any more (<see cref="Run.Doomed"/>): the hand doesn't go.</summary>
        internal static bool Doomed(Item reactor) => On && reactor != null && runs.TryGetValue(reactor, out var run) && run.Doomed;

        /// <summary>The bot is leaving a blast, or waiting out of it.</summary>
        internal static bool Evacuating(Character c) => c != null && escapes.ContainsKey(c);

        /// <summary>For the test harness: how the bot is getting out of the blast (None: not leaving one).</summary>
        internal static WayKind WayOf(Character c) => c != null && escapes.TryGetValue(c, out var escape) ? escape.Kind : WayKind.None;

        /// <summary>
        /// The bot is on its way out of a blast, or waits out of its reach: vanilla's finding safety waits (it would stop in
        /// the first safe room, often inside the blast, or take the bot back into it from a spot it calls unsafe).
        /// </summary>
        internal static bool Guiding(Character c) => c != null && escapes.TryGetValue(c, out var escape) && (!escape.Holding || escape.KeepsOut);

        /// <summary>The automatic control won't cool this reactor in time for its meltdown: it needs a hand at the controls.</summary>
        internal static bool AutoTooSlow(Reactor reactor)
        {
            if (!On || reactor == null) { return false; }
            float left = DamageControl.MeltdownSeconds(reactor);
            return !float.IsPositiveInfinity(left) && !Prevents(left, CoolSeconds(reactor, manual: false));
        }

        /// <summary>
        /// The reactor's hand may go to controls clear of the flames: no meltdown coming, or it gets there and cools the
        /// reactor in time, as vanilla runs the controls for it (<see cref="HandCoolSeconds"/>: by hand, or the automatic
        /// control its skill speeds up).
        /// </summary>
        internal static bool HandMayRun(Character hand, Reactor reactor)
        {
            if (!On || reactor == null) { return true; }
            float left = DamageControl.MeltdownSeconds(reactor);
            if (float.IsPositiveInfinity(left)) { return true; }
            return !Doomed(reactor.Item) && Prevents(left, ReachSeconds(hand, reactor.Item) + HandCoolSeconds(reactor, hand));
        }

        /// <summary>
        /// The hand can save it: <see cref="HandMayRun"/>, or with the controls in the flames it really goes for them
        /// (FireSafety.WouldGo: to stay, or to touch them once while it hasn't yet and isn't fresh from the flames). Live run
        /// 128: a hand that had touched already (priority 0 for the reactor) was named as saving it.
        /// </summary>
        private static bool HandSaves(Character hand, Reactor reactor) =>
            FireSafety.On && !FireSafety.Clear(reactor.Item) ? FireSafety.WouldGo(hand, reactor) : HandMayRun(hand, reactor) && FireSafety.WayToControls(hand, reactor);

        private static Character AtControls(Item item) => Character.CharacterList.FirstOrDefault(c => !c.IsDead && !c.IsIncapacitated && c.SelectedItem == item);

        /// <summary>Running the reactor is what the bot does now: at its controls for that, or on its way.</summary>
        private static bool Operating(Character c, Item item) =>
            c?.AIController is HumanAIController ai && ai.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem op && op.Component?.Item == item;

        private static void Update()
        {
            double now = GameClock.Now;
            if (!Cadence.DueNow(ref nextUpdate, now, UpdateInterval)) { return; }
            foreach (var reactor in ShipFacts.Reactors) { Watch(reactor, now); }
            foreach (var gone in runs.Keys.Where(i => !ShipFacts.Reactors.Any(r => r.Item == i)).ToList()) { End(gone, "不在船上了"); }
            MapTraps();
        }

        /// <summary>Once every half second for each reactor: how long it has left, and who (if anyone) is saving it.</summary>
        private static void Watch(Reactor reactor, double now)
        {
            var item = reactor.Item;
            float left = On ? DamageControl.MeltdownSeconds(reactor) : float.PositiveInfinity;
            // reactor.xml: no blast without fuel. The panel and its siren tell the crew; nobody looking, nobody knows. Once
            // known it holds until the temperature is back in range: switched off, it no longer counts as overheating
            // (Awareness) while its timer still runs (2.18.0 review: the evacuation ended a few seconds before the blast).
            if (float.IsPositiveInfinity(left) || Fuel(reactor) <= 1f || (!runs.ContainsKey(item) && !Awareness.Known(Awareness.Kind.Overheat, item)))
            {
                if (runs.ContainsKey(item)) { End(item, item.Condition <= 0f ? "爆炸了" : float.IsPositiveInfinity(left) ? "溫度回到範圍內，熔毀計時往回降" : "沒有危險了"); }
                return;
            }
            if (!runs.TryGetValue(item, out var run)) { runs[item] = run = new Run { Since = now }; }
            run.Left = left;
            run.At = now;
            Progress(run, reactor, now);
            float best = CoolSeconds(reactor, manual: true), self = CoolSeconds(reactor, manual: false);
            var hand = DamageControl.ReactorHand(item);
            var user = AtControls(item);
            // A hand leaving the blast (PickHand's last resort) or busy with something else isn't saving it (2.18.0 review).
            var saver = run.Stall.Stalled ? null
                : hand != null && !Evacuating(hand) && (hand.SelectedItem == item || Operating(hand, item) || DamageControl.HandSeconds(item) < Grace) && HandSaves(hand, reactor) ? hand
                : user != null && user != hand && Prevents(left, best) ? user : null;
            string plan = run.Stall.Stalled ? ""
                : !reactor.PowerOn && Prevents(left, self) ? "關機自己降溫"
                : reactor.AutoTemp && Prevents(left, self) ? "自動控溫"
                : saver?.Name ?? "";
            if (!run.Doomed && (run.Stall.Stalled || !Prevents(left, best)))
            {
                run.Doomed = true;
                run.ByStall = Prevents(left, best);
                doomed++;
                string why = run.ByStall ? "控制台操作後分裂率和溫度都降不下來" : $"就算有人在控制台手動，也要約 {best:0} 秒才降回範圍";
                Log.Line($"[CWP 熔毀] {item.Name}@{Storage.HullName(item.CurrentHull)} 約 {left:0} 秒後熔毀，救不回來（{why}）→ 爆炸範圍 {BlastRange(item.Prefab):0}px（加 {Settings.Margin:0}）內的人撤離", Color.Orange);
            }
            if (run.Doomed)
            {
                plan = "";
                saver = null;
            }
            run.Saver = saver;
            if (plan.Length > 0) { run.NobodySince = double.NaN; }
            else if (double.IsNaN(run.NobodySince)) { run.NobodySince = now; }
            if (plan != run.Plan)
            {
                bool byPerson = saver != null && plan == saver.Name;
                Log.Line(plan.Length > 0
                    ? PlanLine(item.Name, left, plan, byPerson, byPerson ? best : self, byPerson ? null : saver?.Name, saver != null && (saver.SelectedItem == item || Operating(saver, item)))
                    : $"[CWP 熔毀] {item.Name} 約 {left:0} 秒後熔毀，現在沒人能安全地救（接手人 {hand?.Name ?? "無"}{(hand != null && Evacuating(hand) ? "，正在撤離" : "")}）→ 範圍內的人照走出去要的時間撤離", Color.Orange);
                run.Plan = plan;
            }
            // The players near it only get the warning.
            var near = Character.CharacterList.Where(c => Players.Present(c) && Sides.IsCrew(c) && !run.Heard.Contains(c) && Threatened(c, item, run)).ToList();
            if (near.Count == 0) { return; }
            if (run.Warned) { WarnLate(item, near); } else { Warn(item, run, Speech.Anyone()); }
            run.Heard.UnionWith(near);
        }

        /// <summary>
        /// The plan line: a person saving it (its manual time, everyone else leaves in time), or the automatic control or the
        /// shutdown doing it (its own time, no one needed; whoever is at the controls is only beside it). Live run 128 (hot
        /// save) named the one at the controls as the saver while the automatic control saved it. The hand still on its way
        /// (<paramref name="atControls"/> false) is said to be on its way, not at the controls. Checked by cwp:selftest.
        /// </summary>
        internal static string PlanLine(string item, float left, string plan, bool byPerson, float seconds, string beside, bool atControls = true) => byPerson
            ? $"[CWP 熔毀] {item} 約 {left:0} 秒後熔毀 → {plan} 來得及降回範圍（手動約 {seconds:0} 秒）；範圍內除了 {plan}，其他人照走出去要的時間撤離（降回範圍就不用）"
            : $"[CWP 熔毀] {item} 約 {left:0} 秒後熔毀 → {plan}來得及降回範圍（約 {seconds:0} 秒，不用人操作）；{(string.IsNullOrEmpty(beside) ? "" : $"{beside} {(atControls ? "在控制台前" : "正在去控制台")}（不用撤離）、")}範圍內其他人照走出去要的時間撤離（降回範圍就不用）";

        /// <summary>
        /// Who runs the reactor now (<see cref="StallWatch"/>): a bot operating it (with the automatic control on or off),
        /// else the automatic control; a player at the controls is left to it. A run-up doomed only by that is open again
        /// once the fission rate or the temperature comes down.
        /// </summary>
        private static void Progress(Run run, Reactor reactor, double now)
        {
            var item = reactor.Item;
            var user = AtControls(item);
            object runner = user != null && user.IsPlayer ? null
                : user != null && Operating(user, item) ? (object)(user, reactor.AutoTemp)
                : reactor.AutoTemp ? "auto" : null;
            if (!run.Stall.Observe(runner, reactor.FissionRate, reactor.Temperature, now)) { return; }
            var stall = run.Stall;
            string who = runner is ValueTuple<Character, bool> bot ? $"{bot.Item1.Name}{(bot.Item2 ? "（自動控溫）" : "")}" : "自動控溫";
            Log.Line($"[CWP 熔毀] {item.Name}：{who} {stall.Span:0} 秒，分裂率 {stall.FromFission:0}→{reactor.FissionRate:0}、溫度 {stall.FromTemperature:0}→{reactor.Temperature:0}，" +
                (stall.Stalled ? "降不下來" : "又降下來了" + (run.Doomed && run.ByStall ? " → 重新評估能不能救" : "")), Color.Orange);
            if (!stall.Stalled && run.Doomed && run.ByStall)
            {
                run.Doomed = run.ByStall = false;
                run.Plan = null;
            }
        }

        /// <summary>
        /// Within the blast and its margin, and has to start out now (<see cref="MustLeave"/>), or (<paramref name="trapped"/>)
        /// every way out of the blast from its room leads through fire (<see cref="Trapped(Hull)"/>) while nothing has been
        /// saving it for a while (<see cref="TrappedStart"/>): out while the way is still passable. Live run 128: three bots
        /// waited below the burning reactor room until 16 s before the blast, when crossing it cost the most.
        /// </summary>
        private static bool Threatened(Character c, Item item, Run run, out bool trapped)
        {
            trapped = false;
            if (c.CurrentHull == null || c.Submarine != item.Submarine) { return false; }
            float reach = BlastRange(item.Prefab) + Settings.Margin;
            float d = Vector2.Distance(c.WorldPosition, item.WorldPosition);
            float left = run.Left - (float)(GameClock.Now - run.At);
            if (d >= reach) { return false; }
            if (MustLeave(left, WalkOut(c, d, reach), Settings.Lead, run.Doomed, saver: c == run.Saver)) { return true; }
            if (!Trapped(c.CurrentHull)) { return false; }
            trapped = TrappedStart(run.Plan == "", double.IsNaN(run.NobodySince) ? 0.0 : GameClock.Now - run.NobodySince,
                c == DamageControl.ReactorHand(item) || FireFighting.IsAssigned(c));
            return trapped;
        }

        /// <summary>
        /// A bot trapped behind the fire leaves early once nobody has been saving the reactor for <see cref="TrappedHold"/> s
        /// (one look with nobody isn't enough: the hand's verdict waits a moment before it goes, and no hand is picked yet at
        /// first); the reactor's hand and the fire team only after <see cref="HandHold"/> s (review: one empty look sent them
        /// off for good and a reactor that could be saved blew). A reactor past saving sends everyone anyway (MustLeave).
        /// Checked by cwp:selftest.
        /// </summary>
        internal static bool TrappedStart(bool nobody, double nobodyFor, bool handOrFireTeam) =>
            nobody && nobodyFor >= (handOrFireTeam ? HandHold : TrappedHold);

        private static bool Threatened(Character c, Item item, Run run) => Threatened(c, item, run, out _);

        /// <summary>Per bot: a managed bot within the blast goes once it has to (<see cref="Threatened"/>).</summary>
        private static void Tick(AIObjectiveManager manager, Character c)
        {
            Update();
            if (escapes.TryGetValue(c, out var escape) && (escape.IsCompleted || escape.Abandon || !manager.Objectives.Contains(escape))) { escapes.Remove(c); }
            if (!On || runs.Count == 0 || escapes.ContainsKey(c) || !Config.IsManagedBot(c) || c.IsIncapacitated) { return; }
            foreach (var pair in runs)
            {
                if (!Threatened(c, pair.Key, pair.Value, out bool trapped)) { continue; }
                Start(c, manager, pair.Key, pair.Value, trapped);
                return;
            }
        }

        private static void Start(Character c, AIObjectiveManager manager, Item item, Run run, bool trapped)
        {
            var escape = new AIObjectiveLeaveBlast(c, manager, item);
            // V1 reflex: leave the blast radius (self-safety, 2.22.10 C0 tag)
            manager.AddObjective(escape);
            escapes[c] = escape;
            evacuations++;
            if (trapped) { trappedStarts++; }
            run.Evacuated.Add(c.Name);
            float left = run.Left - (float)(GameClock.Now - run.At);
            Log.Line($"[CWP 熔毀] {c.Name} 在 {item.Name} 的爆炸範圍內（{Vector2.Distance(c.WorldPosition, item.WorldPosition):0}px，{Storage.HullName(c.CurrentHull)}），約 {left:0} 秒後熔毀 → 撤離{(trapped ? "（出口要穿過火，趁還過得去先走）" : "")}", Color.Orange);
            if (!run.Warned) { Warn(item, run, c); }
        }

        /// <summary>Once per run-up, on the radio: everyone near it hears it, the players too.</summary>
        private static void Warn(Item item, Run run, Character speaker)
        {
            run.Warned = true;
            warnings++;
            string room = Storage.HullName(item.CurrentHull);
            Speech.Say(speaker, Talk.Alert, Topic.Damage, $"反應爐要爆了，離開{room}一帶！", $"cwpmeltdown{item.ID}", $"meltdown:{item.ID}", Speech.LifeWarning,
                120f, crew: true, fresh: true);
        }

        /// <summary>2.25.1: players who came into the blast after the warning: said again, to them by name.</summary>
        private static void WarnLate(Item item, List<Character> players) =>
            Speech.Say(Speech.Anyone(), Talk.Alert, Topic.Damage, Lines.Get("meltdown.late", "[list]，反應爐要爆了，別靠近[room]！", ("list", Party.Names(players)), ("room", Storage.HullName(item.CurrentHull))),
                $"cwpmeltdown{item.ID}:{players[0].ID}", null, Speech.LifeWarning, 60f, fresh: true);

        private static void End(Item item, string why)
        {
            if (!runs.TryGetValue(item, out var run)) { return; }
            runs.Remove(item);
            if (run.Evacuated.Count > 0 || run.Doomed)
            {
                Log.Line($"[CWP 熔毀] {item.Name}：{why} → 撤離結束（撤離過：{(run.Evacuated.Count > 0 ? string.Join("、", run.Evacuated) : "沒有")}）", Color.LightGreen);
            }
        }

        /// <summary>For cwp_status.</summary>
        internal static string Summary() =>
            !Settings.Enabled ? "熔毀撤離：關閉" :
            $"熔毀撤離：救不回來 {doomed} 次、撤離 {evacuations} 人次（困在火後先走 {trappedStarts}）、警告 {warnings} 次｜撤離中 {escapes.Count} 人" +
            (runs.Count == 0 ? "" : "｜" + string.Join("、", runs.Select(p => $"{p.Key.Name} 約 {p.Value.Left:0} 秒（{(p.Value.Doomed ? "救不回來" : !string.IsNullOrEmpty(p.Value.Plan) ? p.Value.Plan : "沒人能安全地救")}）")));
    }
}
