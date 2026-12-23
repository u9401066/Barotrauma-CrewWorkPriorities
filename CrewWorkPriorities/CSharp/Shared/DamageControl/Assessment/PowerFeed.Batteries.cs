// contract 2.22.8 C0 (SPEC-2.22.8 §3.8 P2, D-8.11, APPROX A-8.8, §4.3); body K3. Battery charge jobs: one BoardJob per fixed
// battery of our home (the station's too) below the stock ledger's Battery target (Recovery.BatteryTargetNow, read as 電力充電)
// with source ErrandSource.BatteryCharge 40, Upkeep class with Rest-layer points (the spec's "Rest"; WorkClass has no Rest)
// and the prevented lives Weights.BatteryChargeLives. Executor: vanilla AIObjectiveOperateItem(battery, "charge", Override
// true), which sets the recharge speed to half its maximum (Ref R112: PowerContainer.cs CrewAIOperate :314, RechargeRatio
// :134, aiRechargeTargetRatio 0.5; Ref R113: AIObjectiveChargeBatteries.cs builds the same objective). Only when the reactors
// of its sub have headroom (Σ max output − load ≥ Weights.BatteryHeadroomMargin × the draw the charge adds: APPROX A-8.8, Ref
// R110 ReactorBase.cs MaxPowerOutput :112, Load :148), no Overload cause is live, and no player touched the battery in the
// last 10 minutes (PlayerTouch). This BoardJobs source also publishes PowerFeed's repair jobs (PowerFeed.Repairs.cs): jobs are
// published only from inside BoardJobs.Tick. <ShipFixes powerfeed>.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): PowerFeed's battery charging (&lt;ShipFixes powerfeed&gt;).</summary>
    internal static partial class PowerFeed
    {
        /// <summary>A battery a player touched this recently is left alone (s).</summary>
        private const double TouchWindow = 600.0;
        /// <summary>The power.battery chatter is said at most this often per battery (s).</summary>
        private const float BatterySayEvery = 3600f;
        /// <summary>Vanilla's recharge ratio a "charge" operate sets (PowerContainer.aiRechargeTargetRatio).</summary>
        private const float ChargeRatio = 0.5f;
        /// <summary>The report's group of the charge jobs.</summary>
        private const string ChargeGroup = "充電";
        /// <summary>The "charge" option of vanilla's battery operate (AIObjectiveChargeBatteries' option).</summary>
        private static readonly Identifier ChargeOption = "charge".ToIdentifier();
        /// <summary>Vanilla's battery operate identifier (the actuation's label).</summary>
        private static readonly Identifier ChargeLabel = "chargebatteries".ToIdentifier();

        /// <summary>One fixed battery's charge job (made once, republished while wanted).</summary>
        private sealed class Charge
        {
            /// <summary>The battery.</summary>
            public Item Item;
            /// <summary>Its power container.</summary>
            public PowerContainer Pc;
            /// <summary>Its board job (made once: the delegates capture this charge).</summary>
            public BoardJob Job;
            /// <summary>Offered this second.</summary>
            public bool Offered;
            /// <summary>The last decision's words, said once per change ("" none yet).</summary>
            public string Said = "";
            /// <summary>The reactors' headroom at the last decision (kW), for the lines and the self-check.</summary>
            public float Headroom;
        }

        /// <summary>The batteries looked at by key item.</summary>
        private static Dictionary<Item, Charge> charges => Mine.charges;
        /// <summary>Charge jobs published this second, granted and finished this round.</summary>
        private static ref int chargeLive => ref Mine.chargeLive;
        private static ref int chargeGrants => ref Mine.chargeGrants;
        private static ref int chargeDone => ref Mine.chargeDone;

        /// <summary>PowerFeed acts: &lt;ShipFixes powerfeed&gt; on, CWP on, the server (the starved diagnosis needs &lt;ShipFixes starvedwhy&gt;).</summary>
        internal static bool On => Fixes.ShipPowerFeed.On && Config.Enabled && Config.IsAuthority;

        /// <summary>Charge jobs on the board this second (the power report's words).</summary>
        internal static int ChargeJobs => chargeLive;

        /// <summary>The round the state belongs to (WorldState.RoundStart when it was started).</summary>
        private static ref double roundOf => ref Mine.roundOf;

        /// <summary>Publishes this second's repair jobs and battery charge jobs (a BoardJobs source).</summary>
        internal static void Batteries(double now)
        {
            // A new round: start over (no Reset hook of its own; the items of the last round are gone).
            if (roundOf != WorldState.RoundStart)
            {
                roundOf = WorldState.RoundStart;
                Reset();
            }
            chargeLive = 0;
            if (!On)
            {
                ClearOffers();
                return;
            }
            PublishRepairs(now);
            PublishCharges(now);
        }

        /// <summary>The batteries below the target with headroom and no overload: one job each, said once per change.</summary>
        private static void PublishCharges(double now)
        {
            float target = Recovery.BatteryTargetNow("電力充電");
            bool overload = DamageControl.AnyOverload;
            foreach (var charge in charges.Values) { charge.Offered = false; }
            foreach (var item in ItemScan.Of(ScanBucket.PowerContainer))
            {
                if (item == null || item.Removed || item.Condition <= 0f || item.GetComponent<Pickable>() != null || !HomeScope.IsHome(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                if (item.GetComponent<PowerContainer>() is not PowerContainer pc || pc.OutputDisabled || DamageControl.IsFuelGenerator(item)) { continue; }
                if (pc.ChargePercentage >= target || pc.RechargeRatio >= ChargeRatio - 0.01f) { continue; }
                if (!charges.TryGetValue(item, out var charge)) { charges[item] = charge = new Charge { Item = item, Pc = pc }; }
                float draw = System.Math.Max(0f, pc.MaxRechargeSpeed * ChargeRatio - pc.RechargeSpeed);
                charge.Headroom = Headroom(item.Submarine);
                string why = overload ? "過載中，不加負載"
                    : PlayerTouch.Since(item, now) < TouchWindow || PlayerTouch.AtNow(item) != null ? "玩家 10 分鐘內動過"
                    : float.IsNaN(charge.Headroom) ? "沒有在發電的反應爐"
                    : charge.Headroom < Weights.Default.BatteryHeadroomMargin * draw ? "反應爐沒有餘量" : null;
                Decided(charge, target, why);
                if (why != null || chargeLive >= ChoreBoard.Cap) { continue; }
                var job = JobFor(charge);
                job.Offer = ChargeOffer(charge);
                if (BoardJobs.Publish(job))
                {
                    charge.Offered = true;
                    chargeLive++;
                }
            }
        }

        /// <summary>The decision's Detail line, once per change: "電池 38%（目標 50%）→ 調高充電（反應爐餘量 1200 kW）" / "→ 不充：…".</summary>
        private static void Decided(Charge charge, float target, string why)
        {
            string words = why == null ? "charge" : why;
            if (charge.Said == words) { return; }
            charge.Said = words;
            string head = $"[CWP 電力] {charge.Item.Name}（{Awareness.RoomName(charge.Item.CurrentHull)}）{charge.Pc.ChargePercentage:0}%（目標 {target:0}%）";
            CrewWorkPriorities.Log.Detail(LogArea.Damage, why == null ? $"{head} → 調高充電（反應爐餘量 {charge.Headroom:0} kW）" : $"{head} → 不充：{why}");
        }

        /// <summary>
        /// The reactors of <paramref name="sub"/> (on, working) together: Σ max output − the largest load any of them sees
        /// (they share one grid: its load counted once; APPROX A-8.8). NaN: none.
        /// </summary>
        internal static float Headroom(Submarine sub)
        {
            float max = 0f, load = 0f;
            bool any = false;
            foreach (var item in ItemScan.Of(ScanBucket.Reactor))
            {
                if (item == null || item.Removed || item.Submarine != sub || item.Condition <= 0f || item.GetComponent<Reactor>() is not Reactor reactor || !reactor.PowerOn) { continue; }
                any = true;
                max += reactor.MaxPowerOutput;
                load = System.Math.Max(load, reactor.Load);
            }
            return any ? max - load : float.NaN;
        }

        /// <summary>The battery's job (made once).</summary>
        private static BoardJob JobFor(Charge charge) => charge.Job ??= new BoardJob
        {
            Appraise = (bot, offer) => AppraiseCharge(charge, bot),
            Act = lease => ActCharge(charge, lease),
            Wanted = () => On && charge.Offered && !charge.Item.Removed,
            Group = ChargeGroup,
            Closed = ChoreBoard.Counted,
            Priority = () => Config.MinPriority + Config.Step,
        };

        /// <summary>The offer: Upkeep with Rest points just above the lowest (APPROX), the prevented lives Weights.BatteryChargeLives.</summary>
        private static WorkOffer ChargeOffer(Charge charge)
        {
            var w = Weights.Default;
            var key = new WorkKey(WorkKind.Job, charge.Item.ID, (int)ErrandSource.BatteryCharge);
            var stake = new Stake(Layer.Rest, 0f, 0f, w.DefaultWork, prevented: w.BatteryChargeLives, points: Config.MinPriority + Config.Step);
            return new WorkOffer(key, $"電池充電：{charge.Item.Name}", "PowerFeed", LeaseRules.ClassValue(WorkClass.Upkeep), siteHull: charge.Item.CurrentHull?.ID ?? 0,
                cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
        }

        /// <summary>A bot's appraisal: able, may use the battery, the walk to it.</summary>
        private static Appraisal AppraiseCharge(Charge charge, Character bot)
        {
            var item = charge.Item;
            if (!ChoreBoard.Able(bot)) { return Appraisal.Blocked("不能去"); }
            if (!item.IsInteractable(bot) || !item.HasAccess(bot) || item.IgnoreByAI(bot)) { return Appraisal.Blocked("用不了這個電池"); }
            return ChoreBoard.Trip(bot, null, item.CurrentHull, WorkClass.Upkeep);
        }

        /// <summary>The grant: vanilla's "charge" operate (Override true: it tunes the speed even after a player; the 10-minute touch rule keeps players' batteries out), said once an hour.</summary>
        private static Actuation ActCharge(Charge charge, BoardLease lease)
        {
            var pc = charge.Pc;
            if (lease.Bot == null || charge.Item.Removed || !charge.Offered) { return null; }
            chargeGrants++;
            Speech.Say(lease.Bot, Talk.Chatter, Topic.Damage, Lines.Get("power.battery", "電池只剩[percent]%，我去調高充電。", ("percent", $"{pc.ChargePercentage:0}")),
                $"cwpbattery{charge.Item.ID}", BatterySayEvery);
            CrewWorkPriorities.Log.Detail(LogArea.Damage, $"[CWP 電力] {charge.Item.Name} {pc.ChargePercentage:0}% → {lease.Bot.Name} 調高充電（反應爐餘量 {charge.Headroom:0} kW）");
            return new Actuation
            {
                Label = ChargeLabel,
                Option = ChargeOption,
                Make = (l, m) => new AIObjectiveOperateItem(pc, l.Bot, m, ChargeOption, requireEquip: false) { Override = true, completionCondition = () => pc.RechargeRatio >= ChargeRatio - 0.01f },
                Measure = l => pc.RechargeRatio * 100f,
                Done = l => pc.RechargeRatio >= ChargeRatio - 0.01f,
                Abort = l => charge.Item.Removed ? "電池不見了" : DamageControl.AnyOverload ? "過載" : null,
                OnStop = (l, o) => Done(charge, l),
            };
        }

        /// <summary>The charge run stopped: counted when the speed is set, the battery let go.</summary>
        private static void Done(Charge charge, BoardLease lease)
        {
            if (charge.Pc.RechargeRatio >= ChargeRatio - 0.01f) { chargeDone++; }
            Actuator.LetGo(lease.Bot, charge.Item);
        }

        /// <summary>Off: nothing stays offered (the board withdraws the jobs no longer published).</summary>
        private static void ClearOffers()
        {
            foreach (var charge in charges.Values) { charge.Offered = false; }
            ClearRepairs();
        }

        /// <summary>Round start: the batteries, the repairs and the counts forgotten.</summary>
        internal static void Reset()
        {
            charges.Clear();
            chargeLive = chargeGrants = chargeDone = 0;
            ResetRepairs();
        }
    }
}
