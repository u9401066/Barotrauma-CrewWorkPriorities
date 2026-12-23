using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace CwpCrews
{
    /// <summary>
    /// Loads builds beside the game's own assemblies (nothing of the game is started; it needs the .NET the game brings, so
    /// inspect.ps1 runs these two with "--roll-forward LatestMajor") and looks at the state itself:
    ///   start old.dll converted.dll reference-folder…    every field's first value in the old build beside the new one's, whether it
    ///       is a static field or stands in a crew's object, in either; a second crew is made too, and must share no list, table or
    ///       object with the first but the few that never change (Harmless).
    ///   dirty build.dll rounds.tsv reference-folder…     asks the build what "rounds" says from the source: every value of the crew's
    ///       state is spoiled, Modules.NewRound is run, as LuaCs's "roundStart" does, and then every field of a CrewState must be a
    ///       fresh object's, and not the old one's list or table, and every field of a SessionState what it was; but for those the
    ///       modules' own steps change, which are named.
    /// </summary>
    internal static class Start
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>First values that every crew may share, with the reason; an array without a place in it needs none.</summary>
        private static readonly Dictionary<string, string> Harmless = new Dictionary<string, string>
        {
            ["HullChart.graph"] = "HullGraph.Empty: the chart of no rooms, which has nothing to work out later; a new chart is a new object",
        };

        /// <summary>One loaded build, and the first crew's objects in it (null: nothing is converted there).</summary>
        private sealed class Build
        {
            public readonly Assembly Mod;

            public Build(string name, string file, string[] folders)
            {
                Mod = new Beside(name, folders).LoadFromAssemblyPath(Path.GetFullPath(file));
                // The mod's log goes into the player's own folder, and a new file there pushes out the oldest of the ten that are kept: off
                // before its first line.
                object log = Mod.GetType("CrewWorkPriorities.Fixes").GetField("LogFile", Any).GetValue(null);
                log.GetType().GetField("Value", Any).SetValue(log, false);
            }

            /// <summary>The crew's objects, asked anew each time: a new round exchanges them.</summary>
            public Array Now
            {
                get => (Array)Mod.GetType("CrewWorkPriorities.Crews")?.GetField("Now", Any).GetValue(null);
                set => Mod.GetType("CrewWorkPriorities.Crews").GetField("Now", Any).SetValue(null, value);
            }

            /// <summary>Runs one of the mod's own static methods; null, or why it threw.</summary>
            public string Run(string type, string method)
            {
                Quietly(() => Mod.GetType("CrewWorkPriorities." + type).GetMethod(method, Any).Invoke(null, null), out string why);
                return why;
            }

            /// <summary>Every field of the mod's classes that has a value when the mod is loaded: the static ones, and a crew's.</summary>
            public IEnumerable<Place> Places()
            {
                foreach (var type in Mod.GetTypes().Where(t => t.Name[0] != '<' && !t.ContainsGenericParameters && !t.IsEnum && t.FullName.StartsWith("CrewWorkPriorities.") && t.FullName != "CrewWorkPriorities.Crews"))
                {
                    bool state = IsState(type);
                    if (state) { foreach (var f in type.GetFields(Any).Where(f => !f.IsStatic)) { yield return Of(type.DeclaringType, f.Name); } }
                    else { foreach (var f in type.GetFields(Any).Where(f => f.IsStatic && !f.IsLiteral && (f.Name[0] != '<' || f.Name.EndsWith("k__BackingField")))) { yield return new Place { Owner = type, Field = f }; } }
                }
            }

            /// <summary>The field a class keeps under this name, wherever it stands; null: nowhere.</summary>
            public Place Of(Type owner, string name)
            {
                if (owner == null) { return null; }
                if ((owner.GetField(name, Any) ?? owner.GetField($"<{name}>k__BackingField", Any)) is { IsStatic: true } field) { return new Place { Owner = owner, Field = field }; }
                var state = owner.GetNestedTypes(Any).FirstOrDefault(t => IsState(t) && t.GetField(name, Any) != null);
                return state == null ? null : new Place { Owner = owner, Field = state.GetField(name, Any), In = Now.GetValue(Slot(state)), State = state.Name };
            }

            public Place Of(string type, string name) => Of(Mod.GetType("CrewWorkPriorities." + type.Replace('.', '+')), name);

            private static bool IsState(Type t) => t.Name is "CrewState" or "SessionState" && t.BaseType?.Name == "ModuleState" && t.DeclaringType != null;
            public static int Slot(Type state) => (int)state.GetField("Slot", Any).GetRawConstantValue();
        }

        /// <summary>One field, static or in a crew's object.</summary>
        private sealed class Place
        {
            public Type Owner;
            public FieldInfo Field;
            /// <summary>"CrewState", "SessionState", or null: a static field.</summary>
            public string State;
            /// <summary>The crew's object it stands in (null: static, or the object couldn't be made).</summary>
            public object In;
            public string Name => Field.Name[0] == '<' ? Field.Name.Substring(1, Field.Name.IndexOf('>') - 1) : Field.Name;
            public string Key => Owner.FullName.Substring("CrewWorkPriorities.".Length).Replace('+', '.') + "." + Name;
            public object Value { get => Field.GetValue(In); set => Field.SetValue(In, value); }
        }

        public static int Run(string[] args)
        {
            var old = new Build("old", args[0], args.Skip(2).ToArray());
            var now = new Build("now", args[1], args.Skip(2).ToArray());
            var second = (Array)now.Mod.GetType("CrewWorkPriorities.Crews")?.GetMethod("Make", Any).Invoke(null, null);
            int same = 0, crews = 0, shared = 0, harmless = 0, unread = 0, differ = 0, own = 0;
            var asked = new HashSet<string>();
            foreach (var place in now.Places())
            {
                asked.Add(place.Key);
                var then = old.Of(old.Mod.GetType(place.Owner.FullName), place.Name);
                if (then == null) { differ++; Console.WriteLine($"new {place.Key}"); continue; }
                object a, b;
                try { b = place.Value; a = then.Value; }
                catch (Exception e) { while (e.InnerException != null) { e = e.InnerException; } if (place.In == null && then.In == null) { own++; } else { unread++; Console.WriteLine($"unread {place.Key}: {e.GetType().Name} {e.Message}"); } continue; }
                if (Text(a) == Text(b)) { same++; if (place.In != null) { crews++; } } else { differ++; Console.WriteLine($"differs {place.Key}: {Text(a)} / {Text(b)}"); }
                if (place.In == null || b == null || b is string || b is Delegate || b is Type || b is MemberInfo || place.Field.FieldType.IsValueType || !ReferenceEquals(b, place.Field.GetValue(second.GetValue(Build.Slot(place.In.GetType()))))) { continue; }
                if (b is Array { Length: 0 } || Harmless.ContainsKey(place.Key)) { harmless++; continue; }
                shared++;
                Console.WriteLine($"shared by two crews {place.Key}: {b.GetType().Name}");
            }
            foreach (var place in old.Places().Where(p => !asked.Contains(p.Key))) { differ++; Console.WriteLine($"gone {place.Key}"); }
            Console.WriteLine($"START same first value={same} (a crew's: {crews}) differ={differ} unread={unread} (static in both builds: {own}) shared by two crews={shared} (and {harmless} that never change)");
            return differ + unread + shared == 0 && same > 0 ? 0 : 1;
        }

        public static int Dirty(string[] args)
        {
            var folders = args.Skip(2).ToArray();
            Build fresh = new Build("fresh", args[0], folders), used = new Build("used", args[0], folders);
            foreach (var build in new[] { fresh, used })
            {
                // No campaign's file is looked for while testing, and not the player's route book either; a round's start writes none.
                build.Of("Config", "Testing").Value = true;
                build.Of("SelfRescue.Settings", "Routes").Value = false;
                // The mod's own start: which modules there are, what the layers hand each other.
                if (build.Run("Wiring", "Connect") is string wiring) { Console.WriteLine("Wiring.Connect threw: " + wiring); }
            }
            // Made as while the mod loads, when there is no crew yet: a first value that asks for one can't be worked out.
            fresh.Now = null;
            fresh.Now = (Array)fresh.Mod.GetType("CrewWorkPriorities.Crews").GetMethod("Make", Any).Invoke(null, null);

            var steps = File.ReadLines(args[1]).Skip(1).Select(l => l.Split('\t')).ToDictionary(r => r[0], r => (After: r[2], By: r[5], What: r[6]));
            var before = new Dictionary<string, (Place At, object Was, string Text)>();
            var left = new List<string>();
            var not = new List<string>();
            int spoiled = 0;
            foreach (var place in used.Places().Where(p => p.State != null).ToList())
            {
                var first = fresh.Of(fresh.Mod.GetType(place.Owner.FullName), place.Name);
                if (place.In == null || first.In == null) { not.Add($"{place.Key}: its {place.State} can't be made while there is no crew"); continue; }
                if (!steps.TryGetValue(place.Key, out var step)) { left.Add($"{place.Key}: not in the table"); continue; }
                // What the steps work on is left as it is: they could do nothing with what isn't one of its kind.
                string why = null;
                if (step.After != "changed" && Quietly(() => Spoil(place), out why) && Text(place.Value) != Text(first.Value)) { spoiled++; }
                else if (step.After != "changed") { left.Add($"{place.Key}: {why?.Trim() ?? "another value doesn't show"}"); }
                before[place.Key] = (place, place.Value, Text(place.Value));
            }
            string start = used.Run("Modules", "NewRound");

            int made = 0, begun = 0, kept = 0, changed = 0;
            foreach (var (key, (old, was, text)) in before)
            {
                Place now = used.Of(used.Mod.GetType(old.Owner.FullName), old.Name), first = fresh.Of(fresh.Mod.GetType(old.Owner.FullName), old.Name);
                string a = Text(now.Value), step = steps[key].After;
                bool same = ReferenceEquals(was, now.Value) && was != null && was is not string && !old.Field.FieldType.IsValueType && was is not Array { Length: 0 };
                if (old.State == "CrewState")
                {
                    if (ReferenceEquals(old.In, now.In) || same && !Harmless.ContainsKey(key)) { not.Add($"{key}: still the last round's object"); }
                    else if (a == Text(first.Value)) { made++; }
                    else if (step == "begun") { begun++; Console.WriteLine($"put in by a Begin  {key}: {steps[key].What} ({steps[key].By})"); }
                    else { not.Add($"{key}: first {Text(first.Value)} / when the round has started {a}"); }
                }
                else if (!ReferenceEquals(old.In, now.In)) { not.Add($"{key}: the session's object was exchanged"); }
                else if (a == text && (same || was == null || old.Field.FieldType.IsValueType || was is string or Array)) { kept++; }
                else if (step == "changed") { changed++; Console.WriteLine($"changed by a step  {key}: {steps[key].What} ({steps[key].By})"); }
                else { not.Add($"{key}: was {text} / when the round has started {a}"); }
            }
            var threw = new List<string>();
            foreach (var module in (IEnumerable)used.Mod.GetType("CrewWorkPriorities.Modules").GetProperty("All", Any).GetValue(null))
            {
                object Of(string field) => module.GetType().GetField(field, Any).GetValue(module);
                if ((int)Of("Errors") > 0) { threw.Add($"{Of("Name")}: {Of("LastError")}"); }
            }
            foreach (var l in left.Take(40)) { Console.WriteLine("couldn't be spoiled  " + l); }
            foreach (var t in threw) { Console.WriteLine("a step threw (outside the game, on spoiled values)  " + t); }
            foreach (var n in not) { Console.WriteLine("not as a new round has it  " + n); }
            if (start != null) { Console.WriteLine("Modules.NewRound threw: " + start); }
            Console.WriteLine($"DIRTY spoiled={spoiled} (couldn't be: {left.Count}) new={made} begun={begun} session kept={kept} changed={changed} steps threw={threw.Count} not={not.Count}");
            // A check that looked at next to nothing is no check.
            if (start != null || made == 0 || kept == 0 || left.Count * 50 > spoiled) { Console.WriteLine("DIRTY too little of it could be asked: this shows nothing"); return 1; }
            return not.Count == 0 ? 0 : 1;
        }

        private static bool Quietly(Action act, out string why)
        {
            why = null;
            try { act(); return true; }
            catch (Exception e)
            {
                while (e.InnerException != null) { e = e.InnerException; }
                why = $"{e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("CrewWorkPriorities"))?.Trim()}";
                return false;
            }
        }

        /// <summary>Puts another value into the field, or something into its list or table.</summary>
        private static void Spoil(Place place)
        {
            object value = place.Value;
            if (value is Array array)
            {
                if (array.Length == 0) { throw new InvalidOperationException("an empty array"); }
                if (array.Rank > 1) { array.SetValue(Other(array.GetType().GetElementType(), array.GetValue(new int[array.Rank])), new int[array.Rank]); return; }
                for (int i = 0; i < array.Length; i++)
                {
                    if (array.GetValue(i) is ICollection list) { Fill(list); } else { array.SetValue(Other(array.GetType().GetElementType(), array.GetValue(i)), i); }
                }
            }
            else if (value != null && (place.Field.IsInitOnly || value is IEnumerable and not string)) { Fill(value); }
            else { place.Value = Other(place.Field.FieldType, value); }
        }

        /// <summary>One thing more in a list or table; an object of the mod's own gets another number, or its first list one thing more.</summary>
        private static void Fill(object list)
        {
            var add = list.GetType().GetMethods().Where(m => m.Name is "Add" or "Enqueue" or "Push" or "Append" or "AddLast" && m.GetParameters().Length is 1 or 2 && !m.GetParameters()[0].ParameterType.Name.StartsWith("LinkedListNode"))
                .OrderBy(m => m.GetParameters().Length).FirstOrDefault(m => m.Name != "Append" || m.GetParameters()[0].ParameterType == typeof(string));
            if (add != null && list is IEnumerable or System.Text.StringBuilder) { add.Invoke(list, add.GetParameters().Select(p => Other(p.ParameterType, null)).ToArray()); return; }
            var fields = list.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fields.FirstOrDefault(f => f.FieldType.IsPrimitive) is FieldInfo number) { number.SetValue(list, Other(number.FieldType, number.GetValue(list))); }
            else { Fill(fields.First(f => typeof(IEnumerable).IsAssignableFrom(f.FieldType) && f.FieldType != typeof(string)).GetValue(list)); }
        }

        /// <summary>What was made to spoil with: a weak table would lose it whenever the memory is cleaned up.</summary>
        private static readonly List<object> held = new List<object>();

        /// <summary>A value that isn't the one given.</summary>
        private static object Other(Type type, object than)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string)) { return "spoiled"; }
            if (type == typeof(bool)) { return !(than as bool? ?? false); }
            if (type.IsEnum) { return Enum.ToObject(type, System.Convert.ToInt64(than ?? 0) == 1 ? 2 : 1); }
            if (type.IsPrimitive) { return System.Convert.ChangeType(than is not null && System.Convert.ToDouble(than) == 77 ? 78 : 77, type); }
            if (type.IsArray) { return Array.CreateInstance(type.GetElementType(), 77); }
            // Of a kind there are none of (an objective, "whatever has a machine"), one that there are.
            if (type.IsAbstract && type.Assembly.GetTypes().FirstOrDefault(t => !t.IsAbstract && !t.ContainsGenericParameters && type.IsAssignableFrom(t)) is Type one) { type = one; }
            if (typeof(Delegate).IsAssignableFrom(type) || type.IsAbstract) { throw new InvalidOperationException($"no {type.Name} can be made"); }
            var made = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            held.Add(made);
            if (type.IsValueType)
            {
                foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => f.FieldType.IsPrimitive).Take(1)) { f.SetValue(made, Other(f.FieldType, f.GetValue(made))); }
            }
            return made;
        }

        /// <summary>Each build with its own copy of the game's assemblies; the framework's only where the game brings a newer one.</summary>
        private sealed class Beside : AssemblyLoadContext
        {
            private readonly string[] folders;
            public Beside(string name, string[] folders) : base(name) { this.folders = folders; }
            protected override Assembly Load(AssemblyName name)
            {
                foreach (var p in folders.Select(d => Path.GetFullPath(Path.Combine(d, name.Name + ".dll"))).Where(File.Exists))
                {
                    if (AssemblyName.GetAssemblyName(p).Version < name.Version) { continue; }
                    if (name.Name.StartsWith("System.") && name.Version.Major < 9 || name.Name is "System" or "mscorlib" or "netstandard") { return null; }
                    return LoadFromAssemblyPath(p);
                }
                return null;
            }
        }

        /// <summary>A value in words: plain ones as they are, lists and tables by type, comparer and entries, objects by their fields.</summary>
        private static string Text(object o, int depth = 0)
        {
            if (o == null) { return "null"; }
            var type = o.GetType();
            if (type.IsPrimitive || o is string || o is decimal || type.IsEnum) { return $"{type.Name} {o}"; }
            if (o is System.Text.StringBuilder text) { return "StringBuilder " + text; }
            if (o is MemberInfo or Assembly or System.Text.RegularExpressions.Regex) { return $"{type.Name} {(o as MemberInfo)?.DeclaringType} {o} {(o as System.Text.RegularExpressions.Regex)?.Options}"; }
            if (o is Delegate d) { return "delegate " + (d.Method.Name[0] == '<' ? "lambda" : d.Method.Name); }
            string comparer = type.GetProperty("Comparer")?.GetValue(o)?.GetType().Name ?? "";
            if (o is IEnumerable list && depth < 4)
            {
                var parts = new List<string>();
                // A list made without its constructor (Other) can't be gone through: that is not its first value either.
                if (!Quietly(() => { foreach (var x in list) { parts.Add(Text(x, depth + 1)); if (parts.Count > 200) { break; } } }, out _)) { parts.Add("can't be gone through"); }
                // A table filled by several classes has them in the order they were first used in.
                if (comparer.Length > 0) { parts.Sort(StringComparer.Ordinal); }
                return $"{type.Name} {comparer} [{string.Join(", ", parts)}]";
            }
            if (depth >= 3) { return type.Name; }
            return $"{type.Name} {{{string.Join(", ", type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(f => f.Name + "=" + Text(f.GetValue(o), depth + 1)))}}}";
        }
    }
}
