using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// MELEE_ASSIST (2.21.3): a front-line shooter held by a tangle, carrying a usable melee weapon, fit, within
    /// &lt;CombatFixes assistrange&gt; and on the far side of the enemy from everyone wrapped up with it, puts the gun away
    /// (its weapon priority × 0.1) and takes one more melee slot than <see cref="Settings.MeleeSlots"/> (only one assist per
    /// enemy, IA3). It keeps the melee weapon at least &lt;CombatFixes meleestick&gt; seconds (IA4) unless the enemy is gone or
    /// it drops below 35 % (then it is asked aside itself). SwingBlocked still holds any swing that would cross a crewmate;
    /// review fix 1: the assist starts only when a swing from where it would stand could go, the slot is free, and (a weak
    /// weapon) vanilla calls the enemy close, and it ends when its swings keep being refused. Also NO_MELEE's refusal line
    /// and the swing counts the monitors read.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>Per melee prefab: usable for an assist, and why not (or the 3 m limit of a weak one). Kept for the round's content.</summary>
        private static readonly Dictionary<ItemPrefab, (bool Usable, string Why)> assistKinds = new Dictionary<ItemPrefab, (bool, string)>();

        /// <summary>
        /// A melee weapon a shooter may assist with, by its prefab (read once): a MeleeWeapon with a combat priority above 0,
        /// not a repair tool, not thrown. <paramref name="why"/>: why not, or the limit of a weak one (null: fully usable).
        /// The live check classifies every loaded prefab with this (S-CC 1).
        /// </summary>
        internal static bool AssistUsable(ItemPrefab prefab, out string why)
        {
            why = "沒有物品";
            if (prefab == null) { return false; }
            if (assistKinds.TryGetValue(prefab, out var known))
            {
                why = known.Why;
                return known.Usable;
            }
            var result = ClassifyMelee(prefab.ConfigElement?.Element);
            if (assistKinds.Count > 4096) { assistKinds.Clear(); }
            assistKinds[prefab] = result;
            why = result.Why;
            return result.Usable;
        }

        /// <summary>The prefab's own elements: a MeleeWeapon and its combat priority; a RepairTool or Throwable rules it out.</summary>
        private static (bool Usable, string Why) ClassifyMelee(XElement root)
        {
            if (root == null) { return (false, "沒有設定"); }
            bool Has(string name) => root.Elements().Any(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
            var melee = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("MeleeWeapon", StringComparison.OrdinalIgnoreCase));
            if (melee == null) { return (false, "沒有近戰元件"); }
            if (Has("RepairTool")) { return (false, "是修理工具"); }
            if (Has("Throwable")) { return (false, "投擲物"); }
            var attr = melee.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("combatpriority", StringComparison.OrdinalIgnoreCase));
            float priority = attr != null && float.TryParse(attr.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float p) ? p : 0f;
            if (priority <= 0f) { return (false, "戰鬥值 0（原版不拿它打）"); }
            return (true, priority < WeakMelee ? $"戰鬥值 {priority:0} 低於 {WeakMelee:0}：3 公尺內才換手（更遠原版會去找更好的武器）" : null);
        }

        /// <summary>
        /// The best melee weapon the shooter carries for an assist (in its hands or slots), or null. A stun baton with a flat
        /// battery doesn't count (vanilla rates it by its bare damage then, below the gun: review fix).
        /// </summary>
        private static Item AssistWeapon(Character s) =>
            s.Inventory?.AllItems.Where(i => i.Condition > 0f && AssistUsable(i.Prefab, out _) && i.GetComponent<MeleeWeapon>() is MeleeWeapon m &&
                    (!i.HasTag(Tags.StunnerItem) || AIObjectiveCombat.CanMeleeStunnerStun(m)))
                .OrderByDescending(i => i.GetComponent<MeleeWeapon>().CombatPriority).FirstOrDefault();

        /// <summary>The assist's range for this weapon: &lt;CombatFixes assistrange&gt;, at most 300 px for a weak one.</summary>
        private static float AssistReach(Item melee) =>
            Weak(melee) ? Math.Min(Fixes.AssistRange.Value, 300f) : Fixes.AssistRange.Value;

        /// <summary>A weak melee weapon: below 30 combat priority vanilla goes to fetch a better weapon once the enemy isn't close.</summary>
        private static bool Weak(Item melee) => (melee?.GetComponent<MeleeWeapon>()?.CombatPriority ?? 0f) < WeakMelee;

        /// <summary>
        /// Vanilla's own "enemy close" (AIObjectiveCombat.IsEnemyClose: another room more than 100 px up or down is never
        /// close; a seen room by the horizontal distance; else straight): a weak weapon's assist holds only while it says yes
        /// (review fix: beyond it vanilla's TryArm dropped the fight to fetch another weapon).
        /// </summary>
        private static bool VanillaClose(Character s, Character e, float margin)
        {
            var combat = CombatRoles.CurrentCombats(s).FirstOrDefault(o => o.Enemy == e);
            return combat != null ? combat.IsEnemyClose(margin) : Vector2.DistanceSquared(s.WorldPosition, e.WorldPosition) < margin * margin;
        }

        /// <summary>
        /// The swing from the far side would go (review fix): <see cref="SwingBlockedFrom"/> from where the helper would stand,
        /// at 80 % of the weapon's range on its own side of the enemy. The crewmate that would block it, or null.
        /// </summary>
        private static Character AssistSwingBlocked(Character s, Character e, Item melee)
        {
            var weapon = melee.GetComponent<MeleeWeapon>();
            if (weapon == null || s.AnimController == null) { return null; }
            float side = Math.Sign(s.WorldPosition.X - e.WorldPosition.X);
            if (side == 0f) { side = -s.AnimController.Dir; }
            var at = new Vector2(e.WorldPosition.X + side * weapon.Range * 0.8f, s.WorldPosition.Y);
            return SwingBlockedFrom(s, e, weapon, s.AnimController.AimSourceWorldPos + (at - s.WorldPosition), -side, assist: true);
        }

        /// <summary>MELEE_ASSIST's entry: every condition, with the first that fails in <paramref name="why"/>.</summary>
        private static bool AssistAllowed(Character s, Character e, IReadOnlyList<Character> tangle, out Item melee, out string why)
        {
            melee = null;
            if (!Fixes.MeleeAssist.On) { why = "關"; return false; }
            if (tangle.Count == 0) { why = "沒有人纏鬥"; return false; }
            if (!CombatRoles.FrontLine(s, out why)) { return false; }
            melee = AssistWeapon(s);
            if (melee == null) { why = "沒有近戰武器"; return false; }
            if (Vector2.Distance(s.WorldPosition, e.WorldPosition) > AssistReach(melee)) { why = "太遠"; return false; }
            if (s.Vitality < AssistFit * Math.Max(1f, s.MaxVitality)) { why = "自己受傷"; return false; }
            if (!CombatRoles.FarSide(s, e)) { why = "在同一側"; return false; }
            if (stances.Any(kv => kv.Key != s && kv.Value.Enemy == e && kv.Value.Stance == Stance.Assist)) { why = "已經有人幫忙"; return false; }
            // Review fixes: the slot it would take, vanilla's closeness for a weak weapon, and a swing that could go at all.
            if (SlotTaken(s, e, Timing.TotalTime, assist: true)) { why = "近戰名額滿"; return false; }
            if (Weak(melee) && !VanillaClose(s, e, 300f)) { why = "弱武器，原版不算近"; return false; }
            if (AssistSwingBlocked(s, e, melee) is Character mate) { why = $"揮擊會被 {mate.Name} 擋"; return false; }
            why = null;
            return true;
        }

        /// <summary>Starts an assist: the weapons are chosen again at once, a line, counted.</summary>
        private static void StartAssist(Character s, Character e, ShooterRec rec, IReadOnlyList<Character> tangle, Item melee, double now)
        {
            if (rec.Stance == Stance.Flank) { EndFlank(rec); }
            rec.Stance = Stance.Assist;
            rec.Since = now;
            rec.Swings = rec.Refused = 0;
            rec.AwaySince = rec.FarLostSince = rec.RefusedSince = double.NegativeInfinity;
            foreach (var combat in CombatRoles.CurrentCombats(s).Where(o => o.Enemy == e)) { combat.checkWeaponsTimer = 0f; }
            string mates = string.Join("、", tangle.Select(t => t.Name));
            SayLine(s, Talk.Report, "combat.assist", "我上去幫[name]！", 20f, ("name", tangle[0].Name));
            Coordinate(Rule.Assist, s, $"{e.DisplayName}，用 {melee.Name} 幫 {mates}", at: now);
        }

        /// <summary>
        /// The assist's exits: under 35 % at any time (asked aside); a weak weapon once vanilla no longer calls the enemy close;
        /// swings refused for 3 s in a row or none at all within the minimum time (STANDOFF, "換近戰被擋"); else only after
        /// the minimum time: the enemy too far for 2 s, not on the far side for 3 s (STANDOFF), nobody left wrapped up with it
        /// (its gun again, the old rules). An exit other than the minimum time's keeps it from assisting again for 10 s.
        /// </summary>
        private static void AssistExits(Character s, Character e, ShooterRec rec, IReadOnlyList<Character> tangle, double now)
        {
            if (s.Vitality < AssistQuit * Math.Max(1f, s.MaxVitality))
            {
                rec.NoAssistUntil = now + 10.0;
                EndStance(s, "受傷", now);
                Ask(s, e, s, "幫忙時受傷", 5.0, now);
                return;
            }
            var weapon = AssistWeapon(s);
            if (weapon != null && Weak(weapon) && !VanillaClose(s, e, 300f))
            {
                rec.NoAssistUntil = now + 10.0;
                Audit.Count(Coord, "換近戰結束：弱武器太遠");
                EndStance(s, "弱武器太遠", now);
                return;
            }
            bool refused = rec.RefusedSince != double.NegativeInfinity && now - rec.RefusedSince >= 3.0;
            if (refused || (rec.Swings == 0 && now - rec.Since >= Fixes.MeleeStick.Value))
            {
                rec.NoAssistUntil = now + 10.0;
                if (rec.Combat != null) { rec.Combat.checkWeaponsTimer = 0f; }
                Audit.Count(Coord, "換近戰被擋");
                SetStance(s, rec, Fixes.Standoff.On ? Stance.Standoff : Stance.Hold, $"換近戰被擋（{(refused ? "連續 3 秒揮不出去" : "一下都沒揮到")}，被擋 {rec.Refused} 次）", now);
                return;
            }
            if (now - rec.Since < Fixes.MeleeStick.Value) { return; }
            float d = Vector2.Distance(s.WorldPosition, e.WorldPosition);
            var melee = AssistWeapon(s);
            if (melee == null || d > 1.5f * AssistReach(melee))
            {
                if (rec.AwaySince == double.NegativeInfinity) { rec.AwaySince = now; }
                if (melee == null || now - rec.AwaySince >= 2.0) { EndStance(s, "太遠", now); }
                return;
            }
            rec.AwaySince = double.NegativeInfinity;
            if (tangle.Count == 0)
            {
                EndStance(s, "只剩自己", now);
                return;
            }
            // Review fix: a helper that no longer fights this enemy (an order, the casualty rule's retreat, another
            // target) gives the assist up, so it doesn't keep the one assist slot on the enemy.
            if (!CombatRoles.CurrentCombats(s).Any(o => o.Enemy == e && o.Mode != AIObjectiveCombat.CombatMode.Retreat))
            {
                rec.NoAssistUntil = now + 10.0;
                EndStance(s, "不打了", now);
                return;
            }
            if (!CombatRoles.FarSide(s, e))
            {
                if (rec.FarLostSince == double.NegativeInfinity) { rec.FarLostSince = now; }
                if (now - rec.FarLostSince >= 3.0)
                {
                    if (rec.Combat != null) { rec.Combat.checkWeaponsTimer = 0f; }
                    SetStance(s, rec, Fixes.Standoff.On ? Stance.Standoff : Stance.Hold, "不在另一側了", now);
                }
                return;
            }
            rec.FarLostSince = double.NegativeInfinity;
        }

        /// <summary>An assist's swing was refused (the slot or SwingBlocked): counted for M-A6.</summary>
        private static void AssistRefused(Character bot)
        {
            if (stances.TryGetValue(bot, out var rec) && rec.Stance == Stance.Assist)
            {
                rec.Refused++;
                if (rec.RefusedSince == double.NegativeInfinity) { rec.RefusedSince = Timing.TotalTime; }
            }
        }

        /// <summary>
        /// A melee swing went: an assist's swing is counted (M-A6) and its run of refusals ends. (2.21.3 review: IA2's leak
        /// list that was here asked the same question NO_MELEE had just answered, so it could never fire; M-A2 reads the
        /// injury log's melee hits instead.)
        /// </summary>
        private static void Swung(Character bot, Character enemy, bool assist, double now)
        {
            if (assist && stances.TryGetValue(bot, out var rec))
            {
                rec.Swings++;
                rec.RefusedSince = double.NegativeInfinity;
            }
        }

        /// <summary>
        /// A helper stood aside from the enemy it assists against (a peer's call-back, review fix 2): the assist ends at once
        /// with its own exit ("被叫退", counted), its slot freed, and no new assist on that enemy for 10 s.
        /// </summary>
        private static void EndAssistBy(Character s, Character e, string why, double now)
        {
            if (!stances.TryGetValue(s, out var rec) || rec.Stance != Stance.Assist || rec.Enemy != e) { return; }
            rec.NoAssistUntil = now + 10.0;
            Audit.Count(Coord, $"換近戰結束：{why}");
            EndStance(s, why, now);
        }

        /// <summary>No new assist per (shooter, enemy) before this (review fix 2: kept past the state record, which EndStance drops).</summary>
        private static readonly Dictionary<(Character, Character), double> assistAgain = new Dictionary<(Character, Character), double>();

        /// <summary>The last NO_MELEE count per (bot, enemy): one per 10 s (the refusal repeats every frame).</summary>
        private static readonly Dictionary<(Character, Character), double> noMeleeAt = new Dictionary<(Character, Character), double>();

        /// <summary>Forgets the assist's round records (round start).</summary>
        private static void ResetAssist()
        {
            noMeleeAt.Clear();
            assistKinds.Clear();
            assistAgain.Clear();
        }

        /// <summary>NO_MELEE refused a swing: "[CWP 協同] N 不近身（E 有武器，G 在開槍）" (10 s per bot), counted with it.</summary>
        private static void NoMeleeHeld(Character bot, Character enemy, double now)
        {
            if (noMeleeAt.TryGetValue((bot, enemy), out double last) && now - last < LogRepeat) { return; }
            if (noMeleeAt.Count > 64) { noMeleeAt.Clear(); }
            noMeleeAt[(bot, enemy)] = now;
            var shooter = CombatRoles.EngagerBesides(enemy, bot);
            Coordinate(Rule.NoMelee, bot, $"{enemy.DisplayName} 有武器，{shooter?.Name ?? "有人"} 在開槍", at: now);
        }
    }
}
