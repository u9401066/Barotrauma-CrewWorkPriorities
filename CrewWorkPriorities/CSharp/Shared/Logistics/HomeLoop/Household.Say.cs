// 2.23.0 K1 (SPEC-2.23.0 §1): the module (every 5 s while docked at home: the station's power, then the list's one docking
// line), the list for "!狀態" and cwp_home, and the docked summary's "要你決定" part.
// 2.26.2 (the owner, 12-24: the station has a manager, he should be the one who reports): the last part is what he says of the list, in at
// most three short sentences. Who he is: HomeScope.Manager. Without him, or while he is down or busy, all is said as before.
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The household list as it is said and shown.</summary>
    internal static partial class Household
    {
        /// <summary>The step runs this often while docked at home (s).</summary>
        private const double StepEvery = 5.0;
        /// <summary>When the next step is due.</summary>
        private static ref double nextStep => ref Mine.nextStep;
        /// <summary>The stay (<see cref="HomeLoop.StayNumber"/>) whose docking line was dealt with (0: none).</summary>
        private static ref int saidStay => ref Mine.saidStay;

        /// <summary>The module: the step in the per-bot hook.</summary>
        internal static Module Register()
        {
            RegisterRows();
            return new Module("家務清單")
            {
                Tick = (manager, bot) => Step(),
            };
        }

        /// <summary>The list is shown: &lt;HomeFixes household&gt;, CWP on.</summary>
        private static bool On => Fixes.HouseholdList.On && Config.Enabled;

        /// <summary>The list is said and shown (the docked summary leaves its rows to it).</summary>
        internal static bool Shown => On;

        /// <summary>Docked at our station, nothing dangerous going on: the time to talk about the household.</summary>
        internal static bool MayTalk => HomeLoop.Stay != HomeMode.Away && HomeLoop.Stay != HomeMode.Busy && !StationAlarm.On && !Speech.Policy.InCrisis;

        /// <summary>Every <see cref="StepEvery"/> s: the station's power, then the docking line once per stay.</summary>
        private static void Step()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, StepEvery)) { return; }
            try { StationPower.Step(now); }
            catch (System.Exception e) { ModLog.Error("StationPower.Step", e); }
            try { SayDocked(now); }
            catch (System.Exception e) { ModLog.Error("Household.Step", e); }
            try { SayLack(); }
            catch (System.Exception e) { ModLog.Error("Household.SayLack", e); }
            try { ManagerStep(now); }
            catch (System.Exception e) { ModLog.Error("Household.ManagerStep", e); }
        }

        /// <summary>
        /// Once per stay, when the home loop has settled: the whole list on the console and its most important item on the
        /// radio (the watch, else someone at home); 2.26.2: the station's manager reports in their place when there is one.
        /// </summary>
        private static void SayDocked(double now)
        {
            if (!On || HomeLoop.Mode != HomeMode.Docked || !MayTalk || saidStay == HomeLoop.StayNumber || !Harbor.Counted) { return; }
            saidStay = HomeLoop.StayNumber;
            var rows = Rows();
            if (rows.Count == 0) { return; }
            Log.Key(LogArea.Logistics, $"[CWP 母港] 家務清單：{string.Join("；", rows.Select(r => Line(r.Row)))}");
            string tip = Harbor.MarkTip(), his = Storage.Then(Bulletin(rows.Select(r => r.Row)), tip);
            // Docked again within the minute: his report still stands.
            bool again = now - hisAt < DockHold && HomeScope.Manager != null;
            if (again || ManagerSays(Talk.Report, Topic.Readiness, his, "cwphousedock", DockHold))
            {
                hisStay = saidStay;
                if (!again)
                {
                    hisAt = wordAt = now;
                    if (tip.Length > 0) { Harbor.TipTold(); }
                }
                if (rows.Any(r => r.Name == StockName && his.Contains(r.Row.Ask ?? r.Row.Brief))) { Harbor.LackTold(); }
                // Water may have taken the first sentence: then the lights going out are still to be called (StationPower.Step).
                if (rows.Any(r => r.Name == PowerName && (again || his.Contains(string.IsNullOrEmpty(r.Row.Brief) ? r.Row.Ask ?? "" : r.Row.Brief)))) { StationPower.Told(now); }
                return;
            }
            var top = rows.OrderByDescending(r => r.Row.Weight).First();
            var speaker = ShipWatch.Watcher ?? Speech.Anyone(c => HomeScope.IsAtHome(c));
            if (speaker == null) { return; }
            string text = Storage.Then(Lines.Get("house.dock", "到家了，最要緊的是：[item]。", ("item", SaidLine(top.Row))), tip);
            if (!Speech.Say(speaker, Talk.Report, Topic.Readiness, text, "cwphousedock", DockHold, crew: true)) { return; }
            if (top.Name == PowerName) { StationPower.Told(now); }
            if (top.Name == StockName) { Harbor.LackTold(); }
            if (tip.Length > 0) { Harbor.TipTold(); }
        }

        /// <summary>
        /// 2.27.0: what both sides lack, after the docking report only when something new is short or its answer changed: the manager, else the
        /// watch or somebody at home.
        /// </summary>
        private static void SayLack()
        {
            if (!On || HomeLoop.Mode != HomeMode.Docked || !MayTalk || saidStay != HomeLoop.StayNumber) { return; }
            string news = Harbor.LackNews();
            if (news.Length == 0) { return; }
            bool said = ManagerSays(Talk.Report, Topic.Readiness, news, "cwphouselack", LackHold) ||
                ((ShipWatch.Watcher ?? Speech.Anyone(c => HomeScope.IsAtHome(c))) is Character speaker && Speech.Say(speaker, Talk.Report, Topic.Readiness, news, "cwphouselack", LackHold, crew: true));
            if (said) { Harbor.LackTold(); }
        }

        /// <summary>News of what both sides lack come this far apart at least (s).</summary>
        private const float LackHold = 300f;

        /// <summary>"!狀態" and cwp_home: the list, one row a line, the most important first; "" away from home or switched off.</summary>
        internal static string Status()
        {
            if (!On || HomeLoop.Stay == HomeMode.Away) { return ""; }
            var rows = Rows();
            if (rows.Count == 0) { return Lines.Get("house.none", "家務清單：沒有要處理的。"); }
            var sb = new StringBuilder(Lines.Get("house.list", "家務清單："));
            int n = 0;
            foreach (var (_, row) in rows.OrderByDescending(r => r.Row.Weight)) { sb.Append($"\n{++n}. {SaidLine(row)}"); }
            return sb.ToString();
        }

        /// <summary>The docked summary's "要你決定" part: the rows only a player can answer (the stock and the empties say their own part there).</summary>
        internal static void AddDecisions(List<string> words)
        {
            if (!On) { return; }
            foreach (var (name, row) in Rows())
            {
                if (row.By == HouseBy.Player && name != EmptiesName && name != StockName) { words.Add(row.Text); }
            }
        }

        /// <summary>A row with who it waits for, for the console.</summary>
        private static string Line(in HouseRow row) => $"{row.Text}（{ByWords(row.By).Zh}）";

        /// <summary>A row with who it waits for, in the speech language (the radio, "!status").</summary>
        private static string SaidLine(in HouseRow row) => Lines.Get("house.line", "[row]（[by]）", ("row", row.Said ?? row.Text), ("by", ByWords(row.By).Said));

        /// <summary>Who a row waits for, in words.</summary>
        private static Worded ByWords(HouseBy by) => by switch
        {
            HouseBy.Crew => Worded.Line("house.by.crew", "船員在做"),
            HouseBy.Queued => Worded.Line("house.by.queued", "排隊"),
            HouseBy.Residents => Worded.Line("house.by.residents", "居民在做"),
            _ => Worded.Line("house.by.player", "要你決定"),
        };

        // ---------------------------------------------------------------- the station's manager (2.26.2)

        /// <summary>Standing this close to him (px, in the same room) is asking him; so again after this long at the earliest (s), and with nothing to ask for he looks again after a minute.</summary>
        private const float Beside = 250f;
        private const double BesideEvery = 600.0, LookAgain = 60.0;

        /// <summary>One docking report in this long (s).</summary>
        private const float DockHold = 60f;

        /// <summary>The stay whose docking report was his (0: none), when he gave it, and when he last reported at all.</summary>
        private static ref int hisStay => ref Mine.hisStay;
        private static ref double hisAt => ref Mine.hisAt;
        private static ref double wordAt => ref Mine.wordAt;
        /// <summary>Those who are down and he has called for.</summary>
        private static HashSet<Character> downSaid => Mine.downSaid;

        /// <summary>He speaks for the station this stay (he has reported, or will once the stay has settled; not when the sub leaves before that): the crew's own lines leave the station out.</summary>
        internal static bool HasVoice => On && HomeLoop.Stay != HomeMode.Away &&
            (hisStay == HomeLoop.StayNumber || (saidStay != HomeLoop.StayNumber && HomeLoop.Stay != HomeMode.Leaving && HomeScope.Manager != null));

        /// <summary>
        /// At most three short sentences from the rows: the most urgent trouble and who sees to it, what piles up and how far it is,
        /// what only a player can decide (2.27.0: as many of these as the three leave room for). "": nothing worth a word.
        /// </summary>
        internal static string Bulletin(IEnumerable<HouseRow> rows)
        {
            var list = rows.Where(r => r.Weight > HouseWeight.Hands).OrderByDescending(r => r.Weight).ToList();
            var trouble = list.FirstOrDefault(r => r.Weight > HouseWeight.Dirt && !string.IsNullOrEmpty(r.Brief));
            var pile = list.LastOrDefault(r => r.Weight <= HouseWeight.Dirt && !string.IsNullOrEmpty(r.Brief));
            var parts = new List<Worded> { trouble.Brief, pile.Brief };
            var asks = Worded.Join("；", "; ", list.Where(r => !string.IsNullOrEmpty(r.Ask)).Take(System.Math.Max(1, 3 - parts.Count(p => !p.IsEmpty))).Select(r => (Worded)r.Ask));
            if (!asks.IsEmpty) { parts.Add(Lines.Get("house.mgr.ask", "要麻煩你：[what]", ("what", asks.Said))); }
            var all = Worded.Join("。", ". ", parts);
            return all.IsEmpty ? "" : Lines.Get("house.mgr.word", "[news]。", ("news", all.Said));
        }

        /// <summary>
        /// He says it to everyone: over the radio when a player hears him there, else aloud to the one near him, else somebody of the
        /// crew who is in the station passes it on. False: no manager to say it, or nothing to say.
        /// </summary>
        internal static bool ManagerSays(Talk kind, Topic topic, string text, string id, float cooldown, Stake stake = default)
        {
            if (string.IsNullOrEmpty(text) || HomeScope.Manager is not Character he) { return false; }
            bool radio = Speech.OnRadio(he);
            if (radio || PlayerBeside(he) != null) { return Speech.Say(he, kind, topic, text, id, null, stake, cooldown, type: radio ? ChatMessageType.Radio : ChatMessageType.Default, crew: true); }
            var other = Speech.Anyone(eligible: HomeScope.InStation);
            return other != null && Speech.Say(other, kind, topic, Lines.Get("house.mgr.relay", "哨站管理員要我轉告：[text]", ("text", text)), id, null, stake, cooldown, crew: true);
        }

        /// <summary>"!狀態" while docked: he answers the player who asked, if that one hears him (the list with the numbers is in the written answer).</summary>
        internal static void Answer(Character player)
        {
            if (!On || HomeScope.Manager is not Character he) { return; }
            string text = Bulletin(Rows().Select(r => r.Row));
            if (text.Length == 0) { text = Lines.Get("house.mgr.fine", "哨站都好，沒有要你處理的。"); }
            if (Speech.Tell(he, player, Word.Other, Topic.Readiness, text, "cwphouseask", 0f)) { wordAt = GameClock.Now; }
        }

        /// <summary>With the household's step: somebody down in the station, at once; else, now and then, a player who stands beside him while something waits for a decision.</summary>
        private static void ManagerStep(double now)
        {
            downSaid.RemoveWhere(c => c.Removed || c.IsDead || !c.IsIncapacitated);
            if (!On || HomeScope.Manager is not Character he) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsIncapacitated || c.IsDead || c.Removed || downSaid.Contains(c) || !(Sides.IsCrew(c) || HomeScope.IsDweller(c)) || !HomeScope.InStation(c)
                    || !Patients.IsUrgent(c) || !Awareness.Known(Awareness.Kind.Patient, c)) { continue; }
                // Put under for an operation: not even once it is over and he still sleeps.
                if (Surgery.Operating(c)) { downSaid.Add(c); continue; }
                var helper = HandAt<AIObjectiveRescue>(o => o.Target == c);
                (string, string) who = ("name", c.Name), where = ("room", Awareness.RoomName(HomeScope.RoomOf(c)));
                string text = helper == null ? Lines.Get("house.mgr.down", "[name] 倒在[room]，快來人！", who, where)
                    : Lines.Get("house.mgr.helped", "[name] 倒在[room]，[helper] 去救了。", who, where, ("helper", helper.Name));
                if (ManagerSays(Talk.Alert, Topic.Rescue, text, $"cwphousedown{c.ID}", 60f, Speech.LifeWarning)) { downSaid.Add(c); }
            }
            if (HomeLoop.Stay != HomeMode.Docked || saidStay != HomeLoop.StayNumber || now - wordAt < BesideEvery || !MayTalk || PlayerBeside(he) is not Character player) { return; }
            wordAt = now - BesideEvery + LookAgain;
            var rows = Rows().Select(r => r.Row).ToList();
            if (rows.Exists(r => !string.IsNullOrEmpty(r.Ask)) && Speech.Tell(he, player, Word.Other, Topic.Readiness, Bulletin(rows), "cwphousebeside", 0f)) { wordAt = now; }
        }

        /// <summary>A player of the crew who stands beside him (null: nobody).</summary>
        private static Character PlayerBeside(Character he) => Character.CharacterList.FirstOrDefault(p => Players.Present(p) && Sides.IsCrew(p) && !p.IsIncapacitated
            && p.CurrentHull != null && p.CurrentHull == he.CurrentHull && Vector2.DistanceSquared(p.WorldPosition, he.WorldPosition) <= Beside * Beside);
    }
}
