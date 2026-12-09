// 2.21.1 (Q1, 1e): the clock-without-a-holder monitor, once a second and read-only.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 時鐘沒人扛 (I1): every running loss clock should have someone on it while someone is free. Candidates are the live
    /// feed's Critical or Floor offers with a finite clock (Q3's open read-only offers included) and damage control's threats
    /// with a clock within the dispatch's horizon (one per target by the open offers' rule, unless the feed already has that
    /// target), never a Blocked entry nor a cover request (it protects work watched on its own entry). One is carried
    /// by a lease on its key, or on the same kind and target (an open offer: any damage-control lease on its target or room),
    /// by a dispatch duty on it, by a bot whose current work aims at it (vanilla), or by a player seen on it. Without a holder
    /// it alarms at the earlier of (a) ParkAfter + ExpireAfter of its class + 5 s, (b) after 3 s, the clock left shorter
    /// than the nearest idle bot's walk + 15 s. One red line per key per round, naming the offer's source as the mechanism.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>Margin added to the lease timers for alarm (a).</summary>
        private const float ClockMargin = 5f;
        /// <summary>Margin added to the nearest idle bot's walk for alarm (b).</summary>
        private const float WalkMargin = 15f;
        /// <summary>Alarm (b) waits this long without a holder (the owners decide once a second; a new threat isn't missed yet).</summary>
        private const double FreshUnheld = 3.0;

        /// <summary>Since when each candidate has had no holder (game seconds).</summary>
        private static readonly Dictionary<string, double> unheldSince = new Dictionary<string, double>();
        /// <summary>The candidates seen this second (the others are forgotten).</summary>
        private static readonly HashSet<string> seenClocks = new HashSet<string>();
        /// <summary>Targets the feed covered this second (a threat on one of them is not looked at again).</summary>
        private static readonly HashSet<int> feedTargets = new HashSet<int>();
        /// <summary>The rooms of the threat being looked at (scratch, reused: no allocation per threat and second).</summary>
        private static readonly HashSet<int> threatRooms = new HashSet<int>();
        /// <summary>Threats already looked at this second (one per kind and target).</summary>
        private static readonly HashSet<(DamageControl.ThreatKind, int)> threatsSeen = new HashSet<(DamageControl.ThreatKind, int)>();

        /// <summary>The 1e monitor: the feed's clocks, then damage control's, and the count of what it looked at.</summary>
        private static void WatchClocks(double now)
        {
            int looked = 0;
            seenClocks.Clear();
            feedTargets.Clear();
            threatsSeen.Clear();
            foreach (var e in WorkFeed.Live())
            {
                looked++;
                var o = e.Offer;
                if (e.State == FeedState.Blocked || !(o.Critical || o.Floor) || !o.HasClock) { continue; }
                // A cover request carries the clock of the work it protects (coverclass) but loses nothing of its own: that
                // work's clock is watched on its own entry (by whoever holds it), so the request is never a candidate.
                if (o.Key.Kind == WorkKind.Cover) { continue; }
                if (o.Key.Target != 0) { feedTargets.Add(o.Key.Target); }
                var site = Leases.HullOf(o.SiteHull);
                float left = o.Clock - (float)(now - e.LastHeard);
                // A dispatch duty beyond the dispatch's horizon has no clock for damage control (the same rule as the threats below).
                if (o.Key.Kind == WorkKind.DamageDuty && left > Dispatch.Settings.Horizon) { continue; }
                string label = string.IsNullOrEmpty(o.Label) ? WorkKinds.Label(o.Key.Kind) : o.Label;
                Consider($"feed:{o.Key}", CarriesOffer(o, site), now, o.Class, left, site, label, SourceWords(o));
            }
            foreach (var t in DamageControl.Threats)
            {
                looked++;
                // Beyond the dispatch's horizon damage control itself counts a threat as having no clock.
                if (float.IsInfinity(t.Clock) || float.IsNaN(t.Clock) || t.Clock > Dispatch.Settings.Horizon) { continue; }
                // The open offer's own target rule (item, room, else the main sub): a buoyancy threat on the feed isn't seen twice.
                int target = Dispatch.OpenTarget(t);
                if ((target != 0 && feedTargets.Contains(target)) || !threatsSeen.Add((t.Kind, target))) { continue; }
                var site = t.Item?.CurrentHull ?? t.Hull ?? t.Gaps?.SelectMany(g => g.linkedTo.OfType<Hull>()).FirstOrDefault();
                Consider($"threat:{t.Kind}:{target}", CarriesThreat(t), now, WorkClass.Ship, t.Clock, site, ThreatWords(t), Audit.Mechanism.Dispatch);
            }
            foreach (var key in unheldSince.Keys.Where(k => !seenClocks.Contains(k)).ToList()) { unheldSince.Remove(key); }
            Audit.Watched(Monitor, "時鐘監看", looked);
        }

        /// <summary>Forgets the clock watch's memory.</summary>
        private static void ResetClocks()
        {
            unheldSince.Clear();
            seenClocks.Clear();
            feedTargets.Clear();
            threatsSeen.Clear();
            threatRooms.Clear();
        }

        /// <summary>One candidate: carried, or how long without a holder, and the alarm when (a) or (b) holds.</summary>
        private static void Consider(string key, bool carried, double now, WorkClass cls, float left, Hull site, string label, string mechanism)
        {
            seenClocks.Add(key);
            if (carried) { unheldSince.Remove(key); return; }
            if (!unheldSince.TryGetValue(key, out double since)) { unheldSince[key] = since = now; }
            double unheld = now - since;
            float limit = LeaseRules.ParkAfter(cls) + LeaseRules.ExpireAfter(cls) + ClockMargin;
            Character nearest = null;
            float walk = float.PositiveInfinity;
            if (site != null)
            {
                foreach (var c in idle)
                {
                    float s = HullChart.Seconds(c, site);
                    if (s < walk) { walk = s; nearest = c; }
                }
            }
            bool late = unheld > limit;
            bool tight = unheld >= FreshUnheld && nearest != null && left < walk + WalkMargin;
            if (!late && !tight) { return; }
            string why = tight ? $"最近的閒人 {nearest.Name} 走過去要 {walk:0} 秒" : $"已經 {unheld:0} 秒沒人（上限 {limit:0} 秒）";
            Audit.Note(Audit.Category.Clock, mechanism, key,
                $"{label}@{PlayerWatch.RoomName(site)}（剩 {Math.Max(0f, left):0} 秒；閒著：{IdleWords()}；{why}）");
        }

        /// <summary>
        /// A feed offer is carried: a lease on its key or the same kind and target; an open offer: any damage-control lease on
        /// its target or room; a bot whose current work aims at its target (vanilla); a player seen on it.
        /// </summary>
        private static bool CarriesOffer(in WorkOffer o, Hull site)
        {
            if (Leases.Holder(o.Key) != null) { return true; }
            foreach (var l in Leases.Table)
            {
                if (l.Kind == o.Key.Kind && l.Key.Target == o.Key.Target) { return true; }
                if (o.Advisory && IsDamageKind(l.Kind) && (l.Key.Target == o.Key.Target || (o.SiteHull != 0 && l.Offer.SiteHull == o.SiteHull))) { return true; }
            }
            foreach (var aim in aims.Keys)
            {
                if (aim.ID == o.Key.Target) { return true; }
                if (site != null && aim is Gap gap && gap.linkedTo.Contains(site) && IsDamageKind(o.Key.Kind)) { return true; }
            }
            foreach (var p in players)
            {
                if (PlayerWatch.DoingTarget(p) is int target && target != 0 && (target == o.Key.Target || (site != null && target == site.ID))) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A damage-control threat is carried: a damage-control lease on its target or room; a dispatch duty on it (with the
        /// claims off there is no lease); a bot whose current work aims at its item or one of its breaches; a player seen on it.
        /// </summary>
        private static bool CarriesThreat(DamageControl.Threat t)
        {
            int target = Dispatch.OpenTarget(t);
            var rooms = threatRooms;
            rooms.Clear();
            if (t.Hull != null) { rooms.Add(t.Hull.ID); }
            if (t.Item?.CurrentHull != null) { rooms.Add(t.Item.CurrentHull.ID); }
            if (t.Gaps != null) { foreach (var g in t.Gaps) { foreach (var h in g.linkedTo.OfType<Hull>()) { rooms.Add(h.ID); } } }
            foreach (var l in Leases.Table)
            {
                if (IsDamageKind(l.Kind) && ((target != 0 && l.Key.Target == target) || rooms.Contains(l.Offer.SiteHull))) { return true; }
            }
            foreach (var bot in bots)
            {
                var duty = Dispatch.DutyOf(bot, out var item);
                if (duty == Dispatch.Duty.None) { continue; }
                if (t.Item != null && item == t.Item) { return true; }
                if (t.Kind is DamageControl.ThreatKind.Pool or DamageControl.ThreatKind.Buoyancy && duty == Dispatch.Duty.Seal) { return true; }
                if (t.Kind == DamageControl.ThreatKind.Pumps && duty == Dispatch.Duty.Pumps) { return true; }
            }
            if (t.Item != null && aims.ContainsKey(t.Item)) { return true; }
            if (t.Gaps != null && t.Gaps.Any(g => aims.ContainsKey(g))) { return true; }
            foreach (var p in players)
            {
                if (t.Gaps != null && PlayerWatch.WeldingGap(p) is Gap welding && t.Gaps.Contains(welding)) { return true; }
                if (t.Item != null && (PlayerWatch.Repairing(t.Item) == p || PlayerWatch.AtItem(t.Item) == p)) { return true; }
            }
            return false;
        }

        /// <summary>The 2.20 damage-control kinds (a fire team, a dispatch duty, a door job).</summary>
        private static bool IsDamageKind(WorkKind kind) => kind is WorkKind.DamageDuty or WorkKind.FireTeam or WorkKind.DoorJob;

        /// <summary>A threat in words ("破洞", "電力 配電箱"…).</summary>
        private static string ThreatWords(DamageControl.Threat t) => t.Kind switch
        {
            DamageControl.ThreatKind.Pool => $"破洞 {t.Gaps?.Count ?? 0} 處",
            DamageControl.ThreatKind.Buoyancy => "壓載艙／氣閘破洞（浮力）",
            DamageControl.ThreatKind.Crush => "壓毀深度",
            DamageControl.ThreatKind.Power => $"電力 {t.Item?.Name}",
            DamageControl.ThreatKind.Meltdown => $"反應爐過熱 {t.Item?.Name}",
            DamageControl.ThreatKind.Pumps => "積水、泵浦沒在抽",
            DamageControl.ThreatKind.Air => $"氧氣 {t.Item?.Name}",
            _ => $"設備 {t.Item?.Name}",
        };
    }
}
