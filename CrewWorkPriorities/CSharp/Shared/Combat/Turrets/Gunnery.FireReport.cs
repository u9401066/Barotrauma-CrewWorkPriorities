// 2.25.2 (package F): what the fight under fire looks like in F3 ("[CWP 攻防] …" when it changes, at most every few seconds), the
// round's numbers for the report ("攻防：…"), and the call to the players when the forecast says the ship goes before the attacker:
// the way out (away from it, or to where our guns reach it and few of its do: FiringSpot). Nobody's course is changed here; only
// the hold of a helm nobody steers moves (HelmWatch.OpenRange).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The report of a fight under fire and the call for the way out.</summary>
    internal static partial class Gunnery
    {
        /// <summary>The state line at most this often (s), and at least this often while under fire.</summary>
        private const double StateGap = 4.0, StateAgain = 15.0;
        /// <summary>A forecast that loses the ship, or an attacker none of our guns reaches, must hold this long before it is called out.</summary>
        private const double LosingHold = 6.0;
        /// <summary>The players are told the way out at most this often (s).</summary>
        private const float AdviceGap = 60f;

        /// <summary>This round: rounds fired by us and at us, seconds under fire, of those with a gun manned (and with nobody at any gun although one reaches the attacker and there are hands: read from who really sits there), holes mended meanwhile, gunners called off for the leaks.</summary>
        private static ref int roundsOut => ref Mine.roundsOut;
        private static ref int roundsIn => ref Mine.roundsIn;
        private static ref int mendedUnderFire => ref Mine.mendedUnderFire;
        private static ref int calledOff => ref Mine.calledOff;
        private static ref double secondsFire => ref Mine.secondsFire;
        private static ref double secondsManned => ref Mine.secondsManned;
        private static ref double secondsEmpty => ref Mine.secondsEmpty;
        private static ref double stateAt => ref Mine.stateAt;
        private static ref double losingSince => ref Mine.losingSince;
        /// <summary>Since when an attacker we see has been out of every gun's reach while it hits us (NaN: it isn't).</summary>
        private static ref double stuckSince => ref Mine.stuckSince;
        private static ref double wayOutAt => ref Mine.wayOutAt;
        private static ref int mendedFrom => ref Mine.mendedFrom;
        private static ref bool wayOutNamed => ref Mine.wayOutNamed;
        private static ref string stateKey => ref Mine.stateKey;

        /// <summary>Gunners taken off a gun for the leaks under fire this round (0 but for a forecast that saves the ship).</summary>
        internal static int CalledOff => calledOff;

        /// <summary>The crew is calling the way out, or has just done so: nobody asks the pilot for anything else (Partners.AskPilot).</summary>
        internal static bool CallingAway => !double.IsNaN(losingSince) || GameClock.Now - wayOutAt < AdviceGap;

        /// <summary>The way out was called a moment ago and the call named who is still outside: the pilot isn't told again (HelmWatch.TellPilot).</summary>
        internal static bool NamedOutside => wayOutNamed && GameClock.Now - wayOutAt < AdviceGap;

        /// <summary>One update's seconds of the fight.</summary>
        private static void CountFire(double dt, double now)
        {
            if (secondsFire == 0.0 || double.IsNaN(fireSince) || fireSince == now) { mendedFrom = DamageControl.HolesMended; }
            secondsFire += dt;
            if (guns.Any(g => g.Busy || Seated(g) != null)) { secondsManned += dt; }
            else if (Balanced && FightRepair.Floor(facts) > 0 && !callOff) { secondsEmpty += dt; }
        }

        /// <summary>The fire stopped: what was mended is counted, one line closes it.</summary>
        private static void EndFire()
        {
            mendedUnderFire += Math.Max(0, DamageControl.HolesMended - mendedFrom);
            losingSince = stuckSince = double.NaN;
            stateKey = "";
            if (Fixes.FightBack.On) { CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 攻防] {FireHold:0} 秒沒再挨打 → 回到平常的分配（砲位、損管各照原本的規則）", Color.LightGreen); }
        }

        /// <summary>After the posts are set: the state line when the split changes, and the call for the way out.</summary>
        private static void ReportFire(Submarine mainSub, double now)
        {
            if (!Balanced) { return; }
            // Silent: the holes are left, and nobody to get away from.
            bool losing = forecast.Outcome == FightOutcome.Lost && facts.Attacker != FightAttacker.Silent;
            if (!losing) { losingSince = double.NaN; }
            else if (double.IsNaN(losingSince)) { losingSince = now; }
            int manned = posts.Count + facts.GunsFixed, runners = manned > 0 ? facts.Runners : 0, menders = Math.Max(0, facts.Hands - posts.Count - runners) + facts.MendersFixed;
            string key = $"{manned}|{runners}|{menders}|{forecast.Outcome}|{TurretsAble(now)}";
            if (now - stateAt >= (key == stateKey ? StateAgain : StateGap))
            {
                stateAt = now;
                stateKey = key;
                CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 攻防] 砲 {manned}{FixedWords()}（送彈 {runners}）、其餘人手 {menders}" +
                    $"｜每秒新破的進水量 {DamageControl.BrokenRate:0}、補掉 {DamageControl.MendedRate:0}（30 秒平均）；{WaterWords()}｜{AttackerWords(now)}｜預估 {ForecastWords()}", Color.LightBlue);
            }
            // Docked, nobody can take her anywhere.
            if (WorldState.Docked) { return; }
            // B6 (2.26.0): only for an attacker somebody sees, and once it lasts. On 12-23 the call came in the first second of a
            // fight the guns won 1.5 s later, and its direction from another creature; an attacker nobody sees has the knock line.
            bool stuck = !losing && facts.GunsReach + facts.GunsFixed == 0 && facts.Attacker == FightAttacker.Known && DamageControl.BrokenRate > 0f;
            if (!stuck) { stuckSince = double.NaN; }
            else if (double.IsNaN(stuckSince)) { stuckSince = now; }
            if ((losing && now - losingSince >= LosingHold) || (stuck && now - stuckSince >= LosingHold)) { WayOut(mainSub, losing, now); }
        }

        /// <summary>Who holds the guns the balance doesn't move: "（玩家 1、有命令的 1）".</summary>
        private static string FixedWords()
        {
            int players = guns.Count(g => reachedAt.ContainsKey(g.Item) && PlayerAtGun(g) != null && Shoots(g)), ordered = Math.Max(0, facts.GunsFixed - players);
            players = facts.GunsFixed - ordered;
            return facts.GunsFixed == 0 ? "" : ordered == 0 ? $"（玩家 {players}）" : players == 0 ? $"（有命令的 {ordered}）" : $"（玩家 {players}、有命令的 {ordered}）";
        }

        /// <summary>The water in words: what the holes let in, full compartments, and the weight left or over.</summary>
        private static string WaterWords()
        {
            float flow = 0f, pump = 0f;
            int full = 0;
            foreach (var r in facts.Rooms ?? Array.Empty<FightRoom>())
            {
                flow += Math.Min(r.Flow, r.Space + r.Pump);
                if (r.Flow > 0f || r.Water > 0f) { pump += r.Pump; }
                if (!r.Tank && r.Water > 0f && r.Space <= 0.02f * (r.Water + r.Space)) { full++; }
            }
            string weight = facts.ToHeavy <= 0f ? $"、已過重 {-facts.ToHeavy:0}" : float.IsInfinity(facts.ToHeavy) ? "" : $"、再進 {facts.ToHeavy:0} 就過重";
            return $"洞 {facts.Holes}、進水 {flow:0}/s、那些艙的泵 {pump:0}/s{(full > 0 ? $"、淹滿 {full} 區" : "")}{weight}";
        }

        /// <summary>Why no gun of ours shoots back: none reaches it, or those that do have no power or no ammunition (null: only given up on for a moment, nothing to call).</summary>
        private static string WhyNoGun(double now, out string words)
        {
            words = "沒有砲打得到對方";
            var reach = Fighting(now).ToList();
            if (reach.Count == 0) { return "reach"; }
            bool dry = reach.Any(g => TurretAmmo.IsDry(g.Item)), dark = reach.Any(g => !TurretAmmo.IsDry(g.Item) && !FieldsOfFire.CanShoot(g) && g.Item.Condition > 0f);
            words = dark ? "打得到的砲沒電" : "打得到的砲沒彈藥";
            return dark ? "power" : dry ? "ammo" : null;
        }

        /// <summary>"敵船砲塔 5→3" and "怪物約 40 秒砲火".</summary>
        private static string AttackerWords(double now)
        {
            int most = TurretsMost(now), able = TurretsAble(now);
            string words = most > 0 ? $"敵船砲塔 {most}→{able}" : "";
            if (monsterWork > 0f) { words += $"{(words.Length > 0 ? "、" : "")}怪物還要約 {monsterWork:0} 砲秒"; }
            return words.Length > 0 ? words : "看不到是誰在打";
        }

        /// <summary>The forecast in words: who goes first.</summary>
        private static string ForecastWords()
        {
            string fight = facts.Attacker == FightAttacker.Silent ? "對方停火了" : facts.GunsReach + facts.GunsFixed == 0 ? "沒有砲能還擊" : facts.Attacker == FightAttacker.Unknown ? "對方還剩多少不知道" : forecast.FightEnds >= FightRepair.FightMost ? $"{FightRepair.FightMost} 秒內打不停對方" : $"約 {forecast.FightEnds:0} 秒打停對方";
            return forecast.Outcome switch
            {
                FightOutcome.Afloat => $"{fight}，船撐得住",
                FightOutcome.Heavy => $"{fight}，船會過重或淹掉一區，但撐得住",
                _ => $"{fight}，船約 {forecast.Lasts:0} 秒後先撐不住",
            };
        }

        /// <summary>The planner's reason for the hands kept off the guns under fire.</summary>
        private static string BalanceWhy() => $"攻防：{ForecastWords()}";

        /// <summary>
        /// Said to everyone, early and with the way out: away from the attacker while the ship would go first or our guns can't shoot,
        /// else to where they reach it. Whoever is out in the water is named: they come in first. A helm nobody steers opens the
        /// range by itself (HelmWatch.OpenRange), never with someone outside.
        /// </summary>
        private static void WayOut(Submarine mainSub, bool losing, double now)
        {
            if (AttackerPos(mainSub, now, out var enemy) is not Vector2 at) { return; }
            string why = losing ? "losing" : WhyNoGun(now, out _);
            if (why == null) { return; }
            Vector2 away = mainSub.WorldPosition - at;
            if (away.LengthSquared() < 1f) { away = Vector2.UnitY; }
            Vector2? spot = null;
            // The rating takes a few updates (FiringSpot): the call waits for it.
            if (why == "reach" && enemy != null && !FiringSpot.Ask(enemy, guns, now, out spot)) { return; }
            // Every update, not only when it is called out: the hold is moved on once she is near it.
            bool steers = losing && HelmWatch.OpenRange(away, now);
            var speaker = Speech.Anyone(c => c == HelmWatch.Helmsman) ?? Speech.Anyone();
            if (speaker == null) { return; }
            Vector2 to = spot is Vector2 best ? best - mainSub.WorldPosition : away;
            (string, string) sec = ("sec", $"{forecast.Lasts:0}"), dir = ("dir", DirWords(to));
            string text = steers
                ? Lines.Get("fight.losing.helm", "這樣打下去船約 [sec] 秒後就撐不住了！我先把船往[dir]開遠，砲位和補洞都別停；真的守不住就準備棄船！", sec, dir)
                : why switch
                {
                    "losing" => Lines.Get("fight.losing", "這樣打下去船約 [sec] 秒後就撐不住了！開船的人往[dir]拉開距離，砲位和補洞都別停；真的守不住就準備棄船！", sec, dir),
                    "power" => Lines.Get("fight.nopower", "打得到它的砲都沒電了！把船往[dir]拉開距離，電一恢復就還擊。", dir),
                    "ammo" => Lines.Get("fight.noammo", "打得到它的砲都沒彈藥了，船上也沒有備彈！把船往[dir]拉開距離。", dir),
                    _ => spot != null
                        ? Lines.Get("fight.spot", "我們的砲打不到它，它打得到我們！把船往[dir]開，那邊砲打得到它；不然就拉開距離。", dir)
                        : Lines.Get("fight.noreach", "我們的砲打不到它，它打得到我們！把船往[dir]開遠，或轉個方向讓砲對著它。", dir),
                };
            string outside = HelmWatch.OutsideNames(mainSub);
            if (outside.Length > 0) { text = Worded.Join("", " ", new Worded[] { text, Lines.Get("fight.outside", "[list]還在船外，先接他們回來再走！", ("list", outside)) }).Said; }
            if (Speech.Say(speaker, Talk.Alert, Topic.Damage, text, "cwpfightout", AdviceGap, crew: true))
            {
                (wayOutAt, wayOutNamed) = (now, outside.Length > 0);
                string cause = losing ? $"預估船先撐不住（{ForecastWords()}，每秒新破的進水量 {DamageControl.BrokenRate:0}、補掉 {DamageControl.MendedRate:0}）" : WhyWords(now);
                CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 攻防] {cause} → 已告訴玩家往{Bearing(to)}方開{(steers ? "，沒人開船，自動駕駛先往那邊移" : "")}{(outside.Length > 0 ? "，並提醒還有人在船外" : "")}", Color.Red);
            }
        }

        private static string WhyWords(double now)
        {
            WhyNoGun(now, out string words);
            return words;
        }

        /// <summary>Where the attacker is: the nearest enemy vessel that shot or carries able turrets, else the lead threat; null: nobody knows.</summary>
        private static Vector2? AttackerPos(Submarine mainSub, double now, out Submarine vessel)
        {
            vessel = null;
            float best = float.MaxValue;
            foreach (var pair in enemyTurrets)
            {
                if (now - pair.Value.At > 3.0 || pair.Value.Most == 0 || Submarine.Loaded.FirstOrDefault(s => s.ID == pair.Key) is not Submarine sub) { continue; }
                float gap = Gap(sub, mainSub);
                if (gap < best) { (best, vessel) = (gap, sub); }
            }
            return vessel != null ? vessel.WorldPosition : lead != null ? leadPos : (Vector2?)null;
        }

        /// <summary>A direction in the speech language ("右上方" / "up and to the right").</summary>
        private static string DirWords(Vector2 v) => BearingIndex(v) switch
        {
            0 => Lines.Get("fight.dir.right", "右方"),
            1 => Lines.Get("fight.dir.upright", "右上方"),
            2 => Lines.Get("fight.dir.up", "上方"),
            3 => Lines.Get("fight.dir.upleft", "左上方"),
            4 => Lines.Get("fight.dir.left", "左方"),
            5 => Lines.Get("fight.dir.downleft", "左下方"),
            6 => Lines.Get("fight.dir.down", "下方"),
            _ => Lines.Get("fight.dir.downright", "右下方"),
        };

        /// <summary>The round line ("" when nobody shot at us): seconds under fire, with a gun manned, rounds, holes, call-offs.</summary>
        internal static string FightRoundLine()
        {
            if (secondsFire < 1.0) { return ""; }
            int mended = mendedUnderFire + (underFire ? Math.Max(0, DamageControl.HolesMended - mendedFrom) : 0);
            return $"攻防：挨打 {secondsFire:0} 秒，其中有人在砲位 {secondsManned:0} 秒{(secondsEmpty >= 1.0 ? $"、該有人卻沒人 {secondsEmpty:0} 秒" : "")}；我方 {roundsOut} 發、敵船 {roundsIn} 發；挨打時補好 {mended} 個洞；為搶修撤下砲手 {calledOff} 人次";
        }
    }
}
