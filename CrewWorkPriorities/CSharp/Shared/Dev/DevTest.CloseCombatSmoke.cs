// 2.21.3 R1: the live check's group 近身協同 (S-CC 1-6), on this round's loaded content, crew and sub: smoke and edge checks,
// not the rules again.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近身協同 in this round (S-CC): every loaded melee weapon classified for an assist; the coordination's reason table
    /// complete; the real crew's front line and armour candidates with their reasons; a loaded Team2 human never crew and
    /// armed when it carries a weapon; flank posts on the real sub keep out of the enemy's room, off ladders, out of wet or
    /// burning rooms and never opposite another shooter; the vanilla members the coordination patches and uses exist.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The live check's group "近身協同" (S-CC 1-6).</summary>
        private static void CloseCombatSmoke()
        {
            MeleeKindsCheck();
            CoordRulesCheck();
            CrewRolesCheck();
            Team2Check();
            FlankPostsCheck();
            CoordBindingCheck();
        }

        /// <summary>S-CC 1: every loaded prefab with a MeleeWeapon is classified for an assist (usable, within 3 m only, or why not); none throws.</summary>
        private static void MeleeKindsCheck()
        {
            var melee = ItemPrefab.Prefabs.Where(p => p.ConfigElement?.Element?.Elements().Any(e => e.Name.LocalName.Equals("MeleeWeapon", StringComparison.OrdinalIgnoreCase)) == true).ToList();
            if (melee.Count == 0) { return; }
            int usable = 0, near = 0;
            var why = new Dictionary<string, int>();
            string broke = null;
            foreach (var p in melee)
            {
                try
                {
                    bool ok = CloseCombat.AssistUsable(p, out string reason);
                    if (ok && reason == null) { usable++; }
                    else if (ok) { near++; }
                    else { why[reason ?? "?"] = why.TryGetValue(reason ?? "?", out int n) ? n + 1 : 1; }
                }
                catch (Exception e) { broke ??= $"{p.Identifier}：{e.GetType().Name}"; }
            }
            string notes = string.Join("、", why.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}"));
            Check("近身協同（近戰武器）：每個載入的近戰武器都分得出能不能換手", broke == null,
                broke ?? $"共 {melee.Count}：可以 {usable}、3 公尺內 {near}、不行 {melee.Count - usable - near}（{notes}）");
            if (Listing)
            {
                var sample = melee.Where(p => CloseCombat.AssistUsable(p, out _)).Take(12).Select(p => p.Identifier.Value);
                Log($"近身協同：可以換手的近戰武器（前 12 個）：{string.Join("、", sample)}");
            }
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
                bool light = WorldState.IsCaregiver(c) || CombatRoles.IsFixer(c);
                if (light && front && !CombatRoles.OrderedToFight(c) && !CombatRoles.TestFighters.Contains(c)) { wrong.Add($"{c.Name} 是醫官／技師卻上前線"); }
                if (light && armour) { wrong.Add($"{c.Name} 是醫官／技師卻換甲"); }
            }
            var security = CombatRoles.SecurityPresent();
            int rank = CombatRoles.LowestArmRank();
            string fallback = security != null ? $"保安 {security.Name} 在船上" :
                rank == int.MaxValue ? "沒有保安，也沒有設定 <Arm> 的非醫官／技師 bot：沒有人頂上" :
                $"沒有保安，由 <Arm rank={rank}> 頂上：{string.Join("、", bots.Where(b => CombatRoles.FrontLine(b, out string w) && w.StartsWith("沒有保安")).Select(b => b.Name).DefaultIfEmpty("（不在船內或倒下）"))}";
            Check("近身協同（船員）：醫官／技師不上前線（除非命令）也不換甲；保安或頂上的人說得出來", wrong.Count == 0,
                wrong.Count > 0 ? string.Join("、", wrong) : fallback);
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
                if (c.OnOurTeam()) { wrong.Add($"{c.Name} 被當成船員"); }
                bool carries = c.Inventory?.FindItem(i => (i.GetComponent<MeleeWeapon>()?.CombatPriority ?? 0f) > 0f || (i.GetComponent<RangedWeapon>()?.CombatPriority ?? 0f) > 0f, recursive: true) != null;
                if (carries && CombatRoles.Inside(c) && HomeScope.HostileHere(c) && !CombatRoles.ArmedHostile(c)) { wrong.Add($"{c.Name} 帶著武器卻不算有武器的敵人"); }
            }
            Check("近身協同（Team2）：Team2 的人不是船員；在船內帶武器就是有武器的敵人", wrong.Count == 0,
                wrong.Count > 0 ? string.Join("、", wrong) : $"{team2.Count} 人：{string.Join("、", team2.Take(5).Select(c => c.Name))}");
        }

        /// <summary>
        /// S-CC 5: on the real sub, for every room with two or more open doors: an enemy at its centre, a shooter at its first
        /// gap. Firing posts: none in the room, none on a ladder, none over 150° from the shooter's bearing, none in a wet or
        /// burning room. Firing and far-side posts (review fix 1): none whose room the shooter's side reaches only through the
        /// enemy's room, by the sub's own doors (not the walk sums the rule uses). The reasons there is none are counted.
        /// </summary>
        private static void FlankPostsCheck()
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return; }
            var rooms = Hull.HullList.Where(h => h.Submarine == sub && h.ConnectedGaps.Count(g => g.IsRoomToRoom && g.Open >= 0.5f) >= 2).ToList();
            if (rooms.Count == 0) { return; }
            int posts = 0;
            var none = new Dictionary<string, int>();
            var wrong = new List<string>();
            foreach (var room in rooms)
            {
                var gap0 = room.ConnectedGaps.First(g => g.IsRoomToRoom && g.Open >= 0.5f);
                var side = gap0.linkedTo.OfType<Hull>().FirstOrDefault(h => h != room);
                Vector2 enemy = room.WorldPosition, shooter = gap0.WorldPosition;
                var found = CloseCombat.Posts(room, enemy, shooter, false, new[] { shooter }, Array.Empty<Vector2>(), false, Fixes.FlankTime.Value, null, out string why);
                if (found.Count == 0) { none[why] = none.TryGetValue(why, out int n) ? n + 1 : 1; }
                var far = CloseCombat.Posts(room, enemy, shooter, false, Array.Empty<Vector2>(), new[] { shooter }, true, Fixes.FlankTime.Value, null, out _);
                foreach (var (post, at, _) in found.Concat(far))
                {
                    string name = Storage.HullName(room);
                    if (side != null && at != side && !ReachableAvoiding(side, at, room)) { wrong.Add($"{name}：去 {Storage.HullName(at)} 要穿過敵人房間"); }
                }
                foreach (var (post, at, _) in found)
                {
                    posts++;
                    string name = Storage.HullName(room);
                    if (at == room || post.CurrentHull == room) { wrong.Add($"{name}：位置在敵人房間裡"); }
                    if (post.Ladders != null) { wrong.Add($"{name}：位置在梯子上"); }
                    if (CloseCombat.Bearing(post.WorldPosition - enemy, shooter - enemy) > 150f) { wrong.Add($"{name}：位置在射手對面"); }
                    if (at.WaterPercentage >= 50f || at.FireSources.Count > 0) { wrong.Add($"{name}：位置的房間有水或火"); }
                }
            }
            Check("近身協同（側翼位置）：不在敵人房間、不在梯子、不在射手對面、不在積水或著火的房間、不必穿過敵人房間", wrong.Count == 0,
                wrong.Count > 0 ? string.Join("、", wrong.Take(6)) :
                $"{rooms.Count} 間有兩個以上開著的門，找到 {posts} 個位置；沒有位置：{(none.Count == 0 ? "沒有" : string.Join("、", none.Select(kv => $"{kv.Key} {kv.Value}")))}");
        }

        /// <summary>The sub's doors lead from <paramref name="from"/> to <paramref name="to"/> without entering <paramref name="avoid"/> (open or closed doors alike).</summary>
        private static bool ReachableAvoiding(Hull from, Hull to, Hull avoid)
        {
            var seen = new HashSet<Hull> { from, avoid };
            var queue = new Queue<Hull>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var h = queue.Dequeue();
                if (h == to) { return true; }
                foreach (var g in h.ConnectedGaps.Where(g => g != null && g.IsRoomToRoom))
                {
                    foreach (var next in g.linkedTo.OfType<Hull>()) { if (seen.Add(next)) { queue.Enqueue(next); } }
                }
            }
            return false;
        }

        /// <summary>S-CC 6: the vanilla methods the coordination patches and the members it reaches through the publicized game exist.</summary>
        private static void CoordBindingCheck()
        {
            var t = typeof(AIObjectiveCombat);
            var missing = new List<string>();
            foreach (var (name, args) in new[] { ("Attack", new[] { typeof(float) }), ("Act", new[] { typeof(float) }), ("Engage", new[] { typeof(float) }), ("GetPriority", Type.EmptyTypes), ("RemoveFollowTarget", Type.EmptyTypes) })
            {
                if (HarmonyLib.AccessTools.Method(t, name, args) == null) { missing.Add(name); }
            }
            foreach (var field in new[] { "isAimBlocked", "coolDownTimer", "retreatTarget", "followTargetObjective", "initialMode", "checkWeaponsTimer", "isMoving" })
            {
                if (HarmonyLib.AccessTools.Field(t, field) == null) { missing.Add(field); }
            }
            if (HarmonyLib.AccessTools.Method(typeof(AIObjective), "TryAddSubObjective") == null) { missing.Add("TryAddSubObjective"); }
            if (HarmonyLib.AccessTools.Method(typeof(AIObjective), "RemoveSubObjective") == null) { missing.Add("RemoveSubObjective"); }
            Check("近身協同（綁定）：Attack、Act、Engage、GetPriority 和用到的原版成員都在", missing.Count == 0,
                missing.Count == 0 ? "都在" : $"找不到：{string.Join("、", missing)}");
        }
    }
}
