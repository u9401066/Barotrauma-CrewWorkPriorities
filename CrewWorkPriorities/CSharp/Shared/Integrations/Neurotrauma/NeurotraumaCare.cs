using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Neurotrauma (workshop 3744761298) turns vanilla bots' first aid off by default (NT_disableBotAlgorithms: its
    /// prefix makes <see cref="AIObjectiveRescueAll.IsValidTarget(Character)"/> always false). With it installed no bot
    /// treated anyone, CWP's first aid included: in play the captain went untreated for a whole round with internal
    /// damage rising, and the medic stood idle. For managed bots that check is made again as vanilla makes it. Vanilla
    /// also applies the treatment for an affliction that isn't on a limb with no limb at all; Neurotrauma's item code
    /// then fails on it (an exception it catches) and the item does nothing. Such treatments go to the torso, the limb
    /// Neurotrauma's handlers expect most. Neurotrauma's own settings are left alone. A stopgap until CWP's own medic
    /// knows Neurotrauma's diagnoses and procedures.
    /// Vanilla also refuses a patient busy with its own "find safety" or its own first aid (AIObjectiveRescueAll's
    /// IsValidTargetForAI): with Neurotrauma a crewman in respiratory arrest wearing a suit runs vanilla's find safety at
    /// 100 (low on oxygen with a suit on), and one giving itself useless pills counts as treated; in play the medic was kept
    /// away from both while the man died. <see cref="FleesOnlyForBreath"/> and <see cref="SelfCareFutile"/> tell the target
    /// check (<see cref="FirstAidRules.RescueValidTargetPostfix"/>) when that refusal doesn't hold.
    /// </summary>
    internal static partial class NeurotraumaCare
    {
        internal static Module Register() => new Module("Neurotrauma 急救")
        {
            Reset = NtContract.Reset,
            // The contract check (NtContract): said once a round, from the first bot tick.
            Tick = (m, c) => NtContract.Once(),
            // 2.22.3: its settings are in the window's 相容與安全 tab.
            Sections = new[] { new SettingsSection("Neurotrauma", Settings.Load) { Tab = SettingTab.Compat, Needs = Capability.Organs } },
            Patches = p =>
            {
                p.Patch(typeof(AIObjectiveRescueAll), nameof(AIObjectiveRescueAll.IsValidTarget), typeof(NeurotraumaCare), postfix: nameof(TargetPostfix),
                    args: new[] { typeof(Character) }, priority: Patcher.Last);
                // 2.22.6 K2 (SPEC-2.22.6 §3.9): LimbPrefix is called from the merged Item.ApplyTreatment patch (Medical/Patches/TreatPatches).
            }
        };

        /// <summary>&lt;Neurotrauma&gt;: what CWP does when Neurotrauma is installed.</summary>
        internal static class Settings
        {
            /// <summary>Managed bots give first aid even when Neurotrauma turned vanilla bots' first aid off.</summary>
            public static bool Bots = true;
            /// <summary>A treatment applied with no limb goes to the torso.</summary>
            public static bool Torso = true;

            public static void Load(SectionReader r)
            {
                Bots = r.Bool("bots", true);
                Torso = r.Bool("torso", true);
            }
        }

        /// <summary>Patients the check was made again for this round (vanilla's would have said no).</summary>
        private static HashSet<Character> restored => Mine.restored;
        private static ref int limbs => ref Mine.limbs;
        private static ref bool announced => ref Mine.announced;

        public static bool Present => NtBridge.Present;

        /// <summary>NT CS XML/Afflictions/Surgical.xml applies a periodic stun to bots with an open incision.
        /// Its source is the one who opened it, even if another medic has since taken over.</summary>
        internal static bool IncisionPulse(Character patient, Character actor, Affliction effect)
        {
            if (effect == null || effect.Identifier != "stun" || effect.Strength != 1f) { return false; }
            if (!Present || patient?.IsBot != true || actor == null || patient.CharacterHealth == null) { return false; }
            foreach (var a in patient.CharacterHealth.GetAllAfflictions())
            {
                if (a.Identifier == "surgeryincision" && a.Strength > 0f && a.Source == actor) { return true; }
            }
            return false;
        }

        public static void TargetPostfix(AIObjectiveRescueAll __instance, Character target, ref bool __result)
        {
            try
            {
                if (__result || !Settings.Bots || !Config.Enabled || !Config.IsAuthority || !Present) { return; }
                var bot = __instance.character;
                if (bot == null || !Config.IsManagedBot(bot)) { return; }
                if (!AIObjectiveRescueAll.IsValidTarget(target, bot, out _, __instance.OnlyTreatAutomaticallyIfMedicOrOrdered)) { return; }
                // 2.21.0: not off the boat for the ship's watch, except for a life with a clock (Board/Roster) or a hold that
                // wears off (2.22.10.1 review r3: FirstAidRules.LifeWork).
                if (Roster.TetherBlocks(bot, target.CurrentHull, FirstAidRules.LifeWork(target))) { return; }
                __result = true;
                restored.Add(target);
                if (!announced)
                {
                    announced = true;
                    Log.Key(LogArea.Other, "[CWP] Neurotrauma 關掉了原版 bot 的急救；CWP 管理的 bot 照常急救（<Neurotrauma bots=\"false\"> 可關）", Color.LightBlue);
                }
            }
            catch (Exception e) { ModLog.Error("Neurotrauma.Target", e); }
        }

        public static void LimbPrefix(Character character, ref Limb targetLimb)
        {
            try
            {
                if (targetLimb != null || !Settings.Torso || !Config.IsAuthority || !Present || character?.AnimController == null) { return; }
                targetLimb = character.AnimController.GetLimb(LimbType.Torso) ?? character.AnimController.MainLimb;
                if (targetLimb != null) { limbs++; }
            }
            catch (Exception e) { ModLog.Error("Neurotrauma.Limb", e); }
        }

        /// <summary>Breathable here: this much oxygen in the room at least.</summary>
        private const float BreathableOxygen = 30f;
        private static Dictionary<Character, (double At, bool Futile)> futile => Mine.futile;
        /// <summary>Patients this round the medic still went to although they fled for breath, or treated themselves with nothing.</summary>
        private static HashSet<Character> breathFlights => Mine.breathFlights;
        private static HashSet<Character> futileCare => Mine.futileCare;

        /// <summary>
        /// The patient runs vanilla's "find safety" only for its own breath: Neurotrauma says its breathing is the trouble
        /// (hypoxemia, an arrest, the lungs, a pneumothorax) while the room it is in is fine (air, no fire, head out of the
        /// water, no crushing pressure). Moving elsewhere doesn't help; the medic does.
        /// </summary>
        internal static bool FleesOnlyForBreath(Character patient)
        {
            if (patient?.CurrentHull is not Hull hull || !Present) { return false; }
            bool fine = BreathOnly(Triage.VitalsOf(patient).Breath, hull.OxygenPercentage, hull.FireSources.Count > 0, hull.LethalPressure > 0f,
                patient.AnimController?.HeadInWater == true);
            if (fine) { breathFlights.Add(patient); }
            return fine;
        }

        /// <summary>The rule of <see cref="FleesOnlyForBreath"/> (pure): a breathing sign, in a room with air, no fire, no crushing water.</summary>
        internal static bool BreathOnly(bool breathSign, float roomOxygen, bool fire, bool pressure, bool headInWater) =>
            breathSign && roomOxygen >= BreathableOxygen && !fire && !pressure && !headInWater;

        /// <summary>
        /// The patient is treating itself with nothing that helps: nothing it could give itself now, carried or aboard (asked
        /// as vanilla asks, with its own filters). At most two seconds old.
        /// </summary>
        internal static bool SelfCareFutile(Character patient)
        {
            if (patient == null || !Present) { return false; }
            double now = GameClock.Now;
            if (futile.TryGetValue(patient, out var known) && now - known.At < 2.0 && now >= known.At) { return known.Futile; }
            if (futile.Count > 128) { futile.Clear(); }
            bool value = !MedicalKnowledge.CanTreat(patient, patient);
            if (value) { futileCare.Add(patient); }
            futile[patient] = (now, value);
            return value;
        }

        public static string Summary() =>
            !Present ? "Neurotrauma：沒有安裝" :
            $"Neurotrauma：已安裝｜bot 急救{(Settings.Bots ? $"由 CWP 打開（本回合 {restored.Count} 個傷患）" : "照 Neurotrauma 的設定")}｜補上軀幹 {limbs} 次" +
            $"｜只為呼吸找安全處仍可急救 {breathFlights.Count} 人、自救沒東西可用仍可急救 {futileCare.Count} 人";
    }
}
