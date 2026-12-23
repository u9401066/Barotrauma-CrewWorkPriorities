using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Battle stations by one plan (2.20.7): every update one assignment of bots to the wanted turrets is worked out
    /// (<see cref="AssignSeats"/>) from the posts already manned, the watch taken over and who else may go, and only the
    /// differences are applied. Before, the posts filled the turrets one by one in threat order (a 90-skill gunner seated at
    /// the second-hottest turret was pulled to the hottest and a weaker one walked to the seat she left), a cold post moved
    /// after 10 s, the swaps moved gunners again, and the watch's own rule a third time: one bot was reassigned 19 times
    /// in 8 minutes. A bot seated, or moved within planhold seconds, keeps its turret while the plan still wants it manned.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>What a manned seat is worth, in seconds: a hostile in range, cover asked for, a hostile in the arc, a post's turret that was wanted a moment ago.</summary>
        private const float HotValue = 30f, CoverValue = 20f, FacingValue = 15f, WarmValue = 10f;
        /// <summary>Taking a bot off its work costs at least this (s); a post's turret nothing can be aimed at from costs this to stay at.</summary>
        private const float DraftBase = 5f, ColdPenalty = 5f;

        /// <summary>The last plan made (for the smoke check): its turrets, bots, what they were given and the result.</summary>
        private static ref List<Gun> planGuns => ref Mine.planGuns;
        private static ref List<Character> planBots => ref Mine.planBots;
        private static ref List<PlanGun> planGunViews => ref Mine.planGunViews;
        private static ref List<PlanHand> planHands => ref Mine.planHands;
        private static ref int planSeats => ref Mine.planSeats;
        private static ref int planHolders => ref Mine.planHolders;
        private static ref int[] planResult => ref Mine.planResult;

        /// <summary>For the smoke check: the last battle-station plan as it was made (turrets, bots, views, seats, result).</summary>
        internal static (IReadOnlyList<Gun> Guns, IReadOnlyList<Character> Bots, IReadOnlyList<PlanGun> GunViews, IReadOnlyList<PlanHand> Hands, int Seats, int[] Result) LastPlan =>
            (planGuns, planBots, planGunViews, planHands, planSeats, planResult);

        /// <summary>
        /// The plan of this update and its differences applied. <paramref name="board"/> (2.21.0, the Gun kind on): who may be
        /// drafted is asked of the roster too (Life/Ship leases, tethers, reflexes) and a damage-control standby is never
        /// drafted; drafting a bot also costs what its current lease is worth (Support 10 s, Upkeep 4, Chore 1) and its mind's
        /// term; a turret beyond a tethered bot's leash is out of its reach; a parked post pins nothing; every new seat asks
        /// for its lease first (refused: the next hand at the next update; every hand declined: the least unwilling is drafted).
        /// </summary>
        private static void PlanPosts(Submarine mainSub, OrderPrefab prefab, double now, List<Character> crew, List<Gun> hot, List<Gun> wanted, int target, bool release, bool board)
        {
            var cand = new List<Gun>();
            foreach (var g in wanted.Concat(posts.Values.Select(p => p.Gun)))
            {
                if (cand.Count < MaxPlanGuns && !g.Item.Removed && !cand.Contains(g)) { cand.Add(g); }
            }
            // A seat worth keeping: a hot turret, or a wanted one while every hot turret has someone. As in the 2.20.6
            // posts, a gunner that only faces a far hostile gives way to an unmanned hot turret after ColdTime.
            bool unmannedHot = hot.Any(g => !posts.Values.Any(p => p.Gun == g) && Seated(g) == null);
            bool Keeps(Gun g) => hot.Contains(g) || (wanted.Contains(g) && !unmannedHot);
            foreach (var post in posts.Values)
            {
                if (Keeps(post.Gun)) { post.ColdSince = double.NaN; }
                else if (double.IsNaN(post.ColdSince)) { post.ColdSince = now; }
            }
            var views = cand.Select(g => ViewOf(g, hot, wanted, now)).ToList();
            var bots = new List<Character>();
            var hands = new List<PlanHand>();
            foreach (var (bot, post) in posts)
            {
                if (bots.Count >= MaxPlanHands) { break; }
                bots.Add(bot);
                // 2.21.0: a post the board parked (its gunner called away) pins nothing and costs a draft like anyone's.
                bool parked = board && Parked(post.Lease);
                hands.Add(new PlanHand(bot.GetSkillLevel(WeaponsSkill), cand.IndexOf(post.Gun), !parked && (Balanced && Warm(post.Gun, now) || Held(bot, post.Gun, Warm(post.Gun, now), now)),
                    parked ? DraftBase + LeaseSeconds(Leases.Of(bot)) : 0f, Walks(bot, cand, now, board)));
            }
            int holders = bots.Count;
            // The medic only on a crew with no other hands and nobody needing a medic (as for the greedy posts).
            bool medics = MedicMayMan(crew.Count(c => !WorldState.IsCaregiver(c)), SeriousPatient());
            // 2.21.0: the damage reserve's holders count only while the others fill the seats. The reserve is 2.20.7's number
            // (already out of the target), not a person: short of hands, its holder is drafted and the reserve passes on.
            bool Eligible(Character c) => !posts.ContainsKey(c) && (medics || !WorldState.IsCaregiver(c));
            bool reserveOk = board && holders + crew.Count(c => Eligible(c) && BoardFree(c, "Gunnery.Plan")) < target;
            var all = crew.Where(c => Eligible(c) && (board ? BoardFree(c, "Gunnery.Plan", reserveOk) : Draftable(c)))
                .Select(c =>
                {
                    var walk = Walks(c, cand, now, board);
                    float draft = board ? BoardDraft(c, cand, walk, minds: true) : DraftCost(c);
                    return (Bot: c, Draft: draft, Base: walk, Walk: board ? Masked(c, cand, walk, now) : walk);
                })
                .Where(x => !float.IsPositiveInfinity(x.Draft) && x.Base.Any(w => !float.IsPositiveInfinity(w)))
                .ToList();
            var free = all.Where(x => x.Walk.Any(w => !float.IsPositiveInfinity(w)))
                .OrderBy(x => x.Draft + x.Walk.Min())
                .Take(Math.Max(0, MaxPlanHands - holders));
            foreach (var (c, draft, _, walk) in free)
            {
                bots.Add(c);
                int at = cand.FindIndex(g => g.Gunner == c || c.IsAnySelectedItem(g.Controller.Item));
                hands.Add(new PlanHand(c.GetSkillLevel(WeaponsSkill), at, at >= 0 && Held(c, cand[at], Keeps(cand[at]), now), draft, walk));
            }
            int seats = release ? target : Math.Max(target, posts.Count);
            var plan = AssignSeats(views, hands, seats, Settings.SwitchCost);
            (planGuns, planBots, planGunViews, planHands, planSeats, planResult) = (cand, bots, views, hands, seats, plan);
            planHolders = holders;
            int had = posts.Count, kept = 0;
            for (int i = 0; i < holders; i++)
            {
                if (plan[i] >= 0) { kept++; continue; }
                int at = hands[i].Target;
                // 2.25.2: the reason is what happened (a gunner the board had called away and who was replaced read "危急損管" on 12-18).
                bool fewer = seats < had && at >= 0 && views[at].Open;
                if (fewer && Balanced && callOff && facts.Attacker != FightAttacker.Silent) { calledOff++; }
                ReleasePost(bots[i], at < 0 || !views[at].Open ? "砲塔不能用了"
                    : board && posts.TryGetValue(bots[i], out var gone) && Parked(gone.Lease) ? $"被叫去做別的（{Executor.Trips.Describe(ManagerOf(bots[i])?.CurrentObjective)}）"
                    : !fewer ? "換人：別的砲手更近或更強"
                    : Balanced ? (facts.Attacker == FightAttacker.Silent ? "對方打停了，去補洞" : callOff ? $"先救船（{ForecastWords()}）" : "這座砲一直打不到對方，先去補洞")
                    : DamageControl.Level >= 2 ? "危急損管，人手轉去搶修" : DamageControl.Active ? "要損管，人手轉去修" : "砲塔威脅降低");
            }
            for (int i = 0; i < holders; i++)
            {
                if (plan[i] < 0 || !posts.TryGetValue(bots[i], out var post) || cand[plan[i]] == post.Gun) { continue; }
                var from = post.Gun;
                var to = cand[plan[i]];
                if (!Move(bots[i], post.Objective, to, prefab, now)) { continue; }
                string why = !Aims(from) ? $"{from.Name} 打不到任何已知敵人" : $"威脅 {from.Threat:0.#} → {to.Threat:0.#}";
                Log($"[CWP 射界] 砲位調整：{bots[i].Name}（武器 {bots[i].GetSkillLevel(WeaponsSkill):0}）{from.Name} → {to.Name}（{why}，走約 {hands[i].Walk[plan[i]]:0} 秒）", Color.LightBlue);
            }
            for (int i = holders; i < bots.Count; i++)
            {
                if (plan[i] < 0) { continue; }
                var bot = bots[i];
                var gun = cand[plan[i]];
                string seat = hands[i].Target == plan[i] ? "已經在那座" : $"走約 {hands[i].Walk[plan[i]]:0} 秒";
                if (board) { DropReserve(bot, "人手不夠，先上砲"); }
                if (!Seat(bot, gun, prefab, now, board, $"{SeatWhy(gun, hot)}，{seat}", draft: false)) { continue; }
                Log($"[CWP] 戰鬥崗位：{bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）→ {gun.Name}（{SeatWhy(gun, hot)}，{seat}）" +
                    $"｜可用 {crew.Count} 人，要上砲 {seats} 座（有敵蹤的砲塔 {wanted.Count}、已在崗位 {kept}），留 {Math.Max(0, crew.Count - seats)} 人{ReserveWhy()}", Color.LightBlue);
                SayPost(bot, gun, mainSub);
            }
            // 2.21.0: a wanted turret every feasible hand declined gets the least unwilling one (the draft floor).
            if (board && posts.Count < seats) { DraftFloor(mainSub, prefab, now, cand, views, all.Select(x => (x.Bot, x.Draft, x.Base)).ToList(), hot); }
            // The plan never gives a turret two posts; should it happen anyway, say so (in the log of a play session).
            var doubled = posts.GroupBy(p => p.Value.Gun).FirstOrDefault(g => g.Count() > 1);
            if (doubled != null) { Note($"[CWP 射界] 規劃錯誤：{doubled.Key.Name} 有 {doubled.Count()} 個崗位（{string.Join("、", doubled.Select(p => p.Key.Name))}）", Color.Red); }
        }

        /// <summary>A turret as the plan sees it: open, what a gunner there is worth, the threat on it.</summary>
        private static PlanGun ViewOf(Gun g, List<Gun> hot, List<Gun> wanted, double now)
        {
            bool isHot = hot.Contains(g), isWanted = isHot || wanted.Contains(g);
            float value = isHot ? HotValue : isWanted ? (FieldsOfFire.Asked(g) ? CoverValue : FacingValue) : Warm(g, now) ? WarmValue : -ColdPenalty;
            float threat = isHot ? g.Threat : isWanted ? Math.Max(g.Threat, 0.5f) : 0f;
            return new PlanGun(OpenGun(g, now), value, threat);
        }

        /// <summary>A post's turret that was worth keeping (hot, or wanted with no hot turret unmanned) less than ColdTime ago (hostiles circle in and out of the arcs).</summary>
        private static bool Warm(Gun g, double now) => posts.Values.Any(p => p.Gun == g && (double.IsNaN(p.ColdSince) || now - p.ColdSince < ColdTime));

        /// <summary>
        /// Walking seconds from the bot to each turret; infinity where it can't use it, and (2.21.0, <paramref name="board"/>)
        /// where the turret is beyond a tethered bot's leash (the reactor warden is never posted far from the reactor).
        /// </summary>
        private static float[] Walks(Character bot, List<Gun> cand, double now, bool board = false)
        {
            var walk = new float[cand.Count];
            for (int i = 0; i < cand.Count; i++)
            {
                walk[i] = !Usable(cand[i], bot, now) ? float.PositiveInfinity
                    : board && Roster.TetherWhyNot(bot, GunNeed(SiteOf(cand[i]))) != null ? float.PositiveInfinity
                    : Walk(bot, cand[i]);
            }
            return walk;
        }

        /// <summary>
        /// What taking the bot off its work costs (s), as the old pick weighed it: a base, 20 for the medic, a quarter of the
        /// better repair skill (repair specialists stay on the repairs), 15 less for gunnery in its profile.
        /// </summary>
        private static float DraftCost(Character c)
        {
            var profile = Config.GetProfile(c);
            float cost = DraftBase + (WorldState.IsCaregiver(c) ? 20f : 0f) + 0.25f * Math.Max(c.GetSkillLevel(MechanicalSkill), c.GetSkillLevel(ElectricalSkill))
                - (profile != null && profile.Tasks.Any(t => t.Order == OperateWeapons) ? 15f : 0f);
            return Math.Max(cost, 0f);
        }

        private static string SeatWhy(Gun gun, List<Gun> hot) =>
            hot.Contains(gun) ? $"威脅 {gun.Threat:0.#}" : FieldsOfFire.Asked(gun) ? "掩護船外工作的人" : CoversLead(gun, 0f) ? "打得到領頭的敵人，還沒進射程" : $"射界有敵蹤 {gun.Facing:0.#}，還沒進射程";

        /// <summary>
        /// For the smoke check: the plan's view of these bots for these turrets as the live plan builds it (skill, the turret
        /// each one's task points at now, walking seconds, what drafting it costs; not held).
        /// </summary>
        internal static List<PlanHand> HandsFor(IReadOnlyList<Character> bots, List<Gun> cand, double now) => HandsFor(bots, cand, now, GunOn, minds: true);

        /// <summary>
        /// The same, choosing the costs (2.21.0): <paramref name="board"/> the board's (lease seconds, tether), else 2.20.7's;
        /// <paramref name="minds"/> with the minds' term in the draft (the smoke check compares both at strength 0).
        /// </summary>
        internal static List<PlanHand> HandsFor(IReadOnlyList<Character> bots, List<Gun> cand, double now, bool board, bool minds) =>
            bots.Select(c =>
            {
                var walk = Walks(c, cand, now, board);
                float draft = posts.ContainsKey(c) ? 0f : board ? BoardDraft(c, cand, walk, minds) : DraftCost(c);
                // A bot on Life or Ship work can't be drafted at all: no turret is within its reach.
                if (float.IsPositiveInfinity(draft)) { (draft, walk) = (0f, walk.Select(_ => float.PositiveInfinity).ToArray()); }
                return new PlanHand(c.GetSkillLevel(WeaponsSkill),
                    posts.TryGetValue(c, out var p) ? cand.IndexOf(p.Gun) : cand.FindIndex(g => g.Gunner == c || c.IsAnySelectedItem(g.Controller.Item)),
                    false, draft, walk);
            }).ToList();

        /// <summary>For the smoke check: walking seconds from the bot to the turret as the plan counts them.</summary>
        internal static float WalkSeconds(Character bot, Gun g) => Walk(bot, g);

        /// <summary>
        /// For the smoke check: the watch, its turret, the second gunner, its turret and how long it has been working at
        /// something else (0: at its turret), and every post.
        /// </summary>
        internal static (Character Watcher, Gun WatchGun, Character Mate, Gun MateGun, double MateAway, IReadOnlyList<(Character Bot, Gun Gun)> Posts) Duty =>
            (watcher, GunOf(watch), mate, GunOf(mateWatch), double.IsNaN(mateAway) ? 0.0 : GameClock.Now - mateAway, posts.Select(p => (p.Key, p.Value.Gun)).ToList());

        /// <summary>For the smoke check: a second gunner kept from its turret longer than this has been held on to too long (the release delay plus two updates).</summary>
        internal static double MateAwayLimit => HandoverDelay + 2 * UpdateInterval;
    }
}
