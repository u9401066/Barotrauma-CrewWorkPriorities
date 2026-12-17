using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 損管調度 (damage-control dispatch). Up to 2.17.1 damage control went by rings around a "dry base" that was worked
    /// out anew each second: as breached rooms flooded they dropped out of the base, the base looked sealed, and the
    /// repairs (the reactor first) went ahead of 45 open breaches. Now every threat has a clock, how many seconds
    /// until something is lost (<see cref="DamageControl.Threats"/>), and once a second each available bot gets one job
    /// (seal, power, pumps, a device, oxygen) by those clocks, the shortest first: lives first (fire safety, the
    /// downed, suits stay as they are), then whatever is lost soonest. The reactor gets at most
    /// <see cref="Settings.ReactorHands"/>, players and ordered bots on it included.
    /// </summary>
    internal static partial class Dispatch
    {
        internal static Module Register() => new Module("損管調度") { Reset = Reset, Sections = new[] { new SettingsSection("Dispatch", Settings.Load) } };

        private const double ThreatLogInterval = 5.0;
        private static readonly Identifier FixLeaksId = "fixleaks".ToIdentifier();
        private static readonly Identifier PumpWaterId = "pumpwater".ToIdentifier();
        private static readonly Identifier FightIntrudersId = "fightintruders".ToIdentifier();
        private static readonly Identifier WeldingTag = "weldingequipment".ToIdentifier();
        private static readonly HashSet<Identifier> RepairOrders = new HashSet<Identifier>
        {
            "fixleaks".ToIdentifier(), "repairsystems".ToIdentifier(), "repairelectrical".ToIdentifier(), "repairmechanical".ToIdentifier()
        };

        private sealed class Assignment
        {
            public Job Job;
            public double Since;
            /// <summary>Last time the bot acted on it (<see cref="Acting"/>).</summary>
            public double LiveAt = double.NegativeInfinity;
        }

        private static readonly Dictionary<Character, Assignment> duties = new Dictionary<Character, Assignment>();
        /// <summary>A device or oxygen job the bot never acted on, not given to it again until then (<see cref="Release"/>).</summary>
        private static readonly Dictionary<(Character Bot, Item Item), double> refused = new Dictionary<(Character, Item), double>();
        /// <summary>Bots kept on their job by the hold or margin although something sooner was there for them (for the test harness).</summary>
        private static readonly HashSet<Character> heldOver = new HashSet<Character>();
        private const double RefuseSeconds = 30.0;
        private static string lastTop = "", lastPlan = "";
        private static double lastThreatLog = double.NegativeInfinity;
        private static int plans, changes, releases;

        /// <summary>The stage for the incident log and cwp_status (empty while damage control is off).</summary>
        internal static string Stage { get; private set; } = "";

        /// <summary>By the clocks the hull comes before power right now (worked out with the dispatch off too; the tests compare).</summary>
        internal static bool HullFirst { get; private set; }

        /// <summary>Jobs go to bots: on, damage control running.</summary>
        internal static bool On => Settings.Enabled && Config.Enabled && Config.IsAuthority && DamageControl.Active;

        /// <summary>
        /// A job given: above the profile's first task, below the battle stations (59.2) and every emergency. A medic getting
        /// blood for a patient (59) isn't given one meanwhile (<see cref="BloodBank.FetchingFor"/>).
        /// </summary>
        internal static float DutyPriority => Math.Min(Config.TopPriority + 0.15f, AIObjectiveManager.LowestOrderPriority - 0.3f);

        public static void Reset()
        {
            duties.Clear();
            refused.Clear();
            heldOver.Clear();
            Stage = lastTop = lastPlan = "";
            HullFirst = false;
            lastThreatLog = double.NegativeInfinity;
            plans = changes = releases = 0;
            ResetLeases();
            ResetAirNeed();
        }

        internal static Duty DutyOf(Character c, out Item item)
        {
            item = null;
            if (!On || c == null || !duties.TryGetValue(c, out var a)) { return Duty.None; }
            item = a.Job.Item;
            return a.Job.Duty;
        }

        internal static Duty DutyOf(Character c) => DutyOf(c, out _);

        /// <summary>The device the bot was given (a reactor, a pump…), or null.</summary>
        internal static Item DutyItem(Character c) => DutyOf(c, out var item) is Duty.Power or Duty.Device or Duty.Air ? item : null;

        /// <summary>The bot has a damage-control job (one second old: the fire team, which goes first, reads it).</summary>
        internal static bool HasDuty(Character c) => DutyOf(c) != Duty.None;

        /// <summary>The bot's job as the log writes it ("封破洞", "修 接線盒"…), "" without one.</summary>
        internal static string DutyName(Character c) => On && c != null && duties.TryGetValue(c, out var a) ? Name(a.Job) : "";

        /// <summary>The bot has a job other than this device: a skill take-over doesn't pull it away.</summary>
        internal static bool Busy(Character c, Item item) => HasDuty(c) && DutyItem(c) != item;

        /// <summary>Once a second, after the fire teams (Wiring): the threats, who does what, the log, (2.21.0, claims on) the duties' leases, and (2.21.1) the open offers.</summary>
        public static void Refresh()
        {
            RefreshDuties();
            SyncLeases();
            PublishOpen();
        }

        /// <summary>The 2.20.7 dispatch: the threats, who does what, and the log.</summary>
        private static void RefreshDuties()
        {
            heldOver.Clear();
            if (!Config.Enabled || !Config.IsAuthority || !DamageControl.Active)
            {
                if (lastPlan.Length > 0 && Config.IsAuthority) { DebugConsole.NewMessage("[CWP 損管] 指派：解除", Color.LightGreen); }
                duties.Clear();
                refused.Clear();
                Stage = lastTop = lastPlan = "";
                HullFirst = false;
                return;
            }
            double now = Timing.TotalTime;
            var crew = Crew(out int occupied, out bool urgentPatient);
            // The reactor's hand gets its job only if it can be given one; otherwise the job is open (else nobody could take it).
            // Sealing: as many as the seal guard gave the job's rooms this second (a few per room, none into a room with a
            // hostile, ballast that waits: SealGuard), not one per breach.
            var jobs = DamageControl.Threats.Select(t => new Job
            {
                Kind = t.Kind, Clock = t.Clock, Hands = HandsFor(t),
                Item = t.Item, Hull = t.Hull, Gain = t.Gain, Text = t.Text, Gaps = t.Gaps,
                Designated = t.Item != null && DamageControl.ReactorHand(t.Item) is Character hand && crew.Any(h => h.Who == hand && !(urgentPatient && h.Medic))
            }).ToList();
            KeepJobs(jobs, occupied);
            var sorted = Sort(jobs, Settings.Horizon);
            HullFirst = sorted.FirstOrDefault(j => j.Duty is Duty.Seal or Duty.Power)?.Duty == Duty.Seal;
            // Written with the dispatch off too: the old order can be compared with what the clocks say.
            string top = sorted.Count > 0 ? $"{sorted[0].Kind}:{sorted[0].Item?.ID}" : "";
            if (top != lastTop || now - lastThreatLog >= ThreatLogInterval)
            {
                lastTop = top;
                lastThreatLog = now;
                DebugConsole.NewMessage($"[CWP 損管] 威脅：{DamageControl.ThreatLine(DamageControl.Threats.OrderBy(t => sorted.FindIndex(j => j.Text == t.Text)))}", Color.LightBlue);
            }
            if (!Settings.Enabled)
            {
                duties.Clear();
                Stage = "";
                return;
            }
            Release(now);
            var keep = new Dictionary<object, Job>();
            foreach (var pair in duties)
            {
                var hand = crew.FirstOrDefault(h => h.Who == pair.Key);
                var job = hand == null ? null : sorted.FirstOrDefault(j => Same(j, pair.Value.Job) && Qualifies(hand, j));
                if (job == null) { continue; }
                float soonest = sorted.Where(j => Qualifies(hand, j)).Select(j => j.Clock).DefaultIfEmpty(float.PositiveInfinity).Min();
                if (!Keeps(now - pair.Value.Since, job.Clock, soonest, Settings.Hold, Settings.Margin)) { continue; }
                keep[pair.Key] = job;
                if (job.Clock > soonest) { heldOver.Add(pair.Key); }
            }
            var plan = Plan(jobs, crew, occupied, Settings.ReactorHands, Settings.PumpHands, Settings.Horizon, urgentPatient, keep);
            plans++;
            Apply(plan, now);
            Stage = StageText(sorted, plan);
            // Written when who does what changes (not every time a clock ticks).
            string key = string.Join(",", plan.Select(p => $"{((Character)p.Key).ID}:{p.Value.Duty}:{p.Value.Item?.ID}").OrderBy(k => k)) + $"|{occupied}";
            if (key != lastPlan)
            {
                lastPlan = key;
                changes++;
                DebugConsole.NewMessage($"[CWP 損管] 指派：{PlanText(sorted, plan, occupied)}｜階段：{Stage}", Color.LightBlue);
            }
        }

        private static void Apply(Dictionary<object, Job> plan, double now)
        {
            foreach (var c in duties.Keys.Where(c => !plan.ContainsKey(c)).ToList()) { duties.Remove(c); }
            foreach (var pair in plan)
            {
                var c = (Character)pair.Key;
                if (duties.TryGetValue(c, out var a) && Same(a.Job, pair.Value)) { a.Job = pair.Value; continue; }
                duties[c] = new Assignment { Job = pair.Value, Since = now };
            }
        }

        private static bool urgentNow;
        private static double urgentAt = double.NegativeInfinity;

        /// <summary>Someone of the crew needs urgent care (worked out at most twice a second).</summary>
        private static bool UrgentPatient()
        {
            double now = Timing.TotalTime;
            if (now - urgentAt < 0.5) { return urgentNow; }
            urgentAt = now;
            return urgentNow = Character.CharacterList.Any(c => c.IsHuman && !c.IsDead && c.OnOurTeam() && Patients.IsUrgentPatient(c));
        }

        /// <summary>
        /// The bot can be given a job: managed, able to work, at home (aboard, or in our joined station), no player order, not escorting, not badly hurt,
        /// not on the fire team or a turret, not being taken out of a fire, not a medic getting blood for a patient, not unfit
        /// by Neurotrauma's signs (<see cref="Triage.OffDuty"/>: in play a bot with a pneumothorax was sent to weld); not a
        /// medic while someone is in urgent need (their care outranks a job); not one who fights boarders before repairs
        /// while there are boarders. The
        /// reactor's hand is picked among these first (<see cref="DamageControl"/>), so its power job has a taker.
        /// </summary>
        internal static bool CanTake(Character c) => CanTake(c, UrgentPatient(), out _);

        private static bool CanTake(Character c, bool urgentPatient, out Profile profile)
        {
            profile = null;
            if (c == null || !c.IsBot || !Config.IsManagedBot(c)) { return false; }
            // At home (2.20.6): a bot in our joined station may be given the sub's job (the sub's work comes first). 2.21.0: the
            // common part through the roster (its old expression decides while the board is off), the rest stays here.
            bool legacyFree = WorldState.IsAvailable(c) && HomeScope.IsAtHome(c) && c.AIController is HumanAIController ai && !Escort.HasActiveOrders(ai.ObjectiveManager) &&
                !Casualty.IsWounded(c) && !Triage.OffDuty(c) && !FireFighting.IsAssigned(c) && !Gunnery.HoldsPost(c);
            if (!Roster.Free(c, DutyNeed, "Dispatch.CanTake", legacyFree)) { return false; }
            profile = Config.GetProfile(c);
            if (profile == null || FireSafety.Escaping(c) || Meltdown.Evacuating(c) || BloodBank.FetchingFor(c)) { return false; }
            if (WorldState.Boarded && FightsFirst(profile)) { return false; }
            return !(urgentPatient && WorldState.IsCaregiver(c));
        }

        /// <summary>The bots that can be given a job (<see cref="CanTake(Character)"/>). Players and ordered bots on a reactor count against its quota.</summary>
        private static List<Hand> Crew(out int occupied, out bool urgentPatient)
        {
            var hands = new List<Hand>();
            var reactors = ShipFacts.Reactors.Select(r => r.Item).ToList();
            bool weldersAboard = Item.ItemList.Any(i => !i.Removed && i.Condition > 0f && i.HasTag(WeldingTag) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine));
            var known = DamageControl.KnownBreaches;
            urgentAt = double.NegativeInfinity;
            urgentPatient = UrgentPatient();
            foreach (var c in Character.CharacterList)
            {
                // The medics while someone is in urgent need are left out by Plan itself (the self-test checks it there).
                if (!CanTake(c, false, out var profile) || ClaimRefused(c)) { continue; }
                hands.Add(new Hand
                {
                    Who = c,
                    // Not while every known breach is held back for it (given up on twice, WeldWatch): it can't target any. The sub's
                    // welders count only for a bot aboard: from our station vanilla would fetch the station's (2.20.6).
                    Welds = profile.Effective.Any(e => e.Order == FixLeaksId && WorldState.Holds(e.When)) &&
                        ((weldersAboard && !HomeScope.InStation(c)) || c.Inventory?.FindItemByTag(WeldingTag, recursive: true) != null) && CanSealAny(known.Count, known.Count(g => TaskSpawner.LeakHeld(c, g))),
                    Seal = c.GetSkillLevel(Tags.MechanicalSkill) / 100f,
                    Pumps = profile.Effective.Any(e => e.Order == PumpWaterId && WorldState.Holds(e.When)),
                    Medic = WorldState.IsCaregiver(c),
                    Designated = reactors.Any(i => DamageControl.ReactorHand(i) == c),
                    Allotted = job => SealGuard.AllottedTo(c, job.Gaps),
                    // 2.21.0: nothing beyond a tethered bot's leash (the reactor warden), the reactor's own room aside.
                    Barred = job => SealGuard.Bars(c, job.Item, job.Clock) || Roster.TetherBlocks(c, job.Item?.CurrentHull ?? job.Hull),
                    // A device or oxygen job it never acted on isn't given back for a while (Release).
                    Skill = job => job.Duty is Duty.Device or Duty.Air && job.Item != null && refused.ContainsKey((c, job.Item)) ? 0f : Skill(c, job),
                    Distance = job => (job.Item?.WorldPosition ?? job.Hull?.WorldPosition) is Vector2 p ? Math.Abs(p.X - c.WorldPosition.X) + 3f * Math.Abs(p.Y - c.WorldPosition.Y) : 0f
                });
            }
            var touching = new HashSet<Character>();
            foreach (var item in reactors)
            {
                foreach (var r in item.Repairables) { if (r.CurrentFixer is Character fixer) { touching.Add(fixer); } }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.IsDead) { continue; }
                var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
                // An ordered repairer whose order is on the reactor counts while it steps away (live run 128, breachorder
                // order: it went for a suit, the hand was sent meanwhile, and both were on the reactor when it came back).
                if (OccupiesReactor(false, PlayerAtReactor(c, reactors),
                    c.IsBot && manager != null && manager.CurrentOrders.Any(o => o.Objective is AIObjectiveOperateItem op && reactors.Contains(op.Component?.Item)),
                    c.IsBot && manager?.CurrentOrder is AIObjectiveRepairItems order && order.CurrentSubObjective is AIObjectiveRepairItem target && reactors.Contains(target.Item),
                    DamageControl.Need((manager?.CurrentOrder as AIObjectiveRepairItems)?.CurrentSubObjective is AIObjectiveRepairItem t ? t.Item : null) != DamageControl.ReactorNeed.None))
                {
                    touching.Add(c);
                }
            }
            touching.RemoveWhere(c => hands.Any(h => h.Who == c));
            occupied = touching.Count;
            return hands;
        }

        /// <summary>The profile lists fighting boarders before sealing and repairs (the battle stays as it was).</summary>
        private static bool FightsFirst(Profile profile)
        {
            int fight = profile.Effective.FindIndex(e => e.Order == FightIntrudersId);
            int repair = profile.Effective.FindIndex(e => RepairOrders.Contains(e.Order));
            return fight >= 0 && (repair < 0 || fight < repair);
        }

        /// <summary>
        /// Chance of success on the job's device: at the reactor's controls, or repairing it. 0 when vanilla's repairs wouldn't
        /// work on it (<see cref="RepairChance"/>): its repair task doesn't cover the device, the device isn't among its
        /// targets, or it is below vanilla's 0.4 and nobody is forced to (live run 128: a captain given a junction box).
        /// </summary>
        private static float Skill(Character c, Job job)
        {
            var item = job.Item;
            if (item == null) { return 0.5f; }
            if (item.Condition > 0f && job.Kind is DamageControl.ThreatKind.Power or DamageControl.ThreatKind.Meltdown && item.GetComponent<Reactor>() is Reactor reactor)
            {
                return reactor.DegreeOfSuccess(c);
            }
            if (!item.Repairables.Any()) { return 0.5f; }
            var repairs = (c.AIController as HumanAIController)?.ObjectiveManager.GetObjective<AIObjectiveRepairItems>();
            if (repairs == null || !DamageControl.Covers(repairs, item)) { return 0f; }
            // The reactor is kept off everyone's repair targets but the power job's (KeepsOffReactor): not asked there.
            bool target = DamageControl.IsReactor(item) || repairs.Targets.Contains(item);
            return RepairChance(DamageControl.Success(c, item), target, DamageControl.IsEmergency(item));
        }

        /// <summary>
        /// A job held although something sooner was there for the bot: within <see cref="Settings.Hold"/> of being given, or
        /// within <see cref="Settings.Margin"/> of the soonest. Checked by cwp:selftest.
        /// </summary>
        internal static bool Keeps(double held, float clock, float soonest, float hold, float margin) => held < hold || clock <= soonest + margin;

        /// <summary>A device or oxygen job the bot hasn't acted on for <paramref name="hold"/> seconds. Checked by cwp:selftest.</summary>
        internal static bool Stale(bool acting, double since, double now, float hold) => !acting && now - since >= hold;

        /// <summary>
        /// A device or oxygen job given to a bot that hasn't acted on it for <see cref="Settings.Hold"/> seconds (its repairs
        /// never raised: a profile task inactive right now, the device lost from its targets) goes to someone else, and not
        /// back to it for <see cref="RefuseSeconds"/>. A bot busy with something higher still has its repairs raised, so it
        /// counts as acting.
        /// </summary>
        private static void Release(double now)
        {
            foreach (var key in refused.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { refused.Remove(key); }
            foreach (var pair in duties)
            {
                var a = pair.Value;
                if (a.Job.Duty is not (Duty.Device or Duty.Air) || a.Job.Item == null) { continue; }
                if (Acting(pair.Key)) { a.LiveAt = now; continue; }
                if (!Stale(false, Math.Max(a.Since, a.LiveAt), now, Math.Max(5f, Settings.Hold)) || refused.ContainsKey((pair.Key, a.Job.Item))) { continue; }
                refused[(pair.Key, a.Job.Item)] = now + RefuseSeconds;
                releases++;
                DebugConsole.NewMessage($"[CWP 損管] {pair.Key.Name} 沒在做 {Name(a.Job)}（{Math.Max(5f, Settings.Hold):0} 秒都沒排上）→ 改派別人，{RefuseSeconds:0} 秒內不再派給他", Color.Orange);
            }
        }

        /// <summary>For the test harness: the bot's job is kept by the dispatch's hold or margin although something sooner was there for it.</summary>
        internal static bool HeldOver(Character c) => On && c != null && heldOver.Contains(c);

        /// <summary>
        /// The reactor counts as taken (against <see cref="Settings.ReactorHands"/>) by someone outside the dispatch: its
        /// repairer, a player at the controls, an order to run it, or an order to repair whose current target is the reactor
        /// (also while the bot steps away for a suit), unless the reactor needs running or fuel (<paramref name="runNeeded"/>:
        /// a reactor that still works but doesn't produce or overheats; the ordered repairer doesn't do that, and the
        /// designated hand was kept off it for the whole repair, 2.18.0 review). Checked by cwp:selftest.
        /// </summary>
        internal static bool OccupiesReactor(bool fixer, bool playerAtControls, bool operateOrder, bool repairOrderOnReactor, bool runNeeded) =>
            fixer || playerAtControls || operateOrder || (repairOrderOnReactor && !runNeeded);

        private static string StageText(List<Job> sorted, Dictionary<object, Job> plan)
        {
            var top = sorted.FirstOrDefault(j => plan.Values.Contains(j)) ?? sorted.FirstOrDefault();
            if (top == null) { return "沒有急事（照各自的工作）"; }
            return top.Duty switch
            {
                Duty.Seal => $"封破洞（最急：{top.Text}）",
                Duty.Power => top.Kind == DamageControl.ThreatKind.Meltdown ? top.Text : $"恢復電力（{top.Text}）",
                Duty.Pumps => $"抽水（{top.Text}）",
                Duty.Air => $"修製氧機（{top.Text}）",
                _ => $"修關鍵裝置（{top.Text}）"
            };
        }

        private static string PlanText(List<Job> sorted, Dictionary<object, Job> plan, int occupied)
        {
            var parts = plan.OrderBy(p => sorted.IndexOf(p.Value)).Select(p => $"{((Character)p.Key).Name}→{Name(p.Value)}").ToList();
            var power = sorted.FirstOrDefault(j => j.Duty == Duty.Power);
            if (power != null && !plan.Values.Contains(power))
            {
                parts.Add(occupied > 0 ? $"反應爐→已有人（{occupied}）" : $"反應爐→無（{power.Text}，排在後面）");
            }
            parts.AddRange(Unassigned(sorted, plan));
            return parts.Count == 0 ? "沒有可分派的人" : string.Join("｜", parts);
        }

        private static string Name(Job job) => job.Duty switch
        {
            Duty.Seal => "封破洞",
            Duty.Power => job.Kind == DamageControl.ThreatKind.Meltdown ? "反應爐過熱" : "反應爐（電力）",
            Duty.Pumps => "抽水",
            Duty.Air => $"製氧機 {job.Item?.Name}",
            _ => $"修 {job.Item?.Name}"
        };

        /// <summary>For cwp_status.</summary>
        internal static string Summary() =>
            !Settings.Enabled ? "損管調度：關閉（2.17.1 的據點順序）" :
            !On && DamageControl.SealTail ? $"損管調度：解除（還有 {DamageControl.DryBreaches} 個通往乾艙的破洞，補洞仍排在維修前）" :
            $"損管調度：{(Stage.Length > 0 ? Stage : "待命")}｜分派 {duties.Count} 人、重排 {plans} 次、換人 {changes} 次、沒排上改派 {releases} 次｜反應爐最多 {Settings.ReactorHands} 人";
    }
}
