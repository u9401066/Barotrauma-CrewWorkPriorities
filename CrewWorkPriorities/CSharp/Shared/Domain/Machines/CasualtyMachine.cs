// 2.22.0 P4 (design §3.3): the casualty retreat as a state machine. Pure: BCL and this mod's Domain types only, no game type,
// no clock (the timeouts are numbers; the settle time is a parameter). 2.22.4 K2: the explicit ignores of rule 6 (§3.1);
// behaviour unchanged (an ignored event did nothing before either).
namespace CrewWorkPriorities
{
    /// <summary>Where a badly hurt bot is in its retreat (2.22 design §3.3).</summary>
    internal enum CasualtyState
    {
        /// <summary>On duty: not in the retreat (the resting state every run starts in).</summary>
        OnDuty = 0,
        /// <summary>Stepped back and on its way to care.</summary>
        Retreating,
        /// <summary>At the caregiver (or being treated, or on the way to a treatment bed).</summary>
        InCare,
        /// <summary>Looks recovered; must stay so for the settle time before going back to work (the hysteresis).</summary>
        Settling,
        /// <summary>Off duty by its signs, nothing aboard treats them: back on light work.</summary>
        LightDuty,
        /// <summary>Couldn't reach the caregiver in time: asks for help.</summary>
        Stranded,
        /// <summary>At care for a long time without getting better: written down for the medical report.</summary>
        Escalate,
    }

    /// <summary>What happens to a casualty, as the module reads it once per re-rank.</summary>
    internal enum CasualtyEvent
    {
        /// <summary>Badly hurt (vitality under its line, bleeding hard, passing out, unfit by Neurotrauma's signs).</summary>
        Wounded = 0,
        /// <summary>Reached the caregiver, is being treated, or walks to a treatment bed.</summary>
        ReachedCare,
        /// <summary>Recovered: vitality at its line plus the margin, bleeding stopped, nothing urgent, no sign that keeps it off.</summary>
        Recovered,
        /// <summary>No longer recovered while settling at care.</summary>
        Worse,
        /// <summary>Off duty by its signs alone and nothing aboard could give it anything (light duty).</summary>
        NothingToGive,
        /// <summary>Something for it can be had again while on light duty.</summary>
        MedicineArrived,
        /// <summary>The trouble is over without a recovery to settle (light duty's signs cleared).</summary>
        Resolved,
    }

    /// <summary>
    /// 傷兵狀態機 (2.22 design §3.3): the casualty retreat's states, each with a timeout and where it goes after it, built as
    /// data (<see cref="MachineSpec{S, E}"/>). The hysteresis that ends the one-second flip (12-10, 20:15:42 → 43: stepped
    /// back at 64 %, "stable" at 66 %) is <see cref="CasualtyState.Settling"/>: back to work only after staying recovered
    /// for the settle time. The other timeouts make a stuck casualty visible (invariant I2) instead of silent.
    /// </summary>
    internal static class CasualtyMachine
    {
        /// <summary>The machine's name in the journal ("[CWP 狀態] 傷兵 …").</summary>
        public const string Name = "傷兵";
        /// <summary>Seconds a bot may be on its way to care before it counts as stranded.</summary>
        public const float RetreatTimeout = 60f;
        /// <summary>Seconds at care without getting better before it is written down (escalated).</summary>
        public const float CareTimeout = 180f;
        /// <summary>Seconds on light duty before it is looked at again.</summary>
        public const float LightTimeout = 600f;
        /// <summary>Seconds stranded or escalated before it is looked at again.</summary>
        public const float StuckTimeout = 120f;

        /// <summary>
        /// The spec with a settle time of <paramref name="settle"/> seconds (&lt;CareFixes casualtysettle&gt;). Resting: on duty.
        /// Timed: retreating 60 s → stranded, in care 180 s → escalate, settling (settle) → on duty, light duty 600 s → on
        /// duty (looked at again), stranded and escalate 120 s → on duty (looked at again: the module re-raises Wounded at once
        /// if the bot is still hurt, so a timeout never sends a hurt bot back to work).
        /// </summary>
        public static MachineSpec<CasualtyState, CasualtyEvent> Build(float settle) =>
            MachineSpec<CasualtyState, CasualtyEvent>.Define(Name, CasualtyState.OnDuty)
                .Resting(CasualtyState.OnDuty, "在崗")
                .State(CasualtyState.Retreating, "退下", RetreatTimeout, CasualtyState.Stranded)
                .State(CasualtyState.InCare, "治療中", CareTimeout, CasualtyState.Escalate)
                .State(CasualtyState.Settling, "觀察中", settle, CasualtyState.OnDuty)
                .State(CasualtyState.LightDuty, "輕工作", LightTimeout, CasualtyState.OnDuty)
                .State(CasualtyState.Stranded, "過不去", StuckTimeout, CasualtyState.OnDuty)
                .State(CasualtyState.Escalate, "卡住了", StuckTimeout, CasualtyState.OnDuty)
                .On(CasualtyState.OnDuty, CasualtyEvent.Wounded, CasualtyState.Retreating)
                .On(CasualtyState.Retreating, CasualtyEvent.ReachedCare, CasualtyState.InCare)
                .On(CasualtyState.Retreating, CasualtyEvent.Recovered, CasualtyState.Settling)
                .On(CasualtyState.Retreating, CasualtyEvent.NothingToGive, CasualtyState.LightDuty)
                .On(CasualtyState.InCare, CasualtyEvent.Recovered, CasualtyState.Settling)
                .On(CasualtyState.InCare, CasualtyEvent.NothingToGive, CasualtyState.LightDuty)
                .On(CasualtyState.Settling, CasualtyEvent.Worse, CasualtyState.InCare)
                .On(CasualtyState.Settling, CasualtyEvent.Wounded, CasualtyState.Retreating)
                .On(CasualtyState.LightDuty, CasualtyEvent.MedicineArrived, CasualtyState.Retreating)
                .On(CasualtyState.LightDuty, CasualtyEvent.Wounded, CasualtyState.Retreating)
                .On(CasualtyState.LightDuty, CasualtyEvent.Resolved, CasualtyState.OnDuty)
                .On(CasualtyState.Stranded, CasualtyEvent.ReachedCare, CasualtyState.InCare)
                .On(CasualtyState.Stranded, CasualtyEvent.Recovered, CasualtyState.Settling)
                .On(CasualtyState.Stranded, CasualtyEvent.NothingToGive, CasualtyState.LightDuty)
                .On(CasualtyState.Stranded, CasualtyEvent.Resolved, CasualtyState.OnDuty)
                .On(CasualtyState.Escalate, CasualtyEvent.Recovered, CasualtyState.Settling)
                .On(CasualtyState.Escalate, CasualtyEvent.NothingToGive, CasualtyState.LightDuty)
                .On(CasualtyState.Escalate, CasualtyEvent.Resolved, CasualtyState.OnDuty)
                // 2.22.4 K2 (rule 6): what the module may raise in a state where it changes nothing, said on purpose.
                .Ignore(CasualtyEvent.Wounded, "已經在退下、治療或卡住的處理中：再受傷不換路線（逾時回在崗時會再判一次）")
                .Ignore(CasualtyEvent.ReachedCare, "只有退下中或過不去時，到了照護才算數")
                .Ignore(CasualtyEvent.Recovered, "在崗、觀察中或輕工作時沒有要恢復的")
                .Ignore(CasualtyEvent.Worse, "只有觀察中會因變差回治療")
                .Ignore(CasualtyEvent.NothingToGive, "在崗、觀察中或已在輕工作：沒有要改成輕工作的")
                .Ignore(CasualtyEvent.MedicineArrived, "只有輕工作在等藥")
                .Ignore(CasualtyEvent.Resolved, "在崗、退下中、治療中或觀察中：沒有要解除的輕工作或卡住")
                .Build();
    }
}
