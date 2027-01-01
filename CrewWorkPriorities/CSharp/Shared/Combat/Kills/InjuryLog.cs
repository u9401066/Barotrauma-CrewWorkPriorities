using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 受傷紀錄 (who hurt whom, 2.20.0). In play a crewman took a torso gunshot while five bots crowded a ballast tank
    /// shooting a scurrywag, and the log never said who shot him: the infection that killed him 20 minutes later could
    /// only be guessed back to friendly fire. Every hit on a crewmate by someone (or a weapon) is logged once per attacker
    /// and weapon every few seconds, with the weapon (the launcher for a projectile), the limb and the afflictions, and
    /// friendly fire is marked with what the shooter was doing (whom it fought, how far, whether in the same room). The
    /// close combat's shooters' rule reads it (a bot that just hit a crewmate in a crowd holds its fire a moment), and so do
    /// the scenarios. Fire, pressure and the like (no attacker, no weapon) aren't logged. Nothing is changed in the game here.
    /// </summary>
    internal static partial class InjuryLog
    {
        internal static Module Register() => new Module("受傷紀錄")
        {
            Sections = new[] { new SettingsSection("Injuries", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(Character), nameof(Character.ApplyAttack), typeof(InjuryLog), prefix: nameof(AttackPrefix), postfix: nameof(AttackPostfix),
                    args: new[] { typeof(Character), typeof(Vector2), typeof(Attack), typeof(float), typeof(Vector2), typeof(bool), typeof(Limb), typeof(float) });
                p.Patch(typeof(Character), nameof(Character.DamageLimb), typeof(InjuryLog), prefix: nameof(DamagePrefix), postfix: nameof(DamagePostfix),
                    args: new[] { typeof(Vector2), typeof(Limb), typeof(IEnumerable<Affliction>), typeof(float), typeof(bool), typeof(Vector2), typeof(Character),
                        typeof(float), typeof(bool), typeof(float), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            }
        };

        /// <summary>&lt;Injuries&gt;: the injury log.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>One line per victim, attacker and weapon at most this often (seconds); the hits between are counted.</summary>
            public static float Every = 5f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Every = r.Float("every", 5f, 0f, 60f);
            }
        }

        private sealed class Tally
        {
            public double LastLogged = double.NegativeInfinity;
            public int Hits;
            public float Damage;
        }

        /// <summary>The attack being applied (ApplyAttack calls DamageLimb within it): its weapon.</summary>
        private static ref Attack current => ref Mine.current;
        /// <summary>The character the attack in <see cref="current"/> is applied to.</summary>
        private static ref Character currentVictim => ref Mine.currentVictim;
        /// <summary>The attacker of the attack in <see cref="current"/>.</summary>
        private static ref Character currentAttacker => ref Mine.currentAttacker;
        private static Dictionary<(Character, Character, string), Tally> tallies => Mine.tallies;
        /// <summary>Friendly hits this round: shooter, victim, when.</summary>
        private static List<(Character Shooter, Character Victim, double At)> friendly => Mine.friendly;
        private static ref int logged => ref Mine.logged;
        /// <summary>The last one who hurt each crewmate, with what and when (2.21.2: a death report names the shooter; 2.21.3: the attacker itself too).</summary>
        private static Dictionary<Character, (Character By, string Who, string Weapon, bool Friendly, double At)> lastBy => Mine.lastBy;
        /// <summary>Who last hurt each crewmate among those not of the crew, and when (2.21.3: "hit by a non-friend in the last 10 s").</summary>
        private static Dictionary<Character, (Character By, double At)> hostileHit => Mine.hostileHit;
        /// <summary>
        /// When each (crewmate, attacker not of the crew) pair last hit (2.21.3 review: a crewmate's stray round right after the
        /// boarder's blow replaced the boarder in <see cref="lastBy"/>, so "hit by the enemy while standing aside" was missed).
        /// </summary>
        private static Dictionary<(Character Victim, Character By), (double At, bool Melee)> hitFrom => Mine.hitFrom;
        /// <summary>Hits by the crew on someone not of the crew this round, the newest last (2.21.3: the close combat's outcome monitors and the tangle scenario).</summary>
        private static List<(Character By, Character Victim, double At, bool Melee)> crewHits => Mine.crewHits;
        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-9): the crew's last hit on each one not of the crew: by whom, when and from how far (m;
        /// from the launcher for a projectile (Projectile.cs Launcher :104, set by Turret.cs :1124, Ref R120), a turret's round from the turret). The kill line reads it: a death long after
        /// the hit is a bleed-out at the hit's distance, not 「近身」 because the shooter walked up to the body.
        /// </summary>
        private static Dictionary<Character, (Character By, double At, float Metres)> lastCrewHit => Mine.lastCrewHit;

        /// <summary>
        /// 2.21.3: a crewmate hurt a crewmate: (shooter, victim, weapon), called in the hit's own frame (the positions are the
        /// hit's). The close combat's outcome monitor (M-A1, the twin of the "纏鬥中擊發" counter) listens.
        /// </summary>
        internal static Action<Character, Character, string> FriendlyHit;

        /// <summary>The treatment adapter must confirm the effect and its source before a hit can be ignored.</summary>
        internal static Func<Character, Character, Affliction, bool> TreatmentEffect;

        /// <summary>Attacks, damage and mixed effects always go through the usual injury checks.</summary>
        internal static bool IsPassiveTreatment(Character patient, Character actor, bool attack, float damage, IReadOnlyList<Affliction> effects)
            => !attack && damage == 0f && effects?.Count == 1 && TreatmentEffect?.Invoke(patient, actor, effects[0]) == true;

        /// <summary>Friendly hits this round (the close combat's rules and the test harness read it).</summary>
        internal static int FriendlyHits { get => Mine.FriendlyHits; private set => Mine.FriendlyHits = value; }
        /// <summary>B2 (2.26.0): hits of a guest aboard on the crew this round.</summary>
        internal static int GuestHits { get => Mine.GuestHits; private set => Mine.GuestHits = value; }

        /// <summary>The round report's line: the crew's hits on its own, and the guests' on the crew.</summary>
        internal static string RoundLine() => Settings.Enabled ? $"誤傷 {FriendlyHits} 次、客人打到我們 {GuestHits} 次" : "";

        /// <summary>The attack being applied (ApplyAttack prefix): its victim and attacker too (8C-9, review combat-1).</summary>
        public static void AttackPrefix(Character __instance, Character attacker, Attack attack)
        {
            current = attack;
            currentVictim = __instance;
            currentAttacker = attacker;
        }

        /// <summary>The attack is over.</summary>
        public static void AttackPostfix()
        {
            current = null;
            currentVictim = null;
            currentAttacker = null;
        }

        /// <summary>The real hits of the attack being logged (reused; main thread only).</summary>
        private static readonly List<Affliction> realHits = new List<Affliction>();

        /// <summary>The afflictions of a hit that count (strength 1 or more, not a buff), into <see cref="realHits"/>.</summary>
        private static List<Affliction> Real(IReadOnlyList<Affliction> all)
        {
            realHits.Clear();
            if (all == null) { return realHits; }
            for (int i = 0; i < all.Count; i++) { if (all[i].Strength >= 1f && !all[i].Prefab.IsBuff) { realHits.Add(all[i]); } }
            return realHits;
        }

        /// <summary>The strongest affliction of a hit that counts (null: none).</summary>
        private static Affliction Worst(IReadOnlyList<Affliction> all)
        {
            Affliction worst = null;
            foreach (var a in Real(all)) { if (worst == null || a.Strength > worst.Strength) { worst = a; } }
            return worst;
        }

        /// <summary>The four strongest hits in words, for the log line (only when a line is written).</summary>
        private static string HitWords(List<Affliction> hits) =>
            string.Join("、", hits.OrderByDescending(a => a.Strength).Take(4).Select(a => $"{a.Prefab.Name.Value} {a.Strength:0.#}"));

        public static void DamagePostfix(Character __instance, Limb hitLimb, Character attacker, AttackResult __result, bool __runOriginal, bool __state)
        {
            // Recheck 3 (r3c-1): the hit outside an attack (a blast) is over.
            if (__state) { directVictim = directAttacker = null; }
            // 2.22.2 (C0, §11.4): Observe: whether another mod skipped the original is counted (K1), the base runs as before.
            Compat.Seen("Character.DamageLimb", __runOriginal);
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
                var victim = __instance;
                if (victim == null || victim.Removed) { return; }
                // 2.22.2 (SPEC-2.22.2 §5 P3): this runs for every limb hit in the level, monster on monster too. Both branches
                // below need a human (an attacking one for an enemy victim, a human victim of ours): nothing else gets past them.
                if (!victim.IsHuman && attacker?.IsHuman != true) { return; }
                var source = current?.SourceItem;
                // B2 (2.26.0): the guests of the ship (an escort mission's own): what hurts them is written down as for the crew, and what they do
                // to us is friendly fire. A guest's bolt read as an enemy's hit, and nobody could find out who had wounded one of them.
                bool guest = Passengers.IsOrWasPassenger(victim) && HomeScope.IsAtHome(victim);
                bool byGuest = attacker != null && attacker != victim && Passengers.IsOrWasPassenger(attacker);
                // 2.21.3: the crew's hits on an enemy (who hit what, melee or not), nothing logged.
                if (!Sides.IsCrew(victim) && !guest)
                {
                    if (attacker != null && attacker != victim && attacker.IsHuman && Sides.IsCrew(attacker) && __result.Damage > 0f) { CrewHit(attacker, victim, source); }
                    return;
                }
                if (!victim.IsHuman) { return; }
                if (attacker == null && source == null)
                {
                    // Nobody and nothing behind it, out in the water: the level itself (spikes, vents...). The spot is learnt (2.20.4).
                    if (victim.CurrentHull == null && victim.Submarine == null && __result.Damage >= 3f)
                    {
                        string hurt = Worst(__result.Afflictions)?.Prefab.Name.Value;
                        LevelDangers.Learn(victim, hurt == null ? "地形" : $"地形（{hurt}）");
                    }
                    return;
                }
                // 2.22.2 (R19): the real hits into one reused list, no query per limb hit.
                if (IsPassiveTreatment(victim, attacker, current != null, __result.Damage, __result.Afflictions)) { return; }
                var hits = Real(__result.Afflictions);
                if (hits.Count == 0 && __result.Damage < 1f) { return; }
                string weapon = Weapon(source, attacker);
                double now = GameClock.Now;
                var key = (victim, attacker, weapon);
                if (!tallies.TryGetValue(key, out var tally))
                {
                    if (tallies.Count > 256) { tallies.Clear(); }
                    tallies[key] = tally = new Tally();
                }
                tally.Hits++;
                tally.Damage += __result.Damage;
                bool byCrew = attacker != null && attacker != victim && Sides.IsCrew(attacker);
                bool friendlyFire = attacker != null && attacker != victim && attacker.IsHuman && (attacker.TeamID == victim.TeamID || byGuest || (guest && byCrew));
                if (attacker != null && attacker != victim)
                {
                    if (lastBy.Count > 128) { lastBy.Clear(); }
                    lastBy[victim] = (attacker, attacker.Name, weapon, friendlyFire, now);
                    // Who hurt the crew among its enemies (a guest is none, and a guest isn't crew): the stand-aside rule, surgery and the vessels read it.
                    if (!byCrew && !byGuest && !guest)
                    {
                        if (hostileHit.Count > 128) { hostileHit.Clear(); }
                        hostileHit[victim] = (attacker, now);
                        if (hitFrom.Count > 256) { hitFrom.Clear(); }
                        // Melee (the stand-aside rule asks): see MeleeHit (review fix 2: a blast from afar was a melee hit).
                        hitFrom[(victim, attacker)] = (now, MeleeHit(attacker, victim, source));
                    }
                }
                // 2.22.2 M3: the shooter's kept lane verdict goes at once (CloseCombat.GateCache.cs), a guest's too.
                if (friendlyFire) { CloseCombat.ForgetGate(attacker); }
                if (byGuest && !guest) { GuestHits++; }
                // The counts, the minds and the close combat's monitor are about the crew's own hits on the crew.
                if (friendlyFire && !byGuest && !guest)
                {
                    FriendlyHits++;
                    friendly.Add((attacker, victim, now));
                    if (friendly.Count > 200) { friendly.RemoveAt(0); }
                    // 2.21.0 minds: the victim's stress, and its trust in a shooting bot (a player: stress only).
                    Minds.Feel(victim, MindEvent.FriendlyHit, attacker);
                    // 2.21.3: the close combat's monitor, in the hit's own frame (its own try: a listener never breaks the log).
                    try { FriendlyHit?.Invoke(attacker, victim, weapon); }
                    catch (Exception e) { ModLog.Error("InjuryLog.FriendlyHit", e); }
                }
                // R20 instance: one victim's tally, logged at most every Settings.Every
                if (now - tally.LastLogged < Settings.Every) { return; }
                int count = tally.Hits;
                float total = tally.Damage;
                tally.LastLogged = now;
                tally.Hits = 0;
                tally.Damage = 0f;
                logged++;
                string who = attacker == null ? "（沒有攻擊者）" : attacker == victim ? "自己" : attacker.Name;
                string limb = hitLimb == null ? "?" : LimbName(MedicalKnowledge.MainLimb(hitLimb.type));
                string what = hits.Count == 0 ? $"傷害 {total:0.#}" : HitWords(hits);
                string again = count > 1 ? $"｜{Settings.Every:0} 秒內 {count} 次" : "";
                Log.Line($"[CWP 受傷] {victim.Name} ← {who}（{(friendlyFire ? "誤傷！" : "")}{weapon}、{limb}、{what}）{again}" +
                    (friendlyFire ? $"｜誤傷提示：{Hint(attacker, victim)}{Barrel(source, victim)}" : ""), friendlyFire ? Color.OrangeRed : Color.Orange);
            }
            catch (Exception e) { ModLog.Error("InjuryLog.Damage", e); }
        }

        /// <summary>The weapon: the launcher of a projectile, the item itself, what the attacker holds, or "近戰／攻擊".</summary>
        private static string Weapon(Item source, Character attacker)
        {
            if (source?.GetComponent<Projectile>()?.Launcher is Item launcher && launcher != source) { return $"{launcher.Name}（{source.Name}）"; }
            if (source != null) { return source.Name; }
            if (attacker?.HeldItems.FirstOrDefault(Weapons.IsWeapon) is Item held) { return held.Name; }
            return attacker != null && !attacker.IsHuman ? $"{attacker.DisplayName} 的攻擊" : "近戰";
        }

        /// <summary>2.26.1: where the victim is to the barrel of the turret that hit (empty: no turret's round), so that the next such hit shows what the lane test missed.</summary>
        private static string Barrel(Item source, Character victim)
        {
            if (source?.GetComponent<Projectile>()?.Launcher?.GetComponent<Turret>() is not Turret gun) { return ""; }
            var off = victim.WorldPosition - gun.GetFiringPosition();
            var dir = gun.GetFiringDirection();
            float along = Vector2.Dot(off, dir);
            return $"；{FiringLanes.Where(along)}、離射線 {(off - dir * along).Length() / 100f:0.#} 公尺";
        }

        /// <summary>What the shooter was doing when it hit a crewmate: whom it fought, how far, the same room or not.</summary>
        private static string Hint(Character shooter, Character victim)
        {
            float meters = Vector2.Distance(shooter.WorldPosition, victim.WorldPosition) / 100f;
            string doing = shooter.AIController is HumanAIController ai
                ? ai.ObjectiveManager.Objectives.OfType<AIObjectiveCombat>().FirstOrDefault(o => o.Enemy != null && !o.Abandon) is AIObjectiveCombat combat
                    ? $"正在打 {combat.Enemy.DisplayName}（離射手 {Vector2.Distance(shooter.WorldPosition, combat.Enemy.WorldPosition) / 100f:0.#} 公尺）"
                    : $"在做 {Executor.Trips.Describe(ai.ObjectiveManager.CurrentObjective)}"
                : shooter.IsPlayer ? "玩家" : "?";
            string room = shooter.CurrentHull != null && shooter.CurrentHull == victim.CurrentHull ? $"同一間 {Storage.HullName(victim.CurrentHull)}" : $"{Storage.HullName(shooter.CurrentHull)} → {Storage.HullName(victim.CurrentHull)}";
            int recent = FriendlyHitsBy(shooter, 60.0);
            return $"{shooter.Name} {doing}，{victim.Name} 離射手 {meters:0.#} 公尺、{room}{(recent > 1 ? $"；這個射手 60 秒內誤傷 {recent} 次" : "")}";
        }

        /// <summary>
        /// Who last hurt this crewmate within <paramref name="seconds"/> (null: nobody known): "被 X 誤傷（武器）" or
        /// "被 X 打中（武器）". 12-10: a crewmate died of a gunshot and nobody could tell whose.
        /// </summary>
        internal static string WhoHit(Character victim, double seconds)
        {
            if (victim == null || !lastBy.TryGetValue(victim, out var hit) || GameClock.Now - hit.At > seconds) { return null; }
            return $"被 {hit.Who} {(hit.Friendly ? "誤傷" : "打中")}（{hit.Weapon}）";
        }

        /// <summary>
        /// Who last hurt this crewmate and when (2.21.3; false: nobody known this round). The stand-aside latch reads it: a
        /// bot hit by the enemy it stood aside from defends itself.
        /// </summary>
        internal static bool LastHitBy(Character victim, out Character attacker, out double at)
        {
            attacker = null;
            at = double.NegativeInfinity;
            if (victim == null || !lastBy.TryGetValue(victim, out var hit)) { return false; }
            attacker = hit.By;
            at = hit.At;
            return true;
        }

        /// <summary>When this crewmate was last hurt by someone not of the crew (negative infinity: not this round).</summary>
        internal static double LastHostileHit(Character c) =>
            c != null && hostileHit.TryGetValue(c, out var hit) ? hit.At : double.NegativeInfinity;

        /// <summary>Who not of the crew last hurt this crewmate and when (false: nobody this round); a friendly hit doesn't replace it.</summary>
        internal static bool LastHostileHitBy(Character c, out Character attacker, out double at)
        {
            attacker = null;
            at = double.NegativeInfinity;
            if (c == null || !hostileHit.TryGetValue(c, out var hit)) { return false; }
            attacker = hit.By;
            at = hit.At;
            return true;
        }

        /// <summary>When <paramref name="attacker"/> (not of the crew) last hurt <paramref name="victim"/> (negative infinity: not this round).</summary>
        internal static double LastHitFrom(Character victim, Character attacker) => LastHitFrom(victim, attacker, out _);

        /// <summary>As <see cref="LastHitFrom(Character, Character)"/>, and whether that hit was melee (no projectile: a blade, a blow, a bite).</summary>
        internal static double LastHitFrom(Character victim, Character attacker, out bool melee)
        {
            melee = false;
            if (victim == null || attacker == null || !hitFrom.TryGetValue((victim, attacker), out var hit)) { return double.NegativeInfinity; }
            melee = hit.Melee;
            return hit.At;
        }

        /// <summary>The crew's hits on enemies since <paramref name="since"/> (the outcome monitors read them once a second).</summary>
        internal static IEnumerable<(Character By, Character Victim, double At, bool Melee)> CrewHitsSince(double since)
        {
            for (int i = crewHits.Count - 1; i >= 0 && crewHits[i].At > since; i--) { yield return crewHits[i]; }
        }

        /// <summary>A hit this close (px) with no attack behind it (a weapon's status effect, a blast) counts as hand to hand.</summary>
        private const float CloseHit = 160f;

        /// <summary>
        /// The hit was hand to hand (2.21.3 review fix 2): within an attack (ApplyAttack), a limb's own attack (a fist, a bite)
        /// or a melee weapon's; without one (a blast, a status effect: vanilla's Explosion calls DamageLimb directly) only when
        /// the attacker stood within 160 px. A grenade or an explosive round from across the room is no melee hit, so it no
        /// longer lets a stood-aside non-fighter swing back (and re-routes its retreat instead).
        /// </summary>
        private static bool MeleeHit(Character attacker, Character victim, Item source)
        {
            if (current != null) { return source == null || (source.GetComponent<MeleeWeapon>() != null && source.GetComponent<Projectile>() == null); }
            return attacker != null && Vector2.DistanceSquared(attacker.WorldPosition, victim.WorldPosition) < CloseHit * CloseHit;
        }

        /// <summary>One hit by the crew on an enemy: melee as <see cref="MeleeHit"/> says, and (no attack behind it) what the attacker holds isn't a gun.</summary>
        private static void CrewHit(Character attacker, Character victim, Item source)
        {
            var weapon = source ?? attacker.HeldItems.FirstOrDefault(Weapons.IsWeapon);
            bool melee = MeleeHit(attacker, victim, source) && (current != null || weapon?.GetComponent<RangedWeapon>() == null);
            crewHits.Add((attacker, victim, GameClock.Now, melee));
            if (crewHits.Count > 400) { crewHits.RemoveRange(0, 100); }
            var launcher = source?.GetComponent<Projectile>()?.Launcher;
            float metres = Vector2.Distance(launcher?.WorldPosition ?? attacker.WorldPosition, victim.WorldPosition) * Physics.DisplayToRealWorldRatio;
            lastCrewHit[victim] = (attacker, GameClock.Now, metres);
        }

        /// <summary>8C-9: the crew's last hit on <paramref name="victim"/> (one not of the crew): by whom, when, from how many metres. False: none this round.</summary>
        internal static bool LastCrewHit(Character victim, out Character by, out double at, out float metres)
        {
            by = null;
            at = double.NegativeInfinity;
            metres = 0f;
            if (victim == null || !lastCrewHit.TryGetValue(victim, out var hit)) { return false; }
            (by, at, metres) = hit;
            return true;
        }

        /// <summary>How many crewmates the shooter hit in the last <paramref name="seconds"/> (for the friendly-fire rules).</summary>
        internal static int FriendlyHitsBy(Character shooter, double seconds)
        {
            double now = GameClock.Now;
            return friendly.Count(f => f.Shooter == shooter && now - f.At <= seconds);
        }

        private static string LimbName(LimbType limb) => limb switch
        {
            LimbType.Head => "頭部",
            LimbType.Torso => "軀幹",
            LimbType.LeftArm => "左手",
            LimbType.RightArm => "右手",
            LimbType.LeftLeg => "左腳",
            LimbType.RightLeg => "右腳",
            _ => limb.ToString(),
        };

        public static string Summary()
        {
            if (!Settings.Enabled) { return "受傷紀錄：關閉"; }
            var pairs = friendly.GroupBy(f => (f.Shooter, f.Victim)).Select(g => $"{g.Key.Shooter?.Name}→{g.Key.Victim?.Name} ×{g.Count()}").Take(5).ToList();
            return $"受傷紀錄：本回合 {logged} 筆、誤傷 {FriendlyHits} 次{(pairs.Count > 0 ? $"（{string.Join("、", pairs)}）" : "")}、客人打到我們 {GuestHits} 次";
        }
    }
}
