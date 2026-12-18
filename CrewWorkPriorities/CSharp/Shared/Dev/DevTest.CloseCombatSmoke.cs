// 2.21.3 R1: the live check's group 近身協同 (S-CC 2-4, 6), on this round's loaded content and crew: smoke and edge checks,
// not the rules again. 2.22.2 M1: S-CC 1, 5 and 7 (melee kinds for the assist, flank posts, the assist's swing) went with
// the deleted moves.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同 in this round (S-CC): the stand-aside reason table complete; the real crew's front line and armour candidates
    /// with their reasons; a loaded Team2 human never crew and armed when it carries a weapon; the vanilla members the
    /// stand-aside latch patches and uses exist.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The live check's group "近身協同" (S-CC 2-4, 6).</summary>
        private static void CloseCombatSmoke()
        {
            CoordRulesCheck();
            CrewRolesCheck();
            Team2Check();
            CoordBindingCheck();
            MuzzleLaneCheck();
        }

        /// <summary>S-CC 2: every rule of the reason table has a text, a word of its own and an audit counter.</summary>
        private static void CoordRulesCheck()
        {
            var rules = CloseCombat.Rules;
            var missing = Enum.GetValues(typeof(CloseCombat.Rule)).Cast<CloseCombat.Rule>().Where(r => rules.All(x => x.Rule != r)).ToList();
            var empty = rules.Where(r => string.IsNullOrWhiteSpace(r.Text) || string.IsNullOrWhiteSpace(r.Word) || string.IsNullOrWhiteSpace(CloseCombat.CounterOf(r.Rule, "x"))).Select(r => r.Rule.ToString()).ToList();
            var twice = rules.GroupBy(r => r.Word).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check("近身協同（規則表）：每條規則都有中文說明、自己的字和稽核計數", missing.Count == 0 && empty.Count == 0 && twice.Count == 0,
                $"規則 {rules.Length}；沒列的 {(missing.Count == 0 ? "沒有" : string.Join("、", missing))}；空的 {(empty.Count == 0 ? "沒有" : string.Join("、", empty))}；重複的字 {(twice.Count == 0 ? "沒有" : string.Join("、", twice))}");
        }

        /// <summary>
        /// S-CC 3: the real crew's front line and armour candidates with reasons; no caregiver or fixer is front line unless
        /// ordered (or a test fighter) and never an armour candidate; the security aboard is named; without one the fallback
        /// names someone or says why not.
        /// </summary>
        private static void CrewRolesCheck()
        {
            var bots = Character.CharacterList.Where(Config.IsManagedBot).ToList();
            if (bots.Count == 0) { return; }
            var lines = new List<string>();
            var wrong = new List<string>();
            foreach (var c in bots)
            {
                bool front = CombatRoles.FrontLine(c, out string fw);
                bool armour = CombatRoles.ArmourCandidate(c, out string aw);
                lines.Add($"{c.Name}（{c.Info?.Job?.Name?.Value ?? "?"}）：前線 {(front ? "是" : "否")}・{fw}；換甲 {(armour ? "是" : "否")}・{aw}");
                bool light = CombatRoles.StaysLight(c);
                if (light && front && !CombatRoles.OrderedToFight(c)) { wrong.Add($"{c.Name} 是醫官／技師卻上前線"); }
                if (light && armour) { wrong.Add($"{c.Name} 是醫官／技師卻換甲"); }
            }
            var security = CombatRoles.SecurityPresent();
            int rank = CombatRoles.LowestArmRank();
            string fallback = security != null ? $"保安 {security.Name} 在船上" :
                rank == int.MaxValue ? "沒有保安，也沒有設定 <Arm> 的非醫官／技師 bot：沒有人頂上" :
                $"沒有保安，由 <Arm rank={rank}> 頂上：{string.Join("、", bots.Where(b => CombatRoles.FrontLine(b, out string w) && w.StartsWith("沒有保安")).Select(b => b.Name).DefaultIfEmpty("（不在船內或倒下）"))}";
            Check("近身協同（船員）：醫官／技師不上前線（除非命令）也不換甲；保安或頂上的人說得出來", wrong.Count == 0,
                wrong.Count > 0 ? string.Join("、", wrong) : fallback);
            // Review fix 2: the acting medic stays light only when it isn't security (the guard stood in when the medic was down).
            var acting = bots.Where(c => !c.IsMedic && !CombatRoles.IsFixer(c)).Select(c => (c, Light: CombatRoles.StaysLight(c, actingMedic: c), Guard: CombatRoles.IsSecurityJob(c))).ToList();
            var wrongActing = acting.Where(a => a.Light == a.Guard).Select(a => $"{a.c.Name}（{(a.Guard ? "保安代理醫官卻輕裝" : "非保安代理醫官卻上前線")}）").ToList();
            if (acting.Count > 0)
            {
                Check("近身協同（代理醫官）：保安當代理醫官仍上前線、照樣換甲；其他人當代理醫官就輕裝", wrongActing.Count == 0,
                    wrongActing.Count > 0 ? string.Join("、", wrongActing) : string.Join("、", acting.Select(a => $"{a.c.Name} {(a.Light ? "輕裝" : "照樣上")}")));
            }
            if (Listing) { foreach (var line in lines) { Log($"近身協同：{line}"); } }
        }

        /// <summary>S-CC 4: a loaded Team2 human (our crew Team1) is never crew, and inside our sub with a weapon it is an armed hostile.</summary>
        private static void Team2Check()
        {
            if (Submarine.MainSub?.TeamID != CharacterTeamType.Team1) { return; }
            var team2 = Character.CharacterList.Where(c => c.IsHuman && !c.Removed && !c.IsDead && c.TeamID == CharacterTeamType.Team2).ToList();
            if (team2.Count == 0) { return; }
            var wrong = new List<string>();
            foreach (var c in team2)
            {
                if (Sides.IsCrew(c)) { wrong.Add($"{c.Name} 被當成船員"); }
                bool carries = c.Inventory?.FindItem(i => (i.GetComponent<MeleeWeapon>()?.CombatPriority ?? 0f) > 0f || (i.GetComponent<RangedWeapon>()?.CombatPriority ?? 0f) > 0f, recursive: true) != null;
                if (carries && CombatRoles.Inside(c) && HomeScope.HostileHere(c) && !CombatRoles.ArmedHostile(c)) { wrong.Add($"{c.Name} 帶著武器卻不算有武器的敵人"); }
            }
            Check("近身協同（Team2）：Team2 的人不是船員；在船內帶武器就是有武器的敵人", wrong.Count == 0,
                wrong.Count > 0 ? string.Join("、", wrong) : $"{team2.Count} 人：{string.Join("、", team2.Take(5).Select(c => c.Name))}");
        }

        /// <summary>S-CC 6: the vanilla method the stand-aside latch patches and the members it reaches through the publicized game exist.</summary>
        private static void CoordBindingCheck()
        {
            var t = typeof(AIObjectiveCombat);
            var missing = new List<string>();
            if (HarmonyLib.AccessTools.Method(t, "Act", new[] { typeof(float) }) == null) { missing.Add("Act"); }
            foreach (var field in new[] { "isAimBlocked", "coolDownTimer", "retreatTarget", "retreatObjective", "initialMode", "findHullTimer", "standUpTimer", "allowCrouching" })
            {
                if (HarmonyLib.AccessTools.Field(t, field) == null) { missing.Add(field); }
            }
            Check("近身協同（綁定）：Act 和用到的原版成員都在", missing.Count == 0,
                missing.Count == 0 ? "都在" : $"找不到：{string.Join("、", missing)}");
        }
    }
}
