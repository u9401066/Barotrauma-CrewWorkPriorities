// 2.25.2 (package F, <CombatFixes fightback>): the crew of a ship under fire split between its guns and its leaks by a forecast
// (Domain/Ship/FightRepair) instead of the fixed shares (repairshare, crisisshare). The gunnery planner stays the one that
// seats people (PlanPosts) and the dispatch the one that sends welders; this only says how many hands the guns get, when a
// gunner may be called off, and what the attacker is worth. On 12-18 our guns fired 70 rounds against the enemy's 366.
// Off, or not under fire: the shares as before.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Fighting back while repairing: under fire or not, the facts of the balance, its decision and what holds the gunners.</summary>
    internal static partial class Gunnery
    {
        /// <summary>Under fire this long after the attacker's last round, bite or new hole (salvos pause while a sub turns).</summary>
        private const double FireHold = 20.0;
        /// <summary>A monster that was near the hull still counts as the attacker this long (it circles in and out of <see cref="AttackRange"/>).</summary>
        private const double MonsterHold = 10.0;
        /// <summary>A gun that reached the attacker keeps counting this long (it swims or steers in and out of the arc).</summary>
        private const double ReachHold = 10.0;
        /// <summary>Gunners the attacker is out of reach of stay this long before they go to the leaks.</summary>
        private const double IdleGunHold = 20.0;
        /// <summary>Gun-seconds to silence one enemy turret, and per 100 vitality of a monster (APPROX A-25.21: no round measured it; the guns' real effect corrects it).</summary>
        private const float TurretWork = 60f, MonsterWork = 8f;
        /// <summary>One monster counts for at most this many gun-seconds.</summary>
        private const float MonsterWorkMost = 240f;
        /// <summary>Gun-seconds of expectation the measured effect is weighed against (FightRepair.GunRateFrom; APPROX A-25.21).</summary>
        private const float GunTrust = 90f;
        /// <summary>Seconds one hand needs per hole with the way to it (APPROX A-25.21: on 12-18 eleven holes in 17 s by six hands, 9 s each, all near).</summary>
        private const float MendSeconds = 12f;
        /// <summary>A monster this near the hull (px) is an attacker.</summary>
        private const float AttackRange = 2500f;
        /// <summary>What a gun that reaches the attacker is worth on the board on top of its seat (a Ship offer's points; above a chore's, below a hole about to sink the ship).</summary>
        private const float FightValue = 600f;

        private static ref double lastIncoming => ref Mine.lastIncoming;
        private static ref double monsterAt => ref Mine.monsterAt;
        private static Dictionary<Item, double> reachedAt => Mine.reachedAt;
        /// <summary>Per enemy vessel (sub id): turrets able to fire now, the most this fight, when it was read (EnemyVessel.Feed).</summary>
        private static Dictionary<int, (int Now, int Most, double At)> enemyTurrets => Mine.enemyTurrets;
        /// <summary>The attacking monsters' vitality at the last look (what they lost since is the guns' doing).</summary>
        private static Dictionary<Character, float> monsterLeft => Mine.monsterLeft;
        private static readonly List<Character> monsterGone = new List<Character>();
        private static ref float monsterWork => ref Mine.monsterWork;
        private static ref float monsterDone => ref Mine.monsterDone;
        private static ref float gunSpent => ref Mine.gunSpent;
        private static ref FightRepairFacts facts => ref Mine.facts;
        private static ref FightForecast forecast => ref Mine.forecast;
        private static ref double fireSince => ref Mine.fireSince;
        private static ref double balanceAt => ref Mine.balanceAt;
        private static ref bool underFire => ref Mine.underFire;
        private static ref bool callOff => ref Mine.callOff;
        /// <summary>The seats over time: when a gunner is called off, when another one is sent (Domain/Ship/FightSeats, the same code the closed loop of inspect.ps1 fight steps).</summary>
        private static ref FightSeats seats => ref Mine.seats;
        /// <summary>The guns the balance wants manned among those that reach the attacker.</summary>
        private static ref int seatsWanted => ref Mine.seatsWanted;
        /// <summary>Someone we saw attack is silent or gone (not: we don't know who it is).</summary>
        private const double SilentAfter = 8.0;
        /// <summary>Something else that kills the ship within this many seconds has its hand counted off, at most this many.</summary>
        private const float ElsewhereSoon = 60f;
        private const int ElsewhereMost = 2;

        /// <summary>The balance decides the posts: the switch on, the planner on, and something out there is damaging or shooting at us.</summary>
        internal static bool Balanced => underFire && Settings.Plan && Fixes.FightBack.On;
        /// <summary>The last decision's facts and forecast (the state line, the advice, the live check).</summary>
        internal static (FightRepairFacts Facts, FightForecast Forecast) LastBalance => (facts, forecast);

        /// <summary>EnemyVessel.Feed, once a second per vessel: how many of its turrets can fire now.</summary>
        internal static void VesselSeen(int key, int able)
        {
            int most = enemyTurrets.TryGetValue(key, out var was) ? Math.Max(was.Most, able) : able;
            enemyTurrets[key] = (able, most, GameClock.Now);
        }

        /// <summary>A turret launched (FiringLanes' postfix on Turret.TryLaunch, where every round leaves): counted, and an enemy vessel's is incoming fire.</summary>
        internal static void Launched(Turret turret)
        {
            var sub = turret?.Item?.Submarine;
            if (sub == null) { return; }
            if (WorldState.IsCrewSub(sub)) { if (underFire) { roundsOut++; } return; }
            if (!Sides.IsEnemyVessel(sub) || Submarine.MainSub is not Submarine main || Gap(sub, main) > Fixes.IncidentRange.Value * 100f) { return; }
            lastIncoming = GameClock.Now;
            roundsIn++;
        }

        /// <summary>The gun can hit the attacker: a known hostile in range and arc, or a firing enemy turret its round reaches (held <see cref="ReachHold"/> s).</summary>
        private static bool ReachesNow(Gun g, double now)
        {
            if (g.Threat >= MinThreat || TurretFirst.Reaches(g.Turret)) { reachedAt[g.Item] = now; return true; }
            return reachedAt.TryGetValue(g.Item, out double at) && now - at < ReachHold;
        }

        /// <summary>The guns that reach the attacker (or did a moment ago), whoever is at them.</summary>
        internal static IEnumerable<Gun> Fighting(double now) => guns.Where(g => !g.Item.Removed && reachedAt.TryGetValue(g.Item, out double at) && now - at < ReachHold);

        /// <summary>Every update before the stations: is something damaging us, and what the guns have done to it so far.</summary>
        private static void WatchFire(Submarine mainSub, double now)
        {
            float dt = double.IsNaN(balanceAt) ? 0f : (float)Math.Clamp(now - balanceAt, 0.0, 5.0);
            balanceAt = now;
            WatchMonsters(mainSub, now);
            bool fire = now - lastIncoming < FireHold || (now - DamageControl.LastBroken < FireHold && (now - monsterAt < MonsterHold || TurretsAble(now) > 0));
            if (fire != underFire)
            {
                underFire = fire;
                fireSince = fire ? now : double.NaN;
                seats = default;
                callOff = false;
                gunSpent = monsterDone = 0f;
                foreach (int key in enemyTurrets.Keys.ToList()) { var v = enemyTurrets[key]; enemyTurrets[key] = (v.Now, v.Now, v.At); }
                if (!fire) { EndFire(); }
            }
            if (!underFire) { return; }
            // Only a gun that could shoot has spent its seconds: an empty or powerless one says nothing about what our fire does.
            int manned = guns.Count(g => (g.Busy || Seated(g) != null) && ReachesNow(g, now) && Shoots(g));
            gunSpent += dt * manned;
            CountFire(dt, now);
        }

        /// <summary>The monsters at the hull: what is left of them in gun-seconds, and what the crew took off them since the fight began.</summary>
        private static void WatchMonsters(Submarine mainSub, double now)
        {
            monsterWork = 0f;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsHuman || c.IsDead || !Outside(c) || (Awareness.Enabled && !Tracked(c, now)) || Gap(c.WorldPosition, mainSub) > AttackRange) { continue; }
                float left = Math.Max(1f, c.Vitality);
                if (monsterLeft.TryGetValue(c, out float was) && was > left) { monsterDone += WorkOf(was - left); }
                monsterLeft[c] = left;
                monsterWork += Math.Min(MonsterWorkMost, WorkOf(left));
            }
            if (monsterWork > 0f) { monsterAt = now; }
            monsterGone.Clear();
            foreach (var c in monsterLeft.Keys) { if (c.Removed || c.IsDead || Gap(c.WorldPosition, mainSub) > AttackRange) { monsterGone.Add(c); } }
            foreach (var c in monsterGone)
            {
                if (c.IsDead) { monsterDone += Math.Min(MonsterWorkMost, WorkOf(monsterLeft[c])); }
                monsterLeft.Remove(c);
            }
        }

        private static float WorkOf(float vitality) => vitality / 100f * MonsterWork;

        /// <summary>Enemy turrets able to fire now (vessels read within 3 s), and the most of this fight.</summary>
        private static int TurretsAble(double now) => enemyTurrets.Values.Where(v => now - v.At < 3.0).Sum(v => v.Now);
        private static int TurretsMost(double now) => enemyTurrets.Values.Where(v => now - v.At < 3.0).Sum(v => v.Most);

        /// <summary>The gun could fire this moment: it can shoot at all (whole, powered, ammunition aboard) and has something loaded.</summary>
        private static bool Shoots(Gun g) => FieldsOfFire.CanShoot(g) && !TurretAmmo.IsEmpty(g.Item);

        /// <summary>
        /// What is known of the attacker. Counted: turrets that can fire or monsters at the hull. Silent: we saw it and nothing of it is
        /// left that fights, or nothing hit us for <see cref="SilentAfter"/> s. Else it is there and nobody sees it.
        /// </summary>
        private static FightAttacker Attacker(double now) =>
            TurretsAble(now) > 0 || monsterWork > 0f ? FightAttacker.Known
            : TurretsMost(now) > 0 || monsterDone > 0f || (now - lastIncoming > SilentAfter && now - DamageControl.LastBroken > SilentAfter) ? FightAttacker.Silent
            : FightAttacker.Unknown;

        /// <summary>
        /// A hand the split counts: one that could be seated at a gun or weld now. Not on a life's work, the fire team, a rescue or
        /// a door for someone, not fighting boarders (their roles go first), not the medic with a serious patient.
        /// </summary>
        private static bool Splittable(Character c, bool patients) =>
            (posts.ContainsKey(c) || (Unclaimed(c) && ManagerOf(c)?.CurrentObjective is not AIObjectiveCombat && !(Leases.Of(c) is BoardLease l && l.Class == WorkClass.Life)))
            && !(patients && WorldState.IsCaregiver(c));

        /// <summary>The balance of this update: the facts read, the split chosen, and whether a gunner is called off (<see cref="FightSeats"/>).</summary>
        private static void Balance(List<Character> crew, double now)
        {
            bool patients = SeriousPatient();
            var hands = crew.Where(c => Splittable(c, patients)).ToList();
            var reach = guns.Where(g => ReachesNow(g, now)).ToList();
            var open = reach.Where(g => OpenGun(g, now) && FieldsOfFire.CanShoot(g)).ToList();
            var bare = open.Where(g => !posts.Values.Any(p => p.Gun == g)).ToList();
            var attacker = Attacker(now);
            float done = Math.Max(0, TurretsMost(now) - TurretsAble(now)) * TurretWork + monsterDone;
            var f = new FightRepairFacts
            {
                Hands = hands.Count,
                OtherHands = DamageControl.UrgentElsewhere(ElsewhereSoon, ElsewhereMost),
                GunsReach = open.Count,
                GunsHeld = open.Count - bare.Count,
                GunsFixed = reach.Count(g => Taken(g, null) && Shoots(g)),
                MendersFixed = Character.CharacterList.Count(OthersWeld),
                Runners = Settings.AmmoRunner && TurretAmmo.WantsRunner(reach) ? 1 : 0,
                VitalHands = SealGuard.VitalHands(),
                GunWalk = bare.Count == 0 || hands.Count == 0 ? 0f : MathHelper.Clamp(bare.Min(g => hands.Min(c => Walk(c, g))), 1f, 60f),
                Attacker = attacker,
                Attack = attacker == FightAttacker.Known ? TurretsAble(now) * TurretWork + monsterWork : 0f,
                GunRate = FightRepair.GunRateFrom(done, gunSpent, GunTrust),
                GunProven = FightRepair.ProvenFrom(done, gunSpent, GunTrust),
                MendSeconds = MendSeconds,
            };
            callOff = false;
            // The clocks haven't run yet this round: nothing is known of the ship, so nobody is moved.
            if (!DamageControl.FightFacts(ref f)) { seatsWanted = f.GunsHeld; return; }
            seatsWanted = seats.Step(ref f, now);
            callOff = seats.CallOff;
            facts = f;
            forecast = seats.Forecast;
        }

        /// <summary>On the leaks without being ours to move: a player welding, or a bot a player ordered to fix leaks.</summary>
        private static bool OthersWeld(Character c) => PlayerWatch.IsHuman(c) ? PlayerWatch.WeldingGap(c) != null
            : c.IsBot && !c.IsDead && Sides.IsCrew(c) && WorldState.IsAvailable(c) && ManagerOf(c)?.HasOrder<AIObjectiveFixLeaks>() == true;

        /// <summary>
        /// The posts wanted under fire: the balance's guns, and the posts of a quiet alarm (<paramref name="quiet"/>) with the hands beyond the
        /// holes (another side stays watched, a boss keeps its gunners; a new one is only sent with two hands to spare). No gun that can shoot reaches the attacker: the posts of a quiet alarm
        /// as far as there are hands beyond the holes, at least one lookout with three hands, so the first gun
        /// that reaches it again has somebody near.
        /// </summary>
        private static int BalancedTarget(int quiet)
        {
            if (facts.GunsReach > 0)
            {
                int spare = FightRepair.Spare(facts, quiet);
                return Math.Min(Math.Max(seatsWanted, Math.Max(Math.Min(spare, posts.Count), spare - 2)), Settings.CombatGunners);
            }
            int free = Math.Max(0, facts.Hands - facts.OtherHands), holes = facts.Holes;
            int least = facts.Hands >= FightRepair.FloorHands && free >= (holes > 0 ? 2 : 1) ? 1 : 0;
            return Math.Min(Math.Min(quiet, Settings.CombatGunners), Math.Max(least, free - holes));
        }

        /// <summary>
        /// A bot at its post under fire isn't called to other work of the ship (Roster.KeptAtPost): only a life, the fire team, an
        /// order or its own needs (a suit, its wounds: pinned kinds) take it.
        /// </summary>
        internal static string KeptAtPost(Character bot, in FreeNeed need)
        {
            if (!underFire || need.Class == WorkClass.Life || need.Kind is WorkKind.Gun or WorkKind.FireTeam ||
                WorkKinds.HoldOf(need.Kind) == LeaseHold.Pinned || !Balanced) { return null; }
            if (!posts.TryGetValue(bot, out var post) || !double.IsNaN(post.ZeroSince) || SeatParked(post.Lease) || PostClass(post.Gun) != WorkClass.Ship) { return null; }
            // A gun that can't shoot keeps nobody: its gunner may be the one who repairs its line.
            return FieldsOfFire.CanShoot(post.Gun) ? "在砲位還擊" : null;
        }

        /// <summary>
        /// The class a post's offer and lease have: the ship's own work under fire when the gun reaches the attacker, or when none does (the
        /// lookout who is left must not be called away in that gap); a station otherwise.
        /// </summary>
        private static WorkClass PostClass(Gun g) => Balanced && g != null &&
            (facts.GunsReach + facts.GunsFixed == 0 || (reachedAt.TryGetValue(g.Item, out double at) && GameClock.Now - at < ReachHold)) ? WorkClass.Ship : WorkClass.Station;

        /// <summary>
        /// What drafting a bot from the ship's work costs (s): never before 2.25.2. Under fire a look at a noise is nothing, a
        /// device waits, and a hole keeps its welder unless the split (which has counted the holes) has nobody else. Boarders,
        /// rescuers and every other role of their own are never drafted.
        /// </summary>
        private static float ShipLeaseSeconds(BoardLease held)
        {
            if (!Balanced || held.Kind is not (WorkKind.DamageDuty or WorkKind.Job)) { return float.PositiveInfinity; }
            if (held.Kind != WorkKind.DamageDuty) { return StationLeaseSeconds; }
            return held.Offer.HasClock && held.Offer.Clock < SealGuard.Settings.Force ? 4f * StationLeaseSeconds : 2f * StationLeaseSeconds;
        }

        /// <summary>Round start: no fire, nothing measured.</summary>
        private static void ResetBalance()
        {
            lastIncoming = monsterAt = double.NegativeInfinity;
            reachedAt.Clear();
            enemyTurrets.Clear();
            monsterLeft.Clear();
            monsterWork = monsterDone = gunSpent = 0f;
            facts = default;
            forecast = default;
            fireSince = balanceAt = double.NaN;
            underFire = callOff = false;
            seats = default;
            seatsWanted = 0;
            ResetFireReport();
        }
    }
}
