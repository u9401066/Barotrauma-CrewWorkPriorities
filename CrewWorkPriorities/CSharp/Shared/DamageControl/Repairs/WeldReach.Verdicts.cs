using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A breach found out of the welders' reach: the verdict (which way it gets sealed), what is started for it, what the
    /// crew is told, the look at it every second while it is held, and who is kept off which breach meanwhile.
    /// </summary>
    internal static partial class WeldReach
    {
        /// <summary>What the crew found out about a breach no welder reached, and what is done about it.</summary>
        internal sealed class Verdict
        {
            public Gap Gap;
            public Hull Room;
            public Character By;
            public Method Method;
            public double Since;
            /// <summary>The gap above the floor, the reach found there (to the gap's middle) and the distance it was seen from.</summary>
            public float GapUp, Limit, Seen;
            public float WaterNeeded;
            public bool FoamTried, OutsideTried;
            public string OutsideWhy;
            public double JobSince;
        }

        /// <summary>
        /// WeldWatch put a weld down for no progress. Under the longer reach, or with the gap beyond the beam: the gap is
        /// judged for the whole crew at once (true). Otherwise it's a blocked weld, counted per bot there.
        /// </summary>
        internal static bool Stalled(Character c, AIObjectiveFixLeak fix, RepairTool tool, float d, bool ordered)
        {
            if (!On || c == null || fix?.Leak == null || tool == null) { return false; }
            var gap = fix.Leak;
            float vanilla = VanillaReach(tool, c), limit = LimitFor(tool, c, gap);
            bool extended = Extends(c, gap);
            if (!extended && (fix.operateObjective != null || d < limit)) { return false; }
            if (extended) { distrusted.Add(gap); }
            Judge(c, ordered ? null : fix, gap, d, vanilla, extended ? Math.Min(limit, d - 1f) : limit, Timing.TotalTime, extended ? "光束照著也沒進展" : "搆不到");
            return Holds(gap);
        }

        /// <summary>
        /// A bot found the gap out of its reach from where it can get to: decide how it is sealed, tell the crew once, and
        /// hold it for everyone. A bot under an order keeps its order (<paramref name="fix"/> null: nothing is put down).
        /// </summary>
        private static void Judge(Character c, AIObjectiveFixLeak fix, Gap gap, float d, float vanilla, float limit, double now, string seen)
        {
            // 2.22.9 recheck 3 (r3a-3): no verdict nobody carries out (weldboard on, the board not deciding): no hold for the whole
            // crew and no radio line; vanilla and WeldWatch's per-bot hold (TaskSpawner.LeakGivenUp) stay in charge.
            if (!Acts) { return; }
            var room = RoomOf(gap, c);
            if (room == null || verdicts.ContainsKey(gap)) { return; }
            bool ordered = fix == null || c.AIController is HumanAIController ai && (ai.ObjectiveManager.HasOrder<AIObjectiveFixLeaks>());
            float floor = room.WorldRect.Y - room.WorldRect.Height, gapUp = gap.WorldPosition.Y - floor;
            float aim = c.AnimController.AimSourceWorldPos.Y - floor, water = WaterDepth(room);
            float need = WaterNeeded(gapUp, limit, StandAim);
            // Swimming already and still short: a little more than there is now.
            if (need > 0f && c.AnimController.InWater && water >= need) { need = water + 40f; }
            var v = new Verdict { Gap = gap, Room = room, By = c, Since = now, GapUp = gapUp, Limit = limit, Seen = d, WaterNeeded = Math.Min(need, room.Rect.Height) };
            var method = Decide(v, out float wait, out string outsideWhy);
            // Deep enough to swim by the numbers, and it stood there: left to the progress watch.
            if (method == Method.Swim) { return; }
            verdicts[gap] = v;
            Judged++;
            Log.Line($"[CWP 損管] {c.Name}：{Storage.HullName(room)} 的破洞{seen}（離地板 {gapUp:0}px、瞄準高度 {aim:0}px、距離 {d:0}px／光束可及 {limit:0}px、原版判定 {vanilla:0}px、" +
                $"水深 {water:0}px、{(gap.IsHorizontal ? "牆上" : "地板或天花板")}）→ {(ordered ? "有命令，照做；" : "")}{Plan(v, method, wait, outsideWhy)}", Color.Orange);
            // 2.22.8 (K4, weldboard): a Seal lease's own weld isn't abandoned here (vanilla's give-up would end the lease as
            // Failed and keep this bot off the breach): the lease's Abort sees the verdict and revokes it (no back-off), and the
            // next appraisal chooses how this bot seals it now.
            bool leased = OnBoard && c.AIController is HumanAIController own && own.ObjectiveManager.Objectives.Contains(fix);
            if (!ordered && fix != null && !leased) { fix.Abandon = true; }
            watches.Remove(c);
            extensions.Remove(c);
            Start(v, method, wait, outsideWhy, now);
        }

        /// <summary>Which way now, from what is true this second (water, the room's clock, the crisis, what is outside).</summary>
        private static Method Decide(Verdict v, out float wait, out string outsideWhy)
        {
            float water = WaterDepth(v.Room);
            float full = Math.Min(DamageControl.OwnBreachSeconds(v.Room), DamageControl.PoolSeconds(v.Room));
            wait = v.WaterNeeded > 0f ? WaitSeconds(v.WaterNeeded, water, v.Room.Rect.Height, full) : float.PositiveInfinity;
            // A grenade only for a breach to the sea (not worth one for a wall between two rooms).
            // 2.22.9 recheck 2 (r2a-4): no foam or outside plan nobody would carry out (weldboard on, the board not deciding): the
            // verdict is Method.None (it expires after Recheck) or the wait for water, never a held plan without an actuator.
            bool foam = Acts && Settings.Foam && !v.FoamTried && !foamed.Contains(v.Gap) && !v.Gap.IsRoomToRoom && FoamGrenades.CanFoam(v.Gap);
            outsideWhy = Acts ? OutsideBlocked(v) : "現在沒有人手能出艙";
            return Choose(false, v.WaterNeeded, water, wait, Settings.MaxWait, foam, outsideWhy == null);
        }

        /// <summary>The plan in a few words, for the console.</summary>
        private static string Plan(Verdict v, Method method, float wait, string outsideWhy) => method switch
        {
            Method.WaitWater => $"等水位：水深到 {v.WaterNeeded:0}px 就游上去焊（約 {wait:0} 秒），在那之前全船不派人去站",
            Method.Foam => "丟泡沫手榴彈（危急中）",
            Method.Outside => "派人穿潛水衣從船外焊",
            _ => $"裡面補不了，全船擱置（{Wants(v, outsideWhy)}）"
        };

        /// <summary>What would work, for the radio and the console.</summary>
        private static string Wants(Verdict v, string outsideWhy)
        {
            var ways = new List<string>();
            if (v.WaterNeeded > 0f) { ways.Add($"等水淹到 {v.WaterNeeded / 100f:0.0} 公尺深再游上去"); }
            ways.Add(v.Gap.IsRoomToRoom ? "從牆的另一邊焊" : outsideWhy == null ? "從船外焊" : $"從船外焊（現在不行：{outsideWhy}）");
            ways.Add(FoamGrenades.Settings.Enabled ? Precious.Allowed ? "丟泡沫手榴彈（船上沒有）" : "丟泡沫手榴彈（危急時我們才會用）" : "丟泡沫手榴彈");
            return "要" + string.Join("，或", ways);
        }

        /// <summary>Starts what the method needs and tells the crew, once per method.</summary>
        private static void Start(Verdict v, Method method, float wait, string outsideWhy, double now)
        {
            v.Method = method;
            v.JobSince = now;
            ByMethod[(int)method]++;
            string room = Storage.HullName(v.Room), high = $"離地 {v.GapUp / 100f:0.0} 公尺";
            switch (method)
            {
                case Method.WaitWater:
                    Say(v, $"{room}的破洞{high}，從地板搆不到。水再淹高一點（約 {wait:0} 秒）就游上去焊，先別去底下站。");
                    break;
                // 2.22.8 (K4, weldboard): on the board the Seal offer sends the grenade or the welder (per bot, WeldReach.Board.cs).
                // 2.22.9 review (removal-1, D1): weldboard on but the board not deciding: vanilla; the old errands only with weldboard off.
                case Method.Foam:
                    if (!BoardSwitch && !FoamGrenades.Request(v.Gap)) { v.FoamTried = true; }
                    break;
                case Method.Outside:
                    if (!BoardSwitch && !StartOutside(v, now)) { v.OutsideTried = true; }
                    break;
                default:
                    // Once per breach and round, however often it is looked at again.
                    if (told.Add(v.Gap)) { Say(v, $"{room}的破洞{high}，從裡面補不了，先擱著。{Wants(v, outsideWhy)}。"); }
                    break;
            }
        }

        private static void Say(Verdict v, LineText text) => Say(v, text.Noted());

        private static void Say(Verdict v, string text)
        {
            var speaker = v.By != null && !v.By.Removed && !v.By.IsIncapacitated ? v.By : Character.CharacterList.FirstOrDefault(c => Config.IsManagedBot(c) && !c.IsIncapacitated);
            if (speaker != null) { Speech.Say(speaker, Talk.Help, Topic.Damage, text, $"cwpreach{v.Room.ID}{v.Method}", 600f, crew: true); }
        }

        /// <summary>Once a second: verdicts that are over, water that has come, jobs that ended, and what is chosen now.</summary>
        private static void Review(double now)
        {
            if (hazardNoted.Count > 64) { hazardNoted.Clear(); }
            if (distrusted.Count > 0) { distrusted.RemoveWhere(g => g.Removed || !ShipFacts.IsLeak(g)); }
            if (foamed.Count > 0) { foamed.RemoveWhere(g => g.Removed || !ShipFacts.IsLeak(g)); }
            if (told.Count > 0) { told.RemoveWhere(g => g.Removed || !ShipFacts.IsLeak(g)); }
            if (trials.Count > 0) { foreach (var g in trials.Keys.Where(g => g.Removed || !ShipFacts.IsLeak(g)).ToList()) { trials.Remove(g); } }
            ReviewOutside(now);
            if (verdicts.Count == 0) { return; }
            // 2.22.9 recheck 3 (r3a-3): the board stopped deciding (shadow, off, isolated) with verdicts held: they are let go.
            if (!Acts) { verdicts.Clear(); return; }
            foreach (var v in verdicts.Values.ToList())
            {
                var gap = v.Gap;
                if (gap.Removed || !ShipFacts.IsLeak(gap) || v.Room.Removed)
                {
                    verdicts.Remove(gap);
                    continue;
                }
                // 2.22.8 (K4, weldboard): the board's grenade is the Seal lease's (WeldReach.Board.cs); its plan stands while it is on its way.
                if (v.Method == Method.Foam && OnBoard && BoardFoamBusy(gap)) { continue; }
                if (v.Method == Method.Foam && !OnBoard)
                {
                    if (FoamGrenades.Busy(gap))
                    {
                        if (now - v.JobSince < FoamLimit) { continue; }
                        FoamGrenades.Cancel(gap);
                    }
                    // Thrown: the foam needs a moment. Still open after that, or nobody got to a grenade: not again.
                    if (FoamGrenades.FoamedNear(gap.WorldPosition))
                    {
                        foamed.Add(gap);
                        if (now - v.JobSince < FoamLimit + 60.0) { continue; }
                    }
                    v.FoamTried = true;
                }
                if (v.Method == Method.Outside && OutsideBusy(v)) { continue; }
                // Looked at again by whoever comes next (not while a job runs).
                if (v.Method == Method.None && now - v.Since >= Settings.Recheck)
                {
                    verdicts.Remove(gap);
                    continue;
                }
                var method = Decide(v, out float wait, out string outsideWhy);
                if (method == Method.Swim)
                {
                    verdicts.Remove(gap);
                    Log.Line($"[CWP 損管] {Storage.HullName(v.Room)} 的破洞：水深 {WaterDepth(v.Room):0}px，夠游上去焊了（要 {v.WaterNeeded:0}px）→ 解除擱置", Color.LightGreen);
                    continue;
                }
                // No change of plan every second: water that will be there a little later than hoped is still waited for,
                // and a new plan stands for a while (a hostile drifting in and out of range, a free hand).
                if (method == v.Method || now - v.JobSince < MinPlanTime || (v.Method == Method.WaitWater && wait <= Settings.MaxWait * 2f)) { continue; }
                Log.Line($"[CWP 損管] {Storage.HullName(v.Room)} 的破洞（離地板 {v.GapUp:0}px）：{Plan(v, method, wait, outsideWhy)}", Color.Orange);
                Start(v, method, wait, outsideWhy, now);
            }
        }

        /// <summary>
        /// Not this bot's target now: judged out of reach (for everyone who isn't ordered to fix leaks), or its spot is
        /// inside a known hazard (radiation, a coil, a trap; not while it is already welding it: a weld is 5 s at most; and
        /// not when the room can't wait, by the seal guard's own "force" seconds, unless the hazard kills).
        /// </summary>
        internal static bool Denies(Character c, Gap gap)
        {
            if (!On || c == null || gap == null || (verdicts.Count == 0 && !(Settings.Hazards && Hazards.Any))) { return false; }
            if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai || ai.ObjectiveManager.HasOrder<AIObjectiveFixLeaks>()) { return false; }
            // 2.22.9 recheck 2 (r2a-4): a verdict nobody acts on (weldboard on, the board not deciding) keeps no vanilla welder off.
            if (verdicts.ContainsKey(gap)) { return Acts; }
            return Settings.Hazards && Hazards.Any && HazardAt(c, gap, ai.ObjectiveManager) != null;
        }

        /// <summary>A room lost within the seal guard's "force" seconds doesn't wait for a hazard that only hurts. Checked by cwp:selftest.</summary>
        internal static bool HazardYields(float clock, float force) => force > 0f && clock < force;

        /// <summary>The known hazard (one with a radius: whole rooms on fire or under pressure have their own rules) at the gap or where a welder stands under it.</summary>
        private static Hazards.Hazard HazardAt(Character c, Gap gap, AIObjectiveManager manager)
        {
            var room = gap.linkedTo.OfType<Hull>().FirstOrDefault();
            if (room == null || !Hazards.Settings.Enabled) { return null; }
            Vector2 at = gap.WorldPosition;
            float floor = room.WorldRect.Y - room.WorldRect.Height;
            Vector2 below = new Vector2(at.X, Math.Min(at.Y, floor + StandAim));
            var hazard = Hazards.At(c, at, room) ?? Hazards.At(c, below, room);
            if (hazard == null || hazard.Hull != null) { return null; }
            if (Fix(manager) is AIObjectiveFixLeak fix && fix.Leak == gap && fix.operateObjective != null) { return null; }
            if (!hazard.Lethal && HazardYields(DamageControl.BreachClock(gap), SealGuard.Settings.Force)) { return null; }
            double now = Timing.TotalTime;
            if (!hazardNoted.TryGetValue(gap, out double last) || now - last > 60.0)
            {
                hazardNoted[gap] = now;
                Log.Line($"[CWP 損管] {Storage.HullName(room)} 的破洞旁邊有{hazard.Reason} → 危害還在時不派人去補", Color.Orange);
                Speech.Say(c, Talk.Help, Topic.Damage, $"{Storage.HullName(room)}的破洞旁邊有{hazard.Reason}，等它過了再補。", $"cwpweldhazard{room.ID}", 180f, crew: true);
            }
            return hazard;
        }
    }
}
