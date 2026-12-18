// contract 2.22.4 C0 (SPEC-2.22.4 §3.2, §4.2). Owner after fan-out: K2 (Next, the explicit ignores for rule 6, review of the
// table). C0 adds allowUnfit to Blocks: OffDuty blocks with the Unfit claim, which FreeNeed.For drops for a Life offer, so the
// caller must say whether the need checks it. Pure: BCL and this mod's Domain types only.
namespace CrewWorkPriorities
{
    /// <summary>Where a managed bot is (L3, §3.2). Start: Free.</summary>
    internal enum BotState : byte
    {
        /// <summary>有空 (the Ground state).</summary>
        Free,
        /// <summary>工作中: holds a lease.</summary>
        Working,
        /// <summary>照玩家命令 (Held by the player's order).</summary>
        PlayerOrdered,
        /// <summary>反射：逃生 (a vanilla escape reflex).</summary>
        Reflex,
        /// <summary>休養: unfit for ordinary work.</summary>
        OffDuty,
        /// <summary>倒地 (Held by being down).</summary>
        Down,
        /// <summary>在船外.</summary>
        Outside,
        /// <summary>在前哨站 (Held by the outpost stay).</summary>
        AtOutpost,
    }

    /// <summary>What moves a bot's state (BotMachine.Next derives one per tick from BotSignals).</summary>
    internal enum BotEvent : byte
    {
        /// <summary>A lease was granted.</summary>
        Leased,
        /// <summary>Its lease ended.</summary>
        LeaseEnded,
        /// <summary>A player gave it an order (preempting).</summary>
        PlayerOrder,
        /// <summary>The order is over.</summary>
        OrderCleared,
        /// <summary>An escape reflex began (preempting).</summary>
        ReflexOn,
        /// <summary>The reflex is over.</summary>
        ReflexOff,
        /// <summary>It became unfit.</summary>
        Unfit,
        /// <summary>It is fit again.</summary>
        Fit,
        /// <summary>It went down (preempting).</summary>
        Downed,
        /// <summary>It is up again.</summary>
        Up,
        /// <summary>It went outside.</summary>
        WentOut,
        /// <summary>It came back aboard.</summary>
        CameBack,
        /// <summary>It is at an outpost.</summary>
        AtOutpost,
        /// <summary>It boarded the sub from the outpost.</summary>
        Boarded,
        /// <summary>It died: the run ends (no state; ignored by the table).</summary>
        Died,
    }

    /// <summary>One tick's signals of one bot, from the roster's row (MemberRow) and the leases (K2: Board/Roster/BotStates.cs).</summary>
    internal readonly struct BotSignals
    {
        /// <summary>It holds a live lease.</summary>
        public readonly bool Leased;
        /// <summary>A player's order is on it now.</summary>
        public readonly bool Ordered;
        /// <summary>A vanilla escape reflex is on now.</summary>
        public readonly bool Reflex;
        /// <summary>Unfit for ordinary work (the Unfit claim).</summary>
        public readonly bool Unfit;
        /// <summary>Down (not able).</summary>
        public readonly bool Down;
        /// <summary>Dead.</summary>
        public readonly bool Dead;
        /// <summary>Outside the sub.</summary>
        public readonly bool Outside;
        /// <summary>At an outpost.</summary>
        public readonly bool AtOutpost;

        /// <summary>The signals.</summary>
        public BotSignals(bool leased, bool ordered, bool reflex, bool unfit, bool down, bool dead, bool outside, bool atOutpost)
        {
            Leased = leased;
            Ordered = ordered;
            Reflex = reflex;
            Unfit = unfit;
            Down = down;
            Dead = dead;
            Outside = outside;
            AtOutpost = atOutpost;
        }
    }

    /// <summary>
    /// 船員狀態機 (L3, §3.2) as data, its event rule and the monotone "blocked" answer the roster asks. Preempting events
    /// (PlayerOrder, ReflexOn, Downed) bypass the dwells (APPROX A21); every other move waits its dwell out.
    /// </summary>
    internal static class BotMachine
    {
        /// <summary>The machine's name in the journal ("[CWP 名冊] 船員 Liza：工作中 → 照玩家命令").</summary>
        public const string Name = "船員";

        /// <summary>The spec (built per call; BotStates keeps one).</summary>
        public static MachineSpec<BotState, BotEvent> Spec() =>
            MachineSpec<BotState, BotEvent>.Define(Name, BotState.Free)
                .Ground(BotState.Free, "有空")
                .Watched(BotState.Working, "工作中", Hysteresis.BotWorkingHorizon)
                .Held(BotState.PlayerOrdered, "照玩家命令", "玩家命令")
                .State(BotState.Reflex, "反射：逃生", Hysteresis.BotReflexTimeout, BotState.Free)
                .State(BotState.OffDuty, "休養", Hysteresis.BotOffDutyTimeout, BotState.Free)
                .Held(BotState.Down, "倒地", "倒地")
                .Watched(BotState.Outside, "在船外", Hysteresis.BotOutsideHorizon)
                .Held(BotState.AtOutpost, "在前哨站", "在據點/前哨站")
                .Dwell(BotState.Working, Hysteresis.BotWorkingDwell)
                .Dwell(BotState.PlayerOrdered, Hysteresis.BotOrderedDwell)
                .Dwell(BotState.Reflex, Hysteresis.BotReflexDwell)
                .Dwell(BotState.OffDuty, Hysteresis.BotOffDutyDwell)
                .Dwell(BotState.Outside, Hysteresis.BotOutsideDwell)
                .Dwell(BotState.AtOutpost, Hysteresis.BotOutpostDwell)
                .Preempts(BotEvent.PlayerOrder)
                .Preempts(BotEvent.ReflexOn)
                .Preempts(BotEvent.Downed)
                .On(BotState.Free, BotEvent.Leased, BotState.Working)
                .On(BotState.Free, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .On(BotState.Free, BotEvent.ReflexOn, BotState.Reflex)
                .On(BotState.Free, BotEvent.Unfit, BotState.OffDuty)
                .On(BotState.Free, BotEvent.Downed, BotState.Down)
                .On(BotState.Free, BotEvent.WentOut, BotState.Outside)
                .On(BotState.Free, BotEvent.AtOutpost, BotState.AtOutpost)
                .On(BotState.Working, BotEvent.LeaseEnded, BotState.Free)
                .On(BotState.Working, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .On(BotState.Working, BotEvent.ReflexOn, BotState.Reflex)
                .On(BotState.Working, BotEvent.Downed, BotState.Down)
                .On(BotState.Working, BotEvent.Unfit, BotState.OffDuty)
                .On(BotState.Working, BotEvent.WentOut, BotState.Outside)
                .On(BotState.PlayerOrdered, BotEvent.OrderCleared, BotState.Free)
                .On(BotState.PlayerOrdered, BotEvent.Downed, BotState.Down)
                .On(BotState.PlayerOrdered, BotEvent.ReflexOn, BotState.Reflex)
                .On(BotState.Reflex, BotEvent.ReflexOff, BotState.Free)
                .On(BotState.Reflex, BotEvent.Downed, BotState.Down)
                .On(BotState.Reflex, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .On(BotState.OffDuty, BotEvent.Fit, BotState.Free)
                .On(BotState.OffDuty, BotEvent.Downed, BotState.Down)
                .On(BotState.OffDuty, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .On(BotState.OffDuty, BotEvent.ReflexOn, BotState.Reflex)
                .On(BotState.Down, BotEvent.Up, BotState.OffDuty)
                .On(BotState.Outside, BotEvent.CameBack, BotState.Free)
                .On(BotState.Outside, BotEvent.Downed, BotState.Down)
                .On(BotState.Outside, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .On(BotState.AtOutpost, BotEvent.Boarded, BotState.Free)
                .On(BotState.AtOutpost, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .Build();

        /// <summary>
        /// The one event of this tick for a bot in <paramref name="now"/> with <paramref name="s"/> (null: none), preempting
        /// events first. C0: none (K2).
        /// </summary>
        public static BotEvent? Next(in BotSignals s, BotState now) => null;

        /// <summary>
        /// The monotone "blocked by state" answer (§3.2): the state OR the signal now, for each of Down, Reflex,
        /// PlayerOrdered (unless <paramref name="allowOrdered"/>) and OffDuty/Unfit (unless <paramref name="allowUnfit"/>),
        /// so the machine is never looser than the old checks (it can only be stricter, by its dwell). Working, Outside and
        /// AtOutpost don't block by themselves (the roster's lease, tether and aboard checks still apply).
        /// </summary>
        public static bool Blocks(BotState s, in BotSignals now, bool allowOrdered, bool allowUnfit, out string why)
        {
            why = null;
            if (s == BotState.Down || now.Down || now.Dead) { why = "倒地"; }
            else if (s == BotState.Reflex || now.Reflex) { why = "反射：逃生"; }
            else if (!allowOrdered && (s == BotState.PlayerOrdered || now.Ordered)) { why = "照玩家命令"; }
            else if (!allowUnfit && (s == BotState.OffDuty || now.Unfit)) { why = "不適合工作"; }
            return why != null;
        }
    }
}
