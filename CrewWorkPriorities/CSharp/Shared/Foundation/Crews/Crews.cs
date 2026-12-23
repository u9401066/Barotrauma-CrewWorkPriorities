using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crews' states: an object per class and crew, found by the class's slot. <see cref="Now"/> is the crew the mod acts
    /// for. The first objects are made while the mod loads (Wiring.Connect is the first to ask). A CrewState lives for a round:
    /// <see cref="NewRound"/> makes every one anew, so no class sets its own fields back. A SessionState lives until the mod is
    /// unloaded. The slots are looked at here, once: two classes with the same slot stop the mod from loading, so the unchecked
    /// cast in each class's Mine and Lasting is never wrong.
    /// A state that can't be made (LuaCs compiles against its own copy of the game, and a type of it may be gone in the installed
    /// one) is said in red with the bindings and left out: only its own class fails when it is used, as one feature always did.
    /// </summary>
    internal static class Crews
    {
        private static readonly Type[] kinds = Find();

        /// <summary>The names a state class can have: they say how long it lives, and the tools go by them too.</summary>
        private const string ForRound = "CrewState", ForSession = "SessionState";

        /// <summary>The states of the crew the mod acts for. Only <see cref="NewRound"/> replaces them, all at once.</summary>
        internal static ModuleState[] Now = Make();

        /// <summary>A new crew's states, all at their first values.</summary>
        internal static ModuleState[] Make()
        {
            var made = new ModuleState[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) { made[i] = One(kinds[i]); }
            return made;
        }

        /// <summary>
        /// A round starts: the crew gets a new object of every CrewState, and keeps its SessionStates. Only Modules.NewRound calls
        /// it, in LuaCs's "roundStart", between the modules' Release and their Begin.
        /// <para>Who sees which object: everything before that moment acts on the old ones. That is the round's end (RoundClose, the
        /// report, the writes that wait for the campaign's save), the lobby and the map between two rounds, and the patches that run
        /// while vanilla makes the new round, because "roundStart" comes after the level, the subs, the crew and what they carry. So
        /// what a patch notes while the crew is dressed is forgotten here, as it always was; what must survive that stands in a
        /// SessionState (CarryLedger.entries).</para>
        /// <para>No end is needed: a round that crashed, was left in the middle or was loaded again left its objects as they were, and
        /// they go here all the same. A mod that LuaCs loads again is another assembly, with crews of its own.</para>
        /// <para>Whoever still holds an old object talks to nobody. Leases, handlers on vanilla's characters and fabricators and the
        /// spread jobs have let go by now (Modules.LetGo); the board's queue went with its state. A lambda that asks a field asks the
        /// new object. So nothing that outlives the round may keep a list, table or object of a CrewState (inspect's CWP134), and no
        /// iterator a local of one.</para>
        /// <para>A first value may ask the clock, the settings and the world: it is worked out now, at every round's start. It never
        /// asks a crew's state, not even its own class's: <see cref="Now"/> is still the old round's here. While the mod loads it is
        /// null, so such a first value is said in red at the first load already.</para>
        /// </summary>
        internal static void NewRound()
        {
            var made = new ModuleState[kinds.Length];
            bool missing = false;
            for (int i = 0; i < kinds.Length; i++)
            {
                made[i] = kinds[i]?.Name == ForRound ? One(kinds[i]) : Now[i];
                missing |= made[i] == null && Now[i] != null;
            }
            // One assignment: nobody ever finds half of the round new.
            Now = made;
            if (missing) { Bindings.SayFailures(); }
        }

        /// <summary>One state with its first values (null: it can't be made, or no class has this slot).</summary>
        private static ModuleState One(Type kind)
        {
            if (kind == null) { return null; }
            try { return (ModuleState)Activator.CreateInstance(kind, nonPublic: true); }
            catch (Exception e) { Missing(kind.DeclaringType.Name, e.GetBaseException()); }
            return null;
        }

        private static Type[] Find()
        {
            var found = new List<Type>();
            foreach (var type in Types())
            {
                if (type.IsAbstract || !typeof(ModuleState).IsAssignableFrom(type)) { continue; }
                if (type.Name is not (ForRound or ForSession)) { throw new InvalidOperationException($"[CWP] {type.FullName} is neither a {ForRound} nor a {ForSession}"); }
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
