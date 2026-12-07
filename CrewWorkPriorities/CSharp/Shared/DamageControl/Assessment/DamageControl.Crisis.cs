using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>How bad it is: breaches, flooding, what comes in, who works on the leaks.</summary>
    internal static partial class DamageControl
    {
        /// <summary>
        /// Crisis (level 2): the welders alone won't hold. The base fills up within a minute at the current inflow (or no
        /// dry room is left while water still comes in), the breaches far outnumber the bots that can weld, or the base
        /// runs out of air with no power for the oxygen generators. Held for 30 s after the last trigger.
        /// </summary>
        internal static double TestCrisisUntil;

        private static void UpdateCrisis(List<Hull> hulls, bool dryBase, double now)
        {
            string reason = null;
            if (Active)
            {
                TrackInflow(hulls, now);
                var reasons = new List<string>();
                if (!dryBase && Breaches > 0)
                {
                    reasons.Add("已沒有乾燥房間、破洞仍在進水");
                }
                // Dispatch: every dry room that isn't full yet, not the base (it shrinks as rooms flood, and then looked sealed).
                else if (Dispatch.Settings.Enabled && Settings.FloodEta > 0f)
                {
                    if (FloodClock < Settings.FloodEta) { reasons.Add($"乾艙約 {FloodClock:0} 秒後全部淹滿"); }
                }
                else if (!BaseSealed && Settings.FloodEta > 0f)
                {
                    float room = 0f, rate = 0f;
                    foreach (var pair in rings)
                    {
                        if (pair.Value != 0) { continue; }
                        room += Math.Max(0f, pair.Key.Volume - Awareness.WaterVolume(pair.Key));
                        if (inflow.TryGetValue(pair.Key, out var state)) { rate += state.Rate; }
                    }
                    if (rate > 0f && room / rate < Settings.FloodEta) { reasons.Add($"基地約 {room / rate:0} 秒後淹滿"); }
                }
                // Dispatch: breaches into ballast tanks and airlocks don't flood a room (they only weigh the sub down).
                int holes = Dispatch.Settings.Enabled ? DryBreaches : Breaches;
                if (holes >= BreachThreshold)
                {
                    int hands = LeakHands();
                    if (holes >= Math.Max(BreachThreshold, Settings.BreachesPerHand * hands)) { reasons.Add($"破洞 {holes}／能焊的人 {hands}"); }
                }
                if (!HasPower && StaleRooms >= Math.Max(RoomThreshold, (hulls.Count + 1) / 2))
                {
                    reasons.Add($"缺氧 {StaleRooms}/{hulls.Count} 間且沒有電力");
                }
                // The test harness needs a crisis without wrecking the sub for it (breachorder high foam).
                if (now < TestCrisisUntil) { reasons.Add("測試指定"); }
                if (reasons.Count > 0)
                {
                    lastCrisis = now;
                    reason = string.Join("、", reasons);
                }
            }
            else
            {
                inflow.Clear();
                lastCrisis = double.NegativeInfinity;
            }
            int level = !Active ? 0 : now - lastCrisis < HoldTime ? 2 : 1;
            if (reason != null) { CrisisReason = reason; }
            if (level == Level) { return; }
            if (Level == 2) { CrisisEnded = now; }
            if (Config.IsAuthority)
            {
                if (level == 2)
                {
                    string allowed = Precious.Settings.Items.Length > 0 ? $"允許珍貴工具（{string.Join(",", Precious.Settings.Items)}）" : "未設定珍貴工具";
                    DebugConsole.NewMessage($"[CWP] 危急：{CrisisReason} → {allowed}{(FoamGrenades.Settings.Enabled ? "、泡沫手榴彈" : "")}", Color.Red);
                    Speech.Forget("cwpcrisisend");
                    string tools = Precious.Settings.Items.Length > 0 ? "珍貴工具可以拿出來用了" : "能用的都拿出來";
                    Speech.Say(Speech.Anyone(), Talk.Alert, Topic.Damage, $"情況危急：{CrisisReason}！全力搶修，{tools}。", "cwpcrisis", 120f, crew: true);
                }
                else if (Level == 2)
                {
                    DebugConsole.NewMessage($"[CWP] 危急解除 → 珍貴工具停用，{Precious.ReturnDelay:0} 秒後歸位", Color.LightGreen);
                    Speech.Forget("cwpcrisis");
                    Speech.Say(Speech.Anyone(), Talk.Report, Topic.Damage, Precious.Settings.Items.Length > 0 ? "危急解除了，珍貴工具等一下收回原處。" : "危急解除了。",
                        "cwpcrisisend", 120f, crew: true);
                }
            }
            Level = level;
            if (level < 2) { CrisisReason = ""; }
        }

        private static void TrackInflow(List<Hull> hulls, double now)
        {
            foreach (var hull in hulls)
            {
                float water = Awareness.WaterVolume(hull);
                float rate = 0f;
                if (inflow.TryGetValue(hull, out var state) && now > state.Time)
                {
                    float measured = (water - state.Water) / (float)(now - state.Time);
                    rate = 0.5f * state.Rate + 0.5f * measured;
                }
                inflow[hull] = (water, now, rate);
            }
        }

        /// <summary>Available bots that seal leaks (their own task or an order).</summary>
        private static int LeakHands()
        {
            int hands = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (manager.HasOrder<AIObjectiveFixLeaks>()) { hands++; continue; }
                var fix = manager.GetObjective<AIObjectiveFixLeaks>();
                if (fix == null) { continue; }
                var profile = Config.IsManagedBot(c) ? Config.GetProfile(c) : null;
                if (profile != null && Config.DisableUnlisted && profile.Find(fix, out _) == null) { continue; }
                hands++;
            }
            return hands;
        }
    }
}
