using System;
using System.Collections.Generic;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crews' states: an object per class and crew, found by the class's slot. <see cref="Now"/> is the crew the mod acts
    /// for. With one crew it is set once and never changes, so every module works as it did with static fields.
    /// The slots are looked at once, here: two classes with the same slot, or a state that can't be made, stop the mod from
    /// loading, so the unchecked cast in each class's Mine and Lasting is never wrong.
    /// </summary>
    internal static class Crews
    {
        private static readonly Type[] kinds = Find();

        /// <summary>The states of the crew the mod acts for.</summary>
        internal static ModuleState[] Now = Make();

        /// <summary>A new crew's states, all as at the start of the first round.</summary>
        internal static ModuleState[] Make()
        {
            var made = new ModuleState[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) { if (kinds[i] != null) { made[i] = (ModuleState)Activator.CreateInstance(kinds[i], nonPublic: true); } }
            return made;
        }

        private static Type[] Find()
        {
            var found = new List<Type>();
            foreach (var type in typeof(Crews).Assembly.GetTypes())
            {
                if (type.IsAbstract || !typeof(ModuleState).IsAssignableFrom(type)) { continue; }
                int slot = (int)type.GetField("Slot", BindingFlags.Public | BindingFlags.Static).GetRawConstantValue();
                while (found.Count <= slot) { found.Add(null); }
                if (found[slot] != null) { throw new InvalidOperationException($"[CWP] {type.FullName} and {found[slot].FullName} have the same crew slot {slot}"); }
                found[slot] = type;
            }
            return found.ToArray();
        }
    }
}
