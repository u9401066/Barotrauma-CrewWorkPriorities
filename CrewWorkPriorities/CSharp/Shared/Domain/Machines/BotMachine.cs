// contract 2.22.4 C0 (SPEC-2.22.4 §3.2, §4.2). Owner after fan-out: K2 (Next, the explicit ignores for rule 6, review of the
// table). C0 adds allowUnfit to Blocks: OffDuty blocks with the Unfit claim, which FreeNeed.For drops for a Life offer, so the
// caller must say whether the need checks it. Pure: BCL and this mod's Domain types only.
// 2.22.4 K2: Next (the state the signals call for, by priority Down > Reflex > PlayerOrdered > OffDuty > AtOutpost > Outside >
// Working > Free, and the one event toward it); the ignores of rule 6; three edges added to the §3.2 table so rule 7 holds
// (a preempting event leaves every state with a dwell): Outside —ReflexOn→ Reflex, AtOutpost —Downed→ Down, AtOutpost
// —ReflexOn→ Reflex (a bot downed or fleeing a fire at the outpost is down or fleeing, not "at the outpost"); and two so the
// state follows an unfit signal everywhere it blocks (BotStates' "looser" self-check): Outside —Unfit→ OffDuty, AtOutpost
// —Unfit→ OffDuty (a bot wounded outside or at the outpost is off duty, as it would be aboard).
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
                .On(BotState.Outside, BotEvent.ReflexOn, BotState.Reflex)
                .On(BotState.Outside, BotEvent.Unfit, BotState.OffDuty)
                .On(BotState.AtOutpost, BotEvent.Boarded, BotState.Free)
                .On(BotState.AtOutpost, BotEvent.PlayerOrder, BotState.PlayerOrdered)
                .On(BotState.AtOutpost, BotEvent.Downed, BotState.Down)
                .On(BotState.AtOutpost, BotEvent.ReflexOn, BotState.Reflex)
                .On(BotState.AtOutpost, BotEvent.Unfit, BotState.OffDuty)
                // Rule 6: the pairs that change nothing, on purpose.
                .Ignore(BotEvent.Died, "死亡不是轉移：BotStates 收掉這次執行")
                .Ignore(BotEvent.Leased, "只有有空時拿到租約才算工作中；其他狀態先照更要緊的（命令、反射、休養、倒地、在外）")
                .Ignore(BotEvent.LeaseEnded, "只有工作中會因租約結束回到有空")
                .Ignore(BotEvent.OrderCleared, "只有照玩家命令時才有命令結束")
                .Ignore(BotEvent.ReflexOff, "只有反射中才有反射結束")
                .Ignore(BotEvent.Unfit, "照命令、反射或倒地時先不改休養：那些狀態已經擋住，之後再看")
                .Ignore(BotEvent.Fit, "只有休養中才有恢復")
                .Ignore(BotEvent.Up, "只有倒地時才有起來")
                .Ignore(BotEvent.WentOut, "只有有空或工作中會因出船改成在船外；其他狀態先照更要緊的")
                .Ignore(BotEvent.CameBack, "只有在船外才有回船")
                .Ignore(BotEvent.AtOutpost, "只有有空時進前哨站才改狀態")
                .Ignore(BotEvent.Boarded, "只有在前哨站才有回船")
                .Ignore(BotState.PlayerOrdered, BotEvent.PlayerOrder, "已經在照玩家命令")
                .Ignore(BotState.Down, BotEvent.PlayerOrder, "倒地時聽不了命令：起來後再看")
                .Ignore(BotState.Reflex, BotEvent.ReflexOn, "已經在反射")
                .Ignore(BotState.Down, BotEvent.ReflexOn, "倒地的人不會逃生")
                .Ignore(BotState.Down, BotEvent.Downed, "已經倒地")
                .Build();

        /// <summary>
        /// The one event of this tick for a bot in <paramref name="now"/> with <paramref name="s"/> (null: none). The signals
        /// call for one state (<see cref="Target"/>); the event goes straight there when the table has that edge from here
        /// (the preempting ones always do), else it leaves a state its signal no longer holds (Up, ReflexOff, OrderCleared,
        /// Fit, Boarded, CameBack, LeaseEnded) and the next tick goes on. A state its signal still holds is left only for a
        /// higher one, so two signals never make it flip. Died is the caller's (it ends the run).
        /// </summary>
        public static BotEvent? Next(in BotSignals s, BotState now)
        {
            var target = Target(s);
            if (target == now) { return null; }
            if (Into(target) is BotEvent direct && HasEdge(now, direct)) { return direct; }
            if (Holds(now, s)) { return null; }
            return Leave(now);
        }

        /// <summary>The state the signals call for, by priority: Down, Reflex, PlayerOrdered, OffDuty, AtOutpost, Outside, Working, Free.</summary>
        public static BotState Target(in BotSignals s) =>
            s.Down || s.Dead ? BotState.Down
            : s.Reflex ? BotState.Reflex
            : s.Ordered ? BotState.PlayerOrdered
            : s.Unfit ? BotState.OffDuty
            : s.AtOutpost ? BotState.AtOutpost
            : s.Outside ? BotState.Outside
            : s.Leased ? BotState.Working
            : BotState.Free;

        /// <summary>The state's own signal still holds (Free always does: it has no signal of its own).</summary>
        private static bool Holds(BotState state, in BotSignals s) => state switch
        {
            BotState.Down => s.Down || s.Dead,
            BotState.Reflex => s.Reflex,
            BotState.PlayerOrdered => s.Ordered,
            BotState.OffDuty => s.Unfit,
            BotState.AtOutpost => s.AtOutpost,
            BotState.Outside => s.Outside,
            BotState.Working => s.Leased,
            _ => true,
        };

        /// <summary>The event that enters a state (null: Free, which is entered by leaving another).</summary>
        private static BotEvent? Into(BotState state) => state switch
        {
            BotState.Down => BotEvent.Downed,
            BotState.Reflex => BotEvent.ReflexOn,
            BotState.PlayerOrdered => BotEvent.PlayerOrder,
            BotState.OffDuty => BotEvent.Unfit,
            BotState.AtOutpost => BotEvent.AtOutpost,
            BotState.Outside => BotEvent.WentOut,
            BotState.Working => BotEvent.Leased,
            _ => null,
        };

        /// <summary>The event that leaves a state whose signal is gone (null: Free has none).</summary>
        private static BotEvent? Leave(BotState state) => state switch
        {
            BotState.Down => BotEvent.Up,
            BotState.Reflex => BotEvent.ReflexOff,
            BotState.PlayerOrdered => BotEvent.OrderCleared,
            BotState.OffDuty => BotEvent.Fit,
            BotState.AtOutpost => BotEvent.Boarded,
            BotState.Outside => BotEvent.CameBack,
            BotState.Working => BotEvent.LeaseEnded,
            _ => null,
        };

        /// <summary>The §3.2 table has <paramref name="ev"/> out of <paramref name="from"/> (the same rows as <see cref="Spec"/>, read once).</summary>
        private static bool HasEdge(BotState from, BotEvent ev) => Table.TryNext(from, ev, out _);

        /// <summary>The spec Next reads its edges from (built once; immutable).</summary>
        private static readonly MachineSpec<BotState, BotEvent> Table = Spec();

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
