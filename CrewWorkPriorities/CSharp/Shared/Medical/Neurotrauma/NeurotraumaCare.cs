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
    /// </summary>
    internal static class NeurotraumaCare
    {
        internal static Module Register() => new Module("Neurotrauma 急救")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Neurotrauma", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(AIObjectiveRescueAll), nameof(AIObjectiveRescueAll.IsValidTarget), typeof(NeurotraumaCare), postfix: nameof(TargetPostfix),
                    args: new[] { typeof(Character) }, priority: Patcher.Last);
                p.Patch(typeof(Item), nameof(Item.ApplyTreatment), typeof(NeurotraumaCare), prefix: nameof(LimbPrefix),
                    args: new[] { typeof(Character), typeof(Character), typeof(Limb) }, priority: Patcher.First);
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
        private static readonly HashSet<Character> restored = new HashSet<Character>();
        private static int limbs;
        private static bool announced;

        public static bool Present => NtBridge.Present;

        public static void Reset()
        {
            restored.Clear();
            limbs = 0;
            announced = false;
        }

        public static void TargetPostfix(AIObjectiveRescueAll __instance, Character target, ref bool __result)
        {
            try
            {
                if (__result || !Settings.Bots || !Config.Enabled || !Config.IsAuthority || !Present) { return; }
                var bot = __instance.character;
                if (bot == null || !Config.IsManagedBot(bot)) { return; }
                if (!AIObjectiveRescueAll.IsValidTarget(target, bot, out _, __instance.OnlyTreatAutomaticallyIfMedicOrOrdered)) { return; }
                __result = true;
                restored.Add(target);
                if (!announced)
                {
                    announced = true;
                    DebugConsole.NewMessage("[CWP] Neurotrauma 關掉了原版 bot 的急救；CWP 管理的 bot 照常急救（<Neurotrauma bots=\"false\"> 可關）", Color.LightBlue);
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

        public static string Summary() =>
            !Present ? "Neurotrauma：沒有安裝" :
            $"Neurotrauma：已安裝｜bot 急救{(Settings.Bots ? $"由 CWP 打開（本回合 {restored.Count} 個傷患）" : "照 Neurotrauma 的設定")}｜補上軀幹 {limbs} 次";
    }
}
