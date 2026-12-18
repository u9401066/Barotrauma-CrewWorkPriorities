// 2.21.1 (Q1, 1e): the clock-without-a-holder monitor, once a second and read-only.
// 2.22.4 K3 (SPEC-2.22.4 §3.4 use 1): the breach and fire incidents' I1 runs with it (Outcomes.Incidents.cs).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 時鐘沒人扛 (I1): every running loss clock should have someone on it while someone is free. Candidates are the live
    /// feed's Critical or Floor offers with a finite clock (Q3's open read-only offers included) and damage control's threats
    /// with a clock within the dispatch's horizon (one per target by the open offers' rule, unless the feed already has a
    /// damage-control duty of the same duty on that target), never a Blocked entry nor a cover request (it protects work
    /// watched on its own entry). One is carried by whoever does its work (OpenWork: a lease of the same work, a bot whose
    /// current work aims at it, a player seen on it; never a lease of other work in the same room), and a threat also by a
    /// dispatch duty of its duty. Without a holder it alarms at the earlier of (a) ParkAfter + ExpireAfter of its class
    /// + 5 s, (b) after 3 s, the clock left shorter than the nearest idle bot's walk + 15 s (a bot idle under a player's
    /// order is no candidate: no mechanism may take it). One red line per key per round, naming the offer's source as the
    /// mechanism, and for a threat the dispatch while it runs, else vanilla ("損管未啟動").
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
        /// <summary>Damage-control duties the feed covered this second (target, duty): a threat of that duty there is not looked at again.</summary>
        private static readonly HashSet<(int Target, int Duty)> feedDuties = new HashSet<(int, int)>();
        /// <summary>The rooms of the threat being looked at (scratch, reused: no allocation per threat and second).</summary>
        private static readonly HashSet<int> threatRooms = new HashSet<int>();
        /// <summary>Threats already looked at this second (one per kind and target).</summary>
        private static readonly HashSet<(DamageControl.ThreatKind, int)> threatsSeen = new HashSet<(DamageControl.ThreatKind, int)>();

        /// <summary>The 1e monitor: the feed's clocks, then damage control's, and the count of what it looked at.</summary>
        private static void WatchClocks(double now)
        {
            int looked = 0;
            seenClocks.Clear();
            feedDuties.Clear();
            threatsSeen.Clear();
            foreach (var e in WorkFeed.Live())
            {
                looked++;
                var o = e.Offer;
                if (e.State == FeedState.Blocked || !(o.Critical || o.Floor) || !o.HasClock) { continue; }
                // A cover request carries the clock of the work it protects (coverclass) but loses nothing of its own: that
                // work's clock is watched on its own entry (by whoever holds it), so the request is never a candidate.
                if (o.Key.Kind == WorkKind.Cover) { continue; }
                if (o.Key.Kind == WorkKind.DamageDuty && o.Key.Target != 0) { feedDuties.Add((o.Key.Target, WorkKey.Family(o.Key.Sub))); }
                var site = Leases.HullOf(o.SiteHull);
                float left = o.Clock - (float)(now - e.LastHeard);
                // A dispatch duty beyond the dispatch's horizon has no clock for damage control (the same rule as the threats below).
                if (o.Key.Kind == WorkKind.DamageDuty && left > Dispatch.Settings.Horizon) { continue; }
                string label = string.IsNullOrEmpty(o.Label) ? WorkKinds.Label(o.Key.Kind) : o.Label;
                Consider($"feed:{o.Key}", CarriesOffer(o), now, o.Class, left, site, label, SourceWords(o));
            }
            // Threats exist in peacetime too (one breach): the dispatch acts on them only while it runs, else vanilla's own AI.
            bool dispatching = Dispatch.On;
            string threatMechanism = dispatching ? Audit.Mechanism.Dispatch : Audit.Mechanism.Vanilla;
            foreach (var t in DamageControl.Threats)
            {
                looked++;
                // Beyond the dispatch's horizon damage control itself counts a threat as having no clock.
                if (float.IsInfinity(t.Clock) || float.IsNaN(t.Clock) || t.Clock > Dispatch.Settings.Horizon) { continue; }
                // The open offer's own target rule (item, room, else the main sub) and duty: a threat whose open offer or
                // duty is on the feed isn't seen twice; another duty on the same room is (a pool and an idle pump).
                int target = Dispatch.OpenTarget(t);
                int duty = (int)Dispatch.DutyFor(t.Kind);
                if ((target != 0 && feedDuties.Contains((target, duty))) || !threatsSeen.Add((t.Kind, target))) { continue; }
                var site = t.Item?.CurrentHull ?? t.Hull ?? t.Gaps?.SelectMany(g => g.linkedTo.OfType<Hull>()).FirstOrDefault();
                string label = dispatching ? ThreatWords(t) : $"{ThreatWords(t)}（損管未啟動）";
                Consider($"threat:{t.Kind}:{target}", CarriesThreat(t), now, WorkClass.Ship, t.Clock, site, label, threatMechanism);
            }
            foreach (var key in unheldSince.Keys.Where(k => !seenClocks.Contains(k)).ToList()) { unheldSince.Remove(key); }
            // Its count is its own source (every live feed entry and threat, before any filter): 0 is a calm round.
            Audit.Watched(Monitor, "時鐘監看", looked);
            // 2.22.4: the breach and fire incidents unstaffed with no reason while someone is free (I1).
            WatchHazards(now);
        }

        /// <summary>Forgets the clock watch's memory.</summary>
        private static void ResetClocks()
        {
            unheldSince.Clear();
            seenClocks.Clear();
            feedDuties.Clear();
            threatsSeen.Clear();
            threatRooms.Clear();
            ResetHazardWatch();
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
        /// A feed offer is carried by whoever does its work (OpenWork, the backlog's rule too): a lease on its key or of the
        /// same work (an open offer's duty included: a fire fighter or a pump duty in the room doesn't carry an unsealed
        /// breach), a bot whose current work aims at it (vanilla), a player seen on it.
        /// </summary>
        private static bool CarriesOffer(in WorkOffer o)
        {
            if (Leases.Holder(o.Key) != null) { return true; }
            foreach (var l in Leases.Table)
            {
                if (OpenWork.LeaseDoes(l, o)) { return true; }
            }
            foreach (var aim in aims.Keys)
            {
                if (OpenWork.AimDoes(aim, o)) { return true; }
            }
            foreach (var p in players)
            {
                if (OpenWork.PlayerDoes(p, o)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// A damage-control threat is carried: a duty lease of its duty on its target or room; a dispatch duty on it (with the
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
            int family = (int)Dispatch.DutyFor(t.Kind);
            foreach (var l in Leases.Table)
            {
                // A duty lease of the threat's own duty (on its target, or a seal in one of its rooms); a fire fighter or
                // another duty in the same room is other work.
                if (!l.Live || l.Kind != WorkKind.DamageDuty || WorkKey.Family(l.Key.Sub) != family) { continue; }
                if ((target != 0 && l.Key.Target == target) || rooms.Contains(l.Offer.SiteHull)) { return true; }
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
