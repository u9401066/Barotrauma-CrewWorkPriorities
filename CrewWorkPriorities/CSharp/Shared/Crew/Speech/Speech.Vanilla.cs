using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Vanilla's own lines: the ones every bot repeats about the same thing go out once for the crew, the noisy ones once
    /// per hold. 2.20.7 (&lt;Speech ownlines&gt;): "can't treat X" is held per patient (vanilla's id has no name in it, so one
    /// patient's line silenced every other patient's for two minutes), and a caregiver's own "I need X for Y" has its own
    /// hold (in play a mechanic's line about a survivor in arrest muted the medic's).
    /// </summary>
    internal static partial class Speech
    {
        /// <summary>2.20.7: "can't treat" per patient, a caregiver's own list of what it needs not muted by another bot's (false: one hold for the crew, as before).</summary>
        public static bool OwnLines = true;

        private static readonly Identifier CannotTreat = "cannottreatpatient".ToIdentifier(), NeedsList = "listrequiredtreatments".ToIdentifier();

        /// <summary>
        /// The crew-wide hold's key for a vanilla line: its id, with the line itself for "can't treat" (the patient's name is
        /// only in the text), and with the speaker for a caregiver's own "I need X for Y".
        /// </summary>
        internal static Identifier CrewLineKey(Character speaker, Identifier id, string message)
        {
            if (!OwnLines) { return id; }
            if (id == CannotTreat) { return $"{id.Value}|{message}".ToIdentifier(); }
            if (id.Value.StartsWith(NeedsList.Value, StringComparison.OrdinalIgnoreCase) && WorldState.IsCaregiver(speaker)) { return $"{id.Value}#{speaker.ID}".ToIdentifier(); }
            return id;
        }

        /// <summary>A vanilla line one of ours says better (by its identifier): it isn't said. Set in App/Wiring.cs.</summary>
        internal static Func<string, bool> Replaced = id => false;

        /// <summary>
        /// Character.Speak prefix: a vanilla line on the crew-wide list goes out once for everyone ("X's injuries are
        /// minor" from every bot in turn otherwise); a quiet line once per prefix and hold for the whole crew; our own
        /// lines and anything else pass.
        /// </summary>
        public static bool VanillaSpeakPrefix(Character __instance, string message, Identifier identifier)
        {
            try
            {
                if (sending || identifier.IsEmpty || string.IsNullOrEmpty(message) || !Config.IsAuthority) { return true; }
                if (__instance == null || !__instance.IsBot || !__instance.IsOnPlayerTeam || __instance.SpeechImpediment >= 100f) { return true; }
                string id = identifier.Value;
                // Whoever made the kill says what it was and how far off.
                if (Replaced(id))
                {
                    mutedQuiet++;
                    return false;
                }
                if (CrewLines.Length == 0 && QuietLines.Length == 0) { return true; }
                double now = Timing.TotalTime;
                if (CrewLines.Any(prefix => id.StartsWith(prefix.Value, StringComparison.OrdinalIgnoreCase)))
                {
                    var key = CrewLineKey(__instance, identifier, message);
                    if (crewLineSaid.TryGetValue(key, out double last) && now - last < CrewLineHold * CooldownScale)
                    {
                        mutedVanilla++;
                        return false;
                    }
                    if (crewLineSaid.Count > PruneAt) { crewLineSaid.Clear(); }
                    crewLineSaid[key] = now;
                    return true;
                }
                foreach (var (prefix, hold) in QuietLines)
                {
                    if (!id.StartsWith(prefix.Value, StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (quietSaid.TryGetValue(prefix, out double last) && now - last < hold * CooldownScale)
                    {
                        mutedQuiet++;
                        return false;
                    }
                    quietSaid[prefix] = now;
                    return true;
                }
                return true;
            }
            catch (Exception e) { ModLog.Error("Speech.VanillaSpeak", e); return true; }
        }
    }
}
