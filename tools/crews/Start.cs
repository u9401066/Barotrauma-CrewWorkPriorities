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
    ///   dirty build.dll resets.tsv reference-folder…     the other way to ask what "resets" proves from the source: every value
    ///       of the crew's state is spoiled, the modules' Reset is run, and what the proof calls set back must be at its first value.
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
            public readonly Array Now;

            public Build(string name, string file, string[] folders)
            {
                Mod = new Beside(name, folders).LoadFromAssemblyPath(Path.GetFullPath(file));
                Now = (Array)Mod.GetType("CrewWorkPriorities.Crews")?.GetField("Now", Any).GetValue(null);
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
                return state == null ? null : new Place { Owner = owner, Field = state.GetField(name, Any), In = Now.GetValue(Slot(state)) };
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
            /// <summary>The crew's object it stands in (null: static).</summary>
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
            var fresh = new Build("fresh", args[0], folders);
            var used = new Build("used", args[0], folders);
            // No campaign's file is looked for while testing; the resets write none.
            Quietly(() => used.Of("Config", "Testing").Value = true, out _);
            // The mod's own start: which modules there are, what the layers hand each other.
            Quietly(() => used.Mod.GetType("CrewWorkPriorities.Wiring").GetMethod("Connect", Any).Invoke(null, null), out string wiring);
            var spoiled = new Dictionary<string, (Place Now, Place Then, string Again)>();
            var left = new List<string>();
            foreach (var row in File.ReadLines(args[1]).Skip(1).Select(l => l.Split('\t')).Where(r => r[1] == "first"))
            {
                int dot = row[0].LastIndexOf('.');
                Place now = used.Of(row[0].Substring(0, dot), row[0].Substring(dot + 1)), then = fresh.Of(row[0].Substring(0, dot), row[0].Substring(dot + 1));
                string why = "it isn't in the build";
                // Spoiled only counts when it shows.
                if (now != null && then != null && Quietly(() => Spoil(now), out why) && Text(now.Value) != Text(then.Value)) { spoiled[row[0]] = (now, then, row[7]); }
                else { left.Add($"{row[0]}: {why?.Trim() ?? "another value doesn't show"}"); }
            }
            int ran = 0;
            var threw = new List<string>();
            foreach (var module in (IEnumerable)used.Mod.GetType("CrewWorkPriorities.Modules").GetProperty("All", Any).GetValue(null))
            {
                var reset = (Delegate)module.GetType().GetField("Reset", Any).GetValue(module);
                if (reset == null) { continue; }
                ran++;
                if (!Quietly(() => reset.DynamicInvoke(), out string why)) { threw.Add($"{module.GetType().GetField("Name", Any).GetValue(module)}: {why}"); }
            }
            int back = 0, again = 0;
            var not = new List<string>();
            foreach (var (name, (now, then, set)) in spoiled)
            {
                string a = Text(then.Value), b = Text(now.Value);
                if (a == b) { back++; }
                else if (set.Length > 0) { again++; Console.WriteLine($"set again by the resets  {name}: {set}"); }
                else { not.Add($"{name}: first {a} / after the resets {b}"); }
            }
            foreach (var l in left.Take(40)) { Console.WriteLine("couldn't be spoiled  " + l); }
            foreach (var t in threw) { Console.WriteLine("a reset threw (what it had set back until then counts)  " + t); }
            foreach (var n in not) { Console.WriteLine("not set back  " + n); }
            if (wiring != null) { Console.WriteLine("Wiring.Connect threw: " + wiring); }
            Console.WriteLine($"DIRTY spoiled={spoiled.Count} (couldn't be: {left.Count}) in a crew's objects={spoiled.Values.Count(s => s.Now.In != null)} resets run={ran} threw={threw.Count} set back={back} and set again={again} not={not.Count}");
            // A check that looked at next to nothing is no check.
            if (ran == 0 || spoiled.Count == 0 || left.Count * 50 > spoiled.Count) { Console.WriteLine("DIRTY too little of it could be asked: this shows nothing"); return 1; }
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
                for (int i = 0; i < array.Length; i++)
                {
                    if (array.GetValue(i) is ICollection list) { Fill(list); } else { array.SetValue(Other(array.GetType().GetElementType(), array.GetValue(i)), i); }
                }
            }
            else if (value != null && (place.Field.IsInitOnly || value is IEnumerable and not string)) { Fill(value); }
            else { place.Value = Other(place.Field.FieldType, value); }
        }

        /// <summary>One thing more in a list or table.</summary>
        private static void Fill(object list)
        {
            var add = list.GetType().GetMethods().Where(m => m.Name is "Add" or "Enqueue" or "Push" or "Append" && m.GetParameters().Length is 1 or 2).OrderBy(m => m.GetParameters().Length).First(m => m.Name != "Append" || m.GetParameters()[0].ParameterType == typeof(string));
            add.Invoke(list, add.GetParameters().Select(p => Other(p.ParameterType, null)).ToArray());
        }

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
