using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crews' states: an object per class and crew, found by the class's slot. <see cref="Now"/> is the crew the mod acts
    /// for. With one crew it is set once, while the mod loads (Wiring.Connect is the first to ask), and never changes, so every
    /// module works as it did with static fields. The slots are looked at here, once: two classes with the same slot stop the mod
    /// from loading, so the unchecked cast in each class's Mine and Lasting is never wrong.
    /// A state that can't be made (LuaCs compiles against its own copy of the game, and a type of it may be gone in the installed
    /// one) is said in red with the bindings and left out: only its own class fails when it is used, as one feature always did.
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
            for (int i = 0; i < kinds.Length; i++)
            {
                if (kinds[i] == null) { continue; }
                try { made[i] = (ModuleState)Activator.CreateInstance(kinds[i], nonPublic: true); }
                catch (Exception e) { Missing(kinds[i].DeclaringType.Name, e.GetBaseException()); }
            }
            return made;
        }

        private static Type[] Find()
        {
            var found = new List<Type>();
            foreach (var type in Types())
            {
                if (type.IsAbstract || !typeof(ModuleState).IsAssignableFrom(type)) { continue; }
                int slot = (int)type.GetField("Slot", BindingFlags.Public | BindingFlags.Static).GetRawConstantValue();
                while (found.Count <= slot) { found.Add(null); }
                if (found[slot] != null) { throw new InvalidOperationException($"[CWP] {type.FullName} and {found[slot].FullName} have the same crew slot {slot}"); }
                found[slot] = type;
            }
            return found.ToArray();
        }

        /// <summary>The mod's types, those that can be loaded.</summary>
        private static IEnumerable<Type> Types()
        {
            try { return typeof(Crews).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e)
            {
                foreach (var why in e.LoaderExceptions.Where(x => x != null).GroupBy(x => x.Message)) { Missing((why.First() as TypeLoadException)?.TypeName ?? "CWP", why.First()); }
                return e.Types.Where(t => t != null);
            }
        }

        private static void Missing(string what, Exception why) =>
            Bindings.Record($"Crews.{what}", BindingKind.Reflection, what, false, $"（{why.Message}）→ 停用：用到它的功能", $"crews|{what}");
    }
}
