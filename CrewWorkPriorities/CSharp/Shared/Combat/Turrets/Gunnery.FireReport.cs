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
        /// <summary>A forecast that loses the ship must hold this long before it is called out.</summary>
        private const double LosingHold = 6.0;
        /// <summary>The players are told the way out at most this often (s).</summary>
        private const float AdviceGap = 60f;

        /// <summary>This round: rounds fired by us and at us, seconds under fire, of those with a gun manned (and with nobody at any gun although one reaches the attacker and there are hands: read from who really sits there), holes mended meanwhile, gunners called off for the leaks.</summary>
        private static int roundsOut, roundsIn, mendedUnderFire, calledOff;
        private static double secondsFire, secondsManned, secondsEmpty, stateAt = double.NegativeInfinity, losingSince = double.NaN;
        private static int mendedFrom;
        private static string stateKey = "";

        /// <summary>Gunners taken off a gun for the leaks under fire this round (0 but for a forecast that saves the ship).</summary>
        internal static int CalledOff => calledOff;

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
            losingSince = double.NaN;
            stateKey = "";
            if (Fixes.FightBack.On) { CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 攻防] {FireHold:0} 秒沒再挨打 → 回到平常的分配（砲位、損管各照原本的規則）", Color.LightGreen); }
        }

        /// <summary>After the posts are set: the state line when the split changes, and the call for the way out.</summary>
        private static void ReportFire(Submarine mainSub, double now)
        {
            if (!Balanced) { return; }
            bool losing = forecast.Outcome == FightOutcome.Lost;
            if (!losing) { losingSince = double.NaN; }
            else if (double.IsNaN(losingSince)) { losingSince = now; }
            int manned = posts.Count + facts.GunsFixed, runners = manned > 0 ? facts.Runners : 0, menders = Math.Max(0, facts.Hands - posts.Count - runners) + facts.MendersFixed;
            string key = $"{manned}|{runners}|{menders}|{forecast.Outcome}|{TurretsAble(now)}";
            if (now - stateAt >= (key == stateKey ? StateAgain : StateGap))
            {
                stateAt = now;
                stateKey = key;
                CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 攻防] 砲 {manned}{(facts.GunsFixed > 0 ? $"（玩家 {facts.GunsFixed}）" : "")}（送彈 {runners}）、補洞 {menders}" +
                    $"｜船殼每秒掉 {DamageControl.BrokenRate:0}、補 {DamageControl.MendedRate:0}（進水 {facts.Inflow:0}/s、泵 {facts.Pumped:0}/s）｜{AttackerWords(now)}｜預估 {ForecastWords()}", Color.Orange);
            }
            bool stuck = facts.GunsReach + facts.GunsFixed == 0 && DamageControl.BrokenRate > 0f;
            if ((losing && now - losingSince >= LosingHold) || stuck) { WayOut(mainSub, losing, now); }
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
            string fight = facts.GunsReach + facts.GunsFixed == 0 ? "打不到對方" : facts.Attack <= 0f ? "對方還剩多少不知道" : forecast.FightEnds >= FightRepair.FightMost ? $"{FightRepair.FightMost} 秒內打不停對方" : $"約 {forecast.FightEnds:0} 秒打停對方";
            return forecast.Outcome switch
            {
                FightOutcome.Afloat => $"{fight}，船撐得住",
                FightOutcome.Heavy => $"{fight}，船會過重一陣子但撐得住",
                _ => $"{fight}，船約 {forecast.Lasts:0} 秒後先撐不住",
            };
        }

        /// <summary>The planner's reason for the hands kept off the guns under fire.</summary>
        private static string BalanceWhy() => $"攻防：{ForecastWords()}";

        /// <summary>
        /// Said to everyone, early and with the way out: away from the attacker while the ship would go first, else to where our
        /// guns reach it. A helm nobody steers opens the range by itself (HelmWatch.OpenRange).
        /// </summary>
        private static void WayOut(Submarine mainSub, bool losing, double now)
        {
            if (AttackerPos(mainSub, now, out var enemy) is not Vector2 at) { return; }
            Vector2 away = mainSub.WorldPosition - at;
            if (away.LengthSquared() < 1f) { away = Vector2.UnitY; }
            bool steers = losing && HelmWatch.OpenRange(away, now);
            var speaker = Speech.Anyone(c => c == HelmsmanOrNull()) ?? Speech.Anyone();
            if (speaker == null) { return; }
            string text;
            if (losing)
            {
                text = steers
                    ? Lines.Get("fight.losing.helm", "這樣打下去船約 [sec] 秒後就撐不住了！我先把船往[dir]開遠，砲位和補洞都別停；真的守不住就準備棄船！", ("sec", $"{forecast.Lasts:0}"), ("dir", DirWords(away)))
                    : Lines.Get("fight.losing", "這樣打下去船約 [sec] 秒後就撐不住了！開船的人往[dir]拉開距離，砲位和補洞都別停；真的守不住就準備棄船！", ("sec", $"{forecast.Lasts:0}"), ("dir", DirWords(away)));
            }
            else
            {
                var spot = enemy == null ? null : FiringSpot.Best(enemy, guns, now);
                Vector2 to = spot is Vector2 best ? best - mainSub.WorldPosition : away;
                text = spot != null
                    ? Lines.Get("fight.spot", "我們的砲打不到它，它打得到我們！把船往[dir]開，那邊砲打得到它；不然就拉開距離。", ("dir", DirWords(to)))
                    : Lines.Get("fight.noreach", "我們的砲打不到它，它打得到我們！把船往[dir]開遠，或轉個方向讓砲對著它。", ("dir", DirWords(away)));
            }
            if (Speech.Say(speaker, Talk.Alert, Topic.Damage, text, "cwpfightout", AdviceGap, crew: true))
            {
                CrewWorkPriorities.Log.Key(LogArea.Combat, $"[CWP 攻防] {(losing ? $"預估船先撐不住（{ForecastWords()}，每秒掉 {DamageControl.BrokenRate:0}、補 {DamageControl.MendedRate:0}）" : "沒有砲打得到對方")} → 已告訴玩家往{Bearing(away)}方拉開{(steers ? "，沒人開船，自動駕駛先往那邊移" : "")}", Color.Red);
            }
        }

        private static Character HelmsmanOrNull() => HelmWatch.Helmsman;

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

        /// <summary>Round start.</summary>
        private static void ResetFireReport()
        {
            roundsOut = roundsIn = mendedUnderFire = calledOff = mendedFrom = 0;
            secondsFire = secondsManned = secondsEmpty = 0.0;
            stateAt = double.NegativeInfinity;
            losingSince = double.NaN;
            stateKey = "";
        }
    }
}
