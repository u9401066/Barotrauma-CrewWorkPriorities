using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CwpInspect
{
    /// <summary>
    /// compare old.dll new.dll [renames.txt]: do two builds of the mod do the same? For a refactoring that only moves code
    /// every method must come out identical. What the compiler numbers by position (lambdas, closures, local functions,
    /// anonymous types) is compared by what it contains, so moving a member to another file changes nothing. Private and
    /// internal count as the same.
    /// Field initializers may come out in another order (partial classes in several files), and static ones may move to
    /// another class with their field: listed separately. That's only harmless if none of them reads another field;
    /// check it when a type shows up there.
    /// renames.txt: "OldType::Member -> NewType::Member" or "OldType -> NewType" per line (# for comments).
    /// Exit code: 0 the same (apart from the renames), 1 differences.
    /// </summary>
    internal static class Compare
    {
        public static int Run(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("compare old.dll new.dll [renames.txt]"); return 2; }
            var renames = new Renames(args.Length > 2 ? args[2] : null);
            var old = new Build(args[0], renames);
            var now = new Build(args[1], Renames.None);
            int problems = 0;
            var kinds = new Dictionary<string, int>();
            void Problem(string kind, string what)
            {
                problems++;
                kinds[kind] = kinds.TryGetValue(kind, out int n) ? n + 1 : 1;
                // Of each kind: many new members mustn't hide a changed one.
                if (kinds[kind] <= 80) { Console.WriteLine($"{kind,-9} {what}"); }
            }
            // Static initializers that went to another class with their field: altogether they must be the same ones.
            var statics = old.Bodies.Keys.Union(now.Bodies.Keys).Where(k => k.EndsWith("::.cctor()") && old.Initializers(k).Except(now.Initializers(k)).Concat(now.Initializers(k).Except(old.Initializers(k))).Any()).OrderBy(k => k).ToList();
            var before = statics.SelectMany(old.Initializers).ToList();
            var after = statics.SelectMany(now.Initializers).ToList();
            var moved = new HashSet<string>(statics.Where(k => old.Initializers(k).All(after.Contains) && now.Initializers(k).All(before.Contains) &&
                old.Rest(k) is null or "ret" && now.Rest(k) is null or "ret"));
            if (before.Count != before.Distinct().Count() || after.Count != after.Distinct().Count()) { Problem("STATICS", "the same field set twice"); moved.Clear(); }
            foreach (var key in moved) { Console.WriteLine($"{"moved",-9} {key} (its static initializers came from or went to another class, unchanged)"); }
            foreach (var key in old.Shapes.Keys.Except(now.Shapes.Keys).Where(k => !moved.Contains(k)).OrderBy(k => k)) { Problem("GONE", key); }
            foreach (var key in now.Shapes.Keys.Except(old.Shapes.Keys).Where(k => !moved.Contains(k)).OrderBy(k => k)) { Problem("NEW", key); }
            int same = 0, reordered = 0;
            foreach (var key in old.Shapes.Keys.Intersect(now.Shapes.Keys).OrderBy(k => k))
            {
                if (old.Shapes[key] != now.Shapes[key]) { Problem("SHAPE", $"{key}\n            {old.Shapes[key]}\n            {now.Shapes[key]}"); }
            }
            foreach (var key in old.Bodies.Keys.Intersect(now.Bodies.Keys).OrderBy(k => k))
            {
                string a = old.Bodies[key], b = now.Bodies[key];
                if (a == b || moved.Contains(key)) { same++; continue; }
                if ((key.EndsWith("::.cctor()") || key.Contains("::.ctor(")) && Build.SortInitializers(a) == Build.SortInitializers(b))
                {
                    same++;
                    reordered++;
                    Console.WriteLine($"{"order",-9} {key} (the same field initializers in another order)");
                    continue;
                }
                Problem("CHANGED", key + FirstDifference(a, b));
            }
            Console.WriteLine($"COMPARE methods={old.Bodies.Count}/{now.Bodies.Count} same={same} (initializers reordered {reordered}) members={old.Shapes.Count}/{now.Shapes.Count} differences={problems}{(problems > 0 ? $" ({string.Join(", ", kinds.Select(k => $"{k.Key.ToLowerInvariant()} {k.Value}"))})" : "")}");
            foreach (var unused in renames.Unused) { Console.WriteLine($"unused rename: {unused}"); }
            return problems == 0 ? 0 : 1;
        }

        private static string FirstDifference(string a, string b)
        {
            var x = a.Split('\n');
            var y = b.Split('\n');
            int i = 0;
            while (i < x.Length && i < y.Length && x[i] == y[i]) { i++; }
            string At(string[] lines) => i < lines.Length ? lines[i].Length > 170 ? lines[i].Substring(0, 170) + "…" : lines[i] : "(end)";
            return $"\n            at {i}: {At(x)}\n            now: {At(y)}";
        }
    }

    internal sealed class Renames
    {
        public static readonly Renames None = new Renames(null);
        private readonly Dictionary<string, string> members = new Dictionary<string, string>();
        private readonly Dictionary<string, string> types = new Dictionary<string, string>();
        private readonly HashSet<string> used = new HashSet<string>();

        public Renames(string file)
        {
            if (file == null) { return; }
            foreach (var line in File.ReadAllLines(file).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0))
            {
                var parts = line.Split(new[] { "->" }, StringSplitOptions.None).Select(p => p.Trim()).ToArray();
                (parts[0].Contains("::") ? members : types)[parts[0]] = parts[1];
            }
        }

        public IEnumerable<string> Unused => members.Keys.Concat(types.Keys).Where(k => !used.Contains(k));

        public string Type(string name)
        {
            if (!types.TryGetValue(name, out var to)) { return name; }
            used.Add(name);
            return to;
        }

        /// <summary>Type and member as they're called now; type: null when only the type itself may have been renamed.</summary>
        public (string Type, string Member) Member(string type, string member)
        {
            if (!members.TryGetValue(type + "::" + member, out var to)) { return (null, member); }
            used.Add(type + "::" + member);
            int at = to.IndexOf("::", StringComparison.Ordinal);
            return (to.Substring(0, at), to.Substring(at + 2));
        }
    }

    /// <summary>One build: every member's declaration ("shape") and every hand-written method's body, in a form that doesn't depend on positions.</summary>
    internal sealed class Build
    {
        public readonly Dictionary<string, string> Shapes = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Bodies = new Dictionary<string, string>();
        private readonly Renames renames;
        private readonly ModuleDefinition module;

        public Build(string path, Renames renames)
        {
            this.renames = renames;
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            module = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver });
            foreach (var type in module.GetTypes().Where(t => !Generated(t) && t.Name != "<Module>")) { Add(type); }
        }

        /// <summary>The compiler's own: closures, iterators, anonymous types, cached lambdas.</summary>
        private static bool Generated(TypeReference type)
        {
            for (var t = type; t != null; t = t.DeclaringType)
            {
                if (t.Name.StartsWith("<")) { return true; }
            }
            return false;
        }

        private static bool Generated(string member) => member.StartsWith("<") && !member.StartsWith("<Clone>");

        private void Add(TypeDefinition type)
        {
            string raw = Raw(type), name = Own(type);
            (string, string) Now(string member)
            {
                var (owner, now) = renames.Member(raw, member);
                return (owner ?? name, now);
            }
            Put(Shapes, name, $"{Access(type.Attributes)} : {Name(type.BaseType)} {string.Join(",", type.Interfaces.Select(i => Name(i.InterfaceType)).OrderBy(n => n))}");
            foreach (var field in type.Fields.Where(f => !Generated(f.Name)))
            {
                var (owner, member) = Now(field.Name);
                Put(Shapes, $"{owner}::{member}", $"field {Name(field.FieldType)} {Access(field.Attributes)}{(field.HasConstant ? " = " + field.Constant : "")}");
            }
            foreach (var property in type.Properties)
            {
                var (owner, member) = Now(property.Name);
                Put(Shapes, $"{owner}::{member}{{}}", $"property {Name(property.PropertyType)} {(property.GetMethod != null ? "get " : "")}{(property.SetMethod != null ? "set" : "")}");
            }
            foreach (var method in type.Methods.Where(m => !Generated(m.Name)))
            {
                var (owner, member) = Now(method.Name);
                string key = $"{owner}::{member}({string.Join(",", method.Parameters.Select(p => Name(p.ParameterType)))})";
                // Harmony injects by parameter name.
                Put(Shapes, key, $"method {Name(method.ReturnType)} {Access(method.Attributes)} ({string.Join(", ", method.Parameters.Select(p => $"{p.Name}{(p.HasConstant ? "=" + p.Constant : "")} {p.Attributes}"))})" +
                    string.Concat(method.CustomAttributes.Where(a => !a.AttributeType.Name.StartsWith("Nullable")).Select(a => " [" + a.AttributeType.Name + "]").OrderBy(a => a)));
                if (method.HasBody) { Put(Bodies, key, Body(method, new HashSet<string>())); }
            }
        }

        private static readonly Regex Hidden = new Regex(@"\b(Nested)?(Private|Assembly)\b");

        /// <summary>Private or internal is the same from outside: what moves to another class becomes internal.</summary>
        private static string Access(Enum attributes) => Hidden.Replace(attributes.ToString(), "$1Hidden");

        /// <summary>A static constructor's field initializers; none if there's no such constructor.</summary>
        public List<string> Initializers(string key) => Bodies.TryGetValue(key, out var body) ? Split(body, "stsfld ", int.MaxValue).Groups : new List<string>();

        /// <summary>What else a static constructor does, apart from its locals.</summary>
        public string Rest(string key) =>
            Bodies.TryGetValue(key, out var body) ? string.Join(";", Split(body, "stsfld ", int.MaxValue).Others.Split('\n').Where(l => l.Length > 0 && !l.StartsWith("locals "))) : null;

        private static void Put(Dictionary<string, string> map, string key, string value)
        {
            // 2.22.5 K3: several old members renamed onto one base member (renames-2.22.5.txt) come out under one key: the
            // first is kept (a member key can only come out twice from a many-to-one rename).
            if (map.TryGetValue(key, out var had) && (had == value || key.Contains("::"))) { return; }
            if (map.ContainsKey(key)) { throw new InvalidDataException($"twice: {key}"); }
            map[key] = value;
        }

        // ---------------------------------------------------------------- names

        private static string Raw(TypeReference type)
        {
            var names = new List<string>();
            for (var t = type; t != null; t = t.DeclaringType) { names.Insert(0, t.Name); }
            return string.Join("/", names);
        }

        private string Own(TypeReference type) => renames.Type(Raw(type));

        private bool IsOurs(TypeReference type) => type.Scope == module || (type is TypeDefinition d && d.Module == module);

        private string Name(TypeReference type)
        {
            switch (type)
            {
                case null: return "";
                case GenericInstanceType generic: return $"{Name(generic.ElementType)}<{string.Join(",", generic.GenericArguments.Select(Name))}>";
                case ArrayType array: return Name(array.ElementType) + "[" + new string(',', array.Rank - 1) + "]";
                case ByReferenceType byRef: return Name(byRef.ElementType) + "&";
                case PointerType pointer: return Name(pointer.ElementType) + "*";
                case RequiredModifierType required: return Name(required.ElementType) + " modreq";
                case OptionalModifierType optional: return Name(optional.ElementType) + " modopt";
                case PinnedType pinned: return Name(pinned.ElementType) + " pinned";
                case GenericParameter parameter: return "!" + parameter.Position;
            }
            if (!IsOurs(type)) { return type.FullName; }
            var element = type.GetElementType();
            if (!Generated(element)) { return Own(element); }
            if (element.Name.StartsWith("<>f__AnonymousType") && element.Resolve() is TypeDefinition anonymous)
            {
                return "anonymous{" + string.Join(",", anonymous.Properties.Select(p => p.Name)) + "}";
            }
            if (element.Name.StartsWith("__StaticArrayInit") || element.FullName.StartsWith("<PrivateImplementationDetails>")) { return element.FullName; }
            // A closure or an iterator: by its method, not its number; what's in it is compared where it's used.
            return Unnumbered(element.Name);
        }

        private static readonly Regex Numbers = new Regex(@"(?<=[b_dgp]__[A-Za-z0-9_|]*?)\d+(_\d+)?$|(?<=DisplayClass)\d+(_\d+)?|(?<=<>9__)\d+(_\d+)?|(?<=\|)\d+(_\d+)?|(?<=d__)\d+|(?<=<>8__)\d+|(?<=<>s__)\d+|(?<=<>u__)\d+|(?<=__)\d+$");

        private static readonly Regex CachedGroup = new Regex(@"^<\d+>__");

        private static readonly Regex Around = new Regex(@"^<[^<>]+>(?=[bg]__)");

        private static string Unnumbered(string name) => Around.Replace(CachedGroup.Replace(Numbers.Replace(name, "#"), "<#>__"), "<>");

        // ---------------------------------------------------------------- bodies

        private string Body(MethodDefinition method, HashSet<string> inside)
        {
            if (!inside.Add(method.FullName)) { return "(itself)"; }
            var text = new StringBuilder();
            var body = method.Body;
            text.Append("locals ").Append(string.Join(",", body.Variables.Select(v => Name(v.VariableType)))).Append('\n');
            var index = new Dictionary<Instruction, int>();
            for (int i = 0; i < body.Instructions.Count; i++) { index[body.Instructions[i]] = i; }
            foreach (var instruction in body.Instructions)
            {
                text.Append(instruction.OpCode.Name);
                string operand = instruction.Operand switch
                {
                    Instruction target => $"->{index[target] - index[instruction]:+0;-0}",
                    Instruction[] targets => "->" + string.Join(",", targets.Select(t => $"{index[t] - index[instruction]:+0;-0}")),
                    var other => Operand(other, inside)
                };
                if (operand.Length > 0) { text.Append(' ').Append(operand); }
                text.Append('\n');
            }
            foreach (var handler in body.ExceptionHandlers)
            {
                int At(Instruction i) => i == null ? -1 : index[i];
                text.Append($"try {At(handler.TryStart)}-{At(handler.TryEnd)} {handler.HandlerType} {At(handler.HandlerStart)}-{At(handler.HandlerEnd)} {At(handler.FilterStart)} {Name(handler.CatchType)}\n");
            }
            inside.Remove(method.FullName);
            return text.ToString();
        }

        private string Operand(object operand, HashSet<string> inside)
        {
            switch (operand)
            {
                case null: return "";
                case VariableDefinition variable: return "v" + variable.Index;
                case ParameterDefinition parameter: return "p" + parameter.Index;
                case string s: return "\"" + s.Replace("\n", "\\n").Replace("\r", "\\r") + "\"";
                case MethodReference method: return Method(method, inside);
                case FieldReference field: return Field(field);
                case TypeReference type: return Name(type);
                case IConvertible number: return number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                default: return operand.ToString();
            }
        }

        private string Field(FieldReference field)
        {
            string owner = Name(field.DeclaringType), name = field.Name;
            if (IsOurs(field.DeclaringType) && !Generated(field.DeclaringType.GetElementType()) && !Generated(name))
            {
                var (to, member) = renames.Member(Raw(field.DeclaringType.GetElementType()), name);
                (owner, name) = (to ?? owner, member);
            }
            else if (IsOurs(field.DeclaringType)) { name = Unnumbered(name); }
            return $"{Name(field.FieldType)} {owner}::{name}";
        }

        private string Method(MethodReference method, HashSet<string> inside)
        {
            string arguments = method is GenericInstanceMethod generic ? $"<{string.Join(",", generic.GenericArguments.Select(Name))}>" : "";
            var element = method.GetElementMethod();
            string signature = $"({string.Join(",", element.Parameters.Select(p => Name(p.ParameterType)))})";
            if (!IsOurs(element.DeclaringType)) { return $"{Name(method.ReturnType)} {Name(method.DeclaringType)}::{element.Name}{arguments}{signature}"; }
            bool generatedType = Generated(element.DeclaringType.GetElementType());
            if (generatedType || Generated(element.Name))
            {
                // A lambda, a local function or an iterator's start: what it does, not what it's numbered.
                var definition = element.Resolve();
                string contents = "";
                if (definition != null && element.Name != ".ctor" && definition.HasBody) { contents = Body(definition, inside); }
                else if (definition != null && definition.DeclaringType.Methods.FirstOrDefault(m => m.Name == "MoveNext") is MethodDefinition next && next.HasBody) { contents = Body(next, inside); }
                return $"{Unnumbered(element.Name)}{arguments}{signature}{(contents.Length == 0 ? "" : " {" + contents.Replace('\n', ';') + "}")}";
            }
            var (owner, name) = renames.Member(Raw(element.DeclaringType.GetElementType()), element.Name);
            return $"{Name(method.ReturnType)} {owner ?? Name(element.DeclaringType)}::{name}{arguments}{signature}";
        }

        /// <summary>
        /// A constructor's body with its field initializers sorted: each ends by storing its field. In an instance
        /// constructor only what comes before the base constructor is called (they can't see each other there).
        /// </summary>
        public static string SortInitializers(string body)
        {
            var lines = body.Split('\n');
            int end = Array.FindIndex(lines, l => l.StartsWith("call System.Void ") && l.Contains("::.ctor("));
            bool instance = end >= 0 && !lines.Any(l => l.StartsWith("stsfld ") && !l.Contains("<#>__") && !l.Contains("<>9"));
            var (groups, rest) = Split(body, instance ? "stfld " : "stsfld ", instance ? end : int.MaxValue);
            groups.Sort(StringComparer.Ordinal);
            return string.Concat(groups) + rest;
        }

        /// <summary>The instructions up to each store of a field, and what's left (with the locals).</summary>
        private static (List<string> Groups, string Others) Split(string body, string store, int end)
        {
            var lines = body.Split('\n');
            end = Math.Min(end, lines.Length);
            var groups = new List<string>();
            var current = new StringBuilder();
            for (int i = 0; i < end; i++)
            {
                current.Append(lines[i]).Append('\n');
                // Not where a lambda or a method group is cached on the way.
                if (lines[i].StartsWith(store) && !lines[i].Contains("<>9") && !lines[i].Contains("<#>__"))
                {
                    groups.Add(current.ToString());
                    current.Clear();
                }
            }
            if (groups.Count > 0 && groups[0].StartsWith("locals "))
            {
                int first = groups[0].IndexOf('\n') + 1;
                current.Insert(0, groups[0].Substring(0, first));
                groups[0] = groups[0].Substring(first);
            }
            for (int i = end; i < lines.Length; i++) { current.Append(lines[i]).Append('\n'); }
            return (groups, current.ToString());
        }
    }
}
