// target: CrewWorkPriorities/CSharp/Shared/Dev/DevTest.ReachSmoke.cs
// contract 2.21.0 (base commit; called from DevTest.Checks.cs and DevTest.LiveCheck). Owner after fan-out: WP9 farfire.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The smoke check of g1 far fire on this sub's real turrets and rounds: each turret's base range, loaded round and derived reach, flak never extended, AIRange always restored.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Lists every turret's reach and checks the restore invariant. Per turret on the sub (its loaded round, read live):
        /// a round that bursts or vanishes within 1 s (flak) is never extended (read from the live round's own status
        /// effects when one exists, else from every timed effect in its content, of any type); with a live round, the
        /// content the reach was derived from agrees with the game's parse of it (beam, beam range, muzzle speed) and the
        /// reach stays within 100 m; a hitscan round is extended. Then: no turret left at a range far fire raised it to, nothing inside a call now; no
        /// far shot went at anything but the flagged hostile; the held far shots are listed. Invasive only: one turret
        /// flagged for a real hostile out there runs one vanilla CrewAIOperate call: a target is kept and the range restored.
        /// </summary>
        private static void ReachSmoke(Submarine sub)
        {
            var turrets = Item.ItemList.Where(i => i.Submarine == sub && !i.Removed && i.GetComponent<Turret>() != null).ToList();
            int extended = 0;
            foreach (var item in turrets) { if (FarFireTurret(item)) { extended++; } }
            if (!liveRun) { Log($"射界：{turrets.Count} 座砲塔，{extended} 座的砲彈打得比原版 AI 射程遠（遠距開火{(TurretReach.Settings.Enabled ? "開" : "關")}）"); }
            FarFireRestored();
            FarFireTally();
            if (Invasive) { FarFireInvasive(); }
        }

        /// <summary>One turret: its line, and the checks on its loaded round. True when its reach is extended.</summary>
        private static bool FarFireTurret(Item item)
        {
            var turret = item.GetComponent<Turret>();
            string name = $"{item.Name}[{item.Prefab.Identifier}]";
            float mult = Math.Max(item.OffsetOnSelectedMultiplier, 0.01f);
            float baseRange = TurretReach.BaseRange(turret) * mult;
            var round = TurretReach.RoundOf(turret);
            if (round == null)
            {
                if (!liveRun) { Log($"射界：{name} 原本 {baseRange / 100f:0} 公尺｜沒有裝彈，略過"); }
                return false;
            }
            var rr = TurretReach.ReachOf(turret, round);
            bool extended = rr.Reach > baseRange;
            if (!liveRun)
            {
                Log($"射界：{name} 原本 {baseRange / 100f:0} 公尺｜彈 {round.Name}[{round.Identifier}]｜推得 {rr.Reach / 100f:0} 公尺（{rr.How}）｜{(extended ? "延伸" : "不延伸")}");
            }
            var live = LiveRound(turret, round);
            float burst = live != null ? LiveBurst(live) : ContentBurst(round);
            Check($"射界：{name} 的 {round.Name} 不是 1 秒內就爆開或消失的彈（閃焰砲類）就可以延伸",
                !(burst < 1f && extended), float.IsNaN(burst) ? "" : $"{burst:0.##} 秒就沒了，卻推得 {rr.Reach / 100f:0} 公尺（原本 {baseRange / 100f:0}）");
            // The reach is read from the round's content XML; the game's own parse of the live round must agree with it
            // (a variant, an inherited or misspelled attribute would otherwise go unnoticed), and stay within 100 m.
            if (live != null && rr.Reach > 0f)
            {
                string mismatch = live.Hitscan != rr.Hitscan ? $"光束：內容 {rr.Hitscan}、遊戲 {live.Hitscan}"
                    : rr.Hitscan ? (Math.Abs(Math.Min(live.HitScanMaxRange, 50000f) - rr.Travel) > 1f ? $"光束射程：內容 {rr.Travel / 100f:0} 公尺、遊戲 {live.HitScanMaxRange / 100f:0} 公尺" : null)
                    : Math.Abs((turret.LaunchImpulse + live.LaunchImpulse) * 100f - rr.Speed) > 1f ? $"初速：內容 {rr.Speed / 100f:0.#}、遊戲 {turret.LaunchImpulse + live.LaunchImpulse:0.#} 公尺/秒" : null;
                if (mismatch == null && rr.Reach > TurretReach.MaxReach) { mismatch = $"推得 {rr.Reach / 100f:0} 公尺，超過原版考慮範圍 100 公尺"; }
                Check($"射界：{name} 的 {round.Name} 推得的射程和遊戲讀到的砲彈一致、不超過 100 公尺", mismatch == null, mismatch ?? "");
            }
            bool hitscan = live?.Hitscan ?? string.Equals(TurretReach.ProjectileElement(round)?.Attributes()
                .FirstOrDefault(a => a.Name.LocalName.Equals("hitscan", StringComparison.OrdinalIgnoreCase))?.Value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
            // A depth charge launcher keeps vanilla's range whatever it holds.
            bool launcher = FieldsOfFire.Classify(item.Prefab, turret.RotationLimits) == GunKind.DepthCharge;
            if (hitscan && !launcher && baseRange < TurretReach.MaxReach)
            {
                Check($"射界：{name} 的光束彈 {round.Name} 延伸到原版 AI 射程以外", extended, $"推得 {rr.Reach / 100f:0} 公尺、原本 {baseRange / 100f:0} 公尺（{rr.How}）");
            }
            return extended;
        }

        /// <summary>A live instance of the round (loaded in the turret, or the last one fired), or null.</summary>
        private static Projectile LiveRound(Turret turret, ItemPrefab round)
        {
            foreach (var p in turret.GetLoadedProjectiles())
            {
                if (p?.Item?.Prefab == round) { return p; }
            }
            return turret.lastProjectile?.Item?.Prefab == round ? turret.lastProjectile : null;
        }

        /// <summary>Seconds until a live round's own delayed effects remove it or zero its condition (NaN: none), from the game's parsed effects.</summary>
        private static float LiveBurst(Projectile p)
        {
            float life = p.DeactivationTime > 0f ? p.DeactivationTime : float.NaN;
            foreach (var component in p.Item.Components)
            {
                if (component.statusEffectLists == null) { continue; }
                foreach (var list in component.statusEffectLists)
                {
                    if (list.Key == ActionType.OnImpact || list.Key == ActionType.OnBroken || list.Key == ActionType.OnUse) { continue; }
                    foreach (var effect in list.Value)
                    {
                        if (effect is not DelayedEffect delayed || delayed.delay <= 0f) { continue; }
                        bool removes = effect.removeItem || effect.PropertyEffects.Any(pe => pe.propertyName == "condition" && pe.value is float v && v <= -100f);
                        if (removes) { life = float.IsNaN(life) ? delayed.delay : Math.Min(life, delayed.delay); }
                    }
                }
            }
            return life;
        }

        /// <summary>The same from the content: every timed status effect of the round, of any type but impact, break and use.</summary>
        private static float ContentBurst(ItemPrefab round)
        {
            float life = float.NaN;
            var root = round.ConfigElement?.Element;
            if (root == null) { return life; }
            foreach (var e in root.Descendants().Where(e => e.Name.LocalName.Equals("StatusEffect", StringComparison.OrdinalIgnoreCase)))
            {
                string type = FarAttr(e, "type") ?? "";
                if (type.Equals("OnImpact", StringComparison.OrdinalIgnoreCase) || type.Equals("OnBroken", StringComparison.OrdinalIgnoreCase) || type.Equals("OnUse", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (!float.TryParse(FarAttr(e, "delay"), NumberStyles.Float, CultureInfo.InvariantCulture, out float delay) || delay <= 0f) { continue; }
                bool removes = e.Descendants().Any(c => c.Name.LocalName.Equals("Remove", StringComparison.OrdinalIgnoreCase) || c.Name.LocalName.Equals("RemoveItem", StringComparison.OrdinalIgnoreCase)) ||
                    (float.TryParse(FarAttr(e, "condition"), NumberStyles.Float, CultureInfo.InvariantCulture, out float c) && c <= -100f);
                if (removes) { life = float.IsNaN(life) ? delay : Math.Min(life, delay); }
            }
            return life;
        }

        private static string FarAttr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        /// <summary>The restore invariant on every turret far fire touched this round (outside any CrewAIOperate call now).</summary>
        private static void FarFireRestored()
        {
            var bad = new List<string>();
            int n = 0;
            foreach (var (turret, name, baseRange, raisedTo, inCall) in TurretReach.Touched())
            {
                if (turret.Removed) { continue; }
                n++;
                float now = turret.GetComponent<Turret>()?.AIRange ?? baseRange;
                if (inCall) { bad.Add($"{name ?? turret.Name}：還在呼叫中"); }
                else if (raisedTo != baseRange && now == raisedTo) { bad.Add($"{name ?? turret.Name}：AI 射程停在 {now / 100f:0} 公尺（原本 {baseRange / 100f:0}）"); }
            }
            Check($"射界：遠距開火延伸過的砲塔在呼叫外都回到原本的 AI 射程（{n} 座）", bad.Count == 0, string.Join("；", bad));
            var leaks = TurretReach.Leaks().ToList();
            Check("射界：本回合每秒的還原檢查沒有抓到停在延伸射程的砲塔", leaks.Count == 0, string.Join("；", leaks));
        }

        /// <summary>This round's far shots: every one went at the flagged hostile; the held ones are listed.</summary>
        private static void FarFireTally()
        {
            var (shots, farthest, unsteady, held, stray) = TurretReach.Tally();
            Check("射界：本回合的遠距開火都打向被標記的敵人", stray.Count == 0, string.Join("、", stray.Select(p => $"{p.Key} {p.Value} 發")));
            if (liveRun) { return; }
            string heldText = held.Count == 0 ? "無" : string.Join("、", held.Select(p => $"{p.Key} {p.Value} 次"));
            Log($"射界：本回合遠距開火 {shots} 發（最遠 {farthest / 100f:0} 公尺）、瞄準未穩停火 {unsteady} 次、不是標記目標而停火：{heldText}");
            var now = TurretReach.Flagged().ToList();
            if (now.Count > 0) { Log($"射界：現在標記中：{string.Join("、", now.Select(f => $"{f.Turret.Name} → {f.Hostile.DisplayName} {Vector2.Distance(f.Turret.WorldPosition, f.Hostile.WorldPosition) / 100f:0} 公尺"))}"); }
        }

        /// <summary>
        /// Invasive (dev harness): a seated CWP gunner's turret is flagged for a real hostile out there beyond its base range
        /// and within its round's reach, and one vanilla CrewAIOperate call runs: vanilla keeps a target, and the AI range is
        /// the base again afterwards. Skipped (said, not failed) when no such turret and hostile exist.
        /// </summary>
        private static void FarFireInvasive()
        {
            foreach (var g in Gunnery.Guns)
            {
                if (g?.Turret == null || g.Item.Removed || g.Gunner == null || g.Objective == null || !g.Gunner.IsAnySelectedItem(g.Controller.Item)) { continue; }
                // Vanilla returns before its target search without power, ammo or with a sub-objective (reloading): no test there.
                if (!g.Turret.HasPowerToShoot() || g.Turret.AIMaxActiveProjectilesReached || TurretAmmo.IsEmpty(g.Item) || g.Objective.SubObjectives.Any()) { continue; }
                var round = TurretReach.RoundOf(g.Turret);
                if (round == null) { continue; }
                var rr = TurretReach.ReachOf(g.Turret, round);
                float mult = Math.Max(g.Item.OffsetOnSelectedMultiplier, 0.01f);
                float before = g.Turret.AIRange;
                if (rr.Reach <= before * mult) { continue; }
                // The one the flag step expects vanilla's own search to pick at the raised range, with nothing targeted yet.
                var previous = g.Turret.currentTarget;
                g.Turret.currentTarget = null;
                var hostile = TurretReach.PickAt(g.Turret, g.Gunner, rr.Reach);
                float d = hostile == null ? 0f : Vector2.Distance(hostile.WorldPosition, g.Item.WorldPosition);
                if (hostile == null || hostile.CurrentHull != null || d <= before * mult || d > rr.Reach || !g.Turret.IsWithinAimingRadius(hostile.WorldPosition))
                {
                    g.Turret.currentTarget = previous;
                    continue;
                }
                g.Turret.aiFindTargetTimer = 0f;
                TurretReach.FakeFlag(g, hostile, rr.Reach, rr);
                try { g.Turret.CrewAIOperate(1f / 60f, g.Gunner, g.Objective); }
                finally { TurretReach.DropFlag(g.Item); }
                var got = g.Turret.currentTarget;
                Check($"射界：{g.Name} 標記 {hostile.DisplayName}（{d / 100f:0} 公尺）後，原版這次呼叫選的就是牠、而且留住",
                    got == hostile, got == null ? "目標被清掉了" : $"原版選了 {(got is Character gc ? gc.DisplayName : got is Item gi ? gi.Name : "別的")}");
                Check($"射界：{g.Name} 這次呼叫後 AI 射程回到原本的 {before / 100f:0} 公尺", g.Turret.AIRange == before, $"現在 {g.Turret.AIRange / 100f:0} 公尺");
                return;
            }
            Log("射界：（侵入式）沒有坐著 CWP 砲手、外面又有射程內但超過原版射程的敵人的砲塔，略過", Color.Orange);
        }
    }
}
