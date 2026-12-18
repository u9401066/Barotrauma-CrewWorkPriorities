using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Battle stations: which turrets need a gunner, and who goes.</summary>
    internal static partial class Gunnery
    {
        /// <summary>
        /// Keeps K bots at the most threatened free turrets: K = threatened turrets, at most CombatGunners and at most
        /// the crew minus the share kept for damage control (at least one gunner). Posts are sticky; the seated gunner
        /// of a turret keeps it, others are picked by weapons skill, gunnery in the profile, distance, and not being
        /// the medic or a repair specialist. The post outranks repairs; fire, the downed and diving gear still go first.
        /// </summary>
        private static void UpdatePosts(Submarine mainSub, OrderPrefab prefab, double now)
        {
            foreach (var (bot, post) in posts.ToList())
            {
                var manager = ManagerOf(bot);
                bool lost = post.Objective.Abandon || manager == null || !manager.Objectives.Contains(post.Objective);
                if (post.Objective.Priority > 0f) { post.ZeroSince = double.NaN; }
                else if (double.IsNaN(post.ZeroSince)) { post.ZeroSince = now; }
                bool blocked = now - post.ZeroSince >= BlockedTime;
                bool dry = TurretAmmo.IsDry(post.Gun.Item);
                string reason = !WorldState.IsAvailable(bot) || !Config.IsManagedBot(bot) ? "無法行動"
                    : manager != null && Escort.HasActiveOrders(manager) ? "收到玩家指令"
                    // Badly hurt, or unfit by Neurotrauma's signs at any vitality: off the gun, to the medic.
                    : Casualty.IsWounded(bot) || Triage.OffDuty(bot) ? $"傷勢嚴重（{Triage.SignsText(bot) ?? $"生命 {AIObjectiveRescueAll.GetVitalityFactor(bot):0}%"}），先去治療"
                    : WorldState.IsCaregiver(bot) && SeriousPatient() ? "有傷患要醫官看"
                    : dry ? "砲塔沒彈藥了，船上也找不到備彈"
                    : lost ? LostReason(post.Gun, bot)
                    : post.Gun.Item.Removed || Taken(post.Gun, bot) ? "砲塔有人用了"
                    : blocked ? "砲塔暫時不能用（沒電、壞了或起火）" : null;
                if (reason == null) { continue; }
                if (lost || blocked || dry) { failed[post.Gun.Item] = now + FailCooldown; }
                ReleasePost(bot, reason);
            }
            var crew = PostCrew();
            int reserve = ReserveFor(crew.Count);
            bool Manable(Gun g) => OpenGun(g, now);
            // Battle stations: the turrets with a hostile in range first, then every other one that faces a known
            // hostile (out of range yet, circling): manned before they come in, not after.
            var hot = guns.Where(g => g.Threat >= MinThreat && Manable(g)).OrderByDescending(g => g.Threat).ToList();
            var wanted = hot.Concat(guns.Where(g => g.Threat < MinThreat && g.Facing >= MinFacing && Manable(g)).OrderByDescending(g => g.Facing)).ToList();
            // A boss fight: every turret gets a gunner (the boss circles the sub, and every periscope manned sees what else comes).
            if (BossActive) { wanted.AddRange(guns.Where(g => Manable(g) && !wanted.Contains(g))); }
            // Cover asked for someone working outside: the turrets that can reach that hostile, even a lone crawler.
            wanted.AddRange(guns.Where(g => Manable(g) && !wanted.Contains(g) && FieldsOfFire.Asked(g)));
            // 2.20.7: also the turrets that can aim at the lead threat, at any distance (manned before it comes in).
            if (Settings.Plan && FreshLead) { wanted.AddRange(guns.Where(g => Manable(g) && !wanted.Contains(g) && CoversLead(g, 0f))); }
            // Hostiles out of every turret's arc for a moment: keep the posts as they are.
            int target = wanted.Count == 0 ? posts.Count : Math.Min(Math.Min(wanted.Count, Math.Max(1, crew.Count - reserve)), Settings.CombatGunners);
            // A boss circles in and out of the arcs: the posts stay (a crisis still takes hands for the repairs).
            if (BossActive && DamageControl.Level < 2) { target = Math.Max(target, Math.Min(posts.Count, Math.Max(1, crew.Count - reserve))); }
            // Fewer posts needed: only once that has lasted a few seconds (or the repairs are critical), no ping-pong.
            if (posts.Count <= target) { excessSince = double.NaN; }
            else if (double.IsNaN(excessSince)) { excessSince = now; }
            bool release = DamageControl.Level >= 2 || (!double.IsNaN(excessSince) && now - excessSince >= ReleaseDelay);
            // 2.21.0: one Gun offer per wanted turret and the damage-control reserve on the work board (computed, logged; the
            // planner below stays the solver). With the Gun kind on it drafts through the roster and asks for leases.
            // 2.22.4 (§3.7): the Gun offers carry the Combat post stakes (Gunnery.Stakes); one journal line when they start or stop.
            NotePostStakes();
            PublishGuns(hot, wanted, now);
            PublishReserve(reserve);
            if (Settings.Plan)
            {
                WorkBoard.Guard(WorkKind.Gun, () => PlanPosts(mainSub, prefab, now, crew, hot, wanted, target, release, board: true),
                    () => PlanPosts(mainSub, prefab, now, crew, hot, wanted, target, release, board: false));
            }
            else { GreedyPosts(mainSub, prefab, now, crew, hot, wanted, target, release); }
            Reserve = Math.Max(0, crew.Count - posts.Count);
        }

        /// <summary>
        /// The 2.20.6 posts (plan="false"): a gunner at a cold turret moves to an unmanned hot one after ColdTime, the
        /// weakest post goes when fewer are needed, then the wanted turrets are filled one by one in threat order.
        /// </summary>
        private static void GreedyPosts(Submarine mainSub, OrderPrefab prefab, double now, List<Character> crew, List<Gun> hot, List<Gun> wanted, int target, bool release)
        {
            // A gunner at a turret with nothing in its arc moves to a threatened one nobody mans.
            bool unmannedHot = hot.Any(g => !posts.Values.Any(p => p.Gun.Item == g.Item));
            bool unmanned = wanted.Any(g => !posts.Values.Any(p => p.Gun.Item == g.Item));
            foreach (var (bot, post) in posts.ToList())
            {
                bool isHot = hot.Any(g => g.Item == post.Gun.Item);
                bool isWanted = isHot || wanted.Any(g => g.Item == post.Gun.Item);
                if (isHot || (isWanted && !unmannedHot))
                {
                    post.ColdSince = double.NaN;
                    continue;
                }
                if (double.IsNaN(post.ColdSince)) { post.ColdSince = now; }
                if ((isWanted ? unmannedHot : unmanned) && now - post.ColdSince >= ColdTime) { ReleasePost(bot, "砲塔沒有目標，換去有威脅的砲塔"); }
            }
            while (release && posts.Count > target)
            {
                var weakest = posts.OrderBy(p => p.Value.Gun.Threat).ThenBy(p => p.Value.Gun.Facing).First().Key;
                ReleasePost(weakest, DamageControl.Level >= 2 ? "危急損管，人手轉去搶修" : DamageControl.Active ? "要損管，人手轉去修" : "砲塔威脅降低");
            }
            foreach (var gun in wanted)
            {
                if (posts.Count >= target) { break; }
                if (posts.Values.Any(p => p.Gun.Item == gun.Item)) { continue; }
                var bot = PickGunner(crew, gun, now);
                if (bot == null || !AddPost(bot, gun, prefab, now)) { continue; }
                Log($"[CWP] 戰鬥崗位：{bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）→ {gun.Name}（{(gun.Threat >= MinThreat ? $"威脅 {gun.Threat:0.#}" : gun.Facing < MinFacing && FieldsOfFire.Asked(gun) ? "掩護船外工作的人" : $"射界有敵蹤 {gun.Facing:0.#}，還沒進射程")}）" +
                    $"｜可用 {crew.Count} 人，要上砲 {target} 座（有敵蹤的砲塔 {wanted.Count}），留 {Math.Max(0, crew.Count - target)} 人{ReserveWhy()}", Color.Orange);
                SayPost(bot, gun, mainSub);
            }
        }

        /// <summary>Puts the bot at the turret as a battle station (other turret tasks would compete with it). False: the turret task couldn't be made.</summary>
        private static bool AddPost(Character bot, Gun gun, OrderPrefab prefab, double now)
        {
            var manager = ManagerOf(bot);
            var created = manager == null ? null : Create(bot, manager, gun, prefab);
            if (created == null)
            {
                failed[gun.Item] = now + FailCooldown;
                return false;
            }
            DropTurretTasks(bot, manager, created, watch);
            posts[bot] = new Post { Gun = gun, Objective = created };
            postObjectives.Add(created);
            Drafted(bot, now);
            return true;
        }

        /// <summary>The gunner says where it goes and where the hostile is.</summary>
        private static void SayPost(Character bot, Gun gun, Submarine mainSub)
        {
            string where = gun.Lead != null ? $"，{Bearing(PosOf(gun.Lead, Timing.TotalTime) - mainSub.WorldPosition)}方有{gun.Lead.DisplayName}" : "";
            Speech.Say(bot, Talk.Report, Topic.Gunnery, $"我去{gun.Name}{where}！", "cwppost", 30f, fresh: true);
        }

        /// <summary>
        /// Stand to before the first shot: combat only starts once a turret fires (or someone outside sees a hostile), so
        /// monsters circling within range left a single watch gunner at the turrets and everyone else at their chores.
        /// A hostile the crew knows about inside any turret's range now mans the posts as well.
        /// </summary>
        private static bool Alert(double now)
        {
            var hot = guns.FirstOrDefault(g => g.Threat >= MinThreat);
            if (hot != null)
            {
                alertUntil = now + AlertHold;
                if (!alerted && !WorldState.InCombat)
                {
                    Log($"[CWP] 戒備：{hot.Name} 射程內有 {hot.Lead?.DisplayName ?? "敵人"}（還沒開火）→ 戰鬥崗位上砲", Color.Orange);
                }
                alerted = true;
            }
            return now < alertUntil;
        }

        /// <summary>
        /// Hands kept off the turrets: with nothing broken, one (whatever comes up next: a leak, a casualty); while damage
        /// control runs, repairshare of the crew; in a crisis crisisshare. Fixed shares kept most of the crew idle while
        /// monsters circled an undamaged sub.
        /// </summary>
        private static int ReserveFor(int crew)
        {
            // A boss: killing it is the damage control. One hand for leaks; in a crisis the repair share, not the crisis share.
            if (BossActive) { return DamageControl.Level >= 2 ? (int)Math.Round(crew * Settings.RepairShare) : crew >= 3 ? 1 : 0; }
            if (DamageControl.Level >= 2) { return (int)Math.Round(crew * Settings.CrisisShare); }
            if (DamageControl.Active) { return (int)Math.Round(crew * Settings.RepairShare); }
            return crew >= 3 ? 1 : 0;
        }

        private static string ReserveWhy() =>
            BossActive ? (DamageControl.Level >= 2 ? "BOSS 戰＋危急損管" : "BOSS 戰，只留一人補洞") :
            DamageControl.Level >= 2 ? "危急損管" : DamageControl.Active ? "損管/急救" : "待命（船沒受損，至少留一人應變）";

        private static Character PickGunner(List<Character> crew, Gun gun, double now)
        {
            // The medic only when nobody else can go and nobody needs a medic (2.20.2: in play the medic was sent to a
            // turret five times, with four hands standing by and two patients waiting).
            return PickGunner(crew, gun, now, medics: false) ?? (MedicMayMan(crew.Count(c => !WorldState.IsCaregiver(c)), SeriousPatient()) ? PickGunner(crew, gun, now, medics: true) : null);
        }

        /// <summary>Someone of ours is down, badly hurt, or unfit by Neurotrauma's signs (a passenger or dweller in our care: urgent): the medic's work.</summary>
        private static bool SeriousPatient() =>
            Character.CharacterList.Any(c => c.IsHuman && !c.Removed && !c.IsDead && Patients.CareOf(c) != CareLevel.None &&
                (Sides.IsCrew(c) ? c.IsIncapacitated || Casualty.IsWounded(c) || Triage.Serious(c) : Patients.IsUrgent(c)));

        /// <summary>A medic takes a turret only on a crew with no other hands at all, and never with a serious patient waiting. Checked by cwp:selftest.</summary>
        internal static bool MedicMayMan(int otherHands, bool seriousPatient) => otherHands == 0 && !seriousPatient;

        private static Character PickGunner(List<Character> crew, Gun gun, double now, bool medics)
        {
            Character best = null;
            float bestScore = float.MinValue;
            foreach (var c in crew)
            {
                if (WorldState.IsCaregiver(c) != medics || !Draftable(c) || !Usable(gun, c, now)) { continue; }
                var profile = Config.GetProfile(c);
                bool seated = gun.Gunner == c || c.IsAnySelectedItem(gun.Controller.Item);
                float score = c.GetSkillLevel(WeaponsSkill)
                    + (profile != null && profile.Tasks.Any(t => t.Order == OperateWeapons) ? 15f : 0f)
                    + (seated ? 40f : 0f)
                    - Math.Min(Distance(c, gun.Controller.Item) / 100f, 25f)
                    - (WorldState.IsCaregiver(c) ? 20f : 0f)
                    - 0.25f * Math.Max(c.GetSkillLevel(MechanicalSkill), c.GetSkillLevel(ElectricalSkill));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>Who battle stations may take: managed bots able to act, at home (sub or own docked station), without player orders, not badly hurt.</summary>
        internal static List<Character> PostCrew() => Character.CharacterList.Where(c => Config.IsManagedBot(c) && WorldState.IsAvailable(c) && HomeScope.IsAtHome(c) &&
            ManagerOf(c) is AIObjectiveManager m && !Escort.HasActiveOrders(m) && !Casualty.IsWounded(c) && !Triage.OffDuty(c)).ToList();

        /// <summary>
        /// May be sent to a post now: not at one, not on a fire team, not bringing a crewmate air, opening a door for one or
        /// cutting itself free, and not on something more urgent than the post (fire, the downed, diving gear, fleeing, boarders).
        /// </summary>
        private static bool Draftable(Character c) => !posts.ContainsKey(c) && Unclaimed(c) && !Busy(c);

        /// <summary>Not on a fire team, bringing a crewmate air or opening a door for one, cutting itself free or rescuing outside.</summary>
        private static bool Unclaimed(Character c) => !FireFighting.IsAssigned(c) && !BuddyAid.IsHelping(c) && !SelfRescue.IsBreaching(c) && !OutsideRescue.IsRescuer(c);

        /// <summary>
        /// The part of the old test the roster's Gun need also asks, the old verdict it is compared with (<see cref="BoardFree"/>):
        /// its claims (<see cref="Unclaimed"/>) and its Escape claim. 2.20.7 left the escapes to the busy test (a fire or
        /// blast escape and the urgent suit run run far above the combat priority); here they are named, because the busy
        /// test itself isn't the roster's (the crew list, PostCrew, already leaves out the unfit and the ordered).
        /// 2.22.2 (ADDENDUM §22, K3): with &lt;BoardFixes damageboard&gt; on, damage control is the board's (a DamageDuty lease,
        /// Ship class, above the Gun need's Station), so the old test reads the roster's verdict on it too: a bot on a
        /// damage-control lease is not free (the 12-17 log's 117 "舊：有空，新：在做損管任務（租約）"). Off: as 2.22.1.
        /// </summary>
        private static bool Common(Character c) => Unclaimed(c) && !FireSafety.Escaping(c) && !Meltdown.Evacuating(c) && !SuitRun.Urgent(c) && !OnDamageLease(c);

        /// <summary>§22: holds a board damage-control lease more important than a gun post, while &lt;BoardFixes damageboard&gt; is on.</summary>
        private static bool OnDamageLease(Character c) =>
            Fixes.DamageBoard.On && Leases.Of(c) is BoardLease held && held.Kind == WorkKind.DamageDuty && held.Class < WorkClass.Station;

        /// <summary>
        /// 2.20.7's busy test, which the roster's Gun need leaves to the planner (no threshold: a turret task is exempt,
        /// see GunNeed): fighting, or on something above the combat priority that isn't a turret.
        /// </summary>
        private static bool Busy(Character c)
        {
            var current = ManagerOf(c)?.CurrentObjective;
            return current is AIObjectiveCombat || (current != null && current.Priority > Settings.CombatPriority && !(current is AIObjectiveOperateItem op && op.Component is Turret));
        }

        /// <summary>A post can be manned there: in order, not taken by a player or an ordered bot, not dry, not given up on.</summary>
        private static bool OpenGun(Gun g, double now) => !g.Item.Removed && g.Item.Condition > 0f && !Taken(g, null) && !TurretAmmo.IsDry(g.Item) &&
            !(failed.TryGetValue(g.Item, out double until) && now < until);

        /// <summary>
        /// A player, or a bot that is ordered or not managed, at the turret's controls. 2.21.0 with the Gun kind on: the
        /// players through PlayerWatch (one definition, with its grace after they walk away).
        /// </summary>
        private static bool Taken(Gun gun, Character except)
        {
            bool board = GunOn;
            if (board && PlayerAtGun(gun) is Character player && player != except) { return true; }
            return Character.CharacterList.Any(c =>
                c != except && !c.IsDead && c.IsAnySelectedItem(gun.Controller.Item) && !(board && PlayerWatch.IsHuman(c)) &&
                (!c.IsBot || !Config.IsManagedBot(c) || (ManagerOf(c) is AIObjectiveManager m && m.IsOrder(m.CurrentObjective))));
        }

        /// <summary>
        /// The turret task fell through. Out of ammo it was vanilla giving up after a failed reload (not the way there);
        /// the gunner may try the loaders again next time.
        /// </summary>
        private static string LostReason(Gun gun, Character bot)
        {
            if (!TurretAmmo.IsEmpty(gun.Item)) { return "到不了砲塔"; }
            TurretAmmo.Forgive(bot, gun.Item);
            return "砲塔沒彈藥，裝填失敗";
        }

        private static void ReleasePost(Character bot, string reason)
        {
            if (!posts.TryGetValue(bot, out var post)) { return; }
            posts.Remove(bot);
            postObjectives.Remove(post.Objective);
            Drop(ref post.Lease, LeaseEnd.Released, reason ?? "崗位解除");
            // In combat the turret task stays only at the profile's own gunnery priority; otherwise it goes.
            var entry = Config.GetProfile(bot)?.Find(post.Objective, out _);
            bool keep = WorldState.InCombat && entry != null && TaskSpawner.IsActive(entry);
            if (!keep && post.Objective != watch) { ManagerOf(bot)?.Objectives.Remove(post.Objective); }
            if (reason != null) { Log($"[CWP] 戰鬥崗位解除：{bot.Name} @ {post.Gun.Name}（{reason}）", Color.LightGreen); }
        }

        private static void ReleasePosts(string reason)
        {
            if (Settings.Plan) { ReturnToWatch(); }
            NotePostStakes();
            ResolveGuns();
            PublishReserve(0);
            if (posts.Count == 0) { return; }
            foreach (var bot in posts.Keys.ToList()) { ReleasePost(bot, null); }
            Reserve = 0;
            if (reason != null) { Log($"[CWP] 戰鬥崗位解除：{reason}", Color.LightGreen); }
        }
    }
}
