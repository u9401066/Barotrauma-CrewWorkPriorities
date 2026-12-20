// 2.22.10 C0 contract (SPEC-2.22.10 §3.3, §4.2, D-10.4), driven by K3. The departure machine (Domain/Machines/
// DepartureMachine: Idle Ground, Checking, Ready Held by 玩家在駕駛台, Recalling, Missing) replaces 2.20.6's hand-written
// RecallNext/UpdateRecall/StartRecall/EndRecall. Once a second (Departure.Update): the helm dwell, the dock and who of the
// crew is outside the sub decide one event (NextEvent, pure: cwp:selftest checks it); the step's change starts the recall
// (Departure.Recall.cs publishes it as pinned board jobs), says who is missing and why, or ends it. Docked at our station or
// at ANY outpost: crew bots don't change between an outpost and the main sub on their own (Ref R139, spec R-10.1, idea only:
// FakeFishGames/Barotrauma v1.15.40.0 Characters/AI/Objectives/AIObjectiveIdle.cs :366-371, :477-490), so a bot that went
// into a docked outpost idles there until something sends it back (design B7). The safety check (Departure.cs) keeps its
// own trigger (it also runs at sea in the round's first 300 s and stays under <Departure enabled>, where this machine never
// leaves Idle); <Departure recall="false">: no machine, no recall, no missing line, anywhere (vanilla).
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>The departure machine and its driver (2.22.10 §3.3).</summary>
    internal static partial class Departure
    {
        /// <summary>The one key of the departure machine (one crew sub, one departure at a time).</summary>
        private const int DepartureKey = 0;
        /// <summary>Nobody at the helm this long (s) lets the departure go (2.20.6's release).</summary>
        private const double RecallRelease = 15.0;
        /// <summary>A departure that ended is not started again within this long (s); docking again resets it.</summary>
        private const double RecallCooldown = 60.0;
        /// <summary>Self-check 出港 (c) allows this much (s) beyond <see cref="RecallRelease"/> for the once-a-second step.</summary>
        private const double ReadySlack = 2.0;

        /// <summary>The departure machine (Domain/Machines/DepartureMachine), built from &lt;Departure recallwait&gt; at the first use.</summary>
        private static Tracked<DepartureState, DepartureEvent> machine;
        /// <summary>The recall wait the machine was built with (a changed setting rebuilds it, as RecoveryBook does).</summary>
        private static float machineWait = float.NaN;
        /// <summary>Game seconds a player of the crew took a crew sub's helm, and since nobody holds it (NaN: not now).</summary>
        private static double helmSince = double.NaN, noHelmSince = double.NaN;
        /// <summary>Game seconds the last departure ended (Ready, Recalling or Missing back to Idle); docking again resets it.</summary>
        private static double recallEndedAt = double.NegativeInfinity;
        /// <summary>The outpost (or our station) the main sub is docked to, as of the last second (null: none).</summary>
        private static Submarine port;
        /// <summary>The port's name for the lines ("" before the first dock).</summary>
        private static string portName = "";
        /// <summary>The departure's own perf slot (§11: ≤ 0.05 ms a second in port, nothing at sea).</summary>
        private static readonly Perf.Slot departurePerf = Perf.Own("出港");
        /// <summary>Self-check 出港 (c): seconds the machine sat in Ready with nobody at the helm past the release.</summary>
        private static int readyWithoutHelm;

        /// <summary>
        /// The tracked departure machine (registered with MachineWatch, whose round reset forgets its run). A changed recall
        /// wait builds a new one: the old one's run is forgotten (no orphan run past its horizon) and the departure starts over.
        /// </summary>
        internal static Tracked<DepartureState, DepartureEvent> Machine
        {
            get
            {
                if (machine == null || machineWait != Settings.RecallWait)
                {
                    machine?.Reset();
                    machineWait = Settings.RecallWait;
                    machine = new Tracked<DepartureState, DepartureEvent>(DepartureMachine.Spec(machineWait), "出港");
                }
                return machine;
            }
        }

        /// <summary>The departure's state now (Idle when the machine has no run).</summary>
        internal static DepartureState MachineState =>
            machine != null && machine.TryGet(DepartureKey, out var run) ? run.State : DepartureState.Idle;

        /// <summary>Steps the departure machine with an event (or none: its timeouts) and returns the state after it.</summary>
        internal static DepartureState StepMachine(DepartureEvent? ev, double now)
        {
            if (!Settings.Recall) { return DepartureState.Idle; }
            var m = Machine;
            if (!m.Has(DepartureKey)) { m.Begin(DepartureKey, "出港", now); }
            return m.Step(DepartureKey, ev, now).State;
        }

        /// <summary>
        /// The event of this second (pure; checked by cwp:selftest), or none. Idle: a player at the helm for
        /// <paramref name="dwell"/> s, docked, after the round's start window and the cooldown, and taken after the last
        /// departure ended (a player who stays at the helm after a recall timed out starts no new one until he takes it
        /// again). Then, in this order: undocked; nobody at the helm for <see cref="RecallRelease"/> s (not in Missing, which
        /// times out by itself); someone of the crew outside (Checking, Ready) or nobody any more (Recalling, Missing).
        /// </summary>
        internal static DepartureEvent? NextEvent(DepartureState state, bool docked, double helmFor, double noHelmFor, double roundTime,
            double sinceEnd, bool helmAfterEnd, float dwell, int outside)
        {
            if (state == DepartureState.Idle)
            {
                return docked && helmFor >= dwell && helmAfterEnd && roundTime > StartWindow && sinceEnd >= RecallCooldown ? DepartureEvent.HelmHeld : null;
            }
            if (!docked) { return DepartureEvent.Undocked; }
            if (state != DepartureState.Missing && noHelmFor >= RecallRelease) { return DepartureEvent.HelmLeft; }
            return state switch
            {
                DepartureState.Checking => outside > 0 ? DepartureEvent.Stepped : DepartureEvent.Checked,
                DepartureState.Ready => outside > 0 ? DepartureEvent.Stepped : null,
                _ => outside == 0 ? DepartureEvent.AllAboard : null,
            };
        }

        /// <summary>The recall is on (Recalling or Missing): the recall jobs stand, the walk aboard runs.</summary>
        private static bool RecallOn => MachineState is DepartureState.Recalling or DepartureState.Missing;

        /// <summary>The main sub is docked at our own station (the station's leave-behind and take-along rules apply).</summary>
        private static bool AtHomePort => port != null && port == HomeScope.Station;

        /// <summary>
        /// Once a second from <see cref="Update"/>, whatever &lt;Departure enabled&gt; says: the helm, the dock, who is outside,
        /// one event and its consequences; &lt;HomeScope&gt;'s station gate (HomeScope.Recall) follows the state.
        /// </summary>
        private static void UpdateRecall(double now)
        {
            if (!Settings.Recall || !Config.Enabled)
            {
                StopRecall();
                return;
            }
            long started = Perf.Begin();
            try { DriveRecall(now); }
            finally { Perf.End(departurePerf, started); }
        }

        /// <summary>The machine's second: inputs, the event, the step, the change's work.</summary>
        private static void DriveRecall(double now)
        {
            var docked = DockedPort();
            var player = PlayerAtHelm();
            if (player != null)
            {
                if (double.IsNaN(helmSince)) { helmSince = now; }
                noHelmSince = double.NaN;
            }
            else
            {
                helmSince = double.NaN;
                if (double.IsNaN(noHelmSince)) { noHelmSince = now; }
            }
            var m = Machine;
            if (!m.Has(DepartureKey)) { m.Begin(DepartureKey, "出港", now); }
            if (docked != null && docked != port)
            {
                portName = PortName(docked);
                // Ignored by every state (rule 6); a timeout that falls due in the same step still gets its consequences.
                var before = MachineState;
                var (after, moved, late) = m.Step(DepartureKey, DepartureEvent.DockedIn, now);
                if (moved) { Changed(before, after, DepartureEvent.DockedIn, late, now); }
                recallEndedAt = double.NegativeInfinity; // docked (again): a new departure, no cooldown from the last one
            }
            port = docked ?? port;
            var state = MachineState;
            // Who is outside is asked only while a departure runs and the sub is docked (after the undock the last scan stands).
            if (state != DepartureState.Idle && docked != null) { ScanOutside(state); }
            double helmFor = double.IsNaN(helmSince) ? 0 : now - helmSince;
            double noHelmFor = double.IsNaN(noHelmSince) ? 0 : now - noHelmSince;
            bool helmAfterEnd = !double.IsNaN(helmSince) && helmSince >= recallEndedAt;
            var ev = NextEvent(state, docked != null, helmFor, noHelmFor, now - WorldState.RoundStart, now - recallEndedAt, helmAfterEnd,
                HomeScope.Settings.RecallDwell, outside.Count);
            string why = ev.HasValue ? WhyOf(ev, player) : null;
            var (next, changed, timedOut) = m.Step(DepartureKey, ev, now, why);
            if (changed) { Changed(state, next, ev, timedOut, now); }
            if (docked == null) { port = null; }
            HomeScope.Recall = RecallOn && AtHomePort;
            if (next == DepartureState.Ready && noHelmFor > RecallRelease + ReadySlack)
            {
                readyWithoutHelm++;
                if (readyWithoutHelm == 1) { Log.Problem(LogArea.Home, $"[CWP 自檢] 出港 (c)：待命出港，但駕駛台已 {noHelmFor:0} 秒沒有玩家"); }
            }
        }

        /// <summary>The journal's reason for an event ("" : none).</summary>
        private static string WhyOf(DepartureEvent? ev, Character player) => ev switch
        {
            DepartureEvent.HelmHeld => $"{player?.Name} 在駕駛台 {HomeScope.Settings.RecallDwell:0} 秒",
            DepartureEvent.HelmLeft => $"駕駛台 {RecallRelease:0} 秒沒人",
            DepartureEvent.Checked => "大家都在船上",
            DepartureEvent.Stepped => $"有人在船外（{outside.Count} 人）",
            DepartureEvent.AllAboard => "大家都回船了",
            DepartureEvent.Undocked => "離港了",
            _ => "",
        };

        /// <summary>A change of state: the recall starts, the missing or left-behind line is said, or the departure ends.</summary>
        private static void Changed(DepartureState from, DepartureState to, DepartureEvent? ev, bool timedOut, double now)
        {
            switch (to)
            {
                case DepartureState.Recalling:
                    StartRecall(now);
                    break;
                case DepartureState.Missing:
                    if (ev == DepartureEvent.Undocked) { SayLeft(); }
                    else { SayMissing(now); }
                    break;
                case DepartureState.Ready:
                    if (from is DepartureState.Recalling or DepartureState.Missing) { Log.Detail(LogArea.Home, $"[CWP 出港] 大家都回船了（召回後 {now - recallAt:0} 秒）"); }
                    break;
                case DepartureState.Idle:
                    if (from == DepartureState.Missing && ev == DepartureEvent.Undocked) { SayLeft(); }
                    EndRecall(from, timedOut ? "點名後時間到" : WhyOf(ev, null), now);
                    break;
            }
        }

        /// <summary>The departure ended: the cooldown starts, the recall's jobs go (their Wanted says no), the station works again.</summary>
        private static void EndRecall(DepartureState from, string why, double now)
        {
            recallEndedAt = now;
            if (from is not (DepartureState.Recalling or DepartureState.Missing)) { return; }
            Log.Detail(LogArea.Home, $"[CWP 出港] 召回結束：{why}{(outside.Count > 0 ? $"｜還在船外 {outside.Count} 人" : "")}");
            outside.Clear();
            outsideSet.Clear();
            staying.Clear();
        }

        /// <summary>The recall switch went off (or the mod): the run ends quietly, the station gate opens, the jobs go.</summary>
        private static void StopRecall()
        {
            if (machine != null && machine.Has(DepartureKey)) { machine.End(DepartureKey); }
            HomeScope.Recall = false;
            outside.Clear();
            outsideSet.Clear();
        }

        /// <summary>
        /// The outpost (or our joined station) the main sub is docked to now (null: none). No allocation: the docking ports'
        /// dictionary is walked by its own enumerator (Ref R141, derived: Submarine.ConnectedDockingPorts, a public field in
        /// v1.15.40.0 Map/Submarine.cs :98; DockedTo is an iterator over the same keys, :99-108).
        /// </summary>
        private static Submarine DockedPort()
        {
            var ports = Submarine.MainSub?.ConnectedDockingPorts;
            if (ports != null)
            {
                foreach (var sub in ports.Keys)
                {
                    if (sub != null && !sub.Removed && sub.Info?.IsOutpost == true) { return sub; }
                }
            }
            return HomeScope.Joined && HomeScope.Station != null ? HomeScope.Station : null;
        }

        /// <summary>An outpost's name for the lines (the location's display name, else its file name).</summary>
        private static string PortName(Submarine sub)
        {
            string name = sub?.Info?.DisplayName?.Value;
            return string.IsNullOrEmpty(name) ? sub?.Info?.Name ?? "" : name;
        }

        /// <summary>A player of the crew holding a crew sub's helm (null: none). No allocation.</summary>
        private static Character PlayerAtHelm()
        {
            foreach (var c in Character.CharacterList)
            {
                if (c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed && c.OnOurTeam() && c.SelectedItem?.GetComponent<Steering>() != null &&
                    WorldState.IsCrewSub(c.SelectedItem.Submarine))
                {
                    return c;
                }
            }
            return null;
        }

        /// <summary>Round start: the departure's driver state (the machine's run is forgotten too).</summary>
        private static void ResetMachine()
        {
            helmSince = noHelmSince = double.NaN;
            recallEndedAt = double.NegativeInfinity;
            port = null;
            portName = "";
            readyWithoutHelm = 0;
            machine?.Reset();
        }

        /// <summary>Self-check 出港 (c): the times Ready stood with nobody at the helm past the release (0: it held).</summary>
        internal static int ReadyWithoutHelm => readyWithoutHelm;

        /// <summary>The state's words for cwp_status ("平時", "召回中"…).</summary>
        private static string StateWords => machine != null ? machine.Spec.Words(MachineState) : "平時";
    }
}
