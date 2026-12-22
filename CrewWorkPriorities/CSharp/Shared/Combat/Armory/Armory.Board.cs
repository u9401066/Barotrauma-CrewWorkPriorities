// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the quartermaster's hand-over in a boarding as a shared wave-2 board job
// (ErrandSource.Quartermaster, 21). Who needs a weapon and which locked one is the old plan (Distribute every second while
// boarded: Quartermaster offers it instead of picking a keyholder); who can open the cabinet and brings it is the board's
// choice (the old keyholder test is the appraisal: a managed crewmate at home, not fighting, not tied up by another
// hand-over or issue, who may open it). Ship layer in the alert (APPROX: the gunnery post's share of everyone aboard).
// Wiring (C0): App/BoardKinds.Logistics calls Publish once a second.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the quartermaster's hand-over as a shared wave-2 board job.</summary>
    internal static partial class Armory
    {
        /// <summary>The report's group of the hand-over jobs.</summary>
        private const string BoardGroup = "軍需"; // 2.22.7 merge: the round line 雜務's group word (NOTES-K2 §3; was "代領")

        /// <summary>One unarmed bot's wanted hand-over.</summary>
        private sealed class Want
        {
            /// <summary>The unarmed bot.</summary>
            public Character Bot;
            /// <summary>Its &lt;Arm&gt;.</summary>
            public ArmEntry Arm;
            /// <summary>The locked weapon to bring.</summary>
            public Item Weapon;
            /// <summary>Found by the last plan.</summary>
            public bool Live;
            /// <summary>The offer's label (made when the weapon changes).</summary>
            public string Label;
            /// <summary>Its board job (made once).</summary>
            public BoardJob Job;
        }

        /// <summary>The wanted hand-overs by recipient.</summary>
        private static readonly Dictionary<Character, Want> wants = new Dictionary<Character, Want>();

        /// <summary>Quartermaster's board branch: the hand-over is wanted (the plan found it; the board picks the keyholder).</summary>
        private static void WantHandover(Character bot, ArmEntry arm, Item weapon)
        {
            if (!wants.TryGetValue(bot, out var w))
            {
                w = new Want { Bot = bot };
                wants[bot] = w;
            }
            if (w.Weapon != weapon || w.Label == null) { w.Label = $"代領：{weapon.Name} 給 {bot.Name}"; }
            w.Arm = arm;
            w.Weapon = weapon;
            w.Live = true;
        }

        /// <summary>Before each plan: every want is found again or dropped.</summary>
        private static void StaleWants()
        {
            foreach (var w in wants.Values) { w.Live = false; }
        }

        /// <summary>Once a second (BoardJobs.Sources): the wanted hand-overs while boarded, at most <see cref="ChoreBoard.Cap"/>.</summary>
        internal static void Publish(double now)
        {
            if (!ChoreBoard.On || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            PublishRacks(now);
            if (!Drawing) { return; }
            int n = 0;
            foreach (var w in wants.Values)
            {
                if (!w.Live || handovers.ContainsKey(w.Bot) || w.Weapon.Removed) { continue; }
                if (n >= ChoreBoard.Cap) { return; }
                var job = w.Job ??= new BoardJob
                {
                    Appraise = (bot, offer) => Appraise(w, bot),
                    Can = bot => bot != w.Bot && !IsLocked(w.Weapon, bot),
                    Act = lease => Act(w, lease),
                    Wanted = () => Wanted(w),
                    Ended = (lease, end, why) => Ended(w.Bot, lease),
                    Group = BoardGroup,
                    Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
                };
                var key = new WorkKey(WorkKind.Job, w.Bot.ID, (int)ErrandSource.Quartermaster);
                job.Offer = new WorkOffer(key, w.Label, "Armory", LeaseRules.ClassValue(WorkClass.Ship), siteHull: w.Weapon.CurrentHull?.ID ?? 0, cls: WorkClass.Ship,
                    ttl: 3f, stake: ChoreBoard.Ship());
                if (BoardJobs.Publish(job)) { n++; }
            }
        }

        /// <summary>
        /// The old keyholder test as an appraisal: a managed crewmate at home, not the recipient, not fighting, not bringing
        /// or waiting for another weapon, who may open the cabinet. Seconds: the walk to the weapon, then to the recipient.
        /// </summary>
        private static Appraisal Appraise(Want w, Character bot)
        {
            if (bot == w.Bot || !ChoreBoard.Able(bot) || !HomeScope.IsHome(bot.Submarine) || ManagerOf(bot)?.CurrentObjective is AIObjectiveCombat) { return Appraisal.Blocked("不能去"); }
            if (IsLocked(w.Weapon, bot) || pending.ContainsKey(bot) || Bringing(bot)) { return Appraisal.Blocked("打不開或在忙別的"); }
            // 2.25.0: the offer is Ship work, above a gun or the helm: nobody leaves a post for it, nor a medic the wounded.
            if (Tied(bot) is string tied) { return Appraisal.Blocked(tied); }
            if (bot.IsMedic) { return Appraisal.Blocked("醫官留著救人"); }
            return ChoreBoard.Trip(bot, w.Weapon.CurrentHull, w.Bot.CurrentHull, WorkClass.Ship, w.Weapon.ID);
        }

        /// <summary>The bot is the keyholder of a hand-over under way.</summary>
        private static bool Bringing(Character c)
        {
            foreach (var h in handovers.Values)
            {
                if (h.Keyholder == c) { return true; }
            }
            return false;
        }

        /// <summary>The grant: the granted keyholder brings the weapon (the old hand-over's start, the lease as the claim).</summary>
        private static Actuation Act(Want w, BoardLease lease)
        {
            var keyholder = lease.Bot;
            if (!ChoreBoard.On || keyholder == null || !w.Live || handovers.ContainsKey(w.Bot) || w.Weapon.Removed || IsLocked(w.Weapon, keyholder)) { return null; }
            var h = BeginHandover(w.Bot, w.Arm, w.Weapon, keyholder, Timing.TotalTime, lease);
            return h == null ? null : ChoreBoard.Bound(h.Objective, (float)HandoverLimit);
        }

        /// <summary>Still wanted: the hand-over under way is this lease's, or none is under way and the last plan found it.</summary>
        private static bool Wanted(Want w)
        {
            if (!ChoreBoard.On || !Settings.Enabled || !Drawing || w.Bot.Removed) { return false; }
            return handovers.TryGetValue(w.Bot, out var h) ? h.Lease != null : w.Live;
        }

        /// <summary>A hand-over's lease ended: settled now, as the next plan would (its objective is out of the keyholder's list).</summary>
        private static void Ended(Character bot, BoardLease lease)
        {
            if (!handovers.TryGetValue(bot, out var h) || h.Lease != lease) { return; }
            h.Lease = null;
            h.Lapsed = true;
            SettleHandovers(Timing.TotalTime);
        }

        /// <summary>A hand-over's board lease, if still live, is let go (out of the table first, so its Ended finds nothing).</summary>
        private static void LetGoHandover(Handover h)
        {
            var lease = h?.Lease;
            if (lease == null || !lease.Live) { return; }
            h.Lease = null;
            Leases.Release(lease, LeaseEnd.Released, "代領結束");
        }

        /// <summary>Round start: the board's side forgotten.</summary>
        private static void ResetBoard() => wants.Clear();
    }
}
