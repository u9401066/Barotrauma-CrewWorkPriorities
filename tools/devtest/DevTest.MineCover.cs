using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The miner and the turrets (2.18.2, a player's report: the mining order stayed aboard "外面還不安全" every 30 s): a
    /// crawler that doesn't move next to the minerals outside an exit, then the mining order. "cover": a turret can aim at
    /// it, so the miner goes at once and a gunner mans that turret; "nocover": every turret counts as unusable, so it waits
    /// aboard and says why on the radio; "insist": as nocover, and the same order again 40 s later makes it go.
    /// </summary>
    internal static partial class DevTest
    {
        private const double MineCoverOrderAt = 3.0, MineCoverInsistAt = 40.0, MineCoverEnd = 160.0;
        /// <summary>The weak rule is off during the scenario (the miner might carry a weapon); restored at its end or a new round.</summary>
        private static float? mineCoverWeak;

        private static void MineCoverScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Mining.OrderId, out OrderPrefab minePrefab)) { Log("要兩個 bot 和採礦指令", Color.Orange); return; }
            string variant = parts.Contains("nocover") ? "nocover" : parts.Contains("insist") ? "insist" : "cover";
            bool cover = variant == "cover";
            var miner = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
            var giver = bots.First(c => c != miner);
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            var spot = exit == null ? null : WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f &&
                    Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
            if (spot == null || !Prefab("titanite", out var orePrefab)) { Log("找不到船外的位置或礦物", Color.Orange); return; }
            Vector2 at = spot.WorldPosition;
            // Where the crawler waits: next to the minerals or on the way there, and for "cover" where a turret can aim.
            var places = new List<Vector2>();
            foreach (var (x, y) in new[] { (0f, 4f), (4f, 0f), (-4f, 0f), (0f, -4f), (6f, 6f), (-6f, 6f), (6f, -6f), (-6f, -6f), (0f, 8f) }) { places.Add(at + new Vector2(x, y) * 100f); }
            foreach (float t in new[] { 0.5f, 0.25f, 0.75f }) { places.Add(Vector2.Lerp(exit.WorldPosition, at, t)); }
            places = places.Where(p => Hull.FindHull(p, null, useWorldCoordinates: true) == null).ToList();
            if (places.Count == 0) { Log("情境 minecover：礦旁邊找不到船外的位置", Color.Orange); return; }
            Gunnery.Gun gun = null;
            Vector2 lair = places[0];
            if (cover)
            {
                FieldsOfFire.TestNoGuns = false;
                foreach (var p in places)
                {
                    gun = FieldsOfFire.AimableAt(p, 100f);
                    if (gun == null) { continue; }
                    lair = p;
                    break;
                }
                if (gun == null)
                {
                    Log($"情境 minecover：沒有砲塔瞄得到礦旁邊（砲塔 {Gunnery.Guns.Count} 座；還沒掃描到的話等 10 秒再試）｜{FieldsOfFire.Summary()}", Color.Orange);
                    return;
                }
            }
            else { FieldsOfFire.TestNoGuns = true; }
            mineCoverWeak ??= Mining.Settings.Weak;
            Mining.Settings.Weak = 0f;
            for (int i = 0; i < 6; i++)
            {
                spawner.AddItemToSpawnQueue(orePrefab, at + new Vector2((i % 3 - 1) * 130f, (i / 3) * 130f), onSpawned: it => it.GetComponent<Barotrauma.Items.Components.Holdable>()?.AttachToWall());
            }
            Character crawler = null;
            float disable = float.NaN;
            spawner.AddCharacterToSpawnQueue("crawler".ToIdentifier(), lair, c =>
            {
                crawler = c;
                if (c.AIController != null) { c.AIController.Enabled = false; }
                // Without players the server disables every monster, and a disabled one is no threat (the species' setting: put back at the end).
                disable = c.Params.DisableDistance;
                c.Params.DisableDistance = float.MaxValue;
                c.Enabled = true;
                // nocover / insist: the real gunners still man the turrets (only the cover check is told they can't), so the
                // crawler can't be killed, or the miner rightly goes once it is dead and the run proves nothing (run 130).
                if (gun == null) { c.GodMode = true; }
            });
            FieldsOfFire.CoversPoint(at, out string spotCover, includeMannable: true);
            Log($"情境 minecover {variant}：礦區的掩護：{spotCover ?? "無"}");
            Log($"情境 minecover {variant}：離 {Storage.HullName(exit)} {Vector2.Distance(at, exit.WorldPosition) / 100f:0} 公尺放 6 個礦，爬行者在離礦 {Vector2.Distance(lair, at) / 100f:0} 公尺" +
                $"{(gun != null ? $"（{gun.Name} 瞄得到）" : "（砲塔都當成不能用）")}；{MineCoverOrderAt:0} 秒後叫 {miner.Name} 採礦（潛艇周圍）{(variant == "insist" ? $"，{MineCoverInsistAt:0} 秒後再叫一次" : "")}");
            var order = new Order(minePrefab, null, null, null).WithOption("sub".ToIdentifier()).WithOrderGiver(giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
            After(MineCoverOrderAt, "minecover order", () => miner.SetOrder(order, isNewOrder: true, speak: false));
            double outAt = -1, mannedAt = -1, comingAt = -1, reissuedAt = -1;
            int waits = 0;
            bool told = false, waitedBefore = false, insisted = false, crawlerLost = false;
            string reason = null, manner = null;
            for (int k = 1; k <= (int)(MineCoverEnd * 2); k++)
            {
                double sec = k * 0.5;
                After(sec, "minecover watch", () =>
                {
                    // Keep the crawler where it was put (it would sink or drift).
                    if (crawler != null && !crawler.Removed && Vector2.DistanceSquared(crawler.WorldPosition, lair) > 100f * 100f) { crawler.TeleportTo(lair); }
                    var haul = Haul.Of(miner);
                    if (haul?.Wait is MineWait w)
                    {
                        waits = Math.Max(waits, w.Count);
                        told |= w.Told;
                        reason = w.Reason ?? reason;
                        insisted |= w.Insist && reissuedAt > 0;
                    }
                    if (outAt < 0 && sec > MineCoverOrderAt && miner.CurrentHull == null) { outAt = sec; }
                    if (gun != null && comingAt < 0 && Gunnery.Coming(gun)) { comingAt = sec; }
                    if (gun != null && mannedAt < 0 && Gunnery.Seated(gun) is Character seated)
                    {
                        mannedAt = sec;
                        manner = seated.Name;
                    }
                    if (variant == "insist" && reissuedAt < 0 && sec >= MineCoverInsistAt)
                    {
                        waitedBefore = waits > 0 && told && miner.CurrentHull != null;
                        reissuedAt = sec;
                        miner.SetOrder(new Order(minePrefab, null, null, null).WithOption("sub".ToIdentifier()).WithOrderGiver(giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                        Log($"情境 minecover +{sec:0}s：再下一次同樣的採礦指令");
                    }
                    if (k % 20 == 0) { Log($"情境 minecover +{sec:0}s：{miner.Name} {(miner.CurrentHull != null ? $"在 {Storage.HullName(miner.CurrentHull)}" : "在船外")}｜{haul?.Status ?? "沒有採礦指令"}｜等了 {waits} 次{(reason != null ? $"（{reason}）" : "")}｜{FieldsOfFire.Summary()}"); }
                    if (outAt < 0 && sec > MineCoverOrderAt && crawler != null && (crawler.Removed || crawler.IsDead)) { crawlerLost = true; }
                    if (sec < MineCoverEnd) { return; }
                    if (crawlerLost) { Log($"情境 minecover {variant}：爬行者在礦工出去前就死了或不見了（測試無效）", Color.Orange); }
                    MineCoverResult(variant, outAt, mannedAt, comingAt, reissuedAt, waits, told, waitedBefore, insisted, reason, manner);
                    if (crawler != null && !float.IsNaN(disable)) { crawler.Params.DisableDistance = disable; }
                    if (crawler != null && !crawler.Removed) { Entity.Spawner.AddEntityToRemoveQueue(crawler); }
                    FieldsOfFire.TestNoGuns = false;
                    if (mineCoverWeak is float weak) { Mining.Settings.Weak = weak; }
                    mineCoverWeak = null;
                });
            }
        }

        private static void MineCoverResult(string variant, double outAt, double mannedAt, double comingAt, double reissuedAt, int waits, bool told, bool waitedBefore, bool insisted, string reason, string manner)
        {
            pass = fail = 0;
            string Out() => outAt < 0 ? "沒出去" : $"+{outAt:0}s 出去";
            if (variant == "cover")
            {
                Check("有砲塔掩護：120 秒內出去", outAt > 0 && outAt - MineCoverOrderAt <= 120.0, Out());
                Check("有砲塔掩護：一次都沒等", waits == 0, reason ?? "");
                Check("那座砲塔有人坐上去掩護", mannedAt > 0, $"{(comingAt > 0 ? $"+{comingAt:0}s 有人要去" : "沒人要去")}、{(mannedAt > 0 ? $"+{mannedAt:0}s {manner} 坐上" : "沒人坐上")}");
            }
            else
            {
                double until = variant == "insist" ? reissuedAt : MineCoverEnd;
                Check($"沒有掩護：{(variant == "insist" ? "再下指令前" : "整段")}都留在船上", outAt < 0 || outAt >= until, Out());
                Check("沒有掩護：有等，而且用無線電說了原因", (variant == "insist" ? waitedBefore : waits > 0) && told, $"等了 {waits} 次");
                Check("原因寫出敵人和距離", reason != null && reason.Contains("公尺"), reason ?? "沒有");
                if (variant == "insist")
                {
                    Check("再下一次同樣的指令 → 堅持（不再等）", insisted);
                    Check("再下指令後 120 秒內出去", outAt >= reissuedAt && outAt - reissuedAt <= 120.0, Out());
                }
            }
            Log($"情境 minecover 結果：{variant}｜{Out()}｜等了 {waits} 次{(reason != null ? $"（{reason}）" : "")}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }
    }
}
