using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Action reports come from the hands that did the work. An assignment or a treatment attempt is not evidence.</summary>
    internal static partial class MedBrief
    {
        private static bool ReportAction(Character bot, Character patient) =>
            Config.Enabled && Config.IsAuthority && Settings.Enabled && Settings.Actions && Speech.Enabled &&
            bot != null && patient != null && bot != patient && !patient.Removed && Config.IsManagedBot(bot);

        /// <summary>Per actor, recipient and action. Two helpers can report the same task without silencing each other.</summary>
        private static void SayAction(Character bot, Character patient, string action, string text)
        {
            string key = $"cwpcare{bot.ID}:{patient.ID}:{action}";
            Speech.Say(bot, Talk.Report, Topic.Medic, text, key, key, default, 30f);
        }

        /// <summary>One invocation of Item.ApplyTreatment. No references live beyond the postfix.</summary>
        internal readonly struct Treatment
        {
            private readonly Item item;
            private readonly float condition;
            private readonly NeurotraumaCare.Ventilation air;

            internal Treatment(Item used, Character bot, Character patient)
            {
                this = default;
                if (!ReportAction(bot, patient) || used?.Prefab == null || used.Removed || patient.IsDead ||
                    Entity.Spawner?.IsInRemoveQueue(used) == true || DoseLog.OwnUse != 0 || Surgery.OperatedBy(patient, bot)) { return; }
                item = used;
                condition = used.Condition;
                air = new NeurotraumaCare.Ventilation(used, patient);
            }

            internal void After(Character bot, Character patient)
            {
                if (item == null || !ReportAction(bot, patient)) { return; }
                if (air.IsBag)
                {
                    if (air.Supplied(patient))
                    {
                        SayAction(bot, patient, "air", CrewWorkPriorities.Lines.Get("care.air", "我用甦醒球幫[patient]供氧了。", ("patient", patient.DisplayName)));
                    }
                    return;
                }
                if (item.Removed || item.Condition < condition || Entity.Spawner?.IsInRemoveQueue(item) == true)
                {
                    Used(bot, patient, item.Prefab.Name.Value, item.Prefab.Identifier.Value);
                }
            }
        }

        /// <summary>Say which item was used. Even a consumed dose can fail or take time to act.</summary>
        internal static void Used(Character bot, Character patient, string name, string id)
        {
            if (ReportAction(bot, patient))
            {
                SayAction(bot, patient, $"use:{id}", CrewWorkPriorities.Lines.Get("care.used", "我已對[patient]使用[item]。",
                    ("patient", patient.DisplayName), ("item", name)));
            }
        }

        /// <summary>Both the game and CWP can start CPR. Announce it only on seeing the actual animation with the patient held.</summary>
        internal static void Compressing(Character bot, Character patient)
        {
            if (ReportAction(bot, patient))
            {
                SayAction(bot, patient, "cpr", CrewWorkPriorities.Lines.Get("care.cpr", "我正在替[patient]做心肺復甦！", ("patient", patient.DisplayName)));
            }
        }

        /// <summary>The recipient is often the medic. Say who received it, never who was given a dose.</summary>
        internal static void HandedOver(Character bot, Character recipient, Item item)
        {
            if (ReportAction(bot, recipient) && item?.Prefab != null)
            {
                SayAction(bot, recipient, $"give:{item.Prefab.Identifier}", CrewWorkPriorities.Lines.Get("care.delivered", "我把[item]交給[patient]了。",
                    ("patient", recipient.DisplayName), ("item", item.Prefab.Name.Value)));
            }
        }

        /// <summary>A real change of location, with the carrier still holding the patient.</summary>
        internal static void Brought(Character bot, Character patient)
        {
            if (ReportAction(bot, patient) && patient.CurrentHull is Hull room)
            {
                SayAction(bot, patient, $"room:{room.ID}", CrewWorkPriorities.Lines.Get("care.moved", "我已把[patient]送到[room]。",
                    ("patient", patient.DisplayName), ("room", Storage.HullName(room))));
            }
        }
    }
}
