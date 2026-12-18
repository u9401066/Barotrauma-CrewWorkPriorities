// 2.22.4 K3 (SPEC-2.22.4 §3.4, §9). What the breach and fire feeds share once a second: who aims at which hazard without
// a lease, the players on one, the declared reasons nobody is sent (Deferred), the free test the owners use, and the
// "nobody can get to it" line. App layer: reads the features (Dispatch, FireFighting, FireSafety) and the board.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The breach and fire incidents' shared reads and their player line (2.22.4).</summary>
    internal static class HazardIncidents
    {
        /// <summary>The stake of the breach line, and of a fire line with nobody near (§9: Ship; exempt from the caps only while sinking).</summary>
        private static readonly Stake ShipWarning = new Stake(Layer.Ship, 1f, 1f, 0f);
        /// <summary>Seconds before the same bot may say the same incident line again (one per run anyway).</summary>
        private const float LineCooldown = 60f;

        /// <summary>Each hull's managed bot whose current work aims at one of its outer gaps (vanilla FixLeak, with or without a lease).</summary>
        private static readonly Dictionary<int, Character> weldAims = new Dictionary<int, Character>();
        /// <summary>Each hull's managed bot whose current work is its fire (vanilla ExtinguishFire).</summary>
        private static readonly Dictionary<int, Character> fireAims = new Dictionary<int, Character>();
        /// <summary>Hulls where a player of the crew holds an extinguisher.</summary>
        private static readonly HashSet<int> playerFires = new HashSet<int>();
        /// <summary>Scratch: the free bots of one free test.</summary>
        private static readonly List<Character> free = new List<Character>();
        /// <summary>The game second of the last read (both feeds call <see cref="Read"/>; the second one reads nothing).</summary>
        private static double readAt = double.NaN;

        /// <summary>Round start: forgets the reads (the feeds' own memory is theirs).</summary>
        internal static void Reset()
        {
            weldAims.Clear();
            fireAims.Clear();
            playerFires.Clear();
            free.Clear();
            readAt = double.NaN;
        }

        /// <summary>Once a second (the first feed to ask): who aims at which hazard, and the players holding an extinguisher.</summary>
        internal static void Read(double now)
        {
            if (now == readAt) { return; }
            readAt = now;
            weldAims.Clear();
            fireAims.Clear();
            playerFires.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || c.IsIncapacitated) { continue; }
                if (PlayerWatch.IsHuman(c))
                {
                    if (c.CurrentHull != null && Sides.IsCrew(c) && OpenWork.Extinguishing(c)) { playerFires.Add(c.CurrentHull.ID); }
                    continue;
                }
                if (!Config.IsManagedBot(c)) { continue; }
                var aim = Executor.AimOf((c.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective);
                if (aim is Gap g && !g.IsRoomToRoom && HullOf(g) is Hull leak) { weldAims.TryAdd(leak.ID, c); }
                else if (aim is Hull burning) { fireAims.TryAdd(burning.ID, c); }
            }
        }

        /// <summary>The room an outer gap lets water into (its first linked hull; null: none).</summary>
        internal static Hull HullOf(Gap gap)
        {
            if (gap == null) { return null; }
            foreach (var e in gap.linkedTo)
            {
                if (e is Hull h) { return h; }
            }
            return null;
        }

        /// <summary>
        /// Why nobody is sent to this breach, declared (null: none): damage control's own reason (K4), a player welding it, a
        /// bot welding it without a lease, damage control not running (vanilla's AI has it), its duties not leased, a ballast
        /// or airlock room (only buoyancy), or its pool's clock beyond the dispatch's horizon (vanilla's AI has it).
        /// </summary>
        internal static string BreachDeferred(Hull hull, float soonest)
        {
            if (Dispatch.WhyUnstaffed(hull.ID) is string why && why.Length > 0) { return why; }
            if (PlayerWatch.WeldingIn(hull) > 0) { return "玩家在補"; }
            if (weldAims.ContainsKey(hull.ID)) { return "有人在補（沒有租約）"; }
            if (!Dispatch.On) { return "損管沒啟動，交給原版"; }
            if (!WorkBoard.IsOn(WorkKind.DamageDuty)) { return "損管任務沒走租約"; }
            if (!DamageControl.MeantDry(hull) && !(soonest <= Dispatch.Settings.Horizon)) { return "壓載艙或氣閘，只影響浮力"; }
            if (!(soonest <= Dispatch.Settings.Horizon)) { return "還不急，交給原版"; }
            return null;
        }

        /// <summary>
        /// Why nobody is sent to this fire, declared (null: none): the fire team's own reason (K4), a player fighting it, a bot
        /// fighting it without a lease, fire safety shutting it in to starve it, or the fire team not leased.
        /// </summary>
        internal static string FireDeferred(Hull hull)
        {
            if (FireFighting.WhyUnstaffed(hull.ID) is string why && why.Length > 0) { return why; }
            if (playerFires.Contains(hull.ID)) { return "玩家在滅火"; }
            if (fireAims.ContainsKey(hull.ID)) { return "有人在滅火（沒有租約）"; }
            if (FireSafety.Containing(hull)) { return "關門悶熄"; }
            if (!WorkBoard.IsOn(WorkKind.FireTeam)) { return "滅火隊沒走租約"; }
            return null;
        }

        /// <summary>
        /// The free test of a hand for this hazard: the roster's part of the owners' own (Dispatch.Leases DutyNeed: aboard,
        /// fit, not on the fire team or a post, no more important lease; FireFighting.Leases TeamNeed: aboard, both hands, no
        /// more important lease), at the hull, and not escaping a fire or a blast. <see cref="FreeFor"/> adds the rest.
        /// </summary>
        internal static FreeNeed NeedFor(IncidentKind kind, Hull hull) => kind == IncidentKind.Fire
            ? new FreeNeed(WorkKind.FireTeam, WorkClass.Ship, float.NaN, hull, FreeFlags.MainSub | FreeFlags.Aboard | FreeFlags.BothHands,
                FreeClaims.Leased | FreeClaims.Escape | FreeClaims.Unfit)
            : new FreeNeed(WorkKind.DamageDuty, WorkClass.Ship, float.NaN, hull, FreeFlags.MainSub | FreeFlags.Aboard,
                FreeClaims.Unfit | FreeClaims.FireTeam | FreeClaims.Post | FreeClaims.Leased | FreeClaims.Escape);

        /// <summary>
        /// The managed bots free for this hazard now, into a reused list (read-only: no site recorded, no shadow count). The
        /// roster's test (<see cref="NeedFor"/>), and 2.22.4 review (incidents-1, incidents-2) two more: no live lease of the
        /// Life or Ship class already (a welder on the next hull, a fire-team member on the next room is not free: the
        /// roster only blocks a strictly more important lease), and the owner's own eligibility (Dispatch.CanSealFor: a hand
        /// now, a welder, not a medic held for an urgent patient, the seal cells' qualifications and blocks;
        /// FireFighting.CanJoin: fire-fighting in the profile, knows of it, may fight it, not held back by a full team).
        /// </summary>
        internal static List<Character> FreeFor(IncidentKind kind, Hull hull)
        {
            free.Clear();
            var need = NeedFor(kind, hull);
            foreach (var bot in Roster.Bots)
            {
                if (bot == null || bot.Removed || Roster.WhyNot(bot, need) != null) { continue; }
                if (Leases.Of(bot) is BoardLease held && held.Class <= WorkClass.Ship) { continue; }
                if (kind == IncidentKind.Fire ? !FireFighting.CanJoin(bot, hull) : !Dispatch.CanSealFor(bot, hull)) { continue; }
                free.Add(bot);
            }
            return free;
        }

        /// <summary>
        /// §9: once per run (until the radio delivers it), while nobody is on the incident (Detected or Unstaffed) with no
        /// declared reason and nobody is free for it (or <paramref name="blocker"/> says why nobody can: no welding fuel),
        /// the nearest bot that knows of it says so on the radio with its event key ("breach:&lt;hull&gt;",
        /// "fire:&lt;hull&gt;"), so one bot says it. 2.22.4 recheck (r3a-1): Detected too, so it speaks before the board's
        /// 「沒人走得開」 (the feeds run before the board's solve) and replaces it; not in a spell whose board line was
        /// already delivered (IncidentBook.Spoken: one line per event).
        /// </summary>
        internal static void MaybeSay(IncidentKind kind, Hull hull, Entity known, string blocker)
        {
            int key = hull.ID;
            var state = IncidentBook.State(kind, key);
            if ((state != IncidentState.Detected && state != IncidentState.Unstaffed) || IncidentBook.Said(kind, key)
                || IncidentBook.Spoken(kind, key) || IncidentBook.Deferred(kind, key) != null) { return; }
            if (blocker == null && FreeFor(kind, hull).Count > 0) { return; }
            var speaker = Speaker(kind, hull, known);
            if (speaker == null) { return; }
            string room = Awareness.RoomName(hull);
            string why = blocker ?? WhyNobody(kind, hull);
            string text = kind == IncidentKind.Fire
                ? Lines.Get("incident.fire.nobody", "[room]著火了，現在沒人能去滅（[why]）！", ("room", room), ("why", why))
                : Lines.Get("incident.breach.nobody", "[room]破了洞，現在沒人能去補（[why]）！", ("room", room), ("why", why));
            var stake = kind == IncidentKind.Fire && PeopleNear(hull) ? Speech.LifeWarning : ShipWarning;
            // 2.22.4 review (experience-3): said once the radio delivered it; a line the crisis caps (D7) dropped is tried again
            // next second unless the board's own "nobody can get away" line, free to speak meanwhile (IncidentBook.VoicesFor),
            // was delivered in this spell (IncidentBook.BoardSaid, r3a-1): then not both.
            if (Speech.Say(speaker, Talk.Help, Topic.Damage, text, $"cwpincident{(int)kind}.{key}", IncidentBook.SpeechKey(kind, key), stake, LineCooldown))
            {
                IncidentBook.MarkSaid(kind, key);
                Journal.Note(IncidentBookTag, $"{(kind == IncidentKind.Fire ? IncidentMachine.FireName : IncidentMachine.BreachName)} {room}：{speaker.Name} 喊沒人能去（{why}）", true);
            }
        }

        /// <summary>The journal tag of the incident lines.</summary>
        private const string IncidentBookTag = "事故";

        /// <summary>The nearest managed bot able to speak that knows of the hazard (I3: only what the crew knows; null: nobody).</summary>
        private static Character Speaker(IncidentKind kind, Hull hull, Entity known)
        {
            var kindOf = kind == IncidentKind.Fire ? Awareness.Kind.Fire : Awareness.Kind.Breach;
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var bot in Roster.Bots)
            {
                if (!Speech.CanSpeak(bot) || !Awareness.Knows(bot, kindOf, known)) { continue; }
                float d = Vector2.DistanceSquared(bot.WorldPosition, hull.WorldPosition);
                if (d < bestDistance) { bestDistance = d; best = bot; }
            }
            return best;
        }

        /// <summary>
        /// The [why] of the line from the roster (nobody free): most of the crew on Life work ("大家都在救人"), under a
        /// player's order, busy with other work, or nobody able at all. Ties go in that order.
        /// </summary>
        private static string WhyNobody(IncidentKind kind, Hull hull)
        {
            int saving = 0, ordered = 0, busy = 0;
            foreach (var bot in Roster.Bots)
            {
                if (bot == null || bot.Removed || !WorldState.IsAble(bot)) { continue; }
                var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
                if (manager != null && Roster.Ordered(manager)) { ordered++; }
                else if (Leases.Of(bot) is BoardLease l && l.Class == WorkClass.Life) { saving++; }
                else { busy++; }
            }
            if (saving > 0 && saving >= ordered && saving >= busy) { return Lines.Get("incident.why.saving", "大家都在救人"); }
            if (ordered > 0 && ordered >= busy) { return Lines.Get("incident.why.ordered", "大家都在照命令做事"); }
            if (busy > 0) { return Lines.Get("incident.why.busy", "大家都走不開"); }
            return Lines.Get("incident.why.nobody", "沒有人能動");
        }

        /// <summary>The words of the breach's blocker: no welding fuel aboard (the ship's ledger counts none).</summary>
        internal static string NoFuelWords() => Lines.Get("incident.why.nofuel", "沒有焊槍燃料");

        /// <summary>Someone of the crew (alive) is in the hull or a room next to it (a fire line's Life stake, §9).</summary>
        private static bool PeopleNear(Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || c.CurrentHull == null || !Sides.IsCrew(c)) { continue; }
                if (c.CurrentHull == hull) { return true; }
                foreach (var gap in hull.ConnectedGaps)
                {
                    if (gap != null && gap.linkedTo.Contains(c.CurrentHull)) { return true; }
                }
            }
            return false;
        }
    }
}
