// 2.23.0 K2 (SPEC-2.23.0 §2; docs/design/2.23-STATION.md): the station under attack. The machine and its rules are Domain's
// (StationDefenceMachine, StationDefenceRules); this file reads the signals, steps the machine once a second and sets
// StationAlarm (its only writer); StationDefence.Force.cs weighs the two sides and holds a fighter back, .Outside.cs
// says which enemy outside counts, .Posts.cs picks the guard rooms, .Withdraw.cs brings everyone and the wounded aboard, .Report.cs counts and says.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站防守 (2.23.0, &lt;HomeFixes stationdefence&gt;): what the crew does when our own station is attacked. It only connects
    /// what exists: the armory and the combat loadout arm the fighters (WorldState.Boarded), vanilla's fight loop fights, the
    /// gunnery mans the guns, the ship's watch keeps the sub, the board treats, puts out and seals. New here: the alarm that
    /// stops the chores also while the enemy is still outside, waiting for enough fighters, the guard rooms, and leaving a
    /// lost fight for the sub. It never undocks and never moves a player.
    /// </summary>
    internal static partial class StationDefence
    {
        /// <summary>The journal tag ("[CWP 守站]").</summary>
        internal const string Tag = "守站";
        /// <summary>The machine's one run.</summary>
        private const int Key = 1;
        /// <summary>The step runs this often (game seconds).</summary>
        private const double StepEvery = 1.0;
        /// <summary>A fire, a breach or an enemy vessel in one of these states still needs hands.</summary>
        private static readonly IncidentState[] HazardOpen = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working };

        /// <summary>The tracked run (built on first use, so it registers with the I2 monitor once).</summary>
        private static ref Tracked<StationDefenceState, StationDefenceEvent> machine => ref Lasting.machine;
        private static Tracked<StationDefenceState, StationDefenceEvent> Machine =>
            machine ??= new Tracked<StationDefenceState, StationDefenceEvent>(StationDefenceMachine.Spec(), Tag) { KeyLines = true };

        /// <summary>When the next step is due.</summary>
        private static ref double nextStep => ref Mine.nextStep;
        /// <summary>Since when the state's own enemy has been gone (NaN: it is there).</summary>
        private static ref double quietSince => ref Mine.quietSince;
        /// <summary>The known intruders in the station this second (no vent pest: a nest is a chore, not an attack).</summary>
        private static List<Character> intruders => Mine.intruders;

        /// <summary>Where the defence stands.</summary>
        internal static StationDefenceState State { get => Mine.State; private set => Mine.State = value; }
        /// <summary>The station is joined to the sub and &lt;Home&gt; is on: the crew defends it as home.</summary>
        private static bool AtHome => HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station);

        /// <summary>The module: a 1 Hz step from any bot's sort, the household row.</summary>
        internal static Module Register()
        {
            Household.Register("哨站警報", HouseOrder, HouseLine);
            return new Module("哨站防守")
            {
                Tick = (m, c) => Update(),
            };
        }

        /// <summary>Back to quiet with nothing left of the alarm (the switch off, a step that failed): no posts, no sides, no one ignored.</summary>
        private static void Stand()
        {
            machine?.End(Key);
            State = StationDefenceState.Quiet;
            StationAlarm.Set(false, threat: false);
            quietSince = double.NaN;
            intruders.Clear();
            EndWithdrawal();
            EndAlarm();
            ClearPosts();
            ForgetOutside();
        }

        /// <summary>Once a second; off or failing, the alarm is never left on (the chores wait for it).</summary>
        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, StepEvery)) { return; }
            if (!Fixes.HomeStationDefence.On)
            {
                if (State != StationDefenceState.Quiet || StationAlarm.AtStation) { Stand(); }
                return;
            }
            try { Step(now); }
            catch (Exception e)
            {
                ModLog.Error("StationDefence.Step", e);
                Stand();
            }
        }

        /// <summary>The second: who is inside, the two sides, the machine, the alarm, then what the state asks for.</summary>
        private static void Step(double now)
        {
            ReadIntruders();
            ReadForce(now);
            var m = Machine;
            if (!m.Has(Key)) { m.Begin(Key, "哨站", now); }
            // Twice: a ceiling's timeout is derived again at once, as the ship mode does (a stuck signal never drops the alarm for a second).
            for (int step = 0; step < 2; step++)
            {
                string enemy = OutsideThreat(now);
                var s = new StationDefenceRules.Signals(AtHome || (HomeScope.Station != null && HomeScope.StationLife), intruders.Count > 0, enemy != null, Aftermath());
                var ev = StationDefenceRules.Next(s, State, ref quietSince, now);
                var (state, changed, timedOut) = m.Step(Key, ev, now, Cause(ev, enemy));
                if (!changed) { break; }
                var old = State;
                State = state;
                quietSince = double.NaN;
                Changed(old, state, now);
                if (!timedOut) { break; }
            }
            StationAlarm.Set(State != StationDefenceState.Quiet, threat: State is StationDefenceState.Alert or StationDefenceState.Defend);
            StepWithdrawal(now);
            StepPosts();
            StepReport(now);
        }

        /// <summary>
        /// Upkeep-class work that goes on under attack: power, doors, extinguishers, the gear's own cells and tanks, a clue to
        /// look at, care, ammunition (and air and generators that are due, <see cref="Suspends"/>). Every other chore (also a new one) stops.
        /// </summary>
        private static readonly HashSet<int> keepsGoing = new HashSet<int>
        {
            (int)ErrandSource.BatteryCharge, (int)ErrandSource.PowerRepair, (int)ErrandSource.DoorPatrol, (int)ErrandSource.DoorRestore, (int)ErrandSource.Extinguisher,
            (int)ErrandSource.Recharge, (int)ErrandSource.Investigation, (int)ErrandSource.WardRound, (int)ErrandSource.CareFollowUp, (int)ErrandSource.AmmoKeeper, (int)ErrandSource.TurretAmmo,
        };

        /// <summary>BoardJobs.Suspended: why this board job waits now (null: it doesn't): a chore with no life or ship at stake while the alarm is on.</summary>
        internal static string Suspends(WorkOffer offer)
        {
            if (!StationAlarm.AtStation || offer.Class < WorkClass.Upkeep || keepsGoing.Contains(offer.Key.Sub)) { return null; }
            var site = Leases.HullOf(offer.SiteHull);
            if (!StationAlarm.At(site?.Submarine)) { return null; }
            // 2.26.2: air and power go on at any alarm, except into a room with an intruder (the appraisal weighs the way there).
            if (offer.Key.Sub == (int)ErrandSource.Refuel && StationDefenceRules.GoesOn(Refuel.LifeSupport(offer.Key.Target), site != null && Occupied(site))) { return null; }
            return offer.Stake.Explicit && offer.Stake.Layer != Layer.Rest && offer.Stake.Lives > 0f ? null : "哨站警報";
        }

        /// <summary>
        /// The known intruders in the station: the crew's while it is home (WorldState.Intruders), its own while it isn't
        /// (HomeScope.StationIntruders). Vent pests are left out: a nest makes a new one every 45 s until it is
        /// burned, so an alarm for them would never end and would stop the very work that clears it.
        /// </summary>
        private static void ReadIntruders()
        {
            intruders.Clear();
            foreach (var c in AtHome ? WorldState.Intruders : HomeScope.StationIntruders)
            {
                if (c != null && !c.Removed && !c.IsDead && HomeScope.InStation(c) && !HomeFacts.IsPest(c)) { intruders.Add(c); }
            }
        }

        /// <summary>What the attack left that goes before the chores: a crew member at home down or urgent, an open fire or breach.</summary>
        private static bool Aftermath()
        {
            if (State != StationDefenceState.Clear) { return false; }
            if (IncidentBook.Any(IncidentKind.Fire, HazardOpen) || IncidentBook.Any(IncidentKind.Breach, HazardOpen)) { return true; }
            foreach (var c in Character.CharacterList)
            {
                if (!c.Removed && !c.IsDead && c.IsHuman && Sides.IsCrew(c) && HomeScope.IsAtHome(c) && (c.IsIncapacitated || Patients.IsUrgent(c))) { return true; }
            }
            return false;
        }

        /// <summary>The journal's reason of a change (null: the event's own name).</summary>
        private static string Cause(StationDefenceEvent? ev, string enemy) => ev switch
        {
            StationDefenceEvent.IntruderKnown => $"哨站裡有 {Names()}",
            StationDefenceEvent.ThreatSeen => $"外面有敵人：{enemy}",
            StationDefenceEvent.Settled => $"{(State == StationDefenceState.Alert ? Hysteresis.StationAlertSettle : Hysteresis.StationSettle):0} 秒沒有敵人",
            StationDefenceEvent.Done => "傷患、火和破洞都處理了",
            StationDefenceEvent.Left => "離開哨站了",
            _ => null,
        };

        /// <summary>"爬行者 ×2、海盜（檢疫站）": the intruders by name with the first one's room.</summary>
        private static string Names()
        {
            if (intruders.Count == 0) { return "敵人"; }
            var first = intruders[0];
            int same = 0;
            foreach (var c in intruders) { if (c.DisplayName == first.DisplayName) { same++; } }
            string more = intruders.Count > same ? $"等 {intruders.Count} 個" : "";
            return $"{first.DisplayName}{(same > 1 ? $" ×{same}" : "")}{more}（{HullChart.RoomName(HomeScope.RoomOf(first))}）";
        }
    }
}
