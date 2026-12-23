// 2.22.4 (K4, SPEC-2.22.4 §3.4 Deferred, §5 K4 task 3): the fire team's "why nobody fights this fire", read by K3's
// Fire.Feed (HazardSignals.Deferred) once a second for each hull with a fire incident. Read-only: it asks the statics the
// fire team and fire safety decide with (this second's burning rooms, team, containment, extinguishers) and changes nothing.
// Ref R3: Barotrauma v1.15.40.0 (0d8280eb13) AIObjectiveExtinguishFires.cs / AIObjectiveExtinguishFire.cs (targetHull; the
// loop's CurrentSubObjective, AIObjective.cs, is the room being fought). API use only.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The fire teams' "why nobody fights this fire" for the fire incident (read-only).</summary>
    internal static partial class FireFighting
    {
        /// <summary>The whole second <see cref="WorkingExtinguishers"/> was last counted, and its answer.</summary>
        private static ref long extinguishersAt => ref Mine.extinguishersAt;
        private static ref int extinguishersWorking => ref Mine.extinguishersWorking;

        /// <summary>
        /// Why no fire team lease is on hull <paramref name="hullId"/> although it burns, in plain words for the incident line
        /// ("打不贏，先關門圍堵", "沒有能用的滅火器", "太危險：沒人能安全滅這場火" …); a bot fighting it outside the board (the
        /// 2.20.7 team with the board off, its own fire loop) is named as the reason too. Null when there is no reason to
        /// give: a team member's lease on the room (the incident sees it), no known fire there, or nothing explains it
        /// (incident rule I1 then asks).
        /// </summary>
        internal static string WhyUnstaffed(int hullId)
        {
            if (!Config.Enabled || !Config.IsAuthority) { return null; }
            Hull hull = null;
            foreach (var h in burning)
            {
                if (h.ID == hullId) { hull = h; break; }
            }
            if (hull == null) { return null; }
            // 2.22.4 review (incidents-6): a parked member's lease still holds the room: a declared pause, not "nobody sent".
            // 2.22.8 (K1): with the board granting the team, its own lease on the room and its own reasons (BoardWhy).
            var on = BoardDecides ? BoardLeaseOn(hull) : LeasedOn(hull);
            if (on != null) { return on.State == LeaseState.Parked ? $"{on.Bot?.Name} 的滅火工作暫停中" : null; }
            if (BoardDecides) { return FighterOutsideBoard(hull) ?? BoardWhy(hull); }
            if (!WorkBoard.IsOn(WorkKind.FireTeam) && assigned.Count > 0) { return "滅火隊照舊派（不經工作板）"; }
            if (FighterOutsideBoard(hull) is string fighter) { return fighter; }
            if (FireSafety.Containing(hull)) { return "打不贏，先關門圍堵"; }
            if (WorkingExtinguishers() == 0) { return "沒有能用的滅火器"; }
            if (FireSafety.On && NobodyMayFight(hull)) { return "太危險：沒人能安全滅這場火"; }
            if (teamComplete && TeamFor(hull) == 0) { return "滅火隊在別的房間"; }
            // 2.22.4 review (incidents-2): the team is complete and its members are on other rooms (TeamHull: the nearest
            // first); the rest are held back on purpose (HoldsBack), so this room waits for a member to come free.
            // 2.22.4 recheck (r2a-2): only while no other room has more members than its own share (TeamFor); a member over
            // its room's share while this one has none is no reason: null, so the line and I2 still report this room.
            if (teamComplete && assigned.Count > 0 && !OverShareElsewhere(hull)) { return "滅火隊滿了，先打別的房間"; }
            if (!AnyFireFighterProfile()) { return "沒有人的工作表有滅火"; }
            return null;
        }

        /// <summary>
        /// 2.22.8 (K1): why the board has no hand on this burning room: contained, no working extinguisher, every extinguisher
        /// already given to another room's keys, the board's block tally of the bots that were asked ("沒有滅火器 2、火場安全 1",
        /// or those who could go were given more important work), nobody allowed to fight it, nobody with fire-fighting in the
        /// profile. Null: nothing explains it (I1 asks).
        /// </summary>
        private static string BoardWhy(Hull hull)
        {
            if (FireSafety.Containing(hull)) { return "打不贏，先關門圍堵"; }
            if (WorkingExtinguishers() == 0) { return "沒有能用的滅火器"; }
            if (!PublishedOn(hull) && LiveRun(hull)) { return "滅火器都分給別的火場了"; }
            if (BlockedWhy(hull) is string blocked) { return blocked; }
            if (FireSafety.On && NobodyMayFight(hull)) { return "太危險：沒人能安全滅這場火"; }
            if (!AnyFireFighterProfile()) { return "沒有人的工作表有滅火"; }
            return null;
        }

        /// <summary>
        /// 2.22.8 review (experience-2): <see cref="BoardWhy"/>'s reason as said on the radio: the fixed reasons have their own
        /// line ids in the three languages; a tally or another module's words is free text (<see cref="Lines.Free"/>).
        /// </summary>
        private static string SpokenWhy(string why) => why switch
        {
            "打不贏，先關門圍堵" => Lines.Get("fire.why.contain", why),
            "沒有能用的滅火器" => Lines.Get("fire.why.noext", why),
            "滅火器都分給別的火場了" => Lines.Get("fire.why.given", why),
            "太危險：沒人能安全滅這場火" => Lines.Get("fire.why.danger", why),
            "沒有人的工作表有滅火" => Lines.Get("fire.why.profile", why),
            _ => Lines.Free(why, "fire.why.other", "沒人有空"),
        };

        /// <summary>2.22.8 (K1): a FireTeam key of this hull was published at the last publish.</summary>
        private static bool PublishedOn(Hull hull)
        {
            foreach (var key in offeredNow)
            {
                if (key.Target == hull.ID) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.22.4 recheck (r2a-2): some other burning room holds more fire-team leases than its share (<see cref="TeamFor"/>;
        /// TeamHull sends a member to its nearest burning room whatever the share). No allocation (2.22.4 recheck r3a-3:
        /// ClaimBook.Holders is the struct-enumerated key collection).
        /// </summary>
        private static bool OverShareElsewhere(Hull hull)
        {
            foreach (var h in burning)
            {
                if (h == hull) { continue; }
                int on = 0;
                foreach (var bot in book.Holders)
                {
                    if (book.Of(bot) is BoardLease lease && lease.Key.Target == h.ID) { on++; }
                }
                if (on > TeamFor(h)) { return true; }
            }
            return false;
        }

        /// <summary>A team member's lease on this room's fire (its key's target; an unparked one first; null: none).</summary>
        private static BoardLease LeasedOn(Hull hull)
        {
            BoardLease parked = null;
            foreach (var bot in book.Holders)
            {
                if (book.Of(bot) is not BoardLease lease || lease.Key.Target != hull.ID) { continue; }
                if (lease.State != LeaseState.Parked) { return lease; }
                parked ??= lease;
            }
            return parked;
        }

        /// <summary>
        /// 2.22.4 review (incidents-2): the fire incident's free test asks the fire team whether <paramref name="c"/> could join
        /// for <paramref name="hull"/> now (FireFighting's own rules, read-only, no allocation): a managed bot not held back by a
        /// complete team, not the badly hurt while a healthy candidate exists, knowing of this fire, allowed to fight it (fire
        /// safety), with fire-fighting in its profile now.
        /// </summary>
        internal static bool CanJoin(Character c, Hull hull)
        {
            if (c == null || hull == null || !c.IsBot || !Config.IsManagedBot(c) || HoldsBack(c)) { return false; }
            if (!Awareness.Knows(c, Awareness.Kind.Fire, hull)) { return false; }
            if (FireSafety.On && ((Casualty.IsWounded(c) && healthyCandidate) || !FireSafety.MayFight(c, hull))) { return false; }
            if (Config.GetProfile(c) is not Profile profile) { return false; }
            foreach (var entry in profile.Effective)
            {
                if (entry.Order == ExtinguishFires && WorldState.Holds(entry.When)) { return true; }
            }
            return false;
        }

        /// <summary>A bot whose own fire loop is on this room now ("Brady 在滅（自己的滅火工作）"); null: none.</summary>
        private static string FighterOutsideBoard(Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.IsIncapacitated || c.AIController is not HumanAIController ai) { continue; }
                if (ai.ObjectiveManager.CurrentObjective is AIObjectiveExtinguishFires fires && fires.CurrentSubObjective is AIObjectiveExtinguishFire fire && fire.targetHull == hull)
                {
                    return $"{c.Name} 在滅（自己的滅火工作）";
                }
            }
            return null;
        }

        /// <summary>Working extinguishers at home (counted at most once a second: it walks the item list).</summary>
        private static int WorkingExtinguishers()
        {
            long second = (long)GameClock.Now;
            if (second == extinguishersAt) { return extinguishersWorking; }
            extinguishersAt = second;
            extinguishersWorking = Extinguishers.WorkingAtHome();
            return extinguishersWorking;
        }

        /// <summary>Some managed bot able to work knows of this fire, and none of those may fight it (<see cref="FireSafety.MayFight"/>).</summary>
        private static bool NobodyMayFight(Hull hull)
        {
            bool known = false;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.IsIncapacitated || !c.IsBot || !Config.IsManagedBot(c) || !Awareness.Knows(c, Awareness.Kind.Fire, hull)) { continue; }
                known = true;
                if (FireSafety.MayFight(c, hull)) { return false; }
            }
            return known;
        }

        /// <summary>Some managed bot able to work has fire-fighting in its profile now.</summary>
        private static bool AnyFireFighterProfile()
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead || c.IsIncapacitated || !c.IsBot || !Config.IsManagedBot(c) || Config.GetProfile(c) is not Profile profile) { continue; }
                foreach (var entry in profile.Effective)
                {
                    if (entry.Order == ExtinguishFires && WorldState.Holds(entry.When)) { return true; }
                }
            }
            return false;
        }
    }
}
