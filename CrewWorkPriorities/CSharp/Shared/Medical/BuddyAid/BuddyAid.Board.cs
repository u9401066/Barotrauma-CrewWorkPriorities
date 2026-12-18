// 2.22.6 K3 (SPEC-2.22.6 §3.5, §4.3; contract C0). With <CareFixes rescueboard> on and the board's jobs on, buddy aid's air is a
// BoardJob per crewmate in need (Sub = ErrandSource.BuddyAid 25, Target = the one in need): Life while their air clock is
// finite (AirClock: vanilla's oxygen rates), else Support 40. PickHelper's rules are the appraisal (managed, able, at home's
// life tier, on a joined sub, within MaxDistance, carrying the gear or able to fetch it on its side of the dock) and the way
// is seconds (the chart's walk, running for Life; the fetch when the gear is not carried, APPROX A56). The act is the existing
// AIObjectiveBuddyAir. Nobody able to bring the gear while someone else could go: the 2.22.5 problem line and its 120 s pause.
// The door requests are BuddyAid.BoardDoors.cs. The 2.22.5 own pick and its RosterSweep claim run only with rescueboard off.
// Wiring (C0, integrator): App/BoardKinds.MedicalJobs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Buddy aid on the board (2.22.6 §3.5, C6): the air jobs.</summary>
    internal static partial class BuddyAid
    {
        /// <summary>The report group of buddy aid's jobs.</summary>
        private const string BuddyGroup = "互助";
        /// <summary>Fetching the gear from a locker aboard (APPROX A56: the chart knows the walk, not the item's place).</summary>
        private const float FetchSeconds = 15f;
        /// <summary>A helper with the gear but none of its own may put it on itself first (2.22.5's −150 against −1000; APPROX A56).</summary>
        private const float OwnGearSeconds = 5f;
        /// <summary>The clock of someone already under lethal pressure (APPROX A55: the pressure kills within seconds).</summary>
        private const float LethalClock = 10f;
        /// <summary>A job this old with nobody able to bring the gear (and someone able to go) gives the 2.22.5 problem line.</summary>
        private const double GearGrace = 2.0;

        /// <summary>Buddy aid goes through the board: rescueboard on and the board's jobs on (off: the 2.22.5 own pick).</summary>
        private static bool OnBoard => Fixes.CareRescueBoard.On && BoardJobs.On;

        /// <summary>One crewmate's air job (built once; the offer refreshed each second).</summary>
        private sealed class AirJob
        {
            /// <summary>The one in need.</summary>
            public Character Patient;
            /// <summary>What they need now.</summary>
            public Need Need;
            /// <summary>The job's key.</summary>
            public WorkKey Key;
            /// <summary>The job published each second.</summary>
            public BoardJob Job;
            /// <summary>When it was first published (the gear check's grace).</summary>
            public double Since;
            /// <summary>When it was last published.</summary>
            public double Seen;
            /// <summary>Some bot could take it since the last second; some bot was refused only for the gear.</summary>
            public bool Fit, GearBlocked;
            /// <summary>
            /// Some fit bot could bring the gear, whatever its walk or risk said (2.22.6 review rescue-6: the "no gear aboard" pause
            /// is only for gear nobody can bring; a carrier held back by risk leaves the job up for the dead letter's reason).
            /// </summary>
            public bool GearReachable;
            /// <summary>The ones refused for the gear: their side of the dock.</summary>
            public readonly Dictionary<HomePlace, bool> Sides = new Dictionary<HomePlace, bool>();
            /// <summary>Dropped (the gear pause): not wanted any more.</summary>
            public bool Dropped;
        }

        /// <summary>The air jobs by the one in need.</summary>
        private static readonly Dictionary<Character, AirJob> airBoard = new Dictionary<Character, AirJob>();
        /// <summary>The objective each live buddy aid grant runs, and what it is for.</summary>
        private static readonly Dictionary<BoardLease, (Character Key, AIObjective Objective)> buddyGrants = new Dictionary<BoardLease, (Character, AIObjective)>();
        /// <summary>Air jobs to forget this second (reused).</summary>
        private static readonly List<Character> airGone = new List<Character>();

        /// <summary>Once a second from the board jobs' sources: the air jobs, then the door jobs.</summary>
        internal static void Publish(double now)
        {
            if (!OnBoard || !Config.Enabled || !Settings.Enabled || !Config.IsAuthority) { return; }
            foreach (var patient in Character.CharacterList)
            {
                if ((airJobs.TryGetValue(patient, out var held) && !held.Board) || (airCooldown.TryGetValue(patient, out double until) && now < until)) { continue; }
                var need = NeedOf(patient);
                if (need == Need.None) { continue; }
                if ((patient.IsIncapacitated || AwakeOutsider(patient)) && !Awareness.Known(Awareness.Kind.Patient, patient)) { continue; }
                if (!airBoard.TryGetValue(patient, out var job))
                {
                    job = NewAirJob(patient, now);
                    airBoard[patient] = job;
                }
                if (job.Need != need)
                {
                    job.Need = need;
                    job.Sides.Clear();
                }
                if (now - job.Since >= GearGrace && !job.Fit && !job.GearReachable && job.GearBlocked && Leases.Holder(job.Key) == null)
                {
                    NoGear(job, now);
                    continue;
                }
                job.Fit = false;
                job.GearBlocked = false;
                job.GearReachable = false;
                job.Sides.Clear();
                job.Seen = now;
                PublishAir(job);
            }
            airGone.Clear();
            foreach (var pair in airBoard)
            {
                if (pair.Value.Seen < now && (pair.Value.Dropped || Leases.Holder(pair.Value.Key) == null)) { airGone.Add(pair.Key); }
            }
            foreach (var gone in airGone) { airBoard.Remove(gone); }
            airGone.Clear();
            PublishDoors(now);
        }

        /// <summary>The air job's offer this second: Life with the air clock when finite (the life floor), else Support.</summary>
        private static void PublishAir(AirJob job)
        {
            var patient = job.Patient;
            float clock = AirClock(patient, job.Need);
            bool life = !float.IsInfinity(clock);
            var cls = life ? WorkClass.Life : WorkClass.Support;
            var w = Weights.Default;
            Stake? stake = life ? new Stake(Layer.Life, 1f, w.LifeQ, w.DefaultWork) : null;
            var needs = patient.IsBot ? WorkNeeds.None : WorkNeeds.ForPlayer;
            job.Job.Offer = new WorkOffer(job.Key, $"送{NeedName(job.Need)}@{patient.Name}", "BuddyAid", LeaseRules.ClassValue(cls), clock: clock,
                siteHull: patient.CurrentHull?.ID ?? 0, cls: cls, needs: needs, ttl: 3f, floor: life, stake: stake);
            BoardJobs.Publish(job.Job);
        }

        /// <summary>
        /// Seconds until the one in need dies of no air (APPROX A55, vanilla's rates: CharacterHealth.UpdateOxygen, Barotrauma
        /// v1.15.40.0 CharacterHealth.cs:1046–1080, Ref R75: unconscious −max(0.1, 1 − resistance)/s down to −100; awake −5 × (1 −
        /// resistance)/s while OxygenAvailable &lt; InsufficientOxygenThreshold 30 (:95), then the unconscious 100); under lethal
        /// pressure LethalClock; a room turning deadly: its suit-run clock. +infinity: their air holds (a suit brought early).
        /// </summary>
        private static float AirClock(Character c, Need need)
        {
            var hull = c.CurrentHull;
            if (need == Need.Suit && hull != null)
            {
                if (hull.LethalPressure > 0f) { return LethalClock; }
                if (DamageControl.SuitUp && SuitRun.On && SuitRun.Lethal(hull) is float soon && soon < float.PositiveInfinity) { return Math.Max(LethalClock, soon); }
            }
            bool noAir = c.AnimController.HeadInWater || hull == null || hull.OxygenPercentage < LowAir || c.OxygenAvailable < CharacterHealth.InsufficientOxygenThreshold;
            if (!noAir) { return float.PositiveInfinity; }
            float resistance = c.CharacterHealth.OxygenLowResistance;
            float down = Math.Max(0.1f, 1f - resistance);
            if (c.IsUnconscious) { return Math.Max(1f, (c.Oxygen + 100f) / down); }
            return Math.Max(0f, c.Oxygen) / (5f * Math.Max(0.01f, 1f - resistance)) + 100f / down;
        }

        /// <summary>
        /// Nobody can bring the gear on any side someone could go from (2.22.5's rule): the problem line, the 120 s pause, the
        /// job withdrawn.
        /// </summary>
        private static void NoGear(AirJob job, double now)
        {
            var patient = job.Patient;
            airCooldown[patient] = now + NoneAboardCooldown;
            job.Dropped = true;
            BoardJobs.Withdraw(job.Key, "沒有可用的裝備");
            string where = HomeScope.Station == null ? "船上" : $"能去的人那邊（{string.Join("、", job.Sides.Keys.Select(HomeScope.PlaceName))}）都";
            Log.Problem(LogArea.Medical, $"[CWP 互助] {patient.Name} 需要{NeedName(job.Need)}，但{where}沒有可用的（要有氧氣瓶；工作板）", Color.Orange);
        }

        /// <summary>An air job and its callbacks, built once.</summary>
        private static AirJob NewAirJob(Character patient, double now)
        {
            var job = new AirJob { Patient = patient, Key = new WorkKey(WorkKind.Job, patient.ID, (int)ErrandSource.BuddyAid), Since = now, Need = Need.None };
            job.Job = new BoardJob
            {
                Appraise = (bot, offer) => AppraiseAir(job, bot),
                Act = lease => ActAir(job, lease),
                Wanted = () => OnBoard && Settings.Enabled && !job.Dropped && NeedOf(patient) != Need.None,
                Ended = (lease, end, why) => EndedAir(job, lease),
                Group = BuddyGroup,
            };
            return job;
        }

        /// <summary>PickHelper's rules for one bot as blocks and seconds (the walk, the fetch), the room's risk within the class cap.</summary>
        private static Appraisal AppraiseAir(AirJob job, Character bot)
        {
            var patient = job.Patient;
            string why = HelperUnfit(bot, patient, patient.WorldPosition);
            if (why == null && !CanBring(job, bot))
            {
                job.GearBlocked = true;
                why = $"沒有可用的{NeedName(job.Need)}";
            }
            else if (why == null) { job.GearReachable = true; }
            if (why == null)
            {
                var hull = patient.CurrentHull;
                bool life = job.Job.Offer.Class == WorkClass.Life;
                float seconds = hull == null ? float.PositiveInfinity : HullChart.Seconds(bot, hull, running: life, out bool exact);
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { why = "走不到"; }
                else
                {
                    var carried = Carried(bot, job.Need);
                    if (carried == null) { seconds += FetchSeconds; }
                    else if (!HumanAIController.HasDivingGear(bot, 0f, true)) { seconds += OwnGearSeconds; }
                    if (Risky(bot, hull, life, job.Job.Offer, out var parts, out float risk) is string block) { why = block; }
                    else
                    {
                        job.Fit = true;
                        return new Appraisal(seconds, false, risk, parts, 0f, 0f);
                    }
                }
            }
            return Appraisal.Blocked(why);
        }

        /// <summary>
        /// PickHelper's per-bot rules (null: the bot may help): managed and able, at home's life tier in a room, on a sub joined
        /// to the one in need's, within MaxDistance of <paramref name="pos"/>. The roster's own test (free, orders) is the board's.
        /// </summary>
        private static string HelperUnfit(Character bot, Character target, Vector2 pos)
        {
            if (bot == null || bot == target || !bot.IsBot || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController) { return "不歸 CWP 管"; }
            if (!CanHelp(bot)) { return "不能行動"; }
            if (bot.CurrentHull == null || !HomeScope.IsLifeHome(bot.Submarine)) { return "不在船上"; }
            if (target.Submarine != null && !bot.Submarine.IsConnectedTo(target.Submarine)) { return "不在相連的船上"; }
            return Vector2.Distance(bot.WorldPosition, pos) > MaxDistance ? "太遠" : null;
        }

        /// <summary>The room's risk for the bot over the work (HazardMap) within its class's cap; null: within, else why not.</summary>
        private static string Risky(Character bot, Hull hull, bool life, in WorkOffer offer, out RiskParts parts, out float risk)
        {
            parts = default;
            risk = 0f;
            if (!Fixes.Risk.On || hull == null) { return null; }
            var w = Weights.Default;
            parts = HazardMap.Appraise(bot, hull.ID, w.DefaultWork, running: life, fireWork: false, out string block);
            risk = Risk.Combine(parts);
            if (block != null) { return block; }
            float lives = offer.Stake.Explicit ? offer.Stake.Lives * offer.Stake.Q : life ? w.LifeQ : 0f;
            return Risk.WithinCap(offer.Class, risk, lives, w, out string over) ? null : over ?? "自身風險太高";
        }

        /// <summary>The 2.22.5 CanBring: the bot carries the gear, or its side of the dock has one to fetch (cached per side per second).</summary>
        private static bool CanBring(AirJob job, Character bot)
        {
            var need = job.Need;
            if (Carried(bot, need) != null) { return true; }
            var side = HomeScope.PlaceOf(bot.Submarine);
            if (job.Sides.TryGetValue(side, out bool has)) { return has; }
            var patient = job.Patient;
            var consumer = HomeScope.PlaceOf(patient.Submarine);
            bool body = BodyOk(patient, need);
            has = SideHas(bot, need, consumer, body);
            job.Sides[side] = has;
            return has;
        }

        /// <summary>
        /// The bot's side of the dock has the gear to fetch for a patient of <paramref name="consumer"/>'s place (with
        /// <paramref name="body"/>, a player's suit without a tank and a tank to put in it do too): one walk over the items.
        /// </summary>
        private static bool SideHas(Character bot, Need need, HomePlace consumer, bool body)
        {
            var gear = FetchFilter(bot, need, consumer);
            var suit = body ? FetchFilter(bot, need, consumer, body: true) : null;
            var tank = body ? FetchFilter(bot, Need.Tank, consumer) : null;
            bool hasSuit = false, hasTank = false;
            foreach (var item in Item.ItemList)
            {
                if (gear(item)) { return true; }
                if (suit != null && !hasSuit && suit(item)) { hasSuit = true; }
                if (tank != null && !hasTank && tank(item)) { hasTank = true; }
            }
            return hasSuit && hasTank;
        }

        /// <summary>The grant: the existing AIObjectiveBuddyAir, the 2.22.5 lines; registered as the helper's job (IsHelping).</summary>
        private static Actuation ActAir(AirJob job, BoardLease lease)
        {
            var bot = lease?.Bot;
            var patient = job.Patient;
            var need = NeedOf(patient);
            if (bot?.AIController is not HumanAIController || need == Need.None || !OnBoard) { return null; }
            AIObjectiveBuddyAir objective = null;
            bool early = !patient.IsIncapacitated && need == Need.Suit && EarlySuit(patient, patient.CurrentHull);
            string state = patient.IsIncapacitated ? "倒地沒有空氣" :
                early ? $"沒有潛水衣，在 {Storage.HullName(patient.CurrentHull)}（{DeadlyText(patient.CurrentHull)}）" : "沒有潛水裝快沒氣了";
            Log.Key(LogArea.Medical, $"[CWP 互助] {patient.Name} {state} → {bot.Name} 帶{NeedName(need)}過去{(early ? "（playersuit）" : "")}（工作板）", Color.LightBlue);
            if (early)
            {
                Speech.Say(bot, Talk.Report, Topic.Buddy, Lines.Get("ship.playersuit.fetch", "[player]，你沒有潛水衣，我去拿一件給你！", ("player", patient.Name)),
                    $"cwpplayersuit{patient.ID}", 60f);
            }
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    objective = new AIObjectiveBuddyAir(l.Bot, manager, patient, need);
                    airJobs[patient] = new Job { Helper = l.Bot, Objective = objective, LastCurrent = Timing.TotalTime, Board = true };
                    buddyGrants[l] = (patient, objective);
                    return objective;
                },
            };
        }

        /// <summary>An air grant ended: the helper's job is forgotten; given: the 60 s pause, failed: the 30 s pause (2.22.5's).</summary>
        private static void EndedAir(AirJob job, BoardLease lease)
        {
            if (lease == null || !buddyGrants.TryGetValue(lease, out var grant)) { return; }
            buddyGrants.Remove(lease);
            var patient = job.Patient;
            if (airJobs.TryGetValue(patient, out var held) && held.Objective == grant.Objective) { airJobs.Remove(patient); }
            double now = Timing.TotalTime;
            if (grant.Objective.IsCompleted) { airCooldown[patient] = now + GivenCooldown; }
            else if (grant.Objective is AIObjectiveBuddyAir air && air.Failed) { airCooldown[patient] = now + FailCooldown; }
        }

        /// <summary>Round start: the board's air and door jobs and grants.</summary>
        private static void ResetBoard()
        {
            airBoard.Clear();
            airGone.Clear();
            buddyGrants.Clear();
            doorBoard.Clear();
            doorGone.Clear();
            cutters.Clear();
        }
    }
}
