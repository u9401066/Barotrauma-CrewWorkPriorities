using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the emergency scenarios (meltdown, breachorder, burn, fire mortal) measure, and the helpers they share:
    /// breaching a room, putting everything right again (cwp:fixall), what a bot is on.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Sampled every half second: the reactor before the hull (reactorFirstSec), how many on the reactor at once,
        /// time in the flames past what the escape needs (overstay), going back in too soon, finding safety stuck in the
        /// flames, fire ↔ reactor swaps, rescues into the flames, the lowest vitality, and the safety net.
        /// </summary>
        private sealed class Meter
        {
            public Item Reactor;
            public bool Net = true;
            /// <summary>Bots a player order sends to the reactor: not counted as "the reactor before the hull" (only in the head count).</summary>
            public readonly HashSet<Character> Ordered = new HashSet<Character>();
            public double Started = Timing.TotalTime, SealedAt = -1, FirstWeld = -1;
            public float ReactorFirst, InRangeMax, Overstay = float.NegativeInfinity, MinVitality = 100f;
            public int OnReactorMax, Reentries, Stuck, RescueInFire, Swaps10, Downed, NetHits, MaxFlooded;
            /// <summary>
            /// Longest stretch (s) a bot without pressure protection stood in a crushing room (80+), the highest pressure clock
            /// (%), and how often the fire escape cut into the blast escape (live run 128: back and forth under the burning
            /// reactor room; one turn back from a crossing and on to wait is the design, so only blast → fire counts).
            /// </summary>
            public float PressureMax, PressureClockMax;
            public int BlastFlips;
            private readonly Dictionary<Character, float> crushing = new Dictionary<Character, float>();
            private readonly Dictionary<Character, string> escapeKind = new Dictionary<Character, string>();
            private readonly Dictionary<Character, (double Since, float TOut)> inRange = new Dictionary<Character, (double, float)>();
            private readonly Dictionary<Character, bool> escaping = new Dictionary<Character, bool>();
            private readonly Dictionary<Character, double> leftAt = new Dictionary<Character, double>();
            private readonly Dictionary<Character, List<(double At, bool Fire)>> switches = new Dictionary<Character, List<(double, bool)>>();
            private readonly HashSet<Character> stuckNow = new HashSet<Character>(), rescuingNow = new HashSet<Character>(), downNow = new HashSet<Character>();

            public void Sample(float dt)
            {
                double now = Timing.TotalTime;
                int onReactor = Character.CharacterList.Count(c => c.IsPlayer && !c.IsDead && Reactor != null && c.SelectedItem == Reactor);
                int unordered = onReactor;
                bool welding = false;
                foreach (var c in ManagedBots().ToList())
                {
                    var manager = ((HumanAIController)c.AIController).ObjectiveManager;
                    Job(c, Reactor, out bool reactor, out bool leak);
                    if (reactor) { onReactor++; }
                    if (reactor && !Ordered.Contains(c)) { unordered++; }
                    welding |= leak;
                    float vitality = c.MaxVitality > 0f ? c.Vitality / c.MaxVitality * 100f : 100f;
                    MinVitality = Math.Min(MinVitality, vitality);
                    if (c.IsIncapacitated && downNow.Add(c)) { Downed++; Log($"量測：{c.Name} 倒下（生命 {vitality:0}%，{Storage.HullName(c.CurrentHull)}）", Color.Red); }
                    if (!c.IsIncapacitated) { downNow.Remove(c); }
                    InFlames(c, now);
                    var current = manager.CurrentObjective;
                    var chain = current?.GetSubObjectivesRecursive(includingSelf: true).ToList() ?? new List<AIObjective>();
                    // Finding safety in charge while in the flames for over 2 s: what it is doing (L0129: 8 s at p=100).
                    if (current is AIObjectiveFindSafety safety && inRange.TryGetValue(c, out var r) && now - r.Since > 2.0)
                    {
                        if (stuckNow.Add(c))
                        {
                            Stuck++;
                            Log($"量測：{c.Name} 逃生中卻還在火裡 {now - r.Since:0.0} 秒｜子目標 走={safety.goToObjective != null} 拿潛水裝={safety.divingGearObjective != null}｜{PathInfo(c)}", Color.Orange);
                        }
                    }
                    else { stuckNow.Remove(c); }
                    var rescue = chain.OfType<AIObjectiveRescue>().FirstOrDefault();
                    if (rescue?.Target != null && FireSafety.Exposed(c) && FireSafety.Exposed(rescue.Target))
                    {
                        if (rescuingNow.Add(c)) { RescueInFire++; Log($"量測：{c.Name} 進火場救 {rescue.Target.Name}", Color.Orange); }
                    }
                    else { rescuingNow.Remove(c); }
                    bool fire = chain.Any(o => o is AIObjectiveExtinguishFire);
                    bool atReactor = chain.OfType<AIObjectiveOperateItem>().Any(o => o.Component?.Item == Reactor);
                    if (fire || atReactor)
                    {
                        if (!switches.TryGetValue(c, out var list)) { switches[c] = list = new List<(double, bool)>(); }
                        if (list.Count == 0 || list[list.Count - 1].Fire != fire) { list.Add((now, fire)); }
                        list.RemoveAll(x => now - x.At > 10.0);
                        Swaps10 = Math.Max(Swaps10, list.Count - 1);
                    }
                    Pressure(c, current, dt);
                    if (Net && vitality < 35f && !c.IsDead) { SafetyNet(c, vitality); }
                }
                OnReactorMax = Math.Max(OnReactorMax, onReactor);
                if (unordered > 0 && Dispatch.HullFirst && TrueBreaches(dry: true) > 0) { ReactorFirst += dt; }
                if (welding && FirstWeld < 0) { FirstWeld = now - Started; }
                if (SealedAt < 0 && TrueBreaches(dry: true) == 0) { SealedAt = now - Started; }
                MaxFlooded = Math.Max(MaxFlooded, Hull.HullList.Count(h => h.Submarine == Submarine.MainSub && DamageControl.MeantDry(h) && h.WaterPercentage > 50f));
            }

            private void InFlames(Character c, double now)
            {
                bool exposed = FireSafety.Exposed(c);
                bool wasEscaping = escaping.TryGetValue(c, out bool e) && e;
                bool isEscaping = FireSafety.Escaping(c);
                escaping[c] = isEscaping;
                if (wasEscaping && !isEscaping) { leftAt[c] = now; }
                if (exposed && !inRange.ContainsKey(c))
                {
                    inRange[c] = (now, FireSafety.SecondsOut(FireSafety.OutDistance(c), c.AnimController.GetCurrentSpeed(useMaxSpeed: true)));
                    if (leftAt.TryGetValue(c, out double left) && now - left < FireSafety.Settings.Reentry)
                    {
                        Reentries++;
                        Log($"量測：{c.Name} 撤離後 {now - left:0.0} 秒又進火焰範圍", Color.Orange);
                    }
                }
                else if (!exposed && inRange.TryGetValue(c, out var r))
                {
                    inRange.Remove(c);
                    float stayed = (float)(now - r.Since);
                    InRangeMax = Math.Max(InRangeMax, stayed);
                    // Noticed within one re-rank of getting in, taken out at most one more later (a bot near a fire is
                    // re-ranked every SortPeriod plus a frame), then the way out (TOut, with its own reaction time).
                    Overstay = Math.Max(Overstay, stayed - (FireSafety.Settings.Exposure + 2f * (FireSafety.SortPeriod + 0.05f) + r.TOut));
                }
            }

            /// <summary>Time in a crushing room without protection, the pressure clock, and the fire escape and the blast escape taking turns.</summary>
            private void Pressure(Character c, AIObjective current, float dt)
            {
                bool crushed = !c.IsDead && !c.IsProtectedFromPressure && c.CurrentHull != null && c.CurrentHull.LethalPressure >= SuitRun.DeadlyPressure;
                crushing.TryGetValue(c, out float stretch);
                crushing[c] = stretch = crushed ? stretch + dt : 0f;
                PressureMax = Math.Max(PressureMax, stretch);
                PressureClockMax = Math.Max(PressureClockMax, c.IsDead ? 0f : c.PressureTimer);
                string kind = current is AIObjectiveLeaveFire ? "fire" : current is AIObjectiveLeaveBlast ? "blast" : null;
                if (kind == null) { return; }
                if (escapeKind.TryGetValue(c, out string was) && was == "blast" && kind == "fire")
                {
                    BlastFlips++;
                    Log($"量測：{c.Name} 熔毀撤離被退出火場打斷（第 {BlastFlips} 次，{Storage.HullName(c.CurrentHull)}）", Color.Orange);
                }
                escapeKind[c] = kind;
            }

            /// <summary>Taken out of the flames and the burns healed, so the rest of the crew can still be watched.</summary>
            private void SafetyNet(Character c, float vitality)
            {
                NetHits++;
                float burn = c.CharacterHealth.GetAfflictionStrengthByType(AfflictionPrefab.BurnType);
                string doing = ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective?.Identifier.Value ?? "無";
                Log($"FAIL：{c.Name} 撐不住（生命 {vitality:0}%、燒傷 {burn:0}、在火焰範圍內 {(inRange.TryGetValue(c, out var r) ? Timing.TotalTime - r.Since : 0):0.0} 秒、做 {doing}）→ 安全網：移出並治療", Color.Red);
                var dry = Hull.HullList.Where(h => h.Submarine == Submarine.MainSub && h.FireSources.Count == 0 && !h.IsWetRoom && h.WaterPercentage < 10f && !FireSafety.InDanger(h.WorldPosition, 300f))
                    .OrderByDescending(h => Vector2.Distance(h.WorldPosition, c.WorldPosition)).FirstOrDefault();
                if (dry != null) { c.TeleportTo(dry.WorldPosition); }
                c.CharacterHealth.ReduceAfflictionOnAllLimbs(AfflictionPrefab.BurnType, 1000f);
            }

            public string Text() =>
                $"破洞還在時碰反應爐 {ReactorFirst:0.0} 秒｜同時碰反應爐最多 {OnReactorMax} 人｜在火焰範圍內最長 {InRangeMax:0.0} 秒、超時 {(float.IsNegativeInfinity(Overstay) ? "無" : $"{Overstay:+0.0;-0.0}")} 秒｜" +
                $"撤離後又進去 {Reentries} 次｜逃生卡在火裡 {Stuck} 次｜滅火↔反應爐 10 秒內最多換 {Swaps10} 次｜進火場救人 {RescueInFire} 次｜" +
                $"最低生命 {MinVitality:0}%、倒下 {Downed}、安全網 {NetHits} 次｜第一次焊 {(FirstWeld < 0 ? "沒有" : $"+{FirstWeld:0}s")}、封完 {(SealedAt < 0 ? "沒有" : $"+{SealedAt:0}s")}、最多淹水 {MaxFlooded} 間｜" +
                $"致命水壓中最久 {PressureMax:0.0} 秒、最高水壓計時 {PressureClockMax:0}%｜熔毀撤離被退出火場打斷 {BlastFlips} 次";
        }

        /// <summary>Our working reactor (not decor).</summary>
        private static Item ReactorItem() => Item.ItemList.FirstOrDefault(i => !i.Removed && i.Submarine == Submarine.MainSub &&
            i.GetComponent<Reactor>() != null && !i.NonInteractable && !WorldState.IsDecor(i));

        /// <summary>Holes to the sea in our sub, known or not (<paramref name="dry"/>: only into rooms meant to stay dry).</summary>
        private static int TrueBreaches(bool dry = false) =>
            Barotrauma.Gap.GapList.Count(g => ShipFacts.IsBreach(g) && (!dry || g.linkedTo.OfType<Hull>().Any(DamageControl.MeantDry)));

        /// <summary>
        /// Opens up to <paramref name="count"/> holes to the sea in a room with vanilla's own wall damage (share of the
        /// wall's health: 0.9 = 62 % open). A section that turns out to lead elsewhere is repaired at once.
        /// </summary>
        private static List<Barotrauma.Gap> Breach(Hull hull, int count, float fraction)
        {
            var made = new List<Barotrauma.Gap>();
            var box = hull.WorldRect;
            foreach (var wall in Structure.WallList.Where(w => w.Submarine == hull.Submarine && w.HasBody && !w.IsPlatform && !w.Indestructible).ToList())
            {
                for (int i = 0; i < wall.SectionCount && made.Count < count; i++)
                {
                    var p = wall.SectionPosition(i, world: true);
                    if (wall.SectionIsLeaking(i) || p.X < box.X - 80 || p.X > box.Right + 80 || p.Y > box.Y + 80 || p.Y < box.Y - box.Height - 80) { continue; }
                    wall.AddDamage(i, wall.MaxHealth * fraction);
                    var gap = Barotrauma.Gap.GapList.FirstOrDefault(g => g.ConnectedWall == wall && ShipFacts.IsBreach(g) && g.linkedTo.Contains(hull) && !made.Contains(g));
                    if (gap == null) { wall.SetDamage(i, 0f); continue; }
                    made.Add(gap);
                }
                if (made.Count >= count) { break; }
            }
            return made;
        }

        /// <summary>What vanilla's fixwalls, fixitems and oxygen do (cheats on a server), for our sub; also puts out fires and drains the dry rooms.</summary>
        private static void FixAll()
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return; }
            foreach (var wall in Structure.WallList.Where(w => w.Submarine == sub).ToList())
            {
                for (int i = 0; i < wall.SectionCount; i++) { wall.AddDamage(i, -100000f); }
            }
            foreach (var item in Item.ItemList.Where(i => i.Submarine == sub && i.Repairables.Any()).ToList()) { item.Condition = item.MaxCondition; }
            foreach (var hull in Hull.HullList.Where(h => h.Submarine == sub))
            {
                foreach (var f in hull.FireSources.ToList()) { f.Remove(); }
                if (DamageControl.MeantDry(hull)) { hull.WaterVolume = 0f; }
                hull.OxygenPercentage = 100f;
            }
            foreach (var c in ManagedBots()) { c.CharacterHealth.ReduceAfflictionOnAllLimbs(AfflictionPrefab.BurnType, 1000f); }
            // What a scenario cut short left behind: suits locked away, the suit run's control switch.
            Unlock();
            SuitRun.TestOff = false;
        }

        /// <summary>What a bot is on right now, and whether that is the reactor (repairing, at the controls, fuel) or a leak.</summary>
        private static string Job(Character c, Item reactorItem, out bool onReactor, out bool onLeak)
        {
            var current = ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective;
            var chain = current?.GetSubObjectivesRecursive(includingSelf: true).ToList() ?? new List<AIObjective>();
            var repair = chain.OfType<AIObjectiveRepairItem>().FirstOrDefault();
            var leak = chain.OfType<AIObjectiveFixLeak>().FirstOrDefault();
            var op = chain.OfType<AIObjectiveOperateItem>().FirstOrDefault();
            onReactor = reactorItem != null && (repair?.Item == reactorItem || op?.Component?.Item == reactorItem || chain.OfType<AIObjectiveSwapRod>().Any());
            onLeak = leak != null;
            string target = repair != null ? repair.Item.Name : leak != null ? Storage.HullName(leak.Leak.linkedTo.OfType<Hull>().FirstOrDefault()) : op?.Component?.Item.Name ?? "";
            return $"{current?.Identifier.Value ?? "無"}{(target.Length > 0 ? "→" + target : "")} p={current?.Priority:0.0}";
        }

        /// <summary>The scenario's options as name=value (holes=3, grow=6).</summary>
        private static float Option(string[] parts, string name, float fallback)
        {
            var part = parts.FirstOrDefault(p => p.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
            return part != null && float.TryParse(part.Substring(name.Length + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
        }
    }
}
