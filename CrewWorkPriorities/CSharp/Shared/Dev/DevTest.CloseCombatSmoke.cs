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
            AssistSwingCheck();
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
                bool light = CombatRoles.StaysLight(c);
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
                if (side == null) { continue; }
                // F1: the shooter stands in the next room (a gap's centre is often inside the enemy's room, where a walk
                // "through the enemy's room" means nothing and the rule rightly lets it walk out).
                Vector2 enemy = room.WorldPosition, shooter = StandingSpot(side, gap0.WorldPosition);
                var found = CloseCombat.Posts(room, enemy, shooter, false, new[] { shooter }, Array.Empty<Vector2>(), false, Fixes.FlankTime.Value, null, out string why);
                if (found.Count == 0) { none[why] = none.TryGetValue(why, out int n) ? n + 1 : 1; }
                var far = CloseCombat.Posts(room, enemy, shooter, false, Array.Empty<Vector2>(), new[] { shooter }, true, Fixes.FlankTime.Value, null, out _);
                foreach (var (post, at, _) in found.Concat(far))
                {
                    string name = Storage.HullName(room);
                    if (at != side && !ReachableAvoiding(side, at, room)) { wrong.Add($"{name}：去 {Storage.HullName(at)} 要穿過敵人房間"); }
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

        /// <summary>Where a shooter in <paramref name="room"/> by a gap stands: the walkway point there nearest the gap (not on a ladder, within 2 m), else a point 10 px inside the room.</summary>
        private static Vector2 StandingSpot(Hull room, Vector2 gap)
        {
            var spot = WayPoint.WayPointList.Where(w => w.SpawnType == SpawnType.Path && w.CurrentHull == room && w.Ladders == null &&
                Vector2.DistanceSquared(w.WorldPosition, gap) <= 200f * 200f).OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, gap)).FirstOrDefault();
            if (spot != null) { return spot.WorldPosition; }
            var r = room.WorldRect;
            return new Vector2(MathHelper.Clamp(gap.X, r.X + 10f, r.Right - 10f), MathHelper.Clamp(gap.Y, r.Y - r.Height + 10f, r.Y - 10f));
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

        /// <summary>
        /// S-CC 7 (review fix 2): the assist's swing on the tangle scenario's layout 2b with the loaded stun baton (its body and
        /// range from the prefab) and a live human's limbs: the helper swinging from 80 % of the baton's range on one side
        /// isn't blocked by a crewmate fighting the enemy 60 px on the other side, and is blocked by one 60 px on its own side.
        /// </summary>
        private static void AssistSwingCheck()
        {
            if (!ItemPrefab.Prefabs.TryGet("stunbaton".ToIdentifier(), out var baton)) { return; }
            var body = Character.CharacterList.FirstOrDefault(c => c.IsHuman && !c.Removed && !c.IsDead && !c.IsIncapacitated && c.AnimController?.Limbs?.Length > 0 && !c.AnimController.InWater);
            if (body == null) { return; }
            var root = baton.ConfigElement?.Element;
            var shape = root?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Body", StringComparison.OrdinalIgnoreCase));
            var weapon = root?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("MeleeWeapon", StringComparison.OrdinalIgnoreCase));
            float Attr(System.Xml.Linq.XElement e, string name) =>
                e?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase)) is System.Xml.Linq.XAttribute a &&
                float.TryParse(a.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;
            float w = Attr(shape, "width"), h = Attr(shape, "height"), radius = Attr(shape, "radius");
            float length = (w > 0f || h > 0f ? (float)Math.Sqrt(w * w + h * h) : 2f * radius + h) * baton.Scale;
            float range = Attr(weapon, "range");
            float reach = CloseCombat.SwingReach(length > 0f ? length : 30f, range);
            float size = CloseCombat.SizeOf(body), half = CloseCombat.HalfHeightOf(body);
            Vector2 shoulder = new Vector2(-0.8f * range, 0f) + (body.AnimController.AimSourceWorldPos - body.WorldPosition);
            bool far = CloseCombat.SwingHits(shoulder, 1f, Vector2.Zero, size, half, reach, CloseCombat.PartsAt(body, new Vector2(60f, 0f)), assist: true);
            bool near = CloseCombat.SwingHits(shoulder, 1f, Vector2.Zero, size, half, reach, CloseCombat.PartsAt(body, new Vector2(-60f, 0f)), assist: true);
            bool plain = CloseCombat.SwingHits(shoulder, 1f, Vector2.Zero, size, half, reach, CloseCombat.PartsAt(body, new Vector2(60f, 0f)), assist: false);
            Check("近身協同（換近戰揮擊）：電擊棒從另一側揮，敵人後面纏鬥的隊友不擋、揮擊這一側的會擋", !far && near,
                $"揮距 {reach:0} px（棒長 {length:0}、range {range:0}；身形取 {body.Name}）；隊友在後面 {(far ? "擋" : "不擋")}、在這一側 {(near ? "擋" : "不擋")}；一般近戰（不是換手）{(plain ? "擋" : "不擋")}");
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
