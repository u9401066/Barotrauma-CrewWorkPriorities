// contract 2.22.6 C0 (SPEC-2.22.6 §3.6, §4.1, design A7). Owner after fan-out: K3 (refinement of the table, reported in
// NOTES-K3: Retry + Lost → GaveUp). The enums are frozen (append only). Pure: BCL and this mod's Domain types only; the times are Hysteresis' (CWP101).
// C0 wrote the §3.6 table in full with an explicit ignore for every other pair (rule 6), so MachineCatalog is final at C0 and
// the checker passes. No Ground state: every run ends Done or GaveUp (the GaveUp line and reason are K3's, §3.6).
namespace CrewWorkPriorities
{
    /// <summary>Where one outside rescue run is (2.22.6 §3.6). Start: Waiting (left at once when nothing threatens).</summary>
    internal enum RescueRunState : byte
    {
        /// <summary>等掩護: a hostile is within the gap; waiting for the water party's cover (Watched &lt;CareFixes coverwait&gt;).</summary>
        Waiting,
        /// <summary>出艙: on the way out to the patient (Watched Hysteresis.RescueGoing).</summary>
        Going,
        /// <summary>換路: the way failed; another exit or an approach from outside (Timed Hysteresis.RescueRetry, then Going).</summary>
        Retry,
        /// <summary>帶回: holding the patient, on the way back in (Watched Hysteresis.RescueBringing).</summary>
        Bringing,
        /// <summary>帶回了: the patient is inside; terminal.</summary>
        Done,
        /// <summary>放棄: gave up, always with a line and a reason; terminal.</summary>
        GaveUp,
    }

    /// <summary>What moves a rescue run.</summary>
    internal enum RescueRunEvent : byte
    {
        /// <summary>No hostile in the gap, or the cover is out or at the exit.</summary>
        Clear,
        /// <summary>The rescuer holds the patient.</summary>
        Grip,
        /// <summary>The way failed (the go-to could not reach, the way in is shut).</summary>
        Blocked,
        /// <summary>An enemy within the abort gap of the rescuer or the patient.</summary>
        Threat,
        /// <summary>The run is lost (the rescuer's suit, tank or air, the grip lost too often, no safe room).</summary>
        Lost,
        /// <summary>No way left: no cover within the wait, or no other exit after the retries.</summary>
        NoWay,
        /// <summary>The patient is inside the sub.</summary>
        Inside,
    }

    /// <summary>出艙救援 (2.22.6 §3.6, design A7): the outside rescue's run machine; a run survives a change of rescuer.</summary>
    internal static class RescueRunMachine
    {
        /// <summary>The machine's name in the journal.</summary>
        public const string Name = "出艙救援";
        /// <summary>The reason a pair is ignored before the run has set out.</summary>
        private const string NotOut = "還沒出發";
        /// <summary>The reason a pair is ignored while the rescuer holds the patient.</summary>
        private const string Holding = "已抓到人，帶回優先";

        /// <summary>The §3.6 table; <paramref name="coverWait"/> is &lt;CareFixes coverwait&gt; (Waiting's horizon, seconds).</summary>
        public static MachineSpec<RescueRunState, RescueRunEvent> Spec(float coverWait) =>
            MachineSpec<RescueRunState, RescueRunEvent>.Define(Name, RescueRunState.Waiting)
                .Watched(RescueRunState.Waiting, "等掩護", coverWait)
                .Watched(RescueRunState.Going, "出艙", Hysteresis.RescueGoing)
                .State(RescueRunState.Retry, "換路", Hysteresis.RescueRetry, RescueRunState.Going)
                .Watched(RescueRunState.Bringing, "帶回", Hysteresis.RescueBringing)
                .Terminal(RescueRunState.Done, "帶回了")
                .Terminal(RescueRunState.GaveUp, "放棄")
                .On(RescueRunState.Waiting, RescueRunEvent.Clear, RescueRunState.Going)
                .On(RescueRunState.Waiting, RescueRunEvent.NoWay, RescueRunState.GaveUp)
                .On(RescueRunState.Going, RescueRunEvent.Grip, RescueRunState.Bringing)
                .On(RescueRunState.Going, RescueRunEvent.Blocked, RescueRunState.Retry)
                .On(RescueRunState.Going, RescueRunEvent.Threat, RescueRunState.Waiting)
                .On(RescueRunState.Going, RescueRunEvent.Lost, RescueRunState.GaveUp)
                .On(RescueRunState.Retry, RescueRunEvent.Grip, RescueRunState.Bringing)
                .On(RescueRunState.Retry, RescueRunEvent.NoWay, RescueRunState.GaveUp)
                .On(RescueRunState.Retry, RescueRunEvent.Threat, RescueRunState.Waiting)
                // 2.22.6 K3 (NOTES-K3): a run lost during the retry's 20 s (the suit, the tank, the air, the grip, no room) gives up
                // at once with its line, instead of waiting for Going (C0 ignored it: "換完再看").
                .On(RescueRunState.Retry, RescueRunEvent.Lost, RescueRunState.GaveUp)
                .On(RescueRunState.Bringing, RescueRunEvent.Inside, RescueRunState.Done)
                .On(RescueRunState.Bringing, RescueRunEvent.Blocked, RescueRunState.Retry)
                .On(RescueRunState.Bringing, RescueRunEvent.Lost, RescueRunState.GaveUp)
                // Rule 6: the pairs that change nothing, on purpose (§3.6 lists only the edges above).
                .Ignore(RescueRunState.Waiting, RescueRunEvent.Grip, NotOut)
                .Ignore(RescueRunState.Waiting, RescueRunEvent.Blocked, NotOut)
                .Ignore(RescueRunState.Waiting, RescueRunEvent.Threat, "已在等掩護")
                .Ignore(RescueRunState.Waiting, RescueRunEvent.Lost, NotOut)
                .Ignore(RescueRunState.Waiting, RescueRunEvent.Inside, "還沒出發：人自己回來由出艙救援結束這次救援")
                .Ignore(RescueRunState.Going, RescueRunEvent.Clear, "已出發")
                .Ignore(RescueRunState.Going, RescueRunEvent.NoWay, "路上走不通由換路處理")
                .Ignore(RescueRunState.Going, RescueRunEvent.Inside, "還沒抓到人：人自己回來由出艙救援結束這次救援")
                .Ignore(RescueRunState.Retry, RescueRunEvent.Clear, "正在換路")
                .Ignore(RescueRunState.Retry, RescueRunEvent.Blocked, "正在換路")
                .Ignore(RescueRunState.Retry, RescueRunEvent.Inside, "還沒抓到人：人自己回來由出艙救援結束這次救援")
                .Ignore(RescueRunState.Bringing, RescueRunEvent.Clear, Holding)
                .Ignore(RescueRunState.Bringing, RescueRunEvent.Grip, Holding)
                .Ignore(RescueRunState.Bringing, RescueRunEvent.Threat, Holding)
                .Ignore(RescueRunState.Bringing, RescueRunEvent.NoWay, "帶回中走不通由換路處理")
                .Build();
    }
}
