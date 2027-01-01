using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Notify an existing helper, directly or through one witness. Only the owner of the trip can act on it.</summary>
    internal static partial class Speech
    {
        internal static Func<IReadOnlyList<Character>> HandoffCrew;

        private sealed class Handoff
        {
            public Character Speaker, Runner, Messenger;
            public string Id, Relay;
            public Topic Topic;
            public Func<bool> Wanted;
            public Action Delivered;
            public double Until;
            public AIChatMessage Call, Forward;
            public List<Character> Witnesses;
            public bool Heard, Direct;
        }

        /// <summary>True means a line was accepted for delivery. Only the callback proves the helper received it.
        /// No path, lease or reservation is acquired. The caller's deadline and original task identity still apply.</summary>
        internal static bool TryHandoff(Character speaker, Character runner, Topic topic, string text, string id,
            Func<bool> wanted, Action delivered, string relayText = null)
        {
            if (!Config.Enabled || !Config.IsAuthority || !Enabled || Muted.Contains(topic) || !Allows(Talk.Help) ||
                wanted == null || delivered == null || string.IsNullOrEmpty(id) || speaker == null || runner == null ||
                speaker == runner || speaker.TeamID != runner.TeamID || !CanSpeak(speaker) || !HandoffBot(speaker) ||
                !HandoffBot(runner) || Mine.handoffs.Count >= 8 || !wanted()) { return false; }
            foreach (var pending in Mine.handoffs)
            {
                if (pending.Runner == runner && pending.Topic == topic && pending.Id == id) { return false; }
            }
            var h = new Handoff
            {
                Speaker = speaker, Runner = runner, Topic = topic, Id = id, Relay = relayText,
                Wanted = wanted, Delivered = delivered, Until = GameClock.Now + 8d,
                Direct = HandoffHears(speaker, runner)
            };
            bool local = h.Direct && HandoffNear(speaker, runner);
            if (!h.Direct)
            {
                var crew = HandoffCrew?.Invoke();
                if (string.IsNullOrEmpty(relayText) || crew == null) { return false; }
                h.Witnesses = new List<Character>();
                foreach (var c in crew)
                {
                    if (c != speaker && c != runner && CanSpeak(c) && HandoffHears(speaker, c)) { h.Witnesses.Add(c); }
                }
                if (h.Witnesses.Count == 0) { return false; }
                // A local witness without a radio must hear an actual local line.
                local = h.Witnesses.Exists(c => HandoffNear(speaker, c));
            }
            // Help is submitted immediately. A suppressed line cannot leave an invisible instruction behind.
            if (!RequestSupply(speaker, text, id, local, wanted, m => h.Call = m, topic) || h.Call == null) { return false; }
            Mine.handoffs.Add(h);
            return true;
        }

        /// <summary>The caller may stop waiting immediately when a line is dropped. No inventory or provider query.</summary>
        internal static bool HasPendingHandoff(Character runner, Topic topic, string id)
        {
            foreach (var h in Mine.handoffs)
            {
                if (h.Runner == runner && h.Topic == topic && h.Id == id && GameClock.Now < h.Until) { return true; }
            }
            return false;
        }

        private static void CheckHandoffs()
        {
            double now = GameClock.Now;
            if (!Cadence.Due(ref Mine.nextHandoff, now, 0.1f)) { return; }
            var pending = Mine.handoffs;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var h = pending[i];
                bool removed = false;
                try
                {
                    if (now >= h.Until || !Config.Enabled || !Config.IsAuthority || !Enabled ||
                        !Allows(Talk.Help) || Muted.Contains(h.Topic) || !HandoffBot(h.Speaker) ||
                        !HandoffBot(h.Runner) || !h.Wanted())
                    {
                        pending.RemoveAt(i);
                        continue;
                    }
                    if (!(h.Call.SendTime > 0d)) { continue; }
                    if (!h.Direct && !h.Heard)
                    {
                        h.Witnesses.RemoveAll(c => !CanSpeak(c) || !HandoffHears(h.Speaker, c, h.Call.MessageType));
                        h.Heard = true;
                        if (h.Witnesses.Count == 0) { pending.RemoveAt(i); }
                        continue;
                    }
                    if (!h.Direct && h.Messenger == null)
                    {
                        foreach (var c in h.Witnesses)
                        {
                            if (!HandoffNear(c, h.Runner)) { continue; }
                            h.Messenger = c;
                            if (!RequestSupply(c, h.Relay, h.Id + "relay", true, h.Wanted,
                                m => h.Forward = m, h.Topic) || h.Forward == null) { pending.RemoveAt(i); }
                            break;
                        }
                        continue;
                    }
                    if (!h.Direct && !(h.Forward?.SendTime > 0d)) { continue; }
                    pending.RemoveAt(i);
                    removed = true;
                    if (h.Direct ? HandoffHears(h.Speaker, h.Runner, h.Call.MessageType) :
                        h.Forward.MessageType == ChatMessageType.Default && HandoffNear(h.Messenger, h.Runner))
                    {
                        h.Delivered();
                    }
                }
                catch (Exception e)
                {
                    if (!removed) { pending.RemoveAt(i); }
                    ModLog.Error("Speech.Handoff", e);
                }
            }
        }
    }
}
