using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 玩家抓著的傷患 (2.20.4). Vanilla's first aid gives a patient up the moment a player has hold of them
    /// (AIObjectiveRescue.Act: selected by a player, abandon), and so does every bot, every second, for as long as the
    /// player holds on. In play the captain dragged a crewman in cardiac arrest back aboard, kept hold of him, and nobody
    /// did anything for the minute he had left: the medic's first aid started and gave up eleven times. For a patient who
    /// is down the bots now work alongside the player (the items, CPR); a conscious one in a player's hands is left to the
    /// player while he treats them (2.25.1: he gave something in the last 15 s and it isn't urgent, Patients.PlayerHolds). A player
    /// who only looks at the health window doesn't keep the medic off.
    /// </summary>
    internal static partial class FirstAidRules
    {
        private static readonly Dictionary<Character, double> heldSaid = new Dictionary<Character, double>();

        /// <summary>The bots treat a patient a player holds: one who is down, or (2.25.1) one he isn't treating (pure). Checked by cwp:selftest.</summary>
        internal static bool HelpsAlongside(bool heldByPlayer, bool downOrLeft, bool rescuerIsHolder) => heldByPlayer && downOrLeft && !rescuerIsHolder;

        public static void RescueHeldPrefix(AIObjectiveRescue __instance, out Character __state)
        {
            __state = null;
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return; }
                var patient = __instance.Target;
                var bot = __instance.character;
                var holder = patient?.selectedBy;
                if (bot == null || holder == null || !Config.IsManagedBot(bot)) { return; }
                bool down = patient.IsIncapacitated;
                if (patient.IsDead || !HelpsAlongside(holder.IsPlayer, down || !Patients.PlayerHolds(patient, out _), holder == bot)) { return; }
                // The field, not the property: the property would take the patient out of the player's hands.
                patient.selectedBy = null;
                __state = holder;
                if (!down) { return; }
                double now = Timing.TotalTime;
                if (heldSaid.TryGetValue(patient, out double said) && now - said < 60.0) { return; }
                if (heldSaid.Count > 64) { heldSaid.Clear(); }
                heldSaid[patient] = now;
                Log.Detail(LogArea.Medical, $"[CWP 急救] {bot.Name}：{holder.Name} 抓著 {patient.Name}（倒地）→ 照樣急救（原版看到玩家抓著就放棄）", Color.LightGreen);
                Speech.SayTo(bot, holder, Talk.Report, Topic.Medic, $"{holder.DisplayName}，你抓著沒關係，{patient.DisplayName} 我來急救；放在地上我比較好做。", $"cwpheld{patient.ID}", 60f);
            }
            catch (Exception e) { ModLog.Error("FirstAid.RescueHeld", e); }
        }

        public static void RescueHeldPostfix(AIObjectiveRescue __instance, Character __state)
        {
            try
            {
                var patient = __instance.Target;
                // Back in the player's hands for everyone else, unless the bot has taken hold itself (it lets go the vanilla way).
                if (__state != null && patient != null && patient.selectedBy == null && __state.SelectedCharacter == patient) { patient.selectedBy = __state; }
            }
            catch (Exception e) { ModLog.Error("FirstAid.RescueHeld", e); }
        }
    }
}
