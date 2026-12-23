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
    ///   start old.dll converted.dll reference-folder…    every moved field's first value, the old static field's beside the new
    ///       object's; a second crew is made too, and must share no list, table or object with the first.
    ///   dirty build.dll resets.tsv reference-folder…     the other way to ask what "resets" proves from the source: every value
    ///       of the crew's state is spoiled, the modules' Reset is run, and what the proof calls set back must be at its first value.
    /// </summary>
    internal static class Start
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        public static int Run(string[] args)
        {
            var old = new Beside("old", args.Skip(2).ToArray()).LoadFromAssemblyPath(Path.GetFullPath(args[0]));
            var now = new Beside("now", args.Skip(2).ToArray()).LoadFromAssemblyPath(Path.GetFullPath(args[1]));
            var crews = now.GetType("CrewWorkPriorities.Crews");
            var first = (Array)crews.GetField("Now", Any).GetValue(null);
            var second = (Array)crews.GetMethod("Make", Any).Invoke(null, null);
            // The old build may have been converted in part before: then its value is in an object too.
            var earlier = (Array)old.GetType("CrewWorkPriorities.Crews")?.GetField("Now", Any).GetValue(null);
            object Then(Type owner, string name)
            {
                if (Static(owner, name) is FieldInfo field) { return field.GetValue(null); }
                var kept = owner.GetNestedTypes(Any).Where(t => t.Name is "CrewState" or "SessionState").First(t => t.GetField(name, Any) != null);
                return kept.GetField(name, Any).GetValue(earlier.GetValue((int)kept.GetField("Slot", Any).GetRawConstantValue()));
            }
            int same = 0, shared = 0, unread = 0, differ = 0;
            for (int i = 0; i < first.Length; i++)
            {
                var state = first.GetValue(i);
                if (state == null) { continue; }
                var owner = old.GetType(state.GetType().DeclaringType.FullName);
                foreach (var f in state.GetType().GetFields(Any).Where(f => !f.IsLiteral))
                {
                    object a, b = f.GetValue(state), c = f.GetValue(second.GetValue(i));
                    try { a = Then(owner, f.Name); }
                    catch (Exception e) { unread++; Console.WriteLine($"unread {owner.Name}.{f.Name}: {(e.InnerException ?? e).GetType().Name} {(e.InnerException ?? e).Message}"); continue; }
                    if (Text(a) == Text(b)) { same++; } else { differ++; Console.WriteLine($"differs {owner.Name}.{f.Name}: {Text(a)} / {Text(b)}"); }
                    if (b != null && b is not string && !f.FieldType.IsValueType && ReferenceEquals(b, c)) { shared++; Console.WriteLine($"shared by two crews {owner.Name}.{f.Name}: {b.GetType().Name}"); }
                }
            }
            Console.WriteLine($"START states={first.Length} same first value={same} differ={differ} unread={unread} shared by two crews={shared}");
            return differ == 0 ? 0 : 1;
        }

        private static FieldInfo Static(Type owner, string name) => owner.GetField(name, Any) ?? owner.GetField($"<{name}>k__BackingField", Any);

        public static int Dirty(string[] args)
        {
            var folders = args.Skip(2).ToArray();
            var fresh = new Beside("fresh", folders).LoadFromAssemblyPath(Path.GetFullPath(args[0]));
            var used = new Beside("used", folders).LoadFromAssemblyPath(Path.GetFullPath(args[0]));
            // No campaign's file is looked for while testing; the resets write none.
            Quietly(() => Static(used.GetType("CrewWorkPriorities.Config"), "Testing").SetValue(null, true), out _);
            // The mod's own start: which modules there are, what the layers hand each other.
            Quietly(() => used.GetType("CrewWorkPriorities.Wiring").GetMethod("Connect", Any).Invoke(null, null), out string wiring);
            var spoiled = new Dictionary<string, (FieldInfo Now, FieldInfo Then, string Again)>();
            int kept = 0;
            foreach (var row in File.ReadLines(args[1]).Skip(1).Select(l => l.Split('\t')).Where(r => r[1] == "first"))
            {
                int dot = row[0].LastIndexOf('.');
                string type = "CrewWorkPriorities." + row[0].Substring(0, dot).Replace('.', '+');
                var now = Static(used.GetType(type), row[0].Substring(dot + 1));
                if (now != null && Quietly(() => Spoil(now), out _)) { spoiled[row[0]] = (now, Static(fresh.GetType(type), row[0].Substring(dot + 1)), row[7]); } else { kept++; }
            }
            int ran = 0;
            var threw = new List<string>();
            foreach (var module in (IEnumerable)used.GetType("CrewWorkPriorities.Modules").GetProperty("All", Any).GetValue(null))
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
                string a = Text(then.GetValue(null)), b = Text(now.GetValue(null));
                if (a == b) { back++; }
                else if (set.Length > 0) { again++; Console.WriteLine($"set again by the resets  {name}: {set}"); }
                else { not.Add($"{name}: first {a} / after the resets {b}"); }
            }
            foreach (var t in threw) { Console.WriteLine("a reset threw (what it had set back until then counts)  " + t); }
            foreach (var n in not) { Console.WriteLine("not set back  " + n); }
            if (wiring != null) { Console.WriteLine("Wiring.Connect threw: " + wiring); }
            Console.WriteLine($"DIRTY spoiled={spoiled.Count} (couldn't be: {kept}) resets run={ran} threw={threw.Count} set back={back} and set again={again} not={not.Count}");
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
        private static void Spoil(FieldInfo field)
        {
            object value = field.GetValue(null);
            if (value is Array array)
            {
                if (array.Length == 0) { throw new InvalidOperationException("empty"); }
                for (int i = 0; i < array.Length; i++) { array.SetValue(Other(array.GetType().GetElementType(), array.GetValue(i)), i); }
                return;
            }
            if (value != null && field.IsInitOnly)
            {
                var add = value.GetType().GetMethods().Where(m => m.Name is "Add" or "Enqueue" or "Push" or "Append" && m.GetParameters().Length is 1 or 2).OrderBy(m => m.GetParameters().Length).First(m => m.Name != "Append" || m.GetParameters()[0].ParameterType == typeof(string));
                add.Invoke(value, add.GetParameters().Select(p => Other(p.ParameterType, null)).ToArray());
                return;
            }
            field.SetValue(null, Other(field.FieldType, value));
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
            if (typeof(Delegate).IsAssignableFrom(type) || type.IsAbstract || type.IsInterface) { throw new InvalidOperationException("can't be made"); }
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
            if (o is Delegate d) { return "delegate " + (d.Method.Name[0] == '<' ? "lambda" : d.Method.Name); }
            string comparer = type.GetProperty("Comparer")?.GetValue(o)?.GetType().Name ?? "";
            if (o is IEnumerable list && depth < 4)
            {
                var parts = new List<string>();
                foreach (var x in list) { parts.Add(Text(x, depth + 1)); if (parts.Count > 200) { break; } }
                return $"{type.Name} {comparer} [{string.Join(", ", parts)}]";
            }
            if (depth >= 3) { return type.Name; }
            return $"{type.Name} {{{string.Join(", ", type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(f => f.Name + "=" + Text(f.GetValue(o), depth + 1)))}}}";
        }
    }
}
