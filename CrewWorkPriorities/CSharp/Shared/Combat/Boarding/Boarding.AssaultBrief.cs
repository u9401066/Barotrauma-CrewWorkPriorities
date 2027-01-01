using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Offer a private, interruptible briefing. Rebuild the report when the officer actually reaches the leader.</summary>
    internal static partial class Boarding
    {
        /// <summary>Even a neutralised vessel keeps the radio in crisis. Allow only its private post-action report.</summary>
        internal static bool BriefAfterAction(bool station, IncidentState? state, bool live, bool quiet) =>
            !station && live && quiet && state is IncidentState.Contained or IncidentState.Recovered;

        private static void BriefTick()
        {
            var watch = Mine.brief;
            double now = GameClock.Now;
            if (!Cadence.Due(ref watch.Next, now, 5.0)) { return; }
            if (!BriefOn)
            {
                if (watch.Target != 0) { watch.Clear(); }
                return;
            }
            if (!Speech.PrivateReportOn(Topic.Board) || now < watch.WaitingUntil || now < watch.Recheck) { return; }
            var leader = Speech.Listener?.Invoke();
            if (!Players.Able(leader)) { return; }
            int id = watch.Contact(ShipContact(), KnownAssaultTarget(true), leader, now);
            if (id == 0 || !watch.ReadyToSpeak(now)) { return; }
            bool afterAction = !watch.Station && BriefAfterAction(watch.Station, IncidentBook.State(IncidentKind.EnemyVessel, id),
                ShipMode.Live, ShipMode.Quiet);
            if (!Speech.MayTell(leader, Word.Other, now, afterAction) || AssaultEmergency()) { return; }
            var officer = OfficerFor(leader, watch.Officer);
            if (officer == null) { return; }
            watch.Officer = officer;
            if ((watch.Station || !Awareness.Enabled) && AssaultTarget(watch.Station, out _, officer)?.ID != id) { return; }
            int ticket = ++watch.Ticket;
            watch.WaitingUntil = now + 20;
            bool Wanted() => BriefOn && Speech.PrivateReportOn(Topic.Board) && watch.Valid(ticket, GameClock.Now) &&
                (afterAction || !Speech.Policy.InCrisis) &&
                Players.Able(leader) && Speech.CanSpeak(officer) && Speech.Listener?.Invoke() == leader;

            void Deliver()
            {
                if (!Wanted()) { return; }
                watch.WaitingUntil = 0;
                watch.Recheck = GameClock.Now + 10;
                if (!CombatRoles.OfficerOnWatch(officer) || !Speech.Hears(officer, leader) ||
                    (!watch.Station && !Fixes.IncidentEnemyVessel.On)) { return; }
                var plan = PlanAssault(officer, leader, watch.Station);
                if (!plan.TargetKnown || plan.TargetId != id || AssaultEmergency()) { return; }
                if (afterAction && !BriefAfterAction(watch.Station, IncidentBook.State(IncidentKind.EnemyVessel, id),
                    ShipMode.Live, ShipMode.Quiet)) { return; }
                SpeakBrief(watch, plan, GameClock.Now, afterAction);
            }

            if (!afterAction && watch.Said == null && Speech.ApproachEnabled && Speech.Approach != null &&
                Speech.Approach(officer, leader, Wanted, Deliver)) { return; }
            Deliver();
        }

        /// <summary>Use public stock, observed gear and confirmed escorts. Count a magazine as a magazine.</summary>
        private static void SpeakBrief(AssaultWatch watch, AssaultPlan plan, double now, bool afterAction)
        {
            var officer = watch.Officer;
            var leader = watch.Leader;
            var gear = watch.Memory.Observe(officer, leader, watch.Station, now);
            var stock = Armory.AssaultStock(officer, plan.MissingGuards);
            string key = gear.Fresh ? gear.Key : "";
            string state = $"{plan.Blocked}/{plan.Firing}/{plan.Fighters}/{plan.Escorts}/{stock.Enough}";
            // Losing sight alone is not new advice. Do not repeat inventory changes one round at a time.
            if (!watch.Due(state, key, now))
            {
                if (gear.Fresh && key.Length == 0) { watch.LastGear = ""; }
                watch.Recheck = now + 30;
                return;
            }
            string advice = GearLine(key);
            string site = watch.Station ? Lines.Get("assault.station", "敵對站點") : Lines.Get("assault.ship", "敵船");
            string caution;
            if (plan.Blocked) { caution = Lines.Get("assault.hold", "先暫緩，請核對風險與留守。"); }
            else if (plan.MissingGuards > stock.Equipped)
            {
                caution = Lines.Get("assault.issue", "公庫還缺 [n] 套，請核對槍枝和相容備彈。", ("n", (plan.MissingGuards - stock.Equipped).ToString()));
            }
            else if (!string.IsNullOrEmpty(plan.Candidates))
            {
                caution = Lines.Get("assault.suggest", "建議由 [names] 擔任護衛，等您下令。", ("names", plan.Candidates));
            }
            else { caution = Lines.Get("assault.check", "出發前請點名，確認撤回路線。"); }
            string line = Lines.Get("assault.brief", "[who]，[site]行動，護衛已編 [have]/[need] 人。公庫有槍 [guns] 把（已裝 [ready]），[rounds] 發、[mags] 匣，可再配 [sets] 人，另有 [unknown] 件供彈未確認。[hold][tip]",
                ("who", leader.DisplayName), ("site", site), ("have", plan.Escorts.ToString()), ("need", plan.Fighters.ToString()),
                ("guns", stock.Guns.ToString()), ("ready", stock.Ready.ToString()), ("rounds", stock.Rounds.ToString()),
                ("mags", stock.Magazines.ToString()), ("sets", stock.Equipped.ToString()), ("unknown", stock.Unknown.ToString()),
                ("hold", caution), ("tip", advice));
            // The conversation above already owns the walk. Topic.Board goes straight to the addressed player.
            if (!Speech.TellBoarding(officer, leader, line, afterAction)) { return; }
            watch.Last = now;
            watch.Said = state;
            watch.LastGear = key;
            watch.Recheck = now + 30;
        }

        private static string GearLine(string key) => key switch
        {
            "water.suit" => Lines.Get("assault.suit", "請先穿好適合深度的潛水服。"),
            "water.air" => Lines.Get("assault.air", "請確認供氧並預留返航用量。"),
            "station.armor" or "vessel.armor" => Lines.Get("assault.armor", "建議加強軀幹防護。"),
            "station.helmet" or "vessel.helmet" => Lines.Get("assault.helmet", "建議先戴好頭盔。"),
            "station.gun" or "vessel.gun" => Lines.Get("assault.gun", "請確認武器和相容備彈都在手邊。"),
            _ => "",
        };
    }
}
