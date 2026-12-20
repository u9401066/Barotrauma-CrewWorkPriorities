namespace CrewWorkPriorities
{
    /// <summary>
    /// A miner kept aboard by a hostile outside: until when, how many times in a row, why, whether it told the player, and
    /// whether the player insisted (the same order again while it waited: no more waiting for hostiles on this order).
    /// No game objects in here, so the self-test can run it.
    /// </summary>
    internal sealed class MineWait
    {
        internal enum Step
        {
            /// <summary>Nothing in the way (or insisted): go.</summary>
            Go,
            /// <summary>Still waiting from before, or waiting again (already told).</summary>
            Wait,
            /// <summary>The first wait of this order: say why on the radio.</summary>
            FirstWait,
            /// <summary>Waited the most times in a row: give the order up.</summary>
            GiveUp,
        }

        public double Until = double.NegativeInfinity;
        public int Count;
        public string Reason;
        public bool Insist;
        public bool Told;

        public bool Waiting(double now) => !Insist && now < Until;

        /// <summary>
        /// Aboard, ready to go: <paramref name="danger"/> is what keeps it in (null: nothing). Only looked at once the last
        /// wait is over; each new wait lasts <paramref name="wait"/> seconds, after <paramref name="max"/> in a row it gives up.
        /// </summary>
        public Step Check(string danger, double now, double wait, int max)
        {
            if (Insist) { return Step.Go; }
            // R20 instance: one miner's wait (a MineWait instance)
            if (now < Until) { return Step.Wait; }
            if (danger == null) { return Step.Go; }
            Reason = danger;
            if (++Count > max) { return Step.GiveUp; }
            Until = now + wait;
            if (Told) { return Step.Wait; }
            Told = true;
            return Step.FirstWait;
        }

        /// <summary>
        /// Out there, sent home by a hostile: the wait aboard starts now and counts as one of those in a row (out, home and
        /// out again can't go on forever). Never when insisted. True: say why on the radio.
        /// </summary>
        public bool HeadHome(string reason, double now, double wait)
        {
            if (Insist) { return false; }
            Reason = reason;
            Count++;
            Until = now + wait;
            if (Told) { return false; }
            Told = true;
            return true;
        }

        /// <summary>Got something: the count of waits in a row starts over.</summary>
        public void Progress() => Count = 0;

        /// <summary>
        /// A new order replaces <paramref name="old"/>: it insists when it's the same order (<paramref name="same"/>) and the
        /// old one was waiting for a hostile or already insisting.
        /// </summary>
        public static bool Insists(MineWait old, bool same, double now) => old != null && same && (old.Insist || now < old.Until);
    }
}
